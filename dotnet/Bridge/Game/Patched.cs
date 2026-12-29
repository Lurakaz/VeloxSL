// Patches of plugins on the game's code.
//
// The server does most things without the game's code, so a patch on it has nothing to change by itself. Here is the list of what plugins patched.
// Wherever the server does something that belongs to one of these methods, it runs the method, or asks what the patches say about it: see the places
// that use this list, and Gate.cs for the messages of clients.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using CommandSystem;

namespace VeloxSL.Bridge.Game
{
    internal static class Patched
    {
        private const string Mine = "veloxsl";
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly Type[] places = { typeof(BanPlayer), typeof(BanHandler), typeof(WhiteList), typeof(PermissionsHandler) };
        private static Assembly harmony;
        private static MethodInfo all, info;
        private static IDictionary state;
        /// <summary>What a plugin does with a method.</summary>
        [Flags]
        public enum Kind { None = 0, Before = 1, After = 2, Inside = 4 }
        private static Dictionary<MethodBase, Kind> methods = new Dictionary<MethodBase, Kind>();
        /// <summary>What Harmony last knew about each method, to see changes.</summary>
        private static readonly Dictionary<MethodBase, object> known = new Dictionary<MethodBase, object>();
        private static readonly Dictionary<Type, MethodInfo> runs = new Dictionary<Type, MethodInfo>();
        private static double next;

        /// <summary>The methods of the game that plugins patched.</summary>
        public static ICollection<MethodBase> All => methods.Keys;
        public static bool Is(MethodBase method) => methods.Count > 0 && method != null && methods.ContainsKey(method);
        /// <summary>Whether plugins patched a method, whichever of those with this name.</summary>
        public static bool Is(string method) => (wanted.Add((typeof(BanPlayer), method)) | true) && methods.Count > 0 && methods.Keys.Any(m => m.Name == method && Array.IndexOf(places, m.DeclaringType) >= 0);
        public static bool Is(Type type, string method) => How(type, method) != Kind.None;
        /// <summary>Whether plugins patched a method with this name in one of the classes that are a <paramref name="type"/>.</summary>
        public static bool In(Type type, string method) => (families.Add((type, method)) | true) && methods.Count > 0 && methods.Keys.Any(m => m.Name == method && type.IsAssignableFrom(m.DeclaringType));
        /// <summary>What plugins do with the method an object runs.</summary>
        public static Kind How(object of, string method) => methods.Count > 0 && Method(of.GetType(), method) is MethodInfo own && methods.TryGetValue(own, out var how) ? how : Kind.None;
        public static Kind How(Type type, string method)
        {
            wanted.Add((type, method));
            var how = Kind.None;
            if (methods.Count > 0) foreach (var pair in methods) if (pair.Key.Name == method && pair.Key.DeclaringType == type) how |= pair.Value;
            return how;
        }
        /// <summary>Whether plugins patched a command of the game.</summary>
        public static bool Is(ICommand command) => methods.Count > 0 && methods.ContainsKey(Method(command.GetType()));
        private static MethodInfo Method(Type command)
        {
            if (!runs.TryGetValue(command, out var method)) runs[command] = method = command.GetInterfaceMap(typeof(ICommand)).TargetMethods.First(m => m.Name.EndsWith("Execute"));
            return method;
        }
        private static readonly Dictionary<(Type, string), MethodInfo> latest = new Dictionary<(Type, string), MethodInfo>();
        /// <summary>The method an object of this type runs when somebody calls the one with this name.</summary>
        public static MethodInfo Method(Type type, string name)
        {
            if (latest.TryGetValue((type, name), out var method)) return method;
            for (var t = type; t != null && method == null; t = t.BaseType) method = t.GetMethods(Any | BindingFlags.DeclaredOnly).FirstOrDefault(m => m.Name == name);
            return latest[(type, name)] = method;
        }

        /// <summary>Whether plugins patched one method. This is for what happens often.</summary>
        public sealed class Point
        {
            private readonly Type type;
            private readonly string name;
            public Kind How { get; private set; }
            public bool Is => How != Kind.None;
            public Point(Type type, string name)
            {
                (this.type, this.name) = (type, name);
                points.Add(this);
                Look();
            }
            internal void Look() => How = Patched.How(type, name);
        }
        private static readonly List<Point> points = new List<Point>();

