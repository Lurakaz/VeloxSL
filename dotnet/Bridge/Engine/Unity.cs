// The members of the engine that have to work without it.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace VeloxSL.Bridge.Engine
{
    [On(typeof(Object))]
    internal static class ObjectPatches
    {
        [Replace, Newer] static EntityId GetEntityId(Object self) => Entity(World.Get(self)?.Id ?? 0);
        [Replace] static int GetInstanceID(Object self) => World.Get(self)?.Id ?? 0;
        // Unlike in the engine this stays the same when the object is destroyed, so that dictionaries still find it.
        [Replace] static int GetHashCode(Object self) => RuntimeHelpers.GetHashCode(self);
        [Replace] static bool CurrentThreadIsMainThread() => Loop.OnMainThread;
        [Replace] static bool DoesObjectWithInstanceIDExist(EntityId instanceID) => FindObjectFromInstanceID(instanceID) is object;
        [Replace] static unsafe Object FindObjectFromInstanceID(EntityId instanceID) => World.Numbered(*(int*)&instanceID)?.Managed;
        [Replace] static string GetName(Object self) { var t = World.Of<Thing>(self); return t is Part p ? p.Body.Name : t.Name; }
        [Replace] static void SetName(Object self, string name) { var t = World.Of<Thing>(self); if (t is Part p) p.Body.Name = name ?? ""; else t.Name = name ?? ""; }
        [Replace] static string ToString(Object obj)
        {
            var thing = World.Get(obj);
            if (thing == null) return "null";
            return (thing is Part p ? p.Body.Name : thing.Name) + " (" + obj.GetType().FullName + ")";
        }
        [Replace] static bool IsPersistent(Object obj) => World.Get(obj)?.Asset ?? false;
        [Replace] static void Destroy(Object obj, float t) { var thing = World.Get(obj); if (thing != null) Loop.DestroyLater(thing, t); }
        [Replace] static void DestroyImmediate(Object obj, bool allowDestroyingAssets) => World.Destroy(World.Get(obj));
        [Replace] static void DontDestroyOnLoad(Object target)
        {
            var thing = World.Get(target);
            var body = thing as Body ?? (thing as Part)?.Body;
            if (body == null) return;
            if (body.Place.Parent != null) Debug.LogWarning("DontDestroyOnLoad only works for root GameObjects or components on root GameObjects.");
            else body.Stays = true;
        }
        [Replace] static HideFlags get_hideFlags(Object self) => World.Of<Thing>(self).Flags;
        [Replace] static void set_hideFlags(Object self, HideFlags value) => World.Of<Thing>(self).Flags = value;
        [Replace] static Object[] FindObjectsOfType(Type type, bool includeInactive) => FindAll(type, includeInactive, false);
        [Replace] static Object[] FindObjectsByType(Type type, FindObjectsInactive findObjectsInactive, FindObjectsSortMode sortMode) =>
            FindAll(type, findObjectsInactive == FindObjectsInactive.Include, false);
        [Replace] static Object[] FindObjectsOfTypeIncludingAssets(Type type) => FindAll(type, true, true);
        public static Object[] FindAll(Type type, bool inactive, bool assets)
        {
            var found = new List<Object>();
            foreach (var thing in World.All)
            {
                if (!type.IsInstanceOfType(thing.Managed) || thing.Asset && !assets) continue;
                var body = thing as Body ?? (thing as Part)?.Body;
                if (body != null && (body.Asset && !assets || !inactive && !body.ActiveInHierarchy)) continue;
                found.Add(thing.Managed);
            }
            var result = (Object[])Array.CreateInstance(type, found.Count);
            for (var i = 0; i < result.Length; i++) result[i] = found[i];
            return result;
        }
        [Replace] static Object Internal_CloneSingle(Object data) => Cloning.Clone(data, null, null, null, false);
        [Replace] static Object Internal_CloneSingleWithScene(Object data, Scene scene) => Cloning.Clone(data, null, null, null, false);
        [Replace] static Object Internal_CloneSingleWithParent(Object data, Transform parent, bool worldPositionStays) => Cloning.Clone(data, parent, null, null, worldPositionStays);
        [Replace] static Object Internal_InstantiateSingle(Object data, Vector3 pos, Quaternion rot) => Cloning.Clone(data, null, pos, rot, false);
        [Replace] static Object Internal_InstantiateSingleWithParent(Object data, Transform parent, Vector3 pos, Quaternion rot) => Cloning.Clone(data, parent, pos, rot, false);
        [Replace] static Object Internal_CloneSingleWithParams(Object data, InstantiateParameters parameters) => Cloning.Clone(data, parameters.parent, null, null, parameters.worldSpace);
        [Replace] static Object Internal_InstantiateSingleWithParams(Object data, Vector3 position, Quaternion rotation, InstantiateParameters parameters) => Cloning.Clone(data, parameters.parent, position, rotation, parameters.worldSpace);

        private static unsafe EntityId Entity(int id) { EntityId entity = default; *(int*)&entity = id; return entity; }
    }

    [On(typeof(GameObject))]
    internal static class GameObjectPatches
    {
        private static Body B(GameObject o) => World.Of<Body>(o);
        [Replace] static void Internal_CreateGameObject(GameObject self, string name) => World.NewBody(name, self);
        [Replace] static T GetComponent<T>(GameObject self) => World.Find<T>(B(self));
        [Replace] static Component GetComponent(GameObject self, Type type) => World.Find(B(self), type);
        [Replace] static Component GetComponentByName(GameObject self, string type) => ByName(B(self), type);
        [Replace] static Component GetComponentByNameWithCase(GameObject self, string type, bool caseSensitive) => ByName(B(self), type);
        public static Component ByName(Body body, string type)
        {
            foreach (var part in body.Parts) if (part.Managed.GetType().Name == type) return (Component)part.Managed;
            return null;
        }
        [Replace] static Component GetComponentInChildren(GameObject self, Type type, bool includeInactive) => First(self, type, includeInactive, false);
        [Replace] static T GetComponentInChildren<T>(GameObject self, bool includeInactive) { Looks.Wanted(B(self), typeof(T)); return World.FindBelow<T>(B(self), includeInactive); }
        [Replace] static Component GetComponentInParent(GameObject self, Type type, bool includeInactive) => First(self, type, includeInactive, true);
        [Replace] static T GetComponentInParent<T>(GameObject self, bool includeInactive) => World.FindAbove<T>(B(self), includeInactive);
        private static Component First(GameObject self, Type type, bool inactive, bool above)
        {
            var list = new List<Component>();
            Looks.Wanted(B(self), type);
            if (above) World.CollectAbove(B(self), inactive, list, type); else World.Collect(B(self), true, inactive, list, type);
            return list.Count > 0 ? list[0] : null;
        }
        [Replace] static bool TryGetComponent<T>(GameObject self, out T component) { component = World.Find<T>(B(self)); return component != null; }
        [Replace] static Component TryGetComponentInternal(GameObject self, Type type) => World.Find(B(self), type);
        [Replace] static Array GetComponentsInternal(GameObject self, Type type, bool useSearchTypeAsArrayReturnType, bool recursive, bool includeInactive, bool reverse, object resultList) =>
            Many(B(self), type, useSearchTypeAsArrayReturnType, recursive, includeInactive, reverse, resultList);
        public static Array Many(Body body, Type type, bool typed, bool recursive, bool inactive, bool above, object into)
        {
            var found = new List<Component>();
            Looks.Wanted(body, type);
            if (above) World.CollectAbove(body, inactive, found, type);
            else World.Collect(body, recursive, inactive || !recursive, found, type);
            if (into is IList list)
            {
                list.Clear();
                foreach (var component in found) list.Add(component);
                return null;
            }
            var result = Array.CreateInstance(typed ? type : typeof(Component), found.Count);
            for (var i = 0; i < found.Count; i++) result.SetValue(found[i], i);
            return result;
        }
        [Replace] static Component Internal_AddComponentWithType(GameObject self, Type componentType) => World.AddComponent(B(self), componentType);
        [Replace] static int GetComponentCount(GameObject self) => B(self).Parts.Count;
        [Replace] static Component QueryComponentAtIndex(GameObject self, int index) => (Component)B(self).Parts[index].Managed;
        [Replace] static int GetComponentIndex(GameObject self, Component component) => B(self).Parts.FindIndex(p => ReferenceEquals(p.Managed, component));
        [Replace] static Transform get_transform(GameObject self) => (Transform)B(self).Place.Managed;
        [Replace] static int get_layer(GameObject self) => B(self).Layer;
        [Replace] static void set_layer(GameObject self, int value) { B(self).Layer = value; Looks.Layer(self); }
        [Replace] static bool get_active(GameObject self) => B(self).ActiveInHierarchy;
        [Replace] static void set_active(GameObject self, bool value) => World.Activate(B(self), value);
        [Replace] static void SetActive(GameObject self, bool value) => World.Activate(B(self), value);
        [Replace] static bool get_activeSelf(GameObject self) => B(self).Active;
        [Replace] static bool get_activeInHierarchy(GameObject self) => B(self).ActiveInHierarchy;
        [Replace] static bool get_isStatic(GameObject self) => false;
        [Replace] static void set_isStatic(GameObject self, bool value) { }
        [Replace] static string get_tag(GameObject self) => B(self).Tag;
        [Replace] static void set_tag(GameObject self, string value) => B(self).Tag = value;
        [Replace] static bool CompareTag_Internal(GameObject self, string tag) => B(self).Tag == tag;
        [Replace] static GameObject FindGameObjectWithTag(string tag)
        {
            foreach (var thing in World.All) if (thing is Body b && b.Tag == tag && b.ActiveInHierarchy) return b.Object;
            return null;
        }
        [Replace] static GameObject[] FindGameObjectsWithTag(string tag)
        {
            var found = new List<GameObject>();
            foreach (var thing in World.All) if (thing is Body b && b.Tag == tag && b.ActiveInHierarchy) found.Add(b.Object);
            return found.ToArray();
        }
        [Replace] static GameObject Find(string name)
        {
            var parts = (name ?? "").Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return null;
            foreach (var thing in World.All)
            {
                if (!(thing is Body b) || b.Name != parts[parts.Length - 1] || !b.ActiveInHierarchy) continue;
                var place = b.Place;
                var fits = true;
                for (var i = parts.Length - 2; i >= 0 && fits; i--) { place = place.Parent; fits = place != null && place.Body.Name == parts[i]; }
                if (fits && (!name.StartsWith("/") || place.Parent == null)) return b.Object;
            }
            return null;
        }
        [Replace] static void SendMessage(GameObject self, string methodName, object value, SendMessageOptions options) => Tell(B(self), methodName, value, options, false, false);
        [Replace] static void SendMessageUpwards(GameObject self, string methodName, object value, SendMessageOptions options) => Tell(B(self), methodName, value, options, true, false);
        [Replace] static void BroadcastMessage(GameObject self, string methodName, object parameter, SendMessageOptions options) => Tell(B(self), methodName, parameter, options, false, true);
        public static void Tell(Body body, string method, object value, SendMessageOptions options, bool above, bool below)
        {
            var on = new List<MonoBehaviour>();
            if (above) World.CollectAbove(body, false, on); else World.Collect(body, below, false, on);
            var heard = false;
            foreach (var b in on) heard |= Loop.Send(b, method, value, true);
            if (!heard && options == SendMessageOptions.RequireReceiver) Debug.LogError("SendMessage " + method + " has no receiver!");
        }
        [Replace] static GameObject CreatePrimitive(PrimitiveType type) => World.NewBody(type.ToString()).Object;
    }

    [On(typeof(Component))]
    internal static class ComponentPatches
    {
        private static Part P(Component c) => World.Of<Part>(c);
        [Replace] static Transform get_transform(Component self) => (Transform)P(self).Body.Place.Managed;
        [Replace] static GameObject get_gameObject(Component self) => P(self).Body.Object;
        [Replace] static T GetComponent<T>(Component self) => World.Find<T>(P(self).Body);
        [Replace] static bool TryGetComponent<T>(Component self, out T component) { component = World.Find<T>(P(self).Body); return component != null; }
        [Replace] static Component GetComponent(Component self, string type) => GameObjectPatches.ByName(P(self).Body, type);
        [Replace] static void GetComponentsForListInternal(Component self, Type searchType, object resultList) => GameObjectPatches.Many(P(self).Body, searchType, true, false, true, false, resultList);
        [Replace] static void SendMessage(Component self, string methodName, object value, SendMessageOptions options) => GameObjectPatches.Tell(P(self).Body, methodName, value, options, false, false);
        [Replace] static void SendMessageUpwards(Component self, string methodName, object value, SendMessageOptions options) => GameObjectPatches.Tell(P(self).Body, methodName, value, options, true, false);
        [Replace] static void BroadcastMessage(Component self, string methodName, object parameter, SendMessageOptions options) => GameObjectPatches.Tell(P(self).Body, methodName, parameter, options, false, true);
    }

    [On(typeof(Behaviour))]
    internal static class BehaviourPatches
    {
        [Replace] static bool get_enabled(Behaviour self) => World.Of<Part>(self).Enabled;
        [Replace] static void set_enabled(Behaviour self, bool value) => World.Enable(World.Of<Part>(self), value);
        [Replace] static bool get_isActiveAndEnabled(Behaviour self) { var p = World.Of<Part>(self); return p.Enabled && p.Body.ActiveInHierarchy; }
    }

    [On(typeof(MonoBehaviour))]
    internal static class MonoBehaviourPatches
    {
        [Replace] static void Internal_CancelInvokeAll(MonoBehaviour self) => Loop.Cancel(self, null);
        [Replace] static bool Internal_IsInvokingAll(MonoBehaviour self) => Loop.Waits(self, null);
        [Replace] static void InvokeDelayed(MonoBehaviour self, string methodName, float time, float repeatRate) => Loop.Later(self, methodName, time, repeatRate);
        [Replace] static void CancelInvoke(MonoBehaviour self, string methodName) => Loop.Cancel(self, methodName);
        [Replace] static bool IsInvoking(MonoBehaviour self, string methodName) => Loop.Waits(self, methodName);
        [Replace] static bool IsObjectMonoBehaviour(Object obj) => obj is MonoBehaviour;
        [Replace] static Coroutine StartCoroutineManaged(MonoBehaviour self, string methodName, object value)
        {
            var type = self.GetType();
            var method = Messages.Find(type, methodName, 1) ?? Messages.Find(type, methodName);
            if (method == null) { Debug.LogError("Coroutine '" + methodName + "' couldn't be started!"); return null; }
            return method.Invoke(self, method.GetParameters().Length == 1 ? new[] { value } : null) is IEnumerator steps ? Loop.StartRoutine(self, steps, methodName) : null;
        }
        [Replace] static Coroutine StartCoroutineManaged2(MonoBehaviour self, IEnumerator enumerator) => Loop.StartRoutine(self, enumerator);
        [Replace] static void StopCoroutineManaged(MonoBehaviour self, Coroutine routine) => Loop.Stop(routine);
        [Replace] static void StopCoroutineFromEnumeratorManaged(MonoBehaviour self, IEnumerator routine) => Loop.Stop(World.Of<Part>(self), r => r.First == routine);
        [Replace] static void StopCoroutine(MonoBehaviour self, string methodName) => Loop.Stop(World.Of<Part>(self), r => r.Name == methodName);
        [Replace] static void StopAllCoroutines(MonoBehaviour self) => Loop.StopAll(World.Of<Part>(self));
        [Replace] static bool get_didStart(MonoBehaviour self) => World.Of<Part>(self).Started;
        [Replace] static bool get_didAwake(MonoBehaviour self) => World.Of<Part>(self).Awoken;
        [Replace] static void OnCancellationTokenCreated(MonoBehaviour self) { }
        [Replace] static string GetScriptClassName(MonoBehaviour self) => self.GetType().Name;
    }
    [On(typeof(Coroutine))]
    internal static class CoroutinePatches
    {
        [Replace] static void ReleaseCoroutine(IntPtr ptr) { }
    }
    [On(typeof(ScriptableObject))]
    internal static class ScriptableObjectPatches
    {
        [Replace] static void CreateScriptableObject(ScriptableObject self) { if (World.Get(self) == null) World.Add(new Thing(), self); }
        [Replace] static ScriptableObject CreateScriptableObjectInstanceFromType(Type type, bool applyDefaultsAndReset)
        {
            var made = (ScriptableObject)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
            World.Add(new Thing(), made);
            World.Construct(made, type);
            var messages = Messages.Of(type);
            messages?.Run(made, "Awake");
            messages?.Run(made, "OnEnable");
            return made;
        }
    }

    [On(typeof(Transform))]
    internal static class TransformPatches
    {
        private static Place P(Transform t) => World.Of<Place>(t);
        private static Transform T(Place p) => p == null ? null : (Transform)p.Managed;
        [Replace] static Vector3 get_position(Transform self) => P(self).Position;
        [Replace] static void set_position(Transform self, Vector3 value) => P(self).Position = value;
        [Replace] static Vector3 get_localPosition(Transform self) => P(self).GetLocalPosition();
        [Replace] static void set_localPosition(Transform self, Vector3 value) => P(self).SetLocal(value, null, null);
        [Replace] static Quaternion get_rotation(Transform self) => P(self).Rotation;
        [Replace] static void set_rotation(Transform self, Quaternion value) => P(self).Rotation = value;
        [Replace] static Quaternion get_localRotation(Transform self) => P(self).GetLocalRotation();
        [Replace] static void set_localRotation(Transform self, Quaternion value) => P(self).SetLocal(null, value, null);
        [Replace] static Vector3 get_localScale(Transform self) => P(self).GetLocalScale();
        [Replace] static void set_localScale(Transform self, Vector3 value) => P(self).SetLocal(null, null, value);
        [Replace] static Vector3 get_lossyScale(Transform self) => P(self).LossyScale;
        [Replace] static Transform GetParent(Transform self) => T(P(self).Parent);
        [Replace] static void SetParent(Transform self, Transform parent, bool worldPositionStays) => P(self).SetParent(parent == null ? null : P(parent), worldPositionStays);
        [Replace] static Matrix4x4 get_localToWorldMatrix(Transform self)
        {
            var p = P(self);
            var m = Matrix4x4.identity;
            m.SetColumn(0, p.LocalToWorldVector(Vector3.right));
            m.SetColumn(1, p.LocalToWorldVector(Vector3.up));
            m.SetColumn(2, p.LocalToWorldVector(Vector3.forward));
            var o = p.Position;
            m.SetColumn(3, new Vector4(o.x, o.y, o.z, 1));
            return m;
        }
        [Replace] static Matrix4x4 get_worldToLocalMatrix(Transform self) => get_localToWorldMatrix(self).inverse;
        [Replace] static void SetPositionAndRotation(Transform self, Vector3 position, Quaternion rotation)
        {
            var p = P(self);
            p.SetLocal(p.Parent == null ? position : p.Parent.WorldToLocal(position), p.Parent == null ? rotation : Quaternion.Inverse(p.Parent.Rotation) * rotation, null);
        }
        [Replace] static void SetLocalPositionAndRotation(Transform self, Vector3 localPosition, Quaternion localRotation) => P(self).SetLocal(localPosition, localRotation, null);
        [Replace] static void GetPositionAndRotation(Transform self, out Vector3 position, out Quaternion rotation) { var p = P(self); position = p.Position; rotation = p.Rotation; }
        [Replace] static void GetLocalPositionAndRotation(Transform self, out Vector3 localPosition, out Quaternion localRotation) { var p = P(self); localPosition = p.GetLocalPosition(); localRotation = p.LocalRotation; }
        [Replace] static void RotateAroundInternal(Transform self, Vector3 axis, float angle) => self.rotation = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, axis) * self.rotation;
        [Replace] static void Internal_LookAt(Transform self, Vector3 worldPosition, Vector3 worldUp)
        {
            var forward = worldPosition - self.position;
            if (forward.sqrMagnitude > 1e-12f) self.rotation = Quaternion.LookRotation(forward, worldUp);
        }
        [Replace] static Vector3 TransformDirection(Transform self, Vector3 direction) => P(self).Rotation * direction;
        [Replace] static Vector3 InverseTransformDirection(Transform self, Vector3 direction) => Quaternion.Inverse(P(self).Rotation) * direction;
        [Replace] static Vector3 TransformVector(Transform self, Vector3 vector) => P(self).LocalToWorldVector(vector);
        [Replace] static Vector3 InverseTransformVector(Transform self, Vector3 vector) => P(self).WorldToLocalVector(vector);
        [Replace] static Vector3 TransformPoint(Transform self, Vector3 position) => P(self).LocalToWorld(position);
        [Replace] static Vector3 InverseTransformPoint(Transform self, Vector3 position) => P(self).WorldToLocal(position);
        [Replace] static Transform GetRoot(Transform self) { var p = P(self); while (p.Parent != null) p = p.Parent; return T(p); }
        [Replace] static int get_childCount(Transform self) => P(self).Children.Count;
        [Replace] static int GetChildCount(Transform self) => P(self).Children.Count;
        [Replace] static Transform GetChild(Transform self, int index)
        {
            var children = P(self).Children;
            if (index < 0 || index >= children.Count) throw new UnityException("Transform child out of bounds");
            return T(children[index]);
        }
        [Replace] static void DetachChildren(Transform self) { foreach (var child in P(self).Children.ToArray()) child.SetParent(null, true); }
        [Replace] static void SetAsFirstSibling(Transform self) => SetSiblingIndex(self, 0);
        [Replace] static void SetAsLastSibling(Transform self) => SetSiblingIndex(self, int.MaxValue);
        [Replace] static void SetSiblingIndex(Transform self, int index)
        {
            var p = P(self);
            if (p.Parent == null) return;
            p.Parent.Children.Remove(p);
            p.Parent.Children.Insert(Math.Max(0, Math.Min(index, p.Parent.Children.Count)), p);
        }
        [Replace] static int GetSiblingIndex(Transform self) { var p = P(self); return p.Parent?.Children.IndexOf(p) ?? 0; }
        [Replace] static Transform FindRelativeTransformWithPath(Transform self, string path, bool isActiveOnly)
        {
            var place = P(self);
            foreach (var step in path.Split('/'))
            {
                if (step == "" || step == ".") continue;
                if (step == "..") { place = place.Parent; if (place == null) return null; continue; }
                Place next = null;
                foreach (var child in place.Children) if (child.Body.Name == step && (!isActiveOnly || child.Body.Active)) { next = child; break; }
                if (next == null) return null;
                place = next;
            }
            return T(place);
        }
        [Replace] static bool IsChildOf(Transform self, Transform parent)
        {
            var wanted = P(parent);
            for (var p = P(self); p != null; p = p.Parent) if (p == wanted) return true;
            return false;
        }
        [Replace] static bool get_hasChanged(Transform self) => P(self).Changed;
        [Replace] static void set_hasChanged(Transform self, bool value) => P(self).Changed = value;
        [Replace] static int internal_getHierarchyCapacity(Transform self) => 0;
        [Replace] static int internal_getHierarchyCount(Transform self) { int Count(Place p) { var n = 1; foreach (var c in p.Children) n += Count(c); return n; } return Count(P(self.root)); }
        [Replace] static int GetRotationOrderInternal(Transform self) => (int)RotationOrder.OrderZXY;
        [Replace] static void SetRotationOrderInternal(Transform self, RotationOrder rotationOrder) { }
        [Replace] static Vector3 GetLocalEulerAngles(Transform self, RotationOrder order) => P(self).GetLocalRotation().eulerAngles;
        [Replace] static void SetLocalEulerAngles(Transform self, Vector3 euler, RotationOrder order) => P(self).SetLocal(null, Quaternion.Euler(euler), null);
    }

    [On(typeof(Time))]
    internal static class TimePatches
    {
        [Replace] static float get_time() => (float)(Clock.InFixed ? Clock.Fixed : Clock.Now);
        [Replace] static double get_timeAsDouble() => Clock.InFixed ? Clock.Fixed : Clock.Now;
        [Replace] static float get_timeSinceLevelLoad() => (float)(Clock.Now - Clock.Level);
        [Replace] static double get_timeSinceLevelLoadAsDouble() => Clock.Now - Clock.Level;
        [Replace] static float get_deltaTime() => Clock.InFixed ? Clock.Step : Clock.Delta;
        [Replace] static float get_fixedTime() => (float)Clock.Fixed;
        [Replace] static double get_fixedTimeAsDouble() => Clock.Fixed;
        [Replace] static float get_unscaledTime() => (float)Clock.Unscaled;
        [Replace] static double get_unscaledTimeAsDouble() => Clock.Unscaled;
        [Replace] static float get_fixedUnscaledTime() => (float)Clock.Unscaled;
        [Replace] static double get_fixedUnscaledTimeAsDouble() => Clock.Unscaled;
        [Replace] static float get_unscaledDeltaTime() => Clock.InFixed ? Clock.Step : Clock.UnscaledDelta;
        [Replace] static float get_fixedUnscaledDeltaTime() => Clock.Step;
        [Replace] static float get_fixedDeltaTime() => Clock.Step;
        [Replace] static void set_fixedDeltaTime(float value) => Clock.Step = Math.Max(0.0001f, value);
        [Replace] static float get_maximumDeltaTime() => Clock.Most;
        [Replace] static void set_maximumDeltaTime(float value) => Clock.Most = value;
        [Replace] static float get_smoothDeltaTime() => Clock.Smooth;
        [Replace] static float get_timeScale() => Clock.Scale;
        [Replace] static void set_timeScale(float value) => Clock.Scale = Math.Max(0, value);
        [Replace] static int get_frameCount() => Clock.Frame;
        [Replace] static int get_renderedFrameCount() => Clock.Frame;
        [Replace] static float get_realtimeSinceStartup() => (float)Clock.Real;
        [Replace] static double get_realtimeSinceStartupAsDouble() => Clock.Real;
        [Replace] static bool get_inFixedTimeStep() => Clock.InFixed;
    }
}
