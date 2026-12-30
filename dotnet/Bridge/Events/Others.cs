// Events of LabAPI the server's own plugin API does not have. The server shows them only here.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Decals;
using Hazards;
using Interactables.Interobjects;
using InventorySystem.Items;
using InventorySystem.Items.Autosync;
using InventorySystem.Items.Firearms;
using InventorySystem.Items.Firearms.Modules.Scp127;
using InventorySystem.Items.Jailbird;
using InventorySystem.Items.Keycards;
using InventorySystem.Items.Pickups;
using InventorySystem.Items.Radio;
using InventorySystem.Items.Scp1509;
using InventorySystem.Items.ThrowableProjectiles;
using InventorySystem.Items.Usables;
using LabApi.Events;
using LabApi.Events.Arguments.Interfaces;
using LabApi.Events.Arguments.ObjectiveEvents;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Events.Arguments.Scp0492Events;
using LabApi.Events.Handlers;
using PlayerRoles;
using PlayerRoles.PlayableScps.Scp049.Zombies;
using PlayerRoles.PlayableScps.Scp096;
using PlayerRoles.PlayableScps.Scp173;
using PlayerStatsSystem;
using RemoteAdmin.Communication;
using VeloxSL.Bridge.Game;
using VeloxSL.Bridge.Server;
using VoiceChat;
using VoiceChat.Networking;
using P = Patina;
using Vector3 = UnityEngine.Vector3;

namespace VeloxSL.Bridge.Events
{
    internal static partial class Table
    {
        private static Subtitles.SubtitlePart[] Parts(List<(int, List<string>)> parts) => parts.Select(part => new Subtitles.SubtitlePart((Subtitles.SubtitleType)part.Item1, part.Item2.ToArray())).ToArray();

