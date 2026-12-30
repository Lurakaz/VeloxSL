// What plugins do to the facility and the round, done by the server.
using System;
using System.Collections.Generic;
using Footprinting;
using GameCore;
using Interactables.Interobjects;
using Interactables.Interobjects.DoorUtils;
using LightContainmentZoneDecontamination;
using MapGeneration.Distributors;
using MapGeneration.Spawnables;
using Mirror;
using Patina;
using PlayerRoles;
using PlayerRoles.PlayableScps.Scp049.Zombies;
using PlayerRoles.Ragdolls;
using PlayerRoles.Voice;
using PlayerStatsSystem;
using RelativePositioning;
using Respawning;
using Respawning.Waves;
using RoundRestarting;
using Scp914;
using VeloxSL.Bridge.Engine;
using VeloxSL.Bridge.Events;
using VeloxSL.Bridge.Game;
using UnityEngine;
using Map = VeloxSL.Bridge.Game.Map;
using P = Patina;
using Quaternion = UnityEngine.Quaternion;
using Vector3 = UnityEngine.Vector3;
using RoleTypeId = PlayerRoles.RoleTypeId;
using Faction = PlayerRoles.Faction;

namespace VeloxSL.Bridge.Acts
{
    internal static class Places
    {
        private static uint? Id(ReferenceHub hub) => hub != null && hub.netId != 0 && !ReferenceEquals(hub, Game.Players.Host) ? hub.netId : (uint?)null;
        private static void Maybe(Writer w, uint? id) { w.Bool(id != null); if (id is uint one) w.UInt(one); }
        /// <summary>Lets a player use something, wherever the player is. True if the server does not know the thing.</summary>
        internal static bool Use(NetworkBehaviour thing, ReferenceHub ply, byte colliderId)
        {
            if (thing.netId == 0 || !Shared.Knows(thing)) return true;
            if (Id(ply) is uint player) Act.Do(Act.Use, w => { w.UInt(player); w.UInt(thing.netId); w.Byte(colliderId); });
            return false;
        }

        [On(typeof(DoorVariant))]
        internal static class DoorPatches
        {
            [Before] static bool ServerInteract(DoorVariant self, ReferenceHub ply, byte colliderId) => Use(self, ply, colliderId);
            [Before] static bool ServerChangeLock(DoorVariant self, DoorLockReason reason, bool newState)
            {
                if (!(Map.To(self) is P.Door door))
                {
                    // A door of a lift, or one a plugin put there.
                    var locks = newState ? self.ActiveLocks | (ushort)reason : self.ActiveLocks & ~(ushort)reason;
                    self.NetworkActiveLocks = (ushort)locks;
                    return false;
                }
                if (newState) door.Lock((P.DoorLock)(ushort)reason); else door.Unlock((P.DoorLock)(ushort)reason);
                return false;
            }
        }
        private static bool Damage(DoorVariant door, float hp, DoorDamageType type, Footprint attacker, ref bool result)
        {
            if (!(Map.To(door) is P.Door known)) return true;
            result = Act.DoBool(Act.DamageDoor, w => { w.UInt(known.Id); w.Float(hp); w.Byte((byte)type); Maybe(w, attacker.IsSet ? Id(attacker.Hub) : null); });
            return false;
        }
        private static bool Repair(DoorVariant door) => Map.To(door) is P.Door known && Act.DoBool(Act.RepairDoor, w => w.UInt(known.Id));
        [On(typeof(BreakableDoor))]
        internal static class BreakablePatches
        {
            [Replace] static bool ServerDamage(BreakableDoor self, float hp, DoorDamageType type, Footprint attacker) { var done = false; Damage(self, hp, type, attacker, ref done); return done; }
            [Replace] static bool ServerRepair(BreakableDoor self) => Repair(self);
        }
        [On(typeof(CheckpointDoor))]
        internal static class CheckpointPatches
        {
            [Replace] static bool ServerDamage(CheckpointDoor self, float hp, DoorDamageType type, Footprint attacker) { var done = false; Damage(self, hp, type, attacker, ref done); return done; }
            [Replace] static bool ServerRepair(CheckpointDoor self) => Repair(self);
        }
        [On(typeof(PryableDoor))]
        internal static class GatePatches
        {
            [Replace] static bool TryPryGate(PryableDoor self, ReferenceHub player) => Map.To(self) is P.Door door && Act.DoBool(Act.PryGate, w => { w.UInt(door.Id); w.UInt(player != null ? player.netId : 0); });
        }

