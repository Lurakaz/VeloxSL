// Rules of the game that stand in static fields of its classes, where plugins change them without telling anybody.
//
// The server has the same ones to begin with, so only what differs from that has to be told. `crates/sl-game/src/plugins/rules.rs`
// is the other half.
using System.Collections.Generic;
using Interactables.Interobjects;
using PlayerRoles.PlayableScps.Scp106;
using Respawning;
using Respawning.Waves;
using UnityEngine;

namespace VeloxSL.Bridge.Acts
{
    internal static class Rules
    {
        private const int Waves = 4;
        private static List<float> now = new List<float>(), last = new List<float>();
        private static string server, title;

        private static void Read(List<float> all)
        {
            all.Clear();
            all.Add(Scp330Interobject.MaxAmountPerLife);
            all.Add(Scp330Interobject.TakeCooldown);
            all.Add(Scp106PocketItemManager.TimerRange.x);
            all.Add(Scp106PocketItemManager.TimerRange.y);
            for (var i = 0; i < Waves; i++)
            {
                var wave = i < WaveManager.Waves.Count ? WaveManager.Waves[i] : null;
                var (first, second) = wave is NtfSpawnWave ntf ? (ntf.CaptainPercent, ntf.SergeantPercent) : wave is ChaosSpawnWave chaos ? (chaos.LogicerPercent, chaos.ShotgunPercent) : (0, 0);
                all.Add(first);
                all.Add(second);
                var mini = wave as IMiniWave;
                all.Add(mini?.WaveSizeMultiplier ?? Share(wave));
                all.Add((float)(sbyte)(mini?.SpecialRole ?? PlayerRoles.RoleTypeId.None));
                all.Add((float)(sbyte)(mini?.DefaultRole ?? PlayerRoles.RoleTypeId.None));
                all.Add((wave as TimeBasedWave)?.AdditionalSecondsPerSpawn ?? 0);
            }
            foreach (var zone in Escape.EscapeZones)
            {
                Add(all, zone.center);
                Add(all, zone.extents);
            }
        }
        private static void Add(List<float> all, Vector3 v) { all.Add(v.x); all.Add(v.y); all.Add(v.z); }
        /// <summary>How many of everybody come with one of the big waves.</summary>
        private static float Share(SpawnableWaveBase wave) =>
            wave?.Configuration is Respawning.Config.PrimaryWaveConfig<NtfSpawnWave> ntf ? ntf.SizePercentage
            : wave?.Configuration is Respawning.Config.PrimaryWaveConfig<ChaosSpawnWave> chaos ? chaos.SizePercentage : 0;
        /// <summary>What is there now is what the server knows.</summary>
        public static void Begin()
        {
            Read(last);
            Items(kept);
            (server, title) = (ServerConsole.ServerName, PlayerList.Title.Value);
        }
        /// <summary>What somebody with a role begins with: the role, how many items and which, how many kinds of ammo, and how much of each.</summary>
        private static void Items(List<int> all)
        {
            all.Clear();
            foreach (var pair in InventorySystem.Configs.StartingInventories.DefinedInventories)
            {
                all.Add((int)pair.Key);
                all.Add(pair.Value.Items?.Length ?? 0);
                if (pair.Value.Items != null) foreach (var item in pair.Value.Items) all.Add((int)item);
                all.Add(pair.Value.Ammo?.Count ?? 0);
                if (pair.Value.Ammo != null) foreach (var ammo in pair.Value.Ammo) { all.Add((int)ammo.Key); all.Add(ammo.Value); }
            }
        }
        private static List<int> items = new List<int>(), kept = new List<int>();
        /// <summary>Tells the server if a plugin has changed what somebody begins with.</summary>
        public static void Loadouts()
        {
            Items(items);
            var same = items.Count == kept.Count;
            for (var i = 0; same && i < items.Count; i++) same = items[i] == kept[i];
            if (same) return;
            (items, kept) = (kept, items);
            Act.Do(Act.Loadouts, w =>
            {
                w.UInt((uint)InventorySystem.Configs.StartingInventories.DefinedInventories.Count);
                for (var i = 0; i < kept.Count;)
                {
                    w.Byte((byte)(sbyte)kept[i++]);
                    var count = kept[i++];
                    w.UInt((uint)count);
                    while (count-- > 0) w.Int(kept[i++]);
                    count = kept[i++];
                    w.UInt((uint)count);
                    while (count-- > 0) { w.Int(kept[i++]); w.UInt((uint)kept[i++]); }
                }
            });
        }
        private static int soon;
        public static void Look()
        {
            Loadouts();
            // The server learns its own address some time after the start.
            if (string.IsNullOrEmpty(ServerConsole.Ip) && --soon < 0 && Patina.Server.IpAddress is string ip)
            {
                if (ip.Length > 0) ServerConsole.Ip = ip;
                soon = 60;
            }
            if (!ReferenceEquals(server, ServerConsole.ServerName) && server != ServerConsole.ServerName) Name(0, server = ServerConsole.ServerName);
            if (!ReferenceEquals(title, PlayerList.Title.Value) && title != PlayerList.Title.Value) Name(1, title = PlayerList.Title.Value);
            Read(now);
            var same = now.Count == last.Count;
            for (var i = 0; same && i < now.Count; i++) same = now[i].Equals(last[i]);
            if (same) return;
            (now, last) = (last, now);
            var v = last;
            Act.Do(Act.Rules, w =>
            {
                w.Int((int)v[0]);
                for (var i = 1; i < 4; i++) w.Float(v[i]);
                var at = 4 + 6 * Waves;
                w.UInt((uint)(v.Count - at) / 6);
                for (var i = at; i < v.Count; i++) w.Float(v[i]);
                for (var i = 4; i < at; i += 6)
                {
                    for (var j = 0; j < 3; j++) w.Float(v[i + j]);
                    w.Byte((byte)(sbyte)v[i + 3]);
                    w.Byte((byte)(sbyte)v[i + 4]);
                    w.Float(v[i + 5]);
                }
            });
        }
        private static void Name(byte which, string name) => Act.Do(Act.Rename, w => { w.Byte(which); w.Text(name ?? ""); });
    }
}
