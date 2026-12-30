// What the game's things look like. The copies have nothing to see, because nobody sees them. But plugins find out from it how large something
// is, and give primitives layers, so that others can look through them.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using AdminToys;
using Interactables.Interobjects.DoorButtons;
using Interactables.Interobjects.DoorUtils;
using InventorySystem.Items.Pickups;
using PlayerRoles.PlayableScps.Scp106;
using VeloxSL.Bridge.Acts;
using VeloxSL.Bridge.Game;
using VeloxSL.Bridge.Server;
using UnityEngine;

namespace VeloxSL.Bridge.Engine
{
    internal static class Looks
    {
        private static ItemPickupBase Pickup(Body body) => World.FindAbove<ItemPickupBase>(body, true) ?? World.FindBelow<ItemPickupBase>(body, true);
        /// <summary>A plugin looks for components of a type. A pickup has one thing to be seen and one to be touched as soon as somebody asks for it.
        /// What moves of a door is a box to be touched, by which plugins know the door when a ray hits it.</summary>
        public static void Wanted(Body body, Type type)
        {
            var seen = typeof(Renderer).IsAssignableFrom(type);
            if (!seen && type != typeof(Collider) && type != typeof(BoxCollider)) return;
            if (Pickup(body) is ItemPickupBase pickup)
            {
                if (pickup.netId == 0) return;
                var on = World.Of<Part>(pickup).Body;
                if (seen ? World.Find<Renderer>(on) == null : World.FindBelow<Collider>(on, true) == null) World.Attach(on, (Component)FormatterServices.GetUninitializedObject(seen ? typeof(MeshRenderer) : typeof(BoxCollider)));
            }
            else if (!seen && World.FindAbove<DoorVariant>(body, true) is DoorVariant door) Leaf(door);
        }

        private static readonly ConditionalWeakTable<DoorVariant, Collider> leaves = new ConditionalWeakTable<DoorVariant, Collider>(), frames = new ConditionalWeakTable<DoorVariant, Collider>();
        private const int DoorLayer = 27;
        /// <summary>What moves of a door.</summary>
        public static Collider Leaf(DoorVariant door)
        {
            if (leaves.TryGetValue(door, out var known) && known != null) return known;
            Transform moves = null;
            foreach (var part in Parts(door.transform, door))
            {
                if (part.gameObject.layer != DoorLayer) continue;
                if (Has<BoxCollider>(part) != null && Has<ButtonVariant>(part) == null) { moves = part; break; }
                // The door itself has the layer as well. Better is what hangs in it.
                if (moves == null || moves == door.transform) moves = part;
            }
            return Remember(leaves, door, Own<BoxCollider>(moves ?? door.transform));
        }
        /// <summary>What a door hangs in. Its boxes are colliders of the door for the game, the rest only belongs to it.</summary>
        public static Collider Frame(DoorVariant door)
        {
            if (frames.TryGetValue(door, out var known) && known != null) return known;
            foreach (var part in Parts(door.transform, door)) if (Has<MeshCollider>(part) is MeshCollider own) return Remember(frames, door, own);
            return Remember(frames, door, Own<MeshCollider>(door.transform));
        }
        /// <summary>The button of a door at a place.</summary>
        public static Collider Button(DoorVariant door, Vector3 at)
        {
            ButtonVariant nearest = null;
            foreach (var button in door.Buttons ?? new ButtonVariant[0])
                if (button != null && (nearest is null || (button.transform.position - at).sqrMagnitude < (nearest.transform.position - at).sqrMagnitude)) nearest = button;
            return nearest is null ? Leaf(door) : Queries.On(nearest);
        }
        private static Collider Remember(ConditionalWeakTable<DoorVariant, Collider> table, DoorVariant door, Collider found)
        {
            table.Remove(door);
            table.Add(door, found);
            return found;
        }
        private static T Has<T>(Transform on) where T : Component => World.Find<T>(World.Of<Body>(on.gameObject));
        private static Collider Own<T>(Transform on) where T : Collider
        {
            if (Has<T>(on) is T own) return own;
            own = (T)FormatterServices.GetUninitializedObject(typeof(T));
            World.Attach(World.Of<Body>(on.gameObject), own);
            return own;
        }
        /// <summary>A door and what hangs below it, but not the doors a checkpoint consists of.</summary>
        private static IEnumerable<Transform> Parts(Transform from, DoorVariant door)
        {
            yield return from;
            for (var i = 0; i < from.childCount; i++)
            {
                var below = from.GetChild(i);
                if (Has<DoorVariant>(below) != null) continue;
                foreach (var part in Parts(below, door)) yield return part;
            }
        }
        /// <summary>The box around a pickup or what moves of a door, as the server has it.</summary>
        public static Bounds? Around(Component part)
        {
            var body = World.Of<Part>(part).Body;
            Mirror.NetworkBehaviour thing = Pickup(body);
            if (thing is null && part is Collider && World.FindAbove<DoorVariant>(body, true) is DoorVariant door && ReferenceEquals(Leaf(door), part)) thing = door;
            if (thing is null || thing.netId == 0) return null;
            var w = Patina.Wire.Args();
            w.UInt(thing.netId);
            var r = Patina.Wire.Ask(Native.Op.Bounds, w);
            if (r.Left == 0 || !r.Bool()) return null;
            var center = r.Vector3();
            return new Bounds(center, r.Vector3());
        }

        /// <summary>The layer of a primitive counts for rays, shots and SCP-106 on the server.</summary>
        public static void Layer(GameObject thing)
        {
            if (Handlers.Quiet || !thing.TryGetComponent<PrimitiveObjectToy>(out var toy) || toy.netId == 0) return;
            Act.Do(Act.SetLayer, w =>
            {
                w.UInt(toy.netId);
                w.Byte((byte)thing.layer);
                w.Bool(Blocks(toy));
            });
        }
        /// <summary>One that a plugin spawns has the layer already.</summary>
        public static void Spawned(PrimitiveObjectToy toy) { if (toy.gameObject.layer != 0) Layer(toy.gameObject); }
        /// <summary>SCP-106 goes through boxes of glass, unless a patch says otherwise.</summary>
        private static bool Blocks(PrimitiveObjectToy toy)
        {
            if (!Patched.Is(typeof(Scp106MovementModule), nameof(Scp106MovementModule.GetSlowdownFromCollider))) return false;
            var own = toy.GetComponentInChildren<Collider>(true) ?? toy.gameObject.AddComponent<BoxCollider>();
            Scp106MovementModule.GetSlowdownFromCollider(own, out var passes);
            return !passes;
        }
    }

#if !V14
    [On(typeof(Effects.Outlines.OutlineEffectExtensions))]
    internal static class OutlinePatches
    {
        /// <summary>The game asks this for everybody and everybody else in every frame. Hardly anybody ever has an outline, and going through an empty
        /// sorted list costs more than the rest of the question.</summary>
        [Replace] static bool CanSeeAnyOutline(ReferenceHub hub, ReferenceHub targetPlayer)
        {
            if (!(targetPlayer.roleManager.CurrentRole is PlayerRoles.FirstPersonControl.IFpcRole role)) return false;
            var outlines = role.FpcModule.CharacterModelInstance.OutlineController;
            if (outlines._activeOutlines.Count == 0) return false;
            foreach (var effect in outlines._activeOutlines) if (effect.IsVisibleFor(outlines, hub)) return true;
            return false;
        }
    }
#endif
}
