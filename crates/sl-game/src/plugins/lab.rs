//! LabAPI plugins, which run next to the others.
//!
//! They work with the classes of the original game, so the bridge (`dotnet/Bridge`) keeps copies of the server's objects
//! for them. This module tells it what changed, in the form in which clients get it, and does what the copies are asked to do.
//!
//! In the original server a change has happened when the call for it is over, with every event it causes. Here a change is made at
//! once too, unless the game waits for the answer to an event: then nobody may pull the floor from under it, and changes wait in
//! the queue the other plugins use. Events about things that already happened wait until the game is done with what it does.
use super::{Access, Job};
mod acts;
pub(crate) mod events;
pub(crate) mod lines;
mod messages;
mod objects;
pub(crate) mod points;
mod rays;
pub(in crate::plugins) mod values;
#[cfg(test)]
pub(crate) use acts::LAST_ACT;
pub(super) use acts::{comes_first, is_act};
use crate::{damage::DamageHandler, roles::RoleTypeId as Role, HashMap, World};
use sl_core::{EntityStore, Life, Server};
use sl_mirror::NetworkWriter;
use sl_plugin::{
    api,
    command::{Command, CommandCall},
    events::{Damage, Event},
    host::{Caller, Nested},
};
use std::rc::Rc;

/// The calls the plugin API does not have, by their numbers in `dotnet/Bridge/Server/Native.cs`.
mod call {
    /// What changed since the last time.
    pub const SYNC: u32 = 5;
    /// Whether changes happen at once now.
    pub const CALM: u32 = 6;
    /// Sends a message to players as it is.
    pub const SEND: u32 = 7;
    /// Where an object is.
    pub const POSE: u32 = 10;
    /// Sends a player something in the encrypted channel of the consoles.
    pub const SECRET: u32 = 11;
    /// The state of an item, as pairs of a field and a number.
    pub const ITEM: u32 = 13;
    /// One of the numbers of `values.rs` as it is now.
    pub const VALUE: u32 = 14;
    /// What a ray hits, for the engine's physics.
    pub const RAY: u32 = 15;
    /// What overlaps a shape.
    pub const OVERLAP: u32 = 16;
    /// Turns a place into one relative to a waypoint, or back.
    pub const RELATIVE: u32 = 18;
    /// Who is in a hazard.
    pub const AFFECTED: u32 = 24;
    /// A message of a client goes on to the game: whether that is the answer to a question, the player and the message.
    pub const LET_ON: u32 = 26;
    /// What plugins patched, of all the server asks about.
    pub const POINTS: u32 = 27;
    /// A message for a client that is no player yet.
    pub const SEND_TO: u32 = 28;
    /// Such a client may load the map now.
    pub const ADMIT: u32 = 29;
    /// Patches of plugins let something go on that they came before.
    pub const GO_ON: u32 = 30;
    /// The box around a pickup.
    pub const BOUNDS: u32 = 31;
    /// What a shape meets on its way.
    pub const SWEEP: u32 = 32;
    /// Whether changes plugins asked for still have to wait.
    pub const WAITING: u32 = 33;
    /// How high the eyes of a player are, and how far up they look.
    pub const EYES: u32 = 34;
    /// Whether an object of a prefab becomes a part of the map when a plugin adds it.
    pub const PREFAB: u32 = 35;
    /// Shows everything again with the next [`SYNC`], which undoes what the copies in .NET only believe.
    pub const AGAIN: u32 = 23;
}
/// Where a command is looked up, by the numbers of LabAPI's `CommandType`.
#[derive(Clone, Copy, Debug, PartialEq)]
pub(crate) enum Console {
    Server,
    RemoteAdmin,
    Client,
}
/// What an answer to [`call::SYNC`] consists of.
mod news {
    pub const ROUND: u8 = 1;
    pub const ROOMS: u8 = 2;
    pub const SPAWNED: u8 = 3;
    pub const STATE: u8 = 4;
    pub const GONE: u8 = 5;
    pub const PLAYER: u8 = 6;
    pub const ROLE: u8 = 7;
    pub const ITEMS: u8 = 8;
    pub const PARTS: u8 = 9;
    pub const VALUES: u8 = 10;
    pub const HITS: u8 = 11;
    pub const REREAD: u8 = 12;
    pub const IDENTITY: u8 = 13;
    /// What the abilities of SCPs tell the clients about their state.
    pub const ABILITY: u8 = 14;
    /// Which SCPs somebody wants to be.
    pub const WISHES: u8 = 16;
    /// The names of all units.
    pub const UNITS: u8 = 17;
    /// What somebody is picking up.
    pub const SEARCH: u8 = 18;
    /// What lies in the chambers of lockers.
    pub const SHELVES: u8 = 15;
    /// The objects places can be relative to, in the order of their numbers from 32 on.
    pub const WAYPOINTS: u8 = 19;
    /// The items of the map that wait for somebody to open a door: new ones, and the serials of those that do not wait any more.
    pub const HIDDEN: u8 = 20;
}
/// Stands in the place of a permission for the commands of the game that a plugin patched. It is asked first.
pub(crate) const PATCHED: &str = "patched";
/// How deep plugins can answer their own changes with changes before the rest has to wait.
const DEEPEST: u32 = 24;
/// How deep questions can be in each other during which plugins change everything at once, and what marks them for the bridge.
const FREELY: u32 = 6;
pub(super) const FREE: usize = 1 << 24;