        [On(typeof(ElevatorChamber))]
        internal static class LiftPatches
        {
            [Replace] static void ServerSetDestination(ElevatorChamber self, int level, bool allowQueueing)
            {
                if (level >= 0 && Map.To(self) is P.Elevator lift) Act.Do(Act.SendLift, w => { w.UInt(lift.Id); w.UInt((uint)level); w.Bool(allowQueueing); });
            }
            [Replace, Newer] static void ServerSetDestinationInstantly(ElevatorChamber self, int level) { if (level >= 0) Map.To(self)?.Send(level); }
            [Replace] static void ServerLockAllDoors(ElevatorChamber self, DoorLockReason lockReason, bool state)
            {
                if (!(Map.To(self) is P.Elevator lift)) return;
                if (state) lift.Lock((P.DoorLock)(ushort)lockReason); else lift.Unlock((P.DoorLock)(ushort)lockReason);
            }
            [Replace] static void ServerInteract(ElevatorChamber self, ReferenceHub ply, byte colliderId)
            {
                if (!(Map.To(self) is P.Elevator lift) || !lift.IsReady || self.ActiveLocksAnyDoors != DoorLockReason.None && (ply == null || !ply.serverRoles.BypassMode)) return;
                lift.Send((lift.Level + 1) % Math.Max(1, lift.Levels));
            }
            [Replace] static void set_DynamicAdminLock(ElevatorChamber self, bool value) { self._dynamicAdminLock = value; Shared.Compare(self); }
        }
        /// <summary>The server moves the doors.</summary>
        [On(typeof(BasicDoor))]
        internal static class MovingPatches
        {
            [Replace] static float GetExactState(BasicDoor self) => Map.To(self) is P.Door door ? door.Openness : self.TargetState ? 1 : 0;
            [Replace] static bool AllowInteracting(BasicDoor self, ReferenceHub ply, byte colliderId) => !(Map.To(self) is P.Door door) || door.CanInteract;
        }
        [On(typeof(ElevatorDoor))]
        internal static class StopPatches
        {
            [Replace] static void ServerInteract(ElevatorDoor self, ReferenceHub ply, byte colliderId) { if (self.Chamber != null) self.Chamber.ServerInteract(ply, colliderId); }
        }

        [On(typeof(GeneratorBase))]
        internal static class GeneratorPatches
        {
            [Before] static bool ServerInteract(GeneratorBase self, ReferenceHub ply, byte colliderId) => Use(self, ply, colliderId);
        }
#if !V14
        /// <summary>The generator on the surface. The server says that it starts and does what it is there for as soon as it knows, so nobody else has to.</summary>
        [On(typeof(EmergencyGenerator))]
        internal static class SurfacePatches
        {
            [Replace] static void set_Activating(EmergencyGenerator self, bool value)
            {
                if (value) self._leverStopwatch.Restart();
                self.ServerSetFlag(GeneratorBase.GeneratorFlags.Activating, value);
            }
            [Replace] static void set_Engaged(EmergencyGenerator self, bool value) => self.ServerSetFlag(GeneratorBase.GeneratorFlags.Engaged, value);
        }
#endif
        [On(typeof(BlastDoor))]
        internal static class BlastPatches
        {
            /// <summary>The server asks whether it may move, and tells when it does.</summary>
            [Replace] static void ServerSetTargetState(BlastDoor self, bool isOpen)
            {
                if (self.netId == 0 || !Shared.Knows(self)) { self.Network_isOpen = isOpen; return; }
                self._isOpen = Act.DoBool(Act.BlastDoor, w => { w.UInt(self.netId); w.Bool(isOpen); });
            }
            /// <summary>What the game does wherever the door moved. Here it did already.</summary>
            [Replace] static void SetDoorState(BlastDoor self, bool _, bool newState) { }
        }
        [On(typeof(MapGeneration.Distributors.Locker))]
        internal static class LockerPatches
        {
            [Before] static bool ServerInteract(MapGeneration.Distributors.Locker self, ReferenceHub ply, byte colliderId) => Use(self, ply, colliderId);
            [Replace] static void FillChamber(MapGeneration.Distributors.Locker self, MapGeneration.Distributors.LockerChamber ch) => Fill(self, ch, null);
        }
#if !V14
        [On(typeof(MapGeneration.Distributors.PersonnelLocker))]
        internal static class PersonnelPatches
        {
            [Before] static bool ServerInteract(MapGeneration.Distributors.PersonnelLocker self, ReferenceHub ply, byte colliderId) => Use(self, ply, colliderId);
            [Replace] static void FillChamber(MapGeneration.Distributors.PersonnelLocker self, MapGeneration.Distributors.LockerChamber chamber) => Fill(self, chamber, null);
        }
#endif
        [On(typeof(MapGeneration.Distributors.LockerChamber))]
        internal static class ChamberPatches
        {
            private static P.Locker Known(MapGeneration.Distributors.LockerChamber self, out BaseLocker locker) =>
                (locker = self.GetComponentInParent<BaseLocker>()) != null ? Map.To(locker) : null;
            [Replace] static bool get_CanInteract(MapGeneration.Distributors.LockerChamber self) =>
                !(Known(self, out var locker) is P.Locker known) || known.CanInteract(Array.IndexOf(locker.Chambers, self));
            // What waits for the door to open, the server gives out.
            [Before] static bool OnFirstTimeOpen(MapGeneration.Distributors.LockerChamber self) => Known(self, out _) is null;
            [Replace] static void SpawnItem(MapGeneration.Distributors.LockerChamber self, ItemType id, int amount
#if !V14
                , ushort ammoAmount
#endif
                )
            {
                for (var i = 0; i < amount && i < 32; i++) Fill(self.GetComponentInParent<BaseLocker>(), self, id);
            }
        }
        private static void Fill(BaseLocker locker, MapGeneration.Distributors.LockerChamber chamber, ItemType? kind)
        {
            var number = locker != null ? Array.IndexOf(locker.Chambers, chamber) : -1;
            if (number < 0 || !(Map.To(locker) is P.Locker known)) return;
            Act.Do(Act.FillChamber, w => { w.UInt(known.Id); w.UInt((uint)number); w.Bool(kind != null); if (kind != null) w.Byte((byte)(sbyte)kind); });
        }

