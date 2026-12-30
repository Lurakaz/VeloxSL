//! Respawning.Objectives: the FactionInfluenceManager objectives and the feed
//! message every one of them sends.
use super::side_of;
use crate::{
    damage::{DamageHandler, Footprint},
    inventory::{template, ItemType},
    roles::{Faction, RoleChangeReason, RoleTypeId as Role, Team},
    stats::StatId,
    World,
};
use crate::plugins::more::{ObjectiveCompleted, ObjectiveCompleting};
use sl_core::{Server, RELIABLE};
use sl_mirror::{message_id, NetworkWriter};
use sl_plugin::api::{self, Player};

const MESSAGE: &str = "Respawning.ObjectiveCompletionMessage";
/// FactionInfluenceManager.Objectives indices.
const KILL: i32 = 0;
const ESCAPE: i32 = 1;
const GENERATOR: i32 = 2;
const PICKUP: i32 = 3;
const DAMAGE: i32 = 4;

/// An ObjectiveHubFootprint: nickname and role.
type Hub = (String, Role);

impl World {
    /// NicknameSync.DisplayName.
    fn display_name(&self, id: u32) -> String {
        let name = self.get::<crate::state::NicknameSync>(id, 3);
        name.map(|n| n.shown()).unwrap_or_default()
    }
    fn hub_footprint(&self, id: u32) -> Hub {
        (self.display_name(id), self.current_role(id).map_or(Role::None, |r| r.role))
    }

    /// Who is said to have achieved something. Plugins can name somebody else than `id`.
    fn achiever(&self, event: &ObjectiveCompleting, id: Option<u32>, known: Hub) -> Hub {
        match event.player.0 {
            0 => known,
            other if Some(other) == id => known,
            other => self.hub_footprint(other),
        }
    }

    /// FactionObjectiveBase.ServerSendUpdate.
    fn send_objective(
        &self,
        srv: &mut Server,
        index: i32,
        (influence, seconds): (f32, f32),
        achiever: Hub,
        extra: impl FnOnce(&mut NetworkWriter),
    ) {
        let mut w = NetworkWriter::new();
        w.write_u16(const { message_id(MESSAGE) });
        w.write_i32(index);
        w.write_f32(influence);
        w.write_f32(seconds);
        write_hub(&mut w, &achiever);
        extra(&mut w);
        for s in self.sessions.values() {
            srv.send_bytes(s.conn, w.as_slice(), RELIABLE);
        }
    }

    /// An objective the way plugins for LabAPI see it.
    fn objective(id: Option<u32>, kind: i32, faction: Faction, (influence, time): (f32, f32)) -> ObjectiveCompleting {
        ObjectiveCompleting {
            player: Player(id.unwrap_or_default()),
            // They come in another order there.
            kind: [0, 1, 2, 4, 3][kind as usize],
            faction,
            influence,
            time,
            target: None,
            generator: None,
            item: None,
            old: Role::None,
            new: Role::None,
            show: true,
            allowed: true,
        }
    }
    /// Asks plugins about an objective. What it gives and whether players are told, or `None`.
    fn ask_objective(&mut self, srv: &mut Server, mut event: ObjectiveCompleting) -> Option<((f32, f32), ObjectiveCompleting)> {
        if event.player.0 != 0 && self.wants::<ObjectiveCompleting>() {
            self.emit(srv, &mut event);
        }
        event.allowed.then_some(((event.influence, event.time), event))
    }
    fn tell_objective(&mut self, srv: &mut Server, done: ObjectiveCompleting) {
        if done.player.0 != 0 && self.wants::<ObjectiveCompleted>() {
            let ObjectiveCompleting { player, kind, faction, influence, time, target, generator, item, old, new, show, .. } = done;
            self.emit(srv, &mut ObjectiveCompleted { player, kind, faction, influence, time, target, generator, item, old, new, show });
        }
    }

