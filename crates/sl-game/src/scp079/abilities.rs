//! Devices are addressed by their own Mirror IDs, never by camera SyncId.
use super::{Computer, NetworkReader, Recipients, Server, World};
use crate::layout::doors::{self, lock, mode};
use crate::V14;
use sl_plugin::api::{Door, Player, Room, Tesla};

const LOCK: &str = "Scp079DoorLockChanger";
const LOCKDOWN: &str = "Scp079LockdownRoomAbility";
/// Scp079LockdownRoomAbility._cost and Scp079DoorStateChanger._defaultCost.
const LOCKDOWN_COST: f32 = if V14 { 100. } else { 120. };
const DOOR_COST: f32 = if V14 { 5. } else { 10. };
impl Computer {
    pub(super) fn tier(&self) -> usize {
        super::rewards::ABSOLUTE_THRESHOLDS.partition_point(|&n| n <= self.xp)
    }
    pub(super) fn max_aux(&self) -> f32 {
        let per_tier: [f32; 5] = if V14 { [100., 110., 125., 150., 200.] } else { [100., 120., 140., 160., 200.] };
        per_tier[self.tier()]
    }
    fn closed_cost(&self) -> f32 {
        let n = (self.max_aux() * 0.2) as u16;
        f32::from(n + n % 5)
    }
}
impl World {
    pub(crate) fn stop_computer(&mut self, id: u32) {
        if let Some(pc) = self.computers.remove(&id) {
            if let Some((i, _)) = pc.locked {
                self.door_change_lock(i, lock::REGULAR_079, false)
            }
            for i in pc.lockdown {
                self.door_change_lock(i, lock::LOCKDOWN_079, false)
            }
        }
    }
    pub(crate) fn shatter_camera(&mut self, srv: &mut Server, room: usize, lamp: u32) {
        let now = srv.local_time();
        for owner in self.computers.keys().copied().collect::<Vec<_>>() {
            let pc = &self.computers[&owner];
            if self
                .layout
                .camera(pc.current)
                .is_none_or(|c| c.room != room)
                || self
                    .stats(owner)
                    .is_some_and(|s| s.has_flag(crate::stats::admin::GOD_MODE))
            {
                continue;
            }
            let lost = pc.lost(now);
            let seconds = if lost { 0. } else { 10. };
            let player = Player(owner);
            self.lab_extra(&(lamp, lost));
            let Some(asked) = ask!(self, srv, Scp079LosingSignal { player, seconds }) else {
                continue;
            };
            let seconds = crate::plugins::finite(asked.seconds).max(0.);
            self.cut_signal(srv, owner, seconds);
            self.lab_extra(&(lamp, true));
            tell!(self, srv, Scp079LostSignal { player, seconds });
        }
    }
    /// Scp079LostSignalHandler.ServerLoseSignal.
    pub(crate) fn cut_signal(&mut self, srv: &mut Server, id: u32, seconds: f32) {
        let recovery = srv.local_time() + f64::from(seconds);
        let Some(pc) = self.computers.get_mut(&id) else {
            return;
        };
        pc.recovery = recovery;
        self.server_send_rpc(srv, id, "Scp079LostSignalHandler", Recipients::Ready, |w| w.write_f64(recovery));
    }
    fn computer_door(&self, i: usize, room: usize, locking: bool) -> bool {
        let door = &self.doors.list[i];
        if door.ignore_lockdowns()
            || self.doors.is_destroyed(i)
            || door.vars.locks & (lock::ISOLATION | lock::WARHEAD) != 0
            || !door.rooms.contains(&room)
        {
            return false;
        }
        let mode = doors::lock_mode(door.vars.locks);
        if mode & mode::SCP_OVERRIDE != 0 {
            return true;
        }
        if locking {
            return mode != mode::FULL_LOCK && door.kind != doors::Kind::Checkpoint;
        }
        mode & (if door.vars.target {
            mode::CAN_CLOSE
        } else {
            mode::CAN_OPEN
        }) != 0
    }
    /// Scp079RewardManager.MarkRooms(DoorVariant.Rooms).
    fn mark_door(&mut self, id: u32, i: usize, now: f64) {
        for room in self.doors.list[i].rooms.clone() {
            self.mark_room(id, room, now);
        }
    }
    fn send_lock(&self, srv: &mut Server, id: u32) {
        let pc = &self.computers[&id];
        self.server_send_rpc(srv, id, LOCK, Recipients::Ready, |w| {
            pc.cooldown.write(w);
            if let Some((i, _)) = pc.locked {
                let (net, component) = self.doors.list[i].primary();
                w.write_u32(net);
                w.write_u8(component as u8)
            } else {
                w.write_u32(0)
            }
        })
    }
    fn release_lock(&mut self, srv: &mut Server, id: u32) {
        let pc = self.computers.get_mut(&id).unwrap();
        let Some((i, start)) = pc.locked.take() else {
            return;
        };
        let now = srv.local_time();
        pc.cooldown.trigger(now, 3. + (now - start) * if V14 { 0.5 } else { 2.5 });
        self.door_change_lock(i, lock::REGULAR_079, false);
        self.send_lock(srv, id);
        tell!(self, srv, Scp079UnlockedDoor { player: Player(id), door: Door(i as u32) });
    }
    /// The player lets go of the door, or has to, which plugins can forbid. Only LabAPI's hear of the latter.
    fn ask_release(&mut self, srv: &mut Server, id: u32, by_hand: bool) {
        let locked = self.computers.get(&id).and_then(|pc| pc.locked);
        if locked.is_some_and(|(i, _)| {
            propose!(self, srv, by_hand, true, Scp079UnlockingDoor { player: Player(id), door: Door(i as u32) }).allowed
        }) {
            // A plugin can name another door.
            let other = self.lab_answer().map(|i: u32| i as usize).filter(|&i| i < self.doors.len());
            if let (Some(other), Some((i, _))) = (other, self.computers.get_mut(&id).and_then(|pc| pc.locked.as_mut())) {
                *i = other;
            }
            self.release_lock(srv, id);
        }
    }
    fn send_lockdown(&self, srv: &mut Server, id: u32) {
        let pc = &self.computers[&id];
        self.server_send_rpc(srv, id, LOCKDOWN, Recipients::Ready, |w| {
            w.write_f64(pc.next_lockdown);
            w.write_bool(!pc.lockdown.is_empty())
        })
    }
    pub(super) fn tick_devices(&mut self, srv: &mut Server, id: u32, dt: f32) {
        let now = srv.local_time();
        let pc = &self.computers[&id];
        let Some(cam) = self.layout.camera(pc.current) else {
            return;
        };
        if let Some((i, start)) = pc.locked {
            let pc = self.computers.get_mut(&id).unwrap();
            if self.doors.list[i].vars.target {
                pc.locked = Some((i, now))
            } else {
                pc.aux = (pc.aux - dt * (if V14 { 0. } else { 10. } + ((now - start) as f32).powf(1.6))).max(0.)
            }
            if pc.aux == 0. || !self.computer_door(i, cam.room, true) {
                self.ask_release(srv, id, false)
            }
        }
        let pc = self.computers.get_mut(&id).unwrap();
        if pc.lockdown.is_empty() {
            return;
        }
        let room = Room(pc.lockdown_room as u32);
        if now >= pc.next_lockdown - 10. && lab_ask!(self, srv, LockdownEnding { player: Player(id), room }).is_some() {
            for i in std::mem::take(&mut self.computers.get_mut(&id).unwrap().lockdown) {
                self.door_change_lock(i, lock::LOCKDOWN_079, false)
            }
            self.send_lockdown(srv, id);
            tell!(self, srv, Scp079UnlockedRoom { player: Player(id), room });
            return;
        }
        for i in self.computers[&id].lockdown.clone() {
            let door = &self.doors.list[i];
            if door.vars.locks & lock::LOCKDOWN_079 == 0
                && (!door.vars.target || self.doors.exact(i) >= 0.7)
                && self.computer_door(i, cam.room, true)
            {
                self.door_set_target(i, false);
                self.door_change_lock(i, lock::LOCKDOWN_079, true);
                if self.computers[&id]
                    .locked
                    .is_some_and(|(door, _)| door == i)
                {
                    self.ask_release(srv, id, false)
                }
                self.mark_door(id, i, now);
                lab_tell!(self, srv, ComputerUsedDoor { player: Player(id), door: Door(i as u32), kind: 1 });
                self.door_interaction(srv, id, i);
            }
        }
    }
    pub(crate) fn computer_device(
        &mut self,
        srv: &mut Server,
        id: u32,
        class: &str,
        r: &mut NetworkReader<'_>,
    ) {
        let Some(pc) = self.computers.get(&id) else {
            return;
        };
        let Some(cam) = self.layout.camera(pc.current) else {
            return;
        };
        let now = srv.local_time();
        if pc.lost(now) {
            return;
        }
        let player = Player(id);
        match class {
            "Scp079TeslaAbility" if pc.aux >= 40. && pc.next_tesla < now => {
                let Some(i) = self.teslas.gates.iter().position(|g| {
                    crate::layout::room_coords(g.position)
                        == crate::layout::room_coords(cam.position)
                }) else {
                    return;
                };
                let tesla = Tesla(i as u32);
                if !allowed!(self, srv, Scp079UsingTesla { player, tesla }) {
                    return;
                }
                let i = self.lab_answer().map(|i: u32| i as usize).filter(|&i| i < self.teslas.gates.len()).unwrap_or(i);
                let tesla = Tesla(i as u32);
                let pc = self.computers.get_mut(&id).unwrap();
                pc.aux -= 40.;
                pc.next_tesla = now + 5.;
                pc.marked.insert(cam.room, now);
                self.tesla_instant_burst(srv, i, crate::tesla::TriggerReason::Scp079);
                self.server_send_rpc(srv, id, class, Recipients::Owner, |w| w.write_f64(now + 5.));
                tell!(self, srv, Scp079UsedTesla { player, tesla });
            }
            "Scp079ElevatorStateChanger" if pc.aux >= 15. => {
                let Ok(group) = r.read_u8() else { return };
                if let Some((rooms, closed)) = self.computer_elevator(group, cam.room) {
                    let pc = self.computers.get_mut(&id).unwrap();
                    pc.aux -= 15.;
                    for room in rooms {
                        self.mark_room(id, room, now);
                    }
                    self.server_send_rpc(srv, id, class, Recipients::Owner, |_| {});
                    // OnServerElevatorDoorClosed: elevator doors never carry
                    // SCP-079 locks, so only HumanBlockingRewards can pay.
                    if let Some(door) = closed {
                        self.human_blocking(srv, id, door, &[cam.room]);
                    }
                }
            }
            "Scp079DoorLockReleaser" => self.ask_release(srv, id, true),
            LOCKDOWN => {
                let mut room = Room(cam.room as u32);
                let mut locked = false;
                if pc.tier() >= 3 && pc.aux >= LOCKDOWN_COST && pc.next_lockdown <= now && (V14 || cam.zone != 4) {
                    let doors: Vec<_> = (0..self.doors.len())
                        .filter(|&i| {
                            self.computer_door(i, cam.room, true)
                                && self.computer_door(i, cam.room, false)
                        })
                        .collect();
                    locked = !doors.is_empty() && allowed!(self, srv, Scp079LockingRoom { player, room });
                    let other = self.lab_answer().map(|room: u32| room as usize).filter(|_| locked);
                    room = other.map_or(room, |other| Room(other as u32));
                    let doors = other.map_or(doors, |room| (0..self.doors.len()).filter(|&i| self.doors.list[i].rooms.contains(&room)).collect());
                    if locked {
                        let pc = self.computers.get_mut(&id).unwrap();
                        pc.aux -= LOCKDOWN_COST;
                        pc.next_lockdown = now + 17.;
                        pc.lockdown = doors;
                        pc.lockdown_room = room.0 as usize;
                    }
                }
                self.send_lockdown(srv, id);
                if locked {
                    tell!(self, srv, Scp079LockedRoom { player, room });
                }
            }
            LOCK | "Scp079DoorStateChanger" => {
                let Ok(net) = r.read_u32() else { return };
                let Some(i) = self.doors.find_view(net, 0) else {
                    return;
                };
                if !self.computer_door(i, cam.room, class == LOCK) {
                    return;
                }
                let door = &self.doors.list[i];
                let open = door.vars.target;
                if class == LOCK {
                    if pc.locked.is_some_and(|(door, _)| door == i) {
                        self.ask_release(srv, id, true);
                        return;
                    }
                    let cost = if open { 10. } else { pc.closed_cost() };
                    if pc.tier() < 2
                        || pc.aux < cost
                        || pc.locked.is_some()
                        || !pc.cooldown.is_ready(now)
                        || door.vars.locks & lock::LOCKDOWN_079 != 0
                        || !allowed!(self, srv, Scp079LockingDoor { player, door: Door(i as u32) })
                    {
                        return;
                    }
                    // A plugin can name another door.
                    let i = self.lab_answer().map(|i: u32| i as usize).filter(|&i| i < self.doors.len()).unwrap_or(i);
                    let open = self.doors.list[i].vars.target;
                    let pc = self.computers.get_mut(&id).unwrap();
                    pc.aux = (pc.aux - if open { 10. } else { pc.closed_cost() }).max(0.);
                    pc.locked = Some((i, now));
                    self.door_change_lock(i, lock::REGULAR_079, true);
                    self.send_lock(srv, id);
                    self.mark_door(id, i, now);
                    self.door_interaction(srv, id, i);
                    tell!(self, srv, Scp079LockedDoor { player, door: Door(i as u32) });
                } else {
                    let mut cost = DOOR_COST;
                    for (flag, amount) in [
                        (2, 80.),
                        (4, 30.),
                        (16, 50.),
                        (32, 40.),
                        (64, 110.),
                        (128, 50.),
                        (256, 60.),
                        (512, 70.),
                    ] {
                        if door.policy.required & flag != 0 {
                            cost = cost.max(amount)
                        }
                    }
                    let extra = if pc.locked.is_some_and(|(door, _)| door == i) {
                        pc.closed_cost() - 10.
                    } else {
                        0.
                    };
                    if pc.aux < cost + if open { extra } else { 0. } {
                        return;
                    }
                    self.server_interact_door(srv, i, id, 0);
                    if self.doors.list[i].vars.target == open {
                        return;
                    }
                    let pc = self.computers.get_mut(&id).unwrap();
                    pc.aux = (pc.aux - cost - if open { 0. } else { extra }).max(0.);
                    self.mark_door(id, i, now);
                    lab_tell!(self, srv, ComputerUsedDoor { player, door: Door(i as u32), kind: 0 });
                    self.door_interaction(srv, id, i);
                    self.server_send_rpc(srv, id, class, Recipients::Ready, |_| {});
                }
            }
            _ => {}
        }
    }
}
