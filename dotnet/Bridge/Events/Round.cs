// The round, the server, its commands and bans, announcements, waves and the warhead.
using System;
using System.Collections.Generic;
using System.Linq;
using Cassie;
using LabApi.Events.Arguments.ServerEvents;
using LabApi.Events.Arguments.WarheadEvents;
using LabApi.Events.Handlers;
using LabApi.Features.Enums;
using PlayerRoles;
using PlayerRoles.PlayableScps.Scp079;
using Respawning;
using Respawning.Waves;
using VeloxSL.Bridge.Game;
using VeloxSL.Bridge.Server;
using Faction = PlayerRoles.Faction;
using RoleTypeId = PlayerRoles.RoleTypeId;
using P = Patina;
using W = LabApi.Features.Wrappers;

namespace VeloxSL.Bridge.Events
{
    internal static partial class Table
    {
        private static bool empty;
        private static void Round()
        {
            After<P.WaitingForPlayers>(ServerEvents.WaitingForPlayers);
            After<P.RoundRestarted>(ServerEvents.RoundRestarted);
            After<P.ServerShutdown>(ServerEvents.Shutdown);
            Before(ServerEvents.RoundStarting, (P.RoundStarting e) => new());
            After<P.RoundBegan>(ServerEvents.RoundStarted);
            Add<P.RoundEndCheck>(e =>
            {
                var a = new RoundEndingConditionsCheckEventArgs(e.CanEnd);
                ServerEvents.OnRoundEndingConditionsCheck(a);
                e.CanEnd = a.CanEnd;
            }, ServerEvents.RoundEndingConditionsCheck);
            Before(ServerEvents.RoundEnding, (P.RoundEnding e) => new((RoundSummary.LeadingTeam)(int)e.Leading), (a, e) => e.Leading = (P.LeadingTeam)(int)a.LeadingTeam);
            Add<P.SummaryShowing>(e =>
            {
                var a = new RoundEndedEventArgs((RoundSummary.LeadingTeam)(int)e.Leading);
                ServerEvents.OnRoundEnded(a);
                e.Show = a.ShowSummary;
            }, ServerEvents.RoundEnded);
            Before(ServerEvents.MapGenerating, (P.MapGenerating e) => new(e.Seed), (a, e) =>
            {
                if (a.IsAllowed && a.Seed != -1) e.Seed = a.Seed;
                else
                {
                    // The server keeps the seed it had.
                    e.Allowed = false;
                    if (!empty) Log.Write(Log.Warn, "A plugin wants a round without a facility. This server always has one.");
                    empty = true;
                }
            });
            After(ServerEvents.MapGenerated, (P.MapGenerated e) => new(e.Seed));

            Before(ServerEvents.BanIssuing, (P.BanIssuing e) =>
            {
                var (kind, ban) = (Bans.Kind(e.Ban.Kind), Bans.From(e.Ban));
                return Past || Acts.Punish.MayIssue(ref ban, ref kind) ? new(kind, ban) : Refused<BanIssuingEventArgs>(e);
            }, (a, e) => e.Ban = Bans.To(a.BanType, a.BanDetails));
            Also<P.BanIssuing>(() => Patched.Is(nameof(BanHandler.IssueBan)));
            After(ServerEvents.BanIssued, (P.BanIssued e) => new(Bans.Kind(e.Ban.Kind), Bans.From(e.Ban)));
            Before(ServerEvents.BanRevoking, (P.BanRevoking e) => new(Bans.Kind(e.Kind), revoked = Bans.Find(e.Kind, e.Id)));
            Also<P.BanRevoking>(() => Any(ServerEvents.BanRevoked));
            After(ServerEvents.BanRevoked, (P.BanRevoked e) => new(Bans.Kind(e.Kind), revoked?.Id == e.Id ? revoked : new BanDetails { Id = e.Id, OriginalName = "", Reason = "", Issuer = "" }));
            Before(ServerEvents.SendingAdminChat, (P.AdminChatSending e) => new(Senders.Of(e.Player), e.Message), (a, e) => e.Message = a.Message ?? "");
            After(ServerEvents.SentAdminChat, (P.AdminChatSent e) => new(Senders.Of(e.Player), e.Message));
            Before(ServerEvents.CommandExecuting, (P.CommandExecuting e) =>
            {
                var kind = CommandList.Kind(Extra, e.Origin);
                var found = CommandList.Find(kind, e.Name, out var command);
                return new(running = Senders.Of(e.Player), kind, found, command, Words(e.Name, e.Args));
            }, (a, e) =>
            {
                CommandList.As = ReferenceEquals(a.Sender, running) ? null : a.Sender;
                e.Args.Clear();
                e.Args.AddRange(a.Arguments);
                if (a.Command != null && !string.Equals(a.Command.Command, e.Name, StringComparison.OrdinalIgnoreCase) && !(a.Command.Aliases ?? new string[0]).Contains(e.Name, StringComparer.OrdinalIgnoreCase)) e.Name = a.Command.Command;
            });
            Add<P.CommandExecuted>(e =>
            {
                var kind = CommandList.Kind(Extra, e.Origin);
                CommandList.Find(kind, e.Name, out var command);
                var a = new CommandExecutedEventArgs(Senders.Of(e.Player), kind, command, Words(e.Name, e.Args), e.Success, e.Response);
                ServerEvents.OnCommandExecuted(a);
                e.Response = a.Response ?? "";
                if (a.ExecutedSuccessfully != e.Success) Give(w => w.Bool(a.ExecutedSuccessfully));
            }, ServerEvents.CommandExecuted);

            // These also keep the queue plugins see.
#if V14
            Add<P.AnnouncementQueuing>(Acts.Speech.Queuing);
            Add<P.AnnouncementPlaying>(Acts.Speech.Playing);
            Add<P.AnnouncementPlayed>(Acts.Speech.Played);
            Add<P.AnnouncementFinished>(Acts.Speech.Finished);
            Add<P.CassieCleared>(e => Acts.Speech.Cleared());
#else
            Add<P.AnnouncementQueuing>(Acts.Speech.Queuing, ServerEvents.CassieQueuingAnnouncement);
            Add<P.AnnouncementQueued>(Acts.Speech.Queued, ServerEvents.CassieQueuedAnnouncement);
            Add<P.AnnouncementPlaying>(Acts.Speech.Playing, ServerEvents.CassiePlayingAnnouncement);
            Add<P.AnnouncementPlayed>(Acts.Speech.Played, ServerEvents.CassiePlayedAnnouncement);
            Add<P.AnnouncementFinished>(Acts.Speech.Finished, ServerEvents.CassieFinishedAnnouncement);
            Add<P.CassieCleared>(e => Acts.Speech.Cleared(), ServerEvents.CassieClearedQueue);
#endif
            Also<P.AnnouncementQueuing>(() => true);
            Also<P.AnnouncementPlaying>(() => true);
            Also<P.AnnouncementPlayed>(() => true);
            Also<P.AnnouncementFinished>(() => true);
            Also<P.CassieCleared>(() => true);

            Before(ServerEvents.WaveRespawning, (P.WaveRespawning e) =>
            {
                var roles = new Dictionary<ReferenceHub, RoleTypeId>();
                var given = More(Chosen) ?? new List<RoleTypeId>();
                for (var i = 0; i < e.Players.Count; i++) if (Of.Hub(e.Players[i]) is ReferenceHub hub) roles[hub] = i < given.Count ? given[i] : RoleTypeId.None;
                return new(Waves.Of(e.Wave), roles);
            }, (a, e) => Give(w =>
            {
                var chosen = a.Roles.Where(pair => pair.Key != null && !pair.Key.IsDestroyed).ToList();
                w.UInt((uint)chosen.Count);
                foreach (var pair in chosen) { w.UInt(pair.Key.NetworkId); w.Byte((byte)(sbyte)pair.Value); }
            }));
            Add<P.WaveRespawned>(e =>
            {
                var hubs = Of.Hubs(e.Players);
                OwnWaves.Spawned(Waves.Of(e.Wave), hubs);
                ServerEvents.OnWaveRespawned(new(Waves.Of(e.Wave), hubs.Select(W.Player.Get).ToList()));
            }, ServerEvents.WaveRespawned);
            Also<P.WaveRespawned>(() => WaveManager.Waves.Exists(OwnWaves.Is));
            Before(ServerEvents.WaveTeamSelecting, (P.WaveArriving e) => new(Waves.Of(e.Wave)), (a, e) =>
            {
                if (Waves.To(a.Wave) is P.WaveKind other && other != e.Wave) Give(w => w.Byte((byte)other));
            });
            After(ServerEvents.WaveTeamSelected, (P.WaveArrived e) => new(Waves.Of(e.Wave)));
            Before(ServerEvents.ModifyingFactionInfluence, (P.InfluenceChanging e) => new(Of.Faction(e.Faction), e.Amount + Waves.Influence(e.Faction)), (a, e) =>
            {
                // The game writes what is there now, whoever gets it.
                var faction = Of.To(a.Faction);
                e.Amount = a.Influence - Waves.Influence(faction);
                if (faction != e.Faction) Give(w => w.Byte((byte)faction));
            });
            After(ServerEvents.ModifiedFactionInfluence, (P.InfluenceChanged e) => new(Of.Faction(e.Faction), e.Influence));

            Before(ServerEvents.DeadmanSequenceActivating, (P.DeadmanActivating e) => new());
            After<P.DeadmanActivated>(ServerEvents.DeadmanSequenceActivated);
#if V14
            After(ServerEvents.LczDecontaminationAnnounced, (P.DecontaminationAnnounced e) => new((int)e.Phase));
#else
            // The number of the phase that comes now, except for the last one.
            After(ServerEvents.LczDecontaminationAnnounced, (P.DecontaminationAnnounced e) => new(Math.Min((int)e.Phase + 1, LightContainmentZoneDecontamination.DecontaminationController.Singleton.DecontaminationPhases.Length - 1)));
#endif
            Before(ServerEvents.LczDecontaminationStarting, (P.DecontaminationStarting e) => new());
            After<P.DecontaminationStarted>(ServerEvents.LczDecontaminationStarted);

            Before(WarheadEvents.Starting, (P.WarheadStarting e) => { var (silent, state) = More(Countdown); return new(Of.Who(e.Player), e.Automatic, silent, state); }, (a, e) =>
            {
                var (silent, state) = More(Countdown);
                var player = a.Player?.ReferenceHub;
                if (a.IsAutomatic == e.Automatic && a.SuppressSubtitles == silent && player == Of.Who(e.Player) && a.WarheadState.Equals(state)) return;
                Give(w =>
                {
                    w.Bool(a.IsAutomatic);
                    w.Bool(a.SuppressSubtitles);
                    Give(w, player == Players.Host ? null : player);
                    w.Double(a.WarheadState.StartTime);
                    w.Byte(a.WarheadState.ScenarioId);
                    w.Byte((byte)a.WarheadState.ScenarioType);
                });
            });
            After(WarheadEvents.Started, (P.WarheadStarted e) => new(Of.Who(e.Player), e.Automatic, More(Yes), AlphaWarheadController.Singleton.Info));
            Before(WarheadEvents.Stopping, (P.WarheadStopping e) => new(Of.Who(e.Player), AlphaWarheadController.Singleton.Info), (a, e) =>
            {
                var player = a.Player?.ReferenceHub;
                if (player != Of.Who(e.Player)) Give(w => Give(w, player == Players.Host ? null : player));
            });
            After(WarheadEvents.Stopped, (P.WarheadStopped e) => new(Of.Who(e.Player), AlphaWarheadController.Singleton.Info));
            Before(WarheadEvents.Detonating, (P.WarheadDetonating e) => new(Of.Who(e.Player)), (a, e) =>
            {
                if (a.Player != null && a.Player.ReferenceHub != Of.Who(e.Player)) Give(w => w.UInt(a.Player.NetworkId));
            });
            After(WarheadEvents.Detonated, (P.WarheadDetonated e) => new(Of.Who(e.Player)));
        }

