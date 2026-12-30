// The messages of clients, for plugins that want to see them before anything is done about them.
//
// In the game a message goes from NetworkServer.handlers to a method of the game. A plugin gets in between in one of two ways: it puts a handler of
// its own into that list, or it patches a method the message comes through. Here the server reads the messages itself. So for each kind
// that a plugin waits for the server asks first: the message then goes its whole way through the game's code, up to the method that would do something about it.
// That one stops (the weaver sees to it) and has the server do it instead, at that very moment. Whatever comes after it, on the way back, finds everything done. If the message never
// gets that far, a plugin has kept it, and nothing happens.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using InventorySystem.Items.Autosync;
using Mirror;
using Mirror.RemoteCalls;
using PlayerRoles.Subroutines;
using VeloxSL.Bridge.Server;

// What does something about a message.
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|CentralAuth.PlayerAuthenticationManager", "ServerReceiveAuthenticationResponse")]
#if !V14
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|PlayerRoles.Voice.LandlinePhones.LandlineCallManager", "ServerReceiveRequestMessage")]
#endif
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|EncryptedChannelManager", "ServerReceivePackedMessage")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Disarming.DisarmingHandlers", "ServerProcessDisarmMessage")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Items.Firearms.Attachments.AttachmentsServerHandler", "ServerReceiveChangeRequest ServerReceivePreference")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Items.Radio.RadioMessages", "ServerCommandReceived")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Items.ThrowableProjectiles.ThrowableNetworkHandler", "ServerProcessRequest")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Items.ToggleableLights.FlashlightNetworkHandler", "ServerProcessMessage")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Items.Usables.Scp1344.Scp1344NetworkHandler", "ServerProcessStatusMessage")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Items.Usables.Scp330.Scp330NetworkHandler", "ServerSelectMessageReceived")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Items.Usables.UsableItemsController", "ServerReceivedStatus")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Searching.SearchSessionPipe", "ReceiveAbortion ReceiveRequest")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|PlayerRoles.FirstPersonControl.NetworkMessages.FpcNoclipToggleMessage", "ProcessMessage")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|PlayerRoles.FirstPersonControl.Thirdperson.Subcontrollers.EmotionSync", "TempServerProcessMessage")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp049.Zombies.ZombieConfirmationBox", "ServerReceiveMessage")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|PlayerRoles.RoleAssign.ScpSpawnPreferences", "OnMessageReceived")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|TeslaGateController", "ServerReceiveMessage")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|VoiceChat.Networking.VoiceTransceiver", "ServerReceiveMessage")]
// The abilities of roles, and items with their parts.
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|PlayerRoles.Subroutines.SubroutineBase", "*ServerProcessCmd")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Items.Autosync.SubcomponentBase", "*ServerProcessCmd")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Items.Autosync.AutosyncItem", "*ServerProcessCmd", "InventorySystem.Items.Autosync.ModularAutosyncItem")]
// The commands of the player object.
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|CheaterReport", "&UserCode_CmdReport__UInt32__String__Byte[]__Boolean")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|NicknameSync", "&UserCode_CmdSetNick__String")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|AspectRatioSync", "&UserCode_CmdSetAspectRatio__Single")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|ServerRoles", "&UserCode_CmdSetLocalTagPreferences__BadgePreferences__BadgeVisibilityPreferences__BadgeVisibilityPreferences__Boolean")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|Interactables.InteractionCoordinator", "&UserCode_CmdServerInteract__NetworkIdentity__Byte")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|CentralAuth.PlayerAuthenticationManager", "&UserCode_CmdHandlePasswordAuthentication__String__Byte[]__String")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Inventory", "&UserCode_CmdSelectItem__UInt16 &UserCode_CmdConfirmAcquisition__UInt16[] &UserCode_CmdDropItem__UInt16__Boolean &UserCode_CmdDropAmmo__Byte__UInt16")]
[assembly: VeloxSL.Bridge.Stop("Mirror|Mirror.NetworkTime", "OnServerPing OnServerPong")]

namespace VeloxSL.Bridge.Game
{
    internal static class Gate
    {
        /// <summary>Whether the server only asks what plugins say. Read by the methods above.</summary>
        public static bool Asking;
        private static Question now;

