//! The game's side of the plugin API of `sl_plugin`.
//!
//! The game shows its events to the plugins with [`tell!`] and [`ask!`]. Plugins answer with
//! calls: questions run at once on an [`Access`], and changes wait in a queue until the game is
//! done with what it is doing, so no event handler pulls the floor from under its caller.
use crate::{HashMap, World};
use sl_core::Server;
use sl_plugin::{
    abi::Tick,
    api::{self, Player},
    command::{Command, CommandCall, CommandOrigin},
    events::{self as ev, Event},
    host::{Caller, Permitted, Plugins as Host},
};
use std::collections::VecDeque;

mod facility;
mod items;
pub(crate) use items::turn;
mod lab;
pub(crate) use lab::events as more;
pub(crate) use lab::points::{Point, Written};
mod player;
pub(crate) use lab::Console;
#[cfg(test)]
pub(crate) use lab::LAST_ACT;
pub(crate) use player::{finite, fit, point};
mod server;
mod target;
#[cfg(test)]
pub(crate) mod tests;
mod toys;

/// Shows something that happened to the plugins. The fields are only computed for listeners.
macro_rules! tell {
    ($world:expr, $srv:expr, $name:ident { $($fields:tt)* }) => {
        if $world.wants::<sl_plugin::events::$name>() {
            let mut event = sl_plugin::events::$name { $($fields)* };
            $world.emit($srv, &mut event);
        } else {
            $world.unheard();
        }
    };
}
/// Asks the plugins about something that is about to happen. False if one of them objects.
macro_rules! allowed {
    ($world:expr, $srv:expr, $name:ident { $($fields:tt)* }) => {
        !$world.wants::<sl_plugin::events::$name>() || {
            let mut event = sl_plugin::events::$name { allowed: true, $($fields)* };
            $world.emit($srv, &mut event);
            event.allowed
        }
    };
}
/// Like [`allowed!`], for events with fields plugins can change. `None` if one objects.
macro_rules! ask {
    ($world:expr, $srv:expr, $name:ident { $($fields:tt)* }) => {{
        let mut event = sl_plugin::events::$name { allowed: true, $($fields)* };
        if $world.wants::<sl_plugin::events::$name>() {
            $world.emit($srv, &mut event);
        } else {
            $world.unheard();
        }
        event.allowed.then_some(event)
    }};
}
/// Asks about something that may not come to anything. The game tells LabAPI's plugins of that too: `$all` is whether the others
/// hear of it as well, and `$allowed` what the event says at first.
macro_rules! propose {
    ($world:expr, $srv:expr, $all:expr, $allowed:expr, $name:ident { $($fields:tt)* }) => {{
        let all: bool = $all;
        let mut event = sl_plugin::events::$name { allowed: $allowed, $($fields)* };
        $world.propose($srv, &mut event, all);
        event
    }};
}
/// Like [`tell!`], for what only LabAPI's plugins hear of unless `$all`.
macro_rules! tell_more {
    ($world:expr, $srv:expr, $all:expr, $name:ident { $($fields:tt)* }) => {{
        let all: bool = $all;
        if all && $world.wants::<sl_plugin::events::$name>() || $world.lab_wants::<sl_plugin::events::$name>() {
            let mut event = sl_plugin::events::$name { $($fields)* };
            $world.propose($srv, &mut event, all);
        } else {
            $world.unheard();
        }
    }};
}

/// Like [`tell!`] and [`ask!`], for what LabAPI's plugins hear of in another place or in another way.
macro_rules! tell_others {
    ($world:expr, $srv:expr, $name:ident { $($fields:tt)* }) => {
        $world.emit_to_others($srv, &mut sl_plugin::events::$name { $($fields)* })
    };
}
macro_rules! ask_others {
    ($world:expr, $srv:expr, $name:ident { $($fields:tt)* }) => {{
        let mut event = sl_plugin::events::$name { allowed: true, $($fields)* };
        $world.emit_to_others($srv, &mut event);
        event.allowed.then_some(event)
    }};
}

/// The same for the events that only LabAPI plugins know.
macro_rules! lab_tell {
    ($world:expr, $srv:expr, $name:ident { $($fields:tt)* }) => {
        if $world.wants::<crate::plugins::more::$name>() {
            let mut event = crate::plugins::more::$name { $($fields)* };
            $world.emit($srv, &mut event);
        } else {
            $world.unheard();
        }
    };
}
macro_rules! lab_ask {
    ($world:expr, $srv:expr, $name:ident { $($fields:tt)* }) => {{
        let mut event = crate::plugins::more::$name { allowed: true, $($fields)* };
        if $world.wants::<crate::plugins::more::$name>() {
            $world.emit($srv, &mut event);
        } else {
            $world.unheard();
        }
        event.allowed.then_some(event)
    }};
}

