// Commands: those of plugins, which the server can run, and those of the server, which plugins can run.
using System;
using System.Collections.Generic;
using System.Linq;
using CommandSystem;
using LabApi.Features.Enums;
using Patina;
using RemoteAdmin;
using VeloxSL.Bridge.Game;
using UnityEngine;

namespace VeloxSL.Bridge.Server
{
    internal static class Senders
    {
        /// <summary>Senders plugins made themselves, while the server runs something in their name, by the numbers the server gets.</summary>
        public static readonly List<(uint Id, CommandSender Sender)> Speaking = new List<(uint, CommandSender)>();

        /// <summary>Whoever runs a command, says something and so on. Without a player that is the server or somebody else who has the word at the moment.</summary>
        public static CommandSender Of(Patina.Player player)
        {
            if (player is object) return Copies.Hub(player) is ReferenceHub hub ? ReferenceEquals(hub, Players.Host) ? ServerConsole.Scs : hub.queryProcessor._sender : new Somebody(0, "", 0, 0);
            var r = Wire.Ask(Native.Op.Who, Wire.Args());
            if (!r.Bool()) return ServerConsole.Scs;
            var id = r.UInt(); var connection = r.ULong(); var name = r.Text(); var permissions = r.ULong(); var power = r.Byte();
            foreach (var one in Speaking) if (one.Id == id) return one.Sender;
            return new Somebody(connection, name, permissions, power);
        }
    }
    /// <summary>Somebody who writes to the server over the query port, with the permissions of that connection.</summary>
    internal sealed class Somebody : CommandSender
    {
        private readonly ulong connection;
        private readonly string name;
        private readonly ulong permissions;
        private readonly byte power;
        public Somebody(ulong connection, string name, ulong permissions, byte power) => (this.connection, this.name, this.permissions, this.power) = (connection, name, permissions, power);
        public override string SenderId => name;
        public override string Nickname => name;
        public override ulong Permissions => permissions;
        public override byte KickPower => power;
        public override bool FullPermissions => false;
        private void Tell(bool admin, bool success, string text)
        {
            if (connection == 0) return;
            var w = Wire.Args();
            w.ULong(connection);
            w.Bool(admin);
            w.Bool(success);
            w.Text(text ?? "");
            Wire.Ask(Native.Op.Tell, w);
        }
        public override void RaReply(string text, bool success, bool logToConsole, string overrideDisplay) => Tell(true, success, text);
        public override void Print(string text) => Tell(false, true, text);
        public override bool Available() => connection != 0;
    }

    internal static class CommandList
    {
        public static bool Dirty = true;
        private static CommandHandler[] handlers;
        public static void Begin()
        {
            var console = Engine.World.New<GameCore.Console>();
            var body = Engine.World.NewBody("Console");
            body.Stays = true;
            Engine.World.Attach(body, console);
            Engine.World.Construct(console, typeof(GameCore.Console));
            GameCore.Console.Singleton = console;
        }
        /// <summary>In the order of <see cref="CommandType"/>.</summary>
        private static CommandHandler Handler(int list)
        {
            handlers = handlers ?? new CommandHandler[] { GameCore.Console.ConsoleCommandHandler, CommandProcessor.RemoteAdminCommandHandler, QueryProcessor.DotCommandHandler };
            return handlers[list];
        }
        /// <summary>In the place of a permission, for the game's commands that plugins patched. The server asks them first.</summary>
        private const string Patch = "patched";

        /// <summary>Tells the server which commands plugins have.</summary>
        public static void Offer()
        {
            Dirty = false;
            var w = Wire.Args();
            for (var list = 0; list < 3; list++)
            {
                var commands = Handler(list).AllCommands.Where(c => !Lives.IsGames(c.GetType()) || Patched.Is(c)).ToList();
                w.UInt((uint)commands.Count);
                foreach (var command in commands)
                {
                    w.Text(command.Command);
                    var aliases = command.Aliases ?? new string[0];
                    w.UInt((uint)aliases.Length);
                    foreach (var alias in aliases) w.Text(alias);
                    w.Text(command.Description);
                    w.Text(command is IUsageProvider usage && usage.Usage != null ? string.Join(" ", usage.Usage) : "");
                    var patched = Lives.IsGames(command.GetType());
                    w.Bool(patched);
                    if (patched) w.Text(Patch);
                    w.Bool(list != 2);
                    w.Bool(list == 2);
                }
            }
            try { Wire.Ask(Native.Op.Commands, w); }
            catch
            {
                Dirty = true;
                throw;
            }
        }

