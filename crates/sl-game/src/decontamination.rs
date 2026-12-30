//! DecontaminationController, Facility level2 path 14270.
use crate::HashMap;
use crate::{
    damage::{translations, DamageHandler},
    facility::subtitle,
    layout::doors::OpenerEvent,
    state::{Decontamination, PlayerEffectsController},
    World, V14,
};
use sl_core::{Server, RELIABLE};
use sl_mirror::{message_id, NetworkWriter};

const ELAPSED: &str = "LightContainmentZoneDecontamination.DecontaminationElapsedMessage";
const ANNOUNCEMENT: &str = "LightContainmentZoneDecontamination.DecontaminationAnnouncementMessage";
const DECONTAMINATING: usize = 13; // PlayerEffectsController.Awake
const LCZ: u8 = 1;
const LIFTS: &[i32] = &[2, 3, 4, 5, 12, 13]; // LczA01 through LczC02
const LOCK: u16 = 0x10;
pub(crate) const DISABLED: u8 = 1;
pub(crate) const ACTIVE: u8 = 2;

#[derive(Clone, Copy)]
struct Phase {
    minutes: f32,
    subtitle: Option<(u8, &'static str)>,
}
// TimeTrigger is in real minutes. GameTime (15, 10, 5, ...) is only used by
// the client's clock. Even the silent checkpoint phase sends an announcement.
const PHASES: [Phase; 7] = [
    Phase {
        minutes: 0.7,
        subtitle: Some((19, "")),
    },
    Phase {
        minutes: 4.,
        subtitle: Some((20, "10")),
    },
    Phase {
        minutes: 7.3,
        subtitle: Some((20, "5")),
    },
    Phase {
        minutes: 10.6,
        subtitle: Some((21, "")),
    },
    Phase {
        minutes: 11.1,
        subtitle: Some((22, "")),
    },
    Phase {
        minutes: 11.25,
        subtitle: None,
    },
    Phase {
        minutes: 11.75,
        subtitle: Some((23, "")),
    },
];

#[derive(Default)]
struct Exposure {
    zone: Option<u8>,
    ticks: u32,
    time_left: f32,
}

#[derive(Default)]
pub(crate) struct Controller {
    phase: usize,
    elapsed: f32,
    /// What 14.2.9 has besides.
    older: Older,
    players: HashMap<u32, Exposure>,
    hubs: Vec<u32>,
}

/// Its clock runs on when the decontamination is off, and shows the time since the round started plus an offset.
#[derive(Default)]
struct Older {
    start: f64,
    offset: f32,
    /// _justJoinedCooldown: announcements wait until it is 10.
    joined: f32,
    /// _stopUpdating
    stopped: bool,
    /// _decontaminationBegun
    begun: bool,
    /// The timer of KillPlayers.
    look: f32,
}

impl Controller {
    pub(crate) fn remove(&mut self, id: u32) {
        self.players.remove(&id);
    }
    pub(crate) fn elapsed_message(&self) -> NetworkWriter {
        let mut w = NetworkWriter::new();
        w.write_u16(const { message_id(ELAPSED) });
        w.write_f32(self.elapsed);
        w
    }
}

impl World {
    /// Seconds of the timer.
    pub(crate) fn decon_elapsed(&self) -> f32 {
        self.decon.elapsed
    }
    pub(crate) fn decon_status(&self) -> u8 {
        self.decon_id
            .and_then(|(n, c)| self.get::<Decontamination>(n, c))
            .map_or(DISABLED, |d| d.status)
    }

    /// DecontaminationController.IsDecontaminating.
    pub(crate) fn decontaminating(&self) -> bool {
        if V14 {
            self.decon.older.begun
        } else {
            self.decon_status() == ACTIVE
        }
    }
    /// The offset plugins can give the clock of 14.2.9.
    pub(crate) fn decon_offset(&self) -> f32 {
        self.decon.older.offset
    }
    /// RoundStartTime of 14.2.9. Plugins write into it: with -1 the clock never runs.
    pub(crate) fn decon_start(&self) -> f64 {
        self.decon.older.start
    }
    pub(crate) fn start_decon(&mut self, at: f64) {
        self.decon.older.start = at;
        #[cfg(feature = "v14")]
        if let Some((n, c)) = self.decon_id {
            self.edit::<Decontamination>(n, c, 1).start = at;
        }
    }
    pub(crate) fn offset_decon(&mut self, seconds: f32) {
        if !seconds.is_finite() {
            return;
        }
        (self.decon.older.offset, self.decon.older.joined) = (seconds, 9.);
        #[cfg(feature = "v14")]
        if let Some((n, c)) = self.decon_id {
            self.edit::<Decontamination>(n, c, 8).offset = seconds;
        }
    }
    /// The clients only learn when it runs for them.
    fn send_decon_time(&self, srv: &mut Server) {
        if !V14 {
            self.send_authenticated(srv, &self.decon.elapsed_message());
        }
    }