        [On(typeof(RoomLightController))]
        internal static class LightPatches
        {
            [Replace] static void ServerFlickerLights(RoomLightController self, float dur) { if (Map.To(self) is uint light) Act.Do(Act.Flicker, w => { w.UInt(light); w.Float(dur); }); }
        }
        [On(typeof(TeslaGate))]
        internal static class TeslaPatches
        {
            [Replace] static void ServerSideCode(TeslaGate self) => Map.To(self)?.Trigger();
        }
        [On(typeof(BreakableGlass))]
        internal static class GlassPatches
        {
            [Replace] static bool Damage(BreakableGlass self, float damage, DamageHandlerBase handler, Vector3 _) =>
                Map.To(self) is P.Window window && Act.DoBool(Act.DamageWindow, w => { w.UInt(window.Id); w.Float(damage); Damages.Write(w, handler); });
        }
        [On(typeof(PlayerRoles.PlayableScps.Scp106.Scp106PocketExitFinder))]
        internal static class WayOutPatches
        {
            [Replace] static unsafe Vector3 GetBestExitPosition(PlayerRoles.FirstPersonControl.IFpcRole role)
            {
                if (!(role is PlayerRoles.PlayerRoleBase own) || !own.TryGetOwner(out var hub) || !(Of.To(hub) is P.Player player)) throw new InvalidOperationException("Scp106PocketExitFinder.GetBestExitPosition provided with non-compatible role!");
                var answer = Act.Do(Act.WayOut, w => w.UInt(player.Id));
                if (answer.Length < 12) return hub.transform.position;
                fixed (byte* data = answer) return new P.Reader(data, answer.Length).Vector3();
            }
        }
        [On(typeof(PlayerRoles.PlayableScps.Scp079.Scp079Recontainer))]
        internal static class RecontainerPatches { [Replace] static void Recontain(PlayerRoles.PlayableScps.Scp079.Scp079Recontainer self, bool delay) => Act.Do(Act.Recontain, w => w.Bool(delay)); }
        [On(typeof(PocketDimensionTeleport))]
        internal static class ExitPatches
        {
            [Replace] static void TryExit(PocketDimensionTeleport instance, ReferenceHub hub) => Leave(hub, true);
            [Replace] static void TryKill(PocketDimensionTeleport instance, ReferenceHub hub) => Leave(hub, false);
            [Replace] static void Exit(PocketDimensionTeleport instance, ReferenceHub hub) => Leave(hub, true);
            [Replace] static void Kill(PocketDimensionTeleport instance, ReferenceHub hub) => Leave(hub, false);
            [Replace] static void SetType(PocketDimensionTeleport self, PocketDimensionTeleport.PDTeleportType t) { self._type = t; Shared.Compare(self); }
            private static void Leave(ReferenceHub hub, bool alive) { if (Id(hub) is uint player) Act.Do(Act.LeavePocket, w => { w.UInt(player); w.Bool(alive); }); }
        }

