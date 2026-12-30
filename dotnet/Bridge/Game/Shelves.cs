// What lies in the chambers of lockers.
//
// Most of it only becomes an object when somebody opens the chamber. In the game it is there before, without a number, and plugins
// find it in the chamber, take it out or put something in. So the copies have it as well.
using System;
using System.Collections.Generic;
using InventorySystem.Items.Firearms.Ammo;
using InventorySystem.Items.Pickups;
using MapGeneration.Distributors;
using VeloxSL.Bridge.Acts;
using VeloxSL.Bridge.Engine;
using Object = UnityEngine.Object;
using Quaternion = UnityEngine.Quaternion;
using Transform = UnityEngine.Transform;
using Vector3 = UnityEngine.Vector3;

namespace VeloxSL.Bridge.Game
{
    internal static class Shelves
    {
        private sealed class Shelf
        {
            public uint Number;
            public LockerChamber Chamber;
            /// <summary>What the server knows to be there: objects, and what waits for the door to open by its serial.</summary>
            public readonly HashSet<ItemPickupBase> Known = new HashSet<ItemPickupBase>(ReferenceComparer.Instance);
            public readonly Dictionary<ushort, ItemPickupBase> Waiting = new Dictionary<ushort, ItemPickupBase>();
        }
        private static readonly Dictionary<uint, Shelf> shelves = new Dictionary<uint, Shelf>();

        public static void Reset() { shelves.Clear(); all = new Shelf[0]; made.Clear(); }
        /// <summary>A plugin takes a locker away that it had added to the map.</summary>
        public static void Forget(BaseLocker locker)
        {
            foreach (var pair in new List<KeyValuePair<uint, Shelf>>(shelves)) if (Array.IndexOf(locker.Chambers, pair.Value.Chamber) >= 0) shelves.Remove(pair.Key);
            all = new Shelf[0];
        }
        /// <summary>What is to be in a locker that a plugin adds. The server fills it in its first frame, like the game.</summary>
        public static void Stock(uint id, Locker locker) => Act.Do(Act.Stock, w =>
        {
            w.UInt(id);
            w.UInt((uint)locker.Loot.Length);
            foreach (var loot in locker.Loot) { w.Int((int)loot.TargetItem); w.Int(loot.RemainingUses); w.Int(loot.MaxPerChamber); w.Int(loot.ProbabilityPoints); w.Int(loot.MinPerChamber); }
            w.Int(locker.MinChambersToFill); w.Int(locker.MaxChambersToFill);
            w.UInt((uint)locker.Chambers.Length);
            foreach (var chamber in locker.Chambers)
            {
                var accepted = chamber.AcceptableItems ?? Array.Empty<ItemType>();
                w.UInt((uint)accepted.Length);
                foreach (var item in accepted) w.Int((int)item);
            }
        });

        public static ItemPickupBase With(ushort serial)
        {
            foreach (var shelf in shelves.Values) if (shelf.Waiting.TryGetValue(serial, out var item) && item != null) return item;
            return null;
        }
        /// <summary>The copy of something that waited in a chamber until now.</summary>
        public static Mirror.NetworkIdentity Take(ushort serial)
        {
            if (serial == 0) return null;
            foreach (var shelf in shelves.Values)
            {
                if (!shelf.Waiting.TryGetValue(serial, out var item)) continue;
                shelf.Waiting.Remove(serial);
                shelf.Chamber.ToBeSpawned.Remove(item);
                if (item == null) return null;
                shelf.Known.Add(item);
                Keep(item, false);
                return item.netIdentity;
            }
            return null;
        }

