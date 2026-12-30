//! Methods of the game that plugins patch. The server does what they do without them, so it asks what the patches say about it at the same point.
//! The other half is `dotnet/Bridge/Game/Points.cs`, which also knows which methods these are. Nothing is asked unless a plugin patched one of them.
use super::*;
use crate::roles::Team;
use serde::{de::DeserializeOwned, Serialize};

/// Where the numbers for these begin among those of the events.
pub(super) const FIRST: usize = 1 << 21;
#[cfg(test)]
pub(crate) fn number(point: Point) -> usize {
    FIRST + point as usize
}

macro_rules! points {
    ($($(#[$doc:meta])* $name:ident,)*) => {
        /// Everything the server asks about, in the order of `Points.cs`.
        #[derive(Clone, Copy, Debug, PartialEq)]
        #[repr(u8)]
        pub(crate) enum Point { $($(#[$doc])* $name,)* }
        #[cfg(test)]
        const NAMES: &[&str] = &[$(stringify!($name),)*];
    };
}
points! {
    /// What a bullet meets, before it does any damage.
    Prescan,
    /// The Remote Admin configuration was read again.
    AdminConfig,
    /// The title of the player list, now and then and by the command.
    Title,
    TitleCommand,
    /// The players a command is for.
    PlayerLists,
    /// The Remote Admin panel wants to know something.
    AdminData,
    /// A client may load the map.
    Authenticated,
    /// Who sees whom, and what role he takes others for.
    Sight,

    /// A medkit and the like does what it does.
    Consumed,
    /// SCP-1344 was torn off.
    Goggles,
    /// A Micro H.I.D. blows up, or has another charge than before.
    MicroExplodes,
    MicroEnergy,
    /// How long SCP-268 needs before somebody can put it on again.
    HatCooldown,
    /// Somebody threw a projectile, or dropped an item.
    Thrown,
    Dropped,
    /// SCP-1509 killed somebody, and brings somebody else back.
    BladeKill,
    BladeRevives,
    /// The server filled the lockers.
    Lockers,
    Achieved,
    /// Whom the warhead kills.
    Detonated,
    /// SCP-939 may hear a step.
    Footstep,
    /// How long it takes to pick something up, and whether somebody may.
    SearchTime,
    MayPickUp,
    /// How much damage it is in the end.
    Damage,
    /// Whom SCP-3114 can strangle.
    Strangle,
    Flashed,
    /// CASSIE tells of the end of an SCP.
    Terminated,
    /// Whether a door opens for somebody.
    DoorOpens,
    /// What becomes of a voice at its speaker, and at those who hear it.
    VoiceSent,
    VoiceHeard,
    /// Everybody gets a role at the start of a round.
    Roles,
    /// The time until the dead man's switch goes on.
    Deadman,
    /// A unit gets its name.
    Unit,
    /// The server shows somebody a hint of its own.
    Hint,
    /// Something a shot hit takes damage.
    Struck,
    /// A Jailbird was used, so it may look worse now.
    Wear,
    /// What plugins wrote into a grenade that goes off, and into the Jailbird or SCP-1509 somebody strikes with.
    Blast,
    Swing,
    /// Whether a vase that somebody drops is open.
    Primed,
    /// FpcServerPositionDistributor.RoleSyncEvent: the roles somebody is shown others with.
    Posing,
}

impl World {
    /// Whether plugins patched something that belongs to a point.
    #[inline]
    pub(crate) fn patched(&self, point: Point) -> bool {
        self.plugins.lab.points >> point as u8 & 1 != 0
    }
    /// What the patches say about something that is about to happen. `None` if they say nothing.
    pub(crate) fn ask_patches<T: DeserializeOwned>(&mut self, srv: &mut Server, point: Point, about: &impl Serialize) -> Option<T> {
        if !self.patched(point) {
            return None;
        }
        let mut data = postcard::to_stdvec(about).ok()?;
        self.ask_lab(srv, FIRST + point as usize, &mut data).then(|| postcard::from_bytes(&data).ok()).flatten()
    }
    /// Whether the patches let something happen.
    pub(crate) fn patches_allow(&mut self, srv: &mut Server, point: Point, about: &impl Serialize) -> bool {
        self.ask_patches(srv, point, about).unwrap_or(true)
    }
    /// What the patches make of an answer the server has. The same if nobody patched the method that gives it.
    pub(crate) fn patched_answer<T: Serialize + DeserializeOwned>(&mut self, srv: &mut Server, point: Point, about: &impl Serialize, own: T) -> T {
        if !self.patched(point) {
            return own;
        }
        self.ask_patches(srv, point, &(about, &own)).unwrap_or(own)
    }
    /// Does something that patches come before and after. They can keep it from happening.
    pub(crate) fn between_patches(&mut self, srv: &mut Server, point: Point, about: &impl Serialize, what: impl FnOnce(&mut World, &mut Server) + 'static) {
        if !self.patched(point) {
            return what(self, srv);
        }
        let outer = self.plugins.lab.next.replace(Box::new(what));
        let answered = self.ask_patches::<bool>(srv, point, about);
        // Without an answer nobody had anything to say about it.
        if let Some(what) = std::mem::replace(&mut self.plugins.lab.next, outer).filter(|_| answered.is_none()) {
            what(self, srv);
        }
    }
    /// Shows the patches something the server has just done.
    pub(crate) fn patches_see(&mut self, srv: &mut Server, point: Point, about: &impl Serialize) {
        self.ask_patches::<()>(srv, point, about);
    }
    /// The patches let it happen now.
    pub(super) fn lab_goes_on(&mut self, srv: &mut Server) {
        if let Some(what) = self.plugins.lab.next.take() {
            what(self, srv);
        }
    }
    /// What the patches make of the damage somebody takes, after everything that makes it more or less.
    pub(crate) fn patched_damage(&mut self, srv: &mut Server, id: u32, handler: &mut DamageHandler) {
        if self.patched(Point::Damage) {
            let bytes = self.damage_bytes(handler);
            handler.damage = crate::plugins::finite(self.patched_answer(srv, Point::Damage, &(id, bytes), handler.damage)).max(0.);
        }
    }
    /// Shows the patches something that happened, as soon as the game is done with what caused it.
    pub(crate) fn tell_patches(&mut self, point: Point, about: &impl Serialize) {
        if self.patched(point) {
            if let Ok(data) = postcard::to_stdvec(about) {
                self.plugins.queue.push_back(Job::Lab(FIRST + point as usize, data));
            }
        }
    }

    /// Finds out whom a command with these arguments is for, if plugins read such lists in their own way. [`World::ra_targets`] looks there first.
    pub(crate) fn lab_reads_lists(&mut self, srv: &mut Server, args: &[&str]) {
        self.plugins.lab.lists.clear();
        if !self.patched(Point::PlayerLists) || args.is_empty() {
            return;
        }
        // A list can only be one of the first arguments.
        for from in 0..args.len().min(2) {
            let list = self.ask_patches::<Option<(Vec<u32>, Vec<String>)>>(srv, Point::PlayerLists, &(args, from as u8));
            if let Some(Some(list)) = list {
                self.plugins.lab.lists.push((args[from..].join(" "), list));
            }
        }
    }
    /// Whom these arguments mean, if a plugin said so.
    pub(crate) fn lab_list(&self, args: &[&str]) -> Option<(Vec<u32>, Vec<String>)> {
        if self.plugins.lab.lists.is_empty() {
            return None;
        }
        let whole = args.join(" ");
        let (mut ids, rest) = self.plugins.lab.lists.iter().find(|l| l.0 == whole).map(|l| l.1.clone())?;
        // The game's objects on the side of .NET go a moment after the players.
        ids.retain(|id| self.sessions.get(id).is_some_and(|s| s.user.is_some()));
        Some((ids, rest))
    }
    pub(crate) fn lab_forgets_lists(&mut self) {
        self.plugins.lab.lists.clear();
    }

    /// Whether plugins say who sees whom, or did so until now.
    pub(crate) fn lab_watches(&self) -> bool {
        self.patched(Point::Sight) || !self.plugins.lab.sights.is_empty()
    }
    /// Lets the patches decide who sees whom, for as many of these players as they get to in the time they may take. For the others what they said last goes on.
    pub(crate) fn lab_looks_around(&mut self, srv: &mut Server, receivers: Vec<u32>) {
        if !self.patched(Point::Sight) {
            self.plugins.lab.sights.clear();
            return;
        }
        let frame = srv.frame();
        let sights = &self.plugins.lab.sights;
        // Those whose turn was the longest ago come first.
        let mut waiting: Vec<(u64, u32)> = receivers.into_iter().map(|id| (sights.get(&id).map_or(0, |s| s.next), id)).filter(|w| w.0 <= frame).collect();
        waiting.sort_unstable();
        let ids: Vec<u32> = waiting.into_iter().map(|w| w.1).collect();
        if ids.is_empty() {
            return;
        }
        let Some(said) = self.ask_patches::<Vec<(u32, Option<Vec<Seen1>>)>>(srv, Point::Sight, &ids) else { return };
        for (receiver, others) in said {
            // If they leave it to the server, they are not asked in every frame.
            let next = frame + if others.is_some() { 1 } else { 30 };
            let others = others.map(|o| o.into_iter().map(|(id, visible, role)| (id, (visible, Role::from_i8(role)))).collect());
            self.plugins.lab.sights.insert(receiver, Sight { next, others });
        }
    }
    /// What plugins said about whom a player sees.
    pub(crate) fn take_sight(&mut self, receiver: u32) -> Option<Sight> {
        if self.plugins.lab.sights.is_empty() {
            return None;
        }
        self.plugins.lab.sights.remove(&receiver)
    }
    pub(crate) fn keep_sight(&mut self, receiver: u32, sight: Sight) {
        self.plugins.lab.sights.insert(receiver, sight);
    }

    /// `NetworkManager.OnServerAuthenticated`: whether the client goes on to the map at once.
    pub(crate) fn lab_admits(&mut self, srv: &mut Server, conn: sl_core::ConnId) -> bool {
        let Some(address) = srv.connection(conn).map(|c| (c.address(), c.addr.to_string())) else { return true };
        self.patches_allow(srv, Point::Authenticated, &(conn, address.0, address.1))
    }
    /// The clients that may go on now after a plugin let them wait.
    pub(crate) fn lab_admitted(&mut self) -> Vec<sl_core::ConnId> {
        std::mem::take(&mut self.plugins.lab.admitted)
    }
}

/// Numbers and curves plugins wrote into an object, one after the other. The bridge only sends them if they are not the usual ones.
pub(crate) struct Written(std::vec::IntoIter<f32>);
impl From<Vec<f32>> for Written {
    fn from(numbers: Vec<f32>) -> Self {
        Self(numbers.into_iter())
    }
}
impl Written {
    pub(crate) fn number(&mut self) -> f32 {
        crate::plugins::finite(self.0.next().unwrap_or(0.)).clamp(-1e6, 1e6)
    }
    pub(crate) fn numbers<const N: usize>(&mut self) -> [f32; N] {
        std::array::from_fn(|_| self.number())
    }
    /// The keys of a curve after their number. Where a tangent is infinite the curve steps.
    pub(crate) fn curve(&mut self) -> crate::templates::Curve {
        let count = self.number().clamp(0., 256.) as usize;
        let mut keys: Vec<_> = (0..count)
            .map(|_| {
                let (time, value) = (self.number(), self.number());
                let mut tangent = || self.0.next().filter(|t| t.is_finite());
                (time, value, tangent(), tangent())
            })
            .collect();
        keys.sort_by(|a, b| a.0.total_cmp(&b.0));
        keys
    }
}
impl World {
    /// What plugins wrote into an object of the game. `None` if that is what it always holds.
    pub(crate) fn written(&mut self, srv: &mut Server, point: Point, id: u32) -> Option<Written> {
        self.ask_patches::<Vec<f32>>(srv, point, &id).filter(|w| !w.is_empty()).map(Written::from)
    }
}

/// What the patches of plugins make of a player.
#[derive(Clone, Default)]
pub(super) struct Traits {
    /// Inventory.StaminaUsageMultiplier and SprintingDisabled.
    stamina: Option<f32>,
    exhausted: Option<bool>,
    /// The team the game takes him for.
    team: Option<Team>,
    /// InventoryLimits.GetCategoryLimit.
    limits: [Option<i8>; 10],
    /// WaveSpawner.CanBeSpawned and Scp049ResurrectAbility.IsSpawnableSpectator.
    spawnable: Option<bool>,
    revivable: Option<bool>,
}
/// The numbers of [`Traits`], like in `dotnet/Bridge/Game/Values.cs`.
mod trait_ids {
    pub const STAMINA: u8 = 0;
    pub const EXHAUSTED: u8 = 1;
    pub const TEAM: u8 = 2;
    pub const LIMITS: u8 = 3;
    pub const SPAWNABLE: u8 = 13;
    pub const REVIVABLE: u8 = 14;
}
impl World {
    pub(super) fn tune_player(&mut self, id: u32, which: u8, value: Option<f32>) {
        if !self.sessions.contains_key(&id) {
            return;
        }
        let value = value.filter(|v| v.is_finite());
        let role = self.current_role(id).map_or(Role::None, |r| r.role);
        let limit = which.checked_sub(trait_ids::LIMITS).filter(|c| *c < 10).map(|c| (c, self.usual_category_limit(id, c)));
        let traits = self.plugins.lab.traits.entry(id).or_default();
        match which {
            trait_ids::STAMINA => traits.stamina = value.map(|v| v.clamp(0., 1e3)),
            trait_ids::EXHAUSTED => traits.exhausted = value.map(|v| v != 0.),
            trait_ids::SPAWNABLE => traits.spawnable = value.map(|v| v != 0.),
            trait_ids::REVIVABLE => traits.revivable = value.map(|v| v != 0.),
            trait_ids::TEAM => traits.team = value.and_then(|v| Team::from_index(v.clamp(0., 255.) as usize)).filter(|t| *t != role.team()),
            _ => {
                let Some((category, usual)) = limit else { return };
                if let Some(limit) = traits.limits.get_mut(usize::from(category)) {
                    *limit = value.map(|v| v.clamp(-128., 127.) as i8).filter(|v| *v != usual);
                }
            }
        }
    }
    /// The channel in which a listener hears somebody, for whom it would be `own`.
    pub(crate) fn patched_voice(&mut self, srv: &mut Server, from: u32, to: u32, channel: u8, own: u8) -> u8 {
        // There are many of them, and they do not change much from one to the next.
        let (key, now) = ((from, to, channel, own), srv.local_time());
        if let Some(&(_, heard)) = self.plugins.lab.heard.get(&key).filter(|h| h.0 > now) {
            return heard;
        }
        let heard = self.patched_answer(srv, Point::VoiceHeard, &(to, from, channel), own);
        self.plugins.lab.heard.insert(key, (now + 0.25, heard));
        heard
    }
    pub(crate) fn lab_left(&mut self, id: u32) {
        self.plugins.lab.heard.retain(|k, _| k.0 != id && k.1 != id);
        self.plugins.lab.traits.remove(&id);
        self.plugins.lab.sights.remove(&id);
    }
    fn traits(&self, id: u32) -> Option<&Traits> {
        self.plugins.lab.traits.get(&id)
    }
    /// The team plugins want somebody to be in, if that is another one than that of his role.
    pub(crate) fn disguise(&self, id: u32) -> Option<Team> {
        self.traits(id)?.team
    }
    /// The team somebody is taken for.
    pub(crate) fn team_of(&self, id: u32) -> Option<Team> {
        let team = self.current_role(id)?.role.team();
        Some(self.disguise(id).unwrap_or(team))
    }
    /// HitboxIdentity.IsEnemy for somebody who is there.
    pub(crate) fn enemy_of(&self, team: Team, other: u32) -> bool {
        self.team_of(other).is_some_and(|t| crate::roles::is_enemy(team, t))
    }
    /// Whether patches let somebody come with a wave, or let SCP-049 bring somebody back. `None` if that is as usual.
    pub(crate) fn patched_spawn(&self, id: u32) -> Option<bool> {
        self.traits(id)?.spawnable
    }
    /// Those patches want to come with a wave.
    pub(crate) fn patched_spawns(&self) -> impl Iterator<Item = u32> + '_ {
        self.plugins.lab.traits.iter().filter(|(_, t)| t.spawnable == Some(true)).map(|(&id, _)| id)
    }
    pub(crate) fn patched_revival(&self, id: u32) -> Option<bool> {
        self.traits(id)?.revivable
    }
    pub(crate) fn patched_limit(&self, id: u32, category: u8) -> Option<i8> {
        *self.traits(id)?.limits.get(usize::from(category))?
    }
    /// How fast the stamina goes because of the inventory, and whether somebody cannot sprint because of it, if a patch says that.
    pub(crate) fn patched_stamina(&self, id: u32) -> (Option<f32>, bool) {
        self.traits(id).map_or((None, false), |t| (t.stamina, t.exhausted == Some(true)))
    }
}

/// Another player, whether he is to be seen, and the role he seems to have.
type Seen1 = (u32, bool, i8);
/// Whom a player sees.
pub(crate) struct Sight {
    /// The frame in which that is asked again.
    next: u64,
    /// `None` if the server decides that.
    pub others: Option<HashMap<u32, (bool, Option<Role>)>>,
}

#[cfg(test)]
mod tests {
    #[test]
    fn both_halves_know_the_same_points() {
        let other = include_str!("../../../../../dotnet/Bridge/Game/Points.cs");
        let list = other.split_once("public enum Point").unwrap().1.split_once('}').unwrap().0;
        let list: Vec<&str> = list.lines().filter_map(|l| Some(l.split("//").next()?.trim().trim_start_matches('{'))).flat_map(|l| l.split(',')).map(str::trim).filter(|n| !n.is_empty()).collect();
        assert_eq!(list, super::NAMES);
    }
    #[tokio::test]
    async fn who_has_just_left_is_no_target() {
        let mut l = crate::test_support::Lobby::new(2, Default::default()).await;
        let [a, b] = [l.players[0], l.players[1]];
        // What a plugin made of the list, with its idea of who is there.
        l.world.plugins.lab.lists.push(("2.3".into(), (vec![a, b], vec!["enable".into()])));
        assert_eq!(l.world.ra_targets(&["2.3"]), (vec![a, b], vec!["enable".into()]));
        let conn = l.conn(b);
        l.server.destroy_player_for_connection(conn, &mut l.world);
        assert_eq!(l.world.ra_targets(&["2.3"]).0, [a]);
        assert_eq!(l.world.ra_nick(b).name(), "(null)");
    }
    #[test]
    fn numbers_and_curves_come_one_after_the_other() {
        let mut w = super::Written::from(vec![9., f32::NAN, 2., 4., 300., 0., 0., 0., 1., f32::INFINITY, -2., 7.]);
        assert_eq!(w.numbers::<2>(), [9., 0.]);
        // The keys come in the order of their times, and a tangent that is infinite is none.
        assert_eq!(w.curve(), vec![(0., 1., None, Some(-2.)), (4., 300., Some(0.), Some(0.))]);
        assert_eq!(w.number(), 7.);
        // Whatever is missing is nothing.
        assert_eq!((w.number(), w.curve()), (0., Vec::new()));
    }
}
