// Doors, lifts, generators, lockers, SCP-914 and everything else that is built into the facility.
using System;
using System.Linq;
using AdminToys;
using Interactables.Interobjects;
using Interactables.Interobjects.DoorUtils;
using InventorySystem.Items.Pickups;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Events.Arguments.Scp914Events;
using LabApi.Events.Arguments.ServerEvents;
using LabApi.Events.Handlers;
using MapGeneration.Distributors;
using Scp914;
using VeloxSL.Bridge.Game;
using UnityEngine;
using P = Patina;

namespace VeloxSL.Bridge.Events
{
    internal static partial class Table
    {
        private static void Places()
        {
            Before(PlayerEvents.InteractingDoor, (P.PlayerInteractingDoor e) => new(Of.Hub(e.Player), Of.Door(e.Door), e.CanOpen), (a, e) => e.CanOpen = a.CanOpen);
            After(PlayerEvents.InteractedDoor, (P.PlayerInteractedDoor e) => new(Of.Hub(e.Player), Of.Door(e.Door), e.CanOpen));
            Before(PlayerEvents.InteractingElevator, (P.PlayerInteractingElevator e) => new(Of.Hub(e.Player), Of.Lift(e.Elevator), Map.Panel(e.Player, e.Elevator)));
            After(PlayerEvents.InteractedElevator, (P.PlayerInteractedElevator e) => new(Of.Hub(e.Player), Of.Lift(e.Elevator), Map.Panel(e.Player, e.Elevator)));
            // The game does not tell of those with the clothes of the staff, and not of drawers.
            Before(PlayerEvents.InteractingLocker, (P.PlayerInteractingLocker e) =>
                Of.Locker(e.Locker) is Locker locker && Of.Chamber(locker, (uint)e.Chamber) is LockerChamber chamber ? new(Of.Hub(e.Player), locker, chamber, e.CanOpen) : null, (a, e) => e.CanOpen = a.CanOpen);
            After(PlayerEvents.InteractedLocker, (P.PlayerInteractedLocker e) =>
                Of.Locker(e.Locker) is Locker locker && Of.Chamber(locker, (uint)e.Chamber) is LockerChamber chamber ? new(Of.Hub(e.Player), locker, chamber, e.CanOpen) : null);
            Before(PlayerEvents.InteractingGenerator, (P.PlayerInteractingGenerator e) => new(Of.Hub(e.Player), Of.Generator(e.Generator), Button(e.Lever)));
            After(PlayerEvents.InteractedGenerator, (P.PlayerInteractedGenerator e) => new(Of.Hub(e.Player), Of.Generator(e.Generator), Button(e.Lever)));
            Before(PlayerEvents.UnlockingGenerator, (P.PlayerUnlockingGenerator e) => new(Of.Hub(e.Player), Of.Generator(e.Generator), e.CanOpen), (a, e) => e.CanOpen = a.CanOpen);
            After(PlayerEvents.UnlockedGenerator, (P.PlayerUnlockedGenerator e) => new(Of.Hub(e.Player), Of.Generator(e.Generator)));
            Before(PlayerEvents.OpeningGenerator, (P.PlayerOpeningGenerator e) => new(Of.Hub(e.Player), Of.Generator(e.Generator)), (a, e) => { if (a.PlayDeniedAnimation) Give(w => w.Bool(true)); });
            After(PlayerEvents.OpenedGenerator, (P.PlayerOpenedGenerator e) => new(Of.Hub(e.Player), Of.Generator(e.Generator)));
            Before(PlayerEvents.ClosingGenerator, (P.PlayerClosingGenerator e) => new(Of.Hub(e.Player), Of.Generator(e.Generator)), (a, e) => { if (a.PlayDeniedAnimation) Give(w => w.Bool(true)); });
            After(PlayerEvents.ClosedGenerator, (P.PlayerClosedGenerator e) => new(Of.Hub(e.Player), Of.Generator(e.Generator)));
            Before(PlayerEvents.ActivatingGenerator, (P.PlayerActivatingGenerator e) => new(Of.Hub(e.Player), Of.Generator(e.Generator)));
            After(PlayerEvents.ActivatedGenerator, (P.PlayerActivatedGenerator e) => new(Of.Hub(e.Player), Of.Generator(e.Generator)));
            Before(PlayerEvents.DeactivatingGenerator, (P.PlayerDeactivatingGenerator e) => new(Of.Hub(e.Player), Of.Generator(e.Generator)));
            After(PlayerEvents.DeactivatedGenerator, (P.PlayerDeactivatedGenerator e) => new(Of.Hub(e.Player), Of.Generator(e.Generator)));
            Before(ServerEvents.GeneratorActivating, (P.GeneratorEngaging e) => new(Of.Generator(e.Generator)));
            After(ServerEvents.GeneratorActivated, (P.GeneratorEngaged e) => new(Of.Generator(e.Generator)));
            // A toy has events of its own, which the plugin that made it listens to. They come before those of LabAPI.
            Before(PlayerEvents.SearchingToy, (P.PlayerInteractingToy e) => Of.Toy<InvisibleInteractableToy>(e.Toy) is InvisibleInteractableToy toy && toy.InteractionDuration > 0 ? new(Of.Hub(e.Player), toy) : null,
                (a, e) => { if (a.IsAllowed) Own(a.Interactable.Base.OnSearching, e.Player); });
            Also<P.PlayerInteractingToy>(() => true);
            Add<P.PlayerInteractedToy>(e =>
            {
                if (!(Of.Toy<InvisibleInteractableToy>(e.Toy) is InvisibleInteractableToy toy)) return;
                if (toy.InteractionDuration > 0)
                {
                    Own(toy.OnSearched, e.Player);
                    PlayerEvents.OnSearchedToy(new(Of.Hub(e.Player), toy));
                }
                else
                {
                    Own(toy.OnInteracted, e.Player);
                    PlayerEvents.OnInteractedToy(new(Of.Hub(e.Player), toy));
                }
            }, PlayerEvents.InteractedToy, PlayerEvents.SearchedToy);
            Also<P.PlayerInteractedToy>(() => true);
            Add<P.PlayerAbortedToy>(e =>
            {
                if (!(Of.Toy<InvisibleInteractableToy>(e.Toy) is InvisibleInteractableToy toy)) return;
                Own(toy.OnSearchAborted, e.Player);
                PlayerEvents.OnSearchToyAborted(new(Of.Hub(e.Player), toy));
            }, PlayerEvents.SearchToyAborted);
            Also<P.PlayerAbortedToy>(() => true);
            Before(PlayerEvents.TriggeringTesla, (P.TeslaTriggering e) => new(Of.Hub(e.Player), Of.Tesla(e.Tesla)));
            After(PlayerEvents.TriggeredTesla, (P.TeslaTriggered e) => new(Of.Hub(e.Player), Of.Tesla(e.Tesla)));
            Before(PlayerEvents.InteractingWarheadLever, (P.PlayerUsingWarheadLever e) => new(Of.Hub(e.Player), e.Enabled), (a, e) => e.Enabled = a.Enabled);
            After(PlayerEvents.InteractedWarheadLever, (P.PlayerUsedWarheadLever e) => new(Of.Hub(e.Player), e.Enabled));
#if !V14
            Before(PlayerEvents.UnlockingWarheadButton, (P.PlayerUnlockingWarhead e) => new(Of.Hub(e.Player), e.CanOpen), (a, e) => e.CanOpen = a.CanOpen);
#else
            // There it is refused from the start without the rights, and nothing else says so.
            Before(PlayerEvents.UnlockingWarheadButton, (P.PlayerUnlockingWarhead e) => { e.Allowed = e.CanOpen; return new(Of.Hub(e.Player)); }, (a, e) => (e.CanOpen, e.Allowed) = (a.IsAllowed, true));
#endif
            After(PlayerEvents.UnlockedWarheadButton, (P.PlayerUnlockedWarhead e) => new(Of.Hub(e.Player)));

#if !V14
            Before(PlayerEvents.DoorDamaging, (P.DoorDamaging e) => new(Of.Door(e.Door), e.Amount, Force(Extra, out var hub), hub), (a, e) =>
            {
                e.Amount = a.Damage;
                if (a.DamageType != Force(Extra, out _)) Give(w => w.Byte((byte)a.DamageType));
            });
#else
            Before(ServerEvents.DoorDamaging, (P.DoorDamaging e) => new(Of.Door(e.Door), e.Amount, Force(Extra, out _)), (a, e) =>
            {
                e.Amount = a.Damage;
                if (a.DamageType != Force(Extra, out _)) Give(w => w.Byte((byte)a.DamageType));
            });
#endif
#if !V14
            After(PlayerEvents.DoorDamaged, (P.DoorDamaged e) => new(Of.Door(e.Door), e.Amount, Force(Extra, out var hub), hub));
#else
            After(ServerEvents.DoorDamaged, (P.DoorDamaged e) => new(Of.Door(e.Door), e.Amount, Force(Extra, out _)));
#endif
            Before(ServerEvents.DoorRepairing, (P.DoorRepairing e) => new(Of.Door(e.Door), (Of.Door(e.Door) as BreakableDoor)?.MaxHealth ?? 0), (a, e) =>
            {
                if (a.RemainingHealth != ((Of.Door(e.Door) as BreakableDoor)?.MaxHealth ?? 0)) Give(w => w.Float(a.RemainingHealth));
            });
            After(ServerEvents.DoorRepaired, (P.DoorRepaired e) => new(Of.Door(e.Door), (Of.Door(e.Door) as BreakableDoor)?.RemainingHealth ?? 0));
            Add<P.DoorLockChanged>(e =>
            {
                var door = Of.Door(e.Door);
                if (door == null) return;
                ServerEvents.OnDoorLockChanged(new(door, (ushort)e.Old, (ushort)e.Locks));
            }, ServerEvents.DoorLockChanged);
            After(ServerEvents.ElevatorSequenceChanged, (P.ElevatorChanged e) => new(Of.Lift(e.Elevator), (ElevatorChamber.ElevatorSequence)(int)e.Old, (ElevatorChamber.ElevatorSequence)(int)e.Sequence));
            After(ServerEvents.RoomLightChanged, (P.RoomLightsChanged e) => new(Of.Room(e.Room), e.On));
            After(ServerEvents.RoomColorChanged, (P.RoomColorChanged e) => new(Of.Room(e.Room), e.Color ?? Color.white));

            Before(Scp914Events.Activating, (P.Scp914Activating e) => new((Scp914KnobSetting)(int)e.Knob, Of.Hub(e.Player)), (a, e) => e.Knob = (P.KnobSetting)(int)a.KnobSetting);
            After(Scp914Events.Activated, (P.Scp914Activated e) => new((Scp914KnobSetting)(int)e.Knob, Of.Hub(e.Player)));
            Before(Scp914Events.KnobChanging, (P.Scp914KnobChanging e) => new((Scp914KnobSetting)(int)e.Old, (Scp914KnobSetting)(int)e.Knob, Of.Hub(e.Player)), (a, e) => e.Knob = (P.KnobSetting)(int)a.KnobSetting);
            After(Scp914Events.KnobChanged, (P.Scp914KnobChanged e) => new((Scp914KnobSetting)(int)e.Old, (Scp914KnobSetting)(int)e.Knob, Of.Hub(e.Player)));
            Before(Scp914Events.ProcessingPickup, (P.Scp914ProcessingPickup e) => Of.Pickup(e.Pickup) is ItemPickupBase pickup ? new(e.Position, (Scp914KnobSetting)(int)e.Knob, pickup) : null, (a, e) =>
            {
                e.Position = a.NewPosition;
                if (e.Allowed && Scp914Upgrader.OnPickupUpgraded != null) Handlers.ToPlugins(Scp914Upgrader.OnPickupUpgraded, a.Pickup.Base, a.KnobSetting);
                if (e.Allowed && Acts.Recipes.Upgrade(a.Pickup.Base, a.KnobSetting, a.NewPosition)) e.Allowed = false;
                else if ((int)a.KnobSetting != (int)e.Knob) Give(w => w.Byte((byte)a.KnobSetting));
            });
            Also<P.Scp914ProcessingPickup>(() => Acts.Recipes.Any);
            Also<P.Scp914ProcessingPickup>(() => Scp914Upgrader.OnPickupUpgraded);
            Add<P.Scp914ProcessedPickup>(e =>
            {
                var pickup = e.Pickups.Count > 0 ? Of.Pickup(e.Pickups[0]) : null;
                Scp914Events.OnProcessedPickup(new((ItemType)(int)e.Old, More((ref P.Reader r) => r.Vector3()), (Scp914KnobSetting)(int)e.Knob, pickup));
            }, Scp914Events.ProcessedPickup);
            Before(Scp914Events.ProcessingPlayer, (P.Scp914ProcessingPlayer e) => new(e.Position, (Scp914KnobSetting)(int)e.Knob, Of.Hub(e.Player)), (a, e) =>
            {
                if ((int)a.KnobSetting != (int)e.Knob || a.NewPosition != (Vector3)e.Position) Give(w => { w.Byte((byte)a.KnobSetting); w.Vector3(a.NewPosition); });
            });
            After(Scp914Events.ProcessedPlayer, (P.Scp914ProcessedPlayer e) => new(Of.Hub(e.Player)?.transform.position ?? Vector3.zero, (Scp914KnobSetting)(int)e.Knob, Of.Hub(e.Player)));
            Before(Scp914Events.ProcessingInventoryItem, (P.Scp914ProcessingItem e) => new(Of.Item(e.Item), (Scp914KnobSetting)(int)e.Knob, Of.Hub(e.Player)), (a, e) =>
            {
                if (e.Allowed && Scp914Upgrader.OnInventoryItemUpgraded != null) Handlers.ToPlugins(Scp914Upgrader.OnInventoryItemUpgraded, a.Item.Base, a.KnobSetting);
                if (e.Allowed && Acts.Recipes.Upgrade(a.Item.Base, a.KnobSetting, a.Player.ReferenceHub)) e.Allowed = false;
                else if ((int)a.KnobSetting != (int)e.Knob) Give(w => w.Byte((byte)a.KnobSetting));
            });
            Also<P.Scp914ProcessingItem>(() => Acts.Recipes.Any);
            Also<P.Scp914ProcessingItem>(() => Scp914Upgrader.OnInventoryItemUpgraded);
            // What went in is gone by then.
            Raise<P.Scp914ProcessedPickup>(() => Scp914Upgrader.OnUpgraded, e => With(new Scp914Result(default(ItemPickupBase), Array.Empty<InventorySystem.Items.ItemBase>(), e.Pickups.Select(p => Of.Pickup(p)).Where(p => p != null).ToArray()), (Scp914KnobSetting)(int)e.Knob));
            Raise<P.Scp914ProcessedItem>(() => Scp914Upgrader.OnUpgraded, e => With(new Scp914Result(default(InventorySystem.Items.ItemBase), Of.Item(e.Item) is InventorySystem.Items.ItemBase made ? new[] { made } : Array.Empty<InventorySystem.Items.ItemBase>(), Array.Empty<ItemPickupBase>()), (Scp914KnobSetting)(int)e.Knob));
            After(Scp914Events.ProcessedInventoryItem, (P.Scp914ProcessedItem e) => Of.Item(e.Item) is InventorySystem.Items.ItemBase item ? new((ItemType)(int)e.Old, item, (Scp914KnobSetting)(int)e.Knob, Of.Hub(e.Player)) : null);
        }
        private static void Own(Action<ReferenceHub> handlers, P.Player player)
        {
            foreach (var handler in handlers?.GetInvocationList() ?? new Delegate[0])
                try { ((Action<ReferenceHub>)handler)(Of.Hub(player)); }
                catch (Exception e) { Log.Write(Log.Error, handler.Method.DeclaringType?.FullName + "." + handler.Method.Name + " failed: " + e); }
        }
        /// <summary>What of a generator somebody uses. The server adds the number, because 14.2.9 has one more.</summary>
        private static Scp079Generator.GeneratorColliderId Button(bool lever) => (Scp079Generator.GeneratorColliderId)More((ref P.Reader r) => r.Byte(), (byte)(lever ? 1 : 0));
        /// <summary>What damages a door, and who.</summary>
        private static unsafe DoorDamageType Force(byte[] extra, out ReferenceHub hub)
        {
            hub = null;
            if (extra == null) return DoorDamageType.None;
            fixed (byte* data = extra)
            {
                var r = new P.Reader(data, extra.Length);
                var kind = (DoorDamageType)r.Byte();
                if (r.Bool()) hub = Copies.Hub(r.UInt());
                return kind;
            }
        }
    }
}