    /// HumanKillObjective.OnKill, before the victim changes roles.
    pub(crate) fn kill_objective(&mut self, srv: &mut Server, victim: u32, handler: &DamageHandler) {
        let attacker = &handler.attacker;
        if !handler.kind.has_attacker() || attacker.hub.is_none_or(|h| self.current_role(h).is_none()) {
            return;
        }
        let faction = attacker.team().faction();
        if side_of(faction).is_none() || !self.valid_enemy(attacker.role, victim) {
            return;
        }
        let killed = self.hub_footprint(victim);
        let (influence, seconds) = match killed.1 {
            Role::Scp0492 => (0., -5.),
            r if r.team() == Team::Scps => (15., -10.),
            _ => (if crate::V14 { 1. } else { 2. }, -4.),
        };
        let event = ObjectiveCompleting { target: Some(Player(victim)), ..Self::objective(attacker.hub, KILL, faction, (influence, seconds)) };
        let Some((reward, event)) = self.ask_objective(srv, event) else { return };
        self.wave_reward(srv, event.faction, reward.0, reward.1);
        if event.show {
            self.send_objective(srv, KILL, reward, self.achiever(&event, attacker.hub, footprint(attacker)), |w| write_hub(w, &killed));
        }
        self.tell_objective(srv, event);
    }
    /// HumanKillObjective.IsValidEnemy.
    fn valid_enemy(&self, attacker: Role, victim: u32) -> bool {
        let Some(role) = self.current_role(victim).map(|r| r.role) else {
            return false;
        };
        let valid = match role.team() {
            Team::Scientists | Team::ClassD => {
                // ItemCategory.Firearm, Grenade and SpecialWeapon.
                let serial = self.held_serial(victim);
                let held = self.inventory(victim).and_then(|inv| inv.items.get(serial));
                held.and_then(|i| template(i.kind)).is_some_and(|t| matches!(t.category, 4 | 5 | 7))
            }
            Team::Scps => role != Role::Scp0492 || self.resurrections(victim) <= 1,
            Team::FoundationForces | Team::ChaosInsurgency => true,
            _ => false,
        };
        valid && self.enemy_of(attacker.team(), victim)
    }

    /// EscapeObjective.OnServerRoleSet, before the role changes.
    pub(crate) fn escape_objective(&mut self, srv: &mut Server, id: u32, next: Role, reason: RoleChangeReason) {
        if reason != RoleChangeReason::Escaped {
            return;
        }
        let Some(role) = self.current_role(id).map(|r| r.role) else {
            return;
        };
        let disarmed = self.is_disarmed(id);
        let faction = match (role.team().faction(), disarmed) {
            (faction, false) => faction,
            (Faction::FoundationStaff, true) => Faction::FoundationEnemy,
            (Faction::FoundationEnemy, true) => Faction::FoundationStaff,
            _ => return,
        };
        let (influence, seconds) = match (role, disarmed) {
            (Role::ClassD, false) => (5., -20.),
            (Role::ClassD, true) => (5., -10.),
            (Role::Scientist, false) => (5., -30.),
            (Role::Scientist, true) => (5., -20.),
            _ => (0., 0.),
        };
        let event = ObjectiveCompleting { old: role, new: next, ..Self::objective(Some(id), ESCAPE, faction, (influence, seconds)) };
        let Some((reward, event)) = self.ask_objective(srv, event) else { return };
        self.wave_reward(srv, event.faction, reward.0, reward.1);
        if event.show {
            self.send_objective(srv, ESCAPE, reward, self.achiever(&event, Some(id), (self.display_name(id), next)), |_| {});
        }
        self.tell_objective(srv, event);
    }

    /// GeneratorActivatedObjective.OnGeneratorEngaged.
    pub(crate) fn generator_objective(&mut self, srv: &mut Server, generator: usize, activator: &Footprint, computer: bool) {
        let reward = if computer { (3., -10.) } else { (0., 0.) };
        let faction = activator.role.team().faction();
        let generator = Some(api::Generator(generator as u32));
        let event = ObjectiveCompleting { generator, show: computer, ..Self::objective(activator.hub, GENERATOR, faction, reward) };
        let Some((reward, event)) = self.ask_objective(srv, event) else { return };
        self.wave_influence_add(srv, event.faction, reward.0);
        self.wave_advance(srv, event.faction, reward.1);
        if event.show {
            self.send_objective(srv, GENERATOR, reward, self.achiever(&event, activator.hub, footprint(activator)), |_| {});
        }
        self.tell_objective(srv, event);
    }

    /// ScpItemPickupObjective.OnItemAdded once the item is known to count.
    pub(crate) fn pickup_objective(&mut self, srv: &mut Server, id: u32, serial: u16, kind: ItemType) {
        use ItemType::*;
        let Some(role) = self.current_role(id).map(|r| r.role) else {
            return;
        };
        let consumable = matches!(kind, SCP500 | SCP207 | AntiSCP207 | SCP1853 | Scp021J);
        let reward = (1., if consumable { -2. } else { -5. });
        let faction = role.team().faction();
        let event = ObjectiveCompleting { item: Some(api::Item(serial.into())), ..Self::objective(Some(id), PICKUP, faction, reward) };
        let Some((reward, event)) = self.ask_objective(srv, event) else { return };
        self.wave_reward(srv, event.faction, reward.0, reward.1);
        if event.show {
            self.send_objective(srv, PICKUP, reward, self.achiever(&event, Some(id), self.hub_footprint(id)), |w| w.write_u8(kind as i32 as u8));
        }
        self.tell_objective(srv, event);
    }