/// What .NET knows about a player.
#[derive(Default, PartialEq, Clone)]
struct Person {
    user: Option<String>,
    muted: (bool, bool),
    group: Option<String>,
    permissions: u64,
    kick_power: u8,
    /// Who cuffed them. 0 stands for an admin.
    cuffed: Option<u32>,
    /// Whom they spectate.
    watching: Option<u32>,
    /// Whether they speak over the intercom from anywhere.
    everywhere: bool,
    /// `ScpSpawnPreferences`: whether they would rather be no SCP, and how much they want to be each.
    wishes: Option<(bool, Vec<(i8, i8)>)>,
    /// The badge they hide, and whether it is one of the central servers.
    hidden: Option<(bool, String)>,
    /// What they are picking up.
    search: Option<(u8, u32, f64, f64)>,
}
#[derive(Default)]
struct Seen {
    round: Option<u32>,
    rooms: bool,
    /// A hash of the state of every component, by the object.
    states: HashMap<u32, Vec<u64>>,
    people: HashMap<u32, Person>,
    lives: HashMap<u32, (u32, Role)>,
    /// The items with their serials, and the ammo.
    items: HashMap<u32, Stock>,
    /// Objects whose changes the clients got before .NET looked.
    touched: Vec<u32>,
    /// How many doors, lifts and so on there were.
    parts: [usize; 9],
    /// What lies in the chambers of lockers, by the numbers they have in `lab/values.rs`.
    shelves: HashMap<u32, Shelf>,
    /// The serials of the items that wait for a door, and how often they had changed then.
    hidden: (u32, crate::HashSet<u16>),
    /// The numbers of `lab/values.rs`, one after the other, and the frame in which .NET got them.
    values: Vec<f64>,
    looked: Option<u64>,
    /// How many units have a name.
    units: usize,
    waypoints: Vec<u32>,
}
type Stock = (Vec<(u16, i8, u8)>, Vec<(i8, u16)>);
type Shelf = (Vec<u32>, Vec<(u16, i8, u16)>);
/// What the numbers of doors, lifts, generators, teslas, lockers, windows, doors of lifts and lights stand for: an object and
/// one of its components.
type Parts = [Vec<(u32, u8)>; 8];

#[derive(Default)]
pub(crate) struct Lab {
    /// `RoleAssigner.ScpOverflowMaxHsMultiplier` as plugins left it.
    overflow: f32,
    pub host: Option<Rc<dyn Nested>>,
    pub listened: Vec<bool>,
    pub commands: [Vec<Command>; 3],
    gate: messages::Gate,
    /// The [`points::Point`]s plugins patched, one bit for each.
    points: u128,
    /// Whom the arguments of the running command mean, if plugins said so.
    #[allow(clippy::type_complexity)]
    lists: Vec<(String, (Vec<u32>, Vec<String>))>,
    sights: HashMap<u32, points::Sight>,
    traits: HashMap<u32, points::Traits>,
    /// The channels in which patches let somebody hear somebody, for a moment: speaker, listener, channel and what it was without them.
    #[allow(clippy::type_complexity)]
    heard: HashMap<(u32, u32, u8, u8), (f64, u8)>,
    /// What happens as soon as the patches let it.
    #[allow(clippy::type_complexity)]
    next: Option<Box<dyn FnOnce(&mut World, &mut Server)>>,
    /// Clients that had to wait for a plugin, and may go on now.
    pub admitted: Vec<sl_core::ConnId>,
    /// Who saw whom in this frame, and where plugins want it otherwise.
    sight: Vec<(u32, u32, bool)>,
    overruled: HashMap<(u32, u32), bool>,
    /// A plugin lets a player use something, wherever the player is.
    pub reaches: bool,
    /// The pickups whose collisions plugins want to know.
    watched: Vec<u32>,
    /// How many events the game waits for.
    asking: u32,
    /// How many changes of plugins are under way inside of each other.
    depth: u32,
    seen: Seen,
    /// What abilities told the clients since the last time .NET looked: whose, which one, of which role, and the message.
    #[allow(clippy::type_complexity)]
    pub abilities: std::cell::RefCell<Vec<(u32, u8, i8, Vec<u8>)>>,
    /// Pickups that were in a chamber without anybody seeing them, with the serials they had there.
    were: Vec<(u32, u16)>,
    /// The next event tells of something a plugin wanted, which its patches have seen.
    past: bool,
    returning: Vec<objects::Returning>,
    /// Those a plugin took from the clients that positions were relative to.
    waypoints_away: Vec<u32>,
    /// A plugin decides which groups there are, not the files.
    groups_given: bool,
    /// The configuration files were read again.
    pub reread: bool,
    /// What the next event brings along for them.
    pub extra: Vec<u8>,
    /// What they answered to the last event beyond the event itself.
    pub back: Vec<u8>,
}
impl Lab {
    pub fn too_deep(&self) -> bool {
        self.depth >= DEEPEST
    }
    pub fn carry(&mut self) -> Self {
        Self {
            host: self.host.take(),
            listened: std::mem::take(&mut self.listened),
            commands: std::mem::take(&mut self.commands),
            groups_given: self.groups_given,
            reread: self.reread,
            gate: self.gate.carry(),
            points: self.points,
            admitted: std::mem::take(&mut self.admitted),
            ..Default::default()
        }
    }
    pub fn groups_given(&self) -> bool {
        self.groups_given
    }
    /// Lets a test stand in for a plugin that patched something.
    #[cfg(test)]
    pub(crate) fn patch(&mut self, point: points::Point) {
        self.points |= 1 << point as u8;
    }
    pub fn listens(&self, event: usize) -> bool {
        self.listened.get(event).copied().unwrap_or(false)
    }
}