pub(crate) mod rules;
// Needs the macros above.
mod watch;

/// How many changes and events one frame runs. Plugins that answer their own events would
/// never let it end otherwise.
const JOBS: usize = 20_000;
/// PlayerPermissions.ServerConsoleCommands.
const CONSOLE_COMMANDS: u64 = 1 << 16;

enum Job {
    /// A change a plugin asked for, with its arguments.
    Change(u32, Vec<u8>),
    /// One a LabAPI plugin asked for during a question. See [`World::plugins_first`].
    Asked(u32, Vec<u8>),
    /// An event that could not be shown when it happened.
    Event(usize, Vec<u8>),
    /// An event LabAPI plugins see once the game is done with what caused it.
    Lab(usize, Vec<u8>),
}

impl Job {
    fn changes(&self) -> bool {
        matches!(self, Job::Change(..) | Job::Asked(..))
    }
}

impl Plugins {
    /// The events LabAPI plugins have not seen yet. What waits for the end of a question goes on waiting.
    fn untold(&mut self) -> Vec<(usize, Vec<u8>)> {
        let told = |job: &Job| matches!(job, Job::Lab(event, _) if *event != lab::lines::LATER);
        if !self.queue.iter().any(told) {
            return Vec::new();
        }
        let (mut events, mut rest) = (Vec::new(), VecDeque::with_capacity(self.queue.len()));
        for job in self.queue.drain(..) {
            match job {
                Job::Lab(event, data) if event != lab::lines::LATER => events.push((event, data)),
                job => rest.push_back(job),
            }
        }
        self.queue = rest;
        events
    }
}

#[derive(Default)]
pub(crate) struct Plugins {
    /// Absent while it runs a handler.
    host: Option<Box<dyn Host>>,
    listened: Vec<bool>,
    commands: Vec<Command>,
    permitted: Option<Permitted>,
    queue: VecDeque<Job>,
    round: u32,
    /// What players did in the last frame, for the events about changes of it.
    seen: HashMap<u32, watch::Seen>,
    facility: watch::Facility,
    /// Where the dummies plugins control walk to, in metres per second.
    walks: HashMap<u32, [f32; 2]>,
    lab: lab::Lab,
    pub(crate) rules: rules::Rules,
}
impl Plugins {
    /// What the next round keeps.
    /// The configuration files were read again, or changed.
    /// Whether a plugin decides which groups there are.
    pub(crate) fn groups_given(&self) -> bool {
        self.lab.groups_given()
    }
    pub(crate) fn files_changed(&mut self) {
        self.lab.reread = true;
    }
    pub fn carry(&mut self) -> Self {
        Self {
            host: self.host.take(),
            listened: std::mem::take(&mut self.listened),
            commands: std::mem::take(&mut self.commands),
            permitted: self.permitted.take(),
            round: self.round + 1,
            lab: self.lab.carry(),
            rules: rules::Rules { idle_paused: false, friendly_fire: None, ..std::mem::take(&mut self.rules) },
            ..Default::default()
        }
    }
}

/// Somebody who wants to join.
#[derive(Clone, Debug, Default)]
pub struct Applicant {
    pub user_id: String,
    pub ip: String,
    pub country: String,
    /// Whether there is a slot.
    pub fits: bool,
    /// Whether the whitelist lets him in.
    pub listed: bool,
    /// What the central servers signed: until when it is valid, the rights, and the signature.
    pub expiration: i64,
    pub flags: u8,
    pub signature: Vec<u8>,
    /// The request itself, and where the part begins that plugins may read.
    pub address: String,
    pub data: Vec<u8>,
    pub position: u32,
}
/// What the plugins say to that.
#[derive(Clone, Debug, PartialEq)]
pub enum Welcome {
    Yes,
    Full,
    No(String),
    /// A refusal as it goes to the client, repeated until it arrives or sent only once.
    Refused { data: Vec<u8>, at_once: bool },
}

