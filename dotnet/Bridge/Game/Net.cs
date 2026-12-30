// The network of the game, as plugins see it: they send messages, call methods on clients and write synchronized fields.
// Messages go to the server as they are, which hands them to the players. For everything else see Copies.cs.
using System;
using System.Collections.Generic;
using System.Reflection;
using Mirror;
using VeloxSL.Bridge.Server;
using UnityEngine;

namespace VeloxSL.Bridge.Game
{
    internal static class Net
    {
        /// <summary>The players who get what is sent to everybody. Every copy has the same ones.</summary>
        public static readonly Dictionary<int, NetworkConnectionToClient> Everyone = new Dictionary<int, NetworkConnectionToClient>();
        private static readonly List<NetworkBehaviour> written = new List<NetworkBehaviour>();
        private static bool flushing;
        public static bool Waiting => (written.Count > 0 || receiver != 0) && !flushing;

        public static void Begin()
        {
            NetworkServer.active = true;
            NetworkServer.initialized = true;
            NetworkServer.dontListen = true;
            NetworkServer.tickRate = 60;
            // How values are read and written, which the engine would have prepared.
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try { assembly.GetType("Mirror.GeneratedNetworkCode")?.GetMethod("InitReadWriters", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(null, null); }
                catch (Exception e) { Log.Write(Log.Error, "The messages of " + assembly.GetName().Name + " cannot be read: " + (e.InnerException ?? e)); }
            }
        }

        /// <summary>Somebody wrote a synchronized field.</summary>
        public static void Written(NetworkBehaviour component)
        {
            var identity = component._identityCache;
            if (identity is null || identity.netId == 0 || Handlers.Quiet) return;
            if (!written.Contains(component)) written.Add(component);
        }
        /// <summary>Hands what plugins wrote to the server. That happens before anything else is asked of it.</summary>
        public static void Flush()
        {
            if (flushing || !Waiting) return;
            flushing = true;
            try
            {
                // The message was first: another one only comes after this.
                if (receiver != 0) Send();
                for (var i = 0; i < written.Count; i++)
                {
                    try { Fields.Write(written[i]); }
                    catch (Exception e) { Log.Write(Log.Error, "A field of a " + written[i].GetType().Name + " could not be changed: " + e); }
                }
            }
            finally { written.Clear(); flushing = false; }
        }