        [On(typeof(AlphaWarheadController))]
        internal static class WarheadPatches
        {
            // The server gets it ready itself.
            [Replace] static void InstantPrepare(AlphaWarheadController self) { Shared.Tell(Shared.OfWarhead, 0, 2, 0); Shared.Tell(Shared.OfWarhead, 0, 1, 0); }
            [Replace] static void StartDetonation(AlphaWarheadController self, bool isAutomatic, bool suppressSubtitles, ReferenceHub trigger)
            {
                Shared.Compare(self);
                Act.Do(Act.StartWarhead, w => { w.Bool(isAutomatic); w.Bool(suppressSubtitles); Maybe(w, Id(trigger)); });
            }
            [Replace] static void CancelDetonation(AlphaWarheadController self, ReferenceHub disabler) => Act.Do(Act.StopWarhead, w => Maybe(w, Id(disabler)));
            [Replace] static void ForceTime(AlphaWarheadController self, float remaining) => Act.Do(Act.ForceWarhead, w => w.Float(remaining));
            [Replace] static void Detonate(AlphaWarheadController self) => P.Warhead.Detonate();
        }
        [On(typeof(AlphaWarheadNukesitePanel))]
        internal static class LeverPatches { [Before] static bool ServerInteract(AlphaWarheadNukesitePanel self, ReferenceHub ply, byte colliderId) => Use(self, ply, colliderId); }
        [On(typeof(AlphaWarheadActivationPanel))]
        internal static class ButtonPatches { [Before] static bool ServerInteract(AlphaWarheadActivationPanel self, ReferenceHub ply, byte colliderId) => Use(self, ply, colliderId); }

        [On(typeof(RoundSummary))]
        internal static class SummaryPatches { [Replace] static void ForceEnd(RoundSummary self) { Shared.Compare(Shared.Round); P.Round.End(); } }
        [On(typeof(CharacterClassManager))]
        internal static class StartPatches
        {
            [Replace] static bool ForceRoundStart()
            {
                if (P.Round.IsStarted) return false;
                Shared.Compare(Shared.Round);
                P.Round.Start();
                return true;
            }
        }
        [On(typeof(RoundRestart))]
        internal static class RestartPatches
        {
#if V14
            [Replace] static void InitiateRoundRestart()
#else
            [Replace] static void ServerRestartRound(bool noShutdownMessage)
#endif
            {
#if V14
                // Whether the players stay connected this time.
                Shared.Compare(Shared.Round);
#endif
                switch (ServerStatic.StopNextRound)
                {
                    case ServerStatic.NextRoundAction.Restart: P.Server.Restart(true); break;
                    case ServerStatic.NextRoundAction.Shutdown: P.Server.Shutdown(); break;
                    default: P.Round.Restart(); break;
                }
            }
        }
        [On(typeof(Shutdown))]
        internal static class ShutdownPatches { [Replace] static void Quit(bool quit, bool suppressShutdownBroadcast) => P.Server.Shutdown(); }

        [On(typeof(Scp914Controller))]
        internal static class MachinePatches
        {
            [Before] static bool ServerInteract(Scp914Controller self, ReferenceHub ply, byte colliderId)
            {
                if (Id(ply) != null) return Use(self, ply, colliderId);
                // Nobody in person.
                if (colliderId == (byte)Scp914InteractCode.Activate) P.Scp914.Activate();
                else P.Scp914.Knob = (P.KnobSetting)(((int)P.Scp914.Knob + 1) % 5);
                return false;
            }
            [Replace] static void Upgrade(Scp914Controller self) => P.Scp914.Activate();
        }
        [On(typeof(DecontaminationController))]
        internal static class GasPatches
        {
            [Replace] static void set_DecontaminationOverride(DecontaminationController self, DecontaminationStatus value) => Shared.Tell(Shared.Gas, 0, 0, (double)value);
#if V14
            [Replace] static float get_TimeOffset(DecontaminationController self) => (float)Shared.Ask(Shared.Gas, 0, 1);
            [Replace] static void set_TimeOffset(DecontaminationController self, float value) => Shared.Tell(Shared.Gas, 0, 1, value);
#endif
        }
        [On(typeof(InventorySystem.Items.Firearms.Attachments.WorkstationController))]
        internal static class StationPatches
        {
            [Before] static bool ServerInteract(InventorySystem.Items.Firearms.Attachments.WorkstationController self, ReferenceHub ply, byte colliderId) => Use(self, ply, colliderId);
        }

