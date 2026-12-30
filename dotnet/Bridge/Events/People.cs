// What happens to players: joining, roles, damage, movement, voice.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using CentralAuth;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Events.Arguments.ScpEvents;
using LabApi.Events.Handlers;
using LiteNetLib;
using LiteNetLib.Utils;
using MapGeneration;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using PlayerStatsSystem;
using VeloxSL.Bridge.Game;
using UnityEngine;
using P = Patina;

namespace VeloxSL.Bridge.Events
{
    internal static partial class Table
    {
        private static void People()
        {
            Add<P.PlayerPreAuthenticating>(Joining.Ask, PlayerEvents.PreAuthenticating, PlayerEvents.PreAuthenticated);
            Also<P.PlayerPreAuthenticating>(() => Patched.Is(nameof(WhiteList.IsWhitelisted)));
            After(PlayerEvents.Joined, (P.PlayerJoined e) => Of.Hub(e.Player) is ReferenceHub hub ? new(hub) : null);
            Before(PlayerEvents.Kicking, (P.PlayerKicking e) =>
            {
                var (hub, issuer, reason) = (Of.Hub(e.Player), Of.Who(e.Issuer), e.Reason);
                return Past || Acts.Punish.MayKick(hub, issuer, ref reason) ? new(hub, issuer, reason) : Refused<PlayerKickingEventArgs>(e);
            }, (a, e) => e.Reason = a.Reason ?? "");
            Also<P.PlayerKicking>(() => Patched.Is(nameof(BanPlayer.KickUser)));
            After(PlayerEvents.Kicked, (P.PlayerKicked e) => new(Of.Hub(e.Player), Of.Who(e.Issuer), e.Reason));
            Before(PlayerEvents.Banning, (P.PlayerBanning e) =>
            {
                var (hub, issuer, reason, time) = (Of.Hub(e.Player), Of.Who(e.Issuer), e.Reason, (long)e.Seconds);
                return Past || Acts.Punish.MayBan(hub, issuer, ref reason, ref time) ? new(hub, hub?.authManager.UserId, issuer, reason, time) : Refused<PlayerBanningEventArgs>(e);
            }, (a, e) => { e.Reason = a.Reason ?? ""; e.Seconds = Math.Max(0, a.Duration); });
            Also<P.PlayerBanning>(() => Patched.Is(nameof(BanPlayer.BanUser)));
            After(PlayerEvents.Banned, (P.PlayerBanned e) => new(Of.Hub(e.Player), Of.Hub(e.Player)?.authManager.UserId, Of.Who(e.Issuer), e.Reason, (long)e.Seconds));
            Before(PlayerEvents.Muting, (P.PlayerMuting e) => new(Of.Hub(e.Player), More(Admin) ?? Players.Host, e.Intercom));
            After(PlayerEvents.Muted, (P.PlayerMuted e) => new(Of.Hub(e.Player), More(Admin) ?? Players.Host, e.Intercom));
            Before(PlayerEvents.Unmuting, (P.PlayerUnmuting e) => new(Of.Hub(e.Player), More(Admin) ?? Players.Host, e.Intercom));
            After(PlayerEvents.Unmuted, (P.PlayerUnmuted e) => new(Of.Hub(e.Player), More(Admin) ?? Players.Host, e.Intercom));
            Before(PlayerEvents.ReportingCheater, (P.CheaterReporting e) => new(Of.Hub(e.Player), Of.Hub(e.Target), e.Reason), (a, e) =>
            {
                if (a.Reason != e.Reason) Give(w => w.Text(a.Reason ?? ""));
            });
            After(PlayerEvents.ReportedCheater, (P.CheaterReported e) => new(Of.Hub(e.Player), Of.Hub(e.Target), e.Reason));
            Before(PlayerEvents.ReportingPlayer, (P.PlayerReporting e) => new(Of.Hub(e.Player), Of.Hub(e.Target), e.Reason), (a, e) => e.Reason = a.Reason ?? "");
            After(PlayerEvents.ReportedPlayer, (P.PlayerReported e) => new(Of.Hub(e.Player), Of.Hub(e.Target), e.Reason));
            Before(PlayerEvents.ChangingNickname, (P.PlayerChangingNickname e) => new(Of.Hub(e.Player), e.Old, e.Name), (a, e) => e.Name = a.NewNickname);
            After(PlayerEvents.ChangedNickname, (P.PlayerChangedNickname e) => new(Of.Hub(e.Player), e.Old, e.Name));
            Before(PlayerEvents.GroupChanging, (P.PlayerChangingGroup e) => new(Of.Hub(e.Player), Groups.Named(e.Group)), (a, e) => e.Group = Groups.Name(a.Group));
            After(PlayerEvents.GroupChanged, (P.PlayerChangedGroup e) => new(Of.Hub(e.Player), Groups.Named(e.Group)));
            Before(PlayerEvents.ChangingBadgeVisibility, (P.PlayerChangingBadge e) => new(Of.Hub(e.Player), Groups.Global(e.Player), e.Visible));
            After(PlayerEvents.ChangedBadgeVisibility, (P.PlayerChangedBadge e) => new(Of.Hub(e.Player), Groups.Global(e.Player), e.Visible));
            After(PlayerEvents.ReceivedAchievement, (P.PlayerGotAchievement e) => new(Of.Hub(e.Player)?.networkIdentity, (Achievements.AchievementName)(int)e.Achievement));

            Before(PlayerEvents.ChangingRole, (P.PlayerChangingRole e) => Of.Hub(e.Player) is ReferenceHub hub ? new(hub, hub.roleManager.CurrentRole, (RoleTypeId)(int)e.Role, (RoleChangeReason)(int)e.Reason, Players.Flags((byte)e.Flags)) : null,
                (a, e) => { e.Role = (P.RoleTypeId)(int)a.NewRole; e.Reason = (P.RoleChangeReason)(int)a.ChangeReason; e.Flags = (P.SpawnFlags)(byte)a.SpawnFlags; });
            Add<P.PlayerChangedRole>(e =>
            {
                var hub = Of.Hub(e.Player);
                if (hub == null) return;
                var role = hub.roleManager.CurrentRole;
                var asked = asking;
                asking = null;
                if (asked != null && ReferenceEquals(asked.Player?.ReferenceHub, hub))
                {
                    // A plugin wanted the player to stay where he is, and nothing else to change.
                    if (asked.IsAllowed && !asked.UseSpawnPoint) PlayerEvents.OnSpawned(new(hub, role, false, asked.SpawnLocation, asked.HorizontalRotation));
                }
                else if (role is IFpcRole && role.RoleTypeId == (RoleTypeId)(int)e.Role && spawned != role.UniqueLifeIdentifier) Unplaced(hub, role);
                PlayerEvents.OnChangedRole(new(hub, (RoleTypeId)(int)e.Old, role, (RoleChangeReason)(int)e.Reason, Players.Flags((byte)e.Flags)));
            }, PlayerEvents.ChangedRole, PlayerEvents.Spawning, PlayerEvents.Spawned);
            Before(PlayerEvents.Spawning, (P.PlayerSpawning e) => Of.Hub(e.Player) is ReferenceHub hub ? new(hub, Players.Coming(hub, (RoleTypeId)(int)e.Role, (RoleChangeReason)Extra[0], (RoleSpawnFlags)Extra[1]), true, e.Position, e.Yaw) : null,
                (a, e) => { asking = a; e.Position = a.SpawnLocation; e.Yaw = a.HorizontalRotation; if (!a.UseSpawnPoint) e.Allowed = false; });
            Add<P.PlayerSpawned>(e =>
            {
                var hub = Of.Hub(e.Player);
                if (hub == null) return;
                spawned = hub.roleManager.CurrentRole.UniqueLifeIdentifier;
                PlayerEvents.OnSpawned(new(hub, hub.roleManager.CurrentRole, true, e.Position, e.Yaw));
            }, PlayerEvents.Spawned);
            Before(PlayerEvents.ReceivingLoadout, (P.PlayerReceivingLoadout e) => new(Of.Hub(e.Player), Kinds(e.Items), Ammo(e.Ammo), e.Clear), (a, e) =>
            {
                e.Clear = a.InventoryReset;
                e.Items.Clear();
                foreach (var kind in a.Items) e.Items.Add((P.ItemType)(int)kind);
                e.Ammo.Clear();
                foreach (var pair in a.Ammo) e.Ammo.Add(((P.ItemType)(int)pair.Key, pair.Value));
            });
            After(PlayerEvents.ReceivedLoadout, (P.PlayerReceivedLoadout e) => new(Of.Hub(e.Player), Kinds(e.Items), Ammo(e.Ammo), e.Clear));

            Add<P.PlayerHurting>(e =>
            {
                var handler = Damages.Read(Extra, e.Damage);
                Ask(PlayerEvents.Hurting, e, new(Of.Hub(e.Attacker), Of.Hub(e.Player), handler), (a, _) =>
                {
                    e.Damage.Amount = Damages.Amount(a.DamageHandler, e.Damage.Amount);
                    if (ReferenceEquals(a.DamageHandler, handler) || a.DamageHandler == null) return;
                    // Another kind of damage than the one the server asked about.
                    var w = new P.Writer();
                    Damages.Write(w, a.DamageHandler);
                    Back = new byte[w.Length];
                    Buffer.BlockCopy(w.Array, 0, Back, 0, w.Length);
                });
            }, PlayerEvents.Hurting);
            Add<P.PlayerHurt>(e =>
            {
                var hub = Of.Hub(e.Player);
                if (hub == null) return;
                var handler = Damages.Read(Extra, e.Damage);
                if (PlayerStats.OnAnyPlayerDamaged != null) Handlers.ToPlugins(PlayerStats.OnAnyPlayerDamaged, hub, handler);
                if (Watched.Hurt) Handlers.ToPlugins(hub.playerStats.OnThisPlayerDamaged, handler);
                PlayerEvents.OnHurt(new(Of.Hub(e.Attacker), hub, handler));
            }, PlayerEvents.Hurt);
            Also<P.PlayerHurt>(() => PlayerStats.OnAnyPlayerDamaged);
            Also<P.PlayerHurt>(() => Watched.Hurt);
            Before(PlayerEvents.Dying, (P.PlayerDying e) => new(Of.Hub(e.Player), Of.Hub(e.Attacker), Damages.Read(Extra, e.Damage)));
            Add<P.PlayerDied>(e =>
            {
                var hub = Of.Hub(e.Player);
                if (hub == null) return;
                var handler = Damages.Read(Extra, e.Damage);
                if (PlayerStats.OnAnyPlayerDied != null) Handlers.ToPlugins(PlayerStats.OnAnyPlayerDied, hub, handler);
                if (Watched.Died) Handlers.ToPlugins(hub.playerStats.OnThisPlayerDied, handler);
                PlayerEvents.OnDeath(new(hub, Of.Hub(e.Attacker), handler, (RoleTypeId)(int)e.Old, e.Position, (handler as StandardDamageHandler)?.StartVelocity ?? Vector3.zero, hub.PlayerCameraReference.rotation));
            }, PlayerEvents.Death);
            Also<P.PlayerDied>(() => PlayerStats.OnAnyPlayerDied);
            Also<P.PlayerDied>(() => Watched.Died);
            Before(PlayerEvents.SpawningRagdoll, (P.RagdollSpawning e) => Bodies.Preview(Of.Hub(e.Player)) is PlayerRoles.Ragdolls.BasicRagdoll body ? new(Of.Hub(e.Player), body, Damages.Read(Extra, e.Damage)) : null, (a, e) => Bodies.Forget());
            After(PlayerEvents.SpawnedRagdoll, (P.RagdollSpawned e) => Of.Ragdoll(e.Ragdoll) is PlayerRoles.Ragdolls.BasicRagdoll body ? new(Of.Hub(e.Player), body, Damages.Read(Extra, e.Damage)) : null);

            Before(PlayerEvents.Escaping, (P.PlayerEscaping e) => new(Of.Hub(e.Player), (RoleTypeId)(int)e.Old, (RoleTypeId)(int)e.Role, (Escape.EscapeScenarioType)(int)e.Scenario, Zone(e.Player)),
                (a, e) => { e.Role = (P.RoleTypeId)(int)a.NewRole; e.Scenario = (P.EscapeScenario)(int)a.EscapeScenario; });
            After(PlayerEvents.Escaped, (P.PlayerEscaped e) => new(Of.Hub(e.Player), (RoleTypeId)(int)e.Old, (RoleTypeId)(int)e.Role, (Escape.EscapeScenarioType)(int)e.Scenario, Zone(e.Player)));
            Before(PlayerEvents.Cuffing, (P.PlayerCuffing e) => new(Of.Hub(e.Player), Of.Hub(e.Target)));
            After(PlayerEvents.Cuffed, (P.PlayerCuffed e) => new(Of.Hub(e.Player), Of.Hub(e.Target)));
            // The game only tells of what players do.
            Before(PlayerEvents.Uncuffing, (P.PlayerUncuffing e) => e.Player is null ? null : new(Of.Hub(e.Player), Of.Hub(e.Target), Marked));
            After(PlayerEvents.Uncuffed, (P.PlayerUncuffed e) => e.Player is null ? null : new(Of.Hub(e.Player), Of.Hub(e.Target), true));
            Before(PlayerEvents.UpdatingEffect, (P.PlayerUpdatingEffect e) => new(Of.Hub(e.Player), Effects.Of(e.Player, e.Effect), (byte)e.Intensity, e.Seconds), (a, e) => { e.Intensity = a.Intensity; e.Seconds = a.Duration; });
            After(PlayerEvents.UpdatedEffect, (P.PlayerUpdatedEffect e) => new(Of.Hub(e.Player), Effects.Of(e.Player, e.Effect), (byte)e.Intensity, e.Seconds));
            After(ScpEvents.HumeShieldBroken, (P.HumeShieldBroken e) => new(Of.Hub(e.Player)));
            After(PlayerEvents.ChangedSpectator, (P.PlayerChangedSpectator e) => new(Of.Hub(e.Player), Of.Hub(e.Old), Of.Hub(e.Target)));

            After(PlayerEvents.Jumped, (P.PlayerJumped e) => new(Of.Hub(e.Player), e.Strength));
            After(PlayerEvents.MovementStateChanged, (P.PlayerChangedMovement e) => new(Of.Hub(e.Player), (PlayerMovementState)(int)e.Old, (PlayerMovementState)(int)e.State));
            After(PlayerEvents.RoomChanged, (P.PlayerChangedRoom e) => new(Of.Hub(e.Player), Of.Room(e.Old), Of.Room(e.Room)));
            // Nobody goes from one zone to another by dying or by coming back.
            After(PlayerEvents.ZoneChanged, (P.PlayerChangedZone e) => e.Old == P.FacilityZone.None || e.Zone == P.FacilityZone.None ? null : new(Of.Hub(e.Player), (FacilityZone)(int)e.Old, (FacilityZone)(int)e.Zone));
            Before(PlayerEvents.TogglingNoclip, (P.PlayerTogglingNoclip e) => new(Of.Hub(e.Player), e.Enabled));
            After(PlayerEvents.ToggledNoclip, (P.PlayerToggledNoclip e) => new(Of.Hub(e.Player), e.Enabled));
            Before(PlayerEvents.EnteringPocketDimension, (P.PlayerEnteringPocket e) => new(Of.Hub(e.Player)));
            After(PlayerEvents.EnteredPocketDimension, (P.PlayerEnteredPocket e) => new(Of.Hub(e.Player)));
            Before(PlayerEvents.LeavingPocketDimension, (P.PlayerLeavingPocket e) => new(Of.Hub(e.Player), Map.Exit(e.Player), e.Success), (a, e) => e.Success = a.IsSuccessful);
            After(PlayerEvents.LeftPocketDimension, (P.PlayerLeftPocket e) => new(Of.Hub(e.Player), Map.Exit(e.Player), e.Success));
            Before(PlayerEvents.EnteringHazard, (P.PlayerEnteringHazard e) => new(Of.Hub(e.Player), Of.Hazard(e.Hazard)));
            After(PlayerEvents.EnteredHazard, (P.PlayerEnteredHazard e) => new(Of.Hub(e.Player), Of.Hazard(e.Hazard)));
            After(PlayerEvents.LeftHazard, (P.PlayerLeftHazard e) => Of.Hazard(e.Hazard) is Hazards.EnvironmentalHazard hazard ? new(Of.Hub(e.Player), hazard) : null);

            // The game asks before anything changes, and tells when it is over.
            Before(PlayerEvents.UsingIntercom, (P.PlayerUsingIntercom e) => new(Of.Hub(e.Player), e.State == P.IntercomState.Starting ? PlayerRoles.Voice.IntercomState.Ready : (PlayerRoles.Voice.IntercomState)(int)e.State));
            After(PlayerEvents.UsedIntercom, (P.PlayerUsedIntercom e) => e.State == P.IntercomState.Cooldown ? new(Of.Hub(e.Player), PlayerRoles.Voice.IntercomState.Cooldown) : null);
        }

