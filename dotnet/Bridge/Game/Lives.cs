// Which of the methods the engine calls run on the copies of the game's objects.
//
// The copies show plugins what the server knows, so of the game's own code only that runs which files an object where plugins
// look for it: in the lists of all doors, rooms, players... Everything else would do what the server does already.
using System;
using System.Collections.Generic;
using System.Reflection;

namespace VeloxSL.Bridge.Game
{
    internal static class Lives
    {
        private static readonly Dictionary<string, string> table = new Dictionary<string, string>
        {
            // Players.
            ["ReferenceHub"] = "Awake Start OnDestroy",
            ["PlayerEffectsController"] = "Awake",
            ["CustomPlayerEffects.StatusEffectBase"] = "Awake",
            ["PlayerStatsSystem.PlayerStats"] = "Awake",
            ["InventorySystem.Inventory"] = "Awake",
            ["CentralAuth.PlayerAuthenticationManager"] = "Awake",
            ["RemoteAdmin.QueryProcessor"] = "Awake",
            ["Security.PlayerRateLimitHandler"] = "Awake",
            ["GameConsoleTransmission"] = "Start",
            ["Broadcast"] = "OnDestroy",
            ["MapGeneration.CurrentRoomPlayerCache"] = "Awake",
            ["PlayerRoles.PlayableScps.Scp079.Scp079TierManager"] = "Awake",
            ["PlayerRoles.PlayableScps.Scp106.Scp106SinkholeController"] = "Awake",
            ["InventorySystem.Items.ItemBase"] = "Start OnDestroy",
            // The map.
            ["Mirror.NetworkIdentity"] = "Awake OnDestroy",
            ["MapGeneration.RoomIdentifier"] = "Awake OnDestroy",
            ["RoomLightController"] = "Start OnDestroy",
            ["PlayerRoles.PlayableScps.Scp079.Scp079InteractableBase"] = "Awake OnDestroy",
            ["PlayerRoles.PlayableScps.Scp079.Cameras.Scp079Camera"] = "Awake Start OnDestroy",
            ["TeslaGate"] = "Start OnDestroy",
            ["Interactables.Interobjects.DoorUtils.DoorVariant"] = "Awake OnDestroy",
            ["Interactables.Interobjects.BreakableDoor"] = "Awake",
            ["Interactables.Interobjects.CheckpointDoor"] = "Awake",
            ["Interactables.Interobjects.ElevatorDoor"] = "Awake OnDestroy",
            ["Interactables.Interobjects.DoorUtils.DoorVariantExtension"] = "Awake",
            ["Interactables.Interobjects.DoorUtils.DoorNametagExtension"] = "Start",
            ["Interactables.Interobjects.ElevatorChamber"] = "Awake Start OnDestroy",
            ["Interactables.InteractableCollider"] = "Awake OnDestroy",
            ["Interactables.Interobjects.ElevatorPanel"] = "Awake OnDestroy",
            ["InventorySystem.Items.Firearms.Attachments.WorkstationActionTrigger"] = "Awake",
            ["MapGeneration.Distributors.SpawnableStructure"] = "Start OnDestroy",
            ["MapGeneration.Distributors.Scp079Generator"] = "Start OnDestroy",
            ["MapGeneration.Spawnables.BreakableGlass"] = "Start OnDestroy",
            ["BreakableWindow"] = "Start OnDestroy",
            ["PocketDimensionTeleport"] = "Awake Start OnDestroy",
            ["InventorySystem.Items.Firearms.Attachments.WorkstationController"] = "Start OnDestroy",
            ["MapGeneration.RoomConnectors.SpawnableRoomConnector"] = "Start OnDestroy",
            ["BlastDoor"] = "Start OnDestroy",
            ["Scp914.Scp914Controller"] = "Start",
            ["AlphaWarheadController"] = "Awake OnDestroy",
            ["AlphaWarheadNukesitePanel"] = "Awake",
            ["AlphaWarheadActivationPanel"] = "Awake",
            ["LightContainmentZoneDecontamination.DecontaminationController"] = "Awake OnDestroy",
            ["RoundSummary"] = "Start OnDestroy",
            ["GameCore.RoundStart"] = "Awake OnDestroy",
            ["PlayerRoles.Voice.Intercom"] = "Start OnDestroy",
            ["PlayerRoles.Voice.IntercomDisplay"] = "Awake",
            ["Respawning.RespawnEffectsController"] = "Awake",
            ["TeslaGateController"] = "Awake",
            ["MainThreadDispatcher"] = "Update LateUpdate FixedUpdate",
            ["Effects.Outlines.OutlineEffectController"] = "Update",
            ["CommandSystem.Commands.RemoteAdmin.Dummies.PlayerFollower"] = "Update",
            // Things that come and go.
            ["Hazards.EnvironmentalHazard"] = "Awake Start OnDestroy",
            ["PlayerRoles.Ragdolls.BasicRagdoll"] = "Start OnDestroy",
            ["InventorySystem.Items.Pickups.ItemPickupBase"] = "Awake Start OnDestroy",
            ["InventorySystem.Items.ThrowableProjectiles.ThrownProjectile"] = "Start",
            ["AdminToys.AdminToyBase"] = "Start OnDestroy LateUpdate OnTransformParentChanged",
            ["AdminToys.PrimitiveObjectToy"] = "Start",
            ["AdminToys.SpawnableCullingParent"] = "Start OnDestroy",
            ["AdminToys.CapybaraToy"] = "Awake",
            ["VoiceChat.Playbacks.SpeakerToyPlaybackBase"] = "Awake OnEnable OnDisable OnDestroy",
            // These leave lists of their own, in which `Map.List` puts them.
            ["InventorySystem.Items.MicroHID.MicroHIDPickup"] = "OnDestroy",
            ["InventorySystem.Items.Usables.Scp244.Scp244DeployablePickup"] = "OnDestroy",
            ["InventorySystem.Items.Autosync.AutosyncItem"] = "OnDestroy",
            ["Hazards.TantrumEnvironmentalHazard"] = "OnDestroy",
            ["PlayerRoles.PlayableScps.Scp939.Scp939AmnesticCloudInstance"] = "OnDestroy",
            ["PlayerRoles.PlayableScps.Scp079.Scp079Role"] = "OnDestroy",
        };
        /// <summary>The libraries of the game. The one with the coroutines plugins use, DigitalDust, runs like a plugin.</summary>
        private static readonly HashSet<string> games = new HashSet<string>
        {
            "Northwood.SCPSL", "Mirror", "Mirror.Components", "Assembly-CSharp", "Assembly-CSharp-firstpass", "StandardAssets", "Pooling", "CommandSystem.Core", "NorthwoodLib", "LiteNetLib4Mirror",
            "Facepunch.Steamworks.Win64", "UnityEngine.UI", "Unity.TextMeshPro", "Unity.RenderPipelines.Core.Runtime", "Unity.RenderPipelines.HighDefinition.Runtime", "Caress", "Northwood.Snake", "JigglePhysics",
            "Snake", "CustomPasses", "Unity.ProBuilder", "Unity.VisualEffectGraph.Runtime", "Unity.RenderPipelines.GPUDriven.Runtime",
        };
        /// <summary>Parts of the game that only do something for plugins. The server has nothing of its own in their place, so they run like a plugin.</summary>
        private static bool Serves(string space) =>
#if V14
            // There the coroutines are in a library of the game.
            space == nameof(MEC);
#else
            space == nameof(DisplayKit) || space != null && space.StartsWith(nameof(DisplayKit) + ".");
#endif
        private static readonly Dictionary<Type, bool> known = new Dictionary<Type, bool>();
        /// <summary>Whether the code of a class is the game's.</summary>
        public static bool IsGames(Type type)
        {
            lock (known)
            {
                if (!known.TryGetValue(type, out var own)) known[type] = own = games.Contains(type.Assembly.GetName().Name) && !Serves(type.Namespace) && type != typeof(Interactables.Interobjects.DoorUtils.DoorScheduledUnlocker);
                return own;
            }
        }

        /// <summary>Whether a method of the game runs here when the engine would call it.</summary>
        public static bool Runs(MethodInfo method) => table.TryGetValue(method.DeclaringType.FullName, out var names) && Array.IndexOf(names.Split(' '), method.Name) >= 0;

        /// <summary>The method the engine would call that also runs here. It can be one of a class further down.</summary>
        public static MethodInfo Find(Type type, string name)
        {
            for (var t = type; t != null; t = t.BaseType)
            {
                if (t.Assembly == typeof(UnityEngine.MonoBehaviour).Assembly || t == typeof(object)) return null;
                var method = t.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                if (method == null || method.IsGenericMethodDefinition) continue;
                if (!IsGames(t)) return method;
                if (table.TryGetValue(t.FullName, out var names) && Array.IndexOf(names.Split(' '), name) >= 0) return method;
            }
            return null;
        }
    }
}
