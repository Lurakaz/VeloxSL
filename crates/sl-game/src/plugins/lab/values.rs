//! Numbers of the map and the round that LabAPI plugins find in fields of the game's classes.
//!
//! Plugins can write into those fields as well, and nothing in the original game tells anybody when they do. So both sides keep
//! what they last heard from the other, and tell what differs from it. `dotnet/Bridge/Acts/Shared.cs` has the other half: the
//! same kinds, with their fields in the same order.
use super::{news, say};
use crate::{round::RoundEvent, stats::StatId, World};
use sl_core::Server;

/// What a value belongs to.
pub(in crate::plugins) mod kind {
    pub const ROUND: u8 = 0;
    pub const DOOR: u8 = 1;
    /// A door of a lift.
    pub const STOP: u8 = 2;
    pub const LIFT: u8 = 3;
    pub const GENERATOR: u8 = 4;
    /// A chamber of a locker. Its number is that of the locker times 256, plus its own.
    pub const CHAMBER: u8 = 5;
    pub const LIGHT: u8 = 6;
    pub const TESLA: u8 = 7;
    pub const WINDOW: u8 = 8;
    pub const WAVE: u8 = 9;
    pub const WARHEAD: u8 = 10;
    pub const MACHINE: u8 = 11;
    pub const INTERCOM: u8 = 12;
    pub const DECONTAMINATION: u8 = 13;
    pub const SERVER: u8 = 14;
    /// A way out of the pocket dimension: where it is, and whether it is one.
    pub const EXIT: u8 = 15;
    /// The body of a pickup in the physics, by the number of the object. Only on request.
    pub const BODY: u8 = 16;
    /// How an item is used, by its serial. Only on request, too.
    pub const USE: u8 = 17;
    /// A puddle, a sinkhole or a cloud, by the number of the object.
    pub const HAZARD: u8 = 18;
    /// What a pickup keeps, by the number of the object. Only on request.
    pub const PICKUP: u8 = 19;
    /// The numbers of a grenade that flies, by that of the object.
    pub const PROJECTILE: u8 = 20;
    /// A workstation, by the number of the object.
    pub const STATION: u8 = 21;
    /// How fast the shield of a role comes back and when, by the player.
    pub const SHIELD: u8 = 22;
    /// What else there is to know about a player. Only on request.
    pub const PERSON: u8 = 23;
    /// A part of somebody's artificial health, by its kill code. Only on request.
    pub const PROCESS: u8 = 24;
    /// How long an effect of a player lasts altogether, by the player and the number of the effect. Only on request, and what is written is how long it still
    /// lasts.
    pub const EFFECT: u8 = 25;
    /// What a door does to whoever stands in it while it closes, by the number of the door.
    pub const CRUSHER: u8 = 26;
    /// The gate of SCP-173 in 14.2.9, which opens later than the round starts, by the number of the door.
    pub const TIMED: u8 = 27;
}

fn on(b: bool) -> f64 {
    f64::from(u8::from(b))
}

