//! Scp1509Item, Scp1509Pickup, Scp1509RespawnEligibility and the respawn
//! criteria: melee, the held Hume Shield and resurrecting spectators.
use crate::{HashMap, HashSet};
use crate::movement::bodies::Cue;
use crate::plugins::Point;
use super::{firearms::autosync, melee::{HitResult, Strike}, ItemType, World};
use crate::{
    blockers::blocked::{ITEM_PRIMARY_ACTION, ITEM_USAGE},
    damage::{DamageHandler, Kind},
    layout::geometry::DEFAULT_LAYER,
    roles::{PlayerRoleManager, RoleChangeReason, RoleTypeId as Role, Team},
    stats::StatId,
    subroutines::TolerantAbilityCooldown,
};
use rapier3d::prelude::Vector;
use sl_core::{ConnId, Server, RELIABLE};
use sl_mirror::{NetworkReader, NetworkWriter};
use sl_plugin::api::{self, Player};

/// Scp1509MessageType.
pub(crate) mod msg {
    pub const HOLSTERED: u8 = 0;
    pub const ATTACK_TRIGGERED: u8 = 1;
    pub const HIT_WALL: u8 = 2;
    pub const HIT_FLESH: u8 = 3;
    pub const HIT_MISSED: u8 = 4;
    pub const RESURRECT_PARTICLES: u8 = 5;
    pub const ATTACK_PERFORMED: u8 = 6;
    pub const INSPECT: u8 = 7;
    pub const CAN_RESURRECT: u8 = 8;
    pub const CAN_NOT_RESURRECT: u8 = 9;
    pub const KILLED_PLAYER: u8 = 10;
    pub const FULL_RESYNC: u8 = 11;
}

/// Scp1509Item prefab values: the damage to whoever is hit first, and to the others.
const STRIKE: Strike = Strike::new(50., [if crate::V14 { 25. } else { 20. }, 0., 0.]);
pub(super) const MELEE_COOLDOWN: f64 = if crate::V14 { 0.6f32 as f64 } else { 0.66 };
const EQUIPPED_HS: f32 = 35.;
const SHIELD_DECAY: f32 = 10.;
/// HitmarkerType.Blocked.
const HITMARKER_BLOCKED: i32 = 2;

/// Where the instance of a serial lives.
#[derive(Clone, Copy, PartialEq)]
enum Holder {
    Inventory(u32),
    Pickup(u32),
}

/// The numbers of a Scp1509Item plugins can change, in the order of `dotnet/Bridge/Game/Values.cs`.
#[derive(Clone, Copy)]
struct Numbers {
    /// EquippedHS, ShieldRegenRate, ShieldDecayRate, ShieldOnDamagePause and UnequipDecayDelay.
    shield: f32,
    regen: f32,
    decay: f32,
    damage_pause: f32,
    unequip_delay: f32,
    /// ReviveCooldown, RevivedPlayerBlurTime, RevivedPlayerAOEBonusAHP and RevivedPlayerAOEBonusAHPDistance.
    cooldown: f32,
    blur: f32,
    ahp: f32,
    distance: f32,
    /// What patches make of HsMax, HsRegeneration and CanResurrect.
    max: Option<f32>,
    speed: Option<f32>,
    can: Option<bool>,
}
impl Default for Numbers {
    fn default() -> Self {
        Self {
            shield: EQUIPPED_HS,
            regen: 3.,
            decay: SHIELD_DECAY,
            damage_pause: 5.,
            unequip_delay: 3.,
            cooldown: 30.,
            blur: if crate::V14 { 3. } else { 1. },
            ahp: 25.,
            distance: 7.5,
            max: None,
            speed: None,
            can: None,
        }
    }
}
impl Numbers {
    /// HsMax for somebody with that much AHP.
    fn max(&self, ahp: f32) -> f32 {
        self.max.unwrap_or((self.shield - ahp).max(0.))
    }
}