    fn announce_decon(&mut self, srv: &mut Server) {
        let i = self.decon.phase;
        let last = i == PHASES.len() - 1;
        if !V14 {
            tell!(self, srv, DecontaminationAnnounced { phase: i as u32 });
            let mut w = NetworkWriter::new();
            w.write_u16(const { message_id(ANNOUNCEMENT) });
            w.write_i32(i as i32);
            self.send_authenticated(srv, &w);
        }
        // Right after somebody moved the clock of 14.2.9, it passes its phases in silence.
        let heard = !V14 || self.decon.older.joined >= 10.;
        if let Some((kind, arg)) = PHASES[i].subtitle.filter(|_| heard) {
            let arg = Some(arg).filter(|a| !V14 || !a.is_empty());
            let message = subtitle(kind, arg);
            for (&id, s) in &self.sessions {
                let pov = self.deaths.spectating.get(&id).copied().unwrap_or(id);
                // SCP-079 (and its spectators) hear it from the current camera's room.
                let position = self
                    .camera_position(pov)
                    .or_else(|| srv.identity(pov).map(|p| p.position));
                if last || position.is_some_and(|p| self.layout.room_zone(p) == Some(LCZ))
                {
                    srv.send_bytes(s.conn, message.as_slice(), RELIABLE);
                }
            }
        }
        if last {
            self.override_decon(srv, ACTIVE);
        } else if i == 5 {
            self.trigger_door_event(OpenerEvent::DeconEvac);
        }
        self.decon.phase = (i + 1).min(PHASES.len() - 1);
        if V14 && last {
            self.decon.older.stopped = true;
        } else if V14 {
            tell!(self, srv, DecontaminationAnnounced { phase: i as u32 });
        }
        // Final phase sends twice: the override and the phase change each send.
        self.send_decon_time(srv);
    }

    /// Returns whether it was running.
    /// The text plugins put on the displays of the lifts.
    pub(crate) fn set_decon_text(&mut self, text: Option<String>) {
        if let Some((n, c)) = self.decon_id {
            self.edit::<Decontamination>(n, c, Decontamination::TEXT).text = crate::state::Text(text);
        }
    }
    pub(crate) fn disable_decon(&mut self, srv: &mut Server) -> bool {
        let running = self.decon_status() != DISABLED;
        if running {
            self.override_decon(srv, DISABLED);
        }
        running
    }

    pub(crate) fn override_decon(&mut self, srv: &mut Server, mut status: u8) {
        let Some((n, c)) = self.decon_id else { return };
        // 14.2.9 asks after it said so.
        if !V14 && status == ACTIVE && !allowed!(self, srv, DecontaminationStarting {}) {
            // The timer would ask again in the next frame.
            status = DISABLED;
        }
        if self.decon_status() != status {
            self.edit::<Decontamination>(n, c, Decontamination::STATUS).status = status;
        }
        if V14 && status == ACTIVE && !allowed!(self, srv, DecontaminationStarting {}) {
            return;
        }
        if status == ACTIVE {
            // FinishDecontamination, which ForceDecontamination calls as well.
            self.log(crate::server_logs::Module::GameLogic, crate::server_logs::Type::GameEvent, "Decontamination started.");
            self.trigger_door_event(OpenerEvent::DeconFinish);
            self.lock_elevators(LIFTS, LOCK, true);
            self.evacuate_lifts(LIFTS);
            let config = &self.auth.config;
            if config.auto_decon_broadcast_enabled && !self.decon.older.begun {
                self.facility_broadcast(
                    srv,
                    &config.auto_decon_broadcast_message,
                    config.auto_decon_broadcast_time,
                );
            }
            self.decon.older.begun = V14;
            self.decon.older.look = 1.;
            tell!(self, srv, DecontaminationStarted {});
        } else {
            self.lock_elevators(LIFTS, LOCK, false);
            self.trigger_door_event(OpenerEvent::DeconReset);
            for id in self.hub_ids() {
                self.set_decon_effect(id, false);
            }
            self.decon.players.clear();
        }
        self.send_decon_time(srv);
    }

    fn set_decon_effect(&mut self, id: u32, enabled: bool) {
        let value = u8::from(enabled);
        if self
            .get::<PlayerEffectsController>(id, 2)
            .is_some_and(|e| e.values[DECONTAMINATING] != value)
        {
            self.edit::<PlayerEffectsController>(id, 2, 1)
                .change(DECONTAMINATING, value);
        }
    }

