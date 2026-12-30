// The rest of the engine: logs, the application, scenes, layers, and copies of objects.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace VeloxSL.Bridge.Engine
{
    [On("UnityEngine.CoreModule|UnityEngine.DebugLogHandler")]
    internal static class DebugPatches
    {
        [Replace] static void Internal_Log(LogType level, LogOption options, string msg, Object obj) => Say(level, msg, Environment.StackTrace);
        [Replace] static void Internal_LogException(Exception ex, Object obj)
        {
            if (ex == null) { Say(LogType.Exception, "null", ""); return; }
            var trace = ex.InnerException == null ? ex.StackTrace ?? "" : ex.ToString();
            var text = ex.GetType().Name + ": " + ex.Message;
            var show = New(ex.GetType().Name + trace, out var more);
            Say(LogType.Exception, text, trace, show, more == 0 ? "" : "\n  This came " + more + " more times since it was here last.");
        }
        /// <summary>When an error was in the console last, and how often it came since then. The official server writes such errors to a file. Here they are to be
        /// seen, but one that comes in every frame would be all there is to see.</summary>
        private static readonly Dictionary<string, (DateTime At, int More)> known = new Dictionary<string, (DateTime, int)>();
        private static bool New(string error, out int more)
        {
            lock (known)
            {
                var now = DateTime.UtcNow;
                var before = known.TryGetValue(error, out var last);
                more = before ? last.More : 0;
                if (before && (now - last.At).TotalSeconds < 60) { known[error] = (last.At, more + 1); return false; }
                if (known.Count > 1000) known.Clear();
                known[error] = (now, 0);
                return true;
            }
        }
        private static void Say(LogType level, string text, string trace, bool show = true, string after = "")
        {
            if (show) Log.Write(level == LogType.Log ? Log.Info : level == LogType.Warning ? Log.Warn : Log.Error, level == LogType.Exception ? text + "\n" + trace + after : text);
            try { Application.CallLogCallback(text, trace, level, Loop.OnMainThread); }
            catch (Exception e) { Log.Write(Log.Error, "A listener of the engine's log failed: " + e); }
        }
    }
    [On(typeof(Debug))]
    internal static class DebugSwitches
    {
        [Replace] static bool get_isDebugBuild() => false;
        [Replace] static void DrawLine(Vector3 start, Vector3 end, Color color, float duration, bool depthTest) { }
        [Replace] static bool get_developerConsoleVisible() => false;
        [Replace] static void ClearDeveloperConsole() { }
    }

    [On(typeof(Application))]
    internal static class ApplicationPatches
    {
        [Replace] static void Quit(int exitCode) => Server.Native.Shutdown();
        [Replace] static void Quit() => Server.Native.Shutdown();
        [Replace] static bool get_isPlaying() => true;
        [Replace] static bool get_isFocused() => true;
        [Replace] static bool get_isBatchMode() => true;
        [Replace] static bool get_runInBackground() => true;
        [Replace] static void set_runInBackground(bool value) { }
        [Replace] static int get_targetFrameRate() => Rate;
        [Replace] static void set_targetFrameRate(int value)
        {
            Rate = value;
            // The game's own code reads the same configuration as the server, before any plugin is there.
            if (Acts.Shared.Begun) Acts.Shared.Tell(Acts.Shared.OfServer, 0, 3, value);
        }
        public static int Rate = 60;
        [Replace] static void SetLogCallbackDefined(bool defined) { }
        [Replace] static StackTraceLogType GetStackTraceLogType(LogType logType) => StackTraceLogType.ScriptOnly;
        [Replace] static void SetStackTraceLogType(LogType logType, StackTraceLogType stackTraceType) { }
        [Replace] static RuntimePlatform get_platform() => Path.DirectorySeparatorChar == '/' ? RuntimePlatform.LinuxServer : RuntimePlatform.WindowsServer;
        [Replace] static SystemLanguage get_systemLanguage() => SystemLanguage.English;
        [Replace] static NetworkReachability get_internetReachability() => NetworkReachability.ReachableViaLocalAreaNetwork;
        [Replace] static bool IsPlaying(Object obj) => true;
        [Replace] static string get_dataPath() => Server.Native.DataPath;
        [Replace] static string get_streamingAssetsPath() => Path.Combine(Server.Native.DataPath, "StreamingAssets");
        [Replace] static string get_persistentDataPath() => Server.Native.AppFolder;
        [Replace] static string get_temporaryCachePath() => Path.GetTempPath();
        [Replace] static string get_unityVersion() => Server.Native.UnityVersion;
        [Replace] static string get_version() => Server.Native.GameVersion;
        [Replace] static string get_productName() => "SCP Secret Laboratory";
        [Replace] static string get_companyName() => "Northwood Studios";
        [Replace] static string get_identifier() => "com.NorthwoodStudios.SCPSL";
        [Replace] static string get_buildGUID() => "";
        [Replace] static string get_consoleLogPath() => "";
    }

    /// <summary>There is one scene, the facility. With every round it is loaded again.</summary>
    [On(typeof(SceneManager))]
    internal static class SceneManagerPatches
    {
        public static unsafe Scene Facility { get { Scene scene = default; *(int*)&scene = 1; return scene; } }
        [Replace] static int get_sceneCount() => 1;
        [Replace] static int get_loadedSceneCount() => 1;
        [Replace] static Scene GetActiveScene() => Facility;
        [Replace] static bool SetActiveScene(Scene scene) => true;
        [Replace] static Scene GetSceneByName(string name) => name == "Facility" ? Facility : default;
        [Replace] static Scene GetSceneAt(int index) => index == 0 ? Facility : throw new IndexOutOfRangeException();
        [Replace] static void MoveGameObjectToScene(GameObject go, Scene scene) { if (go.transform.parent == null) World.Of<Body>(go).Stays = false; }
        /// <summary>A new round is like a scene that is loaded again.</summary>
        public static void Loaded()
        {
            Game.Handlers.ToPlugins(SceneManager.sceneUnloaded, Facility);
            Game.Handlers.ToPlugins(SceneManager.activeSceneChanged, Facility, Facility);
            Game.Handlers.ToPlugins(SceneManager.sceneLoaded, Facility, LoadSceneMode.Single);
        }
    }
    [On(typeof(Scene))]
    internal static class ScenePatches
    {
        private static bool Is(ref Scene s) => s == SceneManagerPatches.Facility;
        [Replace] static string get_name(ref Scene s) => Is(ref s) ? "Facility" : "";
        [Replace] static string get_path(ref Scene s) => Is(ref s) ? "Assets/_Scenes/Facility.unity" : "";
        [Replace] static bool get_isLoaded(ref Scene s) => Is(ref s);
        [Replace] static bool IsValid(ref Scene s) => Is(ref s);
        [Replace] static int get_buildIndex(ref Scene s) => Is(ref s) ? 2 : -1;
        [Replace] static int get_rootCount(ref Scene s) => Is(ref s) ? GetRootGameObjects(ref s).Length : 0;
        [Replace] static GameObject[] GetRootGameObjects(ref Scene s)
        {
            var found = new List<GameObject>();
            foreach (var thing in World.All) if (thing is Body b && !b.Asset && b.Place.Parent == null) found.Add(b.Object);
            return found.ToArray();
        }
    }
    [On(typeof(GameObject))]
    internal static class GameObjectScene
    {
        [Replace] static Scene get_scene(GameObject self) { var b = World.Of<Body>(self); return b.Asset ? default : SceneManagerPatches.Facility; }
    }

    [On(typeof(LayerMask))]
    internal static class LayerPatches
    {
        /// <summary>From the settings of the game.</summary>
        public static string[] Names = new string[32];
        [Replace] static string LayerToName(int layer) => layer >= 0 && layer < 32 ? Names[layer] ?? "" : "";
        [Replace] static int NameToLayer(string layerName) => string.IsNullOrEmpty(layerName) ? -1 : Array.IndexOf(Names, layerName);
    }

    /// <summary>Which fields of a class Unity saves, and so copies.</summary>
    internal static class Fields
    {
        private static readonly Dictionary<Type, FieldInfo[]> known = new Dictionary<Type, FieldInfo[]>();
        public static FieldInfo[] Of(Type type)
        {
            if (known.TryGetValue(type, out var fields)) return fields;
            var list = new List<FieldInfo>();
            var chain = new Stack<Type>();
            for (var t = type; t != null && t != typeof(object) && t != typeof(ValueType) && !Engine(t); t = t.BaseType) chain.Push(t);
            foreach (var t in chain)
                foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (Saved(f)) list.Add(f);
            return known[type] = list.ToArray();
        }
        private static bool Engine(Type t) => t == typeof(MonoBehaviour) || t == typeof(ScriptableObject) || t == typeof(Component) || t == typeof(Behaviour) || t == typeof(Object);
        private static bool Saved(FieldInfo f)
        {
            if (f.IsLiteral || f.IsInitOnly || f.IsNotSerialized) return false;
            if (!f.IsPublic && !f.IsDefined(typeof(SerializeField), true) && !f.IsDefined(typeof(SerializeReference), true)) return false;
            return f.IsDefined(typeof(SerializeReference), true) || Can(f.FieldType, 0);
        }
        public static Type Element(Type t)
        {
            if (t.IsArray) return t.GetArrayRank() == 1 ? t.GetElementType() : null;
            return t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>) ? t.GetGenericArguments()[0] : null;
        }
        public static bool Can(Type t, int depth)
        {
            var element = Element(t);
            if (element != null) return depth == 0 && Can(element, 1);
            if (t.IsPrimitive) return t != typeof(IntPtr) && t != typeof(UIntPtr);
            if (t == typeof(string) || t.IsEnum) return true;
            if (typeof(Object).IsAssignableFrom(t) || t == typeof(AnimationCurve) || t == typeof(Gradient) || t == typeof(RectOffset)) return true;
            if (t.IsAbstract || t.IsInterface || t.IsArray || typeof(Delegate).IsAssignableFrom(t) || t == typeof(object) || t.IsGenericParameter) return false;
            var home = t.Assembly.GetName().Name;
            if (home == "mscorlib" || home.StartsWith("System")) return false;
            if (home.StartsWith("UnityEngine") && t.IsValueType) return true;
            return t.IsDefined(typeof(SerializableAttribute), false);
        }
    }

    /// <summary>Object.Instantiate.</summary>
    internal static class Cloning
    {
        public static Object Clone(Object original, Transform parent, Vector3? position, Quaternion? rotation, bool stay)
        {
            var thing = World.Get(original) ?? throw new ArgumentException("The Object you want to instantiate is null.");
            if (thing is Body || thing is Part)
            {
                var body = thing as Body ?? ((Part)thing).Body;
                var map = new Dictionary<object, object>(ReferenceComparer.Instance);
                var copy = Copy(body, map);
                copy.Name = body.Name + "(Clone)";
                foreach (var pair in new List<KeyValuePair<object, object>>(map))
                    if (pair.Key is Component from && !(from is Transform)) CopyFields(from, pair.Value, map);
                if (parent != null) copy.Place.SetParent(World.Of<Place>(parent), stay);
                if (position.HasValue) copy.Place.Position = position.Value;
                if (rotation.HasValue) copy.Place.Rotation = rotation.Value;
                if (copy.ActiveInHierarchy) World.Show(copy);
                return (Object)map[original];
            }
            if (original is ScriptableObject)
            {
                var made = ScriptableObject.CreateInstance(original.GetType());
                made.name = original.name + "(Clone)";
                CopyFields(original, made, new Dictionary<object, object>(ReferenceComparer.Instance));
                return made;
            }
            // Pictures, sounds and materials: nobody sees or hears them here.
            var same = (Object)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(original.GetType());
            World.Add(new Thing { Name = thing.Name + "(Clone)" }, same);
            return same;
        }
        private static Body Copy(Body body, Dictionary<object, object> map)
        {
            var copy = World.NewBody(body.Name, null, body.Place.Managed.GetType());
            copy.Active = body.Active; copy.Layer = body.Layer; copy.Tag = body.Tag;
            copy.Place.LocalPosition = body.Place.GetLocalPosition(); copy.Place.LocalRotation = body.Place.LocalRotation; copy.Place.LocalScale = body.Place.LocalScale;
            map[body.Managed] = copy.Managed;
            map[body.Place.Managed] = copy.Place.Managed;
            foreach (var part in body.Parts)
            {
                if (part is Place) continue;
                var type = part.Managed.GetType();
                var made = (Component)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
                var p = World.Attach(copy, made, false);
                p.Enabled = part.Enabled;
                p.Shape = part.Shape?.Copy();
                p.Built = part.Built;
                if (p.Shape != null && p.Shape.Trigger) Contacts.Zone((Collider)made);
                p.Messages = Messages.Of(type);
                World.Construct(made, type);
                map[part.Managed] = made;
            }
            foreach (var child in body.Place.Children)
            {
                var c = Copy(child.Body, map);
                c.Place.Parent = copy.Place;
                copy.Place.Children.Add(c.Place);
            }
            return copy;
        }
        private static void CopyFields(object from, object to, Dictionary<object, object> map)
        {
            foreach (var f in Fields.Of(from.GetType())) f.SetValue(to, Copy(f.GetValue(from), f.FieldType, map));
        }
        private static object Copy(object value, Type type, Dictionary<object, object> map)
        {
            switch (value)
            {
                case null: return null;
                case Object o: return map.TryGetValue(o, out var other) ? other : o;
                case string s: return s;
                case AnimationCurve curve: return Curves.Copy(curve);
                case Gradient gradient: return Gradients.Copy(gradient);
            }
            var element = Fields.Element(type);
            if (value is Array array)
            {
                var copy = Array.CreateInstance(element ?? type.GetElementType(), array.Length);
                for (var i = 0; i < array.Length; i++) copy.SetValue(Copy(array.GetValue(i), element, map), i);
                return copy;
            }
            if (value is IList list && element != null)
            {
                var copy = (IList)Activator.CreateInstance(type);
                foreach (var item in list) copy.Add(Copy(item, element, map));
                return copy;
            }
            var actual = value.GetType();
            if (actual.IsPrimitive || actual.IsEnum || actual.IsValueType && actual.Assembly.GetName().Name.StartsWith("UnityEngine")) return value;
            var made = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(actual);
            if (!actual.IsValueType) World.Construct(made, actual);
            CopyFields(value, made, map);
            return made;
        }
    }
    internal sealed class ReferenceComparer : IEqualityComparer<object>
    {
        public static readonly ReferenceComparer Instance = new ReferenceComparer();
        bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
        int IEqualityComparer<object>.GetHashCode(object o) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
    }

    /// <summary>Nobody hears it, but whoever makes a sound goes on with what it got.</summary>
    [On(typeof(AudioClip))]
    internal static class ClipPatches
    {
        [Replace]
        static AudioClip Construct_Internal()
        {
            var made = (AudioClip)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(AudioClip));
            World.Add(new Thing(), made);
            return made;
        }
    }
}
