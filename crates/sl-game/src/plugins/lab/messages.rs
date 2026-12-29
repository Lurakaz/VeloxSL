//! Messages of clients that plugins look at before the server does something with them. The other half is `dotnet/Bridge/Game/Gate.cs`.
use super::*;
use crate::Game;
use sl_core::{App, ConnId, Examined};
use sl_mirror::{message_id, messages, NetworkMessage, NetworkReader, Result};

/// Those that only move a player, carry a voice or tell the time. They change nothing the copies in .NET have.
const CALM: [u16; 5] = [
    message_id(crate::incoming::MOVEMENT),
    message_id(crate::voice::MESSAGE),
    message_id(messages::NetworkPingMessage::FULL_NAME),
    message_id(messages::NetworkPongMessage::FULL_NAME),
    message_id(messages::TimeSnapshotMessage::FULL_NAME),
];

#[derive(Default)]
pub(super) struct Gate {
    /// The ids of the messages plugins look at.
    pub ids: Vec<u16>,
    /// Whose message they are looking at, until they let it go on.
    of: Option<ConnId>,
    /// What came of it when it went on.
    done: Option<Result<()>>,
    /// The frame in which .NET saw everything, if only calm messages came since.
    calm: Option<u64>,
}

impl Gate {
    /// What the next round keeps.
    pub fn carry(&mut self) -> Self {
        Self { ids: std::mem::take(&mut self.ids), of: self.of, ..Default::default() }
    }
}

/// The game behind the plugins.
struct Behind<'a>(&'a mut World);
impl EntityStore for Behind<'_> {
    fn on_spawned(&mut self, identity: &sl_core::Identity) {
        self.0.on_spawned(identity)
    }
    fn changed(&mut self, ids: &mut Vec<u32>) -> bool {
        self.0.changed(ids)
    }
    fn has_changes(&self, n: u32, c: usize) -> bool {
        self.0.has_changes(n, c)
    }
    fn serialize(&mut self, n: u32, c: usize, w: &mut NetworkWriter, initial: bool) -> Result<()> {
        self.0.serialize(n, c, w, initial)
    }
    fn clear_changes(&mut self, n: u32, c: usize) {
        self.0.clear_changes(n, c)
    }
    fn deserialize_client(&mut self, n: u32, c: usize, r: &mut NetworkReader<'_>) -> Result<()> {
        self.0.deserialize_client(n, c, r)
    }
    fn mark_dirty(&mut self, n: u32, c: usize) {
        self.0.mark_dirty(n, c)
    }
    fn on_destroyed(&mut self, n: u32) {
        self.0.on_destroyed(n)
    }
}
impl App for Behind<'_> {
    fn on_message(&mut self, srv: &mut Server, conn: ConnId, id: u16, r: &mut NetworkReader<'_>) -> Result<()> {
        Game::on_message(self.0, srv, conn, id, r)
    }
    fn on_command(&mut self, srv: &mut Server, conn: ConnId, net_id: u32, component: u8, hash: u16, payload: &[u8]) {
        Game::on_command(self.0, srv, conn, net_id, component, hash, payload)
    }
    fn command_requires_authority(&self, hash: u16) -> bool {
        Game::command_requires_authority(self.0, hash)
    }
}

impl World {
    /// Whether LabAPI plugins look at messages with this id before the game gets them.
    pub(crate) fn lab_examines(&self, id: u16) -> bool {
        self.plugins.lab.gate.ids.contains(&id)
    }
    /// Shows them such a message.
    pub(crate) fn lab_examine(&mut self, srv: &mut Server, conn: ConnId, time: f64, message: &[u8]) -> Examined {
        let player = srv.connection(conn).and_then(|c| c.identity).filter(|n| self.sessions.contains_key(n));
        let Some(player) = player else { return Examined::Fine };
        let frame = Some(srv.frame());
        let look = self.plugins.lab.gate.calm != frame || srv.life.as_ref().is_some_and(|l| !l.is_empty());
        self.plugins.lab.gate.of = Some(conn);
        let fine = self.with_lab(srv, |lab, server| lab.examine(api::Player(player), look, time, message, server));
        let gate = &mut self.plugins.lab.gate;
        gate.of = None;
        gate.calm = frame.filter(|_| message.first_chunk().is_some_and(|id| CALM.contains(&u16::from_le_bytes(*id))));
        match gate.done.take() {
            Some(result) => Examined::Done(result),
            None if fine == Some(false) => Examined::Refused,
            None => Examined::Fine,
        }
    }
    /// Plugins let the message go on that they were asked about, as it is now. Without a question it is one they made up for a player.
    pub(super) fn lab_let_on(&mut self, srv: &mut Server, asked: bool, player: u32, message: &[u8]) {
        let conn = match asked {
            true => self.plugins.lab.gate.of.take(),
            false => self.sessions.get(&player).filter(|s| !s.dummy).map(|s| s.conn),
        };
        let Some(conn) = conn else { return };
        let result = srv.let_on(conn, message, &mut Behind(self));
        match (asked, result) {
            (true, result) => self.plugins.lab.gate.done = Some(result),
            (false, Err(e)) => tracing::warn!(target: "labapi", "A message a plugin wrote for a player cannot be read: {e}"),
            _ => {}
        }
    }
    /// The game gets a message, or a command without an id of its own.
    pub(crate) fn lab_stirred(&mut self, id: Option<u16>) {
        if !id.is_some_and(|id| CALM.contains(&id)) {
            self.plugins.lab.gate.calm = None;
        }
    }
}

/// Tests hand messages to the game themselves. With real plugins that look at messages, they come through them like those of clients.
#[cfg(test)]
mod tests {
    use super::*;
    use std::cell::Cell;
    thread_local! {
        /// Whether plugins are looking at one already.
        static BUSY: Cell<bool> = const { Cell::new(false) };
    }
    impl World {
        /// What came of the message, or `None` if nobody wants to see it first.
        pub(crate) fn lab_sees_first(&mut self, srv: &mut Server, conn: ConnId, id: u16, body: &[u8]) -> Option<Result<()>> {
            if BUSY.get() || !self.lab_examines(id) {
                return None;
            }
            BUSY.set(true);
            let time = srv.local_time();
            let seen = self.lab_examine(srv, conn, time, &[&id.to_le_bytes(), body].concat());
            BUSY.set(false);
            match seen {
                Examined::Fine => None,
                Examined::Refused => Some(Ok(())),
                Examined::Done(result) => Some(result),
            }
        }
    }
}
