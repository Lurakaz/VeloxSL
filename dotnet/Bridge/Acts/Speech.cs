// What CASSIE says and is about to say.
//
// The server has the queue. Plugins see it in the class of the game that would have it, with an object for every announcement, so what plugins make, change or take
// back here has a number the server knows it by.
using System;
using System.Collections.Generic;
using System.Linq;
using Cassie;
using Footprinting;
using LabApi.Events.Arguments.ServerEvents;
using LabApi.Events.Handlers;
using Mirror;
using PlayerRoles;
using Respawning;
using Respawning.Waves;
using VeloxSL.Bridge.Game;
using Subtitles;
using P = Patina;

namespace VeloxSL.Bridge.Acts
{
    internal static class Speech
    {
        /// <summary>The numbers of those plugins make start here.</summary>
        private const uint Own = 1u << 31;
        private static uint last;
        private static readonly Dictionary<uint, CassieAnnouncement> known = new Dictionary<uint, CassieAnnouncement>();

        private static byte[] Write(CassieTtsPayload payload)
        {
            var w = new NetworkWriter();
            // Nobody can write a text that is not there.
            if (payload.Content == null) payload = new CassieTtsPayload(payload, "");
            if (payload.SubtitleSource == CassieTtsPayload.SubtitleMode.FromTranslation && payload._subtitleMessage.SubtitleParts == null) payload = new CassieTtsPayload(payload.Content, false, payload.PlayBackground);
            payload.WriteSelf(w);
            return w.ToArray();
        }
        private static CassieTtsPayload Read(byte[] payload) => new CassieTtsPayload(new NetworkReader(payload));
        private static uint Number(CassieAnnouncement announcement)
        {
            foreach (var pair in known) if (ReferenceEquals(pair.Value, announcement)) return pair.Key;
            return 0;
        }
        /// <summary>Tells the server of an announcement of a plugin.</summary>
        private static void Give(CassieAnnouncement announcement)
        {
            var id = Own | ++last;
            known[id] = announcement;
            CassieAnnouncementDispatcher.AllAnnouncements.Add(announcement);
            Act.Do(Act.Cassie, w => { w.UInt(id); w.Bytes(Write(announcement.Payload)); w.Float(announcement.Priority); w.Float(announcement._glitchScale); });
        }
        /// <summary>Whether what the game's code does with an announcement has to be done here: a plugin made it, or patched that.</summary>
        private static bool Theirs(uint id, CassieAnnouncement announcement, string method) =>
            (id & Own) != 0 || !Lives.IsGames(announcement.GetType()) || Patched.How(announcement, method) != Patched.Kind.None;
        private static void Do(Action action)
        {
            try { action(); }
            catch (Exception e) { UnityEngine.Debug.LogException(e); }
        }