/// Answers the calls of plugins.
pub(crate) struct Access<'a> {
    pub world: &'a mut World,
    pub srv: &'a mut Server,
}
impl api::Host for Access<'_> {}
impl Caller for Access<'_> {
    fn call(&mut self, id: u32, args: &[u8], out: &mut Vec<u8>) -> bool {
        match api::is_change(id) {
            Some(true) => {
                self.world.plugins.queue.push_back(Job::Change(id, args.to_vec()));
                true
            }
            Some(false) => api::dispatch(self, id, args, out),
            None => false,
        }
    }
}

impl World {
    fn tick(&self, srv: &Server) -> Tick {
        Tick { now: srv.local_time(), round: self.plugins.round }
    }
    /// Lets the plugins do something. `None` while one of them already does.
    fn with_plugins<T>(&mut self, srv: &mut Server, f: impl FnOnce(&mut dyn Host, &mut dyn Caller) -> T) -> Option<T> {
        let mut host = self.plugins.host.take()?;
        let result = f(&mut *host, &mut Access { world: self, srv });
        self.plugins.host = Some(host);
        Some(result)
    }

    /// Loads the plugins.
    pub fn start_plugins(&mut self, srv: &mut Server, host: Box<dyn Host>) {
        self.plugins.host = Some(host);
        self.reload_plugins(srv);
    }
    /// Stops the plugins and loads what is in the folders now.
    pub(crate) fn reload_plugins(&mut self, srv: &mut Server) {
        let tick = self.tick(srv);
        self.with_plugins(srv, |host, server| host.reload(tick, server));
        self.refresh_listeners();
        self.run_plugin_jobs(srv);
    }
    pub(crate) fn refresh_listeners(&mut self) {
        if let Some(host) = &self.plugins.host {
            self.plugins.listened = host.listened();
            self.plugins.commands = host.commands();
            self.plugins.permitted = Some(host.permissions());
        }
    }
    /// The process is about to end.
    pub fn stop_plugins(&mut self, srv: &mut Server) {
        tell!(self, srv, ServerShutdown {});
        self.run_plugin_jobs(srv);
        self.with_plugins(srv, |host, server| host.stop(server));
        self.stop_lab(srv);
        self.refresh_listeners();
        self.run_plugin_jobs(srv);
    }
    /// Whether a plugin wants to see who asks to join.
    pub fn plugins_ask_who_joins(&self) -> bool {
        self.wants::<ev::PlayerPreAuthenticating>()
    }
    /// Asks the plugins about somebody who wants to join.
    pub fn may_join(&mut self, srv: &mut Server, who: &Applicant) -> Welcome {
        const INDEX: usize = ev::PlayerPreAuthenticating::INDEX;
        let lab = self.plugins.lab.listens(INDEX);
        if lab {
            let more = (who.fits, who.listed, who.expiration, who.flags, &who.signature, &who.address, &who.data, who.position);
            self.plugins.lab.extra = postcard::to_stdvec(&more).unwrap_or_default();
        }
        let mut event = ev::PlayerPreAuthenticating {
            user_id: who.user_id.clone(),
            ip_address: who.ip.clone(),
            country: who.country.clone(),
            reason: "You are not allowed to join this server.".into(),
            allowed: true,
        };
        // On a full server only LabAPI's plugins are asked, which can let somebody in all the same.
        let others = self.plugins.listened.get_mut(INDEX).filter(|_| !who.fits).map(std::mem::take);
        self.plugins.lab.back.clear();
        self.emit(srv, &mut event);
        if let Some(others) = others {
            self.plugins.listened[INDEX] = others;
        }
        let back = std::mem::take(&mut self.plugins.lab.back);
        let (fits, refused) = postcard::from_bytes::<(bool, Option<(Vec<u8>, bool)>)>(&back).unwrap_or((who.fits, None));
        match refused {
            Some((data, at_once)) => Welcome::Refused { data, at_once },
            None if !event.allowed => Welcome::No(event.reason),
            None if fits => Welcome::Yes,
            None => Welcome::Full,
        }
    }
    pub(crate) fn describe_plugins(&mut self, srv: &mut Server) -> String {
        let own = self.plugins.host.as_ref().map(|h| h.describe());
        let lab = self.describe_lab(srv).filter(|text| !text.is_empty());
        let parts: Vec<_> = own.into_iter().chain(lab).collect();
        if parts.is_empty() { "This server runs without plugins.".into() } else { parts.join("\n") }
    }