        /// <summary>What plugins write into bodies that lie around already.</summary>
        internal static class Corpses
        {
            /// <summary>The bodies the server knows to be eaten.</summary>
            private static readonly HashSet<BasicRagdoll> eaten = new HashSet<BasicRagdoll>(ReferenceComparer.Instance);
            private static readonly List<BasicRagdoll> changed = new List<BasicRagdoll>();
            public static void Eaten(BasicRagdoll body)
            {
                if (body == null) return;
                Look();
                ZombieConsumeAbility.ConsumedRagdolls.Add(body);
                eaten.Add(body);
            }
            /// <summary>Plugins put bodies into the list of those that were eaten, or take them out.</summary>
            public static void Look()
            {
                var theirs = ZombieConsumeAbility.ConsumedRagdolls;
                if (theirs.Count == eaten.Count) return;
                foreach (var body in theirs) if (!eaten.Contains(body)) changed.Add(body);
                foreach (var body in eaten) if (!theirs.Contains(body)) changed.Add(body);
                foreach (var body in changed)
                {
                    var now = theirs.Contains(body);
                    if (now) eaten.Add(body); else eaten.Remove(body);
                    if (body != null && body.netId != 0) Act.Do(Act.Eaten, w => { w.UInt(body.netId); w.Bool(now); });
                }
                changed.Clear();
            }
            public static void Tell(BasicRagdoll body)
            {
                var info = body.Info;
                var from = info.StartRelativePosition;
                Act.Do(Act.BodyInfo, w =>
                {
                    w.UInt(body.netId);
                    w.Byte((byte)(sbyte)info.RoleType);
                    w.Text(info.Nickname ?? "");
                    w.Vector3(from.Position);
                    w.Quaternion(WaypointBase.GetWorldRotation(from.WaypointId, info.StartRelativeRotation));
                    w.Vector3(info.Scale);
                    Damages.Write(w, info.Handler ?? new CustomReasonDamageHandler(""));
                });
            }
        }
        [On(typeof(RagdollManager))]
        internal static class BodyPatches
        {
            [Replace] static BasicRagdoll ServerCreateRagdoll(RoleTypeId role, Vector3 position, Quaternion rotation, DamageHandlerBase handler, string nickname, Vector3? scale, ushort? serial, ReferenceHub owner)
            {
                var id = (uint)P.Server.NextNetId;
                var size = scale ?? Vector3.one;
                Act.Do(Act.Body, w =>
                {
                    w.UInt(id);
                    Maybe(w, Id(owner));
                    w.Byte((byte)(sbyte)role);
                    w.Text(nickname ?? "");
                    w.Vector3(position);
                    w.Quaternion(rotation);
                    w.Vector3(size);
                    Damages.Write(w, handler);
                });
                if (Copies.Find(id) is NetworkIdentity made) return made.GetComponent<BasicRagdoll>();
                if (Copies.Calm || !PlayerRoleLoader.TryGetRoleTemplate<PlayerRoleBase>(role, out var template) || !(template is IRagdollRole body) || body.Ragdoll == null) return null;
                // It lies there as soon as the game is done with what it does. The plugin can have it now.
                var soon = UnityEngine.Object.Instantiate(body.Ragdoll, position, rotation);
                soon.Info = new RagdollData(owner, handler, role, new RelativePosition(position), rotation, size, nickname ?? "", NetworkTime.time, serial);
                Copies.Promise(id, soon.netIdentity);
                return soon;
            }
            [Replace] static BasicRagdoll ServerSpawnRagdoll(ReferenceHub owner, DamageHandlerBase handler)
            {
                if (owner == null) return null;
                var name = owner.nicknameSync.DisplayName;
                return ServerCreateRagdoll(owner.GetRoleId(), owner.transform.position, owner.transform.rotation, handler, name, null, null, owner);
            }
        }
        [On(typeof(Hazards.TemporaryHazard))]
        internal static class HazardPatches { [Replace] static void ServerDestroy(Hazards.TemporaryHazard self) => NetworkServer.Destroy(self.gameObject); }
        [On(typeof(Hazards.TantrumEnvironmentalHazard))]
        internal static class TantrumPatches { [Replace] static void ServerDestroy(Hazards.TantrumEnvironmentalHazard self) => NetworkServer.Destroy(self.gameObject); }

