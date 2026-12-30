//! What only LabAPI plugins hear about, because the server's own plugin API has no event for it.
//!
//! `cargo run -p sl-csharp` writes the same declarations for the bridge, into `dotnet/Bridge/Patina/More.cs`.
use serde::{Deserialize, Serialize};
use sl_plugin::{
    api::{Ban, Door, Elevator, Generator, Hazard, Item, Pickup, Player, Ragdoll, Room, Tesla, Toy, Window},
    events::{Damage, Event},
    math::Vec3,
    types::{Faction, ItemType, LeadingTeam, RoleTypeId},
};

/// Where these start in the list of events. The plugin API has fewer.
pub(crate) const FIRST: usize = 512;

macro_rules! event {
    (cancel $name:ident { $($field:ident: $ty:ty),* }) => {
        #[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
        pub(crate) struct $name { $(pub $field: $ty,)* pub allowed: bool }
    };
    ($kind:ident $name:ident { $($field:ident: $ty:ty),* }) => {
        #[derive(Clone, Debug, PartialEq, Serialize, Deserialize)]
        pub(crate) struct $name { $(pub $field: $ty,)* }
    };
}
macro_rules! mutable {
    (after) => { false };
    ($other:ident) => { true };
}
/// Cancels an event, for the tests.
#[cfg(test)]
macro_rules! refusal {
    (cancel $name:ident $data:ident) => {{
        let (event, _) = postcard::take_from_bytes::<$name>($data).unwrap();
        *$data = postcard::to_stdvec(&$name { allowed: false, ..event }).unwrap();
    }};
    ($kind:ident $name:ident $data:ident) => { panic!("{} cannot be cancelled", stringify!($name)) };
}
macro_rules! events {
    ($($(#[$meta:meta])* $kind:ident $name:ident { $($(#[$fmeta:meta])* $field:ident: $ty:ty),* $(,)? })*) => {
        enum Index { $($name),* }
        $(
            event!($kind $name { $($field: $ty),* });
            impl Event for $name {
                const ID: u32 = 0;
                const NAME: &'static str = stringify!($name);
                const INDEX: usize = FIRST + Index::$name as usize;
                const MUTABLE: bool = mutable!($kind);
            }
        )*
        #[cfg(test)]
        pub(crate) const NAMES: &[&str] = &[$(stringify!($name)),*];
        #[cfg(test)]
        pub(crate) fn refuse(event: usize, data: &mut Vec<u8>) {
            $(if event == $name::INDEX { refusal!($kind $name data) })*
        }
    };
}

events! {
    /// The round has started, and nobody has a role yet.
    change RoundBegan { }
    /// A weapon was fired, with the barrels that had a round, or the state of a disruptor.
    after ShotsFired { item: Item, barrels: Vec<u8>, state: u8 }
    /// A packet of a voice before anybody gets it.
    /// Change `channel` and `data`.
    cancel VoiceSending { player: Player, channel: u8, data: Vec<u8> }
    /// Who is about to get it, and in which channel. 0 is none. `own` is for those who get something else.
    change VoiceReceiving { player: Player, channel: u8, data: Vec<u8>, listeners: Vec<(Player, u8)>, own: Vec<(Player, Player, u8, Vec<u8>)> }
    /// Change `drain`.
    cancel RadioDraining { player: Player, item: Item, drain: f32 }
    after RadioDrained { player: Player, item: Item, drain: f32 }
    cancel TeslaIdling { player: Player, tesla: Tesla }
    after TeslaIdled { player: Player, tesla: Tesla }
    /// Change `position` and `start`.
    cancel BloodPlacing { player: Player, attacker: Option<Player>, position: Vec3, start: Vec3 }
    after BloodPlaced { player: Player, attacker: Option<Player>, position: Vec3, start: Vec3 }
    /// Change `decal`, `position` and `start`.
    cancel BulletHolePlacing { player: Player, decal: u8, position: Vec3, start: Vec3 }
    after BulletHolePlaced { player: Player, decal: u8, position: Vec3, start: Vec3 }
    /// Comes with every frame. Change `players`: whom the hazard goes on to do something to.
    change HazardStaying { hazard: Hazard, players: Vec<Player> }
    cancel ItemThrowing { player: Player, pickup: Pickup }
    after ItemThrown { player: Player, pickup: Pickup }
    /// `kind`: 0 killing an enemy, 1 escaping, 2 a generator, 3 damage to an SCP, 4 an item of an SCP.
    /// Change `player`, `faction`, `influence`, `time` and `show`.
    cancel ObjectiveCompleting { player: Player, kind: u8, faction: Faction, influence: f32, time: f32, target: Option<Player>, generator: Option<Generator>, item: Option<Item>, old: RoleTypeId, new: RoleTypeId, show: bool }
    after ObjectiveCompleted { player: Player, kind: u8, faction: Faction, influence: f32, time: f32, target: Option<Player>, generator: Option<Generator>, item: Option<Item>, old: RoleTypeId, new: RoleTypeId, show: bool }
    after CassieCleared { }
    after GrenadeExploded { pickup: Pickup, player: Option<Player>, position: Vec3 }
    /// Change `open`.
    cancel BlastDoorChanging { object: u32, open: bool }
    after BlastDoorChanged { object: u32, open: bool }
    after CheckpointChanged { door: Door, sequence: u8 }
    /// Change `sound`.
    cancel PeanutSounding { player: Player, sound: u8 }
    after PeanutSounded { player: Player, sound: u8 }
    cancel ShootingTargetUsing { player: Player, toy: Toy }
    after ShootingTargetUsed { player: Player, toy: Toy }
    cancel MilestoneReaching { faction: Faction, threshold: i32, number: i32 }
    after MilestoneReached { faction: Faction, threshold: i32, number: i32 }
    cancel DoorAttacking { player: Player, door: Door, hand: u8 }
    after DoorAttacked { player: Player, door: Door, hand: u8 }
    cancel WindowAttacking { player: Player, window: Window, hand: u8 }
    after WindowAttacked { player: Player, window: Window, hand: u8 }
    /// Who sees whom: a pair for every place in the lists. What plugins say about it counts from the next frame on.
    change Seeing { viewers: Vec<Player>, targets: Vec<Player>, visible: Vec<bool> }
    /// The list of players in the Remote Admin panel of `player`. Change `text`.
    change AdminListing { player: Player, text: String }
    /// One line of it. Change `prefix`, `overwatch`, `muted`, `body` and `after`.
    cancel AdminListLine { player: Player, target: Player, prefix: String, overwatch: bool, muted: bool, body: String, after: String }
    /// Somebody wants to read about players. Change `sensitive`: whether that is more than everybody may see, `permitted`: whether he may see
    /// that, `user_ids`: whether he may see those, or `text`, which comes before everything else.
    cancel AdminInfoAsking { player: Player, targets: Vec<Player>, sensitive: bool, permitted: bool, user_ids: bool, text: String }
    /// The page about players, or about something else plugins put into the list. Change `text`, or what its links copy: `id`, `ip` and `user`.
    change AdminInfoAsked { player: Player, targets: Vec<Player>, selection: String, sensitive: bool, user_ids: bool, text: String, id: String, ip: String, user: String }
    /// The use of an item is over. Change `again`: whether it starts to count anew every frame if this is not allowed.
    cancel ItemEffectsApplying { player: Player, item: Item, again: bool }
    cancel RevolverSpinning { player: Player, item: Item }
    after RevolverSpun { player: Player, item: Item }
    after DisruptorModeChanged { player: Player, item: Item, single: bool }
    /// The attachments a player wants a kind of firearm to have. Change `code`.
    cancel AttachmentsWanting { player: Player, kind: ItemType, old: u32, code: u32 }
    after AttachmentsWanted { player: Player, kind: ItemType, old: u32, code: u32 }
    /// What a client does with a Jailbird or SCP-1509, by the numbers of the game. Change `message`, `attack` and `inspect`.
    cancel BladeUsing { player: Player, item: Item, message: u8, attack: bool, inspect: bool }
    after BladeUsed { player: Player, item: Item, message: u8 }
    /// SCP-1509 brings somebody back. Change `revived` and `role`.
    cancel Resurrecting { player: Player, item: Item, victim: Player, revived: Option<Player>, role: RoleTypeId }
    after Resurrected { player: Player, item: Item, victim: Player, revived: Player, role: RoleTypeId }
    /// A thrown keycard hit the button of a door. Change `can_open`.
    cancel ThrownCardUsing { pickup: Pickup, door: Door, can_open: bool }
    after ThrownCardUsed { pickup: Pickup, door: Door }
    /// SCP-127 says something, by the numbers of the game. Change `line` and `priority`.
    cancel GunTalking { player: Player, item: Item, line: u8, priority: u8 }
    after GunTalked { player: Player, item: Item, line: u8, priority: u8 }
    /// Somebody does not see SCP-173 anymore.
    cancel ObserverRemoving { player: Player, target: Player }
    /// The rage of SCP-096: 0 docile, 1 distressed, 2 enraged, 3 calming.
    cancel RageChanging { player: Player, state: u8 }
    /// SCP-096 stops trying not to cry.
    cancel CryingStarting { player: Player }
    /// A zombie wants to eat a corpse. Change `error`, by the numbers of the game. 0 is none.
    change CorpseTrying { player: Player, ragdoll: Ragdoll, error: u8 }
    after CorpseEating { player: Player, ragdoll: Ragdoll }
    /// Change `dance`.
    cancel DanceStarting { player: Player, dance: u8 }
    /// SCP-3114 lets go of somebody.
    cancel StrangleEnding { player: Player, target: Player }
    cancel LockdownEnding { player: Player, room: Room }
    /// Somebody who is banned already is banned again. Change `ban`.
    cancel BanReplacing { ban: Ban, old: Ban }
    after BanReplaced { ban: Ban, old: Ban }
    /// CASSIE will say that an SCP is gone. Change `text` or `parts`, the kinds and words of the subtitles.
    cancel TerminationQueuing { player: Player, text: String, parts: Vec<(u8, Vec<Option<String>>)>, damage: Damage }
    after TerminationQueued { player: Player, text: String, parts: Vec<(u8, Vec<Option<String>>)>, damage: Damage }
    /// Somebody leaves the reach of a hazard, which keeps them if this is not allowed.
    cancel HazardLeaving { player: Player, hazard: Hazard }
    /// Change `sequence`.
    cancel CheckpointChanging { door: Door, old: u8, sequence: u8 }
    /// SCP-106 has more or less vigor, from 0 to 1. Change `value`.
    cancel VigorChanging { player: Player, old: f32, value: f32 }
    after VigorChanged { player: Player, old: f32, value: f32 }
    cancel SinkholeChanging { player: Player, submerged: bool }
    after SinkholeChanged { player: Player, submerged: bool }
    /// The game looked whether `player` may learn that a hit counted.
    after HitmarkerChecked { player: Player, victim: Player, damage: Damage, result: bool }
    /// Somebody, or something that lies around, is in an elevator, or is not anymore.
    after LiftPassenger { lift: Elevator, player: Option<Player>, pickup: Option<Pickup>, inside: bool }
    after ToyPassenger { toy: Toy, player: Option<Player>, pickup: Option<Pickup>, inside: bool }
    /// Remote Admin wants the list of players. Change `descending`, `sorting`, `local` or `global`, which show hidden badges, or `text`, with
    /// which the list begins.
    cancel AdminListAsking { player: Player, descending: bool, sorting: u8, local: bool, global: bool, text: String }
    /// The lunge of SCP-939, by the numbers of the game. Change `state`.
    cancel LungeChanging { player: Player, state: u8 }
    after LungeChanged { player: Player, state: u8 }
    /// SCP-939 wants to leave a cloud behind, or not anymore. Change `wanted`.
    change CloudWanting { player: Player, wanted: bool }
    /// SCP-939 plays a sound of the facility. Change `sound` and `cooldown`.
    cancel SoundImitating { player: Player, sound: u8, cooldown: f32 }
    after SoundImitated { player: Player, sound: u8 }
    /// A zombie has eaten. Change `heal`, `add`, which makes the corpse useless for others, or `again`, which heals even if it is.
    cancel CorpseFinishing { player: Player, ragdoll: Ragdoll, heal: f32, add: bool, again: bool }
    after StareChanged { player: Player, looking: bool }
    /// The power of SCP-079. Change `value`.
    cancel EnergyChanging { player: Player, old: f32, value: f32 }
    after EnergyChanged { player: Player, old: f32, value: f32 }
    after MapShown { player: Player, open: bool }
    /// SCP-079 waits for the next scan, with a bit for every team and zone. Change `cooldown`.
    change ScanWaiting { player: Player, teams: u8, zones: u8, cooldown: f32 }
    /// By the place in the lists of the game.
    after ScanTeamChosen { player: Player, place: u8, on: bool }
    after ScanZoneChosen { player: Player, place: u8, on: bool }
    /// Somebody with SCP-1344 on sees `target`.
    after GogglesDetected { player: Player, target: Player }
    /// CASSIE is about to remember something to say, written like clients get it. `kind` is 0 for a text, 1 for the end of the SCPs `victims` were with
    /// the words `text`, 2 for a `wave`, 3 for the end of SCP-079. Change `payload`, `priority`, `glitch`, or `other`: whether this is another one now.
    cancel AnnouncementQueuing { id: u32, kind: u8, wave: u8, victims: Vec<RoleTypeId>, text: String, payload: Vec<u8>, priority: f32, glitch: f32, other: bool }
    after AnnouncementQueued { id: u32 }
    /// CASSIE says it now. Change `payload`, `priority`, `glitch`, `other`, or `ready`: whether the text is said as it is.
    cancel AnnouncementPlaying { id: u32, payload: Vec<u8>, priority: f32, glitch: f32, other: bool, ready: bool }
    after AnnouncementPlayed { id: u32, payload: Vec<u8>, finish: f64, next: f64 }
    after AnnouncementFinished { id: u32 }
    /// A shot is about to hit. Each hit is what it is, which one, which part of a body, where the ray came from, where it ends and how far that is. What
    /// it is: 0 a player, 1 a window, 2 a shooting target, 3 anything else. Change `kept`: which of them count.
    cancel ShotLanding { player: Player, item: Item, hits: Vec<(u8, u32, u8, Vec3, Vec3, f32)>, kept: Vec<bool> }
    /// The round is over, and its summary comes next. Change `show`.
    change SummaryShowing { leading: LeadingTeam, show: bool }
    /// Somebody is gone, who may never have been a player. A new round does not end connections.
    after ConnectionLost { connection: i32 }
    /// Somebody did nothing for too long and is about to be kicked.
    after AfkKicking { player: Player }
    /// DoorEvents.TriggerAction: a door opened, closed or broke, let nobody in, or was locked or unlocked.
    after DoorActed { door: Door, action: u8, player: Option<Player> }
    /// DoorVariant.ServerChangeLock, whether or not it changed something.
    after DoorLockSet { door: Door, reason: u16, on: bool }
    /// The warhead or the decontamination opens and locks doors.
    after DoorsTriggered { kind: u8 }
    /// SCP-079 opened or closed a door (0), or a lockdown locked one (1).
    after ComputerUsedDoor { player: Player, door: Door, kind: u8 }
    /// A flamingo called.
    after Vocalized { player: Player }
    /// A shot did its damage. The hits are those of ShotLanding.
    after ShotLanded { player: Player, item: Item, hits: Vec<(u8, u32, u8, Vec3, Vec3, f32)> }
    /// An item of the map was made that waits for somebody to open a door.
    after ItemHidden { serial: u32 }
}