    /// Nobody listens to an event, so what was prepared for it must not come with the next one.
    #[inline]
    pub(crate) fn unheard(&mut self) {
        self.plugins.lab.extra.clear();
        self.plugins.lab.back.clear();
    }
    /// Whether a plugin listens to an event.
    pub(crate) fn wants<E: Event>(&self) -> bool {
        self.plugins.listened.get(E::INDEX).copied().unwrap_or(false) || self.plugins.lab.listens(E::INDEX)
    }
    /// Whether a LabAPI plugin does.
    pub(crate) fn lab_wants<E: Event>(&self) -> bool {
        self.plugins.lab.listens(E::INDEX)
    }
    /// Shows an event to LabAPI's plugins, and to the others only if it is for `all`.
    pub(crate) fn propose<E: Event>(&mut self, srv: &mut Server, event: &mut E, all: bool) {
        if all && self.wants::<E>() {
            return self.emit(srv, event);
        }
        if !self.lab_wants::<E>() {
            return self.unheard();
        }
        let others = self.plugins.listened.get_mut(E::INDEX).map(std::mem::take);
        self.emit(srv, event);
        if let (Some(others), Some(listened)) = (others, self.plugins.listened.get_mut(E::INDEX)) {
            *listened |= others;
        }
    }
    /// Shows an event to all plugins but LabAPI's.
    pub(crate) fn emit_to_others<E: Event>(&mut self, srv: &mut Server, event: &mut E) {
        self.unheard();
        if self.plugins.listened.get(E::INDEX) != Some(&true) {
            return;
        }
        let Ok(mut data) = postcard::to_stdvec(event) else { return };
        let asked = self.with_plugins(srv, |host, server| host.emit(E::INDEX, &mut data, server)).is_some();
        if let Some((changed, _)) = postcard::take_from_bytes(&data).ok().filter(|_| asked && E::MUTABLE) {
            *event = changed;
        }
    }
    /// Shows an event to the plugins and takes over what they changed.
    pub(crate) fn emit<E: Event>(&mut self, srv: &mut Server, event: &mut E) {
        // What only LabAPI plugins see comes after the event.
        let extra = std::mem::take(&mut self.plugins.lab.extra);
        self.plugins.lab.back.clear();
        let Ok(mut data) = postcard::to_stdvec(event) else { return };
        let mut asked = false;
        if self.plugins.listened.get(E::INDEX) == Some(&true) {
            asked = self.with_plugins(srv, |host, server| host.emit(E::INDEX, &mut data, server)).is_some();
        }
        if self.plugins.lab.listens(E::INDEX) {
            let known = data.len();
            data.extend(extra);
            if E::MUTABLE {
                // What was added is no answer.
                if !self.ask_lab(srv, E::INDEX, &mut data) {
                    data.truncate(known);
                }
                asked = true;
            } else {
                self.plugins.queue.push_back(Job::Lab(E::INDEX, data));
                return;
            }
        }
        if asked && E::MUTABLE {
            if let Ok((changed, rest)) = postcard::take_from_bytes(&data) {
                *event = changed;
                self.plugins.lab.back = rest.to_vec();
            }
        }
    }
    /// Shows an event later in the frame, for places without a [`Server`] at hand.
    pub(crate) fn tell_later<E: Event>(&mut self, event: impl FnOnce(&World) -> E) {
        if self.wants::<E>() {
            if let Ok(data) = postcard::to_stdvec(&event(self)) {
                if self.plugins.listened.get(E::INDEX) == Some(&true) {
                    self.plugins.queue.push_back(Job::Event(E::INDEX, data.clone()));
                }
                if self.plugins.lab.listens(E::INDEX) {
                    self.plugins.queue.push_back(Job::Lab(E::INDEX, data));
                }
            }
        }
    }

