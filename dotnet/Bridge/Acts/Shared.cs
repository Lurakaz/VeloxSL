// Numbers of the map and the round that plugins find in fields of the game's classes, and can write into.
//
// Most of these fields are ordinary ones, so nobody hears of a change. Both sides keep what they last heard from the other, and
// tell what differs from it. `crates/sl-game/src/plugins/lab/values.rs` has the other half: the same kinds, with their fields in
// the same order.
using System;
using System.Collections.Generic;
using CustomPlayerEffects;
using GameCore;
using Interactables.Interobjects;
using Interactables.Interobjects.DoorUtils;
using InventorySystem.Items.ThrowableProjectiles;
using LightContainmentZoneDecontamination;
using MapGeneration.Distributors;
using MapGeneration.Spawnables;
using Mirror;
using Patina;
using PlayerRoles.PlayableScps.HumeShield;
using PlayerRoles.PlayableScps.Scp939;
using PlayerRoles.Voice;
using Respawning;
using Respawning.Waves;
using Respawning.Waves.Generic;
using Scp914;
using VeloxSL.Bridge.Game;
using VeloxSL.Bridge.Server;
using UnityEngine;
using Intercom = PlayerRoles.Voice.Intercom;
using Map = VeloxSL.Bridge.Game.Map;

namespace VeloxSL.Bridge.Acts
{
    internal static class Shared
    {
        public const byte Round = 0, OfDoor = 1, Stop = 2, Lift = 3, OfGenerator = 4, Chamber = 5, Light = 6, OfTesla = 7, OfWindow = 8, Wave = 9, OfWarhead = 10, Machine = 11, Speaker = 12, Gas = 13, OfServer = 14, Exit = 15, Body = 16, Use = 17,
            Hazard = 18, Pickup = 19, Projectile = 20, Station = 21, Shield = 22, Person = 23, Process = 24, Effect = 25, Crusher = 26, Timed = 27;
        private sealed class Known
        {
            public byte Kind;
            public uint Index;
            public UnityEngine.Object Thing;
            public double[] Last;
            /// <summary>What the server last said about a number that changes in every frame.</summary>
            public float Running;
        }
        private static readonly Dictionary<(byte, uint), Known> known = new Dictionary<(byte, uint), Known>();
        private static readonly List<Known> all = new List<Known>();
        private static readonly double[] now = new double[16];

        /// <summary>Objects plugins made and the server just took over: what is written in them counts.</summary>
        private static readonly HashSet<uint> theirs = new HashSet<uint>();

