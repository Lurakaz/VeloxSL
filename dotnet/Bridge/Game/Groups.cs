// The groups of staff. The server reads them from its files, and so does the game's own class, which plugins read and change.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using VeloxSL.Bridge.Acts;
using P = Patina;

namespace VeloxSL.Bridge.Game
{
    internal static class Groups
    {
        private static DateTime read;
        /// <summary>Groups a plugin gave somebody without a word to anybody else.</summary>
        private static readonly List<(string Name, UserGroup Group)> own = new List<(string, UserGroup)>();
        /// <summary>What the server knows.</summary>
        private static ulong known;
        private static PermissionsHandler handler;
        private static (int, int) versions;
        private static int frames;

        /// <summary>Reads the groups like the game does when it starts.</summary>
        public static void Load()
        {
            var path = FileManager.GetAppFolder(true, true, "") + "config_remoteadmin.txt";
            if (!File.Exists(path)) return;
            read = File.GetLastWriteTimeUtc(path);
            YamlConfig Shared(int kind, string file) => GameCore.ConfigSharing.Paths[kind] != null ? new YamlConfig(GameCore.ConfigSharing.Paths[kind] + file) : null;
            ServerStatic.RolesConfigPath = path;
            ServerStatic.RolesConfig = new YamlConfig(path);
            ServerStatic.SharedGroupsConfig = Shared(4, "shared_groups.txt");
            ServerStatic.SharedGroupsMembersConfig = Shared(5, "shared_groups_members.txt");
            Filled = false;
            ServerStatic.PermissionsHandler = new PermissionsHandler(ref ServerStatic.RolesConfig, ref ServerStatic.SharedGroupsConfig, ref ServerStatic.SharedGroupsMembersConfig);
            own.Clear();
            Remember();
            given = Patched.Is(nameof(PermissionsHandler.RefreshPermissions));
            known = Sum();
        }
        /// <summary>Whether a plugin decides which groups there are, so that the files do not.</summary>
        private static bool given;
        /// <summary>Whether the game gave the groups the permissions from the files, which such a plugin can prevent.</summary>
        internal static bool Filled;
        /// <summary>The plugin asks somebody else for the groups now.</summary>
        private static bool waiting;
        /// <summary>The server read its files again. The game does all of this then, and plugins change how.</summary>
        public static void Reread()
        {
            GameCore.ConfigFile.ReloadGameConfigs(false);
            PlayerStatsSystem.AttackerDamageHandler.RefreshConfigs();
            Load();
            if (!given) return;
            // The server kept the groups of the plugin, whatever the files say.
            known = 0;
            waiting = !Filled;
        }

        public static UserGroup Named(string name)
        {
            if (name == null || ServerStatic.PermissionsHandler == null) return null;
            if (ServerStatic.PermissionsHandler.GetGroup(name) is UserGroup group) return group;
            foreach (var one in own) if (one.Name == name) return one.Group;
            // Somebody changed the file, and the server read it again.
            if (ServerStatic.RolesConfigPath == null || File.GetLastWriteTimeUtc(ServerStatic.RolesConfigPath) == read) return null;
            Load();
            return ServerStatic.PermissionsHandler.GetGroup(name);
        }
        /// <summary>The name under which the server knows a group. One of a plugin gets a name.</summary>
        public static string Name(UserGroup group)
        {
            if (group == null) return null;
            if (ServerStatic.PermissionsHandler is PermissionsHandler all) foreach (var pair in all.Groups) if (ReferenceEquals(pair.Value, group)) return pair.Key;
            foreach (var one in own) if (ReferenceEquals(one.Group, group)) return one.Name;
            // A copy of a group that is there.
            if (group.Name != null && ServerStatic.PermissionsHandler?.GetGroup(group.Name) is UserGroup same && Sum(1, "", same) == Sum(1, "", group)) return group.Name;
            var name = "#" + (own.Count + 1);
            own.Add((name, group));
            return name;
        }
        public static bool Global(P.Player player) => Copies.Hub(player)?.serverRoles.HasGlobalBadge ?? false;

        // A dictionary counts how often it was changed.
        private static int Version<K, V>(Dictionary<K, V> of) => (int)(Counter<K, V>.Field?.GetValue(of) ?? of.Count);
        private static class Counter<K, V>
        {
            public static readonly FieldInfo Field = typeof(Dictionary<K, V>).GetField("_version", BindingFlags.Instance | BindingFlags.NonPublic) ?? typeof(Dictionary<K, V>).GetField("version", BindingFlags.Instance | BindingFlags.NonPublic);
        }
        private static void Remember()
        {
            handler = ServerStatic.PermissionsHandler;
            versions = handler == null ? default : (Version(handler.Groups), Version(handler.Members));
        }
        private static ulong Mix(ulong sum, ulong value) => (sum ^ value) * 1099511628211;
        private static ulong Mix(ulong sum, string text)
        {
            if (text != null) foreach (var c in text) sum = Mix(sum, c);
            return Mix(sum, 0xFFFF);
        }
        private static ulong Sum(ulong sum, string name, UserGroup g) =>
            Mix(Mix(Mix(Mix(Mix(Mix(Mix(Mix(sum, name), g.BadgeText), g.BadgeColor), g.Permissions), g.KickPower), g.RequiredKickPower), g.Cover ? 1u : 0), g.HiddenByDefault ? 1u : 0);
        private static ulong Sum()
        {
            var sum = 14695981039346656037;
            if (handler == null) return sum;
            foreach (var pair in handler.Groups) if (pair.Value != null) sum = Sum(sum, pair.Key, pair.Value);
            foreach (var pair in handler.Members) sum = Mix(Mix(sum, pair.Key), pair.Value);
            foreach (var one in own) sum = Sum(sum, one.Name, one.Group);
            return given ? ~sum : sum;
        }
        /// <summary>Hands the server what plugins changed. The game does not tell, so this looks every time, and now and then it looks closely.</summary>
        public static void Look(bool closely = false)
        {
            if (ServerStatic.PermissionsHandler == null) return;
            var before = (handler, versions, given);
            Remember();
            given = Patched.Is(nameof(PermissionsHandler.RefreshPermissions));
            if (!closely && before == (handler, versions, given) && ++frames % 60 != 0) return;
            if (waiting && !closely && before == (handler, versions, given)) return;
            waiting = false;
            var now = Sum();
            if (now == known) return;
            known = now;
            Act.Do(Act.Groups, w =>
            {
                w.Bool(given);
                var rows = new List<(string Name, UserGroup Group)>();
                foreach (var pair in handler.Groups) if (pair.Value != null) rows.Add((pair.Key, pair.Value));
                rows.AddRange(own);
                w.UInt((uint)rows.Count);
                foreach (var (name, group) in rows)
                {
                    w.Text(name);
                    w.Text(group.BadgeText ?? "");
                    w.Text(group.BadgeColor ?? "");
                    w.Bool(group.Cover);
                    w.Bool(group.HiddenByDefault);
                    w.ULong(group.Permissions);
                    w.Byte(group.KickPower);
                    w.Byte(group.RequiredKickPower);
                }
                w.UInt((uint)handler.Members.Count);
                foreach (var pair in handler.Members) { w.Text(pair.Key ?? ""); w.Text(pair.Value ?? ""); }
            });
        }
    }

    [On(typeof(PermissionsHandler))]
    internal static class FillPatches
    {
        [Before] static bool RefreshPermissions(PermissionsHandler self) => Groups.Filled = true;
    }
}