impl World {
    /// Shows all of them. Those that change in every frame are 0 here, .NET asks for them when a plugin does.
    fn lab_values(&self, mut show: impl FnMut(u8, u32, &[f64])) {
        let control = &self.round;
        let sum = control.summary.as_ref();
        let count = |of: fn(&crate::round::RoundSummary) -> i32| sum.map_or(0., |s| f64::from(of(s)));
        show(
            kind::ROUND,
            0,
            &[
                on(control.round_lock),
                on(control.lobby_lock),
                on(sum.is_some_and(|s| s.keep_round_on_one)),
                f64::from(self.extra_targets()),
                count(|s| s.kills),
                count(|s| s.escaped_class_d),
                count(|s| s.escaped_scientists),
                count(|s| s.surviving_scps),
                count(|s| s.killed_by_scps),
                count(|s| s.changed_into_zombies),
                self.round_start_timer().map_or(-2., f64::from),
                on(sum.is_some_and(|s| s.is_round_ended)),
                self.respawns_left().into(),
                on(self.scp_overflow.is_some()),
                self.scp_overflow.unwrap_or(self.plugins.lab.overflow).into(),
                // Only 14.2.9 has a setting for it.
                on(crate::V14 && self.auth.config.enable_fast_round_restart),
            ],
        );
        for i in 0..self.doors.len() {
            show(kind::DOOR, i as u32, &self.door_values(i));
        }
        for (i, values) in self.hazards.triggers.crusher_values() {
            show(kind::CRUSHER, i as u32, &values);
        }
        for &(i, after, open) in &self.doors.timed {
            show(kind::TIMED, i as u32, &[after.into(), on(open)]);
        }
        for (i, (lift, stop, _)) in self.lift_stops().enumerate() {
            show(kind::STOP, i as u32, &self.lift_stop_values(lift, stop));
        }
        for i in 0..self.layout.elevators.len() {
            let lift = &self.layout.elevators[i];
            show(kind::LIFT, i as u32, &[on(self.lift_dynamic_lock(i)), f64::from(lift.sequence()), lift.level() as f64, lift.last_level() as f64]);
        }
        for i in 0..self.generator_count() {
            show(kind::GENERATOR, i as u32, &self.generator_values(i));
        }
        let lockers = &self.inventory.lockers;
        for i in 0..lockers.count() {
            for (c, values) in (0..).map_while(|c| Some((c, lockers.chamber_values(i, c)?))) {
                show(kind::CHAMBER, (i << 8 | c) as u32, &values);
            }
        }
        for i in 0..self.light_count() {
            show(kind::LIGHT, i as u32, &self.light_values(i));
        }
        for i in 0..self.teslas.gates.len() {
            let [trigger, idle, windup, cooldown] = self.teslas.gates[i].numbers.map(f64::from);
            show(kind::TESLA, i as u32, &[self.tesla_inactive(i).into(), trigger, idle, windup, cooldown]);
        }
        for i in 0..self.layout.scene.window_count() {
            show(kind::WINDOW, i as u32, &[self.window_health(i).into()]);
        }
        for i in 0..4 {
            let [tokens, interval, _, _, forced, stage] = self.wave_values(i);
            show(kind::WAVE, i as u32, &[tokens, interval, 0., 0., forced, stage]);
        }
        show(kind::WARHEAD, 0, &self.warhead_values());
        let [knob, duration, close, upgrade, open] = self.scp914_times().map(f64::from);
        let machine = [f64::from(self.knob() as u8), knob, duration, close, upgrade, open, on(self.scp914_state().0), 0.];
        show(kind::MACHINE, 0, &machine);
        show(kind::INTERCOM, 0, &[self.intercom.state.into(), self.intercom.next]);
        // Only DecontaminationController of 14.2.9 has a TimeOffset and a RoundStartTime.
        let gas = [self.decon_status().into(), self.decon_offset().into(), self.decon_start()];
        show(kind::DECONTAMINATION, 0, if crate::V14 { &gas } else { &gas[..1] });
        for (i, exit) in self.pocket.teleports.iter().enumerate() {
            let [x, y, z] = exit.position.map(f64::from);
            show(kind::EXIT, i as u32, &[x, y, z, on(exit.exit)]);
        }
        for (net, status, known) in self.stations() {
            show(kind::STATION, net, &[status.into(), known.unwrap_or(0).into()]);
        }
        for id in self.hub_ids() {
            if let Some(numbers) = self.hume_numbers(id) {
                show(kind::SHIELD, id, &numbers.map(f64::from));
            }
        }
        for net in self.tunable_projectiles() {
            show(kind::PROJECTILE, net, &self.projectile_numbers(net).unwrap_or_default().map(f64::from));
        }
        for net in self.hazard_objects() {
            let mut values = self.hazard_values(net).unwrap_or_default().map(f64::from);
            // How long it has been there.
            values[8] = 0.;
            show(kind::HAZARD, net, &values);
        }
        show(kind::SERVER, 0, &self.server_values());
    }
    /// What plugins can change of the configuration while the server runs.
    fn server_values(&self) -> [f64; 14] {
        let c = &self.auth.config;
        [
            on(c.friendly_fire),
            c.max_players.into(),
            c.reserved_slots.into(),
            c.server_tickrate.into(),
            on(c.idle_mode_enabled),
            on(self.plugins.rules.idle_paused),
            on(c.spawn_protect_enabled),
            on(c.spawn_protect_can_shoot),
            on(c.spawn_protect_prevent_all),
            c.spawn_protect_time.into(),
            on(!self.scene_config.achievements_enabled()),
            c.player_list_title_rate.into(),
            self.friendly_fire_multiplier().into(),
            on(self.friendly_fire.paused),
        ]
    }
    fn set_server_value(&mut self, field: u8, value: f64) -> Option<()> {
        let yes = value != 0.;
        let c = &mut self.auth.config;
        let event = match field {
            1 | 2 => {
                *(if field == 1 { &mut c.max_players } else { &mut c.reserved_slots }) = (value as i32).max(0);
                Some(RoundEvent::Slots { most: c.max_players, reserved: c.reserved_slots })
            }
            3 => {
                c.server_tickrate = Some(value as i16).filter(|&rate| rate >= -1 && rate != 0).unwrap_or(60);
                Some(RoundEvent::Tickrate(c.server_tickrate))
            }
            4 => {
                c.idle_mode_enabled = yes;
                Some(RoundEvent::IdleEnabled(yes))
            }
            5 => {
                self.plugins.rules.idle_paused = yes;
                Some(RoundEvent::IdlePaused(yes))
            }
            // The rest tells nobody.
            _ => {
                match field {
                    0 => self.set_friendly_fire(yes),
                    6 => {
                        c.spawn_protect_enabled = yes;
                        self.refresh_protection();
                    }
                    7 => c.spawn_protect_can_shoot = yes,
                    8 => c.spawn_protect_prevent_all = yes,
                    9 => c.spawn_protect_time = value as f32,
                    10 => self.disable_achievements(yes),
                    11 => c.player_list_title_rate = (value as f32).max(0.),
                    12 => self.plugins.rules.friendly_fire = Some(crate::plugins::finite(value as f32).max(0.)),
                    13 => self.friendly_fire.paused = yes,
                    _ => return None,
                }
                None
            }
        };
        self.round.events.extend(event);
        Some(())
    }
    /// Tells .NET what changed.
    pub(super) fn lab_say_values(&mut self, out: &mut Vec<u8>) {
        let mut seen = std::mem::take(&mut self.plugins.lab.seen.values);
        let (mut at, mut changed) = (0, Vec::new());
        self.lab_values(|kind, index, values| {
            let end = at + values.len();
            if seen.len() < end {
                seen.resize(end, f64::NAN);
            }
            if seen[at..end] != *values {
                seen[at..end].copy_from_slice(values);
                changed.push((kind, index, values.to_vec()));
            }
            at = end;
        });
        seen.truncate(at);
        self.plugins.lab.seen.values = seen;
        if !changed.is_empty() {
            say(out, news::VALUES, &changed);
        }
        let hits = self.lab_hits();
        if !hits.is_empty() {
            say(out, news::HITS, &hits);
        }
    }
    /// One of them as it is now.
    pub(in crate::plugins) fn lab_value(&self, srv: &Server, kind: u8, index: u32, field: u8) -> Option<f64> {
        if kind == kind::WAVE {
            return (index < 4).then(|| self.wave_values(index as usize)).and_then(|v| v.get(usize::from(field)).copied());
        }
        if (kind, field) == (kind::MACHINE, 7) {
            return Some(self.scp914_state().1.into());
        }
        if kind == kind::BODY {
            let body = self.inventory.pickups.bodies.get(&index)?;
            let ([x, y, z], [a, b, c]) = (<[f32; 3]>::from(body.velocity), <[f32; 3]>::from(body.angular));
            let values = [x, y, z, a, b, c, f32::from(u8::from(body.sleeping)), f32::from(u8::from(body.kinematic)), body.mass(), f32::from(u8::from(body.weightless)), f32::from(body.locks)];
            return values.get(usize::from(field)).copied().map(f64::from);
        }
        if kind == kind::PROCESS {
            let mut all = self.hub_ids().into_iter().filter_map(|id| self.stats(id)).flat_map(|s| s.ahp_processes());
            let mut process = *all.find(|p| p.kill_code as u32 == index)?;
            return process.number(field).map(|n| f64::from(*n));
        }
        if kind == kind::EFFECT {
            let effects = self.get::<crate::state::PlayerEffectsController>(index, 2)?;
            return Some(effects.duration(field.into()).into());
        }
        if kind == kind::HAZARD {
            return self.hazard_values(index)?.get(usize::from(field)).copied().map(f64::from);
        }
        if kind == kind::PICKUP {
            return self.pickup_value(index, field);
        }
        if kind == kind::PERSON {
            let stats = self.stats(index)?;
            let (left, total) = self.scp096_rage(index);
            let (form, changing) = self.fox_form(index);
            let voice = &self.sessions.get(&index)?.voice;
            let values = [
                stats.max(StatId::Ahp),
                f32::from(u8::from(voice.global)),
                stats.cur(StatId::Vigor),
                stats.cur(StatId::Essence),
                stats.max(StatId::Essence),
                left,
                total,
                form as f32,
                changing,
                self.scan_filters(index).into(),
                f32::from(u8::from(self.motor_capsule(index).is_some_and(|(_, _, grounded, _)| grounded))),
                voice.last_channel().into(),
                f32::from(u8::from(voice.sending(srv.local_time()))),
                self.sessions.get(&index)?.aspect,
            ];
            return values.get(usize::from(field)).copied().map(f64::from);
        }
        if kind == kind::USE {
            return self.usable_values(u16::try_from(index).ok()?)?.get(usize::from(field)).copied();
        }
        let mut found = None;
        self.lab_values(|k, i, values| {
            if (k, i) == (kind, index) {
                found = values.get(usize::from(field)).copied();
            }
        });
        found
    }
    /// Takes over what a plugin wrote.
    pub(in crate::plugins) fn set_lab_value(&mut self, srv: &mut Server, kind: u8, index: u32, field: u8, value: f64) -> Option<()> {
        if !value.is_finite() {
            return None;
        }
        let i = index as usize;
        let yes = value != 0.;
        match kind {
            kind::ROUND => match field {
                0 => self.round.round_lock = yes,
                1 => self.round.lobby_lock = yes,
                3 => self.set_extra_targets(value as i32),
                10 => self.set_round_start_timer(value as i16),
                12 => self.set_respawns_left(srv, value as i32),
                13 => self.scp_overflow = yes.then_some(self.scp_overflow.unwrap_or(self.plugins.lab.overflow)),
                14 => {
                    self.plugins.lab.overflow = value as f32;
                    self.scp_overflow = self.scp_overflow.map(|_| value as f32);
                }
                15 if crate::V14 => self.auth.config.enable_fast_round_restart = yes,
                _ => {
                    let sum = self.round.summary.as_mut()?;
                    match field {
                        2 => sum.keep_round_on_one = yes,
                        4 => sum.kills = value as i32,
                        5 => sum.escaped_class_d = value as i32,
                        6 => sum.escaped_scientists = value as i32,
                        7 => sum.surviving_scps = value as i32,
                        8 => sum.killed_by_scps = value as i32,
                        9 => sum.changed_into_zombies = value as i32,
                        _ => return None,
                    }
                }
            },
            kind::DOOR => self.set_door_value(i, field, value),
            kind::CRUSHER => return self.hazards.triggers.set_crusher_value(i, field, value),
            kind::TIMED => {
                let gate = self.doors.timed.iter_mut().find(|t| t.0 == i)?;
                match field {
                    0 => gate.1 = value as f32,
                    _ => gate.2 = yes,
                }
            }
            kind::STOP => {
                let (lift, stop, _) = self.lift_stops().nth(i)?;
                self.set_lift_stop_value(lift, stop, field, value);
            }
            kind::LIFT if i < self.layout.elevators.len() && field == 0 => self.set_lift_dynamic_lock(i, yes),
            kind::GENERATOR if i < self.generator_count() => self.set_generator_value(srv, i, field, value),
            kind::CHAMBER => self.set_chamber_value(srv, i >> 8, i & 0xff, field, value),
            kind::LIGHT if i < self.light_count() => self.set_light_value(i, field, value),
            kind::TESLA if i < self.teslas.gates.len() && field == 0 => self.set_tesla_inactive(i, value as f32),
            kind::TESLA => *self.teslas.gates.get_mut(i)?.numbers.get_mut(usize::from(field) - 1)? = (value as f32).clamp(0., 1e4),
            kind::WINDOW if i < self.layout.scene.window_count() => {
                let damage = self.window_health(i) - value as f32;
                self.damage_window(srv, i, damage, None);
            }
            kind::WAVE if i < 4 => self.set_wave_value(srv, i, field, value),
            kind::WARHEAD => self.set_warhead_value(field, value),
            kind::MACHINE if field == 0 => self.set_knob(srv, sl_plugin::types::KnobSetting::from_index(value as usize)?),
            kind::MACHINE if (1..6).contains(&field) => self.set_scp914_time(usize::from(field) - 1, value as f32),
            kind::MACHINE if field == 7 => self.set_scp914_remaining(value as f32),
            kind::INTERCOM => match field {
                0 => self.set_intercom_state(srv, value as u8),
                _ => self.intercom.next = value,
            },
            kind::DECONTAMINATION if crate::V14 && field == 1 => self.offset_decon(value as f32),
            kind::DECONTAMINATION if crate::V14 && field == 2 => self.start_decon(value),
            kind::DECONTAMINATION => self.override_decon(srv, value as u8),
            kind::SERVER => return self.set_server_value(field, value),
            kind::EXIT if field == 3 => self.set_teleport(i, yes),
            kind::HAZARD => self.set_hazard_value(index, field, value as f32),
            kind::PROJECTILE => self.set_projectile_number(index, field.into(), value as f32),
            kind::PERSON => {
                let now = srv.local_time();
                let value = value as f32;
                if field == 1 {
                    self.sessions.get_mut(&index)?.voice.global = yes;
                    return Some(());
                }
                self.sessions.get(&index)?;
                let stats = self.stats_mut(index);
                match field {
                    0 => stats.set_max(StatId::Ahp, value, now),
                    2 => stats.set(StatId::Vigor, value.clamp(0., 1.), now),
                    3 => stats.set(StatId::Essence, value.max(0.), now),
                    4 => stats.set_max(StatId::Essence, value.max(0.), now),
                    _ => return None,
                };
            }
            kind::PROCESS => {
                let whose = self.hub_ids().into_iter().find(|&id| self.stats(id).is_some_and(|s| s.has_ahp_process(index as i32)))?;
                *self.stats_mut(whose).ahp_process_mut(index as i32)?.number(field)? = value as f32;
            }
            kind::SHIELD => {
                self.hume_numbers(index)?;
                *self.stats_mut(index).hume_tuned.get_mut(usize::from(field))? = Some(value as f32);
            }
            kind::EFFECT => {
                self.get::<crate::state::PlayerEffectsController>(index, 2)?;
                self.edit::<crate::state::PlayerEffectsController>(index, 2, 0).set_time_left(field.into(), (value as f32).max(0.));
            }
            kind::STATION => match field {
                0 => self.change_station(srv, index, Some(value as u8), None),
                _ => self.change_station(srv, index, None, Some(value as u32).filter(|id| self.sessions.contains_key(id))),
            },
            kind::PICKUP => return self.set_pickup_value(index, field, value),
            kind::USE => return self.set_usable_value(u16::try_from(index).ok()?, field, value),
            kind::BODY => {
                let body = self.inventory.pickups.bodies.get_mut(&index)?;
                let axis = usize::from(field % 3);
                match field {
                    0..=2 => body.velocity[axis] = value as f32,
                    3..=5 => body.angular[axis] = value as f32,
                    6 if yes => body.rest(),
                    6 => body.wake(),
                    7 => body.kinematic = yes,
                    8 => body.set_mass(value as f32),
                    9 => body.weightless = yes,
                    10 => body.locks = value as u8 & 63,
                    _ => return None,
                }
                if field < 6 || field == 7 && !yes || field > 8 {
                    body.wake();
                }
            }
            _ => return None,
        }
        Some(())
    }
}