        // Which methods somebody asked about, and which ones in all classes of a kind.
        private static readonly HashSet<(Type, string)> wanted = new HashSet<(Type, string)>(), families = new HashSet<(Type, string)>();
        private static readonly HashSet<MethodBase> told = new HashSet<MethodBase>();
        private static double judge = double.MaxValue;
        /// <summary>Methods whose results the server gets in another way, see Tuned.cs, those that only plugins call, and those that never run on a server.</summary>
        private static readonly HashSet<string> covered = new HashSet<string>
        {
            "NetworkClient.OnTransportData", "ServerConsole.AddLog", "ServerConsole.PrintFormattedString", "PlayerAuthenticationManager.set_InstanceMode", "PrimitiveObjectToy.set_NetworkMaterialColor", "PrimitiveObjectToy.set_NetworkPrimitiveFlags", "PrimitiveObjectToy.SetFlags", "PrimitiveObjectToy.SetPrimitive", "Scp106MovementModule.GetSlowdownFromCollider",
            "HitboxIdentity.IsEnemy", "HitboxIdentity.IsDamageable", "Footprint..ctor", "RoleSyncInfo..ctor", "GeneralKillsHandler.HandleAttackerKill", "Scp079Recontainer.OnServerRoleChanged", "PlayerRolesUtils.IsHuman", "PlayerRolesUtils.IsSCP",
            "PlayerRolesUtils.GetTeam", "PlayerRolesUtils.GetRoleId", "PlayerRolesUtils.GetFaction", "Inventory.get_StaminaUsageMultiplier", "Inventory.get_SprintingDisabled", "CassieScpTerminationAnnouncement.OnStartedPlaying", "NicknameSync.set_Network_customPlayerInfoString", "NicknameSync.set_Network_playerInfoToShow", "ServerConsole.ReloadServerName",
        };
        /// <summary>Patches that miss nothing. CedMod turns away connections with made-up data, which the server does as well. The others are about waves the
        /// plugins add, and those run through the game's code.</summary>
        private static readonly HashSet<string> done = new HashSet<string>
        {
            "CedModV3 CustomLiteNetLib4MirrorTransport.ProcessConnectionRequest", "CustomRespawnWaves WaveSpawner.GetSpawnableTeam", "CustomRespawnWaves WaveUpdateMessage.ServerSendUpdate",
            "SerpentsHand WaveAnnouncementBase.PlayAnnouncement",
        };
        private static bool Matters(MethodBase method)
        {
            var type = method.DeclaringType;
            if (!Lives.IsGames(type) || typeof(ICommand).IsAssignableFrom(type) || Array.IndexOf(places, type) >= 0 || covered.Contains(type.Name + "." + method.Name)) return true;
            if (wanted.Contains((type, method.Name)) || families.Any(f => f.Item2 == method.Name && f.Item1.IsAssignableFrom(type))) return true;
            // The game's own code gives out the roles as soon as one of these is patched.
            if (type.Namespace == typeof(PlayerRoles.RoleAssign.RoleAssigner).Namespace && type != typeof(PlayerRoles.RoleAssign.ScpSpawnPreferences)) return true;
            // Only plugins ask for these, in the game as well.
            if (method.Name == "get_StaminaRegenMultiplier" || type == typeof(InventorySystem.Items.Scp1509.Scp1509Item) && method.Name.StartsWith("get_")) return true;
            return Gate.Knows(method) || Calls.Knows(method) || method is MethodInfo one && Lives.Runs(one);
        }
        /// <summary>Tells once which patches are on code the server does not run. Whoever looks for the reason of something should know.</summary>
        private static void Judge()
        {
            var idle = new SortedDictionary<string, SortedSet<string>>();
            foreach (var method in methods.Keys)
            {
                if (!told.Add(method) || Matters(method)) continue;
                var patches = info.Invoke(null, new object[] { method });
                foreach (var list in new[] { "Prefixes", "Postfixes", "Transpilers", "Finalizers" })
                    if (patches != null && Get(patches, list) is IEnumerable some)
                        foreach (var one in some)
                            if (Get(one, "owner") as string != Mine && Get(one, "PatchMethod") is MethodInfo own)
                            {
                                var plugin = own.DeclaringType?.Assembly.GetName().Name ?? "A plugin";
                                var name = method.DeclaringType.Name + "." + method.Name;
                                if (done.Contains(plugin + " " + name)) continue;
                                if (!idle.TryGetValue(plugin, out var names)) idle[plugin] = names = new SortedSet<string>();
                                names.Add(name);
                            }
            }
            foreach (var plugin in idle) Log.Write(Log.Info, plugin.Key + " patches " + string.Join(", ", plugin.Value) + ". The server has its own code for this, so " + (plugin.Value.Count == 1 ? "this patch only does" : "these patches only do") + " something where plugins call " + (plugin.Value.Count == 1 ? "the method." : "the methods."));
        }