struct Blade {
    holder: Holder,
    numbers: Numbers,
    next_resurrect: f64,
    /// _lastCanResurrect of the item, _prevRevive of the pickup.
    can: bool,
    /// Scp1509Pickup.ResurrectDirty.
    dirty: bool,
    revived: Vec<u32>,
    triggered: bool,
    play_audio: bool,
    cooldown: TolerantAbilityCooldown,
    /// HsRegeneration.
    regen: f32,
}
impl Blade {
    fn new(holder: Holder, next_resurrect: f64) -> Self {
        Self {
            holder,
            numbers: Numbers::default(),
            next_resurrect,
            can: false,
            dirty: false,
            revived: Vec::new(),
            triggered: false,
            play_audio: false,
            cooldown: Default::default(),
            regen: 0.,
        }
    }
}

/// Scp1509Item.HumeShieldSession.
struct Session {
    hub: u32,
    item: u16,
    last_damage: f64,
    unequip: f64,
}

#[derive(Default)]
pub(crate) struct Scp1509 {
    blades: HashMap<u16, Blade>,
    sessions: Vec<Session>,
    /// ResurrectStatuses in insertion order.
    statuses: Vec<(u16, bool)>,
    /// Scp1509RespawnEligibility statics.
    ineligible: HashSet<u32>,
    previous: HashMap<u32, Role>,
    serials: Vec<u16>,
}

impl World {
    fn scp1509_rpc(&self, srv: &mut Server, serial: u16, header: u8, data: &[u8]) {
        self.animation_cue(Cue::Scp1509(serial, header));
        self.send_to_ready(srv, autosync(serial, ItemType::SCP1509, header, data).as_slice());
    }

    /// OnPlayerAdded: NewPlayerFullResync from the serial 0 template.
    pub(crate) fn send_scp1509(&self, srv: &mut Server, conn: ConnId) {
        let mut w = NetworkWriter::new();
        for &(serial, can) in &self.inventory.scp1509.statuses {
            w.write_u16(serial);
            w.write_bool(can);
        }
        let m = autosync(0, ItemType::SCP1509, msg::FULL_RESYNC, w.as_slice());
        srv.send_bytes(conn, m.as_slice(), RELIABLE);
    }

    /// Scp1509Item.ResurrectStatuses.
    pub(crate) fn resurrect_statuses(&self) -> &[(u16, bool)] {
        &self.inventory.scp1509.statuses
    }

    fn scp1509_status(&mut self, serial: u16, can: bool) {
        let statuses = &mut self.inventory.scp1509.statuses;
        match statuses.iter_mut().find(|s| s.0 == serial) {
            Some(s) => s.1 = can,
            None => statuses.push((serial, can)),
        }
    }

    /// Scp1509Item.OnAdded.
    pub(super) fn scp1509_added(&mut self, srv: &mut Server, id: u32, serial: u16) {
        let old = self.inventory.scp1509.blades.remove(&serial);
        let next = old.as_ref().map_or(0., |b| b.next_resurrect);
        self.inventory.scp1509.blades.insert(serial, Blade::new(Holder::Inventory(id), next));
        if old.is_some_and(|b| b.dirty) {
            if let Some(&(_, can)) = self.inventory.scp1509.statuses.iter().find(|s| s.0 == serial) {
                let header = if can { msg::CAN_RESURRECT } else { msg::CAN_NOT_RESURRECT };
                self.scp1509_rpc(srv, serial, header, &[]);
            }
        }
    }
    /// Scp1509Item.OnRemoved(pickup) and Scp1509Pickup.Setup.
    pub(super) fn scp1509_dropped(&mut self, serial: u16, net: u32) {
        if let Some(b) = self.inventory.scp1509.blades.get_mut(&serial) {
            *b = Blade::new(Holder::Pickup(net), b.next_resurrect);
        }
    }
    pub(super) fn scp1509_removed(&mut self, serial: u16) {
        let blades = &mut self.inventory.scp1509.blades;
        if blades.get(&serial).is_some_and(|b| matches!(b.holder, Holder::Inventory(_))) {
            blades.remove(&serial);
        }
    }
    pub(super) fn scp1509_pickup_destroyed(&mut self, net: u32) {
        self.inventory.scp1509.blades.retain(|_, b| b.holder != Holder::Pickup(net));
    }