    /// Makes the changes plugins asked for.
    pub(crate) fn run_plugin_jobs(&mut self, srv: &mut Server) {
        for _ in 0..JOBS {
            let Some(job) = self.plugins.queue.pop_front() else { return };
            match job {
                Job::Change(id, args) | Job::Asked(id, args) => self.run_change(srv, id, &args),
                Job::Event(index, mut data) => {
                    self.with_plugins(srv, |host, server| host.emit(index, &mut data, server));
                }
                Job::Lab(index, data) => {
                    // What plugins do about this happens at once, but nothing that waits behind it does.
                    let mut rest = std::mem::take(&mut self.plugins.queue);
                    self.tell_lab(srv, index, data);
                    if self.plugins.queue.is_empty() {
                        self.plugins.queue = rest;
                    } else {
                        self.plugins.queue.append(&mut rest);
                    }
                }
            }
        }
        tracing::warn!("Plugins asked for more than {JOBS} changes in one frame. {} have to wait.", self.plugins.queue.len());
    }
    fn run_change(&mut self, srv: &mut Server, id: u32, args: &[u8]) {
        if lab::is_act(id) {
            self.lab_act(srv, id, args, &mut Vec::new());
        } else {
            api::dispatch(&mut Access { world: self, srv }, id, args, &mut Vec::new());
        }
        srv.use_net_id(None);
    }
    /// How many changes wait, for [`Self::plugins_first`].
    pub(crate) fn plugin_jobs(&self) -> usize {
        self.plugins.queue.iter().filter(|job| job.changes()).count()
    }
    /// What LabAPI plugins change during a question happens at once in the game, and counts for what comes next: who loses his
    /// items while he dies does not drop them. Here changes wait until the game is done with what it does. For a question with
    /// `known` changes before it, this does those that are only about what somebody has and is. The first one of another kind waits,
    /// and all behind it.
    pub(crate) fn plugins_first(&mut self, srv: &mut Server, known: usize) {
        let mut changes = self.plugins.queue.iter().enumerate().filter(|(_, job)| job.changes());
        let Some(from) = changes.nth(known).map(|(i, _)| i) else { return };
        let new = self.plugins.queue.iter().skip(from);
        let count = new.take_while(|job| matches!(job, Job::Asked(id, args) if lab::comes_first(self, *id, args))).count();
        if self.plugins.lab.too_deep() {
            return;
        }
        let now: Vec<Job> = self.plugins.queue.drain(from..from + count).collect();
        for job in now {
            if let Job::Asked(id, args) = job {
                self.deeper(|world| world.run_change(srv, id, &args));
            }
        }
    }
    /// The last thing of a frame.
    pub(crate) fn update_plugins(&mut self, srv: &mut Server, dt: f32) {
        if self.plugins.host.is_none() && self.plugins.lab.host.is_none() {
            return;
        }
        self.watch_players(srv);
        self.watch_facility(srv);
        self.walk_dummies(srv, dt);
        tell!(self, srv, ServerTick { delta: dt });
        let tick = self.tick(srv);
        self.with_plugins(srv, |host, server| host.tick(tick, server));
        self.run_plugin_jobs(srv);
        if self.plugins.lab.host.is_some() {
            self.tick_lab(srv, dt);
            self.run_plugin_jobs(srv);
        }
    }
    /// The round is over. What plugins still asked for happens before everything goes away.
    pub(crate) fn plugins_round_restarted(&mut self, srv: &mut Server) {
        tell!(self, srv, RoundRestarted {});
        self.run_plugin_jobs(srv);
    }

