// Runs LabAPI and its plugins.
using System;
using UserSettings.ServerSpecific;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Reflection;
using LabApi.Loader;
using Patina;

namespace VeloxSL.Bridge.Server
{
    internal static unsafe class Host
    {
        public static void Begin()
        {
            Engine.Loop.Begin();
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            {
                Log.Write(Log.Error, "A plugin failed on a thread of its own: " + e.ExceptionObject);
                // In the game only the thread ends. The runtime would end the whole server now.
                Native.Forgive(true);
                failed = Environment.TickCount | 1;
            };
            Encryption();
            Addresses();
            ServerStatic.IsDedicated = true;
            ServerStatic.ServerPort = Native.Port;
            ServerStatic._serverPortSet = true;
            // The server read the arguments already.
            ServerStatic._serverArgsProcessed = true;
            FileManager.SetAppFolder(Native.AppFolder);
            FileManager.SetConfigFolder(Native.ConfigFolder);
            // The game and its plugins expect to run in the folder of the dedicated server.
            var home = Path.GetDirectoryName(Native.DataPath);
            if (!Directory.Exists("ConfigTemplates") && Directory.Exists(Path.Combine(home, "ConfigTemplates"))) Directory.SetCurrentDirectory(home);
            Engine.Assets.Settings();
            Game.Net.Begin();
            // The game expects some objects of its scene.
            GameObjectPools.PoolManager.Singleton = Scene<GameObjectPools.PoolManager>("Pool Manager");
            ServerConsole.Singleton = Scene<ServerConsole>("Server Console");
            Mirror.LiteNetLib4Mirror.LiteNetLib4MirrorServer.Peers = new System.Collections.Concurrent.ConcurrentDictionary<int, LiteNetLib.NetPeer>();
            var network = Scene<CustomNetworkManager>("Network Manager");
            network.playerPrefab = Engine.Assets.Spawned(Player);
            Mirror.NetworkManager.singleton = network;
            Mirror.LiteNetLib4Mirror.LiteNetLib4MirrorNetworkManager.singleton = network;
            var transport = network.gameObject.AddComponent<CustomLiteNetLib4MirrorTransport>();
            transport.port = Native.Port;
            Mirror.LiteNetLib4Mirror.LiteNetLib4MirrorTransport.Singleton = transport;
            Mirror.Transport.active = transport;
            // Plugins ask it to run something on the main thread.
            var dispatcher = new UnityEngine.GameObject("Main Thread Dispatcher");
            dispatcher.AddComponent<MainThreadDispatcher>();
            UnityEngine.Object.DontDestroyOnLoad(dispatcher);
            Ready();
            Texts();
            Engine.Loop.Step = Events.Table.Fixed;
            Game.Gate.Begin();
            Game.Groups.Load();
            CommandList.Begin();
            Acts.Rules.Begin();
#if !V14
            // The server counts its own outlines from 0 on.
            Effects.Outlines.OutlineEffect._serverIdCounter = 1 << 24;
#endif
            Acts.Shared.Begin();
            Game.Own.Begin();
            PluginLoader.Initialize();
#if V14
            // LabAPI and plugins look for prefabs in the list of the network, which the game fills when it starts.
            Game.PrefabPatches.Fill();
            if (CustomNetworkManager.OnClientStarted != null) Game.Handlers.ToPlugins(CustomNetworkManager.OnClientStarted);
#else
            // LabAPI looks for its prefabs when the game's network starts, and plugins can wait for that, too.
            LabApi.Features.Networking.SpawnablePrefabs.RegisterAllAndValidate();
#endif
            Game.Gate.Plugins();
            // In the game the network, and with it the configs, starts after the plugins.
            ServerConsole.ReloadServerName();
            if (GameCore.ConfigFile.OnConfigReloaded != null) Game.Handlers.ToPlugins(GameCore.ConfigFile.OnConfigReloaded);
            Game.Patched.Look(0);
            Game.Points.Look();
            Game.Lists.Look();
            started = true;
        }
        /// <summary>The class library of the game leaves encryption to the engine, which offers it as a list of functions. The server has one too, for the list it
        /// knows.</summary>
        private static void Encryption()
        {
            var list = typeof(Uri).Assembly.GetType("Mono.Unity.UnityTls+unitytls_interface_struct");
            if (list == null) return;
            var names = System.Text.Encoding.UTF8.GetBytes(string.Join(" ", list.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Select(f => f.Name)));
            if (!Native.Ask(Native.Op.Tls, names, names.Length).Bool()) Log.Write(Log.Warn, "Plugins cannot use HTTPS: this version of the game expects other functions for it than VeloxSL has.");
        }
        /// <summary>Some machines have no IPv6 at all. The class library believes they do, and then no request of a plugin gets through.</summary>
        private static void Addresses()
        {
            if (!Socket.OSSupportsIPv6) return;
            try { new Socket(AddressFamily.InterNetworkV6, SocketType.Stream, ProtocolType.Tcp).Dispose(); }
            catch (SocketException)
            {
                foreach (var field in typeof(Socket).GetFields(BindingFlags.Static | BindingFlags.NonPublic))
                    if (field.FieldType == typeof(bool) && field.Name.EndsWith("SupportsIPv6")) field.SetValue(null, false);
            }
        }
        /// <summary>The number of the prefab of players.</summary>
        private const uint Player = 3816198336;
        /// <summary>What the engine would call when the game starts. The rest of these methods only concern clients, or do what the server does.</summary>
        private static readonly string[] first =
        {
            "PlayerStatsSystem.DamageHandlers.PrepDictionaries", "PlayerRoles.PlayableScps.Scp079.Scp079InteractableBase.Init", "Interactables.Interobjects.RoomConnector.Init",
            "Interactables.Interobjects.DoorUtils.DoorVariant.Init", "MapGeneration.Distributors.SpawnableStructure.Init", "RelativePositioning.NetIdWaypoint.Init",
            "MapGeneration.RoomConnectors.RoomConnectorDistributorSettings.Init", "UserSettings.ServerSpecific.ServerSpecificSettingsSync.Init",
#if !V14
            "DisplayKit.DisplayKitManager.Init",
#endif
        };
        private static void Ready()
        {
            foreach (var name in first)
            {
                var dot = name.LastIndexOf('.');
                var method = typeof(ReferenceHub).Assembly.GetType(name.Substring(0, dot))?.GetMethod(name.Substring(dot + 1), BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                try { using (Game.Handlers.Hush()) method.Invoke(null, null); }
                catch (Exception e)
                {
                    e = e.InnerException ?? e;
                    Log.Write(Log.Warn, "What depends on " + name.Substring(0, dot).Substring(name.Substring(0, dot).LastIndexOf('.') + 1) + " does not work: " + e.Message.Split('\n')[0]);
                    Log.Write(Log.Debug, e.ToString());
                }
            }
        }
        /// <summary>What roles are called, by their numbers. Without the folder with the texts of the game these have to do.</summary>
        private static readonly string[] roles =
        {
            "SCP-173", "Class-D Personnel", "Spectator", "SCP-106", "Nine-Tailed Fox Specialist", "SCP-049", "Scientist", "SCP-079", "Chaos Insurgency Conscript", "SCP-096", "SCP-049-2",
            "Nine-Tailed Fox Sergeant", "Nine-Tailed Fox Captain", "Nine-Tailed Fox Private", "Tutorial", "Facility Guard", "SCP-939", "-", "Chaos Insurgency Rifleman", "Chaos Insurgency Marauder",
            "Chaos Insurgency Repressor", "Overwatch", "Filmmaker", "SCP-3114", "Destroyed", "SCP-1507", "SCP-1507-Alpha", "SCP-1507-049", "Nine-Tailed Flamingo", "Chaos Insurgency Flamingo", "SCP-953",
        };
        /// <summary>Plugins show players the names the game has for roles and items. The game also writes numbers the way its language does, whatever the computer is set to.</summary>
        private static void Texts()
        {
            var english = System.Globalization.CultureInfo.GetCultureInfo("en-US");
            (System.Globalization.CultureInfo.CurrentCulture, System.Globalization.CultureInfo.CurrentUICulture) = (english, english);
            try
            {
                if (TranslationReader.CheckPath() != null) using (Game.Handlers.Hush()) { TranslationReader.Refresh(); PlayerRoles.RoleTranslations.ReloadNames(); }
            }
            catch (Exception e) { Log.Write(Log.Warn, "The texts of the game could not be read, so plugins may show other names of roles and items: " + e.Message); }
            for (var i = 0; i < roles.Length; i++)
                if (!PlayerRoles.RoleTranslations.TranslatedNames.ContainsKey((PlayerRoles.RoleTypeId)i)) PlayerRoles.RoleTranslations.TranslatedNames[(PlayerRoles.RoleTypeId)i] = roles[i];
        }
        /// <summary>An object the game expects in its scene. None of its own code runs.</summary>
        private static T Scene<T>(string name) where T : UnityEngine.Component
        {
            var made = Engine.World.New<T>();
            var body = Engine.World.NewBody(name);
            body.Stays = true;
            Engine.World.Attach(body, made);
            Engine.World.Construct(made, typeof(T));
            return made;
        }
        /// <summary>The end of everything the server asks for.</summary>
        public static void Leave()
        {
            if (Game.Net.Waiting) Game.Net.Flush();
            if (!started) return;
            Game.Players.Ammo();
            Acts.Sweets.Look();
            Acts.Vases.Look();
            Events.Table.Look();
            if (Stale) Refresh();
        }
        /// <summary>Whether plugins listen to other events or have other commands than the server knows.</summary>
        public static bool Stale => started && (Events.Table.Dirty || CommandList.Dirty);
        /// <summary>Tells the server, before it does anything else for them.</summary>
        public static void Refresh()
        {
            if (Events.Table.Dirty) Events.Table.Listen();
            if (CommandList.Dirty) CommandList.Offer();
        }
        private static bool started;
        /// <summary>Comes instead of an event when something goes on that had to wait.</summary>
        private const int Later = 1 << 20;
        /// <summary>Marks a question during which what plugins change happens at once.</summary>
        private const int Free = 1 << 24;
        public static void Event(int index, byte* data, int length)
        {
            if (index == Later)
            {
                Game.Copies.Look();
                CommandList.Later(*(uint*)data);
                return;
            }
            // While the game waits for an answer, what plugins change comes later.
            var before = Game.Copies.Calm;
            Game.Copies.Calm = (index & Free) != 0;
            index &= ~Free;
            try
            {
                Game.Copies.Look();
                if (index >= Game.Points.First) Game.Points.Run(index - Game.Points.First, data, length);
                else Events.Table.Run(index, data, length);
            }
            finally { Game.Copies.Calm = before; }
        }
        /// <summary>A message of a client for something only plugins have.</summary>
        public static void Message(uint player, byte* data, int length)
        {
            Game.Copies.Look();
            var hub = Game.Copies.Hub(player);
            if (hub == null) return;
            var message = new byte[length];
            for (var i = 0; i < length; i++) message[i] = data[i];
            var reader = new Mirror.NetworkReader(new ArraySegment<byte>(message));
            if (Mirror.NetworkMessages.UnpackId(reader, out var id) && Mirror.NetworkServer.handlers.TryGetValue(id, out var handler)) handler(hub.connectionToClient, reader, Mirror.Channels.Reliable);
        }
        /// <summary>When that happened last.</summary>
        private static volatile int failed;
        public static void Tick(double now, float delta)
        {
            if (failed != 0 && Environment.TickCount - failed > 1000)
            {
                failed = 0;
                Native.Forgive(false);
            }
            CommandList.As = null;
            Engine.Clock.Unscaled = now;
            Game.Abilities.Look();
            Acts.Pickups.Look();
            Game.Players.Allow();
            Game.Copies.Look();
            Game.Units.Frame();
            Game.Players.Settled();
            Game.Peers.Frame(now);
            Acts.Shared.Look();
            Acts.Bowls.Look();
            Acts.Places.Corpses.Look();
            Acts.Rules.Look();
            Game.Shelves.Look();
            Game.Hidden.Look();
            Game.Groups.Look();
            Game.Patched.Look(now);
            Game.Gate.Look();
            Game.Points.Look();
            Game.Tuned.Look(now);
            Game.Lists.Look();
            Acts.Speech.Frame();
            Game.Watched.Look();
            Game.OwnWaves.Frame();
            Game.Copies.Bury();
            Engine.Loop.Frame(now, delta, delta);
            Acts.Healing.Frame();
            Game.Abilities.Look();
            Game.Abilities.Frame();
            Events.Table.Frame();
        }
        public static void Command(int list, byte* data, int length)
        {
            var r = new Reader(data, length);
            Game.Copies.Look();
            CommandList.Run(list, ref r);
        }
        /// <summary>The server ends. LabAPI does not stop plugins then, and some of them fail if somebody does.</summary>
        public static void Stop() => Engine.World.Quit();
        public static void Describe()
        {
            var text = "LabAPI plugins (" + PluginLoader.EnabledPlugins.Count + "):";
            foreach (var plugin in PluginLoader.Plugins.Keys)
                text += "\n" + plugin.Name + " " + plugin.Version + " by " + plugin.Author + (PluginLoader.EnabledPlugins.Contains(plugin) ? "" : " (not running)");
            var w = new Writer();
            w.Text(text);
            Native.Reply(w);
        }
    }

    [On(typeof(TranslationReader))]
    internal static class TranslationPatches
    {
#if V14
        [Before] static bool LoadPositions() => TranslationReader.CheckPath() != null;
#endif
        /// <summary>A server does not need to have the texts of the game. The ones in its code are the same.</summary>
        [Replace] static string GetFallback(string keyName, int index, string defaultvalue) =>
            TranslationReader.Fallback.TryGetValue(keyName, out var all) && index >= 0 && index < all.Length && !string.IsNullOrWhiteSpace(all[index]) ? all[index] : null;
    }
    [On(typeof(GameObjectPools.PoolManager))]
    internal static class PoolPatches
    {
        /// <summary>The game keeps spare copies of what it uses often. Nothing here does.</summary>
        [Replace] static void TryAddPool(GameObjectPools.PoolManager self, GameObjectPools.PoolObject prefab) { }
    }
    [On(typeof(ServerConsole))]
    internal static class ConsolePatches
    {
        [Replace] static void PrintFormattedString(string text, ConsoleColor defaultColor) => Native.Print(Log.Info, (int)defaultColor + 1, text);
    }
}
