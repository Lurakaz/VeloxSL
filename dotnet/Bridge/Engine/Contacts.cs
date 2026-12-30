// Colliders plugins make: their shapes, who walks into them, and what pickups hit.
//
// Walls and floors are the server's, which knows nothing of the colliders of plugins. So these stop nobody, but zones that
// tell who comes and goes work.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using InventorySystem.Items.Pickups;
using VeloxSL.Bridge.Acts;
using VeloxSL.Bridge.Game;
using VeloxSL.Bridge.Server;
using UnityEngine;

namespace VeloxSL.Bridge.Engine
{
    /// <summary>What a collider made by a plugin looks like.</summary>
    internal sealed class Shape
    {
        public bool Trigger, Convex;
        public Vector3 Center, Size = Vector3.one;
        public float Radius = 0.5f, Height = 1;
        public int Direction = 1;
        /// <summary>Balls and tubes among the primitives, whose colliders are made of meshes.</summary>
        public bool Round, Tube;
        public Mesh Mesh;
        public Shape Copy() => (Shape)MemberwiseClone();
    }

    internal static class Contacts
    {
        /// <summary>A component of a plugin that wants to know what touches its object.</summary>
        private sealed class Listener
        {
            public Part Part;
            public MethodInfo Enter, Stay, Exit, Hit;
            /// <summary>What the game would do with a collision, if plugins wait for that.</summary>
            public MethodInfo Games;
            public Action<Collision> Then;
            public uint Watched;
        }
        private static readonly List<Listener> listeners = new List<Listener>();
        private static readonly List<Collider> zones = new List<Collider>();
        /// <summary>Who is in which zone, and whether that is still so in this frame.</summary>
        private static readonly Dictionary<(Collider Zone, Collider Other), int> inside = new Dictionary<(Collider, Collider), int>();
        private static readonly List<(Collider Zone, Collider Other)> left = new List<(Collider, Collider)>();
        private static int wanting;

