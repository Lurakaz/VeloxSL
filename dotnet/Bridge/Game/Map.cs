// The copies of the map: what the game would have worked out on its own when it built the facility.
using System;
using System.Collections.Generic;
using Interactables.Interobjects;
using Interactables.Interobjects.DoorUtils;
using LabApi.Events.Handlers;
using MapGeneration;
using Mirror;
using PlayerRoles.Ragdolls;
using VeloxSL.Bridge.Engine;
using UnityEngine;

namespace VeloxSL.Bridge.Game
{
    internal static class Map
    {
        /// <summary>What the numbers of the server's plugin API stand for: an object and one of its components.</summary>
        public static (uint, byte)[] Doors = none, Lifts = none, Generators = none, Teslas = none, Lockers = none, Windows = none, Stops = none, Lamps = none;
        private static readonly (uint, byte)[] none = new (uint, byte)[0];
        private static readonly Dictionary<(uint, byte), uint>[] numbers = new Dictionary<(uint, byte), uint>[8];
        public static void Reset()
        {
            DoorVariant._serverDoorIdClock = 0;
            Doors = Lifts = Generators = Teslas = Lockers = Windows = Stops = Lamps = none;
            Acts.Shared.Reset();
            Acts.Speech.Reset();
            // Those of the last round. In the game the coming of its own hub clears the first list, and every speaker leaves the second one with its room.
            InventorySystem.Items.MicroHID.Modules.CycleSyncModule.SyncControllers.Clear();
            PlayerRoles.PlayableScps.Scp079.Scp079Speaker.SpeakersInRooms.Clear();
        }
        public static void Parts(ref Patina.Reader r)
        {
            var all = new (uint, byte)[8][];
            for (var i = 0; i < all.Length; i++)
            {
                all[i] = new (uint, byte)[r.UInt()];
                numbers[i] = new Dictionary<(uint, byte), uint>();
                for (var n = 0u; n < all[i].Length; n++) numbers[i][all[i][n] = (r.UInt(), r.Byte())] = n;
            }
            (Doors, Lifts, Generators, Teslas, Lockers, Windows, Stops, Lamps) = (all[0], all[1], all[2], all[3], all[4], all[5], all[6], all[7]);
            // Where the server has its cameras, in the order of their numbers. The game gives its own the same ones.
            for (var count = r.UInt(); count > 0; count--) r.Vector3();
        }
        public static T Part<T>((uint Net, byte Component)[] parts, uint number) where T : NetworkBehaviour
        {
            if (number >= parts.Length || !(Copies.Find(parts[number].Net) is NetworkIdentity identity) || identity == null) return null;
            return parts[number].Component < identity.NetworkBehaviours.Length ? identity.NetworkBehaviours[parts[number].Component] as T : null;
        }
        private static uint? Number(int kind, NetworkBehaviour part) =>
            part != null && numbers[kind] != null && numbers[kind].TryGetValue((part.netId, part.ComponentIndex), out var number) ? number : (uint?)null;
        public static Patina.Door To(DoorVariant door) => Number(0, door) is uint n ? new Patina.Door(n) : null;
        public static Patina.Elevator To(ElevatorChamber lift) => Number(1, lift) is uint n ? new Patina.Elevator(n) : null;
        public static Patina.Generator To(GeneratorBase generator) => Number(2, generator) is uint n ? new Patina.Generator(n) : null;
        public static Patina.Tesla To(TeslaGate tesla) => Number(3, tesla) is uint n ? new Patina.Tesla(n) : null;
        public static Patina.Locker To(BaseLocker locker) => Number(4, locker) is uint n ? new Patina.Locker(n) : null;
        public static Patina.Window To(BreakableGlass window) => Number(5, window) is uint n ? new Patina.Window(n) : null;

        /// <summary>The light controllers of the server.</summary>
        public static uint? To(RoomLightController lights) => Number(7, lights);