        /// <summary>One look of the plugins at something the server is about to do.</summary>
        private sealed class Question
        {
            public bool Reached;
            /// <summary>What a method that was reached gives back: the answer the server has itself.</summary>
            public object Answer;
            /// <summary>What to do as soon as it is reached. It gets what the methods were called with, if they tell.</summary>
            public Action<object> Then;
        }

        /// <summary>Calls methods of the game that plugins patched, without letting them do anything. Whether the plugins let it come so far. <paramref name="then"/> runs at that moment.</summary>
        public static bool Reaches(Action call, Action<object> then = null)
        {
            var (before, asking) = (now, Asking);
            var question = now = new Question { Then = then };
            Asking = true;
            try { call(); }
            finally { (now, Asking) = (before, asking); }
            return question.Reached;
        }
        /// <summary>The same for a method that answers something. What comes back is what the patches make of the server's <paramref name="own"/> answer.</summary>
        public static T Judge<T>(T own, Func<T> call)
        {
            var said = default(T);
            var (before, asking) = (now, Asking);
            now = new Question { Answer = own };
            Asking = true;
            try { said = call(); }
            finally { (now, Asking) = (before, asking); }
            return said;
        }
        /// <summary>What a method that stops gives back. The weaver puts this into them.</summary>
        public static T Given<T>() => now != null && now.Answer is T answer ? answer : default;
        public static void Stop() => Reach(null);
        public static void Stop<T>(T message) => Reach(message);
        public static void Stop(object[] arguments) => Reach(arguments);
        private static void Reach(object what)
        {
            var question = now;
            // What follows from it, and what plugins do after it, are no questions any more.
            Asking = false;
            if (question == null || question.Reached) return;
            question.Reached = true;
            if (question.Then == null) return;
            question.Then(what);
        }

        /// <summary>A kind of message.</summary>
        private sealed class Way
        {
            public Type Message;
            /// <summary>The handler, unless a plugin took its place.</summary>
            public NetworkMessageDelegate Own;
            /// <summary>The methods each of these messages comes through.</summary>
            public MethodBase[] Through;
            public bool Patched;
            /// <summary>Whether some of the messages come through other patched methods.</summary>
            public Func<bool> Some;
            /// <summary>Puts <see cref="Own"/> into the list.</summary>
            public Action Register;
        }
        private static readonly Dictionary<ushort, Way> ways = new Dictionary<ushort, Way>();

        /// <summary>What the messages were read from last, to pass on what is in there.</summary>
        private static NetworkReader from;
        private static int start;

        private static void Add<T>(Action<NetworkConnectionToClient, T> games, bool login = true, MethodBase[] through = null, Func<bool> some = null, Func<NetworkConnectionToClient, T, bool> goes = null) where T : struct, NetworkMessage
        {
            var way = new Way { Message = typeof(T), Through = through ?? new MethodBase[] { games.Method }, Some = some };
            var read = Reader<T>.read;
            if (read == null)
            {
                Copies.Once("read " + typeof(T).FullName, "Plugins cannot see the messages of the kind " + typeof(T).Name + ", because this version of the game reads them in another way.");
                return;
            }
            Reader<T>.read = reader =>
            {
                (from, start) = (reader, reader.Position);
                return read(reader);
            };
            void Handle(NetworkConnectionToClient conn, T message)
            {
                if (now == null || !Asking)
                {
                    // A plugin made this one up.
                    using (var writer = NetworkWriterPool.Get())
                    {
                        NetworkMessages.Pack(message, writer);
                        Go(false, conn, writer.ToArraySegment());
                    }
                    return;
                }
                if (now.Reached) return;
                var (reader, at) = (from, start);
                // Most plugins only want to see one thing. The rest does not need to go all the way.
                if (!way.Patched && (goes == null || !way.Some() || !goes(conn, message)))
                {
                    now.Reached = true;
                    Asking = false;
                    try { Go(true, conn, reader, at); }
                    finally { Asking = true; }
                    return;
                }
                now.Then = last =>
                {
                    // Plugins may have put something else into the message.
                    if (last is T changed && Writer<T>.write != null)
                    {
                        using (var writer = NetworkWriterPool.Get())
                        {
                            NetworkMessages.Pack(changed, writer);
                            var own = writer.ToArraySegment();
                            if (!Same(own, 2, reader, at)) { Go(true, conn, own); return; }
                        }
                    }
                    else if (last is object[] arguments && Command(reader, at, arguments) is byte[] other) { Go(true, conn, new ArraySegment<byte>(other)); return; }
                    Go(true, conn, reader, at);
                };
                try { games(conn, message); }
                catch (Exception e)
                {
                    Copies.Once("gate " + typeof(T).FullName, "A plugin could not look at a " + typeof(T).Name + " of a client, so the server took it as it was: " + e);
                    Stop();
                }
            }
            way.Register = () =>
            {
                NetworkServer.ReplaceHandler<T>(Handle, login);
                way.Own = NetworkServer.handlers[NetworkMessages.GetId<T>()];
            };
            way.Register();
            ways[NetworkMessages.GetId<T>()] = way;
        }
        private static bool Same(ArraySegment<byte> message, int skip, NetworkReader reader, int at)
        {
            var bytes = reader.buffer;
            if (bytes.Offset + at + message.Count - skip != bytes.Offset + reader.Position) return false;
            for (var i = skip; i < message.Count; i++) if (message.Array[message.Offset + i] != bytes.Array[bytes.Offset + at + i - skip]) return false;
            return true;
        }