        private static MethodInfo Find(Type type, string name) => Messages.Find(type, name, 1) ?? Messages.Find(type, name);
        /// <summary>The collider of a primitive, like the game makes it.</summary>
        public static Collider Primitive(GameObject on, PrimitiveToyType kind)
        {
            if (kind == PrimitiveToyType.Cube) return on.AddComponent<BoxCollider>();
            var made = on.AddComponent<MeshCollider>();
            var shape = World.Of<Part>(made).Shape;
            switch (kind)
            {
                case PrimitiveToyType.Sphere: shape.Round = true; break;
                case PrimitiveToyType.Capsule: case PrimitiveToyType.Cylinder: shape.Tube = true; shape.Size = new Vector3(1, 2, 1); break;
#if !V14
                case PrimitiveToyType.Cone: break;
#endif
                case PrimitiveToyType.Plane: shape.Size = new Vector3(10, 0, 10); break;
#if !V14
                case PrimitiveToyType.TriangleSolid: shape.Size = new Vector3(1, 1, 0.05f); break;
                case PrimitiveToyType.Triangle90Solid: shape.Size = new Vector3(1, 1, 0.1f); break;
#endif
                default: shape.Size = new Vector3(1, 1, 0); break;
            }
#if !V14
            if (kind == PrimitiveToyType.Triangle90 || kind == PrimitiveToyType.Triangle90Solid) shape.Center = new Vector3(-0.5f, -0.5f, 0);
#endif
            // The flat ones.
            shape.Convex = kind != PrimitiveToyType.Plane && kind != PrimitiveToyType.Quad;
#if !V14
            shape.Convex &= kind != PrimitiveToyType.Triangle && kind != PrimitiveToyType.Triangle90;
#endif
            return made;
        }
        /// <summary>Remembers a component if it wants to know.</summary>
        public static void Add(Part part)
        {
            var type = part.Managed.GetType();
            if (Lives.IsGames(type) || !(part.Managed is MonoBehaviour)) return;
            var l = new Listener { Part = part, Enter = Find(type, "OnTriggerEnter"), Stay = Find(type, "OnTriggerStay"), Exit = Find(type, "OnTriggerExit"), Hit = Find(type, "OnCollisionEnter") };
            if (l.Enter == null && l.Stay == null && l.Exit == null && l.Hit == null || listeners.Exists(o => o.Part == part)) return;
            listeners.Add(l);
        }
        /// <summary>Plugins patched what the game does when this one hits something.</summary>
        public static void Watch(Part part, MethodInfo games)
        {
            if (listeners.Exists(l => l.Part == part && l.Games == games)) return;
            Action<Collision> then;
            if (games.GetParameters().Length == 0) { var run = Messages.Exactly(part.Managed, games); then = _ => run(); }
            else then = (Action<Collision>)Activator.CreateInstance(typeof(Action<Collision>), part.Managed, games.MethodHandle.GetFunctionPointer());
            listeners.Add(new Listener { Part = part, Games = games, Then = then });
        }
        /// <summary>A plugin waits for the event of this one.</summary>
        public static void Watch(CollisionDetectionPickup pickup)
        {
            var part = World.Of<Part>(pickup);
            if (!listeners.Exists(l => l.Part == part && l.Then != null && l.Games == null)) listeners.Add(new Listener { Part = part, Then = c => { if (pickup.OnCollided != null) Handlers.ToPlugins(pickup.OnCollided, c); } });
        }
        public static void Zone(Collider collider)
        {
            if (!zones.Contains(collider)) zones.Add(collider);
        }
        public static void Frame()
        {
            if (listeners.Count == 0) return;
            listeners.RemoveAll(l => l.Part.Gone);
            wanting = 0;
            foreach (var l in listeners)
            {
                if (l.Enter != null || l.Stay != null || l.Exit != null) wanting++;
                if (l.Watched != 0 || l.Hit == null && l.Then == null) continue;
                // The server tells the collisions of pickups somebody wants to know about.
                var pickup = ((Component)l.Part.Managed).GetComponentInParent<ItemPickupBase>();
                if (pickup == null || pickup.netId == 0) continue;
                l.Watched = pickup.netId;
                Act.Do(Act.Watch, w => w.UInt(pickup.netId));
            }
            if (wanting == 0) return;
            zones.RemoveAll(z => z == null);
            var frame = Clock.Frame;
            bodies.Clear();
            for (var i = 0; i < zones.Count; i++)
            {
                var zone = zones[i];
                var part = World.Of<Part>(zone);
                if (part?.Shape == null || !part.Shape.Trigger || !part.Enabled || !part.Body.ActiveInHierarchy) continue;
                if (bodies.Count == 0) Gather();
                Around(zone, part.Shape, out var center, out var reach);
                foreach (var (body, at, stands) in bodies)
                {
                    var far = reach + (stands ? 1.2f : 0.1f);
                    if ((at - center).sqrMagnitude > far * far) continue;
                    if (stands ? Stands(zone, at) : (Closest(zone, at) - at).sqrMagnitude <= 0.01f) Touch(zone, Queries.On(body), frame);
                }
            }
            foreach (var pair in inside) if (pair.Value != frame) left.Add(pair.Key);
            foreach (var pair in left)
            {
                inside.Remove(pair);
                Tell(pair.Zone, pair.Other, l => l.Exit);
            }
            left.Clear();
        }
        /// <summary>Everybody and everything that can walk or fall into a zone, and whether it stands upright.</summary>
        private static readonly List<(Component, Vector3, bool)> bodies = new List<(Component, Vector3, bool)>();
        private static void Gather()
        {
            foreach (var hub in Players.Hubs.Values)
                if (hub != null && !ReferenceEquals(hub, Players.Host) && hub.roleManager.CurrentRole is PlayerRoles.FirstPersonControl.IFpcRole) bodies.Add((hub, hub.transform.position, true));
            foreach (var pickup in Acts.Pickups.All)
                if (pickup != null && pickup.netId != 0) bodies.Add((pickup, pickup.transform.position, false));
        }
        private static void Touch(Collider zone, Collider other, int frame)
        {
            if (other == null || ReferenceEquals(other, zone)) return;
            var pair = (zone, other);
            var known = inside.ContainsKey(pair);
            inside[pair] = frame;
            if (!known) Tell(zone, other, l => l.Enter);
            Tell(zone, other, l => l.Stay);
        }
        /// <summary>Both sides are told about the other one.</summary>
        private static void Tell(Collider zone, Collider other, Func<Listener, MethodInfo> which)
        {
            Notify(zone, other, which);
            Notify(other, zone, which);
        }
        private static void Notify(Collider on, Collider about, Func<Listener, MethodInfo> which)
        {
            if (on == null) return;
            var body = World.Of<Part>(on).Body;
            var owner = on.attachedRigidbody is Rigidbody rigid ? World.Of<Part>(rigid).Body : null;
            for (var i = 0; i < listeners.Count; i++)
            {
                var l = listeners[i];
                if (l.Part.Gone || l.Part.Body != body && l.Part.Body != owner) continue;
                var method = which(l);
                if (method != null) Run(l.Part, method, about);
            }
        }
        private static void Run(Part part, MethodInfo method, object about)
        {
            try
            {
                var result = method.Invoke(part.Managed, method.GetParameters().Length == 0 ? null : new[] { about });
                if (result is System.Collections.IEnumerator routine) ((MonoBehaviour)part.Managed).StartCoroutine(routine);
            }
            catch (TargetInvocationException e) { Debug.LogException(e.InnerException ?? e, part.Managed); }
        }