        public static PlayerRoles.PlayableScps.Scp079.Cameras.Scp079Camera Camera(ushort number) =>
            PlayerRoles.PlayableScps.Scp079.Scp079InteractableBase.TryGetInteractable<PlayerRoles.PlayableScps.Scp079.Cameras.Scp079Camera>(number, out var camera) ? camera : null;
        public static RoomLightController Lights(RoomIdentifier room) => room != null && room.LightControllers.Count > 0 ? room.LightControllers[0] : null;
        /// <summary>The way out of the pocket dimension somebody is closest to.</summary>
        public static PocketDimensionTeleport Exit(Patina.Player player) => Closest(PocketDimensionTeleport.AllInstances, player);
        /// <summary>The panel somebody uses. The server only says which lift it is.</summary>
        public static ElevatorPanel Panel(Patina.Player player, Patina.Elevator lift)
        {
            var chamber = Events.Of.Lift(lift);
            return Closest(ElevatorPanel.AllPanels.FindAll(p => p != null && ReferenceEquals(p.AssignedChamber, chamber)), player);
        }
        private static T Closest<T>(IEnumerable<T> all, Patina.Player player) where T : Component
        {
            var hub = Copies.Hub(player);
            if (hub == null) return null;
            var at = hub.transform.position;
            T found = null;
            var best = float.MaxValue;
            foreach (var one in all)
            {
                if (one == null) continue;
                var distance = (one.transform.position - at).sqrMagnitude;
                if (distance < best) (best, found) = (distance, one);
            }
            return found;
        }
        /// <summary>Every room and every object of the map is there.</summary>
        public static void Finish()
        {
            foreach (var door in new List<DoorVariant>(DoorVariant.AllDoors)) if (door != null && !door.RoomsAlreadyRegistered) door.RegisterRooms();
            if (SeedSynchronizer.OnGenerationFinished != null) Handlers.Tell(SeedSynchronizer.OnGenerationFinished);
        }
        /// <summary>The game keeps lists of some kinds of things, in which plugins look for them. Those with more to do at their start are missing here:
        /// their own method does it.</summary>
        public static void List(Component thing)
        {
            switch (thing)
            {
                case InventorySystem.Items.MicroHID.MicroHIDPickup hid:
                    InventorySystem.Items.MicroHID.MicroHIDPickup.PickupsBySerial[hid.Info.Serial] = hid;
                    hid._cycleController = InventorySystem.Items.MicroHID.Modules.CycleSyncModule.GetCycleController(hid.Info.Serial);
                    break;
                case InventorySystem.Items.Usables.Scp244.Scp244DeployablePickup jar: InventorySystem.Items.Usables.Scp244.Scp244DeployablePickup.Instances.Add(jar); break;
                case InventorySystem.Items.Autosync.AutosyncItem item: InventorySystem.Items.Autosync.AutosyncItem.Instances.Add(item); break;
                case Hazards.TantrumEnvironmentalHazard tantrum: Hazards.TantrumEnvironmentalHazard.AllTantrums.Add(tantrum); break;
                case PlayerRoles.PlayableScps.Scp939.Scp939AmnesticCloudInstance cloud: PlayerRoles.PlayableScps.Scp939.Scp939AmnesticCloudInstance.ActiveInstances.Add(cloud); break;
                case PlayerRoles.PlayableScps.Scp079.Scp079Role computer: PlayerRoles.PlayableScps.Scp079.Scp079Role.ActiveInstances.Add(computer); break;
            }
        }
        /// <summary>An object got its place and its first state.</summary>
        public static void Placed(NetworkIdentity identity)
        {
            if (identity.TryGetComponent<Hazards.EnvironmentalHazard>(out var hazard)) List(hazard);
            if (!identity.TryGetComponent<InventorySystem.Items.Pickups.ItemPickupBase>(out var pickup)) return;
            World.Of<Part>(identity).Body.Place.Live = new Linked(identity.netId);
            List(pickup);
            Copies.Then(() => { if (pickup != null) RigidbodyPatches.Give(pickup); });
        }
        /// <summary>A component got a new state. Some keep more than one field for the same thing.</summary>
        public static void Read(NetworkBehaviour component)
        {
            switch (component)
            {
                case PlayerEffectsController effects:
                    for (var i = 0; effects.AllEffects != null && i < effects.AllEffects.Length && i < effects._syncEffectsIntensity.Count; i++) effects.AllEffects[i]._intensity = effects._syncEffectsIntensity[i];
                    break;
                case InventorySystem.Inventory inventory: Players.Hold(inventory); break;
                case AdminToys.SpeakerToy speaker: if (speaker.Playback != null) speaker.Playback.ControllerId = speaker.ControllerId; break;
                case NicknameSync names:
                    names._firstNickname = names._myNickSync;
                    names.NickSet = names._myNickSync != null;
                    names._cleanDisplayName = string.IsNullOrWhiteSpace(names._displayName) ? null : names._displayName;
                    break;
            }
        }
    }