    /// Scp1509Item.OnEquipped starts a Hume Shield session.
    pub(super) fn scp1509_equipped(&mut self, id: u32, serial: u16) {
        let human = self.current_role(id).is_some_and(|r| r.role.is_human());
        let sessions = &mut self.inventory.scp1509.sessions;
        if human && !sessions.iter().any(|s| s.hub == id) {
            sessions.push(Session { hub: id, item: serial, last_damage: 0., unequip: 0. });
        }
    }
    /// Scp1509Item.OnHolstered.
    pub(super) fn scp1509_holstered(&mut self, srv: &mut Server, id: u32, serial: u16) {
        self.scp1509_rpc(srv, serial, msg::HOLSTERED, &[]);
        let now = srv.local_time();
        let data = &mut self.inventory.scp1509;
        if let Some(b) = data.blades.get_mut(&serial) {
            b.triggered = false;
            b.regen = 0.;
        }
        let delay = data.blades.get(&serial).map(|b| b.numbers).unwrap_or_default().unequip_delay;
        for s in data.sessions.iter_mut().filter(|s| s.hub == id) {
            s.unequip = now + f64::from(delay);
        }
    }

    /// PlayerRoleManager.OnServerRoleSet subscribers, before the role changes.
    pub(crate) fn scp1509_role_set(&mut self, id: u32) {
        let role = self.current_role(id).map_or(Role::None, |r| r.role);
        let data = &mut self.inventory.scp1509;
        data.previous.insert(id, role);
        data.sessions.retain(|s| s.hub != id);
        for b in data.blades.values_mut() {
            b.revived.retain(|&r| r != id);
        }
    }
    pub(crate) fn scp1509_left(&mut self, id: u32) {
        let data = &mut self.inventory.scp1509;
        data.sessions.retain(|s| s.hub != id);
        data.previous.remove(&id);
        data.ineligible.remove(&id);
    }
    /// PlayerStats.OnAnyPlayerDamaged.
    pub(crate) fn scp1509_damaged(&mut self, id: u32, now: f64) {
        for s in self.inventory.scp1509.sessions.iter_mut().filter(|s| s.hub == id) {
            s.last_damage = now;
        }
    }

    /// The IHumeShieldProvider items of a hub: summed HsMax and HsRegeneration.
    pub(crate) fn item_hume(&self, id: u32) -> (f32, f32) {
        let blades = &self.inventory.scp1509.blades;
        if blades.is_empty() {
            return (0., 0.);
        }
        let ahp = self.stats(id).map_or(0., |s| s.cur(StatId::Ahp));
        let mut sum = (0., 0.);
        for b in blades.values().filter(|b| b.holder == Holder::Inventory(id)) {
            sum.0 += b.numbers.max(ahp);
            sum.1 += b.numbers.speed.unwrap_or(b.regen);
        }
        sum
    }