    /// HumanDamageObjective.OnPlayerDamaged: every tenth of an SCP's health.
    pub(crate) fn damage_objective(&mut self, srv: &mut Server, victim: u32, handler: &DamageHandler) {
        let hurt = self.hub_footprint(victim);
        let faction = handler.attacker.team().faction();
        if hurt.1.team() != Team::Scps
            || hurt.1 == Role::Scp0492
            || !handler.kind.has_attacker()
            || side_of(faction).is_none()
        {
            return;
        }
        let Some(health) = self.stats(victim).map(|s| s.normalized(StatId::Health)) else {
            return;
        };
        let before = self.waves.health_tracker.get(&victim).copied().unwrap_or_default();
        let now = ((1. - health) * 100. / 10.).floor() as i32;
        if now >= 10 || now <= before {
            return;
        }
        self.waves.health_tracker.insert(victim, now);
        let steps = (now - before) as f32;
        let reward = (steps, -2. * steps);
        let event = ObjectiveCompleting { target: Some(Player(victim)), ..Self::objective(handler.attacker.hub, DAMAGE, faction, reward) };
        let Some((reward, event)) = self.ask_objective(srv, event) else { return };
        self.wave_advance(srv, event.faction, reward.1);
        self.wave_influence_add(srv, event.faction, reward.0);
        if event.show {
            self.send_objective(srv, DAMAGE, reward, self.achiever(&event, handler.attacker.hub, footprint(&handler.attacker)), |w| write_hub(w, &hurt));
        }
        self.tell_objective(srv, event);
    }
}
fn footprint(f: &Footprint) -> Hub {
    (f.nickname.clone().unwrap_or_default(), f.role)
}
fn write_hub(w: &mut NetworkWriter, (name, role): &Hub) {
    w.write_string(Some(name)).unwrap();
    w.write_i8(*role as i8);
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::{damage::Kind, test_support::Lobby};

    #[tokio::test]
    async fn scp_damage_and_kills_reward_the_attacking_faction() {
        let mut l = Lobby::new(2, Default::default()).await;
        let (a, b) = (l.players[0], l.players[1]);
        l.set_role(a, Role::ClassD);
        l.set_role(b, Role::Scp173);
        l.world.server_set_effect(b, 35, 0);
        l.world.stats_mut(b).set(StatId::HumeShield, 0., 0.);
        l.drain();
        let max = l.world.stats(b).unwrap().max(StatId::Health);
        let hit = |l: &mut Lobby, damage: f32| {
            let handler = DamageHandler::new(Kind::Firearm(Default::default()), damage, l.world.footprint(a));
            l.world.damage_objective(&mut l.server, b, &handler);
            handler
        };
        l.world.stats_mut(b).set(StatId::Health, max * 0.65, 0.);
        hit(&mut l, 1.);
        assert_eq!(l.world.wave_influence(Role::ClassD), 3.);
        hit(&mut l, 1.);
        assert_eq!(l.world.wave_influence(Role::ClassD), 3.);
        let sent = l.outgoing(a, MESSAGE);
        assert_eq!(sent.len(), 1);
        let mut head = DAMAGE.to_le_bytes().to_vec();
        head.extend(3f32.to_le_bytes());
        head.extend((-6f32).to_le_bytes());
        assert!(sent[0].windows(12).any(|w| w == head));
        // The kill of an SCP, then of an unarmed scientist, which is worthless.
        let handler = DamageHandler::new(Kind::Firearm(Default::default()), -1., l.world.footprint(a));
        l.world.kill_objective(&mut l.server, b, &handler);
        assert_eq!(l.world.wave_influence(Role::ClassD), 18.);
        l.set_role(b, Role::Scientist);
        assert!(l.world.waves.health_tracker.is_empty());
        l.world.kill_objective(&mut l.server, b, &handler);
        assert_eq!(l.world.wave_influence(Role::ClassD), 18.);
        let gun = l.world.server_add_item(&mut l.server, b, ItemType::GunCOM15).unwrap();
        l.world.server_select_item(&mut l.server, b, gun);
        l.world.kill_objective(&mut l.server, b, &handler);
        assert_eq!(l.world.wave_influence(Role::ClassD), crate::by_version(19., 20.));
    }
}