        // Plugins send a message to a connection, which puts it into the batch for its channel. The batch it gets here is this one, and what is in there goes to
        // the server before anything else happens.
        private static readonly Batcher sent = new Batcher(int.MaxValue / 2), nobody = new Batcher(int.MaxValue / 2);
        private static long receiver;
        private static byte channel;
        public static Batcher Batch(NetworkConnection to, int on)
        {
            var player = to.identity is NetworkIdentity identity ? identity.netId : 0;
            if (Handlers.Quiet || player == 0 && !Early.Is(to))
            {
                if (nobody.batch != null) nobody.batch.Position = Batcher.TimestampSize;
                return nobody;
            }
            Flush();
            // Whoever is no player yet has a number below zero here.
            (receiver, channel) = (player != 0 ? player : -1L - to.connectionId, (byte)on);
            return sent;
        }
        private static void Send()
        {
            var (to, on) = (receiver, channel);
            receiver = 0;
            var batch = sent.batch;
            if (batch == null) return;
            var all = new NetworkReader(batch.ToArraySegment()) { Position = Batcher.TimestampSize };
            while (all.Remaining > 0)
            {
                var message = all.ReadBytesSegment((int)Compression.DecompressVarUInt(all));
                var w = Patina.Wire.Args();
                w.Byte(on);
                if (to > 0)
                {
                    w.UInt(1);
                    w.UInt((uint)to);
                }
                else w.Int((int)(-1 - to));
                w.Bytes(message.Array, message.Offset, message.Count);
                Patina.Wire.Ask(to > 0 ? Native.Op.Send : Native.Op.SendTo, w);
            }
            batch.Position = Batcher.TimestampSize;
        }
    }

#if !V14
    [On(typeof(LabApi.Features.Networking.SpawnablePrefabs))]
#endif
    internal static class PrefabPatches
    {
#if V14
        /// <summary>The list of the network manager in the game's scene.</summary>
        private static readonly uint[] listed =
        {
            1704345398, 858699872, 3613149668, 1306864341, 1321952889, 3956448839, 712426663, 3539746802, 3087007600, 359728307, 1824808402,
            3375932423, 144958943, 2026969629, 1734743361, 162530276, 4046276968, 2332883846, 3938583646, 1891631329, 6069361,
        };
        /// <summary>What parts of the game add when its network starts.</summary>
        public static void Fill()
        {
            var network = (CustomNetworkManager)NetworkManager.singleton;
            Add(network.playerPrefab);
            foreach (var asset in listed) if (Engine.Assets.Spawned(asset) is GameObject prefab) { network.spawnPrefabs.Add(prefab); Add(prefab); }
            using (Handlers.Hush())
            {
                foreach (var part in new Action[]
                {
                    InventorySystem.InventoryItemLoader.RegisterPrefabs, InventorySystem.Items.ThrowableProjectiles.ThrowableNetworkHandler.RegisterProjectiles,
                    MapGeneration.Distributors.SpawnablesDistributorSettings.RegisterSpawnables, MapGeneration.RoomConnectors.RoomConnectorDistributorSettings.RegisterSpawnables,
                })
                    try { part(); }
                    catch (Exception e) { Log.Write(Log.Warn, "Plugins cannot find the prefabs of " + part.Method.DeclaringType.Name + ": " + e.Message); }
            }
            foreach (var ragdoll in PlayerRoles.Ragdolls.RagdollManager.AllRagdollPrefabs) Add(ragdoll.gameObject);
            Cloud();
        }
#else
        /// <summary>The prefabs are only read from the game's files when a plugin wants one of them.</summary>
        [Before] static void get_List() => Fill();
        private static void Fill()
        {
            if (NetworkClient.prefabs.Count > 0) return;
            foreach (var prefab in Engine.Assets.Spawnable()) Add(prefab);
            if (NetworkManager.singleton != null) Add(NetworkManager.singleton.playerPrefab);
            Cloud();
        }
#endif
        private static void Cloud()
        {
            if (PlayerRoles.PlayerRoleLoader.TryGetRoleTemplate<PlayerRoles.PlayableScps.Scp939.Scp939Role>(PlayerRoles.RoleTypeId.Scp939, out var dog) &&
                dog.SubroutineModule.TryGetSubroutine<PlayerRoles.PlayableScps.Scp939.Scp939AmnesticCloudAbility>(out var cloud) && cloud._instancePrefab != null) Add(cloud._instancePrefab.gameObject);
        }
        private static void Add(GameObject prefab)
        {
            if (prefab != null && prefab.TryGetComponent<NetworkIdentity>(out var identity)) NetworkClient.prefabs[identity.assetId] = prefab;
        }
    }

