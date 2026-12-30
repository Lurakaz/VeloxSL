// What the server asks the patches of plugins. See Game/Points.cs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using InventorySystem.Items.Firearms;
using InventorySystem.Items.Firearms.Modules;
using InventorySystem.Items.Firearms.Modules.Misc;
using Mirror;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using PlayerRoles.FirstPersonControl.NetworkMessages;
using RemoteAdmin.Communication;
using RemoteAdmin.Interfaces;
using VeloxSL.Bridge.Events;
using VeloxSL.Bridge.Server;
using UnityEngine;
using P = Patina;

[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Items.Firearms.Modules.HitscanHitregModuleBase", "ServerAppendPrescan *ServerApplyDestructibleDamage")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|ServerConfigSynchronizer", "RefreshRAConfigs")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|PlayerList", "RefreshTitle RefreshTitleSafe")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|RemoteAdmin.Communication.RaPlayerList", "ReceiveData")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|RemoteAdmin.Communication.RaPlayer", "ReceiveData")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|RemoteAdmin.Communication.RaPlayerAuth", "ReceiveData")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|RemoteAdmin.Communication.RaGlobalBan", "ReceiveData")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|RemoteAdmin.Communication.RaClientDataRequest", "ReceiveData")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|RemoteAdmin.Communication.RaDummyActions", "ReceiveData")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|PlayerRoles.FirstPersonControl.NetworkMessages.FpcServerPositionDistributor", "WriteAll")]
[assembly: VeloxSL.Bridge.Stop("Mirror|Mirror.NetworkManager", "OnServerAuthenticated")]

namespace VeloxSL.Bridge.Game
{
    internal static partial class Points
    {
        static Points()
        {
            Shots();
            Admins();
            Things();
            People();
            Facility();
            Written();
            On(Point.Authenticated, () => Patched.Is(typeof(NetworkManager), nameof(NetworkManager.OnServerAuthenticated)), (ref P.Reader r) =>
            {
                var connection = Early.Come(r.Int(), r.Text(), r.Text());
                Say(Gate.Reaches(() => NetworkManager.singleton.OnServerAuthenticated(connection)));
            });
            On(Point.Posing, () => Handlers.HasPlugins(FpcServerPositionDistributor._roleSyncEvent), (ref P.Reader r) =>
            {
                var receiver = Copies.Hub(r.UInt());
                var shown = new (ReferenceHub Hub, RoleTypeId Role, byte[] Data)[r.UInt()];
                for (var i = 0; i < shown.Length; i++) shown[i] = (Copies.Hub(r.UInt()), (RoleTypeId)(sbyte)r.Byte(), Array.Empty<byte>());
                var handlers = FpcServerPositionDistributor._roleSyncEvent?.GetInvocationList();
                if (handlers == null) return;
                for (var i = 0; i < shown.Length && receiver != null; i++)
                {
                    ref var one = ref shown[i];
                    if (one.Hub == null) continue;
                    var (own, data) = (one.Role, NetworkWriterPool.Get());
                    foreach (Func<ReferenceHub, ReferenceHub, RoleTypeId, NetworkWriter, RoleTypeId> handler in handlers)
                        try { using (Handlers.Plugin()) one.Role = handler(one.Hub, receiver, own, data); }
                        catch (Exception e) { Copies.Once("pose " + handler.Method.DeclaringType + e.GetType(), handler.Method.DeclaringType?.FullName + "." + handler.Method.Name + " failed: " + e); }
                    if (data.Position > 0) one.Data = data.ToArray();
                    NetworkWriterPool.Return(data);
                }
                Answer(w =>
                {
                    w.UInt((uint)shown.Length);
                    foreach (var (_, role, data) in shown) { w.Byte((byte)(sbyte)role); w.Bytes(data); }
                });
            });
            On(Point.Sight, () => Patched.Is(typeof(FpcServerPositionDistributor), nameof(FpcServerPositionDistributor.WriteAll)), Look);
        }
        // ---- shots ------------------------------------------------------------------------------------------------------------------------