        /// <summary>What plugins say about an announcement.</summary>
        private static class Ask
        {
#if V14
            // LabAPI has no events for them yet. Plugins patch the method that puts one into the queue.
            private static CassieAnnouncement asked, passed;
            /// <summary>Whether an announcement in the game's method is only there for its patches.</summary>
            public static bool Past(CassieAnnouncement announcement)
            {
                if (asked == null) return false;
                (asked, passed) = (null, announcement);
                return true;
            }
            public static bool Queuing(ref CassieAnnouncement announcement, bool servers)
            {
                if (!servers || !Patched.Is(typeof(CassieAnnouncementDispatcher), nameof(CassieAnnouncementDispatcher.AddToQueue))) return true;
                (asked, passed) = (announcement, null);
                try { CassieAnnouncementDispatcher.AddToQueue(announcement); }
                finally { (announcement, asked, passed) = (passed, null, null); }
                return announcement != null;
            }
            public static void Queued(CassieAnnouncement announcement) { }
            public static bool Playing(ref CassieAnnouncement announcement) => true;
            public static void Played(CassieAnnouncement announcement) { }
            public static void Finished(CassieAnnouncement announcement) { }
            public static bool Cancelling(CassieAnnouncement announcement) => true;
            public static void Cancelled(CassieAnnouncement announcement) { }
            public static void Cleared() { }
#else
            public static bool Past(CassieAnnouncement announcement) => false;
            public static bool Queuing(ref CassieAnnouncement announcement, bool servers)
            {
                var a = new CassieQueuingAnnouncementEventArgs(announcement);
                ServerEvents.OnCassieQueuingAnnouncement(a);
                announcement = a.Announcement;
                return a.IsAllowed && announcement != null;
            }
            public static void Queued(CassieAnnouncement announcement) => ServerEvents.OnCassieQueuedAnnouncement(new CassieQueuedAnnouncementEventArgs(announcement));
            public static bool Playing(ref CassieAnnouncement announcement)
            {
                var a = new CassiePlayingAnnouncementEventArgs(announcement);
                ServerEvents.OnCassiePlayingAnnouncement(a);
                announcement = a.Announcement;
                return a.IsAllowed && announcement != null;
            }
            public static void Played(CassieAnnouncement announcement) => ServerEvents.OnCassiePlayedAnnouncement(new CassiePlayedAnnouncementEventArgs(announcement));
            public static void Finished(CassieAnnouncement announcement) => ServerEvents.OnCassieFinishedAnnouncement(new CassieFinishedAnnouncementEventArgs(announcement));
            public static bool Cancelling(CassieAnnouncement announcement)
            {
                var a = new CassieCancellingAnnouncementEventArgs(announcement);
                ServerEvents.OnCassieCancellingAnnouncement(a);
                return a.IsAllowed;
            }
            public static void Cancelled(CassieAnnouncement announcement) => ServerEvents.OnCassieCancelledAnnouncement(new CassieCancelledAnnouncementEventArgs(announcement));
            public static void Cleared() => ServerEvents.OnCassieClearedQueue();
#endif
        }
        private static CassieAnnouncement Make(P.AnnouncementQueuing e)
        {
            CassieAnnouncement made;
            switch (e.Kind)
            {
                case 1:
                    var end = Engine.World.New<CassieScpTerminationAnnouncement>();
                    end._victims = new List<Footprint>(e.Victims.Select(role => new Footprint { Role = (RoleTypeId)(int)role, IsSet = true }));
                    end._announcementTts = e.Text;
                    end._subtitles = new SubtitlePart[0];
                    made = end;
                    break;
                case 2:
                    var arrival = Engine.World.New<CassieWaveAnnouncement>();
                    arrival.Wave = Events.Waves.Of((P.WaveKind)e.Wave) as IAnnouncedWave;
                    made = arrival;
                    break;
                case 3: made = Engine.World.New<Cassie079RecontainAnnouncement>(); break;
                default: made = Engine.World.New<CassieAnnouncement>(); break;
            }
            (made.Payload, made.Priority, made._glitchScale) = (Read(e.Payload), e.Priority, e.Glitch);
            return made;
        }