        /// <summary>Who wants to run a command.</summary>
        private static CommandSender running;
        /// <summary>The ban that is about to go.</summary>
        private static BanDetails revoked;
        /// <summary>The words after the command. Before them stands its own name, where LabAPI looks for it.</summary>
        private static ArraySegment<string> Words(string name, List<string> args)
        {
            var all = new string[args.Count + 1];
            all[0] = name;
            args.CopyTo(all, 1);
            return new ArraySegment<string>(all, 1, args.Count);
        }
        private static List<RoleTypeId> Chosen(ref P.Reader r) => r.List(static (ref P.Reader r) => (RoleTypeId)(sbyte)r.Byte());
        private static (bool, AlphaWarheadSyncInfo) Countdown(ref P.Reader r) =>
            (r.Bool(), new AlphaWarheadSyncInfo { StartTime = r.Double(), ScenarioId = r.Byte(), ScenarioType = (WarheadScenarioType)r.Byte() });
    }

    internal static class Waves
    {
        public static SpawnableWaveBase Of(P.WaveKind kind)
        {
            foreach (var wave in WaveManager.Waves)
            {
                var found = wave is NtfSpawnWave ? P.WaveKind.Ntf : wave is ChaosSpawnWave ? P.WaveKind.Chaos : wave is NtfMiniWave ? P.WaveKind.NtfMini : wave is ChaosMiniWave ? P.WaveKind.ChaosMini : (P.WaveKind)(-1);
                if (found == kind) return wave;
            }
            return null;
        }
        public static P.WaveKind? To(SpawnableWaveBase wave)
        {
            foreach (P.WaveKind kind in Enum.GetValues(typeof(P.WaveKind))) if (wave != null && ReferenceEquals(Of(kind), wave)) return kind;
            return null;
        }
        public static float Influence(P.Faction faction) => P.Respawn.GetInfluence(faction);
    }

