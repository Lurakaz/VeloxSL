// A small stand-in for the parts of the Unity engine plugins use: objects, components, places, time.
//
// Unity keeps the real objects in native code, and the .NET ones only hold a pointer to them. Here the pointer is a number
// of the table below.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VeloxSL.Bridge.Engine
{
    /// <summary>What Unity knows about an object.</summary>
    internal class Thing
    {
        public Object Managed;
        public int Id;
        public string Name = "";
        public HideFlags Flags;
        /// <summary>What was read from the game's files. It is never active.</summary>
        public bool Asset;
        /// <summary>Whether it was destroyed.</summary>
        public bool Gone;
        /// <summary>Whether it is being destroyed. Everything about it can still be seen.</summary>
        public bool Ending;
    }

    /// <summary>A game object.</summary>
    internal sealed class Body : Thing
    {
        public readonly List<Part> Parts = new List<Part>();
        public Place Place;
        public bool Active = true;
        public int Layer;
        public string Tag = "Untagged";
        /// <summary>It is there for good (Object.DontDestroyOnLoad), and does not go with the round.</summary>
        public bool Stays;

        public GameObject Object => (GameObject)Managed;
        public bool ActiveInHierarchy
        {
            get
            {
                if (Asset) return false;
                for (var place = Place; place != null; place = place.Parent)
                    if (!place.Body.Active) return false;
                return true;
            }
        }
    }

    /// <summary>The link of an object to one of the server, which decides where it is.</summary>
    internal abstract class Stands
    {
        /// <summary>Asks the server where the object is.</summary>
        public abstract void Pull(Place place);
        /// <summary>Somebody moved, turned or scaled the object.</summary>
        public abstract void Moved(Place place, bool position, bool rotation, bool scale);
    }

    /// <summary>A component.</summary>
    internal class Part : Thing
    {
        public Body Body;
        public bool Enabled = true;
        /// <summary>The object stands for one of the server; the methods Unity would call are never called.</summary>
        public bool Still;
        public bool Awoken, Shown, Started;
        public Messages Messages;
        /// <summary>For colliders plugins made.</summary>
        public Shape Shape;
        /// <summary>For colliders of the game's own things: what its files say.</summary>
        public Shape Built;
    }

    /// <summary>A transform.</summary>
    internal sealed class Place : Part
    {
        public Place Parent;
        public readonly List<Place> Children = new List<Place>();
        public Vector3 LocalPosition;
        public Quaternion LocalRotation = Quaternion.identity;
        public Vector3 LocalScale = Vector3.one;
        public bool Changed;
        /// <summary>Who decides where this is. Usually nobody.</summary>
        public Stands Live;

        private void Pull() => Live?.Pull(this);
        /// <summary>The places below this one that the server knows. It does not know that they belong together.</summary>
        private List<Place> Followers()
        {
            if (Children.Count == 0) return null;
            List<Place> found = null;
            Find(this, ref found);
            if (found != null) foreach (var one in found) one.Pull();
            return found;
        }
        private static void Find(Place at, ref List<Place> found)
        {
            foreach (var child in at.Children)
            {
                if (child.Live != null) (found ??= new List<Place>()).Add(child);
                Find(child, ref found);
            }
        }
        private static void Follow(List<Place> followers)
        {
            if (followers != null) foreach (var one in followers) one.Live?.Moved(one, true, true, false);
        }

        public Vector3 Position
        {
            get
            {
                Pull();
                var point = LocalPosition;
                for (var p = Parent; p != null; p = p.Parent) point = p.Out(point);
                return point;
            }
            set
            {
                var followers = Followers();
                LocalPosition = Parent == null ? value : Parent.WorldToLocal(value);
                Changed = true;
                Live?.Moved(this, true, false, false);
                Follow(followers);
            }
        }
        public Quaternion Rotation
        {
            get
            {
                Pull();
                var turn = LocalRotation;
                for (var p = Parent; p != null; p = p.Parent) { p.Pull(); turn = p.LocalRotation * turn; }
                return turn;
            }
            set
            {
                var followers = Followers();
                LocalRotation = Parent == null ? value : Quaternion.Inverse(Parent.Rotation) * value;
                Changed = true;
                Live?.Moved(this, false, true, false);
                Follow(followers);
            }
        }
        /// <summary>From here to the place above.</summary>
        private Vector3 Out(Vector3 point)
        {
            Pull();
            return LocalPosition + LocalRotation * Vector3.Scale(LocalScale, point);
        }
        public Vector3 LocalToWorld(Vector3 point)
        {
            for (var p = this; p != null; p = p.Parent) point = p.Out(point);
            return point;
        }
        public Vector3 WorldToLocal(Vector3 point)
        {
            if (Parent != null) point = Parent.WorldToLocal(point);
            Pull();
            point = Quaternion.Inverse(LocalRotation) * (point - LocalPosition);
            return new Vector3(Over(point.x, LocalScale.x), Over(point.y, LocalScale.y), Over(point.z, LocalScale.z));
        }
        private static float Over(float a, float b) => b == 0 ? 0 : a / b;
        public Vector3 LocalToWorldVector(Vector3 v)
        {
            for (var p = this; p != null; p = p.Parent) { p.Pull(); v = p.LocalRotation * Vector3.Scale(p.LocalScale, v); }
            return v;
        }
        public Vector3 WorldToLocalVector(Vector3 v)
        {
            if (Parent != null) v = Parent.WorldToLocalVector(v);
            Pull();
            v = Quaternion.Inverse(LocalRotation) * v;
            return new Vector3(Over(v.x, LocalScale.x), Over(v.y, LocalScale.y), Over(v.z, LocalScale.z));
        }
        public Vector3 LossyScale
        {
            get
            {
                // The part of the matrix that is left without the rotation, like Unity does it.
                var turn = Quaternion.Inverse(Rotation);
                return new Vector3((turn * LocalToWorldVector(Vector3.right)).x, (turn * LocalToWorldVector(Vector3.up)).y, (turn * LocalToWorldVector(Vector3.forward)).z);
            }
        }
        public void SetLocal(Vector3? position, Quaternion? rotation, Vector3? scale)
        {
            var followers = Followers();
            if (position.HasValue) LocalPosition = position.Value;
            if (rotation.HasValue) LocalRotation = rotation.Value;
            if (scale.HasValue) LocalScale = scale.Value;
            Changed = true;
            Live?.Moved(this, position.HasValue, rotation.HasValue, scale.HasValue);
            Follow(followers);
        }
        public Vector3 GetLocalPosition() { Pull(); return LocalPosition; }
        public Quaternion GetLocalRotation() { Pull(); return LocalRotation; }
        public Vector3 GetLocalScale() { Pull(); return LocalScale; }

        public Place Root { get { var p = this; while (p.Parent != null) p = p.Parent; return p; } }
        public void SetParent(Place parent, bool stay)
        {
            if (parent == Parent) return;
            for (var p = parent; p != null; p = p.Parent) if (p == this) return;
            var (position, rotation, scale) = (Position, Rotation, LossyScale);
            var was = Body.ActiveInHierarchy;
            var before = Parent;
            var followers = Followers();
            // An object belongs to the scene of the one it is taken from.
            if (parent == null) Body.Stays = Root.Body.Stays;
            if (Messages.Families) Messages.Below(this, m => m.OnBeforeTransformParentChanged);
            Parent?.Children.Remove(this);
            Parent = parent;
            parent?.Children.Add(this);
            if (stay)
            {
                LocalPosition = parent == null ? position : parent.WorldToLocal(position);
                LocalRotation = parent == null ? rotation : Quaternion.Inverse(parent.Rotation) * rotation;
                var above = parent?.LossyScale ?? Vector3.one;
                LocalScale = new Vector3(Over(scale.x, above.x), Over(scale.y, above.y), Over(scale.z, above.z));
            }
            Changed = true;
            Live?.Moved(this, true, true, true);
            Follow(followers);
            if (was != Body.ActiveInHierarchy) World.Show(Body);
            if (!Messages.Families) return;
            Messages.Below(this, m => m.OnTransformParentChanged);
            Messages.Above(before);
            Messages.Above(parent);
        }
    }

    /// <summary>Every object there is.</summary>
    internal static unsafe class World
    {
        private static readonly List<Thing> things = new List<Thing> { null };
        private static readonly Stack<int> free = new Stack<int>();
        /// <summary>By their number. Every ray asks for it.</summary>
        private static readonly Dictionary<int, Thing> numbers = new Dictionary<int, Thing>();
        private static int nextId = -2;

        public static IEnumerable<Thing> All
        {
            get { for (var i = 1; i < things.Count; i++) if (things[i] != null) yield return things[i]; }
        }

        public static Thing Numbered(int id) => numbers.TryGetValue(id, out var thing) ? thing : null;
        public static Thing Get(Object o)
        {
            if (o is null) return null;
            var index = (long)o.m_CachedPtr;
            return index > 0 && index < things.Count ? things[(int)index] : null;
        }
        /// <summary>The native side of an object that has to be there.</summary>
        public static T Of<T>(Object o) where T : Thing
        {
            if (Get(o) is T thing) return thing;
            if (o is null) throw new NullReferenceException();
            // Unity's own message, by which plugins sometimes look for it.
            throw new MissingReferenceException("The object of type '" + o.GetType().Name + "' has been destroyed but you are still trying to access it.");
        }

        public static T Add<T>(T thing, Object managed) where T : Thing
        {
            int index;
            if (free.Count > 0) { index = free.Pop(); things[index] = thing; }
            else { index = things.Count; things.Add(thing); }
            thing.Managed = managed;
            thing.Id = nextId;
            numbers[nextId] = thing;
            nextId -= 2;
            managed.m_CachedPtr = (IntPtr)index;
            return thing;
        }
        private static void Remove(Thing thing)
        {
            thing.Gone = true;
            numbers.Remove(thing.Id);
            if (thing.Managed is null) return;
            var index = (int)(long)thing.Managed.m_CachedPtr;
            thing.Managed.m_CachedPtr = IntPtr.Zero;
            if (index > 0 && things[index] == thing) { things[index] = null; free.Push(index); }
        }

        public static T New<T>() where T : class => (T)FormatterServices.GetUninitializedObject(typeof(T));

        public static Body NewBody(string name, GameObject managed = null, Type place = null)
        {
            var body = Add(new Body { Name = name ?? "" }, managed ?? New<GameObject>());
            var p = Add(new Place { Body = body, Name = body.Name }, (Object)FormatterServices.GetUninitializedObject(place ?? typeof(Transform)));
            body.Place = p;
            body.Parts.Add(p);
            return body;
        }

        /// <summary>Adds a component that exists already, without running anything of it.</summary>
        public static Part Attach(Body body, Component component, bool still = true)
        {
            var part = Add(new Part { Body = body, Name = body.Name, Still = still, Awoken = still, Started = still }, component);
            body.Parts.Add(part);
            return part;
        }

        public static Component AddComponent(Body body, Type type)
        {
            if (type == null || !typeof(Component).IsAssignableFrom(type) || type.IsAbstract)
            {
                Debug.LogError("Can't add component '" + type?.Name + "' to " + body.Name + " because it is no component that can be made.");
                return null;
            }
            if (typeof(Transform).IsAssignableFrom(type)) return (Component)body.Place.Managed;
            foreach (RequireComponent need in type.GetCustomAttributes(typeof(RequireComponent), true))
                foreach (var t in new[] { need.m_Type0, need.m_Type1, need.m_Type2 })
                    if (t != null && Find(body, t) == null) AddComponent(body, t);
            if (type.IsDefined(typeof(DisallowMultipleComponent), true) && Find(body, type) != null)
            {
                Debug.LogError("Can't add '" + type.Name + "' to " + body.Name + " because a '" + type.Name + "' is already added to the game object!");
                return null;
            }
            var component = (Component)FormatterServices.GetUninitializedObject(type);
            var part = Attach(body, component, false);
            part.Messages = Messages.Of(type);
            if (component is Collider) part.Shape = new Shape();
            if (component is Rigidbody loose) RigidbodyPatches.Made(loose);
            Construct(component, type);
            Wake(part);
            if (component is Scp914.Processors.Scp914ItemProcessor) Acts.Recipes.Added();
            return part.Gone ? null : component;
        }
        /// <summary>What failed before. Many objects have the same parts, and saying it once is enough.</summary>
        private static readonly HashSet<Type> Failed = new HashSet<Type>();
        public static void Construct(object made, Type type)
        {
            try { type.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null)?.Invoke(made, null); }
            catch (Exception e)
            {
                // Magazines that fall to the ground are only there for the players to see.
                if (!Failed.Add(type) || type.BaseType?.Name == "DroppedClutter") return;
                var inner = e;
                while (inner.InnerException != null) inner = inner.InnerException;
                Debug.LogError("A " + type.Name + " could not be made: " + inner);
            }
        }

        public static Component Find(Body body, Type type)
        {
            foreach (var part in body.Parts) if (type.IsInstanceOfType(part.Managed)) return (Component)part.Managed;
            return null;
        }
        public static T Find<T>(Body body)
        {
            foreach (var part in body.Parts) if (part.Managed is T found) return found;
            return default;
        }
        public static T FindBelow<T>(Body body, bool inactive)
        {
            if (inactive || body.Active)
            {
                var found = Find<T>(body);
                if (found != null) return found;
                foreach (var child in body.Place.Children)
                {
                    found = FindBelow<T>(child.Body, inactive);
                    if (found != null) return found;
                }
            }
            return default;
        }
        public static T FindAbove<T>(Body body, bool inactive)
        {
            for (var place = body.Place; place != null; place = place.Parent)
            {
                if (!inactive && !place.Body.Active) continue;
                var found = Find<T>(place.Body);
                if (found != null) return found;
            }
            return default;
        }
        public static void Collect<T>(Body body, bool below, bool inactive, List<T> into, Type only = null)
        {
            if (below && !inactive && !body.Active) return;
            foreach (var part in body.Parts)
                if (part.Managed is T found && (only == null || only.IsInstanceOfType(part.Managed))) into.Add(found);
            if (!below) return;
            foreach (var child in body.Place.Children) Collect(child.Body, true, inactive, into, only);
        }
        public static void CollectAbove<T>(Body body, bool inactive, List<T> into, Type only = null)
        {
            for (var place = body.Place; place != null; place = place.Parent)
                if (inactive || place.Body.Active) Collect(place.Body, false, true, into, only);
        }

        /// <summary>All components that are there now, for the engine.</summary>
        public static List<Part> Shown()
        {
            var found = new List<Part>();
            foreach (var thing in things) if (thing is Part part && part.Shown && !part.Gone && part.Messages != null) found.Add(part);
            return found;
        }
        /// <summary>Runs what a component does first, if its object is active.</summary>
        public static void Wake(Part part)
        {
            if (part.Still || part.Gone || part.Body.Asset || !part.Body.ActiveInHierarchy) return;
            if (!part.Awoken)
            {
                part.Awoken = true;
                part.Messages?.Run(part, part.Messages.Awake);
            }
            if (part.Enabled && !part.Shown && !part.Gone)
            {
                part.Shown = true;
                part.Messages?.Run(part, part.Messages.OnEnable);
                Loop.Add(part);
                if (part.Messages == null) return;
                Contacts.Add(part);
                if (Game.Calls.Any) Game.Calls.Add(part);
            }
        }
        private static void Sleep(Part part)
        {
            if (!part.Shown) return;
            part.Shown = false;
            if (!part.Gone) part.Messages?.Run(part, part.Messages.OnDisable);
        }
        public static void Enable(Part part, bool enabled)
        {
            if (part.Enabled == enabled) return;
            part.Enabled = enabled;
            if (part.Still) return;
            if (enabled) Wake(part); else Sleep(part);
        }
        public static void Activate(Body body, bool active)
        {
            if (body.Active == active) return;
            var was = body.ActiveInHierarchy;
            body.Active = active;
            if (was != body.ActiveInHierarchy) Show(body);
        }
        /// <summary>Starts everything of an object now, instead of in the next frame.</summary>
        public static void StartNow(Body body)
        {
            foreach (var part in body.Parts.ToArray())
            {
                if (part.Gone || part.Started || !part.Shown) continue;
                part.Started = true;
                part.Messages?.Run(part, part.Messages.Start);
            }
            foreach (var child in body.Place.Children.ToArray()) StartNow(child.Body);
        }
        /// <summary>Tells an object and everything below it that it is active now, or not anymore.</summary>
        public static void Show(Body body)
        {
            var active = body.ActiveInHierarchy;
            foreach (var part in body.Parts.ToArray())
            {
                if (part.Still || part.Gone) continue;
                if (active) Wake(part);
                else { Sleep(part); Loop.StopAll(part); }
            }
            foreach (var child in body.Place.Children.ToArray()) if (child.Body.Active) Show(child.Body);
        }

        public static void Destroy(Thing thing)
        {
            if (thing == null || thing.Gone) return;
            switch (thing)
            {
                case Place place:
                    Debug.LogError("Can't destroy Transform component of '" + place.Body.Name + "'. If you want to destroy the game object, please call 'Destroy' on the game object instead.");
                    return;
                case Body body:
                    if (body.Ending) return;
                    Take(body);
                    var above = body.Place.Parent;
                    above?.Children.Remove(body.Place);
                    if (Messages.Families) Messages.Above(above);
                    return;
                case Part part:
                    if (part.Ending) return;
                    End(part);
                    part.Body.Parts.Remove(part);
                    return;
                default:
                    Messages.Of(thing.Managed.GetType())?.Run(thing.Managed, "OnDestroy");
                    Remove(thing);
                    return;
            }
        }
        /// <summary>What happens to the objects of a scene when it is loaded again: everything goes that nobody wanted to keep.</summary>
        public static void Unload()
        {
            foreach (var thing in new List<Thing>(All))
            {
                if (!(thing is Body body) || body.Asset || body.Gone || body.Stays || body.Place.Parent != null) continue;
                try { Destroy(body); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }
        /// <summary>Tells the objects of plugins that the server ends.</summary>
        public static void Quit()
        {
            foreach (var thing in new List<Thing>(All))
                if (thing is Part part && part.Awoken && !part.Still && !part.Gone && part.Body.ActiveInHierarchy) part.Messages?.Run(part, Game.Lives.Find(part.Managed.GetType(), "OnApplicationQuit"));
            try { Application.Internal_ApplicationQuit(); }
            catch (Exception e) { Debug.LogException(e); }
        }
        /// <summary>Removes an object without telling the server. Like in the engine everything about it is switched off, then all of its parts hear that it
        /// ends, while each can still use the others, and only then it is gone.</summary>
        public static void Take(Body body)
        {
            var all = new List<Body>();
            Gather(body, all);
            foreach (var one in all) foreach (var part in one.Parts.ToArray()) if (!part.Gone) Sleep(part);
            foreach (var one in all) foreach (var part in one.Parts.ToArray()) Finish(part);
            foreach (var one in all)
            {
                foreach (var part in one.Parts.ToArray()) if (!part.Gone) Remove(part);
                one.Place.Children.Clear();
                Remove(one);
            }
        }
        /// <summary>An object with everything below it, which comes first.</summary>
        private static void Gather(Body body, List<Body> all)
        {
            if (body.Gone || body.Ending) return;
            body.Ending = true;
            foreach (var child in body.Place.Children) Gather(child.Body, all);
            all.Add(body);
        }
        private static void Finish(Part part)
        {
            if (part.Gone || part.Ending) return;
            part.Ending = true;
            Loop.StopAll(part);
            if (!part.Still && part.Awoken) part.Messages?.Run(part, part.Messages.OnDestroy);
            if (part.Managed is MonoBehaviour behaviour && behaviour.m_CancellationTokenSource != null) behaviour.RaiseCancellation();
        }
        private static void End(Part part)
        {
            if (part.Gone || part.Ending) return;
            Sleep(part);
            Finish(part);
            Remove(part);
        }
    }

    /// <summary>The methods Unity calls by their names.</summary>
    internal sealed class Messages
    {
        private static readonly Dictionary<Type, Messages> known = new Dictionary<Type, Messages>();
        public MethodInfo Awake, OnEnable, Start, OnDisable, OnDestroy, Update, LateUpdate, FixedUpdate;
        public MethodInfo OnBeforeTransformParentChanged, OnTransformParentChanged, OnTransformChildrenChanged;
        /// <summary>Whether any class wants to know about parents and children.</summary>
        public static bool Families { get; private set; }

        public static Messages Of(Type type)
        {
            if (known.TryGetValue(type, out var messages)) return messages;
            if (!typeof(MonoBehaviour).IsAssignableFrom(type) && !typeof(ScriptableObject).IsAssignableFrom(type)) return known[type] = null;
            MethodInfo Own(string name) => Game.Lives.Find(type, name);
            messages = known[type] = new Messages
            {
                Awake = Own("Awake"), OnEnable = Own("OnEnable"), Start = Own("Start"), OnDisable = Own("OnDisable"), OnDestroy = Own("OnDestroy"),
                Update = Own("Update"), LateUpdate = Own("LateUpdate"), FixedUpdate = Own("FixedUpdate"),
                OnBeforeTransformParentChanged = Own("OnBeforeTransformParentChanged"), OnTransformParentChanged = Own("OnTransformParentChanged"), OnTransformChildrenChanged = Own("OnTransformChildrenChanged"),
            };
            Families |= messages.OnBeforeTransformParentChanged != null || messages.OnTransformParentChanged != null || messages.OnTransformChildrenChanged != null;
            return messages;
        }
        private static void Tell(Place place, Func<Messages, MethodInfo> which)
        {
            foreach (var part in place.Body.Parts.ToArray())
                if (part.Awoken && !part.Gone && !part.Still && part.Messages is Messages messages) messages.Run(part, which(messages));
        }
        /// <summary>Tells an object and everything that belongs to it.</summary>
        public static void Below(Place place, Func<Messages, MethodInfo> which)
        {
            Tell(place, which);
            foreach (var child in place.Children.ToArray()) if (!child.Body.Gone) Below(child, which);
        }
        /// <summary>Tells everything above that it has other children.</summary>
        public static void Above(Place place)
        {
            for (; place != null && !place.Body.Gone; place = place.Parent) Tell(place, m => m.OnTransformChildrenChanged);
        }
        /// <summary>Exactly this method, even if a class further up has its own.</summary>
        public static Action Exactly(Object on, MethodInfo method) => (Action)Activator.CreateInstance(typeof(Action), on, method.MethodHandle.GetFunctionPointer());
        public static MethodInfo Find(Type type, string name, int parameters = 0)
        {
            for (; type != null && type != typeof(MonoBehaviour) && type != typeof(ScriptableObject) && type != typeof(object); type = type.BaseType)
                foreach (var m in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (m.Name == name && m.GetParameters().Length == parameters && !m.IsGenericMethodDefinition) return m;
            return null;
        }
        public void Run(Part part, MethodInfo method) { if (method != null) Run(part.Managed, method); }
        public void Run(Object o, string name) { var m = Find(o.GetType(), name); if (m != null) Run(o, m); }
        private static void Run(Object o, MethodInfo method)
        {
            // While the copies change, only what plugins do counts. With the end of a round nothing does.
            if (Game.Handlers.Quiet && !Game.Copies.Changing && !Game.Lives.IsGames(method.DeclaringType))
            {
                using (Game.Handlers.Plugin()) Call(o, method);
            }
            else Call(o, method);
        }
        private static void Call(Object o, MethodInfo method)
        {
            try
            {
                if (method.ReturnType == typeof(void)) { Exactly(o, method)(); return; }
                var result = method.Invoke(o, null);
                if (result is System.Collections.IEnumerator routine && o is MonoBehaviour behaviour) behaviour.StartCoroutine(routine);
            }
            catch (Exception e)
            {
                if (e is TargetInvocationException && e.InnerException != null) e = e.InnerException;
                // What goes wrong in the game's own classes is nothing a plugin did.
                if (Game.Lives.IsGames(method.DeclaringType)) Game.Copies.Once(o.GetType().FullName + "." + method.Name, "A copy of a " + o.GetType().Name + " is not complete (" + method.Name + "): " + e);
                else Debug.LogException(e, o);
            }
        }
    }
}