        private static HitscanResult scanned;
        private static void Shots()
        {
            On(Point.Struck, () => Patched.In(typeof(HitscanHitregModuleBase), nameof(HitscanHitregModuleBase.ServerApplyDestructibleDamage)), (ref P.Reader r) =>
            {
                r.UInt();
                var firearm = Players.Item((ushort)r.UInt()) as Firearm;
                var hit = Table.Struck(r.Byte(), r.UInt(), r.Byte(), r.Vector3(), r.Vector3(), r.Float());
                if (!(hit is DestructibleHitPair pair) || firearm == null || !firearm.TryGetModule<HitscanHitregModuleBase>(out var module)) return;
                Say(Gate.Reaches(() => module.ServerApplyDestructibleDamage(pair, scanned ?? new HitscanResult())));
            });
            On(Point.Prescan, () => Patched.Is(typeof(HitscanHitregModuleBase), nameof(HitscanHitregModuleBase.ServerAppendPrescan)), (ref P.Reader r) =>
            {
                var hub = Copies.Hub(r.UInt());
                var firearm = Players.Item((ushort)r.UInt()) as Firearm;
                if (r.Bool() || scanned == null) scanned = new HitscanResult();
                var ray = new Ray(r.Vector3(), r.Vector3());
                var hit = r.Bool() ? Table.Struck(r.Byte(), r.UInt(), r.Byte(), r.Vector3(), r.Vector3(), r.Float()) : null;
                if (hub == null || firearm == null || !firearm.TryGetModule<HitscanHitregModuleBase>(out var module)) return;
                var result = scanned;
                var reached = Gate.Reaches(() => module.ServerAppendPrescan(ray, result), _ =>
                {
                    if (hit is DestructibleHitPair pair) result.Destructibles.Add(pair);
                    else if (hit is HitRayPair solid) result.Obstacles.Add(solid);
                });
                Say(reached && (hit == null || (hit is DestructibleHitPair one ? result.Destructibles.Contains(one) : result.Obstacles.Contains((HitRayPair)hit))));
            });
        }

        // ---- Remote Admin -----------------------------------------------------------------------------------------------------------------

        private static bool Hears(IServerCommunication communication) => Patched.Is(Patched.Method(communication.GetType(), nameof(IServerCommunication.ReceiveData)));
        private static readonly int[] own = { 0, 1, 3, 5, 7, 8, 9 };
        private static void Admins()
        {
            On(Point.AdminConfig, () => Patched.Is(typeof(ServerConfigSynchronizer), nameof(ServerConfigSynchronizer.RefreshRAConfigs)), (ref P.Reader r) => Configured());
            On(Point.Title, () => Patched.Is(typeof(PlayerList), nameof(PlayerList.RefreshTitleSafe)), (ref P.Reader r) => Say(Gate.Reaches(() => Titles().RefreshTitleSafe())));
            On(Point.TitleCommand, () => Patched.Is(typeof(PlayerList), nameof(PlayerList.RefreshTitle)), (ref P.Reader r) => Say(Gate.Reaches(() => Titles().RefreshTitle())));
            On(Point.PlayerLists, () => Patched.Is(typeof(Utils.RAUtils), nameof(Utils.RAUtils.ProcessPlayerIdOrNamesList)), (ref P.Reader r) =>
            {
                var arguments = new string[r.UInt()];
                for (var i = 0; i < arguments.Length; i++) arguments[i] = r.Text();
                var found = Utils.RAUtils.ProcessPlayerIdOrNamesList(new ArraySegment<string>(arguments), r.Byte(), out var rest, false);
                Answer(w =>
                {
                    w.Bool(found != null);
                    if (found == null) return;
                    var hubs = found.Where(h => h != null).ToList();
                    w.UInt((uint)hubs.Count);
                    foreach (var hub in hubs) w.UInt(hub.netId);
                    w.UInt((uint)(rest?.Length ?? 0));
                    if (rest != null) foreach (var one in rest) w.Text(one);
                });
            });
            On(Point.AdminData, () => CommunicationProcessor.ServerCommunication.Any(c => Hears(c.Value) || Array.IndexOf(own, c.Key) < 0), (ref P.Reader r) =>
            {
                var sender = Copies.Hub(r.UInt())?.queryProcessor._sender;
                var number = r.Int();
                var data = r.Text();
                if (sender == null || !CommunicationProcessor.ServerCommunication.TryGetValue(number, out var communication)) return;
                if (Array.IndexOf(own, number) < 0) { communication.ReceiveData(sender, data); Say(false); }
                else if (Hears(communication)) Say(Gate.Reaches(() => communication.ReceiveData(sender, data)));
            });
        }
        private static void Configured()
        {
            var synchronizer = ServerConfigSynchronizer.Singleton;
            if (synchronizer != null) Gate.Reaches(() => synchronizer.RefreshRAConfigs());
        }
        private static PlayerList titles;
        /// <summary>The object with the player list. A server has none that is of use for anything else.</summary>
        private static PlayerList Titles() => PlayerList.singleton != null ? PlayerList.singleton : titles != null ? titles : titles = Engine.World.New<PlayerList>();

        private static int configured = -1;
        /// <summary>In the game the settings are also refreshed when a round begins.</summary>
        public static void Round()
        {
            if (configured == Copies.Round || ServerConfigSynchronizer.Singleton == null) return;
            configured = Copies.Round;
            if (Patched.Is(typeof(ServerConfigSynchronizer), nameof(ServerConfigSynchronizer.RefreshRAConfigs))) Configured();
        }