        public static CommandType Kind(byte[] extra, CommandOrigin origin) => extra != null && extra.Length > 0 ? (CommandType)extra[0]
            : origin == CommandOrigin.ClientConsole ? CommandType.Client : origin == CommandOrigin.RemoteAdmin ? CommandType.RemoteAdmin : CommandType.Console;
        public static bool Find(CommandType kind, string name, out ICommand command) => Handler((int)kind).TryGetCommand(name, out command);

        /// <summary>Whom a plugin wants to run the next command instead of who did.</summary>
        public static CommandSender As;
        /// <summary>Runs a command of a plugin.</summary>
        public static void Run(int list, ref Reader r)
        {
            var other = As;
            As = null;
            var player = r.Bool() ? new Patina.Player(r.UInt()) : null;
            r.UInt();
            var name = r.Text();
            var args = new string[r.UInt()];
            for (var i = 0; i < args.Length; i++) args[i] = r.Text();
            var w = new Writer();
            if (Handler(list).TryGetCommand(name, out var command))
            {
                bool success;
                string text;
                try
                {
                    // Commands look at the word before their arguments, too.
                    var all = new string[args.Length + 1];
                    all[0] = name;
                    args.CopyTo(all, 1);
                    success = command.Execute(new ArraySegment<string>(all, 1, args.Length), other ?? Senders.Of(player), out text);
                    text = Misc.CloseAllRichTextTags(text);
                }
                catch (Exception e)
                {
                    success = false;
                    text = "Command execution failed! Error: " + Misc.RemoveStacktraceZeroes(e.ToString());
                    Log.Write(Log.Error, text);
                }
                w.Bool(true);
                w.Bool(success);
                w.Text(text);
            }
            else w.Bool(false);
            Native.Reply(w);
        }

        /// <summary>What goes on once the game has the answer it waits for, by the numbers the server keeps in order.</summary>
        private static readonly Dictionary<uint, Action> later = new Dictionary<uint, Action>();
        private static uint number;
        public static void Later(uint id)
        {
            if (!later.TryGetValue(id, out var again)) return;
            later.Remove(id);
            again();
        }
        /// <summary>Lets the server run something in somebody's name. False if that has to wait. Then <paramref name="again"/> comes when it can happen.</summary>
        private static bool Ask(uint op, CommandSender sender, Action again, Action<Writer> what, out (bool Found, bool Success, string Answer) result)
        {
            var hub = sender is PlayerCommandSender player ? player.ReferenceHub : null;
            var host = sender.GetType() == typeof(ServerConsoleSender) || ReferenceEquals(sender, ServerConsole.Scs) || hub != null && ReferenceEquals(hub, Players.Host);
            var id = ++number;
            var w = Wire.Args();
            w.Bool(!host && hub != null);
            if (!host && hub != null) w.UInt(hub.netId);
            var other = !host && hub == null;
            w.Bool(other);
            if (other)
            {
                // Nobody may do more in the name of somebody else than he may himself.
                w.UInt(id);
                w.Text(sender.LogName ?? "");
                w.ULong(sender.FullPermissions ? ulong.MaxValue : sender.Permissions);
                w.Byte(sender.KickPower);
                Senders.Speaking.Add((id, sender));
            }
            w.UInt(id);
            what(w);
            try
            {
                var r = Wire.Ask(op, w);
                if (!r.Bool())
                {
                    later[id] = again;
                    result = default;
                    return false;
                }
                var found = r.Bool();
                var success = found && r.Bool();
                result = (found, success, found ? r.Text() : "");
            }
            finally { if (other) Senders.Speaking.RemoveAll(s => s.Id == id); }
            Copies.Changed();
            return true;
        }
        /// <summary>Runs a line like somebody who wrote it.</summary>
        public static bool Type(CommandSender sender, bool admin, string line, Action again, out (bool Found, bool Success, string Answer) result) =>
            Ask(Native.Op.Run, sender, again, w => { w.Bool(admin); w.Text(line); }, out result);
        /// <summary>Runs a command of the game like the server does it, without the plugins that changed it. False if the server has none of that kind.</summary>
        public static bool Own(ICommand command, ArraySegment<string> arguments, ICommandSender sender, out bool success, out string answer)
        {
            (success, answer) = (true, "");
            var list = 0;
            while (list < 3 && !Handler(list).AllCommands.Contains(command)) list++;
            if (list == 3) return false;
            var who = sender as CommandSender ?? new Somebody(0, sender?.LogName ?? "", 0, 0);
            var words = arguments.ToArray();
            void Go(Action again, out (bool Found, bool Success, string Answer) result, out bool now) => now = Ask(Native.Op.Own, who, again, w =>
            {
                w.Byte((byte)list);
                w.Text(command.Command);
                w.UInt((uint)words.Length);
                foreach (var word in words) w.Text(word ?? "");
            }, out result);
            Go(() => Go(null, out _, out _), out var done, out var atOnce);
            if (!atOnce) return true;
            (success, answer) = (done.Success, done.Answer);
            return done.Found;
        }
    }