        public static void Reset()
        {
#if V14
            // LabAPI has put this setting back after the last look, if it was a plugin that ended the round. The new round still comes with the old one.
            var fast = On(CustomNetworkManager.EnableFastRestart);
            if (known.TryGetValue((Round, 0), out var round) && round.Last != null && round.Last[15] != fast) Copies.Then(() => Tell(Round, 0, 15, fast));
#endif
            // The settings of the server stay what they are when a round begins.
            known.TryGetValue((OfServer, 0), out var server);
            known.Clear();
            all.Clear();
            theirs.Clear();
            if (server != null) all.Add(known[(OfServer, 0)] = server);
        }
        /// <summary>Its settings are there before any plugin is. Whatever plugins write into them from then on is a change to what the server has.</summary>
        public static void Begin()
        {
            var one = new Known { Kind = OfServer, Last = new double[14] };
            for (byte i = 0; i < one.Last.Length; i++) one.Last[i] = Ask(OfServer, 0, i);
            all.Add(known[(OfServer, 0)] = one);
            using (Handlers.Hush()) Set(one, one.Last);
            Begun = true;
        }
        public static bool Begun { get; private set; }
        public static void Take(uint id) => theirs.Add(id);
        /// <summary>A plugin took away what it had added to the map.</summary>
        public static void Forget(UnityEngine.GameObject gone)
        {
            for (var i = all.Count - 1; i >= 0; i--)
            {
                if (!(all[i].Thing is UnityEngine.Component part) || part == null || !part.transform.IsChildOf(gone.transform)) continue;
                known.Remove((all[i].Kind, all[i].Index));
                all.RemoveAt(i);
            }
        }
        /// <summary>Whether something is new here, and full of what a plugin wrote into it before.</summary>
        private static bool Fresh(byte kind, uint index, UnityEngine.Object thing)
        {
            if (Made(kind)) return theirs.Remove(index);
            // A door or a locker is several things at once.
            return (kind == OfDoor || kind == Crusher || kind == Chamber) && theirs.Count > 0 && thing is UnityEngine.Component part && part != null &&
                part.GetComponentInParent<NetworkIdentity>() is NetworkIdentity identity && identity != null && theirs.Contains(identity.netId);
        }
        public static void News(ref Reader r, Queue<Action> todo)
        {
            for (var count = r.UInt(); count > 0; count--)
            {
                var kind = r.Byte(); var index = r.UInt(); var values = new double[r.UInt()];
                for (var i = 0; i < values.Length; i++) values[i] = r.Double();
                todo.Enqueue(() =>
                {
                    if (!known.TryGetValue((kind, index), out var one)) all.Add(known[(kind, index)] = one = new Known { Kind = kind, Index = index });
                    if (one.Thing == null) one.Thing = Find(kind, index, values);
                    // What a plugin wrote since the last time stays, whatever else is new, and the server gets it afterwards.
                    List<(byte, double)> wrote = null;
                    var fresh = one.Last == null && Fresh(kind, index, one.Thing);
                    var last = fresh ? values : one.Last;
                    if (last != null && last.Length == values.Length)
                    {
                        Array.Copy(last, now, last.Length);
                        var there = Get(one, now);
                        // A hazard only works from its first frame on, which the copy may not have had yet.
                        if (fresh && kind == Hazard) now[5] = last[5];
                        // The same goes for chambers without a door, which are open then.
                        if (fresh && kind == Chamber) { if (now[0] == 0) now[0] = last[0]; now[2] = last[2]; now[3] = last[3]; }
                        if (there)
                            for (byte i = 0; i < last.Length; i++)
                                if (!now[i].Equals(last[i]) && now[i] != values[i]) (wrote = wrote ?? new List<(byte, double)>()).Add((i, now[i]));
                    }
                    if (wrote != null) foreach (var (i, value) in wrote) values[i] = value;
                    one.Last = values;
                    if (!Set(one, values)) one.Last = null;
                    if (wrote != null) Copies.Then(() => { foreach (var (i, value) in wrote) Tell(kind, index, i, value); });
                });
            }
        }
        /// <summary>Finds what plugins wrote since the last time.</summary>
        public static void Look()
        {
            for (var i = all.Count - 1; i >= 0; i--)
            {
                // Hazards and grenades go again.
                if (all[i].Thing is object && all[i].Thing == null && Made(all[i].Kind)) { known.Remove((all[i].Kind, all[i].Index)); all.RemoveAt(i); continue; }
                Compare(all[i]);
                Run(all[i]);
            }
        }
        /// <summary>Two fields are clocks. Nobody tells when they go on, so they are asked for.</summary>
        private static void Run(Known one)
        {
            if (one.Kind == Machine && Scp914Controller.Singleton is Scp914Controller machine && machine != null) Run(one, 7, ref machine.RemainingCooldown);
            else if (one.Kind == Hazard && one.Thing is Hazards.TemporaryHazard hazard && hazard != null) Run(one, 8, ref hazard.Elapsed);
        }
        private static void Run(Known one, byte field, ref float clock)
        {
            if (clock != one.Running) Tell(one.Kind, one.Index, field, clock);
            clock = one.Running = (float)Ask(one.Kind, one.Index, field);
        }
        /// <summary>Whether plugins can make things of this kind. Their numbers are those of the objects.</summary>
        private static bool Made(byte kind) => kind == Hazard || kind == Projectile;
        /// <summary>Something got a new part with these numbers in it. What it says is what everybody knows.</summary>
        public static void Fresh(byte kind, uint index)
        {
            if (!known.TryGetValue((kind, index), out var one)) return;
            one.Thing = null;
            var values = one.Last ?? new double[2];
            one.Last = null;
            if (Get(one, values)) one.Last = values;
        }
        /// <summary>The synchronized fields of a component that are not among these, though others are.</summary>
        public static ulong Rest(NetworkBehaviour component)
        {
            switch (component)
            {
                case RoundSummary _: case RoundStart _: return ~1ul;
                case RoomLightController _: return ~3ul;
                case Hazards.EnvironmentalHazard _: return ~0ul;
                default: return 0;
            }
        }
#if V14
        private const ulong ElevatorText = 2;
#else
        private const ulong ElevatorText = 1;
#endif
        /// <summary>A plugin wrote into a component. False if its fields are not among these.</summary>
        public static bool Written(NetworkBehaviour component)
        {
            switch (component)
            {
                case RoundSummary _: case RoundStart _: return Compare(Round);
                case AlphaWarheadController _: case AlphaWarheadNukesitePanel _: case AlphaWarheadActivationPanel _: return Compare(OfWarhead);
                case Scp914Controller _: return Compare(Machine);
                case Intercom _: return Compare(Speaker);
                case IntercomDisplay display: Patina.Intercom.SetText(string.IsNullOrEmpty(display._overrideText) ? null : display._overrideText); return true;
                case DecontaminationController decontamination:
                    if ((decontamination.syncVarDirtyBits & ElevatorText) != 0)
                        Act.Do(Act.DecontaminationText, w => { var text = decontamination.
#if V14
                            _elevatorsLockedText;
#else
                            _elevatorsCustomText;
#endif
                            w.Bool(text != null); if (text != null) w.Text(text); });
                    return Compare(Gas);
                case ServerConfigSynchronizer settings:
                    Compare(OfServer);
                    return (settings.syncVarDirtyBits & ~1ul) == 0 && settings.syncObjectDirtyBits == 0;
                case PlayerRoles.Ragdolls.BasicRagdoll body: if (!Knows(body)) return false; Places.Corpses.Tell(body); return true;
                case InventorySystem.Items.Pickups.ItemPickupBase pickup: return Pickups.Written(pickup);
                case BlastDoor door: if (!Knows(door)) return false; Act.Do(Act.BlastDoor, w => { w.UInt(door.netId); w.Bool(door._isOpen); }); return true;
                case BaseLocker locker:
                    if (!(Map.To(locker) is Patina.Locker known)) return false;
                    Shelves.Look(locker);
                    for (var i = 0u; i < locker.Chambers.Length; i++) Compare(Chamber, known.Id << 8 | i);
                    return true;
            }
            var found = false;
            for (var i = 0; i < all.Count; i++) if (ReferenceEquals(all[i].Thing, component)) { Compare(all[i]); found = true; }
            return found;
        }
        /// <summary>One as the server has it at this moment, for those that change all the time.</summary>
        public static double Ask(byte kind, uint index, byte field, double without = 0)
        {
            var w = Wire.Args();
            w.Byte(kind); w.UInt(index); w.Byte(field);
            var answer = Wire.Ask(Native.Op.Value, w);
            return answer.Left > 0 ? answer.Double() : without;
        }
        public static void Tell(byte kind, uint index, byte field, double value) => Act.Do(Act.SetValue, w => { w.Byte(kind); w.UInt(index); w.Byte(field); w.Double(value); });

