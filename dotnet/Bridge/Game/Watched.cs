// Events that single objects of the game have, like a door or the health of a player. In the original most of them are raised by code
// that looks every frame whether something changed. Here that is done only for the objects a plugin waits for.
using System;
using System.Collections.Generic;
using Interactables.Interobjects;
using Interactables.Interobjects.DoorUtils;
using InventorySystem.Items.Pickups;
using MapGeneration.Distributors;
using PlayerStatsSystem;
using VeloxSL.Bridge.Game;

// What nobody raises: the server does this without the objects, or it does not happen here at all.
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|InventorySystem.Items.MicroHID.MicroHIDPickup", "add_OnSelfDestroyed")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|InventorySystem.Items.Firearms.Modules.HitscanHitregModuleBase", "add_ServerOnFired")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|InventorySystem.Items.Firearms.Modules.AttachmentDependentHitreg", "add_ServerOnFired")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|InventorySystem.Items.Firearms.Modules.EventManagerModule", "add_OnEventRelayed")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|InventorySystem.Items.Firearms.Modules.RevolverClipReloaderModule", "add_OnAmmoInserted add_OnWithheld")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|InventorySystem.Items.Firearms.Modules.Misc.SubsequentShotsCounter", "add_OnShotRecorded add_OnReset")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|InventorySystem.Searching.SearchCoordinator", "add_OnCompleted")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|InventorySystem.Searching.SearchSessionPipe", "add_RequestUpdated add_SessionAborted")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|PitKiller", "add_OnEffectApplied")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|PlayerRoles.FirstPersonControl.FpcMotor", "add_OnBeforeMove")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|PlayerRoles.Voice.VoiceModuleBase", "add_OnSamplesReceived")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Subroutines.ScpAttackAbilityBase`1", "add_OnAttacked add_OnTriggered")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp049.RagdollAbilityBase`1", "add_OnErrorReceived add_OnStop add_OnStart")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp049.Scp049AttackAbility", "add_OnServerHit")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp049.Scp049SenseAbility", "add_OnFailed add_OnSuccess")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp079.Scp079ScannerTracker", "add_OnDetected")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp079.Cameras.Scp079Camera", "add_OnCameraStateChanged")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp096.Scp096AttackAbility", "add_OnHitReceived add_OnAttackTriggered")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp096.Scp096HitHandler", "add_OnPlayerHit add_OnWindowHit add_OnDoorHit")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp096.Scp096TargetsTracker", "add_OnTargetAttacked")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp173.Scp173ObserversTracker", "add_OnObserversChanged")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp1507.Scp1507AttackAbility", "add_ServerOnDoorAttacked add_ServerOnMissed")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp3114.Scp3114Slap", "add_ServerOnHit add_ServerOnKill")]
[assembly: VeloxSL.Bridge.Deaf("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp3114.Scp3114Strangle", "add_ServerOnKill add_ServerOnBegin")]

namespace VeloxSL.Bridge.Game
{
    internal static class Watched
    {
        private abstract class One
        {
            /// <summary>Raises the event if there is a reason. False once nobody waits for it anymore.</summary>
            public abstract bool Look();
        }
        private sealed class One<T, V> : One where T : class
        {
            public T Of;
            public string Event;
            public V Last;
            public Func<T, V> Now;
            public Func<T, Delegate> Handlers;
            public Action<T, V, V> Tell;
            public override bool Look()
            {
                if (Of is UnityEngine.Object there && there == null) return false;
                var (before, now) = (Last, Now(Of));
                if (EqualityComparer<V>.Default.Equals(before, now)) return true;
                Last = now;
                if (!Game.Handlers.HasPlugins(Handlers(Of))) return false;
                Tell(Of, before, now);
                return true;
            }
        }
        private static readonly List<One> all = new List<One>();
        /// <summary>A plugin begins to wait for something that shows in a value.</summary>
        private static void For<T, V>(T of, string name, Delegate handler, Func<T, V> value, Func<T, Delegate> handlers, Action<T, V, V> tell) where T : class
        {
            if (!Handlers.HasPlugins(handler)) return;
            foreach (var one in all) if (one is One<T, V> known && ReferenceEquals(known.Of, of) && known.Event == name) return;
            all.Add(new One<T, V> { Of = of, Event = name, Last = value(of), Now = value, Handlers = handlers, Tell = tell });
        }
        /// <summary>Once per frame.</summary>
        public static void Look()
        {
            // Plugins may begin and stop to wait while they hear of something.
            for (var i = all.Count - 1; i >= 0; i--)
            {
                var one = all[i];
                if (!one.Look()) all.Remove(one);
            }
        }

        /// <summary>Whether a plugin waits for the damage or the death of a single player.</summary>
        public static bool Hurt, Died;

        [On(typeof(DoorVariant))]
        private static class Doors
        {
            [Before] static void add_OnStateChanged(DoorVariant self, Action value) => For(self, "state", value, d => d.TargetState, d => d.OnStateChanged, (d, a, b) => Handlers.ToPlugins(d.OnStateChanged));
            [Before] static void add_OnLockChanged(DoorVariant self, Action value) => For(self, "lock", value, d => d.ActiveLocks, d => d.OnLockChanged, (d, a, b) => Handlers.ToPlugins(d.OnLockChanged));
        }
        [On(typeof(BreakableDoor))]
        private static class Breakable
        {
#if V14
            [Before] static void add_OnDestroyedChanged(BreakableDoor self, Action value) => For(self, "broken", value, d => d.IsDestroyed, d => d.OnDestroyedChanged, (d, a, b) => Handlers.ToPlugins(d.OnDestroyedChanged));
#else
            [Before] static void add_OnDestroyedChanged(BreakableDoor self, Action<bool> value) => For(self, "broken", value, d => d.IsDestroyed, d => d.OnDestroyedChanged, (d, a, b) => Handlers.ToPlugins(d.OnDestroyedChanged, b));
#endif
        }
        [On(typeof(CheckpointDoor))]
        private static class Checkpoints
        {
#if V14
            [Before] static void add_OnDestroyedChanged(CheckpointDoor self, Action value) => For(self, "broken", value, d => d.IsDestroyed, d => d.OnDestroyedChanged, (d, a, b) => Handlers.ToPlugins(d.OnDestroyedChanged));
#else
            [Before] static void add_OnDestroyedChanged(CheckpointDoor self, Action<bool> value) => For(self, "broken", value, d => d.IsDestroyed, d => d.OnDestroyedChanged, (d, a, b) => Handlers.ToPlugins(d.OnDestroyedChanged, b));
#endif
            [Before] static void add_OnSequenceChanged(CheckpointDoor self, Action value) => For(self, "sequence", value, d => d.CurSequence, d => d.OnSequenceChanged, (d, a, b) => Handlers.ToPlugins(d.OnSequenceChanged));
        }
        [On(typeof(ElevatorChamber))]
        private static class Lifts
        {
            [Before] static void add_OnSequenceChanged(ElevatorChamber self, Action value) => For(self, "sequence", value, l => l.CurSequence, l => l.OnSequenceChanged, (l, a, b) => Handlers.ToPlugins(l.OnSequenceChanged));
        }
        [On(typeof(RoomLightController))]
        private static class Lights
        {
            [Before] static void add_OnLightsSet(RoomLightController self, Action<bool> value) => For(self, "on", value, l => l.LightsEnabled, l => l.OnLightsSet, (l, a, b) => Handlers.ToPlugins(l.OnLightsSet, b));
        }
        [On(typeof(LockerChamber))]
        private static class Chambers
        {
            [Before] static void add_OnDoorStatusSet(LockerChamber self, Action value) => For(self, "open", value, c => c.IsOpen, c => c.OnDoorStatusSet, (c, a, b) => Handlers.ToPlugins(c.OnDoorStatusSet));
        }
        [On(typeof(CollisionDetectionPickup))]
        internal static class HitPatches
        {
            [Before] static void add_OnCollided(CollisionDetectionPickup self, Action<UnityEngine.Collision> value) { if (Handlers.HasPlugins(value)) Engine.Contacts.Watch(self); }
        }
        [On(typeof(ItemPickupBase))]
        private static class Pickups
        {
            [Before] static void add_OnInfoChanged(ItemPickupBase self, Action value) => For(self, "info", value, p => p.Info, p => p.OnInfoChanged, (p, a, b) => Handlers.ToPlugins(p.OnInfoChanged));
            [Before] static void add_OnInfoChangedPrevNew(ItemPickupBase self, Action<PickupSyncInfo, PickupSyncInfo> value) => For(self, "both", value, p => p.Info, p => p.OnInfoChangedPrevNew, (p, a, b) => Handlers.ToPlugins(p.OnInfoChangedPrevNew, a, b));
        }
        [On(typeof(SyncedStatBase))]
        private static class Stats
        {
            [Before] static void add_OnStatChange(SyncedStatBase self, SyncedStatBase.StatChange value) => For(self, "value", value, s => s.CurValue, s => s.OnStatChange, (s, a, b) => { if (b != s.MaxValue) Handlers.ToPlugins(s.OnStatChange, a, b); });
        }
        [On(typeof(PlayerStats))]
        private static class People
        {
            [Before] static void add_OnThisPlayerDamaged(PlayerStats self, Action<DamageHandlerBase> value) { if (Handlers.HasPlugins(value)) Hurt = Events.Table.Dirty = true; }
            [Before] static void add_OnThisPlayerDied(PlayerStats self, Action<DamageHandlerBase> value) { if (Handlers.HasPlugins(value)) Died = Events.Table.Dirty = true; }
        }
    }
}