        /// <summary>AttachmentsServerHandler.PlayerPreferences.</summary>
        private static void Prefer(ReferenceHub hub, ItemType weapon, uint code)
        {
            if (hub == null) return;
            var all = InventorySystem.Items.Firearms.Attachments.AttachmentsServerHandler.PlayerPreferences;
            if (!all.TryGetValue(hub, out var own)) all[hub] = own = new Dictionary<ItemType, uint>();
            own[weapon] = code;
        }
        private static void Others()
        {
            // Voices.
            Add<P.VoiceSending>(e =>
            {
                var message = new VoiceMessage(Of.Hub(e.Player), (VoiceChatChannel)e.Channel, e.Data, e.Data.Length, false);
                var a = new PlayerSendingVoiceMessageEventArgs(ref message);
                if (!Ask(PlayerEvents.SendingVoiceMessage, e, a)) return;
                e.Channel = (int)a.Message.Channel;
                e.Data = Bytes(a.Message, e.Data);
            }, PlayerEvents.SendingVoiceMessage);
            Add<P.VoiceReceiving>(e =>
            {
                var speaker = Of.Hub(e.Player);
                var message = new VoiceMessage(speaker, (VoiceChatChannel)e.Channel, e.Data, e.Data.Length, false);
                for (var i = 0; i < e.Listeners.Count; i++)
                {
                    var (to, channel) = e.Listeners[i];
                    message.Channel = (VoiceChatChannel)channel;
                    var a = new PlayerReceivingVoiceMessageEventArgs(Of.Hub(to), ref message);
                    PlayerEvents.OnReceivingVoiceMessage(a);
                    // Whatever plugins put into it stays for the next listener, like in the original.
                    message = a.Message;
                    var heard = a.IsAllowed ? (int)message.Channel : 0;
                    if (heard != 0 && VoiceTransceiver.OnVoiceMessageReceiving != null) Handlers.ToPlugins(VoiceTransceiver.OnVoiceMessageReceiving, message, Of.Hub(to));
                    var same = ReferenceEquals(message.Speaker, speaker) && ReferenceEquals(message.Data, e.Data) && message.DataLength == e.Data.Length;
                    e.Listeners[i] = (to, same ? heard : 0);
                    if (!same && heard != 0 && Of.To(message.Speaker) is P.Player other) e.Own.Add((to, other, heard, Bytes(message, e.Data)));
                }
            }, PlayerEvents.ReceivingVoiceMessage);
            Also<P.VoiceReceiving>(() => VoiceTransceiver.OnVoiceMessageReceiving);
            Before(PlayerEvents.UsingRadio, (P.RadioDraining e) => new(Of.Hub(e.Player), Of.Item<RadioItem>(e.Item), e.Drain / 100), (a, e) => e.Drain = a.Drain * 100);
            After(PlayerEvents.UsedRadio, (P.RadioDrained e) => new(Of.Hub(e.Player), Of.Item<RadioItem>(e.Item), e.Drain / 100));

            // Places.
            Before(PlayerEvents.IdlingTesla, (P.TeslaIdling e) => new(Of.Hub(e.Player), Of.Tesla(e.Tesla)));
            After(PlayerEvents.IdledTesla, (P.TeslaIdled e) => new(Of.Hub(e.Player), Of.Tesla(e.Tesla)));
            Before(PlayerEvents.PlacingBlood, (P.BloodPlacing e) => new(Of.Hub(e.Player), Of.Hub(e.Attacker), e.Position, e.Start), (a, e) => { e.Position = a.HitPosition; e.Start = a.RaycastStart; });
            After(PlayerEvents.PlacedBlood, (P.BloodPlaced e) => new(Of.Hub(e.Player), Of.Hub(e.Attacker), e.Position, e.Start));
            Before(PlayerEvents.PlacingBulletHole, (P.BulletHolePlacing e) => new(Of.Hub(e.Player), (DecalPoolType)e.Decal, e.Position, e.Start), (a, e) => { e.Decal = (int)a.DecalType; e.Position = a.HitPosition; e.Start = a.RaycastStart; });
            After(PlayerEvents.PlacedBulletHole, (P.BulletHolePlaced e) => new(Of.Hub(e.Player), (DecalPoolType)e.Decal, e.Position, e.Start));
            Add<P.HazardStaying>(e =>
            {
                if (!(Of.Hazard(e.Hazard) is EnvironmentalHazard hazard)) return;
                var a = new PlayersStayingInHazardEventArgs(Of.Hubs(e.Players), hazard);
                PlayerEvents.OnStayingInHazard(a);
                e.Players.Clear();
                foreach (var player in a.AffectedPlayers) if (Of.To(player) is P.Player one) e.Players.Add(one);
            }, PlayerEvents.StayingInHazard);
            Before(PlayerEvents.InteractingShootingTarget, (P.ShootingTargetUsing e) => new(Of.Hub(e.Player), Of.Toy<AdminToys.ShootingTarget>(e.Toy)));
            After(PlayerEvents.InteractedShootingTarget, (P.ShootingTargetUsed e) => new(Of.Hub(e.Player), Of.Toy<AdminToys.ShootingTarget>(e.Toy)));
            Before(ServerEvents.BlastDoorChanging, (P.BlastDoorChanging e) => new(Of.Get<BlastDoor>((uint)e.Object), e.Open), (a, e) => e.Open = a.NewState);
            After(ServerEvents.BlastDoorChanged, (P.BlastDoorChanged e) => new(Of.Get<BlastDoor>((uint)e.Object), e.Open));
            After(ServerEvents.CheckpointDoorSequenceChanged, (P.CheckpointChanged e) => Of.Door(e.Door) is Interactables.Interobjects.CheckpointDoor door ? new(door, (Interactables.Interobjects.CheckpointDoor.SequenceState)(byte)e.Sequence) : null);

            // Things.
            Before(PlayerEvents.ThrowingItem, (P.ItemThrowing e) =>
            {
                if (dropped == e.Pickup.Id)
                {
                    // It stays where it is. What is refused with the event itself goes back to the player.
                    Give(w => w.Bool(true));
                    return Refused<PlayerThrowingItemEventArgs>(e);
                }
                return Of.Pickup(e.Pickup) is InventorySystem.Items.Pickups.ItemPickupBase pickup ? new PlayerThrowingItemEventArgs(Of.Hub(e.Player), pickup, pickup.GetComponent<UnityEngine.Rigidbody>()) : null;
            });
            Also<P.ItemThrowing>(() => Any(PlayerEvents.DroppedItem));
            After(PlayerEvents.ThrewItem, (P.ItemThrown e) => Of.Pickup(e.Pickup) is ItemPickupBase pickup ? new(Of.Hub(e.Player), pickup, pickup.GetComponent<UnityEngine.Rigidbody>()) : null);
            After(ServerEvents.ProjectileExploded, (P.GrenadeExploded e) => Of.Pickup(e.Pickup) is TimeGrenade grenade ? new(grenade, Of.Hub(e.Player), e.Position) : null);

            // SCPs.
            After(ScpEvents.HumeShieldBroken, (P.HumeShieldBroken e) => new(Of.Hub(e.Player)));
            Before(Scp173Events.PlayingSound, (P.PeanutSounding e) => new(Of.Hub(e.Player), (Scp173AudioPlayer.Scp173SoundId)e.Sound), (a, e) => e.Sound = (int)a.SoundId);
            After(Scp173Events.PlayedSound, (P.PeanutSounded e) => new(Of.Hub(e.Player), (Scp173AudioPlayer.Scp173SoundId)e.Sound));
#if !V14
            Before(Scp096Events.AttackingPlayer, (P.Scp096Attacking e) => { var (tracked, kind) = More(Slap); return new(Of.Hub(e.Player), Of.Hub(e.Target), tracked, kind); }, (a, e) =>
            {
                if (a.IsTracked != More(Slap).Item1) Give(w => w.Bool(a.IsTracked));
            });
            After(Scp096Events.AttackedPlayer, (P.Scp096Attacked e) => { var (tracked, kind) = More(Slap); return new(Of.Hub(e.Player), Of.Hub(e.Target), tracked, kind); });

            Before(Scp096Events.AttackingDoor, (P.DoorAttacking e) => Of.Door(e.Door) is Interactables.Interobjects.BreakableDoor door ? new(Of.Hub(e.Player), door, Hand(e.Hand)) : null);
            After(Scp096Events.AttackedDoor, (P.DoorAttacked e) => Of.Door(e.Door) is Interactables.Interobjects.BreakableDoor door ? new(Of.Hub(e.Player), door, Hand(e.Hand)) : null);
            Before(Scp096Events.AttackingWindow, (P.WindowAttacking e) => new(Of.Hub(e.Player), Of.Window(e.Window), Hand(e.Hand)));
            After(Scp096Events.AttackedWindow, (P.WindowAttacked e) => new(Of.Hub(e.Player), Of.Window(e.Window), Hand(e.Hand)));
#endif

            // Objectives.
            Add<P.ObjectiveCompleting>(Completing, ObjectiveEvents.Completing, ObjectiveEvents.KillingEnemyCompleting, ObjectiveEvents.EscapingCompleting, ObjectiveEvents.ActivatingGeneratorCompleting, ObjectiveEvents.DamagingScpCompleting, ObjectiveEvents.PickingScpItemCompleting);
            Add<P.ObjectiveCompleted>(Completed, ObjectiveEvents.Completed, ObjectiveEvents.KilledEnemyCompleted, ObjectiveEvents.EscapedCompleted, ObjectiveEvents.ActivatedGeneratorCompleted, ObjectiveEvents.DamagedScpCompleted, ObjectiveEvents.PickedScpItemCompleted);
            Before(ServerEvents.AchievingMilestone, (P.MilestoneReaching e) => new(Of.Faction(e.Faction), e.Threshold, e.Number));
            After(ServerEvents.AchievedMilestone, (P.MilestoneReached e) => new(Of.Faction(e.Faction), e.Threshold, e.Number));

            // Who sees whom.
            Add<P.Seeing>(e =>
            {
                for (var i = 0; i < e.Viewers.Count; i++)
                {
                    var (viewer, target) = (Of.Hub(e.Viewers[i]), Of.Hub(e.Targets[i]));
                    if (viewer == null || target == null) continue;
                    var a = new PlayerValidatedVisibilityEventArgs(viewer, target, e.Visible[i]);
                    PlayerEvents.OnValidatedVisibility(a);
                    e.Visible[i] = a.IsVisible;
                }
            }, PlayerEvents.ValidatedVisibility);

            // Remote Admin.
            Add<P.AdminListing>(e =>
            {
                var text = new StringBuilder(e.Text);
                PlayerEvents.OnRequestedRaPlayerList(new PlayerRequestedRaPlayerListEventArgs(Senders.Of(e.Player), text));
                e.Text = text.ToString();
            }, PlayerEvents.RequestedRaPlayerList);
            Add<P.AdminListLine>(e =>
            {
                var (sender, target, text) = (Senders.Of(e.Player), Of.Hub(e.Target), new StringBuilder());
                var a = new PlayerRaPlayerListAddingPlayerEventArgs(sender, target, text, e.Prefix, e.Overwatch, e.Muted, e.Body);
                PlayerEvents.OnRaPlayerListAddingPlayer(a);
                e.Allowed = a.IsAllowed;
                if (!a.IsAllowed) return;
                (e.Prefix, e.Overwatch, e.Muted, e.Body) = (a.Prefix ?? "", a.InOverwatch, a.IsMuted, a.Body ?? "");
                PlayerEvents.OnRaPlayerListAddedPlayer(new PlayerRaPlayerListAddedPlayerEventArgs(sender, target, text));
                e.After = text.ToString();
            }, PlayerEvents.RaPlayerListAddingPlayer, PlayerEvents.RaPlayerListAddedPlayer);
            Add<P.AdminInfoAsking>(e =>
            {
                var (sender, text) = (Senders.Of(e.Player), new StringBuilder(e.Text));
                if (e.Targets.Count == 1)
                {
                    var a = new PlayerRequestingRaPlayerInfoEventArgs(sender, Of.Hub(e.Targets[0]), e.Sensitive, e.Permitted, e.UserIds, text);
                    PlayerEvents.OnRequestingRaPlayerInfo(a);
                    (e.Allowed, e.Sensitive, e.Permitted, e.UserIds) = (a.IsAllowed, a.IsSensitiveInfo, a.HasSensitiveInfoPerms, a.HasUserIdPerms);
                }
                else
                {
                    var a = new PlayerRequestingRaPlayersInfoEventArgs(sender, Of.Hubs(e.Targets), e.Sensitive, e.Permitted, e.UserIds, text);
                    PlayerEvents.OnRequestingRaPlayersInfo(a);
                    (e.Allowed, e.Sensitive, e.Permitted, e.UserIds) = (a.IsAllowed, a.IsSensitiveInfo, a.HasSensitiveInfoPerms, a.HasUserIdPerms);
                }
                e.Text = text.ToString();
            }, PlayerEvents.RequestingRaPlayerInfo, PlayerEvents.RequestingRaPlayersInfo);
            After(PlayerEvents.DetectedByScp1344, (P.GogglesDetected e) => new(Of.Hub(e.Player), Of.Hub(e.Target)));
            Add<P.AdminInfoAsked>(e =>
            {
                var (sender, text, id, ip, user) = (Senders.Of(e.Player), new StringBuilder(e.Text), new StringBuilder(e.Id), new StringBuilder(e.Ip), new StringBuilder(e.User));
                if (e.Targets.Count == 0)
                {
                    var a = new PlayerRequestedCustomRaInfoEventArgs(sender, new ArraySegment<string>(new[] { e.Selection }), e.Sensitive, text);
                    PlayerEvents.OnRequestedCustomRaInfo(a);
                    string Copied(byte what) => a.TryGetClipboardText(what, out var copied) ? copied : "";
                    (e.Id, e.Ip, e.User) = (Copied(0), Copied(1), Copied(2));
                }
                else
                {
                    if (e.Targets.Count == 1) PlayerEvents.OnRequestedRaPlayerInfo(new PlayerRequestedRaPlayerInfoEventArgs(sender, Of.Hub(e.Targets[0]), e.Sensitive, e.UserIds, text, id, ip, user));
                    else PlayerEvents.OnRequestedRaPlayersInfo(new PlayerRequestedRaPlayersInfoEventArgs(sender, Of.Hubs(e.Targets), e.Sensitive, e.UserIds, text, id, ip, user));
                    (e.Id, e.Ip, e.User) = (id.ToString(), ip.ToString(), user.ToString());
                }
                e.Text = text.ToString();
            }, PlayerEvents.RequestedCustomRaInfo, PlayerEvents.RequestedRaPlayerInfo, PlayerEvents.RequestedRaPlayersInfo);
            // Items.
            Before(PlayerEvents.ItemUsageEffectsApplying, (P.ItemEffectsApplying e) => Of.Item<UsableItem>(e.Item) is UsableItem item ? new(Of.Hub(e.Player), item) : null, (a, e) => e.Again = a.ContinueProcess);
            Before(PlayerEvents.SpinningRevolver, (P.RevolverSpinning e) => new(Of.Hub(e.Player), Of.Item<Firearm>(e.Item)));
            After(PlayerEvents.SpinnedRevolver, (P.RevolverSpun e) => new(Of.Hub(e.Player), Of.Item<Firearm>(e.Item)));
            After(PlayerEvents.ToggledDisruptorFiringMode, (P.DisruptorModeChanged e) => new(Of.Hub(e.Player), Of.Item<Firearm>(e.Item), e.Single));
            Before(PlayerEvents.SendingAttachmentsPrefs, (P.AttachmentsWanting e) => new(Of.Hub(e.Player), (ItemType)(int)e.Kind, (uint)e.Old, (uint)e.Code), (a, e) => e.Code = (int)a.NewAttachments);
            After(PlayerEvents.SentAttachmentsPrefs, (P.AttachmentsWanted e) => new(Of.Hub(e.Player), (ItemType)(int)e.Kind, (uint)e.Old, (uint)e.Code));
            // Plugins give weapons with what somebody likes on them.
            Also<P.AttachmentsWanted>(() => true);
            ((Row<P.AttachmentsWanted>)rows[Index<P.AttachmentsWanted>()]).What += e => Prefer(Of.Hub(e.Player), (ItemType)(int)e.Kind, (uint)e.Code);
            Also<P.PlayerChangedAttachments>(() => true);
            ((Row<P.PlayerChangedAttachments>)rows[Index<P.PlayerChangedAttachments>()]).What += e => { if (Of.Item<Firearm>(e.Item) is Firearm gun) Prefer(Of.Hub(e.Player), gun.ItemTypeId, (uint)e.Code); };
            Add<P.BladeUsing>(e =>
            {
                var (hub, item) = (Of.Hub(e.Player), Of.Item(e.Item));
                if (item is JailbirdItem jailbird)
                    Ask(PlayerEvents.ProcessingJailbirdMessage, e, new PlayerProcessingJailbirdMessageEventArgs(hub, jailbird, (JailbirdMessageType)e.Message, e.Attack, e.Inspect),
                        (a, back) => (back.Message, back.Attack, back.Inspect) = ((byte)a.Message, a.AllowAttack, a.AllowInspect));
                else if (item is Scp1509Item blade)
                    Ask(PlayerEvents.ProcessingScp1509Message, e, new PlayerProcessingScp1509MessageEventArgs(hub, blade, (Scp1509MessageType)e.Message, e.Attack, e.Inspect),
                        (a, back) => (back.Message, back.Attack, back.Inspect) = ((byte)a.Message, a.AllowAttack, a.AllowInspect));
            }, PlayerEvents.ProcessingJailbirdMessage, PlayerEvents.ProcessingScp1509Message);
            Add<P.BladeUsed>(e =>
            {
                var (hub, item) = (Of.Hub(e.Player), Of.Item(e.Item));
                if (item is JailbirdItem jailbird) PlayerEvents.OnProcessedJailbirdMessage(new(hub, jailbird, (JailbirdMessageType)e.Message));
                else if (item is Scp1509Item blade) PlayerEvents.OnProcessedScp1509Message(new(hub, blade, (Scp1509MessageType)e.Message));
            }, PlayerEvents.ProcessedJailbirdMessage, PlayerEvents.ProcessedScp1509Message);
            Before(PlayerEvents.Scp1509Resurrecting, (P.Resurrecting e) => new(Of.Hub(e.Player), Of.Item<Scp1509Item>(e.Item), Of.Hub(e.Victim), Of.Hub(e.Revived), (RoleTypeId)(int)e.Role),
                (a, e) => (e.Revived, e.Role) = (Of.To(a.RevivedPlayer), (P.RoleTypeId)(int)a.RespawnRole));
            After(PlayerEvents.Scp1509Resurrected, (P.Resurrected e) => new(Of.Hub(e.Player), Of.Item<Scp1509Item>(e.Item), Of.Hub(e.Victim), Of.Hub(e.Revived), (RoleTypeId)(int)e.Role));
            After(PlayerEvents.CheckedHitmarker, (P.HitmarkerChecked e) => Damages.Read(Extra, e.Damage) is AttackerDamageHandler hit ? new(Of.Hub(e.Player), hit, Of.Hub(e.Victim), e.Result) : null);
#if !V14
            Before(ServerEvents.ThrownKeycardInteractingDoor, (P.ThrownCardUsing e) => new(Of.Door(e.Door), Of.Pickup(e.Pickup) as KeycardPickup, e.CanOpen), (a, e) => e.CanOpen = a.CanOpen);
            After(ServerEvents.ThrownKeycardInteractedDoor, (P.ThrownCardUsed e) => new(Of.Door(e.Door), Of.Pickup(e.Pickup) as KeycardPickup));
#endif
            Before(Scp127Events.Talking, (P.GunTalking e) => new(Of.Item<Firearm>(e.Item), (Scp127VoiceLinesTranslation)e.Line, (Scp127VoiceTriggerBase.VoiceLinePriority)e.Priority),
                (a, e) => (e.Line, e.Priority) = ((byte)a.VoiceLine, (byte)a.Priority));
            After(Scp127Events.Talked, (P.GunTalked e) => new(Of.Item<Firearm>(e.Item), (Scp127VoiceLinesTranslation)e.Line, (Scp127VoiceTriggerBase.VoiceLinePriority)e.Priority));

            // What SCPs do.
            Before(Scp173Events.RemovingObserver, (P.ObserverRemoving e) => new(Of.Hub(e.Target), Of.Hub(e.Player)));
            Before(Scp096Events.ChangingState, (P.RageChanging e) => new(Of.Hub(e.Player), (Scp096RageState)e.State));
            Before(Scp096Events.StartCrying, (P.CryingStarting e) => new(Of.Hub(e.Player)));
            Add<P.CorpseTrying>(e =>
            {
                var a = new Scp0492StartingConsumingCorpseEventArgs(Of.Hub(e.Player), Of.Ragdoll(e.Ragdoll), (ZombieConsumeAbility.ConsumeError)e.Error);
                Scp0492Events.OnStartingConsumingCorpse(a);
                e.Error = (byte)a.Error;
            }, Scp0492Events.StartingConsumingCorpse);
            After(Scp0492Events.StartedConsumingCorpse, (P.CorpseEating e) => new(Of.Hub(e.Player), Of.Ragdoll(e.Ragdoll)));
            Before(Scp3114Events.StartDancing, (P.DanceStarting e) => new(Of.Hub(e.Player), (byte)e.Dance), (a, e) => e.Dance = a.DanceId);
            Before(Scp3114Events.StrangleAborting, (P.StrangleEnding e) => new(Of.Hub(e.Player), Of.Hub(e.Target)));
            Before(Scp079Events.CancellingRoomLockdown, (P.LockdownEnding e) => new(Of.Hub(e.Player), Of.Room(e.Room)));
            Before(Scp106Events.ChangingVigor, (P.VigorChanging e) => new(Of.Hub(e.Player), e.Old, e.Value), (a, e) => e.Value = a.Value);
            After(Scp106Events.ChangedVigor, (P.VigorChanged e) => new(Of.Hub(e.Player), e.Old, e.Value));
            Before(Scp106Events.ChangingSubmersionStatus, (P.SinkholeChanging e) => new(Of.Hub(e.Player), e.Submerged));
            After(Scp106Events.ChangedSubmersionStatus, (P.SinkholeChanged e) => new(Of.Hub(e.Player), e.Submerged));

            // The rest.
            Before(PlayerEvents.LeavingHazard, (P.HazardLeaving e) => new(Of.Hub(e.Player), Of.Hazard(e.Hazard)));
            Before(ServerEvents.BanUpdating, (P.BanReplacing e) => new(Bans.Kind(e.Ban.Kind), Bans.From(e.Ban), Bans.From(e.Old)), (a, e) => e.Ban = Bans.To(a.BanType, a.BanDetails));
            After(ServerEvents.BanUpdated, (P.BanReplaced e) => new(Bans.Kind(e.Ban.Kind), Bans.From(e.Ban), Bans.From(e.Old)));
            Before(ServerEvents.CassieQueuingScpTermination, (P.TerminationQueuing e) => new(Of.Hub(e.Player), e.Text, Parts(e.Parts), Damages.Read(Extra, e.Damage)),
                (a, e) => (e.Text, e.Parts) = (a.Announcement ?? "", (a.SubtitleParts ?? new Subtitles.SubtitlePart[0]).Select(part => ((int)part.Subtitle, (part.OptionalData ?? new string[0]).ToList())).ToList()));
            After(ServerEvents.CassieQueuedScpTermination, (P.TerminationQueued e) => new(Of.Hub(e.Player), e.Text, Parts(e.Parts), Damages.Read(Extra, e.Damage)));
            Before(ServerEvents.CheckpointDoorSequenceChanging, (P.CheckpointChanging e) => new(Of.Door(e.Door) as CheckpointDoor, (CheckpointDoor.SequenceState)e.Old, (CheckpointDoor.SequenceState)e.Sequence),
                (a, e) => e.Sequence = (byte)a.NewSequence);
#if !V14
            Add<P.LiftPassenger>(e =>
            {
                var lift = Of.Lift(e.Lift);
                if (e.Player is P.Player rider && Of.Hub(rider) is ReferenceHub hub)
                {
                    if (e.Inside) ServerEvents.OnElevatorPlayerAdded(new(lift, hub));
                    else ServerEvents.OnElevatorPlayerRemoved(new(lift, hub));
                }
                if (e.Pickup is P.Pickup thing && Of.Pickup(thing) is ItemPickupBase pickup)
                {
                    if (e.Inside) ServerEvents.OnElevatorPickupAdded(new(lift, pickup));
                    else ServerEvents.OnElevatorPickupRemoved(new(lift, pickup));
                }
            }, ServerEvents.ElevatorPlayerAdded, ServerEvents.ElevatorPlayerRemoved, ServerEvents.ElevatorPickupAdded, ServerEvents.ElevatorPickupRemoved);
            Add<P.ToyPassenger>(e =>
            {
                if (!(Of.Toy<AdminToys.WaypointToy>(e.Toy) is AdminToys.WaypointToy toy)) return;
                if (e.Player is P.Player rider && Of.Hub(rider) is ReferenceHub hub)
                {
                    if (e.Inside) ServerEvents.OnWaypointToyPlayerAdded(new(toy, hub));
                    else ServerEvents.OnWaypointToyPlayerRemoved(new(toy, hub));
                }
                if (e.Pickup is P.Pickup thing && Of.Pickup(thing) is ItemPickupBase pickup)
                {
                    if (e.Inside) ServerEvents.OnWaypointToyPickupAdded(new(toy, pickup));
                    else ServerEvents.OnWaypointToyPickupRemoved(new(toy, pickup));
                }
            }, ServerEvents.WaypointToyPlayerAdded, ServerEvents.WaypointToyPlayerRemoved, ServerEvents.WaypointToyPickupAdded, ServerEvents.WaypointToyPickupRemoved);
#endif
            Before(PlayerEvents.RequestingRaPlayerList, (P.AdminListAsking e) => new(Senders.Of(e.Player), new StringBuilder(e.Text), e.Descending, (RaPlayerList.PlayerSorting)e.Sorting, e.Local, e.Global),
                (a, e) => (e.Descending, e.Sorting, e.Local, e.Global, e.Text) = (a.IsDescending, (byte)a.Sorting, a.ViewHiddenLocalBadges, a.ViewHiddenGlobalBadges, a.ListBuilder.ToString()));
        }
        private static Scp096DamageHandler.AttackType Hand(int hand) => hand == 2 ? Scp096DamageHandler.AttackType.Charge : Scp096DamageHandler.AttackType.SlapLeft;
        private static bool Allows<A>(LabEvent<A> of, A a) where A : EventArgs, ICancellableEvent
        {
            of.Invoke(a);
            return a.IsAllowed;
        }
        private static byte[] Bytes(VoiceMessage message, byte[] before)
        {
            if (message.Data == null) return new byte[0];
            if (ReferenceEquals(message.Data, before) && message.DataLength == before.Length) return before;
            var data = new byte[Math.Max(0, Math.Min(message.DataLength, message.Data.Length))];
            Buffer.BlockCopy(message.Data, 0, data, 0, data.Length);
            return data;
        }
        private static (bool, Scp096DamageHandler.AttackType) Slap(ref P.Reader r) => (r.Bool(), (Scp096DamageHandler.AttackType)r.Byte());

