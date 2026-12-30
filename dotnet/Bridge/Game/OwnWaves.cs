// Waves plugins add to those of the game, for SCPs for example. The server knows nothing of them, so they are here, as in the game.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using LabApi.Events.Arguments.ServerEvents;
using LabApi.Events.Handlers;
using PlayerRoles;
using Respawning;
using Respawning.NamingRules;
using Respawning.Waves;
using Respawning.Waves.Generic;

namespace VeloxSL.Bridge.Game
{
    internal static class OwnWaves
    {
        public sealed class Time { public float Passed, Interval, Until; }
        private static readonly ConditionalWeakTable<WaveTimer, Time> times = new ConditionalWeakTable<WaveTimer, Time>();
        /// <summary>Whether a plugin made it.</summary>
        public static bool Is(SpawnableWaveBase wave) => wave != null && !Lives.IsGames(wave.GetType());
        /// <summary>The clock of a wave of a plugin. The server has those of the others.</summary>
        public static Time Of(WaveTimer timer) => Is(timer._wave) ? times.GetValue(timer, _ => new Time { Interval = timer.DefaultSpawnInterval }) : null;

        /// <summary>The server says which of its waves comes next.</summary>
        public static void Next(SpawnableWaveBase wave, int stage)
        {
            if (stage != 0) (WaveManager._nextWave, WaveManager.State) = (wave, stage == 1 ? WaveQueueState.WaveSelected : WaveQueueState.WaveSpawning);
            else if (ReferenceEquals(WaveManager._nextWave, wave)) (WaveManager._nextWave, WaveManager.State) = (null, WaveQueueState.Idle);
        }

        private static int round = -1;
        private static float ends;
        /// <summary>WaveManager.Update for those of plugins.</summary>
        public static void Frame()
        {
            if (WaveManager.Waves.Count <= 4) return;
            if (round != Copies.Round)
            {
                round = Copies.Round;
                influence.Clear();
                foreach (var wave in WaveManager.Waves) if (Is(wave) && wave is TimeBasedWave timed) timed.Timer?.Reset(true);
                if (Is(WaveManager._nextWave)) (WaveManager._nextWave, WaveManager.State) = (null, WaveQueueState.Idle);
            }
            if (!RoundSummary.RoundInProgress()) return;
            foreach (var wave in WaveManager.Waves) if (Is(wave) && wave is TimeBasedWave timed) timed.Timer?.Update();
            if (WaveManager.State == WaveQueueState.Idle)
            {
                foreach (var wave in WaveManager.Waves.ToArray())
                {
                    if (!Is(wave) || !(wave is TimeBasedWave timed) || timed.Timer == null || !wave.Configuration.IsEnabled || !timed.IsReadyToSpawn || timed.Timer.IsPaused || wave is ILimitedWave limited && limited.RespawnTokens <= 0) continue;
                    WaveManager.InitiateRespawn(wave);
                    return;
                }
                return;
            }
            if (!Is(WaveManager._nextWave) || !WaveSpawner.AnyPlayersAvailable) return;
            if (WaveManager.State == WaveQueueState.WaveSelected) Begin(WaveManager._nextWave);
            else if (UnityEngine.Time.time >= ends) WaveManager.Spawn(WaveManager._nextWave);
        }
        public static void Choose(SpawnableWaveBase wave)
        {
            var a = new WaveTeamSelectingEventArgs(wave);
            ServerEvents.OnWaveTeamSelecting(a);
            if (!a.IsAllowed) return;
            var chosen = a.Wave ?? wave;
            if (!Is(chosen)) { WaveManager.InitiateRespawn(chosen); return; }
            (WaveManager._nextWave, WaveManager.State) = (chosen, WaveQueueState.WaveSelected);
            ServerEvents.OnWaveTeamSelected(new WaveTeamSelectedEventArgs(chosen));
        }
        private static void Begin(SpawnableWaveBase wave)
        {
            WaveManager.State = WaveQueueState.WaveSpawning;
#if !V14
            if (WaveManager.OnWaveAnimationStart != null) Handlers.ToPlugins(WaveManager.OnWaveAnimationStart, wave);
#endif
            if (WaveManager.OnWaveTrigger != null) Handlers.ToPlugins(WaveManager.OnWaveTrigger, wave);
            // Nothing else comes meanwhile. Nobody sees anything of this one, so it does not take longer than what it says.
            var time = wave is IAnimatedWave animated ? animated.AnimationDuration : 1;
            foreach (var other in WaveManager.Waves) if (other is TimeBasedWave timed) timed.Timer?.Pause(time);
            ends = UnityEngine.Time.time + (wave is IAnimatedWave ? time : 0);
        }
        public static void Spawn(SpawnableWaveBase wave)
        {
            if (wave == null) return;
            (WaveManager.State, WaveManager._nextWave) = (WaveQueueState.WaveSpawned, null);
            try
            {
                wave.OnWaveSpawned();
                var spawned = WaveSpawner.SpawnWave(wave);
                Spawned(wave, spawned);
                RespawnTokensManager.OnWaveSpawned(wave, spawned);
                if (WaveManager.OnWaveSpawned != null) Handlers.ToPlugins(WaveManager.OnWaveSpawned, wave, spawned);
            }
            finally { WaveManager.State = WaveQueueState.Idle; }
        }
        /// <summary>Every wave hears of all others.</summary>
        public static void Spawned(SpawnableWaveBase wave, List<ReferenceHub> players)
        {
            foreach (var one in WaveManager.Waves.ToArray()) if (Is(one)) one.OnAnyWaveSpawned(wave, players);
        }