        /// <summary>The last life that began at a place the server chose.</summary>
        private static int spawned = -1;
        /// <summary>What plugins were asked last about the place of a role.</summary>
        private static PlayerSpawningEventArgs asking;
        /// <summary>LabAPI also tells of roles that begin where the player is, and lets plugins choose another place.</summary>
        private static void Unplaced(ReferenceHub hub, PlayerRoleBase role)
        {
            spawned = role.UniqueLifeIdentifier;
            // Where the role would begin, for plugins that want just that.
            if (((IFpcRole)role).SpawnpointHandler?.TryGetSpawnpoint(out var place, out var yaw) != true) (place, yaw) = (Vector3.zero, 0);
            var a = new PlayerSpawningEventArgs(hub, role, false, place, yaw);
            PlayerEvents.OnSpawning(a);
            if (!a.IsAllowed) return;
            if (a.UseSpawnPoint)
            {
                hub.transform.position = a.SpawnLocation;
                Of.To(hub).Look = new P.Look(a.HorizontalRotation, 0);
            }
            PlayerEvents.OnSpawned(new(hub, role, a.UseSpawnPoint, a.SpawnLocation, a.HorizontalRotation));
        }
        private static List<ItemType> Kinds(IEnumerable<P.ItemType> items) => items.Select(i => (ItemType)(int)i).ToList();
        private static Dictionary<ItemType, ushort> Ammo(IEnumerable<(P.ItemType, int)> ammo)
        {
            var all = new Dictionary<ItemType, ushort>();
            foreach (var (kind, amount) in ammo) all[(ItemType)(int)kind] = (ushort)amount;
            return all;
        }
        private static Bounds Zone(P.Player player)
        {
            var at = Of.Hub(player) is ReferenceHub hub ? hub.transform.position : Vector3.zero;
            foreach (var zone in Escape.EscapeZones) if (zone.Contains(at)) return zone;
            return Escape.EscapeZones.Count > 0 ? Escape.EscapeZones[0] : default;
        }
    }