    [On(typeof(AdminToys.PrimitiveObjectToy))]
    internal static class PrimitivePatches
    {
        // How it looks is up to the clients, and what it blocks up to the server.
        [Replace] static void SetColor(AdminToys.PrimitiveObjectToy self, Color _, Color newColor) { }
        // But plugins make zones of its collider.
        [Replace] static void SetPrimitive(AdminToys.PrimitiveObjectToy self, PrimitiveToyType _, PrimitiveToyType newPrim)
        {
            if (self._collider != null) UnityEngine.Object.Destroy(self._collider);
            self._collider = Contacts.Primitive(self.gameObject, newPrim);
            self.SetFlags(AdminToys.PrimitiveFlags.None, self.PrimitiveFlags);
        }
        private static MeshRenderer nobodySees;
        /// <summary>This switches the collider on and off, and something to be seen that none of the copies has.</summary>
        [Before] static void SetFlags(AdminToys.PrimitiveObjectToy self, AdminToys.PrimitiveFlags _, AdminToys.PrimitiveFlags newPrimitiveFlags)
        {
            if (self._renderer != null) return;
            if (nobodySees == null) nobodySees = new GameObject("Nobody Sees This").AddComponent<MeshRenderer>();
            self._renderer = nobodySees;
        }
    }
    [On(typeof(VoiceChat.Playbacks.SpeakerToyPlaybackBase))]
    internal static class SpeakerPatches
    {
        // Plugins look here for numbers that are free. There is nothing to hear on a server.
        [Replace] static void OnEnable(VoiceChat.Playbacks.SpeakerToyPlaybackBase self) => VoiceChat.Playbacks.SpeakerToyPlaybackBase.AllInstances.Add(self);
        [Replace] static void OnDisable(VoiceChat.Playbacks.SpeakerToyPlaybackBase self) => VoiceChat.Playbacks.SpeakerToyPlaybackBase.AllInstances.Remove(self);
    }
    [On(typeof(AdminToys.WaypointToy))]
    internal static class WaypointPatches
    {
        [Replace] static void OnVisualizeBoundsSet(AdminToys.WaypointToy self, bool prevState, bool newState) { }
        [Replace] static void OnBoundsSizeSet(AdminToys.WaypointToy self, Vector3 _, Vector3 newSize) =>
            self.NetworkBoundsSize = Misc.Abs(Vector3.Min(newSize, Vector3.one * AdminToys.WaypointToy.MaxBounds));
    }
    [On(typeof(RoomUtils))]
    internal static class RoomPatches
    {
        /// <summary>The server knows the shapes of the rooms. It looks up and down at once.</summary>
        [Replace] static bool TryRaycastRoom(Vector3 pos, Vector3 dir, out RoomIdentifier room)
        {
            room = dir.y > 0 && Patina.Map.GetRoomAt(pos) is Patina.Room there ? Copies.Room(there.Id) : null;
            return room != null;
        }
    }
    [On(typeof(CurrentRoomPlayerCache))]
    internal static class PlacePatches
    {
        /// <summary>The server says when somebody comes into another room, so nobody else has to.</summary>
        [Replace] static void ValidateCache(CurrentRoomPlayerCache self)
        {
            if (self._lastFrame == Time.frameCount) return;
            var eyes = self._roleManager.CurrentRole is PlayerRoles.ICameraController camera ? camera.CameraPosition : self._tr.position;
            RoomIdentifier room = null;
            self._lastValid = self._hasAnyValidRoom = PlayerRoles.PlayerRolesUtils.IsAlive(self._roleManager.Hub) && RoomUtils.TryGetRoom(eyes, out room);
            self._lastDetected = self._lastValid ? room : null;
            self._lastFrame = Time.frameCount;
        }
    }
    [On(typeof(Interactables.Interobjects.DoorButtons.BasicDoorButton))]
    internal static class ButtonPatches
    {
        /// <summary>The colours of a button.</summary>
        [Replace] static void UpdateMaterials(Interactables.Interobjects.DoorButtons.BasicDoorButton self) { }
    }
    [On(typeof(ElevatorChamber))]
    internal static class ElevatorPatches
    {
        [Replace] static void Start(ElevatorChamber self)
        {
            ElevatorChamber.AllChambers.Add(self);
            self.CurSequence = ElevatorChamber.ElevatorSequence.Ready;
#if V14
            self._floorDoors = ElevatorDoor.GetDoorsForGroup(self.AssignedGroup);
#endif
            if (ElevatorChamber.OnElevatorSpawned != null) Handlers.Tell(ElevatorChamber.OnElevatorSpawned, self);
        }
        /// <summary>The copy does not know when it moves.</summary>
#if V14
        [Before] static void get_WorldspaceBounds(ElevatorChamber self) => self._cachedBoundsUpToDate = false;
#else
        [Replace] static Utils.RelativeBounds get_WorldspaceBounds(ElevatorChamber self) => self.RebuildBounds();
#endif
    }
    [On(typeof(BasicRagdoll))]
    internal static class RagdollPatches
    {
        [Replace] static void Start(BasicRagdoll self) => RagdollManager.OnSpawnedRagdoll(self);
        [Replace] static void OnDestroy(BasicRagdoll self) => RagdollManager.OnRemovedRagdoll(self);
    }
    [On(typeof(RoundSummary))]
    internal static class SummaryPatches
    {
        [Replace] static void Start(RoundSummary self) { RoundSummary.singleton = self; RoundSummary._singletonSet = true; }
        [Replace] static void OnDestroy(RoundSummary self) { if (ReferenceEquals(RoundSummary.singleton, self)) RoundSummary._singletonSet = false; }
    }
    [On(typeof(AlphaWarheadController))]
    internal static class WarheadPatches
    {
        [Replace] static void OnDestroy(AlphaWarheadController self) => AlphaWarheadController.SingletonSet = false;
    }
    [On(typeof(AlphaWarheadNukesitePanel))]
    internal static class PanelPatches
    {
        [Replace] static void Awake(AlphaWarheadNukesitePanel self) => AlphaWarheadNukesitePanel.Singleton = self;
    }
    [On(typeof(LightContainmentZoneDecontamination.DecontaminationController))]
    internal static class DecontaminationPatches
    {
        [Replace] static void Awake(LightContainmentZoneDecontamination.DecontaminationController self)
        {
            LightContainmentZoneDecontamination.DecontaminationController.Singleton = self;
            if (self.DecontaminationPhases == null || self.DecontaminationPhases.Length == 0) return;
#if !V14
            self._currentPhase = self.DecontaminationPhases[0];
#endif
            for (var i = 0; i < self.DecontaminationPhases.Length; i++) self.DecontaminationPhases[i].TimeTrigger *= 60;
        }
        [Replace, Newer] static void OnDestroy(LightContainmentZoneDecontamination.DecontaminationController self) { }
    }
    [On(typeof(PlayerRoles.Voice.Intercom))]
    internal static class IntercomPatches
    {
        [Replace] static void Start(PlayerRoles.Voice.Intercom self) { PlayerRoles.Voice.Intercom._singleton = self; PlayerRoles.Voice.Intercom._singletonSet = true; }
        [Replace] static void OnDestroy(PlayerRoles.Voice.Intercom self) => PlayerRoles.Voice.Intercom._singletonSet = false;
    }
    [On(typeof(AdminToys.SpawnableCullingParent))]
    internal static class CullingPatches
    {
        [Replace] static void Start(AdminToys.SpawnableCullingParent self) { if (AdminToys.SpawnableCullingParent.OnAdded != null) Handlers.Tell(AdminToys.SpawnableCullingParent.OnAdded, self); }
        [Replace] static void OnDestroy(AdminToys.SpawnableCullingParent self) { if (AdminToys.SpawnableCullingParent.OnRemoved != null) Handlers.Tell(AdminToys.SpawnableCullingParent.OnRemoved, self); }
    }
    [On(typeof(Interactables.Interobjects.DoorButtons.KeycardScannerPermsIndicator))]
    internal static class IndicatorPatches
    {
        /// <summary>The little lights that show which card is needed.</summary>
        [Replace] static void Register(Interactables.Interobjects.DoorButtons.KeycardScannerPermsIndicator self, IDoorPermissionRequester requester) { }
    }
}
