// Reads what the bridge needs from the data files of the dedicated server: items, roles, the player and other prefabs, with the
// values the designers of the game gave them.
//
// Unity writes the fields of a component one after another, in the order of their declaration, without names. What is there
// follows from the classes themselves.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VeloxSL.Bridge.Engine
{
    internal static class Assets
    {
        private struct Entry
        {
            public long Start;
            public int Size, Type;
        }
        private sealed class File
        {
            public string Name;
            public FileStream Stream;
            public readonly Dictionary<long, Entry> Entries = new Dictionary<long, Entry>();
            public int[] Classes;
            public int[] ScriptOf;
            /// <summary>The .NET class of each kind of object, once somebody asked for it.</summary>
            public Type[] Types;
            public bool[] Known;
            /// <summary>The objects that have something a server needs, and those above them.</summary>
            public HashSet<long> Kept;
            /// <summary>The object above an object, or 0.</summary>
            public readonly Dictionary<long, long> Above = new Dictionary<long, long>();
            public (int File, long Id)[] Scripts;
            public string[] Others;
            /// <summary>The objects that were made already.</summary>
            public readonly Dictionary<long, Object> Made = new Dictionary<long, Object>();

            public byte[] Read(Entry e) => Read(e, e.Size);
            /// <summary>The first bytes of an object.</summary>
            public byte[] Read(Entry e, int size)
            {
                var bytes = new byte[Math.Min(size, e.Size)];
                Stream.Position = e.Start;
                for (var at = 0; at < bytes.Length;)
                {
                    var n = Stream.Read(bytes, at, bytes.Length - at);
                    if (n <= 0) throw new EndOfStreamException(Name);
                    at += n;
                }
                return bytes;
            }
        }

        private static readonly Dictionary<string, File> files = new Dictionary<string, File>();
        private static List<(string Path, File File, long Id)> resources;
        /// <summary>How many components were read, and those whose size was not what their class says.</summary>
        public static int Count;
        public static readonly SortedDictionary<string, string> Odd = new SortedDictionary<string, string>();

        private static File Open(string name)
        {
            if (files.TryGetValue(name, out var file)) return file;
            var path = Path.Combine(Server.Native.DataPath, name);
            if (!System.IO.File.Exists(path)) return files[name] = null;
            file = new File { Name = name, Stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1) };
            var head = new byte[48];
            file.Stream.Read(head, 0, head.Length);
            uint Big(int at) => (uint)(head[at] << 24 | head[at + 1] << 16 | head[at + 2] << 8 | head[at + 3]);
            if (Big(8) != 22 || head[16] != 0) throw new InvalidDataException(name + " has format " + Big(8) + ", which this version of VeloxSL does not know.");
            var data = (long)Big(32) << 32 | Big(36);
            var meta = new byte[Big(20)];
            file.Stream.Position = 48;
            for (var at = 0; at < meta.Length;)
            {
                var n = file.Stream.Read(meta, at, meta.Length - at);
                if (n <= 0) break;
                at += n;
            }
            var c = new Cursor(meta);
            Server.Native.UnityVersion = c.Name();
            c.Int();
            if (c.Byte() != 0) throw new InvalidDataException(name + " has type trees.");
            var types = c.Int();
            file.Classes = new int[types];
            file.Types = new Type[types];
            file.Known = new bool[types];
            file.ScriptOf = new int[types];
            for (var i = 0; i < types; i++)
            {
                file.Classes[i] = c.Int();
                c.Byte();
                file.ScriptOf[i] = (short)c.Short();
                c.At += file.Classes[i] == 114 ? 32 : 16;
            }
            var count = c.Int();
            for (var i = 0; i < count; i++)
            {
                c.AlignTo(4, 48);
                var id = c.Long();
                file.Entries[id] = new Entry { Start = c.Long() + data, Size = c.Int(), Type = c.Int() };
            }
            file.Scripts = new (int, long)[c.Int()];
            for (var i = 0; i < file.Scripts.Length; i++)
            {
                var f = c.Int();
                c.AlignTo(4, 48);
                file.Scripts[i] = (f, c.Long());
            }
            file.Others = new string[c.Int()];
            for (var i = 0; i < file.Others.Length; i++)
            {
                c.Name();
                c.At += 20;
                file.Others[i] = Path.GetFileName(c.Name());
            }
            return files[name] = file;
        }
        private static uint[] layers;
        /// <summary>Which layers of objects touch which others: a list of 32 numbers in the settings of the physics engine.</summary>
        public static uint[] Layers()
        {
            if (layers != null) return layers;
            var file = Open("globalgamemanagers");
            if (file != null)
                foreach (var entry in file.Entries.Values)
                {
                    if (file.Classes[entry.Type] != 55) continue;
                    var c = new Cursor(file.Read(entry));
                    for (var at = 0; at + 132 <= c.Data.Length; at += 4)
                    {
                        c.At = at;
                        if (c.Int() != 32) continue;
                        var found = new uint[32];
                        for (var i = 0; i < 32; i++) found[i] = (uint)c.Int();
                        var pairs = true;
                        for (var i = 0; i < 32; i++) for (var j = 0; j < i; j++) pairs &= (found[i] >> j & 1) == (found[j] >> i & 1);
                        if (pairs) return layers = found;
                    }
                }
            layers = new uint[32];
            for (var i = 0; i < 32; i++) layers[i] = uint.MaxValue;
            return layers;
        }
        private static File Other(File from, int index) => index == 0 ? from : index <= from.Others.Length ? Open(from.Others[index - 1]) : null;

        /// <summary>The bytes of an object.</summary>
        internal struct Cursor
        {
            public readonly byte[] Data;
            public int At;
            public Cursor(byte[] data) { Data = data; At = 0; }
            public byte Byte() => Data[At++];
            public ushort Short() { var v = BitConverter.ToUInt16(Data, At); At += 2; return v; }
            public int Int() { var v = BitConverter.ToInt32(Data, At); At += 4; return v; }
            public long Long() { var v = BitConverter.ToInt64(Data, At); At += 8; return v; }
            public float Float() { var v = BitConverter.ToSingle(Data, At); At += 4; return v; }
            public double Double() { var v = BitConverter.ToDouble(Data, At); At += 8; return v; }
            public void Align() => At = At + 3 & ~3;
            public void AlignTo(int to, int shift) => At = (At + shift + to - 1) / to * to - shift;
            public string Name()
            {
                var end = Array.IndexOf(Data, (byte)0, At);
                var name = Encoding.UTF8.GetString(Data, At, end - At);
                At = end + 1;
                return name;
            }
            public string Text()
            {
                var length = Int();
                var text = Encoding.UTF8.GetString(Data, At, length);
                At += length;
                Align();
                return text;
            }
            public Vector3 Vector3() => new Vector3(Float(), Float(), Float());
            public Quaternion Quaternion() => new Quaternion(Float(), Float(), Float(), Float());
        }

        /// <summary>The classes of the engine by their numbers.</summary>
        private static readonly Dictionary<int, string> engine = new Dictionary<int, string>
        {
            [20] = "Camera", [21] = "Material", [23] = "MeshRenderer", [28] = "Texture2D", [33] = "MeshFilter", [43] = "Mesh", [48] = "Shader", [49] = "TextAsset", [54] = "Rigidbody,PhysicsModule",
            [64] = "MeshCollider,PhysicsModule", [65] = "BoxCollider,PhysicsModule", [74] = "AnimationClip,AnimationModule", [81] = "AudioListener,AudioModule", [82] = "AudioSource,AudioModule",
            [83] = "AudioClip,AudioModule", [84] = "RenderTexture", [89] = "Cubemap", [90] = "Avatar,AnimationModule", [91] = "AnimatorController,AnimationModule", [95] = "Animator,AnimationModule",
            [96] = "TrailRenderer", [108] = "Light", [111] = "Animation,AnimationModule", [120] = "LineRenderer", [128] = "Font,TextRenderingModule", [134] = "PhysicsMaterial,PhysicsModule",
            [135] = "SphereCollider,PhysicsModule", [136] = "CapsuleCollider,PhysicsModule", [137] = "SkinnedMeshRenderer", [143] = "CharacterController,PhysicsModule", [144] = "CharacterJoint,PhysicsModule",
            [153] = "ConfigurableJoint,PhysicsModule", [205] = "LODGroup", [212] = "SpriteRenderer", [213] = "Sprite", [215] = "ReflectionProbe", [221] = "AnimatorOverrideController,AnimationModule",
        };
        /// <summary>The class of an object of the file, or null if there is none here.</summary>
        private static Type TypeOf(File file, int kind)
        {
            if (file.Known[kind]) return file.Types[kind];
            file.Known[kind] = true;
            var number = file.Classes[kind];
            return file.Types[kind] = number == 1 ? typeof(GameObject) : number == 4 ? typeof(Transform) : number == 224 ? typeof(RectTransform) : number == 114 ? ScriptType(file, kind) : EngineType(number);
        }
        private static Type ScriptType(File file, Entry entry) => TypeOf(file, entry.Type);
        private static Type ScriptType(File file, int kind)
        {
            var index = file.ScriptOf[kind];
            if (index < 0 || index >= file.Scripts.Length) return null;
            var home = Other(file, file.Scripts[index].File);
            if (home == null || !home.Entries.TryGetValue(file.Scripts[index].Id, out var script)) return null;
            Type type;
            var c = new Cursor(home.Read(script));
            c.Text();
            c.Int();
            c.At += 16;
            string name = c.Text(), space = c.Text(), assembly = c.Text();
            if (assembly.EndsWith(".dll")) assembly = assembly.Substring(0, assembly.Length - 4);
            try
            {
                type = Assembly.Load(assembly).GetType(space == "" ? name : space + "." + name, false);
                // A class whose base is missing only says so when it is used.
                if (type != null && !typeof(Object).IsAssignableFrom(type)) type = null;
            }
            catch (Exception) { type = null; }
            if (type == null) Odd["? " + space + "." + name] = "not in " + assembly;
            return type;
        }
        private static Type EngineType(int number)
        {
            if (!engine.TryGetValue(number, out var name)) return null;
            var parts = name.Split(',');
            var assembly = "UnityEngine." + (parts.Length > 1 ? parts[1] : "CoreModule");
            try { return Assembly.Load(assembly).GetType("UnityEngine." + parts[0], false); }
            catch (Exception) { return null; }
        }

        /// <summary>Every object of the game's resource folder below a path, like <c>Defined Items</c>.</summary>
        public static List<Object> Resources(string folder, Type type)
        {
            if (resources == null)
            {
                resources = new List<(string, File, long)>();
                var file = Open("globalgamemanagers");
                if (file != null)
                    foreach (var entry in file.Entries.Values)
                    {
                        if (file.Classes[entry.Type] != 147) continue;
                        var c = new Cursor(file.Read(entry));
                        var count = c.Int();
                        for (var i = 0; i < count; i++)
                        {
                            var path = c.Text();
                            var other = Other(file, c.Int());
                            var id = c.Long();
                            if (other != null) resources.Add((path, other, id));
                        }
                    }
            }
            var found = new List<Object>();
            folder = (folder ?? "").Trim('/').ToLowerInvariant();
            foreach (var r in resources)
            {
                var path = r.Path.ToLowerInvariant();
                if (folder != "" && path != folder && !path.StartsWith(folder + "/")) continue;
                if (!Fits(r.File, r.Id, type)) continue;
                var o = Load(r.File, r.Id);
                if (o is GameObject g && !typeof(GameObject).IsAssignableFrom(type) && type != typeof(Object)) o = World.Find(World.Of<Body>(g), type);
                if (o is object && type.IsInstanceOfType(o)) { Fill(o); found.Add(o); }
            }
            return found;
        }
        /// <summary>Whether loading an object can give one of a type, without loading it.</summary>
        private static bool Fits(File file, long id, Type type)
        {
            if (!file.Entries.TryGetValue(id, out var e)) return false;
            var number = file.Classes[e.Type];
            if (number == 1) return type == typeof(Object) || type == typeof(GameObject) || typeof(Component).IsAssignableFrom(type) || type.IsInterface;
            if (number == 114) { var t = ScriptType(file, e); return t != null && type.IsAssignableFrom(t); }
            var made = EngineType(number);
            return made != null && type.IsAssignableFrom(made);
        }

        private static Dictionary<string, List<(File File, long Id)>> database;
        /// <summary>What the game's own list of its resources has of a type, like all items.</summary>
        public static List<Object> Database(Type type)
        {
            if (database == null)
            {
                database = new Dictionary<string, List<(File, long)>>();
                foreach (var (file, id) in Named("fastresources/fastresources"))
                {
                    var c = new Cursor(file.Read(file.Entries[id])) { At = 28 };
                    c.Text();
                    var types = c.Int();
                    for (var i = 0; i < types; i++) database[c.Text().Split(',')[0]] = References(ref c, file);
                }
                foreach (var (file, id) in Named("fastresources/netfastresources"))
                {
                    var c = new Cursor(file.Read(file.Entries[id])) { At = 28 };
                    c.Text();
                    database["*"] = References(ref c, file);
                }
            }
            var found = new List<Object>();
            if (!database.TryGetValue(type.FullName, out var ids)) return found;
            foreach (var (file, id) in ids)
            {
                var o = Load(file, id);
                if (!type.IsInstanceOfType(o)) continue;
                Fill(o);
                found.Add(o);
            }
            return found;
        }
        /// <summary>The prefabs of everything the server can spawn.</summary>
        public static List<GameObject> Spawnable()
        {
            Database(typeof(Assets));
            var found = new List<GameObject>();
            if (database.TryGetValue("*", out var ids))
                foreach (var (file, id) in ids)
                    if (Load(file, id) is Component c) { Fill(c); found.Add(c.gameObject); }
            return found;
        }
        private static List<(File, long)> References(ref Cursor c, File file)
        {
            var list = new List<(File, long)>();
            var count = c.Int();
            for (var i = 0; i < count; i++)
            {
                var other = Other(file, c.Int());
                var id = c.Long();
                if (other != null && id != 0) list.Add((other, id));
            }
            return list;
        }
        private static List<(File File, long Id)> Named(string path)
        {
            Resources("*", typeof(Object));
            return resources.FindAll(r => r.Path.Equals(path, StringComparison.OrdinalIgnoreCase)).ConvertAll(r => (r.File, r.Id));
        }
        /// <summary>The first prefab with a component of exactly this type.</summary>
        public static GameObject With(Type type, params string[] names)
        {
            foreach (var name in names)
            {
                var file = Open(name);
                if (file == null) continue;
                foreach (var pair in file.Entries)
                {
                    if (file.Classes[pair.Value.Type] != 114 || ScriptType(file, pair.Value) != type) continue;
                    if (Load(file, pair.Key) is Component c) { Fill(c); return c.gameObject; }
                }
            }
            return null;
        }

        private static Dictionary<uint, (File File, long Id)> spawnable;
        private static Dictionary<ulong, long> scene;
        private const string Level = "level2";
        /// <summary>The number of an object of the network, and the one of an object of the scene.</summary>
        private static (uint Asset, ulong Scene) Identity(File file, Entry entry)
        {
            // Object, enabled, script and an empty name come before the fields of the class.
            var c = new Cursor(file.Read(entry, 64)) { At = 28 };
            c.Text();
            var scene = (ulong)c.Long();
            return ((uint)c.Int(), scene);
        }
        private static IEnumerable<(long Object, Entry Entry)> Identities(File file)
        {
            foreach (var entry in file.Entries.Values)
            {
                if (file.Classes[entry.Type] != 114 || TypeOf(file, entry.Type) != typeof(Mirror.NetworkIdentity)) continue;
                var c = new Cursor(file.Read(entry, 12));
                c.Int();
                yield return (c.Long(), entry);
            }
        }
        /// <summary>The prefab of what the server spawns under this number.</summary>
        public static GameObject Spawned(uint asset)
        {
            if (spawnable == null)
            {
                spawnable = new Dictionary<uint, (File, long)>();
#if V14
                foreach (var name in new[] { "resources.assets", "sharedassets2.assets", "sharedassets1.assets" })
#else
                foreach (var name in new[] { "resources.assets", "sharedassets2.assets" })
#endif
                {
                    var file = Open(name);
                    if (file == null) continue;
                    foreach (var (on, entry) in Identities(file))
                    {
                        var number = Identity(file, entry).Asset;
                        if (number != 0 && Above(file, on) == 0 && !spawnable.ContainsKey(number)) spawnable[number] = (file, on);
                    }
                }
            }
            if (!spawnable.TryGetValue(asset, out var where) || !(Load(where.File, where.Id) is GameObject prefab)) return null;
            Fill(prefab);
            return prefab;
        }
        /// <summary>An object of the facility's scene.</summary>
        public static GameObject InScene(ulong number)
        {
            var file = Open(Level);
            if (file == null) return null;
            if (scene == null)
            {
                scene = new Dictionary<ulong, long>();
                foreach (var (on, entry) in Identities(file)) scene[Identity(file, entry).Scene] = on;
            }
            if (!scene.TryGetValue(number, out var id) || !(Load(file, id) is GameObject found)) return null;
            Fill(found);
            return found;
        }

        /// <summary>A prefab by its place in the files.</summary>
        public static GameObject At(string name, long id)
        {
            var file = Open(name);
            var found = Load(file, id);
            return found as GameObject ?? (found as Component)?.gameObject;
        }

        private static Object Load(File file, long id)
        {
            if (id == 0 || file == null) return null;
            if (file.Made.TryGetValue(id, out var made)) return made;
            if (!file.Entries.TryGetValue(id, out var entry)) return null;
            var number = file.Classes[entry.Type];
            if (number == 1) { Hierarchy(file, id); return file.Made.TryGetValue(id, out made) ? made : null; }
            if (number == 114)
            {
                var type = ScriptType(file, entry);
                if (type != null && Useless(type)) return file.Made[id] = null;
                var c = new Cursor(file.Read(entry, 12));
                var on = c.Int() == 0 ? c.Long() : 0;
                if (on != 0) { Load(file, on); return file.Made.TryGetValue(id, out made) ? made : null; }
                if (type == null || !typeof(ScriptableObject).IsAssignableFrom(type)) return file.Made[id] = null;
                var asset = (Object)FormatterServices.GetUninitializedObject(type);
                World.Add(new Thing { Asset = true }, asset);
                file.Made[id] = asset;
                World.Construct(asset, type);
                pending[asset] = (file, entry);
                Fill(asset);
                return asset;
            }
            var native = TypeOf(file, entry.Type);
            if (native == null) return file.Made[id] = null;
            if (Useless(native)) return file.Made[id] = Unseen(native);
            if (typeof(Component).IsAssignableFrom(native))
            {
                var c = new Cursor(file.Read(entry, 12));
                if (c.Int() == 0) Load(file, c.Long());
                return file.Made.TryGetValue(id, out made) ? made : null;
            }
            var thing = (Object)FormatterServices.GetUninitializedObject(native);
            string name = "";
            if (entry.Size < 1 << 20) try { name = new Cursor(file.Read(entry)).Text(); } catch (Exception) { }
            World.Add(new Thing { Asset = true, Name = name }, thing);
            return file.Made[id] = thing;
        }

        // Components whose fields nobody read yet.
        private static readonly Dictionary<object, (File File, Entry Entry)> pending = new Dictionary<object, (File, Entry)>(ReferenceComparer.Instance);

        /// <summary>What nobody sees or hears on a server. Objects that have nothing else are left out.</summary>
        private static bool Useless(Type type)
        {
            // The network counts its components.
            if (typeof(Mirror.NetworkBehaviour).IsAssignableFrom(type)) return false;
            if (typeof(Renderer).IsAssignableFrom(type) || type == typeof(MeshFilter) || type == typeof(LODGroup) || type == typeof(ReflectionProbe)) return true;
            var space = type.Namespace ?? "";
            if (space.StartsWith("UnityEngine.UI") || space.StartsWith("UnityEngine.Rendering") || space.StartsWith("TMPro") || space.StartsWith("ProgressiveCulling") || space.StartsWith("FacilitySoundtrack") || space.StartsWith("RoomDecorations")) return true;
            return decor.Contains(type.Name);
        }
        private static readonly HashSet<string> decor = new HashSet<string>
        {
            "RoomLight", "Clutter", "ClutterSpawner", "ClutterBlocker", "TextLanguageReplacer", "FlipbookPlayer", "WorkstationSelectorCollider", "RandomMaterialReplacer", "HolidayMaterialReplacer",
            "AutoRotate", "LockReasonIcon", "LightBlink", "LCZ_Label", "ImageBasedRealisticLoadingBar", "MaterialLanguageReplacer", "TextureMaterialLanguage", "MovingStatus", "LabGramScale",
            "LightIntensityAnimation", "AttachmentSummaryEntry", "AttachmentPresetSelector", "AttachmentSummaryPrinter", "WorkstationCopyPasteAttachments", "WorkstationAttachmentSelector",
            "KeycardScannerNfcIcon", "Decal", "BloodController", "SignCycle", "VFXParticleCollider", "BuoyantWater", "SpatialWaterfall", "WaysideFogEffect", "SurfaceLightmapTranslator",
            "SimpleStaticBatchingBlocker", "ToggleableLight", "CustomSkybox", "NoClipCamExtraPoint", "LockerAmbientSound", "DecontaminationElevatorScreen", "AlphaWarheadScreen", "HubertMoon",
        };
        private static readonly Dictionary<Type, Component> unseen = new Dictionary<Type, Component>();
        private static GameObject nobody;
        /// <summary>One part stands for all that nobody sees, where a field of the game refers to one. Its code changes how they look without asking whether they are there.</summary>
        private static Component Unseen(Type type)
        {
            if (type.IsAbstract || !typeof(Component).IsAssignableFrom(type)) return null;
            if (unseen.TryGetValue(type, out var one) && one != null) return one;
            if (nobody == null) Object.DontDestroyOnLoad(nobody = new GameObject("Unseen"));
            one = (Component)FormatterServices.GetUninitializedObject(type);
            World.Attach(World.Of<Body>(nobody), one);
            return unseen[type] = one;
        }
        /// <summary>Whether an object has to be there because it has a component of this type.</summary>
        private static bool Wanted(Type type) => typeof(MonoBehaviour).IsAssignableFrom(type) && !Useless(type);

        private static void Index(File file)
        {
            file.Kept = new HashSet<long>();
            var wanted = new bool[file.Classes.Length];
            for (var i = 0; i < wanted.Length; i++) if (file.Classes[i] == 114) { var type = TypeOf(file, i); wanted[i] = type != null && Wanted(type); }
            foreach (var entry in file.Entries.Values)
            {
                if (!wanted[entry.Type]) continue;
                var c = new Cursor(file.Read(entry, 12));
                if (c.Int() != 0) continue;
                for (var id = c.Long(); id != 0 && file.Kept.Add(id); id = Above(file, id)) { }
            }
        }
        /// <summary>The object above an object of a prefab, or 0.</summary>
        private static long Above(File file, long id)
        {
            if (file.Above.TryGetValue(id, out var above)) return above;
            var place = PlaceOf(file, id);
            if (place != 0)
            {
                var c = new Cursor(file.Read(file.Entries[place])) { At = 12 + 16 + 12 + 12 };
                var below = c.Int();
                c.At += below * 12 + 4;
                above = c.Long();
                if (above != 0) above = Owner(file, above);
            }
            return file.Above[id] = above;
        }
        /// <summary>The object a component is on.</summary>
        private static long Owner(File file, long component)
        {
            var c = new Cursor(file.Read(file.Entries[component], 12));
            c.Int();
            return c.Long();
        }
        private static long PlaceOf(File file, long id)
        {
            var c = new Cursor(file.Read(file.Entries[id]));
            for (var count = c.Int(); count > 0; count--)
            {
                c.Int();
                var part = c.Long();
                if (file.Entries.TryGetValue(part, out var e) && (file.Classes[e.Type] == 4 || file.Classes[e.Type] == 224)) return part;
            }
            return 0;
        }

        /// <summary>Makes the objects of a whole prefab. Their fields are read by <see cref="Fill"/>.</summary>
        private static void Hierarchy(File file, long id)
        {
            if (file.Kept == null) Index(file);
            var root = id;
            for (long above; (above = Above(file, root)) != 0; root = above)
            {
                // The prefab is there already, without this object: something it has refers to it.
                if (!file.Made.TryGetValue(above, out var made)) continue;
                if (made is object) Make(file, root, World.Of<Body>(made).Place, true);
                if (root != id) Hierarchy(file, id);
                return;
            }
            Make(file, root, null, false);
            if (!file.Made.ContainsKey(id)) Hierarchy(file, id);
        }
        private static void Make(File file, long id, Place parent, bool alone)
        {
            if (file.Made.ContainsKey(id)) return;
            var c = new Cursor(file.Read(file.Entries[id]));
            var parts = new long[c.Int()];
            for (var i = 0; i < parts.Length; i++) { c.Int(); parts[i] = c.Long(); }
            var layer = c.Int();
            var name = c.Text();
            var tag = c.Short();
            var active = c.Byte() != 0;
            long place = 0;
            foreach (var part in parts) if (place == 0 && file.Entries.TryGetValue(part, out var e) && (file.Classes[e.Type] == 4 || file.Classes[e.Type] == 224)) place = part;
            var rect = place != 0 && file.Classes[file.Entries[place].Type] == 224;
            var body = World.NewBody(name, null, rect ? typeof(RectTransform) : typeof(Transform));
            body.Asset = body.Place.Asset = true;
            body.Layer = layer;
            body.Active = active;
            body.Tag = Tag(tag);
            file.Made[id] = body.Object;
            var children = new long[0];
            if (place != 0)
            {
                file.Made[place] = body.Place.Managed;
                var t = new Cursor(file.Read(file.Entries[place])) { At = 12 };
                body.Place.LocalRotation = t.Quaternion();
                body.Place.LocalPosition = t.Vector3();
                body.Place.LocalScale = t.Vector3();
                children = new long[t.Int()];
                for (var i = 0; i < children.Length; i++) { t.Int(); children[i] = t.Long(); }
            }
            if (parent != null) { body.Place.Parent = parent; parent.Children.Add(body.Place); }
            foreach (var part in parts)
            {
                if (part == place || !file.Entries.TryGetValue(part, out var entry)) continue;
                var type = TypeOf(file, entry.Type);
                if (type == null || type.IsAbstract || !typeof(Component).IsAssignableFrom(type) || Useless(type)) continue;
                var component = (Component)FormatterServices.GetUninitializedObject(type);
                var p = World.Attach(body, component);
                p.Asset = true;
                p.Messages = Messages.Of(type);
                file.Made[part] = component;
                var number = file.Classes[entry.Type];
                if (number == 114) { World.Construct(component, type); pending[component] = (file, entry); }
                else Shape(component, number, file, entry);
            }
            if (alone) return;
            foreach (var child in children)
            {
                var other = Owner(file, child);
                file.Above[other] = id;
                if (file.Kept.Contains(other)) Make(file, other, body.Place, false);
            }
        }

        private static string[] tags;
        private static string Tag(int number)
        {
            if (tags == null) Settings();
            if (number < 20000) return number == 0 || number > known.Length ? "Untagged" : known[number - 1];
            return number - 20000 < tags.Length ? tags[number - 20000] : "Untagged";
        }
        private static readonly string[] known = { "Respawn", "Finish", "EditorOnly", "MainCamera", "Player", "GameController" };
        /// <summary>The names of tags and layers.</summary>
        public static void Settings()
        {
            tags = new string[0];
            var file = Open("globalgamemanagers");
            if (file == null) return;
            foreach (var entry in file.Entries.Values)
            {
                if (file.Classes[entry.Type] != 78) continue;
                var c = new Cursor(file.Read(entry));
                tags = new string[c.Int()];
                for (var i = 0; i < tags.Length; i++) tags[i] = c.Text();
                var layers = c.Int();
                for (var i = 0; i < layers; i++) { var name = c.Text(); if (i < 32) LayerPatches.Names[i] = name; }
            }
        }

        /// <summary>What an object of the engine has that plugins ask for.</summary>
        internal sealed class Shapes
        {
            public Vector3 Center, Size;
            public float Radius, Height, Mass = 1, Drag, Spin = 0.05f;
            public int Direction;
            public bool Trigger, Kinematic, Gravity = true;
        }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Shapes> shapes = new System.Runtime.CompilerServices.ConditionalWeakTable<object, Shapes>();
        public static Shapes ShapeOf(object component) => shapes.GetOrCreateValue(component);
        private static void Shape(Component component, int number, File file, Entry entry)
        {
            var s = ShapeOf(component);
            var c = new Cursor(file.Read(entry)) { At = 12 };
            if (number == 54)
            {
                s.Mass = c.Float(); s.Drag = c.Float(); s.Spin = c.Float();
                return;
            }
            if (number != 64 && number != 65 && number != 135 && number != 136) return;
            // The layers a collider includes and excludes, its priority and what it provides come before its own values.
            c.At += 12 + 4 + 4 + 4;
            s.Trigger = c.Byte() != 0;
            c.At += 1;
            c.Align();
            World.Of<Part>(component).Enabled = c.Byte() != 0;
            c.Align();
            if (number == 65) { s.Size = c.Vector3(); s.Center = c.Vector3(); }
            else if (number == 135) { s.Radius = c.Float(); s.Center = c.Vector3(); }
            else if (number == 136) { s.Radius = c.Float(); s.Height = c.Float(); s.Direction = c.Int(); s.Center = c.Vector3(); }
            // The files do not say how large a mesh is without the mesh.
            if (number != 64) World.Of<Part>(component).Built = new Shape { Center = s.Center, Size = s.Size, Radius = s.Radius, Height = s.Height, Direction = s.Direction, Trigger = s.Trigger };
        }

        /// <summary>What nobody can see on a server. Reading it would pull in half of the game.</summary>
        private static bool Decoration(Type type)
        {
            for (var t = type; t != null && t != typeof(object); t = t.BaseType)
                switch (t.Name)
                {
                    case "ItemViewmodelBase": case "ThirdpersonItemBase": case "CharacterModel": case "RoleHudBase": case "ScpHudBase": case "ScpViewmodelBase": case "ViewmodelBase": return true;
                }
            return false;
        }

        /// <summary>Reads the fields of an object, and of everything in its prefab.</summary>
        public static void Fill(Object o, int depth = 0)
        {
            if (o is GameObject || o is Component)
            {
                var body = World.Get(o) as Body ?? (World.Get(o) as Part)?.Body;
                if (body == null || !body.Asset) return;
                var root = body.Place;
                while (root.Parent != null) root = root.Parent;
                // Its parts refer to each other all the time.
                if (!filling.Add(root)) return;
                try { FillAll(root, depth); }
                finally { filling.Remove(root); }
            }
            else if (o is object) FillOne(o, depth);
        }
        private static readonly HashSet<Place> filling = new HashSet<Place>();
        private static void FillAll(Place place, int depth)
        {
            foreach (var part in place.Body.Parts.ToArray()) if (!(part is Place)) FillOne(part.Managed, depth);
            // What the fields refer to can add objects.
            for (var i = 0; i < place.Children.Count; i++) FillAll(place.Children[i], depth);
        }
        private static void FillOne(Object o, int depth)
        {
            if (!pending.TryGetValue(o, out var source)) return;
            pending.Remove(o);
            var type = o.GetType();
            if (Decoration(type)) return;
            var c = new Cursor(source.File.Read(source.Entry)) { At = 12 };
            var enabled = c.Byte() != 0;
            c.Align();
            c.At += 12;
            var thing = World.Get(o);
            var name = c.Text();
            if (thing is Part part) part.Enabled = enabled; else thing.Name = name;
            Count++;
            try
            {
                foreach (var f in Fields.Of(type)) f.SetValue(o, Read(ref c, f, f.FieldType, source.File, f.GetValue(o), depth));
                c.Align();
                if (c.At != c.Data.Length) Odd[type.FullName] = c.At + " of " + c.Data.Length + " bytes";
                (o as ISerializationCallbackReceiver)?.OnAfterDeserialize();
            }
            catch (Exception e) { Odd[type.FullName] = e.GetType().Name + " at " + c.At + " of " + c.Data.Length + ": " + e.Message; }
        }

        private static object Read(ref Cursor c, FieldInfo field, Type type, File file, object old, int depth)
        {
            if (field != null && field.IsDefined(typeof(SerializeReference), true)) { c.Long(); return old; }
            var element = Fields.Element(type);
            if (element != null)
            {
                var count = c.Int();
                if (count < 0 || count > c.Data.Length) throw new InvalidDataException("a list of " + count);
                var array = Array.CreateInstance(element, count);
                var small = element.IsPrimitive || element.IsEnum;
                for (var i = 0; i < count; i++) array.SetValue(small ? Number(ref c, element) : Read(ref c, null, element, file, null, depth), i);
                c.Align();
                if (type.IsArray) return array;
                var list = (IList)Activator.CreateInstance(type);
                foreach (var item in array) list.Add(item);
                return list;
            }
            if (type.IsPrimitive || type.IsEnum) { var value = Number(ref c, type); c.Align(); return value; }
            if (type == typeof(string)) return c.Text();
            if (typeof(Object).IsAssignableFrom(type))
            {
                var other = Other(file, c.Int());
                var id = c.Long();
                if (id == 0 || other == null || Decoration(type) || depth > 3) return null;
                var found = Load(other, id);
                if (found is GameObject g && typeof(Component).IsAssignableFrom(type)) found = World.Find(World.Of<Body>(g), type);
                if (found is object && !type.IsInstanceOfType(found)) return null;
                if (found is object) Fill(found, depth + 1);
                return found;
            }
            switch (type.Name)
            {
                case nameof(Color32) when type == typeof(Color32): { var v = new Color32(c.Byte(), c.Byte(), c.Byte(), c.Byte()); return v; }
                case nameof(LayerMask) when type == typeof(LayerMask): return (LayerMask)c.Int();
                case nameof(Rect) when type == typeof(Rect): return new Rect(c.Float(), c.Float(), c.Float(), c.Float());
                case nameof(Bounds) when type == typeof(Bounds): { var center = c.Vector3(); return new Bounds(center, c.Vector3() * 2); }
                case nameof(AnimationCurve) when type == typeof(AnimationCurve): return Curves.Read(ref c);
                case nameof(Gradient) when type == typeof(Gradient): return Gradients.Read(ref c);
                case nameof(RectOffset) when type == typeof(RectOffset): c.At += 16; return old;
            }
            // A class or struct of the game, or a vector of the engine.
            object made;
            if (type.IsValueType) made = Activator.CreateInstance(type);
            else
            {
                made = old ?? FormatterServices.GetUninitializedObject(type);
                if (old == null) World.Construct(made, type);
            }
            foreach (var f in Fields.Of(type)) f.SetValue(made, Read(ref c, f, f.FieldType, file, f.GetValue(made), depth));
            (made as ISerializationCallbackReceiver)?.OnAfterDeserialize();
            return made;
        }
        private static object Number(ref Cursor c, Type type)
        {
            object value;
            switch (Type.GetTypeCode(type.IsEnum ? Enum.GetUnderlyingType(type) : type))
            {
                case TypeCode.Boolean: value = c.Byte() != 0; break;
                case TypeCode.Byte: value = c.Byte(); break;
                case TypeCode.SByte: value = (sbyte)c.Byte(); break;
                case TypeCode.Char: value = (char)c.Short(); break;
                case TypeCode.Int16: value = (short)c.Short(); break;
                case TypeCode.UInt16: value = c.Short(); break;
                case TypeCode.Int32: value = c.Int(); break;
                case TypeCode.UInt32: value = (uint)c.Int(); break;
                case TypeCode.Int64: value = c.Long(); break;
                case TypeCode.UInt64: value = (ulong)c.Long(); break;
                case TypeCode.Single: value = c.Float(); break;
                case TypeCode.Double: value = c.Double(); break;
                default: throw new InvalidDataException(type.FullName);
            }
            return type.IsEnum ? Enum.ToObject(type, value) : value;
        }
    }

    [On(typeof(UnityEngine.Resources))]
    internal static class ResourcesPatches
    {
        [Replace] static Object[] FindObjectsOfTypeAll(Type type) => ObjectPatches.FindAll(type, true, true);
        [Replace] static Object Load(string path, Type systemTypeInstance)
        {
            var found = Assets.Resources(path, systemTypeInstance ?? typeof(Object));
            return found.Count > 0 ? found[0] : null;
        }
        [Replace] static Object[] LoadAll(string path, Type systemTypeInstance)
        {
            var found = Assets.Resources(path, systemTypeInstance ?? typeof(Object));
            var result = (Object[])Array.CreateInstance(systemTypeInstance ?? typeof(Object), found.Count);
            for (var i = 0; i < result.Length; i++) result[i] = found[i];
            return result;
        }
        [Replace] static AsyncOperation UnloadUnusedAssets() => null;
        [Replace] static void UnloadAsset(Object assetToUnload) { }
    }

    [On(typeof(FastResources.FastResourcesDatabase))]
    internal static class DatabasePatches
    {
        [Before] static void TryGetAll<T>(ref ReadOnlySpan<T> result)
        {
            FastResources.FastResourcesDatabase.ValidateDictionaryCache();
            var raw = FastResources.FastResourcesDatabase._dictionarizedRaw;
            if (!raw.ContainsKey(typeof(T))) raw[typeof(T)] = Assets.Database(typeof(T));
        }
        [Replace] static void ValidateDictionaryCache()
        {
            if (FastResources.FastResourcesDatabase._cacheSet) return;
            FastResources.FastResourcesDatabase._cacheSet = true;
            FastResources.FastResourcesDatabase._dictionarizedRaw = new Dictionary<Type, List<Object>>();
            FastResources.FastResourcesDatabase._dictionarizedTyped = new Dictionary<Type, object>();
        }
    }
#if !V14
    [On(typeof(FastResources.NetworkedFastResourceDatabase))]
    internal static class NetworkedDatabasePatches
    {
        [Replace] static void ValidateDictionaryCache()
        {
            if (FastResources.NetworkedFastResourceDatabase._cacheSet) return;
            FastResources.NetworkedFastResourceDatabase._cacheSet = true;
            FastResources.NetworkedFastResourceDatabase._networkIdentities = Assets.Spawnable().ConvertAll(g => g.GetComponent<Mirror.NetworkIdentity>());
        }
    }
#endif
}
