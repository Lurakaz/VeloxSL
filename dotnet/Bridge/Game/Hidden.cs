// The items of the map that lie behind doors nobody has opened yet, as in the armories.
//
// The clients only get them when somebody opens the door. In the game they are there before, without a number, and plugins find them
// among all others, move them or take them away. So the copies have them as well.
using System;
using System.Collections.Generic;
using InventorySystem.Items.Pickups;
using UnityEngine;
using VeloxSL.Bridge.Acts;
using Object = UnityEngine.Object;

namespace VeloxSL.Bridge.Game
{
    internal static class Hidden
    {
        private sealed class Thing
        {
            public ItemPickupBase Item;
            public Vector3 Position;
            public Quaternion Rotation;
        }
        /// <summary>By the serials they have until the door opens.</summary>
        private static readonly Dictionary<ushort, Thing> known = new Dictionary<ushort, Thing>();
        private static readonly List<ushort> changed = new List<ushort>();

        public static void Reset() => known.Clear();
        public static ItemPickupBase With(ushort serial) => known.TryGetValue(serial, out var thing) && thing.Item != null ? thing.Item : null;

        public static void News(ref Patina.Reader r, Queue<Action> todo)
        {
            for (var count = r.UInt(); count > 0; count--)
            {
                var serial = (ushort)r.UInt(); var kind = (ItemType)(sbyte)r.Byte(); var position = r.Vector3(); var rotation = r.Quaternion();
                todo.Enqueue(() => Show(serial, kind, position, rotation));
            }
            for (var count = r.UInt(); count > 0; count--)
            {
                var serial = (ushort)r.UInt();
                todo.Enqueue(() =>
                {
                    if (!known.TryGetValue(serial, out var thing)) return;
                    known.Remove(serial);
                    if (thing.Item != null && thing.Item.netId == 0) Object.Destroy(thing.Item.gameObject);
                });
            }
        }
        private static void Show(ushort serial, ItemType kind, Vector3 position, Quaternion rotation)
        {
            if (known.ContainsKey(serial) || !(Shelves.Make(kind, serial, position, rotation, null, 0) is ItemPickupBase item)) return;
            known[serial] = new Thing { Item = item, Position = item.transform.position, Rotation = item.transform.rotation };
        }
        /// <summary>The copy of something that has waited until now.</summary>
        public static Mirror.NetworkIdentity Take(ushort serial)
        {
            if (!known.TryGetValue(serial, out var thing)) return null;
            known.Remove(serial);
            if (thing.Item == null) return null;
            Shelves.Keep(thing.Item, true);
            return thing.Item.netIdentity;
        }

        /// <summary>Finds what plugins did to them.</summary>
        public static void Look()
        {
            foreach (var pair in known)
            {
                var thing = pair.Value;
                // Of what a plugin has let the players have at once the server knows already.
                if (thing.Item == null || thing.Item.netId != 0) { changed.Add(pair.Key); continue; }
                var place = thing.Item.transform;
                var (position, rotation) = (place.position, place.rotation);
                if (position.Equals(thing.Position) && rotation.Equals(thing.Rotation)) continue;
                (thing.Position, thing.Rotation) = (position, rotation);
                changed.Add(pair.Key);
            }
            if (changed.Count == 0) return;
            foreach (var serial in changed)
            {
                if (!known.TryGetValue(serial, out var thing)) continue;
                var there = thing.Item != null && thing.Item.netId == 0;
                if (!there) known.Remove(serial);
                Act.Do(Act.Hidden, w =>
                {
                    w.UInt(serial);
                    w.Bool(there);
                    if (there) { w.Vector3(thing.Position); w.Quaternion(thing.Rotation); }
                });
            }
            changed.Clear();
        }
    }
}