/// Answers the calls of LabAPI plugins.
struct LabAccess<'a> {
    world: &'a mut World,
    srv: &'a mut Server,
}
impl Caller for LabAccess<'_> {
    fn call(&mut self, id: u32, args: &[u8], out: &mut Vec<u8>) -> bool {
        let Self { world, srv } = self;
        // Plugins may have begun to listen to something just before this.
        world.hear_lab();
        match id {
            call::SYNC => {
                let news = world.lab_news(srv);
                out.extend(news);
                true
            }
            call::EYES => {
                let Ok(player) = postcard::from_bytes::<u32>(args) else { return false };
                out.extend(world.eyes(player).into_iter().flatten().flat_map(f32::to_le_bytes));
                true
            }
            call::PREFAB => {
                let Ok(asset) = postcard::from_bytes::<u32>(args) else { return false };
                out.push(World::can_add(asset).into());
                true
            }
            call::WAITING => {
                out.push((world.plugin_jobs() > 0).into());
                true
            }
            call::CALM => {
                out.push((world.plugins.lab.asking == 0).into());
                true
            }
            call::SEND => {
                let Ok((channel, players, message)) = postcard::from_bytes::<(u8, Vec<u32>, &[u8])>(args) else { return false };
                if message.len() <= srv.max_message_size(channel) {
                    for player in players {
                        if let Some(conn) = world.sessions.get(&player).filter(|s| !s.dummy).map(|s| s.conn) {
                            srv.send_bytes(conn, message, channel);
                        }
                    }
                }
                true
            }
            call::POSE => {
                let Ok(net_id) = postcard::from_bytes::<u32>(args) else { return false };
                match world.lab_pose(srv, net_id) {
                    Some(pose) => {
                        out.extend(pose.iter().flat_map(|v| v.to_le_bytes()));
                        true
                    }
                    None => true,
                }
            }
            call::SECRET => {
                let Ok((player, kind, data)) = postcard::from_bytes::<(u32, u8, &[u8])>(args) else { return false };
                if let Some(session) = world.sessions.get_mut(&player).filter(|s| !s.dummy) {
                    session.channel.pass_on(srv, session.conn, kind, data);
                }
                true
            }
            call::ITEM => {
                let Ok(serial) = postcard::from_bytes::<u16>(args) else { return false };
                let values = world.whereabouts(serial).map(|(_, kind)| world.item_values(serial, kind)).unwrap_or_default();
                out.extend(postcard::to_stdvec(&values).unwrap_or_default());
                true
            }
            call::VALUE => {
                let Ok((kind, index, field)) = postcard::from_bytes::<(u8, u32, u8)>(args) else { return false };
                out.extend(world.lab_value(srv, kind, index, field).into_iter().flat_map(f64::to_le_bytes));
                true
            }
            call::RAY => {
                let Ok(ray) = postcard::from_bytes(args) else { return false };
                out.extend(postcard::to_stdvec(&world.lab_ray(srv, ray)).unwrap_or_default());
                true
            }
            call::OVERLAP => {
                let Ok(overlap) = postcard::from_bytes(args) else { return false };
                out.extend(postcard::to_stdvec(&world.lab_overlap(srv, overlap)).unwrap_or_default());
                true
            }
            call::SWEEP => {
                let Ok(sweep) = postcard::from_bytes(args) else { return false };
                out.extend(postcard::to_stdvec(&world.lab_sweep(srv, sweep)).unwrap_or_default());
                true
            }
            call::POINTS => {
                let Ok((low, high)) = postcard::from_bytes::<(u64, u64)>(args) else { return false };
                world.plugins.lab.points = u128::from(low) | u128::from(high) << 64;
                true
            }
            call::SEND_TO => {
                let Ok((channel, conn, message)) = postcard::from_bytes::<(u8, sl_core::ConnId, &[u8])>(args) else { return false };
                if message.len() <= srv.max_message_size(channel) {
                    srv.send_bytes(conn, message, channel);
                }
                true
            }
            call::ADMIT => {
                let Ok(conn) = postcard::from_bytes(args) else { return false };
                world.plugins.lab.admitted.push(conn);
                true
            }
            call::GO_ON => {
                world.lab_goes_on(srv);
                true
            }
            call::LET_ON => {
                let Some((head, message)) = args.split_first_chunk::<5>() else { return false };
                let [asked, player @ ..] = *head;
                world.lab_let_on(srv, asked != 0, u32::from_le_bytes(player), message);
                true
            }
            call::BOUNDS => {
                let Ok(net) = postcard::from_bytes::<u32>(args) else { return false };
                let bounds = world.inventory.pickups.bodies.get(&net).map(|b| b.bounds()).or_else(|| world.layout.scene.door_bounds(net));
                out.extend(postcard::to_stdvec(&bounds).unwrap_or_default());
                true
            }
            call::AFFECTED => {
                let Ok(net) = postcard::from_bytes::<u32>(args) else { return false };
                out.extend(postcard::to_stdvec(&world.hazard_players(net)).unwrap_or_default());
                true
            }
            call::AGAIN => {
                let seen = &mut world.plugins.lab.seen;
                (seen.states, seen.people, seen.lives, seen.items) = Default::default();
                (seen.values, seen.looked, seen.shelves) = Default::default();
                seen.touched.extend(srv.spawned().keys().copied());
                true
            }
            call::RELATIVE => {
                let Ok((back, waypoint, place)) = postcard::from_bytes::<(bool, u8, [f32; 3])>(args) else { return false };
                let layout = &world.layout;
                let found = if back { layout.absolute(waypoint, place).map(|p| (waypoint, p)) } else { layout.relative(place, 0.).map(|p| (p.waypoint, p.relative)) };
                let found = found.map(|(waypoint, place)| (waypoint, place, layout.waypoint_rotation(waypoint)));
                out.extend(postcard::to_stdvec(&found).unwrap_or_default());
                true
            }
            _ if world.lab_lines(srv, id, args, out) => true,
            _ if is_act(id) => {
                if world.plugins.lab.asking > 0 && id == acts::SPAWN_DUMMY {
                    world.lab_act(srv, id, args, out)
                } else if world.plugins.lab.asking == 0 {
                    let known = world.lab_act(srv, id, args, out);
                    srv.use_net_id(None);
                    world.settle(srv);
                    known
                } else {
                    world.plugins.queue.push_back(Job::Asked(id, args.to_vec()));
                    true
                }
            }
            _ => match api::is_change(id) {
                Some(true) if world.plugins.lab.asking == 0 => {
                    let known = api::dispatch(&mut Access { world, srv }, id, args, &mut Vec::new());
                    srv.use_net_id(None);
                    world.settle(srv);
                    known
                }
                Some(true) => {
                    world.plugins.queue.push_back(Job::Asked(id, args.to_vec()));
                    true
                }
                Some(false) => api::dispatch(&mut Access { world, srv }, id, args, out),
                None => false,
            },
        }
    }
}