        // ---- What sides have for which the server has no reinforcements. ------------------------------------------------------------------

        private static readonly Dictionary<Faction, float> influence = new Dictionary<Faction, float>();
        public static float Influence(Faction faction) => influence.TryGetValue(faction, out var now) ? now : 0;
        public static void Influence(Faction faction, float value)
        {
            var a = new ModifyingFactionInfluenceEventArgs(faction, value);
            ServerEvents.OnModifyingFactionInfluence(a);
            if (!a.IsAllowed) return;
            influence[a.Faction] = a.Influence;
            if (FactionInfluenceManager.InfluenceModified != null) Handlers.ToPlugins(FactionInfluenceManager.InfluenceModified, a.Faction, a.Influence);
            if (RespawnTokensManager.Milestones.ContainsKey(a.Faction)) RespawnTokensManager.OnPointsModified(a.Faction, a.Influence);
            ServerEvents.OnModifiedFactionInfluence(new ModifiedFactionInfluenceEventArgs(a.Faction, a.Influence));
        }
    }

    /// <summary>The names of the units of the Nine-Tailed Fox.</summary>
    internal static class Units
    {
        private static List<string> coming;
        public static void News(ref Patina.Reader r)
        {
            var names = new List<string>();
            for (var count = r.UInt(); count > 0; count--) names.Add(r.Text());
            coming = names;
        }
        /// <summary>In the game the server gets the messages with the names like a client, one frame after it sent them. Plugins count on that.</summary>
        public static void Frame()
        {
            if (coming == null) return;
            var names = coming;
            coming = null;
            if (!NamingRulesManager.GeneratedNames.TryGetValue(Team.FoundationForces, out var known) || known.Count > names.Count) NamingRulesManager.GeneratedNames[Team.FoundationForces] = known = new List<string>();
            for (var i = known.Count; i < names.Count; i++)
            {
                known.Add(names[i]);
                if (NamingRulesManager.OnNameAdded != null) Handlers.ToPlugins(NamingRulesManager.OnNameAdded, Team.FoundationForces, names[i], i);
            }
        }
    }
    [On(typeof(NamingRulesManager))]
    internal static class UnitPatches
    {
        /// <summary>Teams plugins made rules for get their names from them.</summary>
        [Before] static bool ServerGenerateName(Team team, UnitNamingRule rule)
        {
            if (team != Team.FoundationForces) return true;
            Acts.Act.Do(Acts.Act.NameUnit, w => { });
            return false;
        }
    }
    [On(typeof(HumanRole))]
    internal static class MemberPatches
    {
        [Before] static void set_UnitNameId(HumanRole self, byte value) { if (!Handlers.Quiet && self.TryGetOwner(out var hub)) Acts.Act.Do(Acts.Act.SetUnit, w => { w.UInt(hub.netId); w.Byte(value); }); }
    }
}