        /// <summary>Whether the server keeps this one.</summary>
        public static bool Knows(NetworkBehaviour component) => Copies.IsServers(component.netId);
        public static void Compare(UnityEngine.Object thing)
        {
            if (thing is NetworkBehaviour component && Written(component)) return;
            for (var i = 0; i < all.Count; i++) if (ReferenceEquals(all[i].Thing, thing)) Compare(all[i]);
        }
        public static bool Compare(byte kind, uint index = 0)
        {
            if (known.TryGetValue((kind, index), out var one)) Compare(one);
            return true;
        }
        private static void Compare(Known one)
        {
            var last = one.Last;
            if (last == null) return;
            Array.Copy(last, now, last.Length);
            if (!Get(one, now)) return;
            List<byte> news = null;
            // Equals, because a number that is none is not even the same as itself.
            for (byte i = 0; i < last.Length; i++) if (!now[i].Equals(last[i])) (news = news ?? new List<byte>()).Add(i);
            if (news == null) return;
            // How much time a generator has left counts from how much it takes.
            if (one.Kind == OfGenerator) news.Reverse();
            // What the server makes of the first can come back before the second is on its way.
            var wrote = new double[last.Length];
            Array.Copy(now, wrote, last.Length);
            foreach (var i in news) last[i] = wrote[i];
            foreach (var i in news) Tell(one.Kind, one.Index, i, wrote[i]);
        }

        private static UnityEngine.Object Find(byte kind, uint index, double[] values)
        {
            switch (kind)
            {
                case OfDoor: return Map.Part<DoorVariant>(Map.Doors, index);
                case Stop: return Map.Part<ElevatorDoor>(Map.Stops, index);
                case Lift: return Map.Part<ElevatorChamber>(Map.Lifts, index);
                case OfGenerator: return Map.Part<GeneratorBase>(Map.Generators, index);
                case Chamber: return Map.Part<BaseLocker>(Map.Lockers, index >> 8) is BaseLocker locker && (index & 255) < locker.Chambers.Length ? locker.Chambers[index & 255] : null;
                case Light: return Map.Part<RoomLightController>(Map.Lamps, index);
                case OfTesla: return Map.Part<TeslaGate>(Map.Teslas, index);
                case OfWindow: return Map.Part<BreakableGlass>(Map.Windows, index);
                case Hazard: return Copies.Find(index)?.GetComponent<Hazards.EnvironmentalHazard>();
                case Projectile: return Copies.Find(index)?.GetComponent<InventorySystem.Items.ThrowableProjectiles.ThrownProjectile>();
                case Station: return Copies.Find(index)?.GetComponentInChildren<InventorySystem.Items.Firearms.Attachments.WorkstationController>(true);
                case Crusher: return Map.Part<DoorVariant>(Map.Doors, index)?.GetComponentInChildren<DoorCrusherExtension>(true);
                case Timed: return Map.Part<DoorVariant>(Map.Doors, index);
                case Exit:
                    var at = new UnityEngine.Vector3((float)values[0], (float)values[1], (float)values[2]);
                    PocketDimensionTeleport found = null;
                    foreach (var one in PocketDimensionTeleport.AllInstances)
                        if (one != null && (found == null || (one.transform.position - at).sqrMagnitude < (found.transform.position - at).sqrMagnitude)) found = one;
                    return found;
                default: return null;
            }
        }
        private static double On(bool b) => b ? 1 : 0;