fn hash(bytes: &[u8]) -> u64 {
    use std::hash::Hasher;
    let mut hasher = rustc_hash::FxHasher::default();
    hasher.write(bytes);
    hasher.write_usize(bytes.len());
    hasher.finish()
}
/// Adds a piece of news to an answer.
fn say(out: &mut Vec<u8>, kind: u8, value: &impl serde::Serialize) {
    out.push(kind);
    if let Ok(all) = postcard::to_extend(value, std::mem::take(out)) {
        *out = all;
    }
}

impl World {
    pub(super) fn with_lab<T>(&mut self, srv: &mut Server, f: impl FnOnce(&dyn Nested, &mut dyn Caller) -> T) -> Option<T> {
        let host = self.plugins.lab.host.clone()?;
        let result = f(&*host, &mut LabAccess { world: self, srv });
        self.hear_lab();
        Some(result)
    }
    /// Takes over which events the plugins listen to and which commands they have now.
    fn hear_lab(&mut self) {
        let Some(host) = &self.plugins.lab.host else { return };
        if let Some(listened) = host.listened() {
            self.plugins.lab.listened = listened;
        }
        if let Some(commands) = host.commands() {
            self.plugins.lab.commands = commands;
        }
        if let Some(examined) = host.examined() {
            self.plugins.lab.gate.ids = examined;
        }
    }
    /// Starts the support for LabAPI plugins. `start` gives nothing back if that fails.
    pub fn start_lab(&mut self, srv: &mut Server, start: impl FnOnce(&mut dyn Caller) -> Option<Rc<dyn Nested>>) {
        let Some(host) = start(&mut LabAccess { world: self, srv }) else { return };
        srv.life = Some(Vec::new());
        self.plugins.lab.host = Some(host);
        self.hear_lab();
        self.run_plugin_jobs(srv);
    }
    /// Shows an event the game waits for. False if there is no answer.
    pub(super) fn ask_lab(&mut self, srv: &mut Server, event: usize, data: &mut Vec<u8>) -> bool {
        // Whatever happened before this comes before it.
        self.tell_lab_first(srv);
        self.plugins.lab.asking += 1;
        // Plugins give somebody another role instead of the one he is about to get, and go on with that. The game can do that
        // at any time, so here it does not wait. Only what waited before does.
        let point = |p: points::Point| points::FIRST + p as usize;
        let changes = [<sl_plugin::events::PlayerChangingRole as sl_plugin::events::Event>::INDEX, point(points::Point::Roles), point(points::Point::Unit)];
        let free = changes.contains(&event) && self.plugins.lab.depth < FREELY;
        let answered = if free {
            let older = std::mem::take(&mut self.plugins.queue);
            let asking = std::mem::take(&mut self.plugins.lab.asking);
            let mut answered = None;
            self.deeper(|world| answered = world.with_lab(srv, |lab, server| lab.emit(event | FREE, data, server)));
            self.plugins.lab.asking = asking;
            let newer = std::mem::replace(&mut self.plugins.queue, older);
            self.plugins.queue.extend(newer);
            answered
        } else {
            self.with_lab(srv, |lab, server| lab.emit(event, data, server))
        };
        self.plugins.lab.asking -= 1;
        answered == Some(true)
    }
    /// Shows plugins everything they have not heard of yet, before something changes what they would see. What they do about it still has to wait.
    pub(crate) fn tell_lab_first(&mut self, srv: &mut Server) {
        let waiting = self.plugins.untold();
        self.plugins.lab.asking += 1;
        for (event, mut data) in waiting {
            self.with_lab(srv, |lab, server| lab.emit(event, &mut data, server));
        }
        self.plugins.lab.asking -= 1;
    }
    /// Shows an event about something that happened.
    pub(super) fn tell_lab(&mut self, srv: &mut Server, event: usize, mut data: Vec<u8>) {
        self.with_lab(srv, |lab, server| lab.emit(event, &mut data, server));
    }
    pub(super) fn tick_lab(&mut self, srv: &mut Server, dt: f32) {
        self.show_sight(srv);
        self.lab_returns(srv);
        let now = srv.local_time();
        self.with_lab(srv, |lab, server| lab.tick(now, dt, server));
    }
    pub(crate) fn stop_lab(&mut self, srv: &mut Server) {
        self.with_lab(srv, |lab, server| lab.stop(server));
        self.plugins.lab = Lab::default();
        srv.life = None;
    }
    pub(super) fn describe_lab(&mut self, srv: &mut Server) -> Option<String> {
        self.with_lab(srv, |lab, server| lab.describe(server))
    }
    pub(super) fn lab_command(&mut self, srv: &mut Server, console: Console, call: &CommandCall) -> Option<(bool, String)> {
        let list = &self.plugins.lab.commands[console as usize];
        // LabAPI's commands check permissions on their own.
        list.iter().find(|c| c.matches(&call.name, console == Console::Client))?;
        self.with_lab(srv, |lab, server| lab.command(console as usize, call, server))?.map(|answer| match answer {
            Ok(text) => (true, text),
            Err(text) => (false, text),
        })
    }
    /// Whether a plugin wants to end the process.
    pub fn plugins_want_shutdown(&self) -> bool {
        self.plugins.lab.host.as_ref().is_some_and(|h| h.wants_shutdown())
    }
    /// Lets everything happen that a change of a plugin brought about.
    pub(crate) fn settle(&mut self, srv: &mut Server) {
        self.deeper(|world| world.run_plugin_jobs(srv));
    }
    /// Does something that can lead to the same again. False if that has gone on for too long.
    pub(super) fn deeper(&mut self, what: impl FnOnce(&mut World)) -> bool {
        let fine = !self.plugins.lab.too_deep();
        if fine {
            self.plugins.lab.depth += 1;
            what(self);
            self.plugins.lab.depth -= 1;
        }
        fine
    }
    /// The clients got the changes of an object, after which nobody can tell anymore that there were any.
    pub(crate) fn lab_missed(&mut self, id: u32) {
        let touched = &mut self.plugins.lab.seen.touched;
        if self.plugins.lab.host.is_some() && touched.last() != Some(&id) {
            touched.push(id);
        }
    }