    [On(typeof(NetworkConnection))]
    internal static class ConnectionPatches
    {
        /// <summary>Only what puts messages into it wants it.</summary>
        [Replace] static Batcher GetBatchForChannelId(NetworkConnection self, int channelId) => Net.Batch(self, channelId);
    }
    [On(typeof(NetworkConnectionToClient))]
    internal static class ClientPatches
    {
        [Replace] static string get_OriginalIpAddress(NetworkConnectionToClient self) => self.IpOverride ?? "";
        [Replace] static void Disconnect(NetworkConnectionToClient self)
        {
            if (!Handlers.Quiet && self.identity is NetworkIdentity player && player.netId != 0) new Patina.Player(player.netId).Disconnect("");
        }
        [Replace] static double get_rtt(NetworkConnectionToClient self) => self.identity is NetworkIdentity player && player.netId != 0 ? new Patina.Player(player.netId).Ping / 1000.0 : 0;
    }
    [On(typeof(LocalConnectionToClient))]
    internal static class LocalPatches
    {
        [Replace] static void Send(LocalConnectionToClient self, ArraySegment<byte> segment, int channelId) { }
        [Replace] static void Disconnect(LocalConnectionToClient self) { }
    }
    [On(typeof(NetworkMessages))]
    internal static class MessagePatches
    {
        /// <summary>The server cuts large messages into pieces, unless they are of the kind that may get lost.</summary>
        [Replace] static int MaxContentSize(int channelId) => channelId == Channels.Unreliable || channelId == 2 || channelId == 3 ? 1400 : 1 << 24;
    }
    [On(typeof(NetworkBehaviour))]
    internal static class BehaviourPatches
    {
        [Replace] static void SetSyncVarDirtyBit(NetworkBehaviour self, ulong dirtyBit) { self.syncVarDirtyBits |= dirtyBit; Net.Written(self); }
        [Replace] static void SetSyncObjectDirtyBit(NetworkBehaviour self, ulong dirtyBit) { self.syncObjectDirtyBits |= dirtyBit; Net.Written(self); }
        // What follows from a new value is there to be seen, or is news of its own.
        [Replace] static void GeneratedSyncVarDeserialize<T>(NetworkBehaviour self, ref T field, Action<T, T> OnChanged, T value) => field = value;
    }
    [On(typeof(NetworkServer))]
    internal static class ServerPatches
    {
        [Replace] static void SpawnObject(GameObject obj, NetworkConnection ownerConnection)
        {
            if (Handlers.Quiet) return;
            if (!obj.TryGetComponent<NetworkIdentity>(out var identity)) { Debug.LogError("SpawnObject " + obj.name + " has no NetworkIdentity. Please add a NetworkIdentity to " + obj.name); return; }
            if (identity.netId == 0) Copies.Spawn(identity, ownerConnection);
        }
        [Replace] static void DestroyObject(NetworkIdentity identity, NetworkServer.DestroyMode mode)
        {
            if (Handlers.Quiet) return;
            if (mode == NetworkServer.DestroyMode.Destroy) Copies.Destroy(identity); else Copies.Unspawn(identity);
        }
        [Replace] static void Shutdown() { }
        [Replace] static void DisconnectAll() { foreach (var c in new List<NetworkConnectionToClient>(Net.Everyone.Values)) c.Disconnect(); }
    }
    [On(typeof(NetworkIdentity))]
    internal static class IdentityPatches
    {
        [Replace] static void OnDestroy(NetworkIdentity self) => Copies.Died(self);
        // Everybody sees everything, so nobody keeps lists of his own.
        [Replace] static void AddObserver(NetworkIdentity self, NetworkConnectionToClient conn) { }
        [Replace] static void RemoveObserver(NetworkIdentity self, NetworkConnection conn) { }
        [Replace] static void ClearObservers(NetworkIdentity self) { }
    }

    /// <summary>What plugins write into synchronized fields.</summary>
    internal static class Fields
    {
        private static readonly HashSet<string> said = new HashSet<string>();
        public static void Write(NetworkBehaviour component)
        {
            // What the server makes of the first can overwrite the rest here, so that is put aside before.
            var written = component.syncVarDirtyBits;
            (byte[], byte[])? rest = null;
            if ((component.syncVarDirtyBits = written & Acts.Shared.Rest(component)) != 0) rest = Copies.Pack(component);
            component.syncVarDirtyBits = written;
            var taken = Acts.Shared.Written(component);
            if (!taken || rest != null) taken = Copies.Hand(component, taken ? rest : null);
            component.syncVarDirtyBits = 0;
            component.syncObjectDirtyBits = 0;
            // What a plugin has not spawned yet goes to the players as a whole when it does.
            if (!taken && component.netId != 0 && said.Add(component.GetType().Name)) Log.Write(Log.Warn, "A plugin writes a field of " + component.GetType().Name + ", which this server does not take over.");
        }
    }
}