        // ---- to the server ----------------------------------------------------------------------------------------------------------------

        private static byte[] passed = new byte[2048];
        private static unsafe void Go(bool asked, NetworkConnectionToClient conn, ArraySegment<byte> message)
        {
            if (!(conn.identity is NetworkIdentity player) || player.netId == 0) return;
            if (passed.Length < message.Count + 5) passed = new byte[message.Count * 2 + 5];
            passed[0] = (byte)(asked ? 1 : 0);
            for (var i = 0; i < 4; i++) passed[1 + i] = (byte)(player.netId >> 8 * i);
            Buffer.BlockCopy(message.Array, message.Offset, passed, 5, message.Count);
            Native.Ask(Native.Op.LetOn, passed, message.Count + 5);
            // Whoever comes after this sees what came of it.
            if (!calm.Contains(BitConverter.ToUInt16(message.Array, message.Offset))) Copies.Look();
        }
        /// <summary>Messages after which nothing is different that is not asked for anyway: movement, voices and clocks.</summary>
        private static readonly HashSet<ushort> calm = new HashSet<ushort>();
        private static void Go(bool asked, NetworkConnectionToClient conn, NetworkReader reader, int at)
        {
            // The id stands before it.
            if (at >= 2) { Go(asked, conn, new ArraySegment<byte>(reader.buffer.Array, reader.buffer.Offset + at - 2, reader.Position - at + 2)); return; }
            var all = new byte[reader.Position - at + 2];
            Buffer.BlockCopy(reader.buffer.Array, reader.buffer.Offset + at, all, 2, all.Length - 2);
            (all[0], all[1]) = ((byte)id, (byte)(id >> 8));
            Go(asked, conn, new ArraySegment<byte>(all));
        }

        private static ushort id;
        private static byte[] read = new byte[2048];
        private static readonly NetworkReader reader = new NetworkReader(new byte[0]);
        /// <summary>A message of a client, which plugins see first. <paramref name="look"/> is whether anything but such messages came since the last look.</summary>
        public static unsafe void Examine(uint player, byte* data, int length)
        {
            if (data[0] != 0) Copies.Look();
            var hub = Copies.Hub(player);
            if (hub == null || !(hub.connectionToClient is NetworkConnectionToClient conn)) return;
            const int head = 9;
            // While a plugin looks at a message, nothing else comes in from a client.
            if (read.Length < length - head) read = new byte[(length - head) * 2];
            System.Runtime.InteropServices.Marshal.Copy((IntPtr)(data + head), read, 0, length - head);
            conn.remoteTimeStamp = *(double*)(data + 1);
            reader.SetBuffer(new ArraySegment<byte>(read, 0, length - head));
            if (!NetworkMessages.UnpackId(reader, out id) || !NetworkServer.handlers.TryGetValue(id, out var handler)) return;
            var (before, asking) = (now, Asking);
            var question = now = new Question();
            Asking = true;
            var fine = false;
            try { handler(conn, reader, Channels.Reliable); }
            catch (Exception e)
            {
                fine = true;
                Copies.Once("handler " + id + e.GetType(), "The plugin that looks at messages of clients (" + (ways.TryGetValue(id, out var way) ? way.Message.Name : id.ToString()) + ") failed, so the server took it as it was: " + e);
            }
            finally { (now, Asking) = (before, asking); }
            if (question.Reached || fine) return;
            var w = new Patina.Writer();
            w.Byte(0);
            Native.Reply(w);
        }

