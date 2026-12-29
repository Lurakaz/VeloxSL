//! Lines and commands that LabAPI plugins run, and in whose name.
use super::*;
use crate::query::{QueryRights, Speaker};
use crate::round::CommandSender;

/// Whoever a plugin speaks for if that is neither a player nor the server: the number .NET knows him by, the name, the
/// permissions and the kick power.
type Named<'a> = Option<(u32, &'a str, u64, u8)>;
/// The success of a command and its answer. None if there is no such command.
type Reply = Option<(bool, String)>;

/// Stands in the place of an event when .NET goes on with something that had to wait until the game had its answer.
pub(crate) const LATER: usize = 1 << 20;

/// What of this belongs to [`super::call`].
pub(crate) mod call {
    /// Runs a line in one of the consoles.
    pub const RUN: u32 = 12;
    /// Runs a command of the game itself, whatever plugins made of it.
    pub const OWN: u32 = 19;
    /// Who runs the command of the moment, if that is neither a player nor the server.
    pub const WHO: u32 = 20;
    /// Tells somebody on a query connection something.
    pub const TELL: u32 = 21;
}

impl World {
    /// Runs something in the name of somebody else than whoever runs a command at the moment.
    pub(super) fn speaking<T>(&mut self, who: Named<'_>, run: impl FnOnce(&mut Self) -> T) -> T {
        let who = who.map(|(id, name, permissions, kick_power)| {
            let rights = QueryRights { permissions, kick_power, ..Default::default() };
            Speaker { id, name: name.into(), rights }
        });
        let before = self.query.speak(who);
        let result = run(self);
        self.query.speak_again(before);
        result
    }
    /// Answers the calls about lines. False if it is none of them.
    pub(super) fn lab_lines(&mut self, srv: &mut Server, id: u32, args: &[u8], out: &mut Vec<u8>) -> bool {
        match id {
            call::RUN => {
                let Ok((player, who, later, admin, line)) = postcard::from_bytes::<(Option<u32>, Named<'_>, u32, bool, &str)>(args) else { return false };
                let answer = self.now_or_later(srv, later, |world, srv| world.speaking(who, |world| world.lab_line(srv, player, admin, line)));
                out.extend(postcard::to_stdvec(&answer).unwrap_or_default());
            }
            call::OWN => {
                type Args<'a> = (Option<u32>, Named<'a>, u32, u8, &'a str, Vec<&'a str>);
                let Ok((player, who, later, console, name, args)) = postcard::from_bytes::<Args<'_>>(args) else { return false };
                let answer = self.now_or_later(srv, later, |world, srv| world.speaking(who, |world| world.own_command(srv, console, player, name, &args)));
                out.extend(postcard::to_stdvec(&answer).unwrap_or_default());
            }
            call::WHO => out.extend(postcard::to_stdvec(&self.query.who()).unwrap_or_default()),
            call::TELL => {
                let Ok((key, admin, success, text)) = postcard::from_bytes::<(u64, bool, bool, &str)>(args) else { return false };
                self.query.tell(key, admin, success, text);
            }
            _ => return false,
        }
        true
    }
    /// None if the game waits for an answer now. .NET hears of [`LATER`] when it does not anymore, in the order of all other changes.
    fn now_or_later(&mut self, srv: &mut Server, later: u32, run: impl FnOnce(&mut Self, &mut Server) -> Reply) -> Option<Reply> {
        if self.plugins.lab.asking > 0 {
            self.plugins.queue.push_back(Job::Lab(LATER, later.to_le_bytes().into()));
            return None;
        }
        let answer = run(self, srv);
        self.settle(srv);
        Some(answer)
    }
    /// Runs a line a plugin wrote: a command of the Remote Admin panel or one for the console of the server.
    fn lab_line(&mut self, srv: &mut Server, player: Option<u32>, admin: bool, line: &str) -> Reply {
        let sender = player.map_or(CommandSender::Console, CommandSender::Player);
        let tokens = crate::join::command_tokens(line);
        if self.queue_config_reload(srv, player, &tokens) {
            return Some(self.query.refusal().unwrap_or((true, String::new())));
        }
        let (&name, args) = tokens.split_first()?;
        if admin { self.admin_command(srv, sender, name, args) } else { self.enter_tokens(srv, player, name, args) }
    }
    fn own_command(&mut self, srv: &mut Server, console: u8, player: Option<u32>, name: &str, args: &[&str]) -> Reply {
        match (console, player) {
            (0, _) => self.game_server_command(srv, player, name, args),
            (1, _) => self.game_admin_command(srv, player.map_or(CommandSender::Console, CommandSender::Player), name, args),
            (_, Some(id)) => self.game_client_command(srv, id, name, args),
            _ => None,
        }
    }
}