        // Reinforcements.
        private static P.WaveKind? Kind(SpawnableWaveBase wave)
        {
            if (OwnWaves.Is(wave)) return null;
            var number = WaveManager.Waves.IndexOf(wave);
            return number >= 0 ? (P.WaveKind)number : (P.WaveKind?)null;
        }
        [On(typeof(WaveManager))]
        internal static class WavePatches
        {
            [Replace] static void InitiateRespawn(SpawnableWaveBase wave) { if (Kind(wave) is P.WaveKind kind) P.Respawn.Arrive(kind); else OwnWaves.Choose(wave); }
            [Replace] static void Spawn(SpawnableWaveBase wave) { if (Kind(wave) is P.WaveKind kind) P.Respawn.Spawn(kind); else OwnWaves.Spawn(wave); }
        }
        [On(typeof(WaveUpdateMessage))]
        internal static class UpdatePatches
        {
            /// <summary>The server tells the players itself when it changes something. Only the show is left to plugins.</summary>
            [Before] static bool ServerSendUpdate(SpawnableWaveBase wave, UpdateMessageFlags flags)
            {
                if (Kind(wave) is P.WaveKind kind) Shared.Compare(Shared.Wave, (uint)kind);
                // No client knows the waves of plugins.
                else return false;
                return (flags & UpdateMessageFlags.Trigger) != 0;
            }
        }
        [On(typeof(FactionInfluenceManager))]
        internal static class InfluencePatches
        {
            /// <summary>Only two of them get reinforcements from the server. Plugins can make some for the others.</summary>
            private static bool Usual(Faction faction) => faction == Faction.FoundationStaff || faction == Faction.FoundationEnemy;
            [Replace] static float Get(Faction faction) => Usual(faction) ? P.Respawn.GetInfluence(Of.To(faction)) : OwnWaves.Influence(faction);
            [Replace] static void Set(Faction faction, float influence) { if (Usual(faction)) P.Respawn.SetInfluence(Of.To(faction), influence); else OwnWaves.Influence(faction, influence); }
            [Replace] static void Add(Faction faction, float influence) => Set(faction, Get(faction) + influence);
            [Replace] static void Remove(Faction faction, float influence) => Set(faction, Get(faction) - influence);
        }

        // C.A.S.S.I.E.
        [On(typeof(Cassie.CassieScpTerminationAnnouncement))]
        internal static class TerminationPatches
        {
            [Replace] static void AnnounceScpTermination(ReferenceHub scp, DamageHandlerBase hit) { if (Id(scp) is uint player) Act.Do(Act.Termination, w => { w.UInt(player); Damages.Write(w, hit); }); }
        }
        [On(typeof(Cassie.CassieTtsAnnouncer))]
        internal static class VoicePatches
        {
            private static Cassie.CassieLineDatabase lines;
            /// <summary>All the words there are. The server has its own list, so this one is only read if a plugin asks for it.</summary>
            [Replace] static bool TryGetDatabase(out Cassie.CassieLineDatabase database)
            {
                if (lines == null) lines = Engine.Assets.With(typeof(Cassie.CassieTtsAnnouncer), "level2", "level1", "level0")?.GetComponent<Cassie.CassieTtsAnnouncer>()._clipDatabase;
                database = lines;
                return lines != null;
            }
        }
        [On(typeof(LabApi.Features.Wrappers.Announcer))]
        internal static class AnnouncerPatches
        {
            [Replace] static bool IsValid(string word) => P.Cassie.Knows(word ?? "");
            [Replace] static double CalculateDuration(string message, Cassie.CassiePlaybackModifiers playbackModifiers) => P.Cassie.GetDuration(message ?? "");
            [Replace] static bool get_IsSpeaking() => P.Cassie.IsSpeaking;
        }

        [On(typeof(LabApi.Features.Wrappers.Server))]
        internal static class ServerPatches
        {
            [Replace] static string get_IpAddress() => P.Server.IpAddress;
        }

        // The intercom.
        [On(typeof(PlayerRoles.Voice.IntercomDisplay))]
        internal static class DisplayPatches
        {
            [Before] static bool TrySetDisplay(string str)
            {
                P.Intercom.SetText(string.IsNullOrEmpty(str) ? null : str);
                return true;
            }
        }
    }
}