        // ---- commands ---------------------------------------------------------------------------------------------------------------------

        private static HashSet<ushort> commands = new HashSet<ushort>();
        private static void ChooseCommands()
        {
            var names = new HashSet<string>(Patched.All.Select(m => m.Name).Where(n => n.StartsWith("UserCode_Cmd") || n.StartsWith("InvokeUserCode_Cmd")).Select(n => n.Substring(n.IndexOf("UserCode_"))));
            commands = new HashSet<ushort>();
            if (names.Count == 0) return;
            foreach (var pair in RemoteProcedureCalls.remoteCallDelegates)
                if (pair.Value.callType == RemoteCallType.Command && names.Contains(pair.Value.function.Method.Name.Substring("Invoke".Length))) commands.Add(pair.Key);
        }
        /// <summary>A command with what plugins put into it, or null if that is what it had.</summary>
        private static byte[] Command(NetworkReader reader, int at, object[] arguments)
        {
            var end = reader.Position;
            try
            {
                using (var writer = NetworkWriterPool.Get())
                {
                    foreach (var argument in arguments)
                    {
                        // Only an object can be nothing here.
                        var type = argument?.GetType() ?? typeof(NetworkIdentity);
                        if (argument is NetworkIdentity) type = typeof(NetworkIdentity);
                        var write = typeof(Writer<>).MakeGenericType(type).GetField("write").GetValue(null) as Delegate;
                        if (write == null) return null;
                        write.DynamicInvoke(writer, argument);
                    }
                    reader.Position = at;
                    var command = reader.Read<CommandMessage>();
                    if (writer.Position == command.payload.Count && writer.ToArraySegment().SequenceEqual(command.payload)) return null;
                    command.payload = writer.ToArraySegment();
                    using (var whole = NetworkWriterPool.Get())
                    {
                        NetworkMessages.Pack(command, whole);
                        return whole.ToArray();
                    }
                }
            }
            catch (Exception e)
            {
                Copies.Once("command", "What plugins changed about a command of a client could not be used: " + e);
                return null;
            }
            finally { reader.Position = end; }
        }

        // ---- what plugins wait for --------------------------------------------------------------------------------------------------------

        private static bool subroutines, items;
        private static MethodInfo Cmd(Type type) => Patched.Method(type, nameof(SubroutineBase.ServerProcessCmd));
        private static bool Goes(NetworkConnectionToClient conn, SubroutineMessage message) =>
            ReferenceHub.TryGetHub(conn, out var hub) && hub.roleManager.CurrentRole is ISubroutinedRole role && message._subroutineIndex > 0 && message._subroutineIndex <= role.SubroutineModule.AllSubroutines.Length &&
            Patched.Is(Cmd(role.SubroutineModule.AllSubroutines[message._subroutineIndex - 1].GetType()));
        private static bool Goes(NetworkConnectionToClient conn, AutosyncMessage message)
        {
            if (!ReferenceHub.TryGetHub(conn, out var hub) || !hub.inventory.UserInventory.Items.TryGetValue(message._serial, out var item)) return false;
            if (Patched.Is(Cmd(item.GetType()))) return true;
            return item is ModularAutosyncItem modular && message._bytesWritten > 0 && AutosyncMessage.Buffer[0] < modular.AllSubcomponents.Length && Patched.Is(Cmd(modular.AllSubcomponents[AutosyncMessage.Buffer[0]].GetType()));
        }