        public static void Queuing(P.AnnouncementQueuing e)
        {
            var made = Make(e);
            var chosen = made;
            if (!(e.Allowed = Ask.Queuing(ref chosen, true))) return;
            known[(uint)e.Id] = chosen;
            CassieAnnouncementDispatcher.AllAnnouncements.Add(chosen);
            e.Other = !ReferenceEquals(chosen, made);
            (e.Payload, e.Priority, e.Glitch) = (Write(chosen.Payload), chosen.Priority, chosen._glitchScale);
        }
        public static void Queued(P.AnnouncementQueued e)
        {
            if (known.TryGetValue((uint)e.Id, out var announcement)) Ask.Queued(announcement);
        }
        public static void Playing(P.AnnouncementPlaying e)
        {
            if (!known.TryGetValue((uint)e.Id, out var announcement)) known[(uint)e.Id] = announcement = new CassieAnnouncement(Read(e.Payload), e.Priority, e.Glitch);
            CassieAnnouncementDispatcher.AllAnnouncements.Remove(announcement);
            var chosen = announcement;
            if (!(e.Allowed = Ask.Playing(ref chosen))) { known.Remove((uint)e.Id); return; }
            known[(uint)e.Id] = chosen;
            e.Other = !ReferenceEquals(chosen, announcement);
            // What the game's own kinds do now, the server does.
            if (Theirs((uint)e.Id, chosen, nameof(chosen.OnStartedPlaying)))
            {
                Do(chosen.OnStartedPlaying);
                e.Ready = true;
            }
            (e.Payload, e.Priority, e.Glitch) = (Write(chosen.Payload), chosen.Priority, chosen._glitchScale);
        }
        public static void Played(P.AnnouncementPlayed e)
        {
            if (!known.TryGetValue((uint)e.Id, out var announcement)) return;
            announcement.Payload = Read(e.Payload);
            CassieAnnouncementDispatcher.CurrentAnnouncement = announcement;
            (CassieAnnouncementDispatcher.AnnouncementFinishTime, CassieAnnouncementDispatcher.NextAnnouncementTime) = (e.Finish, e.Next);
            Ask.Played(announcement);
        }
        public static void Finished(P.AnnouncementFinished e)
        {
            if (!known.TryGetValue((uint)e.Id, out var announcement)) return;
            known.Remove((uint)e.Id);
            if (ReferenceEquals(CassieAnnouncementDispatcher.CurrentAnnouncement, announcement)) CassieAnnouncementDispatcher.CurrentAnnouncement = null;
            if (Theirs((uint)e.Id, announcement, nameof(announcement.OnFinishedPlaying))) Do(announcement.OnFinishedPlaying);
            Ask.Finished(announcement);
        }
        public static void Cleared()
        {
            var gone = CassieAnnouncementDispatcher.AllAnnouncements.ToArray();
            Reset();
            foreach (var announcement in gone) if (!Lives.IsGames(announcement.GetType())) Do(announcement.OnCancelled);
            Ask.Cleared();
        }
        /// <summary>Kinds of plugins hear of every frame they wait or are said in.</summary>
        public static void Frame()
        {
            if (known.Count == 0) return;
            foreach (var announcement in CassieAnnouncementDispatcher.AllAnnouncements.ToArray()) if (!Lives.IsGames(announcement.GetType())) Do(announcement.UpdateQueued);
            if (CassieAnnouncementDispatcher.CurrentAnnouncement is CassieAnnouncement current && !Lives.IsGames(current.GetType())) Do(current.UpdatePlayed);
        }
        /// <summary>Nothing of a round is said in the next.</summary>
        public static void Reset()
        {
            known.Clear();
            CassieAnnouncementDispatcher.AllAnnouncements.Clear();
            CassieAnnouncementDispatcher.CurrentAnnouncement = null;
            CassieAnnouncementDispatcher.AnnouncementFinishTime = CassieAnnouncementDispatcher.NextAnnouncementTime = 0;
        }

        [On(typeof(CassieAnnouncementDispatcher))]
        internal static class DispatcherPatches
        {
            [Replace] static bool AddToQueue(CassieAnnouncement announcement)
            {
                if (Handlers.Quiet || announcement == null || CassieAnnouncementDispatcher.AllAnnouncements.Contains(announcement)) return false;
                if (Ask.Past(announcement)) return true;
                if (!Ask.Queuing(ref announcement, false)) return false;
                Give(announcement);
                Ask.Queued(announcement);
                return true;
            }
            [Replace] static bool Cancel(CassieAnnouncement announcement)
            {
                var id = Number(announcement);
                if (id == 0 || !CassieAnnouncementDispatcher.AllAnnouncements.Contains(announcement)) return false;
                if (!Ask.Cancelling(announcement)) return false;
                known.Remove(id);
                CassieAnnouncementDispatcher.AllAnnouncements.Remove(announcement);
                if (!Lives.IsGames(announcement.GetType())) Do(announcement.OnCancelled);
                Act.Do(Act.CancelAnnouncement, w => w.UInt(id));
                Ask.Cancelled(announcement);
                return true;
            }
            [Replace] static void ClearAll() => P.Cassie.Clear();
            [Replace] static void SetPositionWithinPriority(CassieAnnouncement announcement, int position)
            {
                var all = CassieAnnouncementDispatcher.AllAnnouncements;
                if (!all.Contains(announcement)) return;
                var same = all.Where(a => a != announcement && UnityEngine.Mathf.Approximately(a.Priority, announcement.Priority)).ToList();
                all.RemoveAll(a => a == announcement || same.Contains(a));
                same.Insert(Math.Max(0, Math.Min(position, same.Count)), announcement);
                all.AddRange(same);
                Act.Do(Act.OrderAnnouncements, w => { w.UInt((uint)all.Count); foreach (var a in all) w.UInt(Number(a)); });
            }
        }
    }
}