        // ---- who sees whom ----------------------------------------------------------------------------------------------------------------

        /// <summary>For how long plugins may look around in one frame, in milliseconds. Whoever is not looked at then comes first in the next one.</summary>
        private const double Patience = 3;
        private static readonly Stopwatch watch = new Stopwatch();
        private static readonly NetworkWriter positions = new NetworkWriter();
        private static readonly NetworkReader said = new NetworkReader(new byte[0]);
        private static readonly HashSet<int> visible = new HashSet<int>();
        /// <summary>Whether plugins look around. They only find out then what others are to be told, and tell nobody.</summary>
        public static bool Looking { get; private set; }
        private static readonly P.Writer sights = new P.Writer();
        private static void Look(ref P.Reader r)
        {
            var all = new uint[r.UInt()];
            for (var i = 0; i < all.Length; i++) all[i] = r.UInt();
            FpcServerPositionDistributor.EnsureArrayCapacity();
            watch.Restart();
            sights.Clear();
            var done = 0;
            Looking = true;
            try
            {
                foreach (var id in all)
                {
                    if (done > 0 && watch.Elapsed.TotalMilliseconds > Patience) break;
                    done++;
                    Look(id);
                }
            }
            finally { Looking = false; }
            Answer(w =>
            {
                w.UInt((uint)done);
                for (var i = 0; i < sights.Length; i++) w.Byte(sights.Array[i]);
            });
        }
        private static void Look(uint id)
        {
            sights.UInt(id);
            var receiver = Copies.Hub(id);
            positions.Reset();
            if (receiver == null || Gate.Reaches(() => FpcServerPositionDistributor.WriteAll(receiver, positions))) { sights.Bool(false); return; }
            sights.Bool(true);
            // What they would send says whom they let him see. The server knows better where everybody is.
            visible.Clear();
            said.SetBuffer(positions.ToArraySegment());
            for (int count = said.ReadUShort(); count > 0; count--)
            {
                visible.Add(said.ReadRecyclablePlayerId().Value);
                new FpcSyncData(said);
            }
            var at = 0u;
            foreach (var hub in ReferenceHub.AllHubs) if (Seen(hub, receiver)) at++;
            sights.UInt(at);
            foreach (var hub in ReferenceHub.AllHubs)
            {
                if (!Seen(hub, receiver)) continue;
                sights.UInt(hub.netId);
                sights.Bool(visible.Contains(hub.PlayerId));
                sights.Byte((byte)(sbyte)(hub.roleManager.PreviouslySentRole.TryGetValue(receiver.netId, out var role) ? role : RoleTypeId.None));
            }
        }
        private static bool Seen(ReferenceHub hub, ReferenceHub receiver) => !hub.isLocalPlayer && !ReferenceEquals(hub, receiver) && hub.roleManager.CurrentRole is IFpcRole;
    }

    [On(typeof(FpcServerPositionDistributor))]
    internal static class DistributorPatches
    {
        /// <summary>While plugins look around, they only note what role somebody is to be taken for. The server tells the client.</summary>
        [Before] static bool SendRole(ReferenceHub receiver, ReferenceHub hub, RoleTypeId targetRole, NetworkWriter spoofedData)
        {
            if (!Points.Looking) return true;
            hub.roleManager.PreviouslySentRole[receiver.netId] = targetRole;
            return false;
        }
    }

    /// <summary>Clients that are no players yet, because a plugin has not decided about them.</summary>
    internal static class Early
    {
        private static readonly Dictionary<int, NetworkConnectionToClient> all = new Dictionary<int, NetworkConnectionToClient>();
        public static NetworkConnectionToClient Come(int id, string address, string end)
        {
            var connection = new NetworkConnectionToClient(id) { IpOverride = address, isAuthenticated = true };
            all[id] = NetworkServer.connections[id] = connection;
            Peers.Add(id, end);
            return connection;
        }
        public static bool Is(NetworkConnection connection) => connection != null && all.TryGetValue(connection.connectionId, out var one) && ReferenceEquals(one, connection);
        /// <summary>He is a player now, or no longer there.</summary>
        public static NetworkConnectionToClient Take(int id)
        {
            if (!all.TryGetValue(id, out var connection)) return null;
            all.Remove(id);
            return connection;
        }
    }
#if !V14
    [On(typeof(CustomNetworkManager))]
    internal static class ManagerPatches
    {
        /// <summary>A plugin that let somebody wait calls this when he may go on.</summary>
        [Replace] static void OnServerConnect(CustomNetworkManager self, NetworkConnectionToClient conn)
        {
            if (!Early.Is(conn)) return;
            var w = P.Wire.Args();
            w.Int(conn.connectionId);
            P.Wire.Ask(Native.Op.Admit, w);
        }
    }
#endif
}