        /// <summary>Plugins patched something, or no longer do.</summary>
        public static void Choose()
        {
            foreach (var way in ways.Values) way.Patched = way.Through.Any(Patched.Is);
            subroutines = items = false;
            foreach (var method in Patched.All)
            {
                if (method.Name != nameof(SubroutineBase.ServerProcessCmd)) continue;
                if (typeof(SubroutineBase).IsAssignableFrom(method.DeclaringType)) subroutines = true; else items = true;
            }
            ChooseCommands();
        }
        /// <summary>Whether messages come through this method.</summary>
        public static bool Knows(MethodBase method) => method.Name == nameof(SubroutineBase.ServerProcessCmd) || method.Name == "ReceiveData" || method.Name.StartsWith("UserCode_Cmd") || method.Name.StartsWith("InvokeUserCode_Cmd") || ways.Values.Any(w => w.Through.Contains(method));
        private static List<ushort> told = new List<ushort>();
        private static readonly List<ushort> wanted = new List<ushort>();
        /// <summary>Tells the server which messages plugins want to see.</summary>
        public static void Look()
        {
            if (ways.Count == 0) return;
            wanted.Clear();
            var handlers = NetworkServer.handlers;
            foreach (var pair in ways)
                if (pair.Value.Patched || pair.Value.Some?.Invoke() == true || handlers.TryGetValue(pair.Key, out var handler) && !ReferenceEquals(handler, pair.Value.Own)) wanted.Add(pair.Key);
            // Messages only plugins know.
            if (handlers.Count > ways.Count) foreach (var other in handlers.Keys) if (!ways.ContainsKey(other) && !real.Contains(other)) wanted.Add(other);
            if (wanted.Count == told.Count && wanted.SequenceEqual(told)) return;
            told = new List<ushort>(wanted);
            var w = Patina.Wire.Args();
            w.UInt((uint)told.Count);
            foreach (var one in told) w.UInt(one);
            Patina.Wire.Ask(Native.Op.Examined, w);
        }
        /// <summary>These get to the game's own classes here, whatever happens. See <see cref="Host.Message"/>.</summary>
        private static readonly HashSet<ushort> real = new HashSet<ushort>();

