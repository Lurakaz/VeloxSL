// From the numbers of the server's plugin API to the copies of the game's objects.
using System;
using System.Collections.Generic;
using AdminToys;
using Hazards;
using Interactables.Interobjects;
using Interactables.Interobjects.DoorUtils;
using InventorySystem.Items;
using InventorySystem.Items.Pickups;
using MapGeneration;
using MapGeneration.Distributors;
using MapGeneration.Spawnables;
using PlayerRoles.PlayableScps.Scp079;
using PlayerRoles.PlayableScps.Scp079.Cameras;
using PlayerRoles.Ragdolls;
using VeloxSL.Bridge.Game;
using UnityEngine;

namespace VeloxSL.Bridge.Events
{
    internal static class Of
    {
        public static ReferenceHub Hub(Patina.Player p) => Copies.Hub(p);
        public static T Get<T>(uint id) where T : Component => Copies.Find(id) is Mirror.NetworkIdentity i && i != null && i.TryGetComponent<T>(out var found) ? found : null;
        public static ItemBase Item(Patina.Item i) => i is null ? null : Players.Item((ushort)i.Id) ?? Players.Lately((ushort)i.Id);
        public static T Item<T>(Patina.Item i) where T : ItemBase => Item(i) as T;
        public static ItemPickupBase Pickup(Patina.Pickup p) => p is null ? null : Get<ItemPickupBase>(p.Id);
        public static DoorVariant Door(Patina.Door d) => d is null ? null : Map.Part<DoorVariant>(Map.Doors, d.Id);
        public static ElevatorChamber Lift(Patina.Elevator e) => e is null ? null : Map.Part<ElevatorChamber>(Map.Lifts, e.Id);
        public static GeneratorBase Generator(Patina.Generator g) => g is null ? null : Map.Part<GeneratorBase>(Map.Generators, g.Id);
        public static TeslaGate Tesla(Patina.Tesla t) => t is null ? null : Map.Part<TeslaGate>(Map.Teslas, t.Id);
        public static BaseLocker Locker(Patina.Locker l) => l is null ? null : Map.Part<BaseLocker>(Map.Lockers, l.Id);
        public static BreakableGlass Window(Patina.Window w) => w is null ? null : Map.Part<BreakableGlass>(Map.Windows, w.Id);
        public static RoomIdentifier Room(Patina.Room r) => r is null ? null : Copies.Room(r.Id);
        /// <summary>The server counts them in another order.</summary>
        public static PlayerRoles.Faction Faction(Patina.Faction faction)
        {
            switch (faction)
            {
                case Patina.Faction.Scp: return PlayerRoles.Faction.SCP;
                case Patina.Faction.FoundationStaff: return PlayerRoles.Faction.FoundationStaff;
                case Patina.Faction.FoundationEnemy: return PlayerRoles.Faction.FoundationEnemy;
                case Patina.Faction.Flamingos: return PlayerRoles.Faction.Flamingos;
                default: return PlayerRoles.Faction.Unclassified;
            }
        }
        public static Patina.Faction To(PlayerRoles.Faction faction)
        {
            switch (faction)
            {
                case PlayerRoles.Faction.SCP: return Patina.Faction.Scp;
                case PlayerRoles.Faction.FoundationStaff: return Patina.Faction.FoundationStaff;
                case PlayerRoles.Faction.FoundationEnemy: return Patina.Faction.FoundationEnemy;
                case PlayerRoles.Faction.Flamingos: return Patina.Faction.Flamingos;
                default: return Patina.Faction.Unclassified;
            }
        }
        public static Scp079Camera Camera(Patina.Camera c) => c is null ? null : Map.Camera((ushort)c.Id);
        public static BasicRagdoll Ragdoll(Patina.Ragdoll r) => r is null ? null : Get<BasicRagdoll>(r.Id);
        public static EnvironmentalHazard Hazard(Patina.Hazard h) => h is null ? null : Get<EnvironmentalHazard>(h.Id);
        public static T Toy<T>(Patina.Toy t) where T : AdminToyBase => t is null ? null : Get<T>(t.Id);
        /// <summary>Whoever acts on a server without being a player is the server itself.</summary>
        public static ReferenceHub Who(Patina.Player p) => Hub(p) ?? Players.Host;
        public static LockerChamber Chamber(BaseLocker locker, uint number) => locker != null && number < locker.Chambers.Length ? locker.Chambers[number] : null;

        public static Patina.Player To(ReferenceHub hub) => hub == null || hub.netId == 0 ? null : new Patina.Player(hub.netId);
        public static Patina.Player To(LabApi.Features.Wrappers.Player player) => player == null ? null : To(player.ReferenceHub);
        public static List<ReferenceHub> Hubs(IEnumerable<Patina.Player> players)
        {
            var hubs = new List<ReferenceHub>();
            foreach (var p in players) if (Hub(p) is ReferenceHub hub) hubs.Add(hub);
            return hubs;
        }
    }
}
