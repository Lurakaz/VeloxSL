// The copies of the server's objects that plugins work with.
//
// Everything the server has on its network is made here a second time, from the same prefabs of the game. The server tells what
// changed in the words it has for clients, and the classes of the game read that on their own.
using System;
using System.Collections.Generic;
using MapGeneration;
using Mirror;
using VeloxSL.Bridge.Engine;
using VeloxSL.Bridge.Server;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VeloxSL.Bridge.Game
{
    /// <summary>An object whose place the server decides.</summary>
    internal sealed class Linked : Stands
    {
        public readonly uint Id;
        private int version = -1;
        /// <summary>Where a plugin put it while the game waited for an answer. It is only there afterwards, but whoever asks has to hear this.</summary>
        private Vector3? soon;
        private int since;
        public Linked(uint id) => Id = id;
        public override unsafe void Pull(Place place)
        {
            if (version == Native.Version) return;
            version = Native.Version;
            var w = Patina.Wire.Args();
            w.UInt(Id);
            var r = Patina.Wire.Ask(Native.Op.Pose, w);
            if (r.Left == 0) return;
            var (at, turn, scale) = (r.Vector3(), r.Quaternion(), r.Vector3());
            if (soon.HasValue)
            {
                if (since == Players.Settles) at = soon.Value;
                else soon = null;
            }
            // The server knows nothing of what is above it.
            place.LocalPosition = place.Parent == null ? at : place.Parent.WorldToLocal(at);
            place.LocalRotation = place.Parent == null ? turn : Quaternion.Inverse(place.Parent.Rotation) * turn;
            if (place.Parent == null) place.LocalScale = scale;
        }
        public override void Moved(Place place, bool position, bool rotation, bool scale)
        {
            var above = place.Parent;
            var at = above == null ? place.LocalPosition : above.LocalToWorld(place.LocalPosition);
            if (position && !Copies.Calm) (soon, since, Players.Promising) = (at, Players.Settles, true);
            if (Copies.Hub(Id) != null)
            {
                var player = new Patina.Player(Id);
                if (position) player.Teleport(at);
                if (scale) player.Scale = place.LocalScale;
                return;
            }
            var pickup = new Patina.Pickup(Id);
            if (position) pickup.Position = at;
            if (rotation) pickup.Rotation = above == null ? place.LocalRotation : above.Rotation * place.LocalRotation;
            // Clients only see it when they get the pickup again.
            if (scale) Acts.Act.Do(Acts.Act.Scale, w => { w.UInt(Id); w.Vector3(above == null ? place.LocalScale : Vector3.Scale(above.LossyScale, place.LocalScale)); });
        }
    }

    /// <summary>An object of the server that does not move by itself. In the game, whoever joins later gets it like a plugin left it, and the others when it is
    /// spawned again.</summary>
    internal sealed class Standing : Stands
    {
        private readonly uint id;
        public Standing(uint id) => this.id = id;
        public override void Pull(Place place) { }
        public override void Moved(Place place, bool position, bool rotation, bool scale)
        {
            if (!Handlers.Quiet && Copies.Find(id) is NetworkIdentity identity) Acts.Act.Do(Acts.Act.Place, w => { w.UInt(id); Copies.Place(w, identity.transform); });
        }
    }

    /// <summary>The camera of a player, or what holds it: the game moves them in every frame.</summary>
    internal sealed class Eyes : Stands
    {
        private readonly uint id;
        private readonly bool holder;
        private int version = -1;
        private Eyes(uint id, bool holder) => (this.id, this.holder) = (id, holder);
        public static void Give(ReferenceHub hub, uint id)
        {
            var camera = hub.PlayerCameraReference;
            if (camera == null) return;
            World.Of<Place>(camera).Live = new Eyes(id, false);
            if (camera.parent != null && camera.parent != hub.transform) World.Of<Place>(camera.parent).Live = new Eyes(id, true);
        }
        public override void Pull(Place place)
        {
            if (version == Native.Version) return;
            version = Native.Version;
            var w = Patina.Wire.Args();
            w.UInt(id);
            var r = Patina.Wire.Ask(Native.Op.Eyes, w);
            // Nobody walks: it stays as it was.
            if (r.Left == 0) return;
            var (height, up) = (r.Float(), r.Float());
            if (holder) place.LocalPosition = Vector3.up * height; else place.LocalRotation = Quaternion.Euler(Vector3.left * up);
        }
        public override void Moved(Place place, bool position, bool rotation, bool scale) { }
    }

    internal static class Copies
    {
        private const string Rooms = "sharedassets2.assets";
        /// <summary>Whether what plugins change happens at once. It does not while the game waits for an answer.</summary>
        public static bool Calm = true;
        private static bool reading;
        private static readonly Queue<Action> todo = new Queue<Action>();
        private static readonly List<uint> leaving = new List<uint>();
        /// <summary>Objects that were in a room from the start, by the number under which the server spawns them.</summary>
        private static readonly Dictionary<uint, Queue<NetworkIdentity>> inside = new Dictionary<uint, Queue<NetworkIdentity>>();
        private static readonly List<GameObject> rooms = new List<GameObject>();
        private static readonly HashSet<string> said = new HashSet<string>();

        public static NetworkIdentity Find(uint id) => id != 0 && NetworkServer.spawned.TryGetValue(id, out var identity) ? identity : null;
        public static ReferenceHub Hub(uint id) => Find(id) is NetworkIdentity identity && Players.Hubs.TryGetValue(id, out var hub) ? hub : null;
        public static ReferenceHub Hub(Patina.Player player) => player is null ? null : Hub(player.Id);

        /// <summary>A plugin changed something. If that has happened already, its copy has to show it.</summary>
        public static void Changed()
        {
            Native.Version++;
            if (Calm) Look();
        }
        /// <summary>Asks the server what is new, and makes that so here.</summary>
        public static void Look()
        {
            // What is new now is part of what is being read, or comes with the next look.
            if (reading) return;
            if (Players.Promising) Players.Kept();
            reading = true;
            try
            {
                var w = Patina.Wire.Args();
                var news = Patina.Wire.Ask(Native.Op.News, w);
                if (news.Left > 0) using (Handlers.Hush()) Read(news.Rest());
            }
            finally { reading = built = false; }
            // What follows can run code of plugins, which can look again.
            while (todo.Count > 0) Do(todo.Dequeue());
            while (then.Count > 0)
            {
                try { then.Dequeue()(); }
                catch (Exception e) { Log.Write(Log.Error, e.ToString()); }
            }
        }
        private static readonly Queue<Action> then = new Queue<Action>();
        /// <summary>For what the game does when the copies are up to date, and not only here.</summary>
        public static void Then(Action action) => then.Enqueue(action);
        private static void Do(Action action)
        {
            try { using (Handlers.Hush()) action(); }
            catch (Exception e) { Log.Write(Log.Error, "A copy of an object of the game could not be kept up to date: " + e); }
        }
        /// <summary>Something left the server. Until the end of the frame it is where it was last.</summary>
        private static void Goes(uint id, Vector3 position, Quaternion rotation)
        {
            leaving.Add(id);
            if (Find(id) is NetworkIdentity identity && World.Get(identity) is Part part && part.Body.Place.Live != null)
            {
                part.Body.Place.Live = null;
                identity.transform.SetPositionAndRotation(position, rotation);
            }
        }
        /// <summary>What left the server goes away here at the end of a frame, like in the engine.</summary>
        public static void Bury()
        {
            for (var i = 0; i < leaving.Count; i++)
            {
                var id = leaving[i];
                Do(() => Remove(id));
            }
            leaving.Clear();
        }

        private static unsafe void Read(byte[] news)
        {
            fixed (byte* data = news)
            {
                var r = new Patina.Reader(data, news.Length);
                while (r.Left > 0)
                {
                    var kind = r.Byte();
                    switch (kind)
                    {
                        case 1: NewRound((int)r.UInt(), r.Int()); break;
                        case 2: Build(ref r); break;
                        case 3: Spawned(ref r); break;
                        case 4: { var id = r.UInt(); var component = r.Byte(); var state = r.Bytes(); if (Find(id) is NetworkIdentity identity) Apply(identity, component, state); break; }
                        case 5: Goes(r.UInt(), r.Vector3(), r.Quaternion()); break;
                        case 6: Players.Known(ref r, todo); break;
                        case 7: Players.Role(ref r, todo); break;
                        case 8: Players.Items(ref r, todo); break;
                        case 9: Map.Parts(ref r); break;
                        case 10: Acts.Shared.News(ref r, todo); break;
                        case 11: Engine.Contacts.Hits(ref r, todo); break;
                        case 12: todo.Enqueue(Groups.Reread); break;
                        case 13: Players.Identity(ref r); break;
                        case 14: Abilities.News(ref r, todo); break;
                        case 15: Shelves.News(ref r, todo); break;
                        case 16: Players.Wishes(ref r, todo); break;
                        case 17: Units.News(ref r); break;
                        case 18: Players.Searching(ref r, todo); break;
                        case 19: Waypoints.News(ref r); break;
                        case 20: Hidden.News(ref r, todo); break;
                        default: throw new InvalidOperationException("The server told news of the unknown kind " + kind + ".");
                    }
                }
            }
        }

        // The map.
        public static int Round;
        public static uint? Number(RoomIdentifier room) => room != null && rooms.IndexOf(room.gameObject) is int i && i >= 0 ? (uint?)i : null;
        public static RoomIdentifier Room(uint number) => number < rooms.Count && rooms[(int)number] != null && rooms[(int)number].TryGetComponent<RoomIdentifier>(out var room) ? room : null;
        private static void NewRound(int number, int seed)
        {
            Round = number;
            Changing = true;
            foreach (var id in new List<uint>(NetworkServer.spawned.Keys)) Do(() => Remove(id));
            foreach (var room in rooms) if (room != null) Do(() => World.Destroy(World.Get(room)));
            Do(World.Unload);
            Changing = false;
            away.Clear();
            rooms.Clear();
            inside.Clear();
            leaving.Clear();
            adopted.Clear();
            shown.Clear();
            added.Clear();
            todo.Clear();
            Net.Everyone.Clear();
            NetworkServer.connections.Clear();
            SeedSynchronizer.MapGenerated = false;
            SeedSynchronizer.Seed = seed;
            Map.Reset();
            Shelves.Reset();
            Hidden.Reset();
            Then(SceneManagerPatches.Loaded);
            Then(Gate.Again);
        }
        /// <summary>The scene is being left, and what is in it goes on the server, too.</summary>
        public static bool Changing { get; private set; }
        /// <summary>Whether the map was made in the look that is being read: what comes with it was there from the beginning.</summary>
        private static bool built;
        /// <summary>Nothing in the game asks for these, but plugins can.</summary>
        private static void Initial(ushort serial)
        {
            if (InitiallySpawnedItems.Singleton != null) InitiallySpawnedItems.Singleton.AddInitial(serial);
        }
        /// <summary>LabAPI looks for pickups by the serial they had at first, so it would not find those that get another one with the players.</summary>
        private static void Renumbered(InventorySystem.Items.Pickups.ItemPickupBase pickup, ushort before)
        {
            var serials = LabApi.Features.Wrappers.Pickup.SerialCache;
            if (!serials.TryGetValue(before, out var known) || !ReferenceEquals(known.Base, pickup)) return;
            serials.Remove(before);
            serials[pickup.Info.Serial] = known;
        }
        private static void Build(ref Patina.Reader r)
        {
            built = true;
            new GameObject("InitiallySpawnedItems").AddComponent<InitiallySpawnedItems>();
            SeedSynchronizer.Seed = r.Int();
            var made = new List<(RoomIdentifier, Bounds)>();
            var numbers = new Dictionary<uint, int>();
            for (var count = r.UInt(); count > 0; count--)
            {
                var key = r.UInt(); var zone = r.Byte(); var position = r.Vector3(); var yaw = r.Float(); var first = r.UInt(); var objects = r.UInt(); var low = r.Vector3(); var high = r.Vector3();
                var prefab = Assets.At(Rooms, key);
                if (prefab == null) { Once("room " + key, "The game's files have no room " + key + "."); rooms.Add(null); continue; }
                Assets.Fill(prefab);
                var room = Object.Instantiate(prefab, position, Quaternion.Euler(0, yaw, 0));
                rooms.Add(room);
                numbers.TryGetValue(key, out var copies);
                numbers[key] = copies + 1;
                if (room.TryGetComponent<SpawnableRoom>(out var spawnable)) spawnable.DuplicateId = copies;
                if (room.TryGetComponent<RoomIdentifier>(out var identifier)) made.Add((identifier, new Bounds((low + high) / 2, high - low)));
                var identities = room.GetComponentsInChildren<NetworkIdentity>(true);
                if (identities.Length != objects) Once("objects " + key, room.name + " has " + identities.Length + " objects instead of " + objects + ".");
                for (var i = 0u; i < identities.Length; i++)
                {
                    if (!inside.TryGetValue(first + i, out var same)) inside[first + i] = same = new Queue<NetworkIdentity>();
                    same.Enqueue(identities[i]);
                }
            }
            for (var count = r.UInt(); count > 0; count--)
            {
                var (one, other) = (Room(r.UInt()), Room(r.UInt()));
                if (one == null || other == null) continue;
                one.ConnectedRooms.Add(other);
                other.ConnectedRooms.Add(one);
            }
            if (SeedSynchronizer.OnBeforeGenerated != null) Handlers.Tell(SeedSynchronizer.OnBeforeGenerated);
            foreach (var phase in (MapGenerationPhase[])Enum.GetValues(typeof(MapGenerationPhase)))
                if (SeedSynchronizer.OnGenerationStage != null) Handlers.Tell(SeedSynchronizer.OnGenerationStage, phase);
            SeedSynchronizer.MapGenerated = true;
            // The game measures what can be seen of a room.
            foreach (var (room, box) in made)
#if V14
                room.WorldspaceBounds = box;
#else
                room._worldspaceBounds = box;
#endif
            foreach (var room in rooms) World.StartNow(World.Of<Body>(room));
            todo.Enqueue(Map.Finish);
        }

        // Objects.
        private static void Spawned(ref Patina.Reader r)
        {
            var id = r.UInt(); var was = (ushort)r.UInt(); var asset = r.UInt(); var scene = r.ULong(); var position = r.Vector3(); var rotation = r.Quaternion(); var scale = r.Vector3(); var host = r.Bool();
            var player = r.Bool(); var connection = 0; var dummy = false; var address = ""; var end = "";
            if (player) { connection = r.Int(); dummy = r.Bool(); address = r.Text(); end = r.Text(); }
            var states = new (byte Component, byte[] State)[r.UInt()];
            for (var i = 0; i < states.Length; i++) states[i] = (r.Byte(), r.Bytes());
            if (NetworkServer.spawned.ContainsKey(id)) return;

            // Plugins go on using the object they made.
            var own = adopted.TryGetValue(id, out var identity);
            if (own) adopted.Remove(id);
            else if (was != 0) identity = Shelves.Take(was) ?? Hidden.Take(was);
            if (identity == null) identity = Make(asset, scene, position, rotation, scale);
            else if (!own) identity.transform.SetPositionAndRotation(position, rotation);
            var pickup = identity.GetComponent<InventorySystem.Items.Pickups.ItemPickupBase>();
            var back = own && pickup != null ? Acts.Pickups.Keep(pickup) : null;
            Register(identity, id, asset);
            if (player || host) Players.Joined(identity, host, connection, dummy, address, end);
            foreach (var (component, state) in states) Apply(identity, component, state);
            if ((built || was != 0) && pickup != null) Initial(pickup.Info.Serial);
            if (was != 0 && pickup != null) Renumbered(pickup, was);
            if (back != null) back();
            else if (pickup is InventorySystem.Items.Usables.Scp330.Scp330Pickup bag) Then(() => { if (bag != null) Acts.Sweets.Read(bag); });
            Map.Placed(identity);
            if (pickup != null)
            {
                var initial = built;
                todo.Enqueue(() => Acts.Pickups.Met(pickup, initial));
            }
            else if (!own && !player && !host && !identity.TryGetComponent<AdminToys.AdminToyBase>(out _)) World.Of<Part>(identity).Body.Place.Live = new Standing(id);
            todo.Enqueue(() =>
            {
                if (identity == null) return;
                World.StartNow(World.Of<Body>(identity.gameObject));
                // Some set their fields to what they are in the beginning.
                foreach (var (component, state) in states) if (identity != null && identity.NetworkBehaviours[component] is RoomLightController) Apply(identity, component, state);
            });
        }
        private static NetworkIdentity Make(uint asset, ulong scene, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            if (scene == 0 && inside.TryGetValue(asset, out var waiting) && waiting.Count > 0)
            {
                var there = waiting.Dequeue();
                if (!there.gameObject.activeSelf) there.gameObject.SetActive(true);
                return there;
            }
            var prefab = scene != 0 ? Assets.InScene(scene) : Assets.Spawned(asset);
            GameObject made;
            if (prefab == null)
            {
                Once("asset " + asset, "The game's files have no object " + (scene != 0 ? scene.ToString("x") : asset.ToString()) + ".");
                made = new GameObject("Object " + asset);
                made.AddComponent<NetworkIdentity>();
            }
            else
            {
                made = Object.Instantiate(prefab, position, rotation);
                if (scene != 0)
                {
                    // Objects of the scene sleep until the server spawns them.
                    made.name = prefab.name;
                    made.SetActive(true);
                }
            }
            made.transform.localScale = scale;
            var identity = made.GetComponent<NetworkIdentity>();
            identity.sceneId = scene;
            return identity;
        }
        public static void Register(NetworkIdentity identity, uint id, uint asset)
        {
            if (identity.NetworkBehaviours == null) identity.InitializeNetworkBehaviours();
            identity.netId = id;
            identity._assetId = asset;
            identity.isServer = true;
            identity.isClient = false;
            identity.hasSpawned = true;
            identity.destroyCalled = false;
            identity.observers = Net.Everyone;
            NetworkServer.spawned[id] = identity;
            foreach (var component in identity.NetworkBehaviours) Alone(component);
        }
        private static readonly Dictionary<Type, (System.Reflection.FieldInfo, System.Reflection.FieldInfo)> alone = new Dictionary<Type, (System.Reflection.FieldInfo, System.Reflection.FieldInfo)>();
        /// <summary>Classes with a single object keep it where everybody finds it, as soon as it is there.</summary>
        private static void Alone(NetworkBehaviour component)
        {
            var type = component.GetType();
            if (!alone.TryGetValue(type, out var fields))
            {
                const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
                foreach (var field in type.GetFields(any))
                {
                    var name = field.Name.TrimStart('_', '<').ToLowerInvariant();
                    if (field.FieldType == type && (name.StartsWith("singleton") || name.StartsWith("instance"))) fields.Item1 = field;
                    if (field.FieldType == typeof(bool) && (name.StartsWith("singletonset") || name.StartsWith("instanceset"))) fields.Item2 = field;
                }
                alone[type] = fields;
            }
            if (fields.Item1 == null || (Object)fields.Item1.GetValue(null) != null) return;
            fields.Item1.SetValue(null, component);
            fields.Item2?.SetValue(null, true);
        }
        private static void Apply(NetworkIdentity identity, int index, byte[] state)
        {
            if (index >= identity.NetworkBehaviours.Length)
            {
                Once("components " + identity.name, identity.name + " has " + identity.NetworkBehaviours.Length + " synchronized components, and the server sent the state of number " + index + ".");
                return;
            }
            var component = identity.NetworkBehaviours[index];
            try
            {
                var reader = new NetworkReader(new ArraySegment<byte>(state));
                component.OnDeserialize(reader, true);
                if (reader.Remaining > 0) Once("state " + component.GetType().Name, "The state of a " + component.GetType().Name + " has " + reader.Remaining + " bytes more than expected.");
                component.syncVarDirtyBits = 0;
                component.syncObjectDirtyBits = 0;
                if (component is InventorySystem.Items.Pickups.ItemPickupBase pickup) Acts.Pickups.Said(pickup);
                Map.Read(component);
            }
            catch (Exception e) { Once("state " + component.GetType().Name, "The state of a " + component.GetType().Name + " could not be read: " + e); }
        }
        public static void Once(string key, string text) { if (said.Add(key)) Log.Write(Log.Warn, text); }
        /// <summary>Takes away the copy of something that is not on the server anymore.</summary>
        private static void Remove(uint id)
        {
            if (!NetworkServer.spawned.TryGetValue(id, out var identity))
            {
                foreach (var one in away) if (one.Value == id) { identity = one.Key; break; }
                if (identity is null) return;
                away.Remove(identity);
            }
            if (identity != null)
            {
                identity.destroyCalled = true;
                Players.Leaving(id, identity);
                if (World.Get(identity) is Part part) World.Take(part.Body);
            }
            NetworkServer.spawned.Remove(id);
            shown.Remove(id);
            Players.Left(id);
        }
        /// <summary>The engine destroys an object, alone or with what is above it. The server has to know.</summary>
        public static void Died(NetworkIdentity identity)
        {
            if (Changing || identity.destroyCalled) return;
            var id = identity.netId;
            if (id == 0 ? !away.TryGetValue(identity, out id) : !NetworkServer.spawned.TryGetValue(id, out var known) || !ReferenceEquals(known, identity)) return;
            identity.destroyCalled = true;
            away.Remove(identity);
            NetworkServer.spawned.Remove(id);
            shown.Remove(id);
            Took(id, identity);
            // The copies may just be changing.
            if (Handlers.Quiet) Then(() => Acts.Act.Do(Acts.Act.Destroy, w => w.UInt(id)));
            else Acts.Act.Do(Acts.Act.Destroy, w => w.UInt(id));
        }

        /// <summary>Objects of the server that a plugin took from the clients, with their numbers.</summary>
        private static readonly Dictionary<NetworkIdentity, uint> away = new Dictionary<NetworkIdentity, uint>(ReferenceComparer.Instance);
        /// <summary>The number the server knows an object by, also while the clients are without it.</summary>
        public static uint Known(NetworkIdentity identity) => identity == null ? 0 : identity.netId != 0 ? identity.netId : away.TryGetValue(identity, out var id) ? id : 0;
        /// <summary>NetworkServer.UnSpawn: the clients lose an object, and the plugin goes on with it. Usually it spawns it again at once, with another size.</summary>
        public static void Unspawn(NetworkIdentity identity)
        {
            var id = identity.netId;
            if (id == 0) return;
            if (Players.Hubs.ContainsKey(id)) { Missing.Game("NetworkServer.UnSpawn of a player"); return; }
            // Of toys and of what plugins made there is nothing on the server that is not here.
            var own = IsServers(id) && !Took(id, identity) && !identity.TryGetComponent<AdminToys.AdminToyBase>(out _) && !identity.TryGetComponent<Hazards.EnvironmentalHazard>(out _);
            NetworkServer.spawned.Remove(id);
            shown.Remove(id);
            identity.Reset();
            identity.observers = null;
            if (own) away[identity] = id;
            Acts.Act.Do(Acts.Act.Unspawn, w => w.UInt(id));
        }
        /// <summary>The clients get back what a plugin took from them.</summary>
        private static void Respawn(NetworkIdentity identity, uint was)
        {
            // What was written in the meantime.
            identity.netId = was;
            foreach (var part in identity.NetworkBehaviours) if (part.syncVarDirtyBits != 0 || part.syncObjectDirtyBits != 0) Fields.Write(part);
            identity.netId = 0;
            // The server knows only these under any number.
            var free = identity.TryGetComponent<InventorySystem.Items.Pickups.ItemPickupBase>(out _) || identity.TryGetComponent<PlayerRoles.Ragdolls.BasicRagdoll>(out _);
            var id = free ? (uint)Patina.Server.NextNetId : was;
            adopted[id] = identity;
            Acts.Act.Do(Acts.Act.Respawn, w => { w.UInt(was); w.UInt(id); Place(w, identity.transform); });
        }

        /// <summary>Objects of plugins the server is just taking over, by the number they get.</summary>
        private static readonly Dictionary<uint, NetworkIdentity> adopted = new Dictionary<uint, NetworkIdentity>();
        /// <summary>What plugins put into the world and the server only shows. What it does is up to the classes of the game here.</summary>
        private static readonly HashSet<uint> shown = new HashSet<uint>();
        /// <summary>Doors, lockers and workstations that plugins added to the map. The server treats them like the others.</summary>
        private static readonly HashSet<uint> added = new HashSet<uint>();
        private static readonly Dictionary<uint, bool> prefabs = new Dictionary<uint, bool>();
        /// <summary>Whether the server makes an object of this kind a part of the map.</summary>
        private static bool Adds(uint asset)
        {
            if (prefabs.TryGetValue(asset, out var adds)) return adds;
            var w = Patina.Wire.Args();
            w.UInt(asset);
            return prefabs[asset] = Patina.Wire.Ask(Native.Op.Prefab, w).Bool();
        }
        /// <summary>A plugin takes something from the clients. True if it had added that to the map: then the server forgets it, too.</summary>
        private static bool Took(uint id, NetworkIdentity identity)
        {
            if (!added.Remove(id)) return false;
            Acts.Shared.Forget(identity.gameObject);
            if (identity.TryGetComponent<BaseLocker>(out var locker)) Shelves.Forget(locker);
            return true;
        }
        /// <summary>A plugin has the copy of an object before the server has the object.</summary>
        public static void Promise(uint id, NetworkIdentity identity) => adopted[id] = identity;
        /// <summary>Whether an object is one of the server's own.</summary>
        public static bool IsServers(uint id) => id != 0 && !shown.Contains(id);
        public static void Place(Patina.Writer w, Transform at)
        {
            w.Vector3(at.position);
            w.Quaternion(at.rotation);
            w.Vector3(at.lossyScale);
        }
        /// <summary>A plugin wants everybody to see an object it made.</summary>
        public static void Spawn(NetworkIdentity identity, NetworkConnection owner)
        {
            if (!identity.gameObject.activeSelf) identity.gameObject.SetActive(true);
            if (away.TryGetValue(identity, out var was)) { away.Remove(identity); Respawn(identity, was); return; }
            var id = (uint)Patina.Server.NextNetId;
            var asset = identity.assetId;
            var pickup = identity.GetComponent<InventorySystem.Items.Pickups.ItemPickupBase>();
            adopted[id] = identity;
            if (pickup is InventorySystem.Items.ThrowableProjectiles.ThrownProjectile || identity.GetComponent<Hazards.EnvironmentalHazard>() != null) Acts.Shared.Take(id);
            var spawned = true;
            if (pickup is InventorySystem.Items.ThrowableProjectiles.ThrownProjectile projectile)
            {
                var fuse = (projectile as InventorySystem.Items.ThrowableProjectiles.TimeGrenade)?._fuseTime;
                Patina.Map.SpawnProjectile((int)id, pickup.Info.Serial, (Patina.ItemType)(int)pickup.Info.ItemId, identity.transform.position, Vector3.zero, Events.Of.To(projectile.PreviousOwner.Hub), fuse);
                spawned = Find(id) != null || !Calm;
            }
            else
            {
                if (identity.NetworkBehaviours == null) identity.InitializeNetworkBehaviours();
                var adds = pickup == null && identity.GetComponent<AdminToys.AdminToyBase>() == null;
                if (adds && !(adds = Adds(asset))) shown.Add(id);
                if (adds) { added.Add(id); Acts.Shared.Take(id); }
                // What the parts of an object do when a server spawns it.
                foreach (var part in identity.NetworkBehaviours) if (part is AdminToys.AdminToyBase toy) using (Handlers.Hush()) toy.UpdatePositionServer();
                spawned = Acts.Act.DoBool(Acts.Act.Spawn, w =>
                {
                    w.UInt(id);
                    w.UInt(asset);
                    Place(w, identity.transform);
                    if (pickup == null) States(w, identity);
                    else w.UInt(0);
                    w.Bool(pickup != null);
                    // Clients near one of these say where they are relative to it.
                    if (pickup == null) { w.Bool(identity.TryGetComponent<RelativePositioning.NetIdWaypoint>(out _)); return; }
                    w.Byte((byte)(sbyte)pickup.Info.ItemId);
                    w.UInt(pickup.Info.Serial);
                    w.Float(pickup.Info.WeightKg);
                    w.Byte((byte)(pickup.Info.Locked ? 1 : 0));
                    var ammo = pickup as InventorySystem.Items.Firearms.Ammo.AmmoPickup;
                    w.Bool(ammo != null);
                    if (ammo != null) w.UInt(ammo.SavedAmmo);
                    w.Bool(false);
                }) || !Calm;
            }
            if (spawned && identity.TryGetComponent<AdminToys.PrimitiveObjectToy>(out var primitive)) Engine.Looks.Spawned(primitive);
            if (identity.TryGetComponent<MapGeneration.Distributors.Locker>(out var shelves) && added.Contains(id)) Shelves.Stock(id, shelves);
            if (!spawned) { adopted.Remove(id); Log.Write(Log.Warn, (Missing.Culprit() ?? "A plugin") + " spawned " + identity.name + ", which this server cannot show."); }
        }
        private static void States(Patina.Writer w, NetworkIdentity identity)
        {
            w.UInt((uint)identity.NetworkBehaviours.Length);
            for (var i = 0; i < identity.NetworkBehaviours.Length; i++)
            {
                w.Byte((byte)i);
                Written(w, identity.NetworkBehaviours[i], true);
            }
        }
        private static readonly NetworkWriter state = new NetworkWriter();
        private static void Written(Patina.Writer w, NetworkBehaviour component, bool all)
        {
            state.Reset();
            component.OnSerialize(state, all);
            var bytes = state.ToArraySegment();
            w.Bytes(bytes.Array, bytes.Offset, bytes.Count);
        }
        /// <summary>The synchronized fields of a component as they are now: all of them, and those that changed.</summary>
        public static (byte[], byte[]) Pack(NetworkBehaviour component)
        {
            byte[] One(bool all)
            {
                state.Reset();
                component.OnSerialize(state, all);
                return state.ToArray();
            }
            return (One(true), One(false));
        }
        /// <summary>Hands the synchronized fields of a component to the server. False if it does not take them.</summary>
        public static bool Hand(NetworkBehaviour component, (byte[] All, byte[] New)? packed = null)
        {
            var (all, news) = packed ?? Pack(component);
            var taken = Acts.Act.Do(Acts.Act.State, w =>
            {
                w.UInt(component.netId);
                w.Byte(component.ComponentIndex);
                Place(w, component.transform);
                w.Bytes(all, 0, all.Length);
                w.Bytes(news, 0, news.Length);
            });
            return taken.Length == 0 || taken[0] != 0;
        }
        /// <summary>A plugin wants an object to be gone.</summary>
        public static void Destroy(NetworkIdentity identity)
        {
            // Nobody but the plugin has it. If it is one of the server's, see `Died`.
            if (identity.netId == 0) { Object.Destroy(identity.gameObject); return; }
            if (Players.Hubs.TryGetValue(identity.netId, out var hub)) { Events.Of.To(hub)?.Disconnect(""); return; }
            var id = identity.netId;
            Acts.Act.Do(Acts.Act.Destroy, w => w.UInt(id));
        }
    }
}
