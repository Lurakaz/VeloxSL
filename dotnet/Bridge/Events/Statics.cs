// Events the classes of the game have themselves. Plugins can listen to them, and most of the code that raises them in the original
// does not run here. They follow the server's events, as soon as a plugin waits for one.
using System;
using System.Collections.Generic;
using CustomPlayerEffects;
using Footprinting;
using InventorySystem;
using InventorySystem.Disarming;
using InventorySystem.Items.Coin;
using InventorySystem.Items.ThrowableProjectiles;
using InventorySystem.Items.Usables;
using MapGeneration.Distributors;
using PlayerRoles;
using PlayerRoles.PlayableScps.Scp096;
using PlayerRoles.PlayableScps.Scp106;
using PlayerRoles.RoleAssign;
using InventorySystem.Items.Firearms;
using InventorySystem.Items.Firearms.Modules;
using InventorySystem.Items.Firearms.Modules.Misc;
using InventorySystem.Items.Firearms.ShotEvents;
using Interactables.Interobjects;
using Interactables.Interobjects.DoorUtils;
using PlayerRoles.PlayableScps.Scp079;
using PlayerRoles.PlayableScps.Scp173;
using PlayerRoles.Ragdolls;
using Respawning;
using RoundRestarting;
using VeloxSL.Bridge.Game;
using P = Patina;

namespace VeloxSL.Bridge.Events
{
    internal static partial class Table
    {
        /// <summary>Raises an event of the game after one of the server.</summary>
        private static void Raise<E>(Func<Delegate> of, Func<E, object[]> what) where E : P.Event
        {
            Also<E>(of);
            ((Row<E>)rows[Index<E>()]).What += e =>
            {
                var handlers = of();
                if (handlers != null && Handlers.HasPlugins(handlers)) Handlers.ToPlugins(handlers, what(e));
            };
        }
        private static object[] With(params object[] what) => what;
        /// <summary>Does something about an event of the server before any plugin hears of it, also if none does.</summary>
        private static void First<E>(Action<E> what) where E : P.Event
        {
            Also<E>(() => true);
            var row = (Row<E>)rows[Index<E>()];
            row.What = what + row.What;
        }
        private static void Watch(ReferenceHub scp, ReferenceHub who, bool looks)
        {
            if (who == null || !(scp?.roleManager.CurrentRole is Scp173Role role) || !role.SubroutineModule.TryGetSubroutine<Scp173ObserversTracker>(out var tracker)) return;
            if (looks) tracker.Observers.Add(who); else tracker.Observers.Remove(who);
        }
        private static object[] Computer(P.Player player, P.Door door) => Of.Hub(player)?.roleManager.CurrentRole is Scp079Role role && Of.Door(door) is DoorVariant own ? With(role, own) : null;