        /// <summary>What the copies hold. Fields that are left alone count as unchanged. False if there is no copy.</summary>
        private static bool Get(Known one, double[] v)
        {
            switch (one.Kind)
            {
                case Round:
                    v[0] = On(RoundSummary.RoundLock);
                    v[1] = On(RoundStart.LobbyLock);
                    v[4] = RoundSummary.Kills; v[5] = RoundSummary.EscapedClassD; v[6] = RoundSummary.EscapedScientists;
                    v[7] = RoundSummary.SurvivingSCPs; v[8] = RoundSummary.KilledBySCPs; v[9] = RoundSummary.ChangedIntoZombies;
                    if (RoundSummary._singletonSet) { v[2] = On(RoundSummary.singleton.KeepRoundOnOne); v[3] = RoundSummary.singleton._extraTargets; }
                    if (RoundStart._singletonSet) v[10] = RoundStart.singleton.Timer;
                    v[12] = Respawning.RespawnTokensManager.AvailableRespawnsLeft;
                    v[13] = On(PlayerRoles.RoleAssign.RoleAssigner.ScpsOverflowing); v[14] = PlayerRoles.RoleAssign.RoleAssigner.ScpOverflowMaxHsMultiplier;
#if V14
                    v[15] = On(CustomNetworkManager.EnableFastRestart);
#endif
                    return true;
                case OfDoor:
                    if (!(one.Thing is DoorVariant door)) return false;
                    v[0] = On(door.TargetState); v[1] = door.ActiveLocks;
                    v[2] = (double)door.RequiredPermissions.RequiredPermissions; v[3] = On(door.RequiredPermissions.RequireAll); v[4] = On(door.RequiredPermissions.Bypass2176);
                    if (door is BreakableDoor breakable)
                    {
                        v[5] = breakable.RemainingHealth; v[6] = breakable._maxHealth; v[7] = (double)breakable._ignoredDamageSources;
                        v[8] = On(breakable._destroyed); v[9] = On(breakable._restrict106WhileLocked);
                    }
                    else if (door is PryableDoor gate) v[9] = On(gate._restrict106WhileLocked);
                    else if (door is BasicNonInteractableDoor plain) v[9] = On(plain._blockScp106);
                    else if (door is CheckpointDoor checkpoint)
                    {
                        v[10] = checkpoint._curSequence;
                        if (checkpoint.SequenceCtrl != null) { v[11] = checkpoint.SequenceCtrl.OpenLoopTime; v[12] = checkpoint.SequenceCtrl.WarningTime; v[13] = checkpoint.SequenceCtrl.RemainingTime; }
                    }
                    return true;
                case Crusher:
                    if (!(one.Thing is DoorCrusherExtension crusher)) return false;
                    v[0] = crusher.MinCrushThreshold; v[1] = crusher.MaxCrushThreshold; v[2] = crusher.ScpCrushDamage; v[3] = On(crusher.IgnoreScps);
                    return true;
#if V14
                case Timed:
                    if (!(one.Thing is Timed173PryableDoor late)) return false;
                    v[0] = late.TimeMark; v[1] = On(late.SmartOpen);
                    return true;
#endif
                case Stop:
                    if (!(one.Thing is DoorVariant stop)) return false;
                    v[0] = On(stop.TargetState); v[1] = stop.ActiveLocks;
                    return true;
                case Lift:
                    if (!(one.Thing is ElevatorChamber lift)) return false;
                    v[0] = On(lift._dynamicAdminLock);
                    return true;
                case OfGenerator:
                    if (!(one.Thing is GeneratorBase generator)) return false;
                    v[0] = generator._flags; v[1] = generator._totalActivationTime - generator._currentTime;
                    v[2] = generator._totalActivationTime; v[3] = generator._totalDeactivationTime;
                    v[4] = (double)generator._requiredPermission; v[5] = generator._leverDelay;
                    return true;
                case Chamber:
                    if (!(one.Thing is LockerChamber chamber)) return false;
                    v[0] = On(chamber.IsOpen); v[1] = (double)chamber.RequiredPermissions; v[2] = chamber.TargetCooldown; v[3] = On(chamber.WasEverOpened);
                    return true;
                case Light:
                    if (!(one.Thing is RoomLightController light)) return false;
                    v[0] = On(light.LightsEnabled); v[1] = light.OverrideColor.r; v[2] = light.OverrideColor.g; v[3] = light.OverrideColor.b; v[4] = light.OverrideColor.a;
#if !V14
                    v[5] = On(light.PreventBlackouts);
#endif
                    return true;
                case OfTesla:
                    if (!(one.Thing is TeslaGate tesla)) return false;
                    (v[0], v[1], v[2], v[3], v[4]) = (tesla.InactiveTime, tesla.sizeOfTrigger, tesla.distanceToIdle, tesla.windupTime, tesla.cooldownTime);
                    return true;
                case OfWindow:
                    if (!(one.Thing is BreakableGlass window)) return false;
                    v[0] = window.Health;
                    return true;
                case Wave:
                    if (one.Index >= WaveManager.Waves.Count || !(WaveManager.Waves[(int)one.Index] is TimeBasedWave wave)) return false;
                    if (wave is ILimitedWave limited) v[0] = limited.RespawnTokens;
                    if (wave.Timer != null) v[4] = On(wave.Timer._isForcefullyPaused);
                    return true;
                case OfWarhead:
                    if (AlphaWarheadController.Singleton is AlphaWarheadController warhead && warhead != null)
                    {
                        v[0] = On(warhead.IsLocked); v[1] = warhead.CooldownEndTime;
                        v[2] = warhead.Info.StartTime; v[3] = warhead.Info.ScenarioId; v[4] = (double)warhead.Info.ScenarioType;
                    }
                    if (AlphaWarheadNukesitePanel.Singleton is AlphaWarheadNukesitePanel lever && lever != null) v[5] = On(lever.enabled);
                    if (AlphaWarheadActivationPanel.Instance is AlphaWarheadActivationPanel panel && panel != null) v[6] = On(panel._unlocked);
                    v[8] = On(DeadmanSwitch._forceCountdownToggle); v[9] = DeadmanSwitch._countdownTimer;
                    v[11] = DeadmanSwitch.CountdownMaxTime; v[12] = On(DeadmanSwitch.IsDeadmanSwitchEnabled);
                    return true;
                case Machine:
                    if (!(Scp914Controller.Singleton is Scp914Controller machine) || machine == null) return false;
                    v[0] = (double)machine._knobSetting;
                    v[1] = machine.KnobChangeCooldown; v[2] = machine.TotalSequenceTime; v[3] = machine.DoorCloseTime; v[4] = machine.ItemUpgradeTime; v[5] = machine.DoorOpenTime;
                    return true;
                case Speaker:
                    if (!Intercom._singletonSet) return false;
                    v[0] = Intercom._singleton._state; v[1] = Intercom._singleton._nextTime;
                    return true;
                case Gas:
                    if (!(DecontaminationController.Singleton is DecontaminationController gas) || gas == null) return false;
                    v[0] = (double)gas._decontaminationOverride;
#if V14
                    (v[1], v[2]) = (gas._timeOffset, gas.RoundStartTime);
#endif
                    return true;
                case OfServer:
                    v[0] = On(ServerConsole.FriendlyFire); v[1] = CustomNetworkManager.slots; v[2] = CustomNetworkManager.reservedSlots; v[3] = ServerStatic._serverTickrate;
                    v[4] = On(IdleMode._idleModeEnabled); v[5] = On(IdleMode._pauseIdleMode);
                    v[6] = On(SpawnProtected.IsProtectionEnabled); v[7] = On(SpawnProtected.CanShoot); v[8] = On(SpawnProtected.PreventAllDamage); v[9] = SpawnProtected.SpawnDuration;
                    v[10] = On(Achievements.AchievementManager.AchievementsDisabled); v[11] = PlayerList.RefreshRate.Value;
                    v[12] = PlayerStatsSystem.AttackerDamageHandler._ffMultiplier; v[13] = On(FriendlyFireConfig.PauseDetector);
                    return true;
                case Hazard:
                    if (!(one.Thing is Hazards.EnvironmentalHazard hazard) || hazard == null) return false;
                    v[0] = hazard.MaxDistance; v[1] = hazard.MaxHeightDistance;
                    var offset = hazard.SourceOffset;
                    v[2] = offset.x; v[3] = offset.y; v[4] = offset.z; v[5] = On(hazard.IsActive);
                    if (hazard is Hazards.TemporaryHazard passing) v[7] = passing.HazardDuration;
                    if (hazard is Hazards.TantrumEnvironmentalHazard tantrum) v[6] = tantrum._decaySpeedOverride;
                    if (hazard is Scp939AmnesticCloudInstance cloud) { v[6] = cloud._decaySpeedOverride; v[9] = cloud._pauseDuration; v[10] = cloud._amnesiaDuration; }
                    return true;
                case Projectile:
                    if (!(one.Thing is ThrownProjectile projectile) || projectile == null) return false;
                    if (projectile is ExplosionGrenade grenade) { v[0] = grenade.MaxRadius; v[1] = grenade.ScpDamageMultiplier; }
                    else if (projectile is FlashbangGrenade flash) v[0] = flash.BlindTime;
                    else if (projectile is Scp018Projectile ball) v[0] = ball._friendlyFireTime;
                    else if (projectile is Scp2176Projectile bulb) v[0] = bulb.LockdownDuration;
                    return true;
                case Station:
                    if (!(one.Thing is InventorySystem.Items.Firearms.Attachments.WorkstationController station) || station == null) return false;
                    v[0] = station.Status; v[1] = station.KnownUser == null ? 0 : station.KnownUser.netId;
                    return true;
                case Shield:
                    if (!(Copies.Hub(one.Index)?.roleManager._curRole is IHumeShieldedRole shielded) || !(shielded.HumeShieldModule is DynamicHumeShieldController shield)) return false;
                    v[0] = shield.RegenerationRate; v[1] = shield.RegenerationCooldown;
                    return true;
                case Exit:
                    if (!(one.Thing is PocketDimensionTeleport exit)) return false;
                    v[3] = On(exit._type == PocketDimensionTeleport.PDTeleportType.Exit);
                    return true;
                default: return false;
            }
        }
        private static bool Set(Known one, double[] v)
        {
            switch (one.Kind)
            {
                case Round:
                    RoundSummary.RoundLock = v[0] != 0;
                    RoundStart.LobbyLock = v[1] != 0;
                    RoundSummary.Kills = (int)v[4]; RoundSummary.EscapedClassD = (int)v[5]; RoundSummary.EscapedScientists = (int)v[6];
                    RoundSummary.SurvivingSCPs = (int)v[7]; RoundSummary.KilledBySCPs = (int)v[8]; RoundSummary.ChangedIntoZombies = (int)v[9];
                    if (RoundSummary._singletonSet) { RoundSummary.singleton.KeepRoundOnOne = v[2] != 0; RoundSummary.singleton._extraTargets = (int)v[3]; RoundSummary.singleton.IsRoundEnded = v[11] != 0; }
                    if (RoundStart._singletonSet) RoundStart.singleton.Timer = (short)v[10];
                    Respawning.RespawnTokensManager.AvailableRespawnsLeft = (int)v[12];
                    PlayerRoles.RoleAssign.RoleAssigner.ScpsOverflowing = v[13] != 0; PlayerRoles.RoleAssign.RoleAssigner.ScpOverflowMaxHsMultiplier = (float)v[14];
#if V14
                    CustomNetworkManager.EnableFastRestart = v[15] != 0;
#endif
                    return true;
                case OfDoor:
                    if (!(one.Thing is DoorVariant door)) return false;
                    door.TargetState = v[0] != 0; door.ActiveLocks = (ushort)v[1];
                    door.RequiredPermissions.RequiredPermissions = (DoorPermissionFlags)(ushort)v[2]; door.RequiredPermissions.RequireAll = v[3] != 0; door.RequiredPermissions.Bypass2176 = v[4] != 0;
                    if (door is BreakableDoor breakable)
                    {
                        breakable.RemainingHealth = (float)v[5]; breakable._maxHealth = (float)v[6]; breakable._ignoredDamageSources = (DoorDamageType)(byte)v[7];
                        breakable._destroyed = v[8] != 0; breakable._restrict106WhileLocked = v[9] != 0;
                    }
                    else if (door is PryableDoor gate) gate._restrict106WhileLocked = v[9] != 0;
                    else if (door is BasicNonInteractableDoor plain) plain._blockScp106 = v[9] != 0;
                    else if (door is CheckpointDoor checkpoint)
                    {
                        checkpoint._curSequence = (byte)v[10];
                        if (checkpoint.SequenceCtrl != null) { checkpoint.SequenceCtrl.OpenLoopTime = (float)v[11]; checkpoint.SequenceCtrl.WarningTime = (float)v[12]; checkpoint.SequenceCtrl.RemainingTime = (float)v[13]; }
                    }
                    return true;
                case Crusher:
                    if (!(one.Thing is DoorCrusherExtension crusher)) return false;
                    (crusher.MinCrushThreshold, crusher.MaxCrushThreshold, crusher.ScpCrushDamage, crusher.IgnoreScps) = ((float)v[0], (float)v[1], (float)v[2], v[3] != 0);
                    return true;
#if V14
                case Timed:
                    if (!(one.Thing is Timed173PryableDoor late)) return false;
                    (late.TimeMark, late.SmartOpen) = ((float)v[0], v[1] != 0);
                    return true;
#endif
                case Stop:
                    if (!(one.Thing is DoorVariant stop)) return false;
                    stop.TargetState = v[0] != 0; stop.ActiveLocks = (ushort)v[1];
                    return true;
                case Lift:
                    if (!(one.Thing is ElevatorChamber lift)) return false;
                    lift._dynamicAdminLock = v[0] != 0;
                    lift.CurSequence = (ElevatorChamber.ElevatorSequence)(int)v[1];
#if V14
                    lift._syncDestinationLevel = (byte)v[2];
#else
                    lift.DestinationLevel = (int)v[2]; lift.PreviousLevel = (int)v[3];
#endif
                    return true;
                case OfGenerator:
                    if (!(one.Thing is GeneratorBase generator)) return false;
                    generator._flags = (byte)v[0]; generator._totalActivationTime = (float)v[2]; generator._totalDeactivationTime = (float)v[3];
                    generator._currentTime = generator._totalActivationTime - (float)v[1];
                    generator._requiredPermission = (DoorPermissionFlags)(ushort)v[4]; generator._leverDelay = (float)v[5];
                    // Two floats and their difference do not always give the third back.
                    v[1] = generator._totalActivationTime - generator._currentTime;
                    return true;
                case Chamber:
                    if (!(one.Thing is LockerChamber chamber)) return false;
                    // The door only moves if it is not there already.
                    chamber.IsOpen = chamber._prevDoor = v[0] != 0; chamber.RequiredPermissions = (DoorPermissionFlags)(ushort)v[1]; chamber.TargetCooldown = (float)v[2]; chamber.WasEverOpened = v[3] != 0;
                    return true;
                case Light:
                    if (!(one.Thing is RoomLightController light)) return false;
                    light.LightsEnabled = v[0] != 0; light.OverrideColor = new UnityEngine.Color((float)v[1], (float)v[2], (float)v[3], (float)v[4]);
#if !V14
                    light.PreventBlackouts = v[5] != 0;
#endif
                    return true;
                case OfTesla:
                    if (!(one.Thing is TeslaGate tesla)) return false;
                    (tesla.InactiveTime, tesla.sizeOfTrigger, tesla.distanceToIdle, tesla.windupTime, tesla.cooldownTime) = ((float)v[0], (float)v[1], (float)v[2], (float)v[3], (float)v[4]);
                    return true;
                case OfWindow:
                    if (!(one.Thing is BreakableGlass window)) return false;
                    window.Health = (float)v[0];
#if V14
                    window.IsBroken = window.Health <= 0;
#else
                    window._isBroken = window.Health <= 0;
#endif
                    return true;
                case Wave:
                    if (one.Index >= WaveManager.Waves.Count || !(WaveManager.Waves[(int)one.Index] is TimeBasedWave wave)) return false;
                    if (wave is ILimitedWave limited) limited.RespawnTokens = (int)v[0];
                    if (wave.Timer != null) wave.Timer._isForcefullyPaused = v[4] != 0;
                    OwnWaves.Next(wave, (int)v[5]);
                    return true;
                case OfWarhead:
                    if (AlphaWarheadController.Singleton is AlphaWarheadController warhead && warhead != null)
                    {
                        warhead.IsLocked = v[0] != 0; warhead.CooldownEndTime = v[1]; warhead.AlreadyDetonated = v[10] != 0;
                        warhead.Info = new AlphaWarheadSyncInfo { StartTime = v[2], ScenarioId = (byte)v[3], ScenarioType = (WarheadScenarioType)(byte)v[4] };
                    }
                    if (AlphaWarheadNukesitePanel.Singleton is AlphaWarheadNukesitePanel lever && lever != null) lever.enabled = v[5] != 0;
                    if (AlphaWarheadActivationPanel.Instance is AlphaWarheadActivationPanel panel && panel != null) panel._unlocked = v[6] != 0;
                    DeadmanSwitch.IsSequenceActive = v[7] != 0; DeadmanSwitch._forceCountdownToggle = v[8] != 0; DeadmanSwitch._countdownTimer = (float)v[9];
                    DeadmanSwitch.CountdownMaxTime = (float)v[11]; DeadmanSwitch.IsDeadmanSwitchEnabled = v[12] != 0;
                    return true;
                case Machine:
                    if (!(Scp914Controller.Singleton is Scp914Controller machine) || machine == null) return false;
                    machine._knobSetting = (Scp914KnobSetting)(byte)v[0];
                    machine.KnobChangeCooldown = (float)v[1]; machine.TotalSequenceTime = (float)v[2]; machine.DoorCloseTime = (float)v[3]; machine.ItemUpgradeTime = (float)v[4]; machine.DoorOpenTime = (float)v[5];
                    machine.IsUpgrading = v[6] != 0;
                    return true;
                case Speaker:
                    if (!Intercom._singletonSet) return false;
                    Intercom._singleton._state = (byte)v[0]; Intercom._singleton._nextTime = v[1];
                    return true;
                case Gas:
                    if (!(DecontaminationController.Singleton is DecontaminationController gas) || gas == null) return false;
                    gas._decontaminationOverride = (DecontaminationStatus)(byte)v[0];
#if V14
                    (gas._timeOffset, gas.RoundStartTime) = ((float)v[1], v[2]);
#endif
                    return true;
                case OfServer:
                    ServerConsole.FriendlyFire = v[0] != 0; CustomNetworkManager.slots = (int)v[1]; CustomNetworkManager.reservedSlots = (int)v[2]; ServerStatic._serverTickrate = (short)v[3]; Engine.ApplicationPatches.Rate = (int)v[3];
                    IdleMode._idleModeEnabled = v[4] != 0; IdleMode._pauseIdleMode = v[5] != 0;
                    SpawnProtected.IsProtectionEnabled = v[6] != 0; SpawnProtected.CanShoot = v[7] != 0; SpawnProtected.PreventAllDamage = v[8] != 0; SpawnProtected.SpawnDuration = (float)v[9];
                    Achievements.AchievementManager.AchievementsDisabled = v[10] != 0; PlayerList.RefreshRate.Value = (float)v[11];
                    PlayerStatsSystem.AttackerDamageHandler._ffMultiplier = (float)v[12]; FriendlyFireConfig.PauseDetector = v[13] != 0;
                    return true;
                case Hazard:
                    if (!(one.Thing is Hazards.EnvironmentalHazard hazard) || hazard == null) return false;
                    hazard.MaxDistance = (float)v[0]; hazard.MaxHeightDistance = (float)v[1]; hazard.SourceOffset = new UnityEngine.Vector3((float)v[2], (float)v[3], (float)v[4]);
                    if (hazard is Hazards.TemporaryHazard passing) { passing._active = v[5] != 0; passing.HazardDuration = (float)v[7]; } else hazard.IsActive = v[5] != 0;
                    if (hazard is Hazards.TantrumEnvironmentalHazard tantrum) tantrum._decaySpeedOverride = (float)v[6];
                    if (hazard is Scp939AmnesticCloudInstance cloud) { cloud._decaySpeedOverride = (float)v[6]; cloud._pauseDuration = (float)v[9]; cloud._amnesiaDuration = (float)v[10]; }
                    return true;
                case Projectile:
                    if (!(one.Thing is ThrownProjectile projectile) || projectile == null) return false;
                    if (projectile is ExplosionGrenade grenade) { grenade.MaxRadius = (float)v[0]; grenade.ScpDamageMultiplier = (float)v[1]; }
                    else if (projectile is FlashbangGrenade flash) flash.BlindTime = (float)v[0];
                    else if (projectile is Scp018Projectile ball) ball._friendlyFireTime = (float)v[0];
                    else if (projectile is Scp2176Projectile bulb) bulb.LockdownDuration = (float)v[0];
                    return true;
                case Station:
                    if (!(one.Thing is InventorySystem.Items.Firearms.Attachments.WorkstationController station) || station == null) return false;
                    station.Status = (byte)v[0]; station.KnownUser = Copies.Hub((uint)v[1]);
                    return true;
                case Shield:
                    if (!(Copies.Hub(one.Index)?.roleManager._curRole is IHumeShieldedRole shielded) || !(shielded.HumeShieldModule is DynamicHumeShieldController shield)) return false;
                    shield.RegenerationRate = (float)v[0]; shield.RegenerationCooldown = (float)v[1];
                    return true;
                case Exit:
                    if (!(one.Thing is PocketDimensionTeleport exit)) return false;
                    exit._type = v[3] != 0 ? PocketDimensionTeleport.PDTeleportType.Exit : PocketDimensionTeleport.PDTeleportType.Killer;
                    return true;
                default: return false;
            }
        }