    /// AlwaysUpdate, Scp1509Pickup.Update and ServerUpdateSessions.
    pub(super) fn update_scp1509(&mut self, srv: &mut Server, dt: f32) {
        if self.inventory.scp1509.blades.is_empty() && self.inventory.scp1509.sessions.is_empty() {
            return;
        }
        let now = srv.local_time();
        let any = self.eligible_spectators().next().is_some();
        let mut serials = std::mem::take(&mut self.inventory.scp1509.serials);
        serials.clear();
        for (&serial, b) in &mut self.inventory.scp1509.blades {
            let can = b.numbers.can.unwrap_or(b.next_resurrect < now && any);
            if can != b.can {
                b.can = can;
                b.dirty = matches!(b.holder, Holder::Pickup(_));
                serials.push(serial);
            }
        }
        serials.sort_unstable();
        for &serial in &serials {
            let b = &self.inventory.scp1509.blades[&serial];
            let (can, item) = (b.can, matches!(b.holder, Holder::Inventory(_)));
            self.scp1509_status(serial, can);
            if item {
                let header = if can { msg::CAN_RESURRECT } else { msg::CAN_NOT_RESURRECT };
                self.scp1509_rpc(srv, serial, header, &[]);
            }
        }
        self.inventory.scp1509.serials = serials;
        for i in (0..self.inventory.scp1509.sessions.len()).rev() {
            let Session { hub, item, last_damage, unequip } = self.inventory.scp1509.sessions[i];
            let held = self.held_serial(hub);
            let is_blade = |serial: u16| {
                self.inventory(hub)
                    .and_then(|inv| inv.items.get(serial))
                    .is_some_and(|i| i.kind == ItemType::SCP1509)
            };
            // EquippedItem sticks to the first instance until it is destroyed.
            let equipped = if is_blade(item) {
                (item == held).then_some(item)
            } else {
                is_blade(held).then_some(held)
            };
            let (cur, ahp) = self
                .stats(hub)
                .map_or((0., 0.), |s| (s.cur(StatId::HumeShield), s.cur(StatId::Ahp)));
            if let Some(serial) = equipped {
                self.inventory.scp1509.sessions[i].item = serial;
                let numbers = self.inventory.scp1509.blades.get(&serial).map(|b| b.numbers).unwrap_or_default();
                let max = numbers.max(ahp);
                let paused = now - last_damage <= f64::from(numbers.damage_pause);
                if let Some(b) = self.inventory.scp1509.blades.get_mut(&serial) {
                    b.regen = if cur > max || paused { 0. } else { numbers.regen };
                }
                if cur > max {
                    self.set_hume(srv, hub, max);
                }
            } else if unequip - now <= 0. {
                let decay = self.inventory.scp1509.blades.get(&item).map_or(SHIELD_DECAY, |b| b.numbers.decay);
                let value = (cur - dt * decay).max(0.);
                self.set_hume(srv, hub, value);
                if value <= 0. {
                    self.inventory.scp1509.sessions.remove(i);
                }
            }
        }
    }

    /// Scp1509Item.ServerProcessCmd.
    pub(super) fn scp1509_command(&mut self, srv: &mut Server, id: u32, serial: u16, payload: &[u8]) {
        let now = srv.local_time();
        let mut reader = NetworkReader::new(payload);
        let Ok(header) = reader.read_u8() else {
            return;
        };
        if self.held_serial(id) != serial {
            return;
        }
        let allow_attack = !self.has_block(id, ITEM_PRIMARY_ACTION);
        let allow_inspect = !self.has_block(id, ITEM_USAGE);
        let (player, item) = (Player(id), api::Item(serial.into()));
        let Some(asked) = lab_ask!(self, srv, BladeUsing { player, item, message: header, attack: allow_attack, inspect: allow_inspect }) else { return };
        let Some(b) = self.inventory.scp1509.blades.get_mut(&serial) else {
            return;
        };
        match asked.message {
            msg::ATTACK_TRIGGERED => {
                if !asked.attack || b.triggered || !b.cooldown.tolerant_is_ready(now) {
                    return;
                }
                b.triggered = true;
                b.cooldown.trigger(now, MELEE_COOLDOWN);
                self.scp1509_rpc(srv, serial, asked.message, &[]);
            }
            msg::ATTACK_PERFORMED => {
                if !b.triggered {
                    return;
                }
                if !asked.attack {
                    self.typed_hitmarker(srv, id, 1., true, HITMARKER_BLOCKED);
                    return;
                }
                b.triggered = false;
                self.scp1509_attack(srv, id, serial, &mut reader);
            }
            msg::INSPECT if asked.inspect => {
                if !self.may_inspect(srv, id, serial) {
                    return;
                }
                self.scp1509_rpc(srv, serial, asked.message, &[]);
            }
            _ => {}
        }
        lab_tell!(self, srv, BladeUsed { player, item, message: asked.message });
    }