        /// <summary>The middle and the reach of a collider.</summary>
        private static void Around(Collider collider, Shape shape, out Vector3 center, out float reach)
        {
            var place = collider.transform;
            center = place.TransformPoint(shape.Center);
            var scale = place.lossyScale;
            var most = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            switch (collider)
            {
                case SphereCollider _: reach = shape.Radius * most; break;
                case CapsuleCollider _: reach = Mathf.Max(shape.Radius, shape.Height / 2) * most; break;
                default: reach = Vector3.Scale(shape.Size, scale).magnitude / 2; break;
            }
        }
        /// <summary>Whether somebody whose middle is here touches it: a capsule, looked at in five places.</summary>
        private static bool Stands(Collider zone, Vector3 at)
        {
            for (var i = -2; i <= 2; i++)
            {
                var point = at + new Vector3(0, i * 0.275f, 0);
                if ((Closest(zone, point) - point).sqrMagnitude <= 0.0625f) return true;
            }
            return false;
        }
        /// <summary>The point of a collider next to another one, which is the same if it is inside.</summary>
        public static Vector3 Closest(Collider collider, Vector3 point)
        {
            var shape = World.Of<Part>(collider).Shape;
            if (shape == null) return collider.transform.position;
            var place = collider.transform;
            var scale = place.lossyScale;
            Around(collider, shape, out var center, out var reach);
            switch (collider)
            {
                case SphereCollider _: return center + Vector3.ClampMagnitude(point - center, reach);
                case CapsuleCollider _:
                    var axis = place.TransformDirection(shape.Direction == 0 ? Vector3.right : shape.Direction == 1 ? Vector3.up : Vector3.forward);
                    var radius = shape.Radius * Mathf.Max(Mathf.Abs(shape.Direction == 0 ? scale.y : scale.x), Mathf.Abs(shape.Direction == 2 ? scale.y : scale.z));
                    var half = Mathf.Max(0, shape.Height / 2 * Mathf.Abs(scale[shape.Direction]) - radius);
                    var middle = center + axis * Mathf.Clamp(Vector3.Dot(point - center, axis), -half, half);
                    return middle + Vector3.ClampMagnitude(point - middle, radius);
                default:
                    var local = Quaternion.Inverse(place.rotation) * (point - center);
                    var side = Vector3.Scale(shape.Size, scale) / 2;
                    if (shape.Round || shape.Tube)
                    {
                        // On a circle of the size one, and back.
                        float On(int axis) => side[axis] == 0 ? 0 : local[axis] / side[axis];
                        var part = Vector3.ClampMagnitude(new Vector3(On(0), shape.Round ? On(1) : 0, On(2)), 1);
                        return center + place.rotation * new Vector3(part.x * side.x, shape.Round ? part.y * side.y : Mathf.Clamp(local.y, -Mathf.Abs(side.y), Mathf.Abs(side.y)), part.z * side.z);
                    }
                    for (var i = 0; i < 3; i++) local[i] = Mathf.Clamp(local[i], -Mathf.Abs(side[i]), Mathf.Abs(side[i]));
                    return center + place.rotation * local;
            }
        }
        public static Bounds Box(Collider collider)
        {
            var part = World.Of<Part>(collider);
            if (part.Shape == null && Looks.Around(collider) is Bounds known) return known;
            var shape = part.Shape ?? part.Built;
            if (shape == null) return new Bounds(collider.transform.position, Vector3.one);
            Around(collider, shape, out var center, out var reach);
            if (collider is SphereCollider) return new Bounds(center, Vector3.one * reach * 2);
            var size = collider is CapsuleCollider ? new Vector3(shape.Radius * 2, shape.Radius * 2, shape.Radius * 2) : shape.Size;
            if (collider is CapsuleCollider) size[shape.Direction] = Mathf.Max(shape.Height, shape.Radius * 2);
            var turned = collider.transform.rotation;
            size = Vector3.Scale(size, collider.transform.lossyScale) / 2;
            var most = Vector3.zero;
            for (var i = 0; i < 3; i++)
            {
                var axis = Vector3.zero; axis[i] = size[i]; axis = turned * axis;
                most += new Vector3(Mathf.Abs(axis.x), Mathf.Abs(axis.y), Mathf.Abs(axis.z));
            }
            return new Bounds(center, most * 2);
        }