    /// Position, rotation and scale of an object.
    fn lab_pose(&self, srv: &Server, net_id: u32) -> Option<[f32; 10]> {
        let identity = srv.identity(net_id)?;
        let lift = || self.layout.elevators.iter().find(|e| e.view().0 == net_id).map(|e| e.pose());
        let ([x, y, z], [i, j, k, w]) = match self.inventory.pickups.bodies.get(&net_id) {
            Some(body) => (body.position.into(), crate::inventory::pickups::components(&body.rotation)),
            None if !self.sessions.contains_key(&net_id) => match lift() {
                Some(pose) => (pose.translation.vector.into(), pose.rotation.coords.into()),
                None => (identity.position, identity.rotation),
            },
            None => match self.dummy_angles(net_id) {
                Some((_, yaw)) => {
                    let (sin, cos) = (yaw.to_radians() / 2.).sin_cos();
                    (identity.position, [0., sin, 0., cos])
                }
                None => (identity.position, identity.rotation),
            },
        };
        let [a, b, c] = identity.scale;
        Some([x, y, z, i, j, k, w, a, b, c])
    }

    /// The states of the components of an object that are not what .NET saw last.
    fn lab_states(&mut self, net_id: u32, count: usize) -> Vec<(u8, Vec<u8>)> {
        let mut known = self.plugins.lab.seen.states.remove(&net_id).unwrap_or_default();
        known.resize(count, 0);
        let mut changed = Vec::new();
        let mut w = NetworkWriter::new();
        for (index, known) in known.iter_mut().enumerate() {
            w.reset();
            if EntityStore::serialize(self, net_id, index, &mut w, true).is_err() {
                continue;
            }
            let now = hash(w.as_slice()) | 1;
            if *known != now {
                *known = now;
                changed.push((index as u8, w.as_slice().to_vec()));
            }
        }
        self.plugins.lab.seen.states.insert(net_id, known);
        changed
    }
    /// What .NET does not know yet, in the order in which it happened as far as that matters.
    fn lab_news(&mut self, srv: &mut Server) -> Vec<u8> {
        let mut out = Vec::new();
        let life = srv.life.as_mut().map(std::mem::take).unwrap_or_default();
        let mut spawned = Vec::new();
        let mut gone = Vec::new();
        if self.plugins.lab.seen.round != Some(self.plugins.round) {
            self.plugins.lab.seen = Seen { round: Some(self.plugins.round), ..Default::default() };
            say(&mut out, news::ROUND, &(self.plugins.round, self.seed.unwrap_or(-1)));
            spawned.extend(srv.spawned().keys().copied());
        } else {
            for what in life {
                match what {
                    Life::Spawned(id) => spawned.push(id),
                    Life::Gone(id, position, rotation) => match spawned.iter().position(|s| *s == id) {
                        // Nobody saw it.
                        Some(index) => drop(spawned.remove(index)),
                        None => gone.push((id, position, rotation)),
                    },
                }
            }
        }
        if std::mem::take(&mut self.plugins.lab.reread) {
            say(&mut out, news::REREAD, &());
        }
        if !self.plugins.lab.seen.rooms && self.layout.room_count() > 0 {
            self.plugins.lab.seen.rooms = true;
            say(&mut out, news::ROOMS, &(self.seed.unwrap_or(-1), self.layout.placed(), self.layout.neighbours()));
        }
        let units = self.waves.units().len();
        if std::mem::replace(&mut self.plugins.lab.seen.units, units) != units {
            let names: Vec<_> = (0..units).filter_map(|unit| self.unit_name(unit as u8)).collect();
            say(&mut out, news::UNITS, &names);
        }
        for (id, ..) in &gone {
            let seen = &mut self.plugins.lab.seen;
            seen.states.remove(id);
            seen.people.remove(id);
            seen.lives.remove(id);
            seen.items.remove(id);
        }
        for id in spawned {
            let Some(identity) = srv.identity(id) else { continue };
            let count = identity.components.len();
            let place = (identity.asset_id, identity.scene_id, identity.position, identity.rotation, identity.scale);
            let person = self.sessions.get(&id).map(|s| {
                // His address, and the one the server sends to, which can be that of a proxy.
                let (address, end) = srv.connection(s.conn).map(|c| (c.address(), c.addr.to_string())).unwrap_or_default();
                (s.conn, s.dummy, address, end)
            });
            let states = self.lab_states(id, count);
            let was = self.plugins.lab.were.iter().find(|w| w.0 == id).map_or(0, |w| w.1);
            say(&mut out, news::SPAWNED, &(id, was, place, self.host == Some(id), person, states));
        }
        self.plugins.lab.were.clear();
        if self.plugins.lab.seen.waypoints != self.layout.waypoint_objects() {
            self.plugins.lab.seen.waypoints = self.layout.waypoint_objects().to_vec();
            say(&mut out, news::WAYPOINTS, &self.plugins.lab.seen.waypoints);
        }
        let parts = self.lab_parts();
        let cameras = self.layout.camera_places();
        let mut counts = [cameras.len(); 9];
        counts.iter_mut().zip(&parts).for_each(|(count, part)| *count = part.len());
        if self.plugins.lab.seen.parts != counts {
            self.plugins.lab.seen.parts = counts;
            say(&mut out, news::PARTS, &(parts, cameras));
        }
        let mut touched = std::mem::take(&mut self.plugins.lab.seen.touched);
        EntityStore::changed(self, &mut touched);
        touched.sort_unstable();
        touched.dedup();
        let news_of_components = !touched.is_empty();
        for id in touched {
            let Some(count) = srv.identity(id).map(|i| i.components.len()) else { continue };
            for (component, state) in self.lab_states(id, count) {
                say(&mut out, news::STATE, &(id, component, state));
            }
        }
        // Few of them change without a component that changes, and those that do call `lab_look_again`.
        let frame = Some(srv.frame());
        if self.plugins.lab.seen.looked != frame || news_of_components {
            self.plugins.lab.seen.looked = frame;
            self.lab_say_values(&mut out);
            self.lab_say_shelves(&mut out);
            self.lab_say_hidden(&mut out);
        }
        for id in self.hub_ids() {
            self.lab_person(id, &mut out);
        }
        let abilities = std::mem::take(self.plugins.lab.abilities.get_mut());
        if !abilities.is_empty() {
            say(&mut out, news::ABILITY, &abilities);
        }
        for id in gone {
            say(&mut out, news::GONE, &id);
        }
        out
    }
    /// Whether somebody sees somebody, with what plugins said about it a frame ago.
    pub(crate) fn seen_by_plugins(&mut self, viewer: u32, target: u32, visible: bool) -> bool {
        let lab = &mut self.plugins.lab;
        if !lab.listens(<events::Seeing as Event>::INDEX) {
            return visible;
        }
        lab.sight.push((viewer, target, visible));
        lab.overruled.get(&(viewer, target)).copied().unwrap_or(visible)
    }
    fn show_sight(&mut self, srv: &mut Server) {
        let sight = std::mem::take(&mut self.plugins.lab.sight);
        if sight.is_empty() {
            self.plugins.lab.overruled.clear();
            return;
        }
        let mut event = events::Seeing {
            viewers: sight.iter().map(|s| api::Player(s.0)).collect(),
            targets: sight.iter().map(|s| api::Player(s.1)).collect(),
            visible: sight.iter().map(|s| s.2).collect(),
        };
        self.emit(srv, &mut event);
        let answers = sight.iter().zip(event.visible).filter(|(s, now)| s.2 != *now);
        self.plugins.lab.overruled = answers.map(|(s, now)| ((s.0, s.1), now)).collect();
    }
    /// Tells what lies in the chambers of lockers now.
    fn lab_say_shelves(&mut self, out: &mut Vec<u8>) {
        let mut seen = std::mem::take(&mut self.plugins.lab.seen.shelves);
        let mut changed = Vec::new();
        let lockers = &self.inventory.lockers;
        for l in 0..lockers.count() {
            for (c, now) in (0..).map_while(|c| Some((c, lockers.contents(l, c)?))) {
                let number = (l << 8 | c) as u32;
                let known = seen.entry(number).or_default();
                if *known != now {
                    known.clone_from(&now);
                    changed.push((number, now));
                }
            }
        }
        self.plugins.lab.seen.shelves = seen;
        if !changed.is_empty() {
            say(out, news::SHELVES, &changed);
        }
    }
    /// Tells which items of the map wait for a door now.
    fn lab_say_hidden(&mut self, out: &mut Vec<u8>) {
        let (changes, known) = &mut self.plugins.lab.seen.hidden;
        let distributor = &self.inventory.distributor;
        if std::mem::replace(changes, distributor.changes) == distributor.changes {
            return;
        }
        let new: Vec<_> = distributor.waiting().filter(|w| !known.contains(&w.0)).collect();
        let now = distributor.waiting().map(|w| w.0).collect();
        let gone: Vec<u16> = std::mem::replace(known, now).into_iter().filter(|serial| !known.contains(serial)).collect();
        say(out, news::HIDDEN, &(new, gone));
    }
    /// A pickup lay in a chamber or behind a door until now, where plugins knew it by another serial.
    pub(crate) fn lab_was(&mut self, net: u32, serial: u16) {
        if self.lab_runs() {
            self.plugins.lab.were.push((net, serial));
        }
    }
    /// Whether there are LabAPI plugins.
    pub(crate) fn lab_runs(&self) -> bool {
        self.plugins.lab.host.is_some()
    }
    /// Plugins find the state of an ability in the game's classes, which take it from the same messages as those of the clients.
    pub(crate) fn show_ability(&self, id: u32, index: u8, role: Role, state: &[u8]) {
        /// More than there ever are in a frame. They only pile up if nobody looks.
        const MOST: usize = 4096;
        if self.lab_runs() {
            let mut abilities = self.plugins.lab.abilities.borrow_mut();
            if abilities.len() < MOST {
                abilities.push((id, index, role as i8, state.to_vec()));
            }
        }
    }
    /// Whether a plugin lets somebody use something, who does not have to be near it then.
    pub(crate) fn used_by_plugin(&self) -> bool {
        self.plugins.lab.reaches
    }
    /// Whether a plugin wanted what happens now, so that patches of the game's code have seen it.
    pub(crate) fn lab_knows(&mut self) -> bool {
        std::mem::take(&mut self.plugins.lab.past)
    }
    /// What only LabAPI plugins hear about the event that comes next.
    pub(crate) fn lab_extra(&mut self, more: &impl serde::Serialize) {
        if self.plugins.lab.host.is_some() {
            self.plugins.lab.extra = postcard::to_stdvec(more).unwrap_or_default();
        }
    }
    /// What a LabAPI plugin changed about the event it was just asked about, if that event has no field for it.
    pub(crate) fn lab_answer<T: serde::de::DeserializeOwned>(&mut self) -> Option<T> {
        let back = std::mem::take(&mut self.plugins.lab.back);
        if back.is_empty() { None } else { postcard::from_bytes(&back).ok() }
    }
    /// What a client answers to settings LabAPI plugins made is for the classes of the game that made them.
    pub(crate) fn pass_to_lab(&mut self, srv: &mut Server, player: u32, id: u16, mut rest: sl_mirror::NetworkReader<'_>) {
        if self.plugins.lab.host.is_none() {
            return;
        }
        let mut message = id.to_le_bytes().to_vec();
        message.extend(rest.read_bytes(rest.remaining()).unwrap_or_default());
        self.with_lab(srv, |lab, server| lab.message(api::Player(player), &message, server));
    }
    /// Something changed that LabAPI plugins see and clients do not.
    pub(crate) fn lab_look_again(&mut self) {
        self.plugins.lab.seen.looked = None;
    }
    fn lab_parts(&self) -> Parts {
        let doors = self.doors.list.iter().map(|d| d.primary()).map(|(net, component)| (net, component as u8));
        let gates = self.teslas.gates.iter().map(|g| (g.net_id, g.component as u8));
        [
            doors.collect(),
            self.layout.elevators.iter().map(|e| e.view()).collect(),
            self.generator_views(),
            gates.collect(),
            self.inventory.lockers.views(),
            self.layout.scene.window_views(),
            self.lift_stops().map(|s| s.2).collect(),
            (0..self.light_count()).map(|i| self.light_info(i).0).map(|l| (l.net_id, l.component_index)).collect(),
        ]
    }
    /// Damage as plugins see it. LabAPI's get all of it.
    pub(crate) fn show_damage(&mut self, handler: &DamageHandler) -> Damage {
        if self.plugins.lab.host.is_some() {
            self.plugins.lab.extra = self.damage_bytes(handler);
        }
        handler.describe()
    }
    /// Damage as .NET reads it.
    pub(crate) fn damage_bytes(&self, handler: &DamageHandler) -> Vec<u8> {
        let mut w = NetworkWriter::new();
        handler.write(&mut w, &|hub| self.player_id(hub));
        let attacker = &handler.attacker;
        let source = handler.kind.has_attacker().then_some((attacker.net_id, attacker.role as i8, attacker.life, attacker.unit, &attacker.nickname));
        let judged = (handler.friendly_fire, handler.suicide, handler.force_full_friendly_fire);
        let dealt = (handler.dealt_health, handler.absorbed_ahp, handler.absorbed_hume);
        let all = (handler.damage, handler.hitbox as u8, handler.start_velocity, dealt, judged, handler.kind.hidden(), source, w.as_slice());
        postcard::to_stdvec(&all).unwrap_or_default()
    }
    fn lab_person(&mut self, id: u32, out: &mut Vec<u8>) {
        if let Some(session) = self.sessions.get(&id) {
            let now = Person {
                user: session.user.clone(),
                muted: (session.mutes.blocks(false), session.mutes.blocks(true)),
                group: self.group_name(id),
                permissions: session.permissions,
                kick_power: self.kick_power(id),
                cuffed: self.disarmed_by(id),
                watching: self.deaths.spectating.get(&id).copied(),
                everywhere: session.voice.global,
                wishes: session.settings.spawn.clone(),
                hidden: session.hidden.clone(),
                search: self.searching(id),
            };
            let known = self.plugins.lab.seen.people.entry(id).or_default();
            if *known != now {
                if let (None, Some(_), Some(identity)) = (&known.user, &now.user, &session.identity) {
                    // The words of the central servers on the player, which plugins show to servers of their own.
                    let badge = session.badge.as_ref().map(|b| (&b.token, &b.signature));
                    say(out, news::IDENTITY, &(id, &identity.signed.token, &identity.signed.signature, badge, &identity.pem));
                }
                if known.wishes != now.wishes {
                    say(out, news::WISHES, &(id, &now.wishes));
                }
                if known.search != now.search {
                    say(out, news::SEARCH, &(id, now.search));
                }
                say(out, news::PLAYER, &(id, &now.user, now.muted, session.do_not_track, session.staff, &now.group, now.permissions, now.kick_power, now.cuffed, now.watching, now.everywhere, &now.hidden));
                *known = now;
            }
        }
        if let Some(role) = self.current_role(id) {
            let now = (role.life, role.role);
            if self.plugins.lab.seen.lives.get(&id) != Some(&now) {
                let mut w = NetworkWriter::new();
                role.write_spawn_data(&mut w, false, &[]);
                say(out, news::ROLE, &(id, role.role as i8, role.life, role.reason as u8, role.flags, role.unit, w.as_slice()));
                self.plugins.lab.seen.lives.insert(id, now);
            }
        }
        let known = self.plugins.lab.seen.items.get(&id);
        if let Some(inventory) = self.inventory(id) {
            let items = || inventory.items.iter().map(|(serial, item)| (serial, item.kind as i8, item.reason as u8));
            let ammo = || inventory.ammo.iter().map(|(kind, count)| (*kind as i8, *count));
            if !known.is_some_and(|k| items().eq(k.0.iter().copied()) && ammo().eq(k.1.iter().copied())) {
                let now: Stock = (items().collect(), ammo().collect());
                say(out, news::ITEMS, &(id, &now.0, &now.1));
                self.plugins.lab.seen.items.insert(id, now);
            }
        }
    }
}