    /// Scp1509Item.Scp1509ServerAttack.
    fn scp1509_attack(&mut self, srv: &mut Server, id: u32, serial: u16, reader: &mut NetworkReader<'_>) {
        let attacker = self.footprint(id);
        let strike = self.strike(srv, serial, STRIKE);
        let swing = self.melee_attack(srv, id, &strike, Some(reader), |direction, primary| {
            let damage = if primary { strike.damage } else { strike.other[0] };
            DamageHandler::new(Kind::Scp1509 { direction }, damage, attacker.clone())
        });
        let header = match swing.result {
            HitResult::HitPlayer => msg::HIT_FLESH,
            HitResult::HitWall => msg::HIT_WALL,
            HitResult::Missed => msg::HIT_MISSED,
        };
        let Some(b) = self.inventory.scp1509.blades.get_mut(&serial) else {
            return;
        };
        b.play_audio = swing.play_audio.unwrap_or(b.play_audio);
        let audio = b.play_audio;
        self.scp1509_rpc(srv, serial, header, &[audio.into()]);
    }

    /// Scp1509RespawnEligibility.IsEligible over every hub: (id, spectating since).
    fn eligible_spectators(&self) -> impl Iterator<Item = (u32, f32)> + '_ {
        self.waves
            .spectators
            .iter()
            .map(|(&id, s)| (id, s.0))
            .filter(|(id, _)| {
                !self.inventory.scp1509.ineligible.contains(id)
                    && self.current_role(*id).is_some_and(|r| r.role == Role::Spectator)
            })
    }

    /// Scp1509RespawnEligibility.GetEligibleSpectator: the longest-dead
    /// spectator, preferring the ones last seen in the same role or team.
    fn take_eligible_spectator(&mut self, role: Role) -> Option<u32> {
        let mut list: Vec<_> = self.eligible_spectators().collect();
        list.sort_by(|a, b| a.1.total_cmp(&b.1).then(a.0.cmp(&b.0)));
        let previous = &self.inventory.scp1509.previous;
        let chosen = list
            .iter()
            .find(|(id, _)| previous.get(id).is_some_and(|p| *p == role || p.team() == role.team()))
            .or(list.first())
            .map(|c| c.0);
        self.inventory.scp1509.ineligible.extend(chosen);
        chosen
    }

    /// Scp1509RespawnCriteriaManager.ServerGetRespawnRole.
    fn scp1509_respawn_role(&self, killer: Role, victim: Role) -> Role {
        use Role::*;
        let role = match killer {
            Tutorial => return Tutorial,
            ClassD | Scientist => {
                let class_d = killer == ClassD;
                let (start, escaped) = self.round.summary.as_ref().map_or((0, 0), |s| {
                    if class_d {
                        (s.class_list_start.class_ds, s.escaped_class_d)
                    } else {
                        (s.class_list_start.scientists, s.escaped_scientists)
                    }
                });
                let alive = self
                    .hub_ids()
                    .into_iter()
                    .filter(|&id| self.current_role(id).is_some_and(|r| r.role == killer))
                    .count() as i32;
                match (escaped + alive < start, class_d) {
                    (true, _) => killer,
                    (false, true) => ChaosConscript,
                    (false, false) => FacilityGuard,
                }
            }
            NtfCaptain | NtfPrivate | NtfSergeant | NtfSpecialist | FacilityGuard => NtfPrivate,
            ChaosConscript | ChaosMarauder | ChaosRepressor | ChaosRifleman => ChaosConscript,
            _ => return Role::None,
        };
        // Scp1509RespawnCriteriaBase.IsSkippableRole.
        if victim.team() == Team::Scps && !matches!(victim, Scp0492 | Scp939) {
            return Role::None;
        }
        role
    }

    /// Scp1509Item.ServerProcessKill, while the victim still has its role.
    pub(crate) fn scp1509_kill(&mut self, srv: &mut Server, owner: u32, victim: u32) {
        let serial = self.held_serial(owner);
        self.between_patches(srv, Point::BladeKill, &(owner, serial, victim), move |world, srv| world.scp1509_process_kill(srv, owner, serial, victim));
    }
    fn scp1509_process_kill(&mut self, srv: &mut Server, owner: u32, serial: u16, victim: u32) {
        let now = srv.local_time();
        let Some(next) = self.inventory.scp1509.blades.get(&serial).map(|b| b.next_resurrect) else {
            return;
        };
        self.scp1509_rpc(srv, serial, msg::KILLED_PLAYER, &[]);
        if next > now {
            return;
        }
        let killer_role = self.current_role(owner).map_or(Role::None, |r| r.role);
        let victim_role = self.current_role(victim).map_or(Role::None, |r| r.role);
        self.inventory.scp1509.ineligible.insert(victim);
        let mut role = self.scp1509_respawn_role(killer_role, victim_role);
        let player = self.take_eligible_spectator(role);
        let flamingo = victim_role.team() == Team::Flamingos || victim_role == Role::ZombieFlamingo;
        if flamingo {
            role = match killer_role.team() {
                Team::FoundationForces | Team::Scientists => Role::NtfFlamingo,
                Team::ChaosInsurgency | Team::ClassD => Role::ChaosFlamingo,
                _ => Role::None,
            };
        }
        let item = api::Item(serial.into());
        let asked = lab_ask!(self, srv, Resurrecting { player: Player(owner), item, victim: Player(victim), revived: player.map(Player), role });
        let Some(asked) = asked else { return };
        role = asked.role;
        let revived = asked.revived.map(|p| p.0).filter(|p| self.sessions.contains_key(p));
        let Some(player) = revived.filter(|_| role != Role::None) else {
            return;
        };
        if let Some(b) = self.inventory.scp1509.blades.get_mut(&serial) {
            b.next_resurrect = now + f64::from(b.numbers.cooldown);
        }
        let about = (owner, serial, victim, player, role as i8);
        self.between_patches(srv, Point::BladeRevives, &about, move |world, srv| world.scp1509_resurrect(srv, (owner, serial), victim, player, role, flamingo));
        let mut w = NetworkWriter::new();
        for c in srv.identity(player).map_or([0.; 3], |i| i.position) {
            w.write_f32(c);
        }
        self.scp1509_rpc(srv, serial, msg::RESURRECT_PARTICLES, w.as_slice());
        lab_tell!(self, srv, Resurrected { player: Player(owner), item, victim: Player(victim), revived: Player(player), role });
    }

    /// What a plugin wrote into the item.
    pub(crate) fn tune_blade(&mut self, serial: u16, n: &[f32; 12]) {
        let Some(b) = self.inventory.scp1509.blades.get_mut(&serial) else { return };
        let number = |i: usize| crate::plugins::finite(n[i]).clamp(0., 1e6);
        let maybe = |i: usize| (!n[i].is_nan()).then(|| number(i));
        b.numbers = Numbers {
            shield: number(0),
            regen: number(1),
            decay: number(2),
            damage_pause: number(3),
            unequip_delay: number(4),
            cooldown: number(5),
            blur: number(6),
            ahp: number(7),
            distance: number(8),
            max: maybe(9),
            speed: maybe(10),
            can: maybe(11).map(|v| v != 0.),
        };
    }
    /// NextResurrectTime.
    pub(super) fn next_resurrect(&self, serial: u16) -> f64 {
        self.inventory.scp1509.blades.get(&serial).map_or(0., |b| b.next_resurrect)
    }
    pub(super) fn set_next_resurrect(&mut self, serial: u16, time: f64) {
        if let Some(b) = self.inventory.scp1509.blades.get_mut(&serial) {
            b.next_resurrect = time;
        }
    }

    /// Scp1509Item.ServerApplyResurrectEffects.
    fn scp1509_resurrect(
        &mut self,
        srv: &mut Server,
        (owner, serial): (u32, u16),
        victim: u32,
        player: u32,
        role: Role,
        flamingo: bool,
    ) {
        use super::effects::index::{BLURRED, POCKET_CORRODING, SCP1509_RESURRECTED};
        let corroding = self.effect(victim, POCKET_CORRODING) != 0;
        let capture = self.pocket.capture_position(victim).filter(|_| corroding);
        let position = |srv: &Server, id: u32| srv.identity(id).map_or([0.; 3], |i| i.position);
        let new = PlayerRoleManager { role, reason: RoleChangeReason::Resurrected, flags: 0, ..Default::default() };
        self.server_set_role(srv, player, new);
        let mut at = position(srv, victim);
        if !self.layout.scene.obstructed(at, [at[0], at[1] - 1., at[2]], DEFAULT_LAYER) {
            at = position(srv, owner);
        }
        self.override_position(srv, player, at);
        let numbers = self.inventory.scp1509.blades.get(&serial).map(|b| b.numbers).unwrap_or_default();
        if numbers.blur > 0. {
            self.set_timed_effect(player, BLURRED, 1, numbers.blur);
        }
        if !flamingo {
            self.server_set_effect(player, SCP1509_RESURRECTED, 1);
        }
        if let Some(capture) = capture {
            self.pocket.override_capture(player, capture);
            self.enable_pocket_corroding(player);
        }
        let ahp = self.stats(owner).map_or(0., |s| s.cur(StatId::Ahp));
        self.set_hume(srv, owner, numbers.max(ahp));
        let blade = self.inventory.scp1509.blades.get(&serial);
        let revived = blade.map_or(Vec::new(), |b| b.revived.clone());
        let from = Vector::from(position(srv, owner));
        for other in revived {
            if (Vector::from(position(srv, other)) - from).norm() <= numbers.distance && self.stats(other).is_some() {
                self.stats_mut(other).add_ahp_process(numbers.ahp, numbers.ahp, 0., 0.7, 0., false);
            }
        }
        if let Some(b) = self.inventory.scp1509.blades.get_mut(&serial) {
            b.revived.push(player);
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::{
        inventory::{
            jailbird::tests::{face, swing},
            AUTOSYNC,
        },
        test_support::Lobby,
    };

    const KIND: u8 = ItemType::SCP1509 as u8;

    async fn armed(n: usize) -> (Lobby, u16) {
        let mut l = Lobby::new(n, Default::default()).await;
        l.set_role(l.players[0], Role::ChaosRifleman);
        l.set_role(l.players[1], Role::NtfPrivate);
        for id in l.players.clone() {
            l.world.server_set_effect(id, crate::damage::SPAWN_PROTECTED, 0);
        }
        let a = l.players[0];
        let serial = l.world.server_add_item(&mut l.server, a, ItemType::SCP1509);
        let serial = serial.unwrap_or_else(|| {
            l.world.server_grant_loadout(&mut l.server, a, Role::ClassD, true);
            l.world.server_add_item(&mut l.server, a, ItemType::SCP1509).unwrap()
        });
        l.world.server_select_item(&mut l.server, a, serial);
        (l, serial)
    }

    #[tokio::test]
    async fn holding_it_regenerates_a_shield_that_decays_after_unequipping() {
        let (mut l, serial) = armed(2).await;
        let a = l.players[0];
        l.world.inventory.scp1509.sessions[0].last_damage = -10.;
        let run = |l: &mut Lobby, n: usize| {
            for _ in 0..n {
                l.world.update_scp1509(&mut l.server, 0.1);
                l.world.update_stats(&mut l.server, &[a], 0.1);
            }
            l.world.stats(a).unwrap().cur(StatId::HumeShield)
        };
        assert!((run(&mut l, 10) - 3.).abs() < 0.01);
        assert_eq!(run(&mut l, 200), 35.);
        l.world.server_select_item(&mut l.server, a, 0);
        assert_eq!(run(&mut l, 1), 35.);
        l.world.inventory.scp1509.sessions[0].unequip = -1.;
        assert!((run(&mut l, 10) - 25.).abs() < 0.01);
        run(&mut l, 30);
        assert!(l.world.inventory.scp1509.sessions.is_empty());
        assert!(l.world.inventory.scp1509.blades.contains_key(&serial));
    }

    #[tokio::test]
    async fn a_kill_resurrects_the_longest_waiting_spectator_once() {
        use crate::plugins::more::Resurrecting;
        let (mut l, serial) = armed(3).await;
        let [a, b, c] = l.players[..] else { panic!() };
        l.set_role(c, Role::ClassD);
        l.set_role(c, Role::Spectator);
        // The lobby clock starts at zero.
        l.world.inventory.scp1509.blades.get_mut(&serial).unwrap().next_resurrect = -1.;
        l.world.update_scp1509(&mut l.server, 0.1);
        assert!(l.world.inventory.scp1509.blades[&serial].can);
        face(&mut l, a, b);
        l.world.stats_mut(b).set(StatId::Health, 40., 0.);
        l.drain();
        let spy = crate::plugins::tests::LabSpy::new(&mut l);
        spy.on(|e: &mut Resurrecting| e.role = sl_plugin::types::RoleTypeId::ChaosRifleman);
        let hit = swing(&l, msg::ATTACK_PERFORMED, a, b);
        let at = l.server.identity(b).unwrap().position;
        l.world.process_autosync(&mut l.server, a, serial, KIND, &[msg::ATTACK_TRIGGERED]);
        l.world.process_autosync(&mut l.server, a, serial, KIND, &hit);
        assert!(l.world.is_dead(b));
        let asked = spy.took::<Resurrecting>().remove(0);
        assert_eq!((asked.player.0, asked.victim.0, asked.revived.map(|p| p.0)), (a, b, Some(c)));
        assert_eq!(asked.role, sl_plugin::types::RoleTypeId::ChaosConscript);
        assert_eq!(l.world.current_role(c).unwrap().role, Role::ChaosRifleman);
        let to = l.server.identity(c).unwrap().position;
        let from = l.server.identity(a).unwrap().position;
        assert!([at, from].iter().any(|p| (0..3).all(|i| (p[i] - to[i]).abs() < 0.1)));
        assert_eq!(l.world.stats(a).unwrap().cur(StatId::HumeShield), 35.);
        let headers: Vec<u8> = l.outgoing(a, AUTOSYNC).iter().filter(|m| m[4] == KIND).map(|m| m[6]).collect();
        assert_eq!(headers, [1, 10, 5, 3]);
        // The revived player ignores damage for three seconds.
        l.world.update_usables(&mut l.server, 0.05);
        l.world.server_set_effect(c, crate::damage::SPAWN_PROTECTED, 0);
        let before = l.world.stats(c).unwrap().cur(StatId::Health);
        let mut h = DamageHandler::new(Kind::Scp1509 { direction: [0.; 3] }, 60., l.world.footprint(b));
        h.attacker.role = Role::NtfPrivate;
        assert!(!l.world.deal_damage(&mut l.server, c, h.clone()));
        l.world.update_usables(&mut l.server, 3.1);
        assert!(l.world.deal_damage(&mut l.server, c, h));
        assert!(l.world.stats(c).unwrap().cur(StatId::Health) < before);
        // Neither of them is ever eligible again.
        l.set_role(c, Role::Spectator);
        assert_eq!(l.world.eligible_spectators().count(), 0);
    }
}