    /// ServersideSetup and UpdateTime of 14.2.9.
    fn update_older_decon(&mut self, srv: &mut Server, dt: f32) {
        if self.decon.older.stopped {
            return;
        }
        let running = self.decon_status() == 0;
        if running && self.decon.older.start == 0. && self.round_started() {
            self.start_decon(srv.local_time());
        }
        if self.decon.older.start <= 0. {
            self.decon.older.stopped |= running && self.decon.older.start == -1.;
            return;
        }
        self.decon.elapsed = (srv.local_time() - self.decon.older.start) as f32 + self.decon.older.offset;
        if running {
            if self.decon.older.joined < 10. {
                self.decon.older.joined += dt;
            }
            if self.decon.elapsed > PHASES[self.decon.phase].minutes * 60. {
                self.announce_decon(srv);
            }
        }
    }

    pub(crate) fn update_decon(&mut self, srv: &mut Server, dt: f32) {
        if V14 {
            self.update_older_decon(srv, dt);
        } else if self.decon_status() == 0 && self.round_started() {
            self.decon.elapsed += dt;
            // UpdateCountdown advances at most once per frame, including after settime.
            if self.decon.elapsed > PHASES[self.decon.phase].minutes * 60. {
                self.announce_decon(srv);
            }
        }
        if self.decon_status() != ACTIVE || V14 && !self.decon.older.begun {
            return;
        }
        // KillPlayers of 14.2.9 looks once a second who is there.
        self.decon.older.look -= dt;
        let look = !V14 || self.decon.older.look <= 0.;
        if look {
            self.decon.older.look = 1.;
        }
        let mut hubs = std::mem::take(&mut self.decon.hubs);
        self.fill_hub_ids(&mut hubs);
        for &id in &hubs {
            let Some(role) = self.current_role(id).filter(|r| r.role.is_alive()) else {
                continue;
            };
            let max = self.max_health(role);
            let zone = srv
                .identity(id)
                .and_then(|p| self.layout.room_zone(p.position));
            let was_active = self
                .get::<PlayerEffectsController>(id, 2)
                .is_some_and(|e| e.values[DECONTAMINATING] != 0);
            let exposure = self.decon.players.entry(id).or_default();
            exposure.zone = zone.or(exposure.zone);
            let there = if look { exposure.zone == Some(LCZ) } else { was_active };
            if !there {
                self.set_decon_effect(id, false);
                continue;
            }
            if !was_active {
                exposure.ticks = 0;
                exposure.time_left = 1.;
                self.set_decon_effect(id, true);
                continue;
            }
            exposure.time_left -= dt;
            if exposure.time_left <= 0. {
                exposure.time_left += 1.;
                if max > 0. {
                    let damage = max / 10. + 5. * exposure.ticks as f32;
                    exposure.ticks += 1;
                    self.deal_damage(
                        srv,
                        id,
                        DamageHandler::universal(damage, translations::DECONTAMINATION),
                    );
                }
            }
        }
        self.decon.hubs = hubs;
    }

    pub(crate) fn decon_command(&mut self, srv: &mut Server, args: &[&str]) -> (bool, String) {
        let status = self.decon_status();
        let disabled = || "Decontamination is currently disabled.".to_owned();
        match args.first().map(|s| s.to_ascii_lowercase()).as_deref() {
            Some("status" | "s" | "c" | "check") => {
                let name = if status == DISABLED {
                    "DISABLED"
                } else {
                    "ENABLED"
                };
                (true, format!("Decontamination is {name}."))
            }
            Some("disable" | "d" | "0" | "off") => {
                if status == DISABLED {
                    return (true, "Decontamination is already disabled.".into());
                }
                self.disable_decon(srv);
                (true, "Decontamination has been disabled.".into())
            }
            Some("enable" | "e" | "1" | "on") => {
                if status == 0 {
                    return (true, "Decontamination is already enabled.".into());
                }
                self.override_decon(srv, 0);
                (true, "Decontamination has been enabled.".into())
            }
            Some("force" | "f") => {
                if status == DISABLED {
                    return (true, disabled());
                }
                self.override_decon(srv, ACTIVE);
                (true, "Decontamination has begun.".into())
            }
            Some("settime") if !V14 => {
                if status == DISABLED {
                    return (false, disabled());
                }
                let Some(time) = args
                    .get(1)
                    .filter(|_| args.len() == 2)
                    .and_then(|a| a.parse::<f32>().ok())
                    .filter(|v| v.is_finite())
                else {
                    return (false, "Invalid time.".into());
                };
                self.decon.elapsed = time;
                self.send_authenticated(srv, &self.decon.elapsed_message());
                (true, format!("Set the elapsed time to: {time} seconds."))
            }
            _ => (
                false,
                format!("Please specify a valid subcommand (status/enable/disable{})!", if V14 { "" } else { "/settime" }),
            ),
        }
    }
}

#[cfg(test)]
mod tests;