        /// <summary>What a pickup hit.</summary>
        internal sealed class Impact
        {
            public Collider Own, Other;
            public Vector3 Point, Velocity;
        }
        private static readonly ConditionalWeakTable<Collision, Impact> impacts = new ConditionalWeakTable<Collision, Impact>();
        public static Impact Of(Collision collision) => impacts.TryGetValue(collision, out var impact) ? impact : new Impact();
        /// <summary>The server tells what pickups hit.</summary>
        public static void Hits(ref Patina.Reader r, Queue<Action> todo)
        {
            for (var count = r.UInt(); count > 0; count--)
            {
                var net = r.UInt(); var kind = r.Byte(); var id = r.UInt(); var at = r.Vector3(); var velocity = r.Vector3();
                todo.Enqueue(() =>
                {
                    if (!(Copies.Find(net) is Mirror.NetworkIdentity identity) || !identity.TryGetComponent<ItemPickupBase>(out var pickup)) return;
                    var collision = new Collision();
                    impacts.Add(collision, new Impact { Own = Queries.On(pickup), Other = Queries.Whose(kind, id, at), Point = at, Velocity = velocity });
                    var body = World.Of<Body>(identity.gameObject);
                    foreach (var l in listeners.ToArray())
                    {
                        if (l.Hit == null && l.Then == null || l.Part.Gone || !l.Part.Enabled) continue;
                        var place = l.Part.Body.Place;
                        while (place != null && place.Body != body) place = place.Parent;
                        if (place == null) continue;
                        using (Handlers.Plugin())
                            if (l.Then == null) Run(l.Part, l.Hit, collision);
                            else try { l.Then(collision); }
                            catch (Exception e) { Debug.LogException(e, l.Part.Managed); }
                    }
                });
            }
        }
    }

