// What the abilities of SCPs are doing. The server tells the clients in messages, and the copies read the same ones.
//
// The clients also play sounds and draw something when they get one, which nobody would hear or see here. So this only takes over
// what a message says, in the order in which the game writes it.
using System;
using System.Collections.Generic;
using Interactables.Interobjects;
using Interactables.Interobjects.DoorUtils;
using Mirror;
using PlayerRoles;
using PlayerRoles.PlayableScps.Scp049;
using PlayerRoles.PlayableScps.Scp049.Zombies;
using PlayerRoles.PlayableScps.Scp079;
using PlayerRoles.PlayableScps.Scp079.Cameras;
using PlayerRoles.PlayableScps.Scp096;
using PlayerRoles.PlayableScps.Scp106;
using PlayerRoles.PlayableScps.Scp1507;
using PlayerRoles.PlayableScps.Scp173;
using PlayerRoles.PlayableScps.Scp3114;
using PlayerRoles.PlayableScps.Scp939;
using PlayerRoles.PlayableScps.Scp939.Mimicry;
#if !V14
using PlayerRoles.PlayableScps.Scp953;
#endif
using PlayerRoles.Ragdolls;
using PlayerRoles.Subroutines;
using RelativePositioning;
using Utils.Networking;

namespace VeloxSL.Bridge.Game
{
    internal static class Abilities
    {
        private static readonly Dictionary<Type, Action<SubroutineBase, NetworkReader>> readers = new Dictionary<Type, Action<SubroutineBase, NetworkReader>>();
        private static void On<T>(Action<T, NetworkReader> read) where T : SubroutineBase => readers[typeof(T)] = (ability, r) => read((T)ability, r);

        public static void News(ref Patina.Reader r, Queue<Action> todo)
        {
            for (var count = r.UInt(); count > 0; count--)
            {
                var player = r.UInt(); var index = r.Byte(); var role = (RoleTypeId)(sbyte)r.Byte(); var state = r.Bytes();
                todo.Enqueue(() =>
                {
                    // It can have another role by now.
                    if (!(Copies.Hub(player)?.roleManager.CurrentRole is PlayerRoleBase now) || now.RoleTypeId != role || !(now is ISubroutinedRole with)) return;
                    var all = with.SubroutineModule.AllSubroutines;
                    if (index == 0 || index > all.Length || all[index - 1] == null || !readers.TryGetValue(all[index - 1].GetType(), out var read)) return;
                    try { read(all[index - 1], new NetworkReader(new ArraySegment<byte>(state))); }
                    catch (Exception e) { Copies.Once("ability " + all[index - 1].GetType().Name, "The state of the ability " + all[index - 1].GetType().Name + " could not be read: " + e); }
                });
            }
        }

        private static void Body<T>(RagdollAbilityBase<T> ability, NetworkReader r) where T : PlayerRoles.PlayableScps.FpcStandardScp, ISubroutinedRole
        {
            ability.CurRagdoll = r.ReadNetworkBehaviour<BasicRagdoll>();
            ability._completionTime = r.ReadDouble();
            r.ReadByte();
            if (ability.IsInProgress) ability._process.Trigger(ability._completionTime - NetworkTime.time);
            else ability._process.Clear();
        }

