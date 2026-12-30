// The copies of the players.
using System;
using System.Collections.Generic;
using System.Linq;
using CentralAuth;
using InventorySystem.Items;
using Mirror;
using Mirror.LiteNetLib4Mirror;
using NetworkManagerUtils.Dummies;
using PlayerRoles;
using PlayerRoles.RoleAssign;
using PlayerRoles.FirstPersonControl;
using PlayerRoles.Subroutines;
using RemoteAdmin;
using VeloxSL.Bridge.Engine;
using VeloxSL.Bridge.Server;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VeloxSL.Bridge.Game
{
    internal static class Players
    {
        public static readonly Dictionary<uint, ReferenceHub> Hubs = new Dictionary<uint, ReferenceHub>();
        public static ReferenceHub Host;
        /// <summary>The item with a number, whoever has it.</summary>
        /// <summary>Items that just went away. Like in the engine they are there until the frame ends: events speak of what was used up.</summary>
        private static readonly Dictionary<ushort, ItemBase> lately = new Dictionary<ushort, ItemBase>();
        public static ItemBase Lately(ushort serial) => lately.TryGetValue(serial, out var item) && item != null ? item : null;
        public static ItemBase Item(ushort serial)
        {
            foreach (var hub in Hubs.Values) if (hub != null && hub.inventory.UserInventory.Items.TryGetValue(serial, out var item)) return item;
            return null;
        }

        public static void Joined(NetworkIdentity identity, bool host, int id, bool dummy, string address, string end)
        {
            var hub = identity.GetComponent<ReferenceHub>();
            Hubs[identity.netId] = hub;
            foreach (var other in Hubs.Values) if (other != null && !ReferenceEquals(other, hub) && other.roleManager._anySet) other.roleManager.PreviouslySentRole[identity.netId] = other.roleManager._curRole.RoleTypeId;
            var connection = host ? new LocalConnectionToClient() : dummy ? new DummyNetworkConnection() : Early.Take(id) ?? new NetworkConnectionToClient(id) { IpOverride = address };
            connection.identity = identity;
            connection.isReady = connection.isAuthenticated = true;
            connection.owned.Add(identity);
            identity._connectionToClient = connection;
            identity.isLocalPlayer = host;
            hub.networkIdentity = identity;
            if (host)
            {
                Host = hub;
                NetworkServer.localConnection = (LocalConnectionToClient)connection;
                identity.connectionToServer = new LocalConnectionToServer();
            }
            else if (!dummy) { Net.Everyone[id] = connection; NetworkServer.connections[id] = connection; Peers.Add(id, end); }

            var part = World.Of<Part>(hub);
            part.Body.Place.Live = new Linked(identity.netId);
            Eyes.Give(hub, identity.netId);
            // What the components find out when they start.
            hub.characterClassManager._hub = hub;
            hub.nicknameSync._hub = hub;
            hub.nicknameSync._replacement = "";
            hub.serverRoles._hub = hub;
            hub.searchCoordinator.Hub = hub;
            hub.searchCoordinator.SessionPipe = new InventorySystem.Searching.SearchSessionPipe(hub.searchCoordinator, null);
            hub.interCoordinator._hub = hub;
            hub.queryProcessor._hub = hub;
            foreach (var effect in hub.GetComponentsInChildren<CustomPlayerEffects.StatusEffectBase>(true))
            {
                effect.Hub = hub;
                foreach (var below in effect.GetComponentsInChildren<CustomPlayerEffects.SubEffectBase>(true)) below.MainEffect = effect;
            }
            hub.queryProcessor._ipAddress = host ? "" : address;
            hub.queryProcessor._sender = new PlayerCommandSender(hub);
            hub.authManager._targetInstanceMode = host ? ClientInstanceMode.DedicatedServer : dummy ? ClientInstanceMode.Dummy : ClientInstanceMode.Unverified;
            if (host) hub.authManager._privUserId = "ID_Dedicated";
        }
        /// <summary>Which SCPs somebody wants to be.</summary>
        public static void Wishes(ref Patina.Reader r, Queue<Action> todo)
        {
            var id = r.UInt();
            ScpSpawnPreferences.SpawnPreferences? wishes = null;
            if (r.Bool())
            {
                var none = r.Bool();
                var each = new Dictionary<RoleTypeId, int>();
                for (var count = r.UInt(); count > 0; count--) { var role = (RoleTypeId)(sbyte)r.Byte(); each[role] = (sbyte)r.Byte(); }
                wishes = new ScpSpawnPreferences.SpawnPreferences { OptOutOfScp = none, Preferences = each, _count = (byte)each.Count };
            }
            todo.Enqueue(() =>
            {
                if (!Hubs.TryGetValue(id, out var hub) || hub == null || hub.connectionToClient == null) return;
                if (wishes is ScpSpawnPreferences.SpawnPreferences now) ScpSpawnPreferences.Preferences[hub.connectionToClient.connectionId] = now;
                else ScpSpawnPreferences.Preferences.Remove(hub.connectionToClient.connectionId);
            });
        }
        /// <summary>What somebody is picking up.</summary>
        public static void Searching(ref Patina.Reader r, Queue<Action> todo)
        {
            var id = r.UInt(); var on = r.Bool(); byte request = 0; uint target = 0; double from = 0, to = 0;
            if (on) { request = r.Byte(); target = r.UInt(); from = r.Double(); to = r.Double(); }
            todo.Enqueue(() =>
            {
                if (!Hubs.TryGetValue(id, out var hub) || hub == null) return;
                var pipe = hub.searchCoordinator.SessionPipe;
                pipe.Status = on ? InventorySystem.Searching.SearchSessionPipe.Activity.Promised : InventorySystem.Searching.SearchSessionPipe.Activity.Idle;
                pipe._session = on ? new InventorySystem.Searching.SearchSession(from, to, (Copies.Find(target) as NetworkIdentity)?.GetComponent<InventorySystem.Searching.ISearchable>()) : default;
                pipe._request = on ? new InventorySystem.Searching.SearchRequest { Id = request, _body = pipe._session } : default;
            });
        }
        /// <summary>What the central servers signed for somebody. The server checked it.</summary>
        public static void Identity(ref Patina.Reader r)
        {
            var id = r.UInt(); var token = r.Text(); var signature = r.Text();
            var badge = r.Bool() ? new SignedToken(r.Text(), r.Text()) : null;
            var key = r.Text();
            if (!Hubs.TryGetValue(id, out var hub)) return;
            var signed = new SignedToken(token, signature);
            var response = new AuthenticationResponse { SignedAuthToken = signed, SignedBadgeToken = badge };
            try
            {
                response.PublicKeyHash = NorthwoodLib.StringUtils.Base64Encode(Cryptography.Sha.HashToString(Cryptography.Sha.Sha256(key)));
                response.AuthToken = JsonSerialize.FromJson<AuthenticationToken>(NorthwoodLib.StringUtils.Base64Decode(token));
                if (badge != null) response.BadgeToken = JsonSerialize.FromJson<BadgeToken>(NorthwoodLib.StringUtils.Base64Decode(badge.token));
            }
            catch (Exception e) { Copies.Once("token", "The token of a player could not be read for plugins: " + e); }
            hub.authManager.AuthenticationResponse = response;
        }
        /// <summary>Whom spectators look at.</summary>
        private static readonly Dictionary<uint, uint> watched = new Dictionary<uint, uint>();
        private static void Watch(ReferenceHub hub)
        {
            if (hub.roleManager._curRole is PlayerRoles.Spectating.SpectatorRole role)
#if V14
                role.SyncedSpectatedNetId
#else
                role._syncedSpectatorId
#endif
                    = watched.TryGetValue(hub.netId, out var target) ? target : 0;
        }
        private static readonly Dictionary<uint, ulong> allowed = new Dictionary<uint, ulong>();
        /// <summary>Plugins give rights to a player by writing into his roles. Nothing else happens then in the game, either.</summary>
        public static void Allow()
        {
            foreach (var pair in Hubs)
            {
                if (pair.Value == null || !allowed.TryGetValue(pair.Key, out var last)) continue;
                var now = pair.Value.serverRoles.Permissions;
                if (now == last) continue;
                allowed[pair.Key] = now;
                Acts.Act.Do(Acts.Act.Permissions, w => { w.UInt(pair.Key); w.ULong(now); });
            }
        }
        /// <summary>Who somebody is.</summary>
        public static void Known(ref Patina.Reader r, Queue<Action> todo)
        {
            var id = r.UInt(); var user = r.Bool() ? r.Text() : null; var muted = r.Bool(); var intercom = r.Bool(); var untracked = r.Bool(); var staff = r.Bool();
            var group = r.Bool() ? r.Text() : null; var permissions = r.ULong(); r.Byte();
            var cuffed = r.Bool() ? r.UInt() : (uint?)null;
            var target = r.Bool() ? r.UInt() : 0; var everywhere = r.Bool();
            var badge = r.Bool(); var global = badge && r.Bool(); var hidden = badge ? r.Text() : null;
            if (!Hubs.TryGetValue(id, out var hub)) return;
            watched[id] = target;
            todo.Enqueue(() =>
            {
                if (hub == null) return;
                Watch(hub);
                if (!PlayerRoles.Voice.Intercom._singletonSet) return;
                var all = PlayerRoles.Voice.Intercom._singleton._adminOverrides;
                if (everywhere) all.Add(hub); else all.Remove(hub);
            });
            InventorySystem.Disarming.DisarmedPlayers.Entries.RemoveAll(e => e.DisarmedPlayer == id);
            if (cuffed is uint by) InventorySystem.Disarming.DisarmedPlayers.Entries.Add(new InventorySystem.Disarming.DisarmedPlayers.DisarmedEntry(id, by));
            var roles = hub.serverRoles;
            roles._group = Groups.Named(group);
            roles.Permissions = permissions;
            allowed[id] = permissions;
            (roles.GlobalHidden, roles.HiddenBadge) = (global, hidden);
            roles.RemoteAdmin = ServerStatic.PermissionsHandler?.IsRaPermitted(permissions) ?? false;
            roles.AdminChatPerms = PermissionsHandler.IsPermitted(permissions, (ulong)PlayerPermissions.AdminChat);
            hub.queryProcessor.GameplayData = PermissionsHandler.IsPermitted(permissions, (ulong)PlayerPermissions.GameplayData);
            var auth = hub.authManager;
            auth._privUserId = user;
            auth.DoNotTrack = untracked;
            if (auth._targetInstanceMode != ClientInstanceMode.Unverified || user == null) return;
            // Plugins hear of it and can have patched it, so it has to wait until everything else is up to date.
            todo.Enqueue(() => { if (hub != null && auth._targetInstanceMode == ClientInstanceMode.Unverified) auth.InstanceMode = ClientInstanceMode.ReadyClient; });
            Copies.Then(() =>
            {
                // What the game sends everybody who joined, if plugins made some.
                if (hub == null || UserSettings.ServerSpecific.ServerSpecificSettingsSync.DefinedSettings is not { Length: > 0 }) return;
                if (UserSettings.ServerSpecific.ServerSpecificSettingsSync.SendOnJoinFilter?.Invoke(hub) != false) UserSettings.ServerSpecific.ServerSpecificSettingsSync.SendToPlayer(hub);
            });
        }

        public static void Role(ref Patina.Reader r, Queue<Action> todo)
        {
            var id = r.UInt(); var role = (RoleTypeId)(sbyte)r.Byte(); var life = r.UInt(); var reason = (RoleChangeReason)r.Byte(); var flags = Flags(r.Byte()); var unit = r.Byte();
            // What a client reads about the new role is in its own fields.
            r.Bytes();
            todo.Enqueue(() =>
            {
                if (!Hubs.TryGetValue(id, out var hub) || hub == null) return;
                (units, unitWaits) = ((hub, unit), true);
                SetRole(hub, role, (int)life, reason, flags);
                Unit(hub);
                units = default;
            });
        }
        /// <summary>All of them have a number of their own in the game.</summary>
        public static RoleSpawnFlags Flags(byte flags) => (flags & 7) == 7 ? RoleSpawnFlags.All : (RoleSpawnFlags)flags;
        /// <summary>The roles that players are about to get, with what they had before.</summary>
        private static readonly Dictionary<ReferenceHub, (PlayerRoleBase Old, PlayerRoleBase New)> coming = new Dictionary<ReferenceHub, (PlayerRoleBase, PlayerRoleBase)>(ReferenceComparer.Instance);
        private static int comings;
        /// <summary>When the game asks where a role begins, the player has it already. On the server that comes right after.</summary>
        public static PlayerRoleBase Coming(ReferenceHub hub, RoleTypeId role, RoleChangeReason reason, RoleSpawnFlags flags)
        {
            using (Handlers.Hush())
            {
                if (coming.TryGetValue(hub, out var before)) { Models.Gone(before.New); Object.Destroy(before.New.gameObject); }
                else before.Old = hub.roleManager._anySet ? hub.roleManager._curRole : null;
                if (Begin(hub, before.Old, role, --comings, reason, flags) is PlayerRoleBase made) coming[hub] = (before.Old, made);
            }
            return hub.roleManager.CurrentRole;
        }
        private static void SetRole(ReferenceHub hub, RoleTypeId role, int life, RoleChangeReason reason, RoleSpawnFlags flags)
        {
            var manager = hub.roleManager;
            var old = manager._anySet ? manager._curRole : null;
            PlayerRoleBase made = null;
            if (coming.TryGetValue(hub, out var early))
            {
                coming.Remove(hub);
                old = early.Old;
                made = early.New;
                if (made == null || made.RoleTypeId != role)
                {
                    if (made != null) { Models.Gone(made); Object.Destroy(made.gameObject); }
                    made = null;
                }
                else (made.UniqueLifeIdentifier, made._spawnReason, made._spawnFlags) = (life, reason, flags);
            }
            else if (old != null && old.UniqueLifeIdentifier == life && old.RoleTypeId == role) return;
            made ??= Begin(hub, old, role, life, reason, flags);
            if (old == null || made == null) return;
            if (PlayerRoleManager.OnRoleChanged != null) Handlers.Tell(PlayerRoleManager.OnRoleChanged, hub, old, made);
            Object.Destroy(old.gameObject);
        }
        // Who belongs to which unit. Patches of the start of a role look at that and change it.
        private static (ReferenceHub Hub, byte Unit) units;
        private static bool unitWaits;
        private static void Unit(ReferenceHub hub)
        {
            if (!unitWaits || !ReferenceEquals(units.Hub, hub) || !(hub.roleManager.CurrentRole is HumanRole human)) return;
            unitWaits = false;
            using (Handlers.Hush()) human.UnitNameId = units.Unit;
        }
        private static readonly Patched.Point begins = new Patched.Point(typeof(PlayerRoleManager), nameof(PlayerRoleManager.InitializeNewRole));
        private static Func<PlayerRoleBase> begin;
        private static PlayerRoleBase begun;
        /// <summary>The game's own method for this, which plugins can patch. False if it is not about a role the server gave.</summary>
        public static bool Begins()
        {
            if (begin == null) return false;
            var what = begin;
            begin = null;
            begun = what();
            return true;
        }
        private static PlayerRoleBase Begin(ReferenceHub hub, PlayerRoleBase old, RoleTypeId role, int life, RoleChangeReason reason, RoleSpawnFlags flags)
        {
            if (!begins.Is) return Start(hub, old, role, life, reason, flags);
            (begin, begun) = (() => Start(hub, old, role, life, reason, flags), null);
            try { using (Handlers.Plugin()) hub.roleManager.InitializeNewRole(role, reason, flags, null); }
            catch (Exception e) { Log.Write(Log.Error, "A patch of what the game does when a role begins failed: " + e); }
            // The player has the role, whatever a patch says.
            if (begin != null) Begins();
            return begun;
        }
        private static PlayerRoleBase Start(ReferenceHub hub, PlayerRoleBase old, RoleTypeId role, int life, RoleChangeReason reason, RoleSpawnFlags flags)
        {
            var manager = hub.roleManager;
            if (!PlayerRoleLoader.TryGetRoleTemplate<PlayerRoleBase>(role, out var template) && !PlayerRoleLoader.TryGetRoleTemplate(RoleTypeId.None, out template)) return null;
            manager._hub = hub;
            manager._hubSet = true;
            var made = Object.Instantiate(template.gameObject, manager.transform).GetComponent<PlayerRoleBase>();
            made.name = template.name;
            made.transform.localPosition = Vector3.zero;
            made.transform.localRotation = Quaternion.identity;
            if (old != null)
            {
                if (old.OnRoleDisabled != null) Handlers.Tell(old.OnRoleDisabled, role);
                old.Pooled = true;
                Models.Gone(old);
                if (old is PlayerRoles.PlayableScps.Scp079.Scp079Role computer) PlayerRoles.PlayableScps.Scp079.Scp079Role.ActiveInstances.Remove(computer);
            }
            Map.List(made);
#if !V14
            if (old != null && hub.netId != 0) manager.PreviousRoleFootprint = new Footprinting.Footprint(hub);
#endif
            made.Pooled = false;
            made._lastOwner = hub;
            made._spawnReason = reason;
            made._spawnFlags = flags;
            made._activeTime.Restart();
            made.UniqueLifeIdentifier = life;
            manager.CurrentRole = made;
            Unit(hub);
            Told(hub, role);
            Roles.Prepare(made, hub);
            // Some of them have a most that is only set here.
            foreach (var stat in hub.playerStats.StatModules) stat.ClassChanged();
            Watch(hub);
            Acts.Shared.Fresh(Acts.Shared.Shield, hub.netId);
            return made;
        }

        /// <summary>What role the players were told somebody has. Those who look around for themselves keep that list on their own.</summary>
        private static void Told(ReferenceHub hub, RoleTypeId role)
        {
            var told = hub.roleManager.PreviouslySentRole;
            told[hub.netId] = role;
            if (Patched.Is(typeof(PlayerRoles.FirstPersonControl.NetworkMessages.FpcServerPositionDistributor), nameof(PlayerRoles.FirstPersonControl.NetworkMessages.FpcServerPositionDistributor.WriteAll))) return;
            foreach (var id in Hubs.Keys) told[id] = role;
        }
        /// <summary>Items plugins gave during an event. The server gives them when the event is over.</summary>
        private static readonly HashSet<ushort> expected = new HashSet<ushort>();
        public static ItemBase Expect(ReferenceHub hub, ushort serial, ItemType kind, ItemAddReason reason)
        {
            if (Copies.Calm || hub == null) return null;
            expected.Add(serial);
            using (Handlers.Hush()) return Add(hub, serial, kind, reason);
        }
        /// <summary>Ammo plugins changed during an event. The server has it when the event is over.</summary>
        private static readonly Dictionary<(InventorySystem.Inventory, ItemType), ushort> promised = new Dictionary<(InventorySystem.Inventory, ItemType), ushort>();
        /// <summary>What the server said last about the ammo of a player.</summary>
        private static readonly Dictionary<InventorySystem.Inventory, (ItemType Kind, ushort Count)[]> said = new Dictionary<InventorySystem.Inventory, (ItemType, ushort)[]>();
        /// <summary>Plugins can write into the ammo of a player, and ask the game to send it.</summary>
        public static void Ammo()
        {
            foreach (var inventory in handed) if (inventory != null) Written(inventory);
            handed.Clear();
            foreach (var hub in Hubs.Values) if (hub != null && hub.inventory.SendAmmoNextFrame) Ammo(hub.inventory);
        }
        private static readonly HashSet<InventorySystem.Inventory> handed = new HashSet<InventorySystem.Inventory>();
        /// <summary>A plugin looks at the ammo of somebody and may write into it.</summary>
        public static void Handed(InventorySystem.Inventory inventory)
        {
            if (!Handlers.Quiet) handed.Add(inventory);
        }
        private static void Ammo(InventorySystem.Inventory inventory)
        {
            inventory.SendAmmoNextFrame = false;
            var now = inventory.UserInventory.ReserveAmmo;
            foreach (var pair in InventorySystem.InventoryItemLoader.AvailableItems)
            {
                if (pair.Value.Category != ItemCategory.Ammo) continue;
                now.TryGetValue(pair.Key, out var count);
                if (GetAmmo(inventory, pair.Key) != count) SetAmmo(inventory, pair.Key, count);
            }
        }
        /// <summary>Some write into it without asking for anything. The game counts that at once, so the server has to know soon.</summary>
        public static void Written()
        {
            foreach (var hub in Hubs.Values) if (hub != null) Written(hub.inventory);
        }
        private static void Written(InventorySystem.Inventory inventory)
        {
            if (!said.TryGetValue(inventory, out var last)) return;
            var now = inventory.UserInventory.ReserveAmmo;
            var same = now.Count == last.Length;
            for (var i = 0; same && i < last.Length; i++) same = now.TryGetValue(last[i].Kind, out var count) && count == last[i].Count;
            if (!same) Ammo(inventory);
        }
        public static ushort GetAmmo(InventorySystem.Inventory inventory, ItemType kind)
        {
            if (inventory.SendAmmoNextFrame) Ammo(inventory);
            if (promised.Count > 0 && promised.TryGetValue((inventory, kind), out var count)) return count;
            return (ushort)(Events.Of.To(inventory._hub)?.GetAmmo((Patina.ItemType)(int)kind) ?? 0);
        }
        public static void SetAmmo(InventorySystem.Inventory inventory, ItemType kind, int amount)
        {
            if (inventory.SendAmmoNextFrame) Ammo(inventory);
            if (!(Events.Of.To(inventory._hub) is Patina.Player player)) return;
            var count = (ushort)Mathf.Clamp(amount, 0, ushort.MaxValue);
            player.SetAmmo((Patina.ItemType)(int)kind, count);
            inventory.UserInventory.ReserveAmmo[kind] = count;
            if (!Copies.Calm) { promised[(inventory, kind)] = count; Promising = true; }
        }
        /// <summary>How often everything plugins asked for has happened.</summary>
        public static int Settles;
        /// <summary>Something was said to be so before the server had done it. This is over once it has.</summary>
        public static bool Promising;
        public static void Kept()
        {
            if (Patina.Wire.Ask(Native.Op.Pending, Patina.Wire.Args()).Bool()) return;
            Promising = false;
            Settles++;
            promised.Clear();
            Acts.Stats.Soon.Clear();
            Acts.Values.Soon.Clear();
        }
        /// <summary>Whatever plugins asked for has happened by now.</summary>
        public static void Settled()
        {
            expected.Clear();
            if (Promising) Kept();
            if (lately.Count == 0) return;
            foreach (var serial in new List<ushort>(lately.Keys)) if (lately[serial] == null) lately.Remove(serial);
        }
        private static ItemBase Add(ReferenceHub hub, ushort serial, ItemType kind, ItemAddReason reason)
        {
            if (!InventorySystem.InventoryItemLoader.AvailableItems.TryGetValue(kind, out var template)) return null;
            var item = Object.Instantiate(template, hub.transform);
            item.name = template.name;
            item.transform.localPosition = Vector3.zero;
            item.transform.localRotation = Quaternion.identity;
            item.Owner = hub;
            item.ItemSerial = serial;
            item.ServerAddReason = reason;
            Prepare(item);
            if (item is InventorySystem.Items.ThrowableProjectiles.ThrowableItem) Roles.Connect(item, hub);
            Map.List(item);
            hub.inventory.UserInventory.Items[serial] = item;
            World.StartNow(World.Of<Body>(item.gameObject));
            if (InventorySystem.InventoryExtensions.OnItemAdded != null) Handlers.Tell(InventorySystem.InventoryExtensions.OnItemAdded, hub, item, Lying(serial));
            return item;
        }
        /// <summary>The pickup an item was until now, or became.</summary>
        private static InventorySystem.Items.Pickups.ItemPickupBase Lying(ushort serial) => LabApi.Features.Wrappers.Pickup.Get(serial)?.Base;
        /// <summary>Tells the parts of an item where they belong. What they would do on their own happens on the server.</summary>
        public static void Prepare(ItemBase item, bool template = false)
        {
            if (item is InventorySystem.Items.Jailbird.JailbirdItem blade) blade._deterioration?.Setup(blade);
            if (!(item is InventorySystem.Items.Autosync.ModularAutosyncItem modular)) return;
            modular.IsServer = !template;
            modular.InstantiationStatus = template ? InventorySystem.Items.Autosync.AutosyncInstantiationStatus.Template : InventorySystem.Items.Autosync.AutosyncInstantiationStatus.InventoryInstance;
            var parts = modular.AllSubcomponents ?? new InventorySystem.Items.Autosync.SubcomponentBase[0];
            byte attachments = 0;
            for (var i = 0; i < parts.Length; i++)
            {
                if (parts[i] == null) continue;
                parts[i].Item = modular;
                parts[i].SyncId = (byte)i;
                parts[i].Initialized = true;
                if (parts[i] is InventorySystem.Items.Firearms.FirearmSubcomponentBase part) part.Firearm = modular as InventorySystem.Items.Firearms.Firearm;
                if (parts[i] is InventorySystem.Items.MicroHID.Modules.MicroHidModuleBase module) module.MicroHid = modular as InventorySystem.Items.MicroHID.MicroHIDItem;
                if (parts[i] is InventorySystem.Items.Firearms.Attachments.Components.Attachment attachment) attachment.Index = attachments++;
            }
            modular._modifiersCombiner = new InventorySystem.Items.Autosync.AutosyncModifiersCombiner(modular);
            if (modular is InventorySystem.Items.Firearms.Firearm firearm)
            {
                Connect(firearm);
                // A template has what everybody starts with.
                if (!template) Attach(firearm);
                else Enable(firearm, InventorySystem.Items.Firearms.Attachments.AttachmentsUtils.ValidateAttachmentsCode(firearm, 0));
            }
            if (!(modular is InventorySystem.Items.MicroHID.MicroHIDItem micro)) return;
            micro.CycleController = InventorySystem.Items.MicroHID.Modules.CycleSyncModule.GetCycleController(micro.ItemSerial);
            foreach (var part in parts)
                switch (part)
                {
                    case InventorySystem.Items.MicroHID.Modules.EnergyManagerModule energy: micro.EnergyManager = energy; break;
                    case InventorySystem.Items.MicroHID.Modules.BacktrackerModule backtracker: micro.Backtracker = backtracker; break;
                    case InventorySystem.Items.MicroHID.Modules.InputSyncModule input: micro.InputSync = input; break;
                    case InventorySystem.Items.MicroHID.Modules.BrokenSyncModule broken: micro.BrokenSync = broken; break;
                }
        }
        private static readonly Dictionary<Type, System.Reflection.FieldInfo[]> links = new Dictionary<Type, System.Reflection.FieldInfo[]>();
        /// <summary>The parts of a weapon keep the other parts they need, which they look for when the game makes the weapon. What else they do then happens on the
        /// server or is for clients.</summary>
        private static void Connect(InventorySystem.Items.Firearms.Firearm firearm)
        {
            var modules = firearm.Modules;
            foreach (var one in modules)
            {
                if (!(one is InventorySystem.Items.Firearms.Modules.AttachmentDependentHitreg several)) continue;
                if (several._primaryHitreg != null) several._primaryHitreg.MarkAsSubmodule();
                foreach (var other in several._overrideHitregs) if (other._module != null) other.Init();
            }
            Connect(firearm, modules);
            foreach (var one in modules) if (one != null) Connect(one, modules);
        }
        private static void Connect(object part, InventorySystem.Items.Firearms.Modules.ModuleBase[] modules)
        {
            var type = part.GetType();
            if (!links.TryGetValue(type, out var fields))
            {
                var found = new List<System.Reflection.FieldInfo>();
                for (var level = type; level != null && level != typeof(UnityEngine.MonoBehaviour); level = level.BaseType)
                    foreach (var field in level.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                        if (typeof(InventorySystem.Items.Firearms.Modules.ModuleBase).IsAssignableFrom(field.FieldType) || field.FieldType.IsInterface && field.FieldType.Namespace == typeof(InventorySystem.Items.Firearms.Modules.ModuleBase).Namespace) found.Add(field);
                links[type] = fields = found.ToArray();
            }
            foreach (var field in fields)
            {
                if (field.GetValue(part) is Object there && there != null) continue;
                foreach (var one in modules) if (one != null && !one.IsSubmodule && !ReferenceEquals(one, part) && field.FieldType.IsInstanceOfType(one)) { field.SetValue(part, one); break; }
            }
        }
        private static readonly Dictionary<ushort, uint> codes = new Dictionary<ushort, uint>();
        /// <summary>Gives a weapon the attachments it has on the server.</summary>
        public static void Attach(InventorySystem.Items.Firearms.Firearm firearm)
        {
            var code = (uint)Acts.Values.Get(firearm.ItemSerial, Acts.Values.Code);
            if (codes.TryGetValue(firearm.ItemSerial, out var had) && had == code && firearm._attachments != null) return;
            codes[firearm.ItemSerial] = code;
            Enable(firearm, code);
        }
        private static void Enable(InventorySystem.Items.Firearms.Firearm firearm, uint code)
        {
            var all = firearm.Attachments;
            for (var i = 0; i < all.Length; i++) if (all[i] != null) all[i].IsEnabled = (code & 1u << i) != 0;
        }

        public static void Items(ref Patina.Reader r, Queue<Action> todo)
        {
            var id = r.UInt();
            var items = new (ushort Serial, ItemType Kind, ItemAddReason Reason)[r.UInt()];
            for (var i = 0; i < items.Length; i++) items[i] = ((ushort)r.UInt(), (ItemType)(sbyte)r.Byte(), (ItemAddReason)r.Byte());
            var ammo = new (ItemType Kind, ushort Count)[r.UInt()];
            for (var i = 0; i < ammo.Length; i++) ammo[i] = ((ItemType)(sbyte)r.Byte(), (ushort)r.UInt());
            todo.Enqueue(() =>
            {
                if (!Hubs.TryGetValue(id, out var hub) || hub == null) return;
                SetItems(hub, items);
                if (hub.inventory.SendAmmoNextFrame || handed.Contains(hub.inventory)) return;
                var own = hub.inventory.UserInventory.ReserveAmmo;
                own.Clear();
                foreach (var (kind, count) in ammo) own[kind] = count;
                var other = !said.TryGetValue(hub.inventory, out var last) || !last.SequenceEqual(ammo);
                said[hub.inventory] = ammo;
                foreach (var pair in promised) if (pair.Key.Item1 == hub.inventory) own[pair.Key.Item2] = pair.Value;
                if (other && InventorySystem.Inventory.OnAmmoModified != null) Handlers.Tell(InventorySystem.Inventory.OnAmmoModified, hub);
            });
        }
        private static void SetItems(ReferenceHub hub, (ushort Serial, ItemType Kind, ItemAddReason Reason)[] items)
        {
            var inventory = hub.inventory;
            var own = inventory.UserInventory.Items;
            foreach (var serial in new List<ushort>(own.Keys))
            {
                if (expected.Contains(serial) || Array.Exists(items, i => i.Serial == serial && own[serial] != null && own[serial].ItemTypeId == i.Kind)) continue;
                var gone = own[serial];
                own.Remove(serial);
                if (inventory._curInstance == gone) inventory._curInstance = null;
                if (InventorySystem.InventoryExtensions.OnItemRemoved != null) Handlers.Tell(InventorySystem.InventoryExtensions.OnItemRemoved, hub, gone, Lying(serial));
                if (gone == null) continue;
                lately[serial] = gone;
                Object.Destroy(gone.gameObject);
            }
            foreach (var (serial, kind, reason) in items)
            {
                if (own.TryGetValue(serial, out var there)) { if (there is InventorySystem.Items.Firearms.Firearm firearm) Attach(firearm); continue; }
                Add(hub, serial, kind, reason);
            }
            Hold(inventory);
            if (InventorySystem.Inventory.OnItemsModified != null) Handlers.Tell(InventorySystem.Inventory.OnItemsModified, hub);
        }
        /// <summary>The item in the hands of a player is the one its number says.</summary>
        public static void Hold(InventorySystem.Inventory inventory)
        {
            inventory.UserInventory.Items.TryGetValue(inventory.CurItem.SerialNumber, out var held);
            var old = inventory._curInstance;
            if (ReferenceEquals(old, held)) return;
            if (old != null) old.IsEquipped = false;
            inventory._curInstance = held;
            if (held != null) held.IsEquipped = true;
            inventory._lastEquipSw.Restart();
            if (InventorySystem.Inventory.OnCurrentItemChanged != null) Handlers.Tell(InventorySystem.Inventory.OnCurrentItemChanged, inventory._hub, inventory._prevCurItem, inventory.CurItem);
            inventory._prevCurItem = inventory.CurItem;
        }

        public static void Leaving(uint id, NetworkIdentity identity)
        {
            if (Hubs.TryGetValue(id, out var hub) && hub != null && ReferenceHub.OnBeforePlayerDestroyed != null) Handlers.Tell(ReferenceHub.OnBeforePlayerDestroyed, hub);
        }
        public static void Left(uint id)
        {
            if (!Hubs.TryGetValue(id, out var hub)) return;
            Hubs.Remove(id);
            if (hub.roleManager._anySet) Models.Gone(hub.roleManager._curRole);
            coming.Remove(hub);
            if (!ReferenceEquals(hub.inventory, null)) said.Remove(hub.inventory);
            InventorySystem.Items.Firearms.Attachments.AttachmentsServerHandler.PlayerPreferences.Remove(hub);
            allowed.Remove(id);
            watched.Remove(id);
            InventorySystem.Disarming.DisarmedPlayers.Entries.RemoveAll(e => e.DisarmedPlayer == id);
            if (ReferenceEquals(Host, hub)) Host = null;
            foreach (var pair in new List<KeyValuePair<int, NetworkConnectionToClient>>(Net.Everyone))
                if (pair.Value.identity is NetworkIdentity i && (i.netId == id || i == null)) { Net.Everyone.Remove(pair.Key); NetworkServer.connections.Remove(pair.Key); Peers.Remove(pair.Key); }
        }
    }

    /// <summary>What the game's network library would know of the players, which is where plugins look for the delay.</summary>
    internal static class Peers
    {
        /// <summary>With the address the server sends to, which can be that of a proxy.</summary>
        public static void Add(int id, string end)
        {
            var place = Events.Joining.EndPoint(end);
            // Somebody a plugin let wait has one already.
            if (LiteNetLib4MirrorServer.Peers.TryGetValue(id, out var known) && place.Equals(known.EndPoint)) return;
            var peer = World.New<LiteNetLib.NetPeer>();
            (peer.Id, peer.Address, peer.Port, peer.EndPoint) = (id, place.Address, place.Port, place);
            peer.Statistics = new LiteNetLib.NetStatistics();
            peer._pingTimer = new System.Diagnostics.Stopwatch();
            peer._connectTime = DateTime.UtcNow.Ticks;
            peer._connectionState = LiteNetLib.ConnectionState.Connected;
            LiteNetLib4MirrorServer.Peers[id] = peer;
        }
        public static void Remove(int id) => LiteNetLib4MirrorServer.Peers.TryRemove(id, out _);
        private static double next;
        public static void Frame(double now)
        {
            if (now < next) return;
            next = now + 0.5;
            foreach (var pair in Net.Everyone)
                if (LiteNetLib4MirrorServer.Peers.TryGetValue(pair.Key, out var peer) && pair.Value.identity is NetworkIdentity identity && identity != null) peer._avgRtt = new Patina.Player(identity.netId).Ping * 2;
        }
    }

    [On(typeof(InventorySystem.Searching.SearchSessionPipe))]
    internal static class SearchPatches
    {
        /// <summary>A plugin stops somebody from picking something up.</summary>
        [Replace] static void Invalidate(InventorySystem.Searching.SearchSessionPipe self)
        {
            if (self.Status == InventorySystem.Searching.SearchSessionPipe.Activity.Idle) return;
            self.Status = InventorySystem.Searching.SearchSessionPipe.Activity.Idle;
            Acts.Act.Do(Acts.Act.StopSearch, w => w.UInt(self._owner.Hub.netId));
        }
    }

    [On(typeof(PlayerRoleManager))]
    internal static class RolePatches
    {
        [Before] static bool InitializeNewRole(PlayerRoleManager self, RoleTypeId targetId, RoleChangeReason reason, RoleSpawnFlags spawnFlags, NetworkReader data) => !Players.Begins();
        /// <summary>The game keeps used roles for later, the copies do not.</summary>
        [Replace] static PlayerRoleBase GetRoleBase(PlayerRoleManager self, RoleTypeId targetId)
        {
            if (!PlayerRoleLoader.TryGetRoleTemplate<PlayerRoleBase>(targetId, out var template) && !PlayerRoleLoader.TryGetRoleTemplate(RoleTypeId.None, out template)) throw new NotImplementedException("Role change failed. Default role is not correctly implemented.");
            var made = Object.Instantiate(template.gameObject).GetComponent<PlayerRoleBase>();
            made.name = template.name;
            // Whoever has no role yet gets one that does nothing, if somebody asks.
            (made._poolSpawnables, made._poolResetables) = (new GameObjectPools.IPoolSpawnable[0], new GameObjectPools.IPoolResettable[0]);
            return made;
        }
    }

    [On(typeof(InventorySystem.InventoryItemLoader))]
    internal static class ItemPatches
    {
        /// <summary>All kinds of items. They get ready for being looked at, not for being used.</summary>
        [Replace] static void ForceReload()
        {
            var all = new Dictionary<ItemType, ItemBase>();
            foreach (var found in FastResources.FastResourcesDatabase.GetAll<ItemBase>())
            {
                var item = found;
                if (item is IHolidayItem special && !special.IsAvailable || item.ItemTypeId == ItemType.None) continue;
                if (item.VariantsModule != null && item.VariantsModule.TryGetVariant(out var variant)) item = variant;
                Players.Prepare(item, true);
                all[item.ItemTypeId] = item;
            }
            InventorySystem.InventoryItemLoader._loadedItems = all;
            InventorySystem.InventoryItemLoader._loaded = true;
        }
    }
}