        private static void Statics()
        {
            // The round. Everybody has a role by the end of its start.
            Raise<P.WaitingForPlayers>(() => CharacterClassManager.ServerWaitingForPlayers, e => With());
            Raise<P.RoundBegan>(() => CharacterClassManager.ServerOnRoundStartTriggered, e => With());
            Raise<P.RoundBegan>(() => RoleAssigner.OnBeforePlayersSpawned, e => With());
            Raise<P.RoundStarted>(() => RoleAssigner.OnPlayersSpawned, e => With());
            Raise<P.RoundStarted>(() => CharacterClassManager.OnRoundStarted, e => With());
            Raise<P.RoundEnded>(() => RoundSummary.OnRoundEnded, e => With((RoundSummary.LeadingTeam)(int)e.Leading, RoundSummary._singletonSet ? RoundSummary.singleton.classlistStart : default));
            Raise<P.RoundRestarted>(() => RoundRestart.OnRestartTriggered, e => With());
            Raise<P.ServerShutdown>(() => Shutdown.OnQuit, e => With());
            Raise<P.WarheadStarted>(() => AlphaWarheadController.OnProgressChanged, e => With(true));
            Raise<P.WarheadStopped>(() => AlphaWarheadController.OnProgressChanged, e => With(false));
            Raise<P.WarheadDetonated>(() => AlphaWarheadController.OnDetonated, e => With());
#if !V14
            Raise<P.WaveArrived>(() => WaveManager.OnWaveAnimationStart, e => With(Waves.Of(e.Wave)));
#endif
            Raise<P.WaveArrived>(() => WaveManager.OnWaveTrigger, e => With(Waves.Of(e.Wave)));
            Raise<P.WaveRespawned>(() => WaveManager.OnWaveSpawned, e => With(Waves.Of(e.Wave), Of.Hubs(e.Players)));
            Raise<P.InfluenceChanged>(() => FactionInfluenceManager.InfluenceModified, e => With(Of.Faction(e.Faction), e.Influence));

            // People.
            Raise<P.PlayerChangedRole>(() => PlayerRoleManager.OnServerRoleSet, e => With(Of.Hub(e.Player), (RoleTypeId)(int)e.Role, (RoleChangeReason)(int)e.Reason));
#if !V14
            Raise<P.PlayerChangedRole>(() => PlayerRoleManager.OnServerRoleSetFinalize, e => With(Of.Hub(e.Player)));
#endif
            Raise<P.PlayerEscaped>(() => Escape.OnServerPlayerEscape, e => With(Of.Hub(e.Player)));
            Raise<P.PlayerCuffed>(() => DisarmingHandlers.OnPlayerDisarmed, e => With(Of.Hub(e.Player), Of.Hub(e.Target)));
            Raise<P.RagdollSpawned>(() => RagdollManager.ServerOnRagdollCreated, e => With(Of.Hub(e.Player), Of.Ragdoll(e.Ragdoll)));
            Raise<P.PlayerUpdatedEffect>(() => StatusEffectBase.OnEnabled, e => e.Old == 0 && e.Intensity != 0 ? With(Effects.Of(e.Player, e.Effect)) : null);
            Raise<P.PlayerUpdatedEffect>(() => StatusEffectBase.OnDisabled, e => e.Old != 0 && e.Intensity == 0 ? With(Effects.Of(e.Player, e.Effect)) : null);
            Raise<P.PlayerUpdatedEffect>(() => StatusEffectBase.OnIntensityChanged, e => With(Effects.Of(e.Player, e.Effect), (byte)e.Old, (byte)e.Intensity));
            Raise<P.Scp106Teleported>(() => Scp106Attack.OnPlayerTeleported, e => With(Of.Hub(e.Player), Of.Hub(e.Target)));
            Raise<P.Scp096AddedTarget>(() => Scp096TargetsTracker.OnTargetAdded, e => With(Of.Hub(e.Player), Of.Hub(e.Target)));

            // A new round keeps the connections, and forgets their objects until everybody is back.
            Raise<P.ConnectionLost>(() => Mirror.NetworkServer.OnDisconnectedEvent, e => With(Net.Everyone.TryGetValue(e.Connection, out var gone) ? gone : new Mirror.NetworkConnectionToClient(e.Connection)));

            Raise<P.PlayerLeftPocket>(() => PocketDimensionTeleport.OnPlayerEscapePocketDimension, e => e.Success ? With(Of.Hub(e.Player)) : null);
            Raise<P.PlayerMuted>(() => VoiceChat.VoiceChatMutes.OnFlagsSet, e => With(Of.Hub(e.Player), VoiceChat.VoiceChatMutes.GetFlags(Of.Hub(e.Player))));
            Raise<P.PlayerUnmuted>(() => VoiceChat.VoiceChatMutes.OnFlagsSet, e => With(Of.Hub(e.Player), VoiceChat.VoiceChatMutes.GetFlags(Of.Hub(e.Player))));
            Raise<P.AfkKicking>(() => AFK.AFKManager.OnAFKKick, e => With(Of.Hub(e.Player)));
#if !V14
            Raise<P.PlayerChangedSpectator>(() => PlayerRoles.Spectating.SpectatorRole.OnServerSpectatorChanged, e => With(Of.Hub(e.Player), Of.Hub(e.Target)));
#endif
            Also<P.PlayerReceivedLoadout>(() => InventoryItemProvider.OnItemProvided);
            ((Row<P.PlayerReceivedLoadout>)rows[Index<P.PlayerReceivedLoadout>()]).What += e =>
            {
                if (!Handlers.HasPlugins(InventoryItemProvider.OnItemProvided) || !(Of.Hub(e.Player) is ReferenceHub hub)) return;
                foreach (var item in new List<InventorySystem.Items.ItemBase>(hub.inventory.UserInventory.Items.Values))
                    if (item != null && item.ServerAddReason == InventorySystem.Items.ItemAddReason.StartingItem) Handlers.ToPlugins(InventoryItemProvider.OnItemProvided, hub, item);
            };
            Raise<P.PlayerDied>(() => InventoryExtensions.OnInventoryDropped, e => With(Of.Hub(e.Player)));
            Raise<P.PlayerCuffed>(() => InventoryExtensions.OnInventoryDropped, e => With(Of.Hub(e.Target)));

            Raise<P.PlayerUsedIntercom>(() => PlayerRoles.Voice.Intercom.OnServerBeginUsage, e => (int)e.State == (int)PlayerRoles.Voice.IntercomState.Starting ? With(Of.Hub(e.Player)) : null);

            // Things.
            Also<P.ShotsFired>(() => ShotEventManager.OnShot);
            ((Row<P.ShotsFired>)rows[Index<P.ShotsFired>()]).What += e =>
            {
                if (ShotEventManager.OnShot == null || !Handlers.HasPlugins(ShotEventManager.OnShot) || !(Of.Item<Firearm>(e.Item) is Firearm gun)) return;
                if (e.State != 0) Handlers.ToPlugins(ShotEventManager.OnShot, new DisruptorShotEvent(new ItemIdentifier(gun), default, (DisruptorActionModule.FiringState)e.State));
                foreach (var barrel in e.Barrels) Handlers.ToPlugins(ShotEventManager.OnShot, new BulletShotEvent(new ItemIdentifier(gun), barrel));
            };
            Raise<P.PlayerUsedItem>(() => UsableItemsController.ServerOnUsingCompleted, e => Of.Item<UsableItem>(e.Item) is UsableItem item ? With(Of.Hub(e.Player), item) : null);
            Raise<P.PlayerFlippedCoin>(() => Coin.OnFlipped, e => With((ushort)e.Item.Id, e.Tails));
            Raise<P.GrenadeExploded>(() => ExplosionGrenade.OnExploded, e => Of.Pickup(e.Pickup) is ExplosionGrenade grenade ? With(grenade.PreviousOwner, (UnityEngine.Vector3)e.Position, grenade) : null);
            Raise<P.TeslaTriggered>(() => TeslaGate.OnBursted, e => With(Of.Tesla(e.Tesla)));
            Raise<P.ShotLanded>(() => HitscanHitregModuleBase.ServerAnyPlayerFired, e =>
            {
                var result = new HitscanResult();
                foreach (var (what, who, part, from, to, distance) in e.Hits)
                    if (Struck((byte)what, (uint)who, (byte)part, from, to, distance) is DestructibleHitPair pair) result.Destructibles.Add(pair);
                    else result.Obstacles.Add(new HitRayPair(new UnityEngine.Ray(from, (UnityEngine.Vector3)to - from), new UnityEngine.RaycastHit { m_Point = to, m_Distance = distance }));
                return With(Of.Hub(e.Player), result);
            });
            Raise<P.Scp127LeveledUp>(() => InventorySystem.Items.Firearms.Modules.Scp127.Scp127TierManagerModule.ServerOnLevelledUp, e => Of.Item<Firearm>(e.Item) is Firearm gun ? With(gun) : null);

            // Lists of the game that nobody but the server can fill: who took candies, which bodies were eaten, and who looks at SCP-173.
            First<P.PlayerTookCandy>(e => Acts.Bowls.Took(Of.Hub(e.Player), e.LoseHands));
            First<P.Scp0492ConsumedCorpse>(e => { if (More(Yes)) Acts.Places.Corpses.Eaten(Of.Ragdoll(e.Ragdoll)); });
            First<P.Scp173AddedObserver>(e => Watch(Of.Hub(e.Player), Of.Hub(e.Target), true));
            First<P.Scp173RemovedObserver>(e => Watch(Of.Hub(e.Player), Of.Hub(e.Target), false));

            // Places. The doors have events of their own, which nobody can see from outside.
            Raise<P.DoorActed>(() => DoorEvents.OnDoorAction, e => Of.Door(e.Door) is DoorVariant door ? With(door, (DoorAction)e.Action, Of.Hub(e.Player)) : null);
            Also<P.DoorActed>(() => true);
            ((Row<P.DoorActed>)rows[Index<P.DoorActed>()]).What += e =>
            {
                if (e.Action <= (int)DoorAction.Closed && Of.Door(e.Door) is DoorVariant door && door.OnStateChanged != null) Handlers.ToPlugins(door.OnStateChanged);
            };
#if !V14
            Raise<P.DoorLockSet>(() => DoorVariant.OnAnyLockChanged, e => Of.Door(e.Door) is DoorVariant door ? With(door, (DoorLockReason)e.Reason, e.On) : null);
#endif
            Also<P.DoorLockChanged>(() => true);
            ((Row<P.DoorLockChanged>)rows[Index<P.DoorLockChanged>()]).What += e =>
            {
                if (Of.Door(e.Door) is DoorVariant door && door.OnLockChanged != null) Handlers.ToPlugins(door.OnLockChanged);
            };
            Raise<P.DoorsTriggered>(() => DoorEventOpenerExtension.OnDoorsTriggerred, e => With((DoorEventOpenerExtension.OpenerEventType)e.Kind));
#if V14
            Raise<P.GeneratorEngaged>(() => Scp079Generator.OnGeneratorEngaged, e => Of.Generator(e.Generator) is Scp079Generator generator ? With(generator, generator._lastActivator) : null);
#else
            Raise<P.GeneratorEngaged>(() => GeneratorBase.OnGeneratorEngaged, e => Of.Generator(e.Generator) is Scp079Generator generator ? With(generator, generator.LastActivator) : null);
#endif

            // SCPs.
            Raise<P.Scp079LockedDoor>(() => Scp079DoorLockChanger.OnServerDoorLocked, e => Computer(e.Player, e.Door));
            Raise<P.Scp079LockedDoor>(() => Scp079DoorAbility.OnServerAnyDoorInteraction, e => Computer(e.Player, e.Door));
            Raise<P.ComputerUsedDoor>(() => Scp079DoorStateChanger.OnServerDoorToggled, e => e.Kind == 0 ? Computer(e.Player, e.Door) : null);
            Raise<P.ComputerUsedDoor>(() => Scp079LockdownRoomAbility.OnServerDoorLocked, e => e.Kind == 1 ? Computer(e.Player, e.Door) : null);
            Raise<P.ComputerUsedDoor>(() => Scp079DoorAbility.OnServerAnyDoorInteraction, e => Computer(e.Player, e.Door));
            Raise<P.Scp079LockedRoom>(() => Scp079LockdownRoomAbility.OnServerLockdown, e => Of.Hub(e.Player)?.roleManager.CurrentRole is Scp079Role role ? With(role, Of.Room(e.Room)) : null);
#if !V14
            Raise<P.Scp096PriedGate>(() => Scp096PrygateAbility.OnPrygateActivated, e =>
                Of.Hub(e.Player)?.roleManager.CurrentRole is Scp096Role role && role.SubroutineModule.TryGetSubroutine<Scp096PrygateAbility>(out var ability) ? With(ability, Of.Door(e.Door) as PryableDoor) : null);
#endif
            Raise<P.SinkholeChanged>(() => Scp106SinkholeController.OnSubmergeStateChange, e => Of.Hub(e.Player)?.roleManager.CurrentRole is Scp106Role role ? With(role, e.Submerged) : null);
            Raise<P.Vocalized>(() => PlayerRoles.PlayableScps.Scp1507.Scp1507VocalizeAbility.OnServerVocalize, e => With(Of.Hub(e.Player)));
        }

        // Those of every frame.
        private static Delegate update, late, same;
        private static bool updates, lates, fixes;
        public static void Frame()
        {
            Engine.LoopPatches.Run(false);
            Every(StaticUnityMethods.OnUpdate, ref update, ref updates);
            Every(StaticUnityMethods.OnLateUpdate, ref late, ref lates);
        }
        public static void Fixed()
        {
            Engine.LoopPatches.Run(true);
            Every(StaticUnityMethods.OnFixedUpdate, ref same, ref fixes);
        }
        private static void Every(Action handlers, ref Delegate last, ref bool any)
        {
            if (!ReferenceEquals(handlers, last)) (last, any) = (handlers, Handlers.HasPlugins(handlers));
            if (any) Handlers.ToPlugins(handlers);
        }
    }
}