        [On(typeof(Hazards.EnvironmentalHazard))]
        internal static class HazardPatches
        {
            private static readonly System.Reflection.FieldInfo inside = typeof(Hazards.EnvironmentalHazard).GetField("<AffectedPlayers>k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            /// <summary>Who stands in it, in the list plugins may have in their hands.</summary>
            [Before] static void get_AffectedPlayers(Hazards.EnvironmentalHazard self)
            {
                if (Copies.Find(self.netId) == null) return;
                var w = Wire.Args();
                w.UInt(self.netId);
                var r = Wire.Ask(Native.Op.Affected, w);
                var all = (List<ReferenceHub>)inside.GetValue(self);
                all.Clear();
                for (var count = r.Left > 0 ? r.UInt() : 0; count > 0; count--) if (Copies.Hub(r.UInt()) is ReferenceHub hub && hub != null) all.Add(hub);
            }
        }
        private static uint Number(WaveTimer timer) => (uint)WaveManager.Waves.IndexOf(timer._wave);
        [On(typeof(WaveTimer))]
        internal static class TimerPatches
        {
            [Replace] static float get_TimePassed(WaveTimer self) => OwnWaves.Of(self) is OwnWaves.Time own ? own.Passed : (float)Ask(Wave, Number(self), 2);
            [Replace] static void set_TimePassed(WaveTimer self, float value) { if (OwnWaves.Of(self) is OwnWaves.Time own) own.Passed = value; else Tell(Wave, Number(self), 2, value); }
            [Replace] static float get_SpawnIntervalSeconds(WaveTimer self) => OwnWaves.Of(self) is OwnWaves.Time own ? own.Interval : (float)Ask(Wave, Number(self), 1);
            [Replace] static void set_SpawnIntervalSeconds(WaveTimer self, float value) { if (OwnWaves.Of(self) is OwnWaves.Time own) own.Interval = value; else Tell(Wave, Number(self), 1, value); }
            [Replace] static float get_PauseTimeLeft(WaveTimer self) => OwnWaves.Of(self) is OwnWaves.Time own ? Math.Max(0, own.Until - UnityEngine.Time.time) : (float)Ask(Wave, Number(self), 3);
            [Replace] static bool get_IsPaused(WaveTimer self) => self.PauseTimeLeft > 0 || self.IsOutOfRespawns || DeadmanSwitch.IsSequenceActive && !AlphaWarheadController.Detonated;
            [Replace] static void Pause(WaveTimer self, float duration) { if (OwnWaves.Of(self) is OwnWaves.Time own) own.Until = UnityEngine.Time.time + duration; else Tell(Wave, Number(self), 3, duration); }
        }
    }
}
