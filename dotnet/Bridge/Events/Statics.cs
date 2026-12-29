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
using InventorySystem.Items.Firearms.ShotEvents;
using InventorySystem.Items.Identifiers;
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

        private static void Statics()
        {
            // The round. Everybody has a role by the end of its start.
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
            Raise<P.WaveArrived>(() => WaveManager.OnWaveAnimationStart, e => With(Waves.Of(e.Wave)));
            Raise<P.WaveArrived>(() => WaveManager.OnWaveTrigger, e => With(Waves.Of(e.Wave)));
            Raise<P.WaveRespawned>(() => WaveManager.OnWaveSpawned, e => With(Waves.Of(e.Wave), Of.Hubs(e.Players)));
            Raise<P.InfluenceChanged>(() => FactionInfluenceManager.InfluenceModified, e => With(Of.Faction(e.Faction), e.Influence));

            // People.
            Raise<P.PlayerChangedRole>(() => PlayerRoleManager.OnServerRoleSet, e => With(Of.Hub(e.Player), (RoleTypeId)(int)e.Role, (RoleChangeReason)(int)e.Reason));
            Raise<P.PlayerChangedRole>(() => PlayerRoleManager.OnServerRoleSetFinalize, e => With(Of.Hub(e.Player)));
            Raise<P.PlayerEscaped>(() => Escape.OnServerPlayerEscape, e => With(Of.Hub(e.Player)));
            Raise<P.PlayerCuffed>(() => DisarmingHandlers.OnPlayerDisarmed, e => With(Of.Hub(e.Player), Of.Hub(e.Target)));
            Raise<P.RagdollSpawned>(() => RagdollManager.ServerOnRagdollCreated, e => With(Of.Hub(e.Player), Of.Ragdoll(e.Ragdoll)));
            Raise<P.PlayerUpdatedEffect>(() => StatusEffectBase.OnEnabled, e => e.Old == 0 && e.Intensity != 0 ? With(Effects.Of(e.Player, e.Effect)) : null);
            Raise<P.PlayerUpdatedEffect>(() => StatusEffectBase.OnDisabled, e => e.Old != 0 && e.Intensity == 0 ? With(Effects.Of(e.Player, e.Effect)) : null);
            Raise<P.PlayerUpdatedEffect>(() => StatusEffectBase.OnIntensityChanged, e => With(Effects.Of(e.Player, e.Effect), (byte)e.Old, (byte)e.Intensity));
            Raise<P.Scp106Teleported>(() => Scp106Attack.OnPlayerTeleported, e => With(Of.Hub(e.Player), Of.Hub(e.Target)));
            Raise<P.Scp096AddedTarget>(() => Scp096TargetsTracker.OnTargetAdded, e => With(Of.Hub(e.Player), Of.Hub(e.Target)));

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
