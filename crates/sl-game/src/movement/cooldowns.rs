//! The cooldowns of the abilities of SCPs: Christmas.Scp2536.Gifts.AbilityCooldownReset clears them, and plugins write into them.
use super::{scp049, scp173, scp939, Role};
use crate::{subroutines::Recipients::Ready, World};
use sl_core::Server;

/// Scp096ChargeAbility in the SCP-096 subroutine order.
const CHARGE: u8 = 5;

impl World {
    /// CanBeGranted: whether any of the role's abilities is on cooldown.
    pub(crate) fn ability_cooldowns(&self, id: u32, now: f64) -> bool {
        let m = &self.movement;
        match self.current_role(id).map(|r| r.role) {
            Some(Role::Scp173) => {
                m.statues.get(&id).is_some_and(|s| !s.breakneck_cd.is_ready(now) || !s.tantrum_cd.is_ready(now))
            }
            Some(Role::Scp939) => m.dogs.get(&id).is_some_and(|d| !d.cloud_cd.is_ready(now)),
            Some(Role::Scp049) => {
                m.doctors.get(&id).is_some_and(|d| !d.sense.is_ready(now) || !d.call.is_ready(now))
            }
            Some(Role::Scp096) => m.motors.get(&id).is_some_and(|m| !m.rage.cooldown.is_ready(now)),
            _ => false,
        }
    }
    /// ServerGrant: clears and resends them.
    pub(crate) fn clear_ability_cooldowns(&mut self, srv: &mut Server, id: u32) {
        let role = self.current_role(id).map(|r| r.role);
        let m = &mut self.movement;
        match role {
            Some(Role::Scp173) => {
                if let Some(s) = m.statues.get_mut(&id) {
                    s.breakneck_cd.clear();
                    s.tantrum_cd.clear();
                }
                self.sync_173(srv, id, scp173::BREAKNECK, Ready);
                self.sync_173(srv, id, scp173::TANTRUM, Ready);
            }
            Some(Role::Scp939) => {
                if let Some(d) = m.dogs.get_mut(&id) {
                    d.cloud_cd.clear();
                }
                self.disclose_939(srv, id, scp939::CLOUD, Ready);
            }
            Some(Role::Scp049) => {
                if let Some(d) = m.doctors.get_mut(&id) {
                    d.sense.clear();
                    d.call.clear();
                }
                self.sync_doctor(srv, id, scp049::SENSE, Ready);
                self.sync_doctor(srv, id, scp049::CALL, Ready);
            }
            Some(Role::Scp096) => {
                if let Some(m) = m.motors.get_mut(&id) {
                    m.rage.cooldown.clear();
                }
                self.sync_096(srv, id, CHARGE);
            }
            _ => {}
        }
    }
    /// Takes over what a plugin wrote into an ability, by the names of the class and the field in the game: a cooldown with the
    /// time of its end and that of its start, or a state. False if the server has nothing of the kind.
    pub(crate) fn set_ability(&mut self, srv: &mut Server, id: u32, class: &str, field: &str, [value, start]: [f64; 2]) -> bool {
        let Some(role) = self.current_role(id).map(|r| r.role) else { return false };
        if !value.is_finite() || !start.is_finite() {
            return false;
        }
        let m = &mut self.movement;
        let cooldown = match role {
            Role::Scp049 => m.doctors.get_mut(&id).and_then(|d| d.cooldown(class, field)),
            Role::Scp079 if class == "Scp079DoorLockChanger" => self.computers.get_mut(&id).map(|c| c.lock_cooldown()),
            Role::Scp096 => m.motors.get_mut(&id).and_then(|m| m.rage.cooldown(class, field)),
            Role::Scp106 if class == "Scp106SinkholeController" => m.motors.get_mut(&id).map(|m| &mut m.sinkhole.cooldown),
            Role::Scp173 => m.statues.get_mut(&id).and_then(|s| s.cooldown(class, field)),
            Role::Scp939 => m.dogs.get_mut(&id).and_then(|d| d.cooldown(class, field)),
            Role::Scp3114 => m.skeletons.get_mut(&id).and_then(|s| s.cooldown(class, field)),
            Role::Scp953 => m.foxes.get_mut(&id).and_then(|f| f.cooldown(class, field)),
            _ if class == "Scp1507VocalizeAbility" => m.flamingos.get_mut(&id).map(|f| f.vocalize()),
            _ => None,
        };
        if let Some(cooldown) = cooldown {
            (cooldown.next_use, cooldown.initial) = (value, start);
            return true;
        }
        let on = value != 0.;
        match (role, class) {
            (Role::Scp079, _) => match self.computers.get_mut(&id).and_then(|c| c.time(class)) {
                Some(time) => *time = value,
                None => return false,
            },
            (Role::Scp049, scp049::SENSE) if !on => self.lose_target(srv, id),
            (Role::Scp096, "Scp096StateController") => return self.set_096_state(srv, id, field == "AbilityState", value as u8),
            (Role::Scp106, "Scp106StalkAbility") if self.movement.motors.get(&id).is_some_and(|m| m.effects.stalking != on) => self.set_stalk(srv, id, on),
            (Role::Scp173, scp173::BREAKNECK) => self.set_breakneck(srv, id, on),
            (Role::Scp173, "Scp173BlinkTimer") => return self.movement.statues.get_mut(&id).is_some_and(|s| s.set_blink(field, value)),
            _ => return false,
        }
        true
    }
    #[cfg(test)]
    pub(crate) fn start_ability_cooldowns(&mut self, id: u32, now: f64) {
        let m = &mut self.movement;
        m.statues.entry(id).and_modify(|s| s.tantrum_cd.trigger(now, 9.));
        m.dogs.entry(id).and_modify(|d| d.cloud_cd.trigger(now, 9.));
        m.doctors.entry(id).and_modify(|d| d.sense.trigger(now, 9.));
        m.motors.entry(id).and_modify(|m| m.rage.cooldown.trigger(now, 9.));
    }
}
