// Rays, spheres and other shapes. The server knows the shapes, the copies here only have to say whose they are.
using System;
using System.Collections.Generic;
using Interactables.Interobjects;
using Interactables.Interobjects.DoorUtils;
using MapGeneration.Distributors;
using Patina;
using VeloxSL.Bridge.Events;
using VeloxSL.Bridge.Game;
using VeloxSL.Bridge.Server;
using UnityEngine;
using Ray = UnityEngine.Ray;
using Quaternion = UnityEngine.Quaternion;
using Vector3 = UnityEngine.Vector3;

namespace VeloxSL.Bridge.Engine
{
    internal static class Queries
    {
        private static Collider everything;
        /// <summary>A collider of whatever the server means. Walls belong to their room.</summary>
        public static Collider Whose(byte kind, uint id, Vector3 at)
        {
            Component thing = null;
            switch (kind)
            {
                case 0: if (MapGeneration.RoomUtils.TryGetRoom(at, out var room)) return Walls(room); break;
                case 1: thing = Copies.Hub(id); break;
                case 2: thing = Of.Get<InventorySystem.Items.Pickups.ItemPickupBase>(id); break;
                case 3: if (Of.Door(new Patina.Door(id)) is DoorVariant door) return Looks.Leaf(door); break;
                case 4: thing = Of.Window(new Patina.Window(id)); break;
                case 5: thing = Of.Locker(new Patina.Locker(id & 0xFFFFFF)) is BaseLocker locker ? (id >> 24) < locker.Chambers.Length ? (Component)locker.Chambers[id >> 24] : locker : null; break;
                case 6: thing = Of.Lift(new Patina.Elevator(id)); break;
                case 7: thing = Copies.Find(id); break;
                case 8: if (Of.Door(new Patina.Door(id)) is DoorVariant around) return Looks.Frame(around); break;
                case 9: if (Of.Door(new Patina.Door(id)) is DoorVariant with) return Looks.Button(with, at); break;
            }
            if (thing == null)
            {
                if (everything == null) everything = new GameObject("Facility").AddComponent<BoxCollider>();
                return everything;
            }
            return On(thing);
        }
        private static readonly Dictionary<MapGeneration.RoomIdentifier, Collider> walls = new Dictionary<MapGeneration.RoomIdentifier, Collider>(ReferenceComparer.Instance);
        private static Collider Walls(MapGeneration.RoomIdentifier room)
        {
            if (walls.TryGetValue(room, out var known) && known != null) return known;
            // The rooms of rounds that are over.
            foreach (var one in new List<MapGeneration.RoomIdentifier>(walls.Keys)) if (one == null) walls.Remove(one);
            known = room.GetComponent<Collider>();
            return walls[room] = known != null ? known : room.gameObject.AddComponent<BoxCollider>();
        }
        /// <summary>Stands for a collider nobody asked for yet. The hit says what it is.</summary>
        private static readonly EntityId unasked = Unasked();
        private static unsafe EntityId Unasked() { EntityId entity = default; *(int*)&entity = 1; return entity; }
        private static RaycastHit Hit(ref Reader r)
        {
            var kind = r.Byte(); var id = r.UInt(); var at = r.Vector3(); var normal = r.Vector3(); var far = r.Float();
            return new RaycastHit { m_Point = at, m_Normal = normal, m_Distance = far, m_Collider = unasked, m_FaceID = id, m_UV = new Vector2(kind, 0) };
        }
        /// <summary>The collider of a hit.</summary>
        public static Collider Touched(ref RaycastHit hit)
        {
            if (hit.m_Collider != unasked) return UnityEngine.Object.FindObjectFromInstanceID(hit.m_Collider) as Collider;
            var found = Whose((byte)hit.m_UV.x, hit.m_FaceID, hit.m_Point);
            hit.m_Collider = Number(found);
            return found;
        }
#if V14
        private static int Number(Collider of) => of.GetInstanceID();
#else
        private static EntityId Number(Collider of) => of.GetEntityId();
#endif
        private static Reader Ask(Ray ray, float distance, int mask, QueryTriggerInteraction triggers, bool all)
        {
            var w = Wire.Args();
            w.Vector3(ray.origin); w.Vector3(ray.direction);
            w.Float(float.IsPositiveInfinity(distance) ? 10000 : distance);
            w.UInt((uint)mask);
            w.Bool(triggers != QueryTriggerInteraction.Ignore);
            w.Bool(all);
            return Wire.Ask(Native.Op.Ray, w);
        }
        /// <summary>The first thing a ray hits.</summary>
        public static bool First(Ray ray, float distance, int mask, QueryTriggerInteraction triggers, ref RaycastHit hit)
        {
            var r = Ask(ray, distance, mask, triggers, false);
            if (r.Left == 0 || r.UInt() == 0) return false;
            hit = Hit(ref r);
            return true;
        }
        /// <summary>The collider plugins know a player or a pickup by.</summary>
        public static Collider On(Component thing)
        {
            var own = thing.GetComponentInChildren<Collider>(true);
            return own != null ? own : thing.gameObject.AddComponent<BoxCollider>();
        }
        /// <summary>Everything a ray hits.</summary>
        public static List<RaycastHit> Cast(Ray ray, float distance, int mask, QueryTriggerInteraction triggers)
        {
            var r = Ask(ray, distance, mask, triggers, true);
            var hits = new List<RaycastHit>();
            for (var count = r.Left > 0 ? r.UInt() : 0; count > 0; count--) hits.Add(Hit(ref r));
            return hits;
        }
        /// <summary>A ball, a capsule or a box, as the server takes it.</summary>
        public readonly struct Form
        {
            private readonly bool box;
            private readonly Vector3 a, b;
            private readonly float radius;
            private readonly Quaternion turned;
            private Form(bool box, Vector3 a, Vector3 b, float radius, Quaternion turned) => (this.box, this.a, this.b, this.radius, this.turned) = (box, a, b, radius, turned);
            public static Form Ball(Vector3 center, float radius) => new Form(false, center, center, radius, default);
            public static Form Capsule(Vector3 from, Vector3 to, float radius) => new Form(false, from, to, radius, default);
            public static Form Box(Vector3 center, Vector3 half, Quaternion turned) => new Form(true, center, half, 0, turned);
            public Vector3 Middle => box ? a : (a + b) / 2;
            public void Write(Writer w)
            {
                w.UInt(box ? 1u : 0u);
                w.Vector3(a); w.Vector3(b);
                if (!box) { w.Float(radius); return; }
                w.Float(turned.x); w.Float(turned.y); w.Float(turned.z); w.Float(turned.w);
            }
        }
        private static Reader Overlap(Form form, int mask, QueryTriggerInteraction triggers)
        {
            var w = Wire.Args();
            form.Write(w);
            w.UInt((uint)mask);
            w.Bool(triggers != QueryTriggerInteraction.Ignore);
            return Wire.Ask(Native.Op.Overlap, w);
        }
        public static bool Check(Form form, int mask, QueryTriggerInteraction triggers)
        {
            var r = Overlap(form, mask, triggers);
            return r.Left > 0 && r.UInt() > 0;
        }
        public static Collider[] Inside(Form form, int mask, QueryTriggerInteraction triggers)
        {
            var r = Overlap(form, mask, triggers);
            var found = new (byte, uint)[r.Left > 0 ? r.UInt() : 0];
            for (var i = 0; i < found.Length; i++) found[i] = (r.Byte(), r.UInt());
            return Array.ConvertAll(found, f => Whose(f.Item1, f.Item2, form.Middle));
        }
        private static Reader Sweep(Form form, Vector3 way, float distance, int mask, QueryTriggerInteraction triggers, bool all)
        {
            var w = Wire.Args();
            form.Write(w);
            w.Vector3(way);
            w.Float(float.IsPositiveInfinity(distance) ? 10000 : distance);
            w.UInt((uint)mask);
            w.Bool(triggers != QueryTriggerInteraction.Ignore);
            w.Bool(all);
            return Wire.Ask(Native.Op.Sweep, w);
        }
        public static bool FirstMet(Form form, Vector3 way, float distance, int mask, QueryTriggerInteraction triggers, ref RaycastHit hit)
        {
            var r = Sweep(form, way, distance, mask, triggers, false);
            if (r.Left == 0 || r.UInt() == 0) return false;
            hit = Hit(ref r);
            return true;
        }
        public static RaycastHit[] AllMet(Form form, Vector3 way, float distance, int mask, QueryTriggerInteraction triggers)
        {
            var r = Sweep(form, way, distance, mask, triggers, true);
            var hits = new RaycastHit[r.Left > 0 ? r.UInt() : 0];
            for (var i = 0; i < hits.Length; i++) hits[i] = Hit(ref r);
            return hits;
        }
        public static int Into<T>(IList<T> found, T[] results)
        {
            var count = Math.Min(found.Count, results?.Length ?? 0);
            for (var i = 0; i < count; i++) results[i] = found[i];
            return count;
        }
    }
    [On(typeof(PhysicsScene))]
    internal static class RayPatches
    {
        [Replace] static bool Internal_RaycastTest(PhysicsScene physicsScene, Ray ray, float maxDistance, int layerMask, QueryTriggerInteraction queryTriggerInteraction) { RaycastHit hit = default; return Queries.First(ray, maxDistance, layerMask, queryTriggerInteraction, ref hit); }
        [Replace] static bool Internal_Raycast(PhysicsScene physicsScene, Ray ray, float maxDistance, ref RaycastHit hit, int layerMask, QueryTriggerInteraction queryTriggerInteraction) => Queries.First(ray, maxDistance, layerMask, queryTriggerInteraction, ref hit);
        [Replace] static int Internal_RaycastNonAlloc(PhysicsScene physicsScene, Ray ray, RaycastHit[] raycastHits, float maxDistance, int mask, QueryTriggerInteraction queryTriggerInteraction) =>
            Queries.Into(Queries.Cast(ray, maxDistance, mask, queryTriggerInteraction), raycastHits);
        [Replace] static int Internal_SphereCastNonAlloc(PhysicsScene physicsScene, Vector3 origin, float radius, Vector3 direction, RaycastHit[] raycastHits, float maxDistance, int mask, QueryTriggerInteraction queryTriggerInteraction) =>
            Queries.Into(Queries.AllMet(Queries.Form.Ball(origin, radius), direction, maxDistance, mask, queryTriggerInteraction), raycastHits);
        [Replace] static int Internal_CapsuleCastNonAlloc(PhysicsScene physicsScene, Vector3 p0, Vector3 p1, float radius, Vector3 direction, RaycastHit[] raycastHits, float maxDistance, int mask, QueryTriggerInteraction queryTriggerInteraction) =>
            Queries.Into(Queries.AllMet(Queries.Form.Capsule(p0, p1, radius), direction, maxDistance, mask, queryTriggerInteraction), raycastHits);
        [Replace] static int Internal_BoxCastNonAlloc(PhysicsScene physicsScene, Vector3 center, Vector3 halfExtents, Vector3 direction, RaycastHit[] raycastHits, Quaternion orientation, float maxDistance, int mask, QueryTriggerInteraction queryTriggerInteraction) =>
            Queries.Into(Queries.AllMet(Queries.Form.Box(center, halfExtents, orientation), direction, maxDistance, mask, queryTriggerInteraction), raycastHits);
        [Replace] static bool Query_SphereCast(PhysicsScene physicsScene, Vector3 origin, float radius, Vector3 direction, float maxDistance, ref RaycastHit hitInfo, int layerMask, QueryTriggerInteraction queryTriggerInteraction) =>
            Queries.FirstMet(Queries.Form.Ball(origin, radius), direction, maxDistance, layerMask, queryTriggerInteraction, ref hitInfo);
        [Replace] static bool Query_CapsuleCast(PhysicsScene physicsScene, Vector3 point1, Vector3 point2, float radius, Vector3 direction, float maxDistance, ref RaycastHit hitInfo, int layerMask, QueryTriggerInteraction queryTriggerInteraction) =>
            Queries.FirstMet(Queries.Form.Capsule(point1, point2, radius), direction, maxDistance, layerMask, queryTriggerInteraction, ref hitInfo);
        [Replace] static bool Query_BoxCast(PhysicsScene physicsScene, Vector3 center, Vector3 halfExtents, Vector3 direction, Quaternion orientation, float maxDistance, ref RaycastHit outHit, int layerMask, QueryTriggerInteraction queryTriggerInteraction) =>
            Queries.FirstMet(Queries.Form.Box(center, halfExtents, orientation), direction, maxDistance, layerMask, queryTriggerInteraction, ref outHit);
        [Replace] static int OverlapSphereNonAlloc_Internal(PhysicsScene physicsScene, Vector3 position, float radius, Collider[] results, int layerMask, QueryTriggerInteraction queryTriggerInteraction) =>
            Queries.Into(Queries.Inside(Queries.Form.Ball(position, radius), layerMask, queryTriggerInteraction), results);
        [Replace] static int OverlapBoxNonAlloc_Internal(PhysicsScene physicsScene, Vector3 center, Vector3 halfExtents, Collider[] results, Quaternion orientation, int mask, QueryTriggerInteraction queryTriggerInteraction) =>
            Queries.Into(Queries.Inside(Queries.Form.Box(center, halfExtents, orientation), mask, queryTriggerInteraction), results);
        [Replace] static int OverlapCapsuleNonAlloc_Internal(PhysicsScene physicsScene, Vector3 point0, Vector3 point1, float radius, Collider[] results, int layerMask, QueryTriggerInteraction queryTriggerInteraction) =>
            Queries.Into(Queries.Inside(Queries.Form.Capsule(point0, point1, radius), layerMask, queryTriggerInteraction), results);
    }
    [On(typeof(Physics))]
    internal static class PhysicsPatches
    {
#if V14
        // There is one scene, and nobody asks which.
        [Replace] static PhysicsScene get_defaultPhysicsScene() => default;
#endif
        [Replace] static RaycastHit[] Internal_RaycastAll(PhysicsScene physicsScene, Ray ray, float maxDistance, int mask, QueryTriggerInteraction queryTriggerInteraction) => Queries.Cast(ray, maxDistance, mask, queryTriggerInteraction).ToArray();
        [Replace] static RaycastHit[] Query_SphereCastAll(PhysicsScene physicsScene, Vector3 origin, float radius, Vector3 direction, float maxDistance, int mask, QueryTriggerInteraction queryTriggerInteraction) =>
            Queries.AllMet(Queries.Form.Ball(origin, radius), direction, maxDistance, mask, queryTriggerInteraction);
        [Replace] static RaycastHit[] Query_CapsuleCastAll(PhysicsScene physicsScene, Vector3 p0, Vector3 p1, float radius, Vector3 direction, float maxDistance, int mask, QueryTriggerInteraction queryTriggerInteraction) =>
            Queries.AllMet(Queries.Form.Capsule(p0, p1, radius), direction, maxDistance, mask, queryTriggerInteraction);
        [Replace] static RaycastHit[] Internal_BoxCastAll(PhysicsScene physicsScene, Vector3 center, Vector3 halfExtents, Vector3 direction, Quaternion orientation, float maxDistance, int layerMask, QueryTriggerInteraction queryTriggerInteraction) =>
            Queries.AllMet(Queries.Form.Box(center, halfExtents, orientation), direction, maxDistance, layerMask, queryTriggerInteraction);
        [Replace] static Collider[] OverlapSphere_Internal(PhysicsScene physicsScene, Vector3 position, float radius, int layerMask, QueryTriggerInteraction queryTriggerInteraction) => Queries.Inside(Queries.Form.Ball(position, radius), layerMask, queryTriggerInteraction);
        [Replace] static Collider[] OverlapCapsule_Internal(PhysicsScene physicsScene, Vector3 point0, Vector3 point1, float radius, int layerMask, QueryTriggerInteraction queryTriggerInteraction) => Queries.Inside(Queries.Form.Capsule(point0, point1, radius), layerMask, queryTriggerInteraction);
        [Replace] static Collider[] OverlapBox_Internal(PhysicsScene physicsScene, Vector3 center, Vector3 halfExtents, Quaternion orientation, int layerMask, QueryTriggerInteraction queryTriggerInteraction) => Queries.Inside(Queries.Form.Box(center, halfExtents, orientation), layerMask, queryTriggerInteraction);
        [Replace] static bool CheckSphere_Internal(PhysicsScene physicsScene, Vector3 position, float radius, int layerMask, QueryTriggerInteraction queryTriggerInteraction) => Queries.Check(Queries.Form.Ball(position, radius), layerMask, queryTriggerInteraction);
        [Replace] static bool CheckBox_Internal(PhysicsScene physicsScene, Vector3 center, Vector3 halfExtents, Quaternion orientation, int layermask, QueryTriggerInteraction queryTriggerInteraction) => Queries.Check(Queries.Form.Box(center, halfExtents, orientation), layermask, queryTriggerInteraction);
        [Replace] static bool CheckCapsule_Internal(PhysicsScene physicsScene, Vector3 start, Vector3 end, float radius, int layerMask, QueryTriggerInteraction queryTriggerInteraction) => Queries.Check(Queries.Form.Capsule(start, end, radius), layerMask, queryTriggerInteraction);
    }
    [On(typeof(RaycastHit))]
    internal static class HitPatches
    {
        [Replace] static Collider get_collider(ref RaycastHit self) => Queries.Touched(ref self);
#if !V14
        [Replace] static EntityId get_colliderEntityId(ref RaycastHit self) { Queries.Touched(ref self); return self.m_Collider; }
#endif
        [Replace] static int get_colliderInstanceID(ref RaycastHit self) { var on = Queries.Touched(ref self); return on is null ? 0 : on.GetInstanceID(); }
    }
}