        public static void News(ref Patina.Reader r, Queue<Action> todo)
        {
            for (var count = r.UInt(); count > 0; count--)
            {
                var number = r.UInt();
                var objects = new uint[r.UInt()];
                for (var i = 0; i < objects.Length; i++) objects[i] = r.UInt();
                var waiting = new (ushort Serial, ItemType Kind, ushort Rounds)[r.UInt()];
                for (var i = 0; i < waiting.Length; i++) waiting[i] = ((ushort)r.UInt(), (ItemType)(sbyte)r.Byte(), (ushort)r.UInt());
                todo.Enqueue(() => Show(number, objects, waiting));
            }
        }
        private static void Show(uint number, uint[] objects, (ushort Serial, ItemType Kind, ushort Rounds)[] waiting)
        {
            if (!shelves.TryGetValue(number, out var shelf))
            {
                if (!(Map.Part<BaseLocker>(Map.Lockers, number >> 8) is BaseLocker locker) || (number & 255) >= locker.Chambers.Length) return;
                shelves[number] = shelf = new Shelf { Number = number, Chamber = locker.Chambers[number & 255] };
            }
            else Look(shelf);
            var (content, later) = (shelf.Chamber.Content, shelf.Chamber.ToBeSpawned);
            foreach (var serial in new List<ushort>(shelf.Waiting.Keys))
            {
                if (Array.Exists(waiting, w => w.Serial == serial)) continue;
                var item = shelf.Waiting[serial];
                shelf.Waiting.Remove(serial);
                later.Remove(item);
                content.Remove(item);
                if (item != null && item.netId == 0) Object.Destroy(item.gameObject);
            }
            foreach (var (serial, kind, rounds) in waiting)
            {
                var place = shelf.Chamber.Spawnpoint;
                if (shelf.Waiting.ContainsKey(serial) || place == null || !(Make(kind, serial, place.position, place.rotation, place, rounds) is ItemPickupBase item)) continue;
                shelf.Waiting[serial] = item;
                content.Add(item);
                later.Add(item);
            }
            var now = new HashSet<ItemPickupBase>(ReferenceComparer.Instance);
            foreach (var id in objects) if (Copies.Find(id)?.GetComponent<ItemPickupBase>() is ItemPickupBase item && item != null) now.Add(item);
            foreach (var item in shelf.Known) if (!now.Contains(item)) content.Remove(item);
            foreach (var item in now) if (!content.Contains(item)) content.Add(item);
            shelf.Known.Clear();
            shelf.Known.UnionWith(now);
        }
        /// <summary>Something the players only get later. What is in a chamber until then cannot be taken.</summary>
        public static ItemPickupBase Make(ItemType kind, ushort serial, Vector3 position, Quaternion rotation, Transform chamber, ushort rounds)
        {
            if (!InventorySystem.InventoryItemLoader.AvailableItems.TryGetValue(kind, out var template) || template.PickupDropModel == null) return null;
            var item = Object.Instantiate(template.PickupDropModel, position, rotation);
            if (chamber != null) item.transform.SetParent(chamber, true);
            item.Info = new PickupSyncInfo(kind, template.Weight, serial, chamber != null);
            if (rounds != 0 && item is AmmoPickup ammo) ammo.SavedAmmo = rounds;
            made[item] = Now(item);
            World.StartNow(World.Of<Body>(item.gameObject));
            return item;
        }
        /// <summary>What they were like at first.</summary>
        private static readonly Dictionary<ItemPickupBase, (float Weight, bool Locked, ushort Rounds)> made = new Dictionary<ItemPickupBase, (float, bool, ushort)>(ReferenceComparer.Instance);
        private static (float Weight, bool Locked, ushort Rounds) Now(ItemPickupBase item) => (item.Info.WeightKg, item.Info.Locked, item is AmmoPickup ammo ? ammo.SavedAmmo : (ushort)0);
        /// <summary>The players get it now. What a plugin made of it stays.</summary>
        public static void Keep(ItemPickupBase item, bool locks)
        {
            var now = Now(item);
            if (made.TryGetValue(item, out var before) && made.Remove(item) && before.Equals(now)) return;
            Copies.Then(() =>
            {
                if (!Pickups.There(item)) return;
                var info = item.Info;
                info.WeightKg = now.Weight;
                if (locks) info.Locked = now.Locked;
                item.NetworkInfo = info;
                if (item is AmmoPickup ammo) ammo.NetworkSavedAmmo = now.Rounds;
            });
        }

        /// <summary>What is found while the copies change has to wait until they are done.</summary>
        private static void Tell(uint act, Action<Patina.Writer> args)
        {
            if (Handlers.Quiet) Copies.Then(() => Act.Do(act, args));
            else Act.Do(act, args);
        }
        /// <summary>Finds what plugins put into chambers or took out of them.</summary>
        public static void Look() { foreach (var shelf in All()) Look(shelf); }
        public static void Look(BaseLocker locker) { foreach (var shelf in All()) if (Array.IndexOf(locker.Chambers, shelf.Chamber) >= 0) Look(shelf); }
        private static Shelf[] all = new Shelf[0];
        /// <summary>All of them, for every frame. New ones can come while somebody goes through them.</summary>
        private static Shelf[] All()
        {
            if (all.Length != shelves.Count) { all = new Shelf[shelves.Count]; shelves.Values.CopyTo(all, 0); }
            return all;
        }
        private static void Look(Shelf shelf)
        {
            var (content, later) = (shelf.Chamber.Content, shelf.Chamber.ToBeSpawned);
            if (later.Count == shelf.Waiting.Count && content.Count == shelf.Known.Count + shelf.Waiting.Count)
            {
                // As good as always nothing happened.
                var same = true;
                foreach (var item in later) same &= item is object && item != null && shelf.Waiting.TryGetValue(item.Info.Serial, out var known) && ReferenceEquals(known, item);
                foreach (var item in content) same &= item is object && (shelf.Known.Contains(item) || later.Contains(item));
                if (same) return;
            }
            Changed(shelf, content, later);
        }
        private static void Changed(Shelf shelf, List<ItemPickupBase> content, List<ItemPickupBase> later)
        {
            var (locker, chamber) = (shelf.Number >> 8, shelf.Number & 255);
            foreach (var pair in new List<KeyValuePair<ushort, ItemPickupBase>>(shelf.Waiting))
            {
                if (pair.Value != null && later.Contains(pair.Value)) continue;
                shelf.Waiting.Remove(pair.Key);
                later.Remove(pair.Value);
                if (pair.Value == null) content.Remove(pair.Value);
                var serial = pair.Key;
                Tell(Act.Unshelve, w => { w.UInt(locker); w.UInt(chamber); w.UInt(serial); });
            }
            foreach (var item in new List<ItemPickupBase>(later))
            {
                if (item == null || item.netId != 0 || shelf.Waiting.ContainsValue(item)) continue;
                if (item.Info.Serial == 0 || shelf.Waiting.ContainsKey(item.Info.Serial))
                {
                    var info = item.Info;
                    info.Serial = (ushort)Patina.Server.NextSerial;
                    item.Info = info;
                }
                shelf.Waiting[item.Info.Serial] = item;
                Tell(Act.Shelve, w =>
                {
                    w.UInt(locker); w.UInt(chamber); w.Bool(false); w.Bool(true);
                    w.Byte((byte)(sbyte)item.Info.ItemId); w.UInt(item.Info.Serial); w.UInt((item as AmmoPickup)?.SavedAmmo ?? 0);
                });
            }
            foreach (var item in new List<ItemPickupBase>(content))
            {
                if (item == null || item.netId == 0 || !shelf.Known.Add(item)) continue;
                Tell(Act.Shelve, w => { w.UInt(locker); w.UInt(chamber); w.Bool(true); w.UInt(item.netId); w.Bool(false); });
            }
            shelf.Known.RemoveWhere(item => item == null);
            content.RemoveAll(item => item == null);
        }
    }
}