        static Abilities()
        {
            On<Scp049AttackAbility>((a, r) => a.Cooldown.ReadCooldown(r));
            On<Scp049CallAbility>((a, r) => { a.Cooldown.ReadCooldown(r); a.Duration.ReadCooldown(r); });
            On<Scp049SenseAbility>((a, r) =>
            {
                a.Target = r.ReadReferenceHub();
                a.HasTarget = a.Target != null;
                a.Cooldown.ReadCooldown(r);
                a.Duration.ReadCooldown(r);
            });
            On<Scp049ResurrectAbility>(Body);
            On<ZombieConsumeAbility>(Body);
            On<ZombieBloodlustAbility>((a, r) => a.LookingAtTarget = r.ReadBool());

            On<Scp079LostSignalHandler>((a, r) => a._recoveryTime = r.ReadDouble());
            On<Scp079SpeakerAbility>((a, r) => a._syncUsing = r.ReadBool());
            On<Scp079LockdownRoomAbility>((a, r) => a._nextUseTime = r.ReadDouble());
            On<Scp079TeslaAbility>((a, r) => a._nextUseTime = r.ReadDouble());
            On<Scp079DoorLockChanger>((a, r) => { a._cooldown.ReadCooldown(r); a.LockedDoor = r.ReadNetworkBehaviour<DoorVariant>(); });
            On<Scp079BlackoutRoomAbility>((a, r) =>
            {
                a._successfulController = r.ReadNetworkBehaviour<RoomLightController>();
                var count = r.ReadByte();
                a._blackoutCooldowns.Clear();
                for (; count > 0; count--) { var light = r.ReadUInt(); a._blackoutCooldowns[light] = r.ReadDouble(); }
            });
            On<Scp079CurrentCameraSync>((a, r) =>
            {
                a.CurClientSwitchState = (Scp079CurrentCameraSync.ClientSwitchState)r.ReadByte();
                var camera = Map.Camera(r.ReadUShort());
                if (camera == null || a.CurClientSwitchState == Scp079CurrentCameraSync.ClientSwitchState.SwitchingRoom) return;
                if (a.CurClientSwitchState == Scp079CurrentCameraSync.ClientSwitchState.SwitchingZone) a.CurClientTargetZone = camera.Room.Zone;
                else if (r.ReadByte() == 0) { a._lastCam = camera; a._camSet = true; }
            });

            On<Scp096StateController>((a, r) =>
            {
                var (rage, ability) = ((Scp096RageState)r.ReadByte(), (Scp096AbilityState)r.ReadByte());
                if (a._rageState != rage) { a._rageState = rage; a._rageChangeSw.Restart(); }
                if (a._abilityState != ability) { a._abilityState = ability; a._abilityChangeSw.Restart(); }
            });
            On<Scp096RageCycleAbility>((a, r) => a._activationTime.ReadCooldown(r));
            On<Scp096TargetsTracker>((a, r) =>
            {
                a.Targets.Clear();
                while (r.Remaining > 0) if (r.TryReadReferenceHub(out var target)) a.Targets.Add(target);
            });
            On<Scp096ChargeAbility>((a, r) => { a.Cooldown.ReadCooldown(r); a.Duration.ReadCooldown(r); });
            On<Scp096AttackAbility>((a, r) => a.LeftAttack = (r.ReadByte() & 64) != 0);
            On<Scp096PrygateAbility>((a, r) => a._syncDoor = r.ReadNetworkBehaviour<PryableDoor>());

            On<Scp106SinkholeController>((a, r) =>
            {
                var before = a.TargetSubmerged;
                a.TargetSubmerged = r.ReadBool();
                a.TargetTransitionDuration = r.ReadFloat();
#if !V14
                r.ReadByte();
#endif
                a._submergeCooldown.ReadCooldown(r);
                if (before != a.TargetSubmerged) a._toggleTime = a.CurTime;
            });
            On<Scp106StalkAbility>((a, r) => { var what = r.ReadByte(); if (what < 2) a.StalkActive = what == 0; });
            On<Scp106StalkVisibilityController>((a, r) =>
            {
                a.SyncDamage.Clear();
                for (var count = r.ReadByte(); count > 0; count--) { var player = r.ReadRecyclablePlayerId().Value; a.SyncDamage[player] = r.ReadByte(); }
            });
            On<Scp106HuntersAtlasAbility>((a, r) => a._syncSubmerged = r.ReadBool());

            On<Scp173BlinkTimer>((a, r) => { a._initialStopTime = r.ReadDouble(); a._endSustainTime = r.ReadDouble(); a._totalCooldown = r.ReadFloat(); });
            On<Scp173BreakneckSpeedsAbility>((a, r) =>
            {
                if (!r.ReadBool()) { a._duration.Reset(); a.Cooldown.ReadCooldown(r); return; }
                if (!a.IsActive) a._duration.Start();
                var left = r.ReadUShort();
#if V14
                a._disableTime = left == 0 ? 0 : a.Elapsed + left / 1000f;
#else
                a._autoDisableTime = left == 0 ? 0 : a.Elapsed + left / 1000f;
#endif
            });
            On<Scp173ObserversTracker>((a, r) => a._curObservers = r.ReadByte());
            On<Scp173TantrumAbility>((a, r) => a.Cooldown.ReadCooldown(r));

            On<Scp939AmnesticCloudAbility>((a, r) =>
            {
                a._targetState = r.ReadBool();
                if (a._targetState) return;
                a.Cooldown.ReadCooldown(r);
                var left = r.ReadFloat();
                if (left <= 0) a.Duration.Clear(); else a.Duration.Trigger(left);
            });
            On<Scp939FocusAbility>((a, r) =>
            {
                var state = r.ReadShort();
                a._targetState = state > 0;
                a._relativeWaypoint = r.ReadByte();
                a._relativeFreezeRot = (Math.Abs((int)state) - 1) / 64f;
            });
            On<Scp939LungeAbility>((a, r) => a._state = (Scp939LungeState)r.ReadByte());
            On<EnvironmentalMimicry>((a, r) => { a._syncOption = (byte)(r.ReadByte() % Math.Max(1, a.Sequences.Length)); a.Cooldown.ReadCooldown(r); });
            On<MimicPointController>((a, r) =>
            {
                a._syncMessage = (MimicPointController.RpcStateMsg)r.ReadByte();
                a._active = a._syncMessage == MimicPointController.RpcStateMsg.PlacedByUser;
                if (a._active) a._syncPos = r.ReadRelativePosition();
            });

            On<Scp3114Dance>((a, r) => { a.IsDancing = r.ReadBool(); a.DanceVariant = r.ReadByte() % Math.Max(1, a._danceVariants); a._lastRpcTime = NetworkTime.time; });
            On<Scp3114Disguise>((a, r) => { Body(a, r); a.Cooldown.ReadCooldown(r); });
            On<Scp3114Identity>((a, r) =>
            {
                a.RemainingDuration.ReadCooldown(r);
                a.CurIdentity.Ragdoll = r.ReadNetworkBehaviour<BasicRagdoll>();
                a.CurIdentity.UnitNameId = r.ReadByte();
                a.CurIdentity.Status = (Scp3114Identity.DisguiseStatus)r.ReadByte();
            });
            On<Scp3114Strangle>((a, r) =>
            {
                if (r.ReadByte() == 5) { a.StrangleTimer.ReadCooldown(r); return; }
                a.Cooldown.ReadCooldown(r);
                a.SyncTarget = r.Remaining > 0 && r.TryReadReferenceHub(out var target) && HitboxIdentity.IsEnemy(a.Owner, target) ? new Scp3114Strangle.StrangleTarget(target, r) : (Scp3114Strangle.StrangleTarget?)null;
            });

#if !V14
            On<Scp953BewitchAbility>((a, r) => { if (r.ReadByte() == 0) a.Cooldown.ReadCooldown(r); });
            On<Scp953EssenceController>((a, r) => a.IsLastScpStanding = r.ReadBool());
            On<Scp953FoxHuntAbility>((a, r) => { a.IsHunting.Read(r); a.Cooldown.ReadCooldown(r); });
            On<Scp953PolymorphicAbility>((a, r) => { r.ReadByte(); a._cooldown.ReadCooldown(r); });
            On<Scp953PounceAbility>((a, r) => { a._recoveryCooldown.ReadCooldown(r); if (r.Remaining < 2) return; a.IsKeyHeld = r.ReadBool(); a._state = (Scp953PounceState)r.ReadByte(); });
#endif

            On<Scp1507SwarmAbility>((a, r) => a._flockSize = r.ReadByte());
            On<Scp1507VocalizeAbility>((a, r) => a.Cooldown.ReadCooldown(r));
        }
    }
}