    /// <summary>The first question to plugins about somebody, who is not connected yet.</summary>
    internal static class Joining
    {
        /// <summary>What a plugin decided by itself on the request it was given.</summary>
        private static ConnectionRequest request;
        private static byte[] refusal;
        private static bool forced;

        public static unsafe void Ask(P.PlayerPreAuthenticating e)
        {
            fixed (byte* extra = Table.Extra)
            {
                var r = new P.Reader(extra, Table.Extra.Length);
                Ask(e, r.Bool(), r.Bool(), r.Long(), (CentralAuthPreauthFlags)r.Byte(), r.Bytes(), r.Text(), r.Bytes(), (int)r.UInt());
            }
        }
        private static void Ask(P.PlayerPreAuthenticating e, bool fits, bool listed, long expiration, CentralAuthPreauthFlags flags, byte[] signature, string address, byte[] data, int position)
        {
            if (!listed && !WhiteList.IsWhitelisted(e.UserId))
            {
                ServerConsole.AddLog("Player " + e.UserId + " tried joined from endpoint " + address + ", but is not whitelisted.", ConsoleColor.Gray);
                Back(fits, new[] { (byte)RejectionReason.NotWhitelisted }, false);
                return;
            }
            if (!Passes(address, data))
            {
                Back(fits, refusal ?? new[] { (byte)RejectionReason.Error }, forced);
                return;
            }
            request = Request(address, data, position);
            refusal = null;
            // The position in the packet, not in what the client put into it.
            position = request.Data.Position;
            var a = new PlayerPreAuthenticatingEventArgs(fits, e.UserId, e.IpAddress, expiration, flags, e.Country, signature, request, position);
            PlayerEvents.OnPreAuthenticating(a);
            var solved = request.Result;
            request = null;
            // One writer after the other can hold the same buffer.
            if (solved == ConnectionRequestResult.Reject || solved == ConnectionRequestResult.RejectForce) Back(fits, refusal ?? new byte[0], forced);
            else if (!a.IsAllowed)
            {
                if (a.CustomReject != null) Back(fits, a.CustomReject.CopyData(), a.ForceReject);
                else Back(fits, new[] { (byte)RejectionReason.Error }, true);
            }
            else
            {
                Back(a.CanJoin, null, false);
                if (!a.CanJoin) return;
                Remember(EndPoint(address), e.UserId);
                PlayerEvents.OnPreAuthenticated(new PlayerPreAuthenticatedEventArgs(e.UserId, e.IpAddress, expiration, flags, e.Country, signature, Request(address, data, position - Head(address)), position));
            }
        }
        /// <summary>Who comes from this address. The game forgets it after 200 seconds.</summary>
        private static void Remember(IPEndPoint address, string user)
        {
            var known = CustomLiteNetLib4MirrorTransport.UserIds;
            var old = DateTime.Now.AddSeconds(-200).Ticks;
            foreach (var one in known) if (one.Value.Added <= old) known.TryRemove(one.Key, out _);
            known[address] = new PreauthItem(user);
        }
        /// <summary>What plugins put into the part of the game's method before the one with the event. It ends where the server asks whether everybody has to wait.</summary>
        private static bool Passes(string address, byte[] data)
        {
            if (!Patched.Is(typeof(CustomLiteNetLib4MirrorTransport), nameof(CustomLiteNetLib4MirrorTransport.ProcessConnectionRequest))) return true;
            var (challenge, limit, logs) = (CustomLiteNetLib4MirrorTransport.UseChallenge, CustomLiteNetLib4MirrorTransport.IpRateLimiting, CustomLiteNetLib4MirrorTransport.DisplayPreauthLogs);
            request = Request(address, data, 0);
            (refusal, forced) = (null, true);
            // The server has asked the client for its answer already, and has seen how often he comes. Nothing here would forget him again.
            CustomLiteNetLib4MirrorTransport.UseChallenge = CustomLiteNetLib4MirrorTransport.IpRateLimiting = false;
            try { return Gate.Reaches(() => ((CustomLiteNetLib4MirrorTransport)Mirror.Transport.active).ProcessConnectionRequest(request), _ => CustomLiteNetLib4MirrorTransport.DisplayPreauthLogs = false); }
            finally
            {
                (CustomLiteNetLib4MirrorTransport.UseChallenge, CustomLiteNetLib4MirrorTransport.IpRateLimiting, CustomLiteNetLib4MirrorTransport.DisplayPreauthLogs) = (challenge, limit, logs);
                request = null;
            }
        }
        private static void Back(bool fits, byte[] refused, bool atOnce)
        {
            var w = new P.Writer();
            w.Bool(fits);
            w.Bool(refused != null);
            if (refused != null)
            {
                w.Bytes(refused);
                w.Bool(atOnce);
            }
            Table.Back = new byte[w.Length];
            Buffer.BlockCopy(w.Array, 0, Table.Back, 0, w.Length);
        }
        /// <summary>The request as plugins get to see it. The server keeps the real one.</summary>
        private static ConnectionRequest Request(string address, byte[] data, int position)
        {
            var made = Engine.World.New<ConnectionRequest>();
            var packet = Engine.World.New<NetConnectRequestPacket>();
            var head = Head(address);
            // Some plugins read the whole packet, with the head of the library: what it is, its version, times, and the address of the server.
            var whole = new byte[head + data.Length];
            (whole[0], whole[1], whole[17]) = ((byte)PacketProperty.ConnectRequest, 13, (byte)(head - 18));
            Buffer.BlockCopy(data, 0, whole, head, data.Length);
            packet.Data = new NetDataReader(whole, head, whole.Length);
            packet.Data.SetPosition(head + Math.Min(position, data.Length));
            made.InternalPacket = packet;
            made.RemoteEndPoint = EndPoint(address);
            made._listener = Engine.World.New<LiteNetManager>();
            return made;
        }
        private static int Head(string address) => EndPoint(address).AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? 46 : 34;
        public static IPEndPoint EndPoint(string address)
        {
            var colon = address.LastIndexOf(':');
            return colon > 0 && IPAddress.TryParse(address.Substring(0, colon).Trim('[', ']'), out var ip) && ushort.TryParse(address.Substring(colon + 1), out var port) ? new IPEndPoint(ip, port) : new IPEndPoint(IPAddress.None, 0);
        }
        public static void Solved(ConnectionRequest of, byte[] data, int start, int length)
        {
            if (!ReferenceEquals(of, request)) return;
            refusal = data == null ? null : Enumerable.ToArray(data.Skip(start).Take(length));
            forced = of.Result == ConnectionRequestResult.RejectForce;
        }
    }
    [On(typeof(LiteNetManager))]
    internal static class RequestPatches
    {
        [Replace] static LiteNetPeer OnConnectionSolved(LiteNetManager self, ConnectionRequest request, byte[] rejectData, int start, int length)
        {
            Joining.Solved(request, rejectData, start, length);
            return null;
        }
    }
    [On(typeof(CustomLiteNetLib4MirrorTransport))]
    internal static class TransportPatches
    {
        [Replace] static bool get_DelayConnections()
        {
            if (!Gate.Asking) return CustomLiteNetLib4MirrorTransport._delayConnections;
            Gate.Stop();
            return true;
        }
        [Before] static bool PreauthDisableIdleMode() => !Gate.Asking;
    }
    /// <summary>Which effects a player has, and in what order, depends on the version of the game and on the holidays. The names are always the same.</summary>
    internal static class Effects
    {
        private static readonly Dictionary<Type, P.Effect?> numbers = new Dictionary<Type, P.Effect?>();
        private static readonly Dictionary<P.Effect, Type> types = new Dictionary<P.Effect, Type>();
        public static P.Effect? Number(CustomPlayerEffects.StatusEffectBase effect)
        {
            var type = effect.GetType();
            if (!numbers.TryGetValue(type, out var number)) numbers[type] = number = Enum.TryParse(type.Name, out P.Effect known) ? known : (P.Effect?)null;
            return number;
        }
        public static CustomPlayerEffects.StatusEffectBase Of(P.Player player, P.Effect effect)
        {
            var controller = Copies.Hub(player)?.playerEffectsController;
            if (controller == null || controller.AllEffects == null) return null;
            if (types.TryGetValue(effect, out var type)) return controller._effectsByType.TryGetValue(type, out var found) ? found : null;
            foreach (var one in controller.AllEffects)
            {
                if (Number(one) != effect) continue;
                types[effect] = one.GetType();
                return one;
            }
            return null;
        }
    }
    /// <summary>LabAPI shows a body before it appears. The server has none at that moment.</summary>
    internal static class Bodies
    {
        private static GameObject shown;
        public static PlayerRoles.Ragdolls.BasicRagdoll Preview(ReferenceHub hub)
        {
            if (!(hub?.roleManager.CurrentRole is PlayerRoles.Ragdolls.IRagdollRole role) || role.Ragdoll == null) return null;
            using (Handlers.Hush()) shown = UnityEngine.Object.Instantiate(role.Ragdoll.gameObject);
            shown.SetActive(false);
            return shown.GetComponent<PlayerRoles.Ragdolls.BasicRagdoll>();
        }
        public static void Forget() { if (shown != null) UnityEngine.Object.Destroy(shown); shown = null; }
    }
}
