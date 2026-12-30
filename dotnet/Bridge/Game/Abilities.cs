// What the abilities of SCPs are doing. The server tells the clients in messages, and the copies read the same ones.
//
// The clients also play sounds and draw something when they get one, which nobody would hear or see here. So this only takes over
// what a message says, in the order in which the game writes it.
using System;
using System.Collections.Generic;
using System.Reflection;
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
                    try { read(all[index - 1], new NetworkReader(new ArraySegment<byte>(state))); Remember(all[index - 1]); }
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

        // Plugins start cooldowns and change what an ability is doing in its fields. Nobody tells when they do, so they are compared with what the server said last.
        private sealed class Plan
        {
            public (string Name, FieldInfo Field)[] Cooldowns;
            public (string Name, Func<SubroutineBase, double> Get)[] States;
        }
        private static readonly Dictionary<Type, Plan> plans = new Dictionary<Type, Plan>();
        private static readonly Dictionary<Type, (string, Func<SubroutineBase, double>)[]> states = new Dictionary<Type, (string, Func<SubroutineBase, double>)[]>
        {
            [typeof(Scp049SenseAbility)] = new (string, Func<SubroutineBase, double>)[] { ("Target", a => a is Scp049SenseAbility s && s.HasTarget && s.Target != null ? s.Target.netId : 0) },
            [typeof(Scp079LockdownRoomAbility)] = new (string, Func<SubroutineBase, double>)[] { ("_nextUseTime", a => ((Scp079LockdownRoomAbility)a)._nextUseTime) },
            [typeof(Scp079TeslaAbility)] = new (string, Func<SubroutineBase, double>)[] { ("_nextUseTime", a => ((Scp079TeslaAbility)a)._nextUseTime) },
            [typeof(Scp079LostSignalHandler)] = new (string, Func<SubroutineBase, double>)[] { ("_recoveryTime", a => ((Scp079LostSignalHandler)a)._recoveryTime) },
            [typeof(Scp096StateController)] = new (string, Func<SubroutineBase, double>)[] { ("RageState", a => (double)((Scp096StateController)a)._rageState), ("AbilityState", a => (double)((Scp096StateController)a)._abilityState) },
            [typeof(Scp106StalkAbility)] = new (string, Func<SubroutineBase, double>)[] { ("StalkActive", a => ((Scp106StalkAbility)a).StalkActive ? 1 : 0) },
            [typeof(Scp173BlinkTimer)] = new (string, Func<SubroutineBase, double>)[] { ("_initialStopTime", a => ((Scp173BlinkTimer)a)._initialStopTime), ("_endSustainTime", a => ((Scp173BlinkTimer)a)._endSustainTime), ("_totalCooldown", a => ((Scp173BlinkTimer)a)._totalCooldown) },
            [typeof(Scp173BreakneckSpeedsAbility)] = new (string, Func<SubroutineBase, double>)[] { ("IsActive", a => ((Scp173BreakneckSpeedsAbility)a).IsActive ? 1 : 0) },
        };
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SubroutineBase, double[]> said = new System.Runtime.CompilerServices.ConditionalWeakTable<SubroutineBase, double[]>();
        private static Plan Of(Type type)
        {
            if (plans.TryGetValue(type, out var plan)) return plan;
            if (!readers.ContainsKey(type)) return plans[type] = null;
            var fields = new List<(string, FieldInfo)>();
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (typeof(AbilityCooldown).IsAssignableFrom(field.FieldType)) fields.Add((field.Name[0] == '<' ? field.Name.Substring(1, field.Name.IndexOf('>') - 1) : field.Name, field));
            states.TryGetValue(type, out var own);
            return plans[type] = fields.Count == 0 && own == null ? null : new Plan { Cooldowns = fields.ToArray(), States = own ?? new (string, Func<SubroutineBase, double>)[0] };
        }
        private static double[] Read(Plan plan, SubroutineBase ability, double[] into)
        {
            var at = 0;
            foreach (var (_, field) in plan.Cooldowns)
            {
                var cooldown = field.GetValue(ability) as AbilityCooldown;
                into[at++] = cooldown?.NextUse ?? 0;
                into[at++] = cooldown?.InitialTime ?? 0;
            }
            foreach (var (_, get) in plan.States) into[at++] = get(ability);
            return into;
        }
        private static void Remember(SubroutineBase ability)
        {
            if (!(Of(ability.GetType()) is Plan plan)) return;
            if (said.TryGetValue(ability, out var values)) Read(plan, ability, values);
            else said.Add(ability, Read(plan, ability, new double[plan.Cooldowns.Length * 2 + plan.States.Length]));
        }
        /// <summary>A role begins with abilities nobody used yet.</summary>
        public static void Begin(PlayerRoleBase role)
        {
            if (role is ISubroutinedRole with) foreach (var ability in with.SubroutineModule.AllSubroutines) if (ability != null) Remember(ability);
        }
        private static readonly double[] now = new double[16];
        private static readonly List<(uint Player, string Ability, string Field, double Value, double Start)> wrote = new List<(uint, string, string, double, double)>();
        /// <summary>Tells the server what plugins wrote into abilities since the last time.</summary>
        public static void Look()
        {
            foreach (var hub in Players.Hubs.Values)
            {
                if (hub == null || !(hub.roleManager._curRole is ISubroutinedRole with)) continue;
                foreach (var ability in with.SubroutineModule.AllSubroutines)
                {
                    if (ability == null || !(Of(ability.GetType()) is Plan plan) || !said.TryGetValue(ability, out var last)) continue;
                    Read(plan, ability, now);
                    var (count, name) = (plan.Cooldowns.Length * 2, ability.GetType().Name);
                    for (var i = 0; i < count; i += 2)
                    {
                        if (now[i] == last[i] && now[i + 1] == last[i + 1]) continue;
                        (last[i], last[i + 1]) = (now[i], now[i + 1]);
                        wrote.Add((hub.netId, name, plan.Cooldowns[i / 2].Name, now[i], now[i + 1]));
                    }
                    for (var i = 0; i < plan.States.Length; i++)
                        if (now[count + i] != last[count + i]) wrote.Add((hub.netId, name, plan.States[i].Name, last[count + i] = now[count + i], 0));
                }
            }
            if (wrote.Count == 0) return;
            // The server can show new states here while it is told.
            var all = wrote.ToArray();
            wrote.Clear();
            foreach (var (player, ability, field, value, start) in all)
                Acts.Act.Do(Acts.Act.SetAbility, w => { w.UInt(player); w.Text(ability); w.Text(field); w.Double(value); w.Double(start); });
        }

        private static readonly List<Scp079Camera> turning = new List<Scp079Camera>();
        /// <summary>The cameras SCP-079 looks through turn to where they should be, which only takes as long as in the game if somebody does it in every frame.</summary>
        public static void Frame()
        {
            foreach (var computer in Scp079Role.ActiveInstances)
                if (computer != null && computer.SubroutineModule.TryGetSubroutine<Scp079CurrentCameraSync>(out var looks) && looks.TryGetCurrentCamera(out var camera) && camera != null && !turning.Contains(camera)) turning.Add(camera);
            for (var i = turning.Count - 1; i >= 0; i--)
            {
                var camera = turning[i];
                if (camera == null) { turning.RemoveAt(i); continue; }
                using (Handlers.Hush())
                {
                    camera.IsActive = true;
                    camera.Update();
                }
                if (!camera.IsActive) turning.RemoveAt(i);
            }
        }

        static Abilities()
        {
            On<Scp079CameraRotationSync>((a, r) => { if (Map.Camera(r.ReadUShort()) is Scp079Camera camera) camera.ApplyAxes(r); });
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
                var before = Scp096TargetsTracker.OnTargetRemoved != null ? new List<ReferenceHub>(a.Targets) : null;
                a.Targets.Clear();
                while (r.Remaining > 0) if (r.TryReadReferenceHub(out var target)) a.Targets.Add(target);
                if (before != null) foreach (var gone in before) if (gone != null && !a.Targets.Contains(gone)) Handlers.ToPlugins(Scp096TargetsTracker.OnTargetRemoved, a.Owner, gone);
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
#if !V14
                var left = r.ReadUShort();
                a._autoDisableTime = left == 0 ? 0 : a.Elapsed + left / 1000f;
#endif
            });
            On<Scp173ObserversTracker>((a, r) =>
            {
                a._curObservers = r.ReadByte();
                // Nobody says so if one of them is not there any more.
                if (a.Observers.Count > a._curObservers) a.Observers.RemoveWhere(hub => hub == null || !PlayerRoles.PlayerRolesUtils.IsAlive(hub));
            });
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