        private static void Completing(P.ObjectiveCompleting e)
        {
            var (hub, faction) = (Of.Hub(e.Player), Of.Faction(e.Faction));
            ObjectiveCompletingBaseEventArgs a;
            switch (e.Kind)
            {
                case 0: { var x = new EnemyKillingObjectiveEventArgs(hub, faction, e.Influence, e.Time, Of.Hub(e.Target), e.Show); ObjectiveEvents.OnKillingEnemyCompleting(x); a = x; break; }
                case 1: { var x = new EscapingObjectiveEventArgs(hub, faction, e.Influence, e.Time, (PlayerRoles.RoleTypeId)(int)e.Old, (PlayerRoles.RoleTypeId)(int)e.New, e.Show); ObjectiveEvents.OnEscapingCompleting(x); a = x; break; }
                case 2: { var x = new GeneratorActivatingObjectiveEventArgs(hub, faction, e.Influence, e.Time, Of.Generator(e.Generator), e.Show); ObjectiveEvents.OnActivatingGeneratorCompleting(x); a = x; break; }
                case 3: { var x = new ScpDamagingObjectiveEventArgs(hub, faction, e.Influence, e.Time, Of.Hub(e.Target), e.Show); ObjectiveEvents.OnDamagingScpCompleting(x); a = x; break; }
                default: { var x = new ScpItemPickingObjectiveEventArgs(hub, faction, e.Influence, e.Time, Of.Item(e.Item), e.Show); ObjectiveEvents.OnPickingScpItemCompleting(x); a = x; break; }
            }
            // Those that listen to all kinds come after those that listen to this one.
            if (a.IsAllowed) ObjectiveEvents.OnCompleting(a);
            (e.Allowed, e.Influence, e.Time, e.Show) = (a.IsAllowed, a.InfluenceToGrant, a.TimeToGrant, a.SendToPlayers);
            e.Faction = Of.To(a.Faction);
            if (Of.To(a.Player) is P.Player achiever) e.Player = achiever;
        }
        private static void Completed(P.ObjectiveCompleted e)
        {
            var (hub, faction) = (Of.Hub(e.Player), Of.Faction(e.Faction));
            ObjectiveCompletedBaseEventArgs a;
            switch (e.Kind)
            {
                case 0: { var x = new EnemyKilledObjectiveEventArgs(hub, faction, e.Influence, e.Time, e.Show, Of.Hub(e.Target)); ObjectiveEvents.OnKilledEnemyCompleted(x); a = x; break; }
                case 1: { var x = new EscapedObjectiveEventArgs(hub, faction, e.Influence, e.Time, e.Show, (PlayerRoles.RoleTypeId)(int)e.Old, (PlayerRoles.RoleTypeId)(int)e.New); ObjectiveEvents.OnEscapedCompleted(x); a = x; break; }
                case 2: { var x = new GeneratorActivatedObjectiveEventArgs(hub, faction, e.Influence, e.Time, e.Show, Of.Generator(e.Generator)); ObjectiveEvents.OnActivatedGeneratorCompleted(x); a = x; break; }
                case 3: { var x = new ScpDamagedObjectiveEventArgs(hub, faction, e.Influence, e.Time, e.Show, Of.Hub(e.Target)); ObjectiveEvents.OnDamagedScpCompleted(x); a = x; break; }
                default: { var x = new ScpItemPickedObjectiveEventArgs(hub, faction, e.Influence, e.Time, e.Show, Of.Item(e.Item)); ObjectiveEvents.OnPickedScpItemCompleted(x); a = x; break; }
            }
            ObjectiveEvents.OnCompleted(a);
        }
    }
}