        /// <summary>Looks now and then what plugins patched. Nobody tells.</summary>
        public static void Look(double now)
        {
            if (now < next) return;
            next = now + 1;
            if (judge == 0) judge = now + 10;
            if (now >= judge)
            {
                judge = double.MaxValue;
                try { Judge(); }
                catch (Exception e) { Log.Write(Log.Warn, "Looking at the patches of plugins failed: " + e); }
            }
            try { Look(); }
            catch (Exception e)
            {
                next = double.MaxValue;
                Copies.Once("patches", "The server cannot see what plugins patched, so it does not ask their patches: " + e);
            }
        }
        private static void Look()
        {
            if (harmony == null)
            {
                harmony = Array.Find(AppDomain.CurrentDomain.GetAssemblies(), a => a.GetName().Name == "0Harmony");
                if (harmony == null) return;
                var type = harmony.GetType("HarmonyLib.Harmony");
                all = type?.GetMethod("GetAllPatchedMethods", Type.EmptyTypes);
                info = type?.GetMethod("GetPatchInfo", new[] { typeof(MethodBase) });
            }
            if (all == null || info == null) return;
            // Asking for the details takes long. Harmony keeps them packed, and makes a new package for every change.
            state = state ?? harmony.GetType("HarmonyLib.HarmonySharedState")?.GetField("state", Any)?.GetValue(null) as IDictionary;
            var changed = new List<MethodBase>();
            if (state != null)
            {
                lock (state)
                    foreach (DictionaryEntry pair in state)
                        if (pair.Key is MethodBase method && (!known.TryGetValue(method, out var before) || !ReferenceEquals(before, pair.Value)))
                        {
                            known[method] = pair.Value;
                            changed.Add(method);
                        }
            }
            else
            {
                // What it does with a method is only looked at once then.
                foreach (var method in (IEnumerable<MethodBase>)all.Invoke(null, null))
                    if (method != null && !known.ContainsKey(method))
                    {
                        known[method] = method;
                        changed.Add(method);
                    }
            }
            var news = false;
            foreach (var method in changed)
            {
                if (method.DeclaringType == null || !Lives.IsGames(method.DeclaringType) && method.DeclaringType.Assembly != typeof(LabApi.Loader.PluginLoader).Assembly) continue;
                var how = ByPlugins(method);
                if (how == (methods.TryGetValue(method, out var before) ? before : Kind.None)) continue;
                news = true;
                if (before == Kind.None && method.Name.EndsWith("Execute") && typeof(ICommand).IsAssignableFrom(method.DeclaringType)) Follow(method);
                if (how == Kind.None) methods.Remove(method); else methods[method] = how;
            }
            if (!news) return;
            judge = 0;
            foreach (var point in points) point.Look();
            Gate.Choose();
            Points.Choose();
            Calls.Choose();
            Server.CommandList.Dirty = Events.Table.Dirty = true;
        }
        private static object Get(object of, string name) => of.GetType().GetField(name, Any)?.GetValue(of) ?? of.GetType().GetProperty(name, Any)?.GetValue(of);
        private static Kind ByPlugins(MethodBase method)
        {
            var how = Kind.None;
            var patches = info.Invoke(null, new object[] { method });
            if (patches == null) return how;
            foreach (var (list, kind) in new[] { ("Prefixes", Kind.Before), ("Postfixes", Kind.After), ("Transpilers", Kind.Inside), ("Finalizers", Kind.After) })
                if (Get(patches, list) is IEnumerable some)
                    foreach (var one in some) if (Get(one, "owner") as string != Mine) how |= kind;
            return how;
        }

        /// <summary>Lets the server run a command where the game's code would run, after everything plugins want to do first.</summary>
        private static void Follow(MethodBase method) => Last(method, nameof(Run));
        /// <summary>Leaves nothing of a method but what plugins do before and after it.</summary>
        public static void Empty(MethodBase method) => Last(method, nameof(Nothing));
        private static bool Nothing() => false;
        /// <summary>Adds something of the server's own to a method, after everything plugins do before it.</summary>
        private static void Last(MethodBase method, string own)
        {
            var type = harmony.GetType("HarmonyLib.HarmonyMethod");
            var mine = Activator.CreateInstance(type, typeof(Patched).GetMethod(own, Any));
            type.GetField("priority").SetValue(mine, int.MinValue);
            var patch = harmony.GetType("HarmonyLib.Harmony").GetMethod("Patch");
            var arguments = new object[patch.GetParameters().Length];
            arguments[0] = method;
            arguments[1] = mine;
            patch.Invoke(Activator.CreateInstance(harmony.GetType("HarmonyLib.Harmony"), Mine), arguments);
        }
        private static bool Run(ICommand __instance, ArraySegment<string> __0, ICommandSender __1, ref string __2, ref bool __result)
        {
            if (!Server.CommandList.Own(__instance, __0, __1, out var success, out var answer)) return true;
            (__result, __2) = (success, answer);
            return false;
        }

        private static string asked;
        private static bool reached;
        /// <summary>Lets the patches of a method see what the server is about to do. False if they keep it from happening.</summary>
        public static bool Allows(string method, Action call)
        {
            if (!Is(method)) return true;
            var before = (asked, reached);
            (asked, reached) = (method, false);
            try
            {
                call();
                return reached;
            }
            finally { (asked, reached) = before; }
        }
        /// <summary>For the methods themselves: whether this is one of these questions. Then nothing has to happen.</summary>
        public static bool Asks(string method)
        {
            if (asked != method || reached) return false;
            return reached = true;
        }
    }
}