    internal static class Bans
    {
        public static BanHandler.BanType Kind(P.BanKind kind) => kind == P.BanKind.UserId ? BanHandler.BanType.UserId : BanHandler.BanType.IP;
        // The game counts in ticks, the server in seconds since 1970.
        private static long Ticks(long seconds) => DateTimeOffset.FromUnixTimeSeconds(Math.Max(0, Math.Min(seconds, 253402300799))).UtcTicks;
        private static long Seconds(long ticks) => new DateTimeOffset(Math.Max(0, Math.Min(ticks, DateTime.MaxValue.Ticks)), TimeSpan.Zero).ToUnixTimeSeconds();
        public static BanDetails From(P.Ban ban) => new BanDetails { OriginalName = ban.Nickname, Id = ban.Id, Reason = ban.Reason, Issuer = ban.Issuer, Expires = Ticks(ban.Expires), IssuanceTime = Ticks(ban.Issued) };
        public static P.Ban To(BanHandler.BanType kind, BanDetails ban) => new P.Ban
        {
            Kind = kind == BanHandler.BanType.IP ? P.BanKind.Ip : P.BanKind.UserId, Nickname = ban.OriginalName ?? "", Id = ban.Id ?? "", Reason = ban.Reason ?? "", Issuer = ban.Issuer ?? "",
            Expires = Seconds(ban.Expires), Issued = Seconds(ban.IssuanceTime),
        };
        public static BanDetails Find(P.BanKind kind, string id)
        {
            foreach (var ban in P.Server.Bans) if (ban.Kind == kind && ban.Id == id) return From(ban);
            return new BanDetails { Id = id, OriginalName = "", Reason = "", Issuer = "" };
        }
    }
}