    /// Runs a command, which plugins can see, change, replace or answer. `run` looks for the
    /// game's own commands.
    pub(crate) fn run_command(
        &mut self,
        srv: &mut Server,
        player: Option<u32>,
        (origin, console): (CommandOrigin, Console),
        name: &str,
        args: &[&str],
        run: impl FnOnce(&mut World, &mut Server, &str, &[&str]) -> Option<(bool, String)>,
    ) -> Option<(bool, String)> {
        let player = player.map(Player);
        let owned = |args: &[&str]| args.iter().map(|a| a.to_string()).collect::<Vec<_>>();
        let (mut name, mut args) = (name.to_owned(), owned(args));
        if self.wants::<ev::CommandExecuting>() {
            self.plugins.lab.extra = vec![console as u8];
            let asked = ask!(self, srv, CommandExecuting { player, origin, name, args });
            let Some(asked) = asked else {
                return Some((false, "A plugin stopped this command.".into()));
            };
            (name, args) = (asked.name, asked.args);
        }
        let own = self.plugins_command(srv, player, origin, &name, &args);
        let result = own.or_else(|| self.plugin_command(srv, player, (origin, console), &name, &args)).or_else(|| {
            let args: Vec<&str> = args.iter().map(String::as_str).collect();
            self.lab_reads_lists(srv, &args);
            let result = run(self, srv, &name, &args);
            self.lab_forgets_lists();
            result
        });
        let (success, response) = result?;
        let mut event = ev::CommandExecuted { player, origin, name, args, success, response };
        if self.wants::<ev::CommandExecuted>() {
            self.plugins.lab.extra = vec![console as u8];
            self.emit(srv, &mut event);
            event.success = self.lab_answer().unwrap_or(event.success);
        }
        Some((event.success, event.response))
    }
    fn plugin_command(
        &mut self,
        srv: &mut Server,
        player: Option<Player>,
        (origin, console): (CommandOrigin, Console),
        name: &str,
        args: &[String],
    ) -> Option<(bool, String)> {
        let client = origin == CommandOrigin::ClientConsole;
        let Some(index) = self.plugins.commands.iter().position(|c| c.matches(name, client)) else {
            let call = CommandCall { player, origin, name: name.into(), args: args.to_vec() };
            return self.lab_command(srv, console, &call);
        };
        if let Some(needed) = self.plugins.commands[index].required_permission() {
            // Whoever is on a query connection has no group, only permissions of the game.
            let permitted = match player {
                Some(Player(id)) => self.plugin_permission(id, needed),
                None => self.sender_permissions(None) & CONSOLE_COMMANDS != 0,
            };
            if !permitted {
                return Some((false, format!("You don't have the permission {needed}.")));
            }
        }
        let call = CommandCall { player, origin, name: name.into(), args: args.to_vec() };
        let result = self.with_plugins(srv, |host, server| host.command(index, &call, server))?;
        Some(match result {
            Ok(text) => (true, text),
            Err(text) => (false, text),
        })
    }
    /// `plugins` and `plugins reload`.
    fn plugins_command(
        &mut self,
        srv: &mut Server,
        player: Option<Player>,
        origin: CommandOrigin,
        name: &str,
        args: &[String],
    ) -> Option<(bool, String)> {
        if origin == CommandOrigin::ClientConsole || !["plugins", "pl"].iter().any(|n| n.eq_ignore_ascii_case(name)) {
            return None;
        }
        if self.sender_permissions(player.map(|p| p.0)) & CONSOLE_COMMANDS == 0 {
            return Some((false, "You don't have permissions to execute this command.\nRequired permission: ServerConsoleCommands".into()));
        }
        Some(match args.first().map(|a| a.to_ascii_lowercase()).as_deref() {
            None => (true, self.describe_plugins(srv)),
            Some("reload") if self.plugins.host.is_some() => {
                self.reload_plugins(srv);
                (true, format!("Plugins reloaded.\n{}", self.describe_plugins(srv)))
            }
            Some("reload") => (false, self.describe_plugins(srv)),
            Some(_) => (false, "Usage: plugins [reload]".into()),
        })
    }
    /// The commands of plugins for the Remote Admin panel or for the consoles of players.
    pub(crate) fn plugin_commands(&self, client: bool) -> Vec<&Command> {
        let own = self.plugins.commands.iter().filter(|c| if client { c.audiences().1 } else { c.audiences().0 });
        let lab = &self.plugins.lab.commands[if client { Console::Client } else { Console::RemoteAdmin } as usize];
        own.chain(lab.iter().filter(|c| c.required_permission() != Some(lab::PATCHED))).collect()
    }
    /// The commands of plugins at the end of `help`.
    pub(crate) fn plugin_command_list(&self, client: bool) -> String {
        let mut list = String::new();
        for command in self.plugin_commands(client) {
            let (name, aliases, description, _) = command.describe();
            list += &format!("\n{name} - {description}");
            if !aliases.is_empty() {
                list += &format!(" - Aliases: {}", aliases.join(", "));
            }
        }
        if list.is_empty() { list } else { format!("\nCommands of plugins:{list}") }
    }
    /// `help` of a command of a plugin.
    pub(crate) fn plugin_help(&self, name: &str, client: bool) -> Option<String> {
        let (name, aliases, description, usage) = self.plugin_commands(client).into_iter().find(|c| c.matches(name, client))?.describe();
        let mut text = format!("{name} - {description}");
        if !usage.is_empty() {
            text += &format!("\nUsage: {name} {usage}");
        }
        if !aliases.is_empty() {
            text += &format!("\nAliases: {}", aliases.join(", "));
        }
        Some(text)
    }
    /// Whether `permissions.toml` allows something to a player.
    pub(crate) fn plugin_permission(&self, id: u32, permission: &str) -> bool {
        let group = self.group_name(id);
        self.plugins.permitted.as_ref().is_some_and(|p| p(group.as_deref(), permission))
    }
}