    [On(typeof(CommandHandler))]
    internal static class HandlerPatches
    {
        [Before] static bool RegisterCommand(CommandHandler self, ICommand command) => CommandList.Dirty = true;
        [Before] static bool UnregisterCommand(CommandHandler self, ICommand command) => CommandList.Dirty = true;
    }
    [On(typeof(CommandProcessor))]
    internal static class ProcessorPatches
    {
        [Replace] static string ProcessQuery(string q, CommandSender sender)
        {
            q = q.Trim();
            if (q.Length == 0) return null;
            var name = q.Split(' ')[0].ToUpperInvariant();
            if (!CommandList.Type(sender, true, q, () => ProcessQuery(q, sender), out var result)) return null;
            if (!result.Found)
            {
                sender.RaReply("SYSTEM#Unknown command!", false, true, string.Empty);
                return "Unknown command!";
            }
            if (!string.IsNullOrEmpty(result.Answer)) sender.RaReply(name + "#" + result.Answer, result.Success, true, "");
            return result.Answer;
        }
    }
    [On(typeof(ServerConsole))]
    internal static class EnterPatches
    {
        [Replace] static string EnterCommand(string cmds, CommandSender sender)
        {
            sender = sender ?? ServerConsole.Scs;
            if (cmds.StartsWith("!")) return "The central servers can only be asked from the console of the server.";
            return GameCore.Console.Singleton.TypeCommand(cmds, sender);
        }
    }
    [On(typeof(GameCore.Console))]
    internal static class TypePatches
    {
        [Replace] static string TypeCommand(GameCore.Console self, string cmd, CommandSender sender)
        {
            sender = sender ?? ServerConsole.Scs;
            cmd = cmd.Trim();
            if (cmd.StartsWith("@") && cmd.Length > 1) { CommandProcessor.ProcessAdminChat(cmd.Substring(1), sender); return null; }
            if (cmd.StartsWith("/") && cmd.Length > 1)
            {
                var query = cmd.Substring(1).TrimStart('$');
                if (query.Length > 0) return CommandProcessor.ProcessQuery(query, sender);
                sender.Print("Command cant be empty!", ConsoleColor.Green);
                return "Command cant be empty!";
            }
            if (cmd.Length == 0) return null;
            if (!CommandList.Type(sender, false, cmd, () => TypeCommand(self, cmd, sender), out var result)) return null;
            if (!result.Found)
            {
                var answer = "Command " + cmd.Split(' ')[0] + " does not exist!";
                sender.Print(answer, ConsoleColor.DarkYellow, new Color32(255, 180, 0, 255));
                return answer;
            }
            if (string.IsNullOrWhiteSpace(result.Answer)) return null;
            sender.Print(result.Answer, result.Success ? ConsoleColor.Green : ConsoleColor.Red);
            return result.Answer;
        }
        [Replace] static void AddLog(string text, Color c, bool nospace, GameCore.ConsoleLogType type) => Log.Write(Log.Info, text);
    }
    [On(typeof(EncryptedChannelManager))]
    internal static class ChannelPatches
    {
        private static bool Send(ReferenceHub hub, byte[] content, EncryptedChannelManager.EncryptedChannel channel)
        {
            if (Handlers.Quiet || hub == null || hub.netId == 0) return false;
            if (hub == Players.Host) return false;
            var w = Wire.Args();
            w.UInt(hub.netId);
            w.Byte((byte)channel);
            w.Bytes(content);
            Wire.Ask(Native.Op.Secret, w);
            return true;
        }
        [Replace("TrySendMessageToClient")] static bool ToHub(ReferenceHub hub, string content, EncryptedChannelManager.EncryptedChannel channel) => Send(hub, System.Text.Encoding.UTF8.GetBytes(content), channel);
        [Replace("TrySendMessageToClient")] static bool BytesToHub(ReferenceHub hub, byte[] content, EncryptedChannelManager.EncryptedChannel channel) => Send(hub, content, channel);
        [Replace("TrySendMessageToClient")] static bool ToOwner(EncryptedChannelManager self, string content, EncryptedChannelManager.EncryptedChannel channel) => Send(self.GetComponent<ReferenceHub>(), System.Text.Encoding.UTF8.GetBytes(content), channel);
        [Replace("TrySendMessageToClient")] static bool BytesToOwner(EncryptedChannelManager self, byte[] content, EncryptedChannelManager.EncryptedChannel channel) => Send(self.GetComponent<ReferenceHub>(), content, channel);
    }
}