    [On(typeof(Collider))]
    internal static class ColliderPatches
    {
        internal static Shape Of(Collider self, string what)
        {
            var part = World.Of<Part>(self) ?? throw new NullReferenceException();
            if (part.Shape != null) return part.Shape;
            // The server has shapes of its own for the game's things.
            Missing.Engine("Changing UnityEngine.Collider." + what + " of something the game made");
            return new Shape();
        }
        internal static Shape Read(Collider self) { var part = World.Of<Part>(self) ?? throw new NullReferenceException(); return part.Shape ?? part.Built ?? nothing; }
        private static readonly Shape nothing = new Shape();
        [Replace] static bool get_enabled(Collider self) => World.Of<Part>(self).Enabled;
        [Replace] static void set_enabled(Collider self, bool value) => World.Of<Part>(self).Enabled = value;
        [Replace] static Rigidbody get_attachedRigidbody(Collider self) => self.GetComponentInParent<Rigidbody>();
        [Replace] static bool get_isTrigger(Collider self) => ColliderPatches.Read(self).Trigger;
        [Replace] static void set_isTrigger(Collider self, bool value)
        {
            var part = World.Of<Part>(self);
            if (part.Shape == null) return;
            part.Shape.Trigger = value;
            if (value) Contacts.Zone(self);
        }
        [Replace] static Bounds get_bounds(Collider self) => Contacts.Box(self);
        [Replace] static Vector3 ClosestPoint(Collider self, Vector3 position) => Contacts.Closest(self, position);
        [Replace] static float get_contactOffset(Collider self) => 0.01f;
        [Replace] static void set_contactOffset(Collider self, float value) { }
    }
    [On(typeof(BoxCollider))]
    internal static class BoxPatches
    {
        [Replace] static Vector3 get_center(BoxCollider self) => ColliderPatches.Read(self).Center;
        [Replace] static void set_center(BoxCollider self, Vector3 value) => ColliderPatches.Of(self, "center").Center = value;
        [Replace] static Vector3 get_size(BoxCollider self) => ColliderPatches.Read(self).Size;
        [Replace] static void set_size(BoxCollider self, Vector3 value) => ColliderPatches.Of(self, "size").Size = value;
    }
    [On(typeof(SphereCollider))]
    internal static class SpherePatches
    {
        [Replace] static Vector3 get_center(SphereCollider self) => ColliderPatches.Read(self).Center;
        [Replace] static void set_center(SphereCollider self, Vector3 value) => ColliderPatches.Of(self, "center").Center = value;
        [Replace] static float get_radius(SphereCollider self) => ColliderPatches.Read(self).Radius;
        [Replace] static void set_radius(SphereCollider self, float value) => ColliderPatches.Of(self, "radius").Radius = value;
    }
    [On(typeof(CapsuleCollider))]
    internal static class CapsulePatches
    {
        [Replace] static Vector3 get_center(CapsuleCollider self) => ColliderPatches.Read(self).Center;
        [Replace] static void set_center(CapsuleCollider self, Vector3 value) => ColliderPatches.Of(self, "center").Center = value;
        [Replace] static float get_radius(CapsuleCollider self) => ColliderPatches.Read(self).Radius;
        [Replace] static void set_radius(CapsuleCollider self, float value) => ColliderPatches.Of(self, "radius").Radius = value;
        [Replace] static float get_height(CapsuleCollider self) => ColliderPatches.Read(self).Height;
        [Replace] static void set_height(CapsuleCollider self, float value) => ColliderPatches.Of(self, "height").Height = value;
        [Replace] static int get_direction(CapsuleCollider self) => ColliderPatches.Read(self).Direction;
        [Replace] static void set_direction(CapsuleCollider self, int value) => ColliderPatches.Of(self, "direction").Direction = Mathf.Clamp(value, 0, 2);
    }
    [On(typeof(MeshCollider))]
    internal static class MeshPatches
    {
        [Replace] static Mesh get_sharedMesh(MeshCollider self) => ColliderPatches.Read(self).Mesh;
        [Replace] static void set_sharedMesh(MeshCollider self, Mesh value) => ColliderPatches.Of(self, "sharedMesh").Mesh = value;
        [Replace] static bool get_convex(MeshCollider self) => ColliderPatches.Read(self).Convex;
        [Replace] static void set_convex(MeshCollider self, bool value) => ColliderPatches.Of(self, "convex").Convex = value;
    }
    [On(typeof(CharacterController))]
    internal static class WalkerPatches
    {
        // The usual size of a human.
        [Replace] static float get_radius(CharacterController self) => 0.25f;
        [Replace] static float get_height(CharacterController self) => 1.6f;
        [Replace] static Vector3 get_center(CharacterController self) => Vector3.zero;
        [Replace] static float get_skinWidth(CharacterController self) => 0.08f;
        [Replace] static bool get_isGrounded(CharacterController self) => ReferenceHub.TryGetHub(self.gameObject, out var hub) && hub.roleManager.CurrentRole is PlayerRoles.FirstPersonControl.IFpcRole role && role.FpcModule != null && role.FpcModule.IsGrounded;
        [Replace] static Vector3 get_velocity(CharacterController self) => ReferenceHub.TryGetHub(self.gameObject, out var hub) && hub.roleManager.CurrentRole is PlayerRoles.FirstPersonControl.IFpcRole role && role.FpcModule?.Motor != null ? role.FpcModule.Motor.Velocity : Vector3.zero;
    }
    [On(typeof(Collision))]
    internal static class CollisionPatches
    {
        [Replace] static Collider get_collider(Collision self) => Contacts.Of(self).Other;
        [Replace, Newer] static Collider get_thisCollider(Collision self) => Contacts.Of(self).Own;
        [Replace] static Component get_body(Collision self) => Contacts.Of(self).Other?.attachedRigidbody;
        [Replace, Newer] static Component get_thisBody(Collision self) => Contacts.Of(self).Own?.attachedRigidbody;
        [Replace] static Vector3 get_relativeVelocity(Collision self) => Contacts.Of(self).Velocity;
        [Replace] static int get_contactCount(Collision self) => 1;
        [Replace] static ContactPoint GetContact(Collision self, int index)
        {
            if (index != 0) throw new ArgumentOutOfRangeException(nameof(index));
            var impact = Contacts.Of(self);
            return new ContactPoint { m_Point = impact.Point, m_Normal = -impact.Velocity.normalized };
        }
        [Replace] static ContactPoint[] get_contacts(Collision self) => new[] { GetContact(self, 0) };
        [Replace] static int GetContacts(Collision self, ContactPoint[] contacts)
        {
            if (contacts == null) throw new NullReferenceException("Cannot get contacts as the provided array is NULL.");
            if (contacts.Length == 0) return 0;
            contacts[0] = GetContact(self, 0);
            return 1;
        }
    }
    [On(typeof(Renderer))]
    internal static class RendererPatches
    {
        [Replace] static Bounds get_bounds(Renderer self)
        {
            var body = World.Of<Part>(self).Body;
            if (World.Find<Collider>(body) is Collider collider) return Contacts.Box(collider);
            return Looks.Around(self) ?? new Bounds(self.transform.position, self.transform.lossyScale);
        }
        [Replace] static bool get_enabled(Renderer self) => World.Of<Part>(self).Enabled;
        [Replace] static void set_enabled(Renderer self, bool value) => World.Of<Part>(self).Enabled = value;
    }
}