        private static MethodInfo Of(Type type, string name) => type.GetMethod(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
        private static void Real<T>(Action<NetworkConnectionToClient, T> handler) where T : struct, NetworkMessage
        {
            real.Add(NetworkMessages.GetId<T>());
            NetworkServer.ReplaceHandler(handler, false);
        }
        /// <summary>All handlers of the game, in the way it registers them.</summary>
        public static void Begin()
        {
            calm.Add(NetworkMessages.GetId<PlayerRoles.FirstPersonControl.NetworkMessages.FpcFromClientMessage>());
            calm.Add(NetworkMessages.GetId<VoiceChat.Networking.VoiceMessage>());
            calm.Add(NetworkMessages.GetId<NetworkPingMessage>());
            calm.Add(NetworkMessages.GetId<NetworkPongMessage>());
            Real<UserSettings.ServerSpecific.SSSClientResponse>(UserSettings.ServerSpecific.ServerSpecificSettingsSync.ServerProcessClientResponseMsg);
            Real<UserSettings.ServerSpecific.SSSUserStatusReport>(UserSettings.ServerSpecific.ServerSpecificSettingsSync.ServerProcessClientStatusMsg);
            Real<PlayerRoles.Spectating.OverwatchSettingsController.OverwatchSettingsInfoMessage>(PlayerRoles.Spectating.OverwatchSettingsController.ProcessMessage);
            Real<PlayerRoles.Voice.VoiceChatReceivePrefs.GroupMuteFlagsMessage>(PlayerRoles.Voice.VoiceChatReceivePrefs.ProcessMessage);
            Real<VoiceChat.VoiceChatPrivacySettings.VcPrivacyMessage>((conn, message) =>
            {
                if (!ReferenceHub.TryGetHub(conn, out var hub)) return;
                VoiceChat.VoiceChatPrivacySettings.FlagsOfPlayers[hub] = (VoiceChat.VcPrivacyFlags)message.Flags;
                Handlers.ToPlugins(VoiceChat.VoiceChatPrivacySettings.OnUserFlagsChanged, hub);
            });
#if !V14
            Real<Dialogs.DialogStateMessage>(Dialogs.DialogStateReporting.OnMessageReceived);
            Real<DisplayKit.Messages.CanvasConstructedMessage>(DisplayKit.DisplayKitManager.OnCanvasConstructed);
#endif
            Add<CentralAuth.AuthenticationResponse>(CentralAuth.PlayerAuthenticationManager.ServerReceiveAuthenticationResponse);
            Add<EncryptedChannelManager.EncryptedMessageOutside>(EncryptedChannelManager.ServerReceivePackedMessage);
            Add<InventorySystem.Disarming.DisarmMessage>(InventorySystem.Disarming.DisarmingHandlers.ServerProcessDisarmMessage);
            Add<AutosyncMessage>((conn, message) => AutosyncMessageHandler.ServerHandleAutosyncCmd(conn, message), true,
                new MethodBase[] { Of(typeof(AutosyncMessageHandler), nameof(AutosyncMessageHandler.ServerHandleAutosyncCmd)), Of(typeof(AutosyncMessage), nameof(AutosyncMessage.ProcessCmd)), Of(typeof(ModularAutosyncItem), nameof(ModularAutosyncItem.ServerProcessCmd)) }, () => items, Goes);
            Add<InventorySystem.Items.Firearms.Attachments.AttachmentsChangeRequest>(InventorySystem.Items.Firearms.Attachments.AttachmentsServerHandler.ServerReceiveChangeRequest);
            Add<InventorySystem.Items.Firearms.Attachments.AttachmentsSetupPreference>(InventorySystem.Items.Firearms.Attachments.AttachmentsServerHandler.ServerReceivePreference);
            Add<InventorySystem.Items.Radio.ClientRadioCommandMessage>(InventorySystem.Items.Radio.RadioMessages.ServerCommandReceived);
            Add<InventorySystem.Items.ThrowableProjectiles.ThrowableNetworkHandler.ThrowableItemRequestMessage>(InventorySystem.Items.ThrowableProjectiles.ThrowableNetworkHandler.ServerProcessRequest);
            Add<InventorySystem.Items.ToggleableLights.FlashlightNetworkHandler.FlashlightMessage>(InventorySystem.Items.ToggleableLights.FlashlightNetworkHandler.ServerProcessMessage);
            Add<InventorySystem.Items.Usables.Scp1344.Scp1344StatusMessage>(InventorySystem.Items.Usables.Scp1344.Scp1344NetworkHandler.ServerProcessStatusMessage);
            Add<InventorySystem.Items.Usables.Scp330.SelectScp330Message>(InventorySystem.Items.Usables.Scp330.Scp330NetworkHandler.ServerSelectMessageReceived);
            Add<InventorySystem.Items.Usables.StatusMessage>(InventorySystem.Items.Usables.UsableItemsController.ServerReceivedStatus);
            Add<InventorySystem.Searching.SearchInvalidation>(InventorySystem.Searching.SearchSessionPipe.ReceiveAbortion);
            Add<InventorySystem.Searching.SearchRequest>(InventorySystem.Searching.SearchSessionPipe.ReceiveRequest);
            Add<PlayerRoles.FirstPersonControl.NetworkMessages.FpcFromClientMessage>((conn, message) => message.ProcessMessage(conn), true,
                new MethodBase[] { Of(typeof(PlayerRoles.FirstPersonControl.NetworkMessages.FpcFromClientMessage), "ProcessMessage"), Of(typeof(PlayerRoles.FirstPersonControl.NetworkMessages.FpcSyncData), "TryApply") });
            Add<PlayerRoles.FirstPersonControl.NetworkMessages.FpcNoclipToggleMessage>((conn, message) => message.ProcessMessage(conn), true,
                new MethodBase[] { Of(typeof(PlayerRoles.FirstPersonControl.NetworkMessages.FpcNoclipToggleMessage), "ProcessMessage") });
            Add<PlayerRoles.FirstPersonControl.Thirdperson.Subcontrollers.EmotionSync.EmotionSyncMessage>(PlayerRoles.FirstPersonControl.Thirdperson.Subcontrollers.EmotionSync.TempServerProcessMessage);
            Add<PlayerRoles.PlayableScps.Scp049.Zombies.ZombieConfirmationBox.ScpReviveBlockMessage>((conn, message) => PlayerRoles.PlayableScps.Scp049.Zombies.ZombieConfirmationBox.ServerReceiveMessage(conn), true,
                new MethodBase[] { Of(typeof(PlayerRoles.PlayableScps.Scp049.Zombies.ZombieConfirmationBox), "ServerReceiveMessage") });
            Add<PlayerRoles.RoleAssign.ScpSpawnPreferences.SpawnPreferences>(PlayerRoles.RoleAssign.ScpSpawnPreferences.OnMessageReceived);
            Add<PlayerRoles.Spectating.SpectatorNetworking.SpectatedNetIdSyncMessage>((conn, message) => Stop());
            Add<SubroutineMessage>((conn, message) => message.ServerApplyTrigger(conn), true, new MethodBase[] { Of(typeof(SubroutineMessage), nameof(SubroutineMessage.ServerApplyTrigger)), Of(typeof(SubroutineMessage), nameof(SubroutineMessage.Apply)) }, () => subroutines, Goes);
#if !V14
            Add<PlayerRoles.Voice.LandlinePhones.LandlineCallManager.SelfReportMessage>(PlayerRoles.Voice.LandlinePhones.LandlineCallManager.ServerReceiveRequestMessage);
#endif
            Add<TeslaHitMsg>(TeslaGateController.ServerReceiveMessage);
            Add<VoiceChat.Networking.VoiceMessage>(VoiceChat.Networking.VoiceTransceiver.ServerReceiveMessage);
            Add<CommandMessage>((conn, message) => NetworkServer.OnCommandMessage(conn, message, Channels.Reliable), true, new MethodBase[] { Of(typeof(NetworkServer), nameof(NetworkServer.OnCommandMessage)) },
                () => commands.Count > 0, (conn, message) => commands.Contains(message.functionHash));
            Add<NetworkPingMessage>(NetworkTime.OnServerPing, false);
            Add<NetworkPongMessage>(NetworkTime.OnServerPong, false);
            Choose();
        }
        /// <summary>Lets plugins register theirs. The game asks for it whenever it registers its own.</summary>
        public static void Plugins()
        {
#if !V14
            if (Utils.Networking.NetworkUtils.RegisterHandlers != null) Handlers.ToPlugins(Utils.Networking.NetworkUtils.RegisterHandlers);
#else
            if (CustomNetworkManager.OnClientReady != null) Handlers.ToPlugins(CustomNetworkManager.OnClientReady);
#endif
        }
        /// <summary>These the game registers in each round again, because they belong to objects of the scene. A plugin has to take its place in front of them again, too.</summary>
        public static void Again()
        {
            foreach (var type in new[] { typeof(InventorySystem.Searching.SearchRequest), typeof(InventorySystem.Searching.SearchInvalidation), typeof(TeslaHitMsg), typeof(EncryptedChannelManager.EncryptedMessageOutside), typeof(CentralAuth.AuthenticationResponse) })
                foreach (var way in ways.Values) if (way.Message == type) way.Register();
        }
    }

    [On(typeof(PlayerRoles.FirstPersonControl.NetworkMessages.FpcSyncData))]
    internal static class SyncDataPatches
    {
        /// <summary>The last method of the game that the movement of a client comes through.</summary>
        [Before] static bool TryApply(ref PlayerRoles.FirstPersonControl.NetworkMessages.FpcSyncData self, ReferenceHub hub, out PlayerRoles.FirstPersonControl.FirstPersonMovementModule module, out bool bit)
        {
            (module, bit) = (null, false);
            if (!Gate.Asking) return true;
            Gate.Stop(new PlayerRoles.FirstPersonControl.NetworkMessages.FpcFromClientMessage { _data = self });
            return false;
        }
    }
}
