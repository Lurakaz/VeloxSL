// What the server asks the patches of plugins about items, damage, voices and the map. See Game/Points.cs.
using System;
using System.Linq;
using Achievements;
using Cassie;
using Interactables.Interobjects.DoorUtils;
using InventorySystem.Items;
using InventorySystem.Items.Jailbird;
using InventorySystem.Items.MicroHID;
using InventorySystem.Items.MicroHID.Modules;
using InventorySystem.Items.Pickups;
using InventorySystem.Items.Scp1509;
using InventorySystem.Items.ThrowableProjectiles;
using InventorySystem.Items.Usables;
using InventorySystem.Items.Usables.Scp1344;
using InventorySystem.Searching;
using MapGeneration.Distributors;
using Mirror;
using PlayerRoles;
using PlayerRoles.RoleAssign;
using PlayerRoles.FirstPersonControl;
using PlayerRoles.FirstPersonControl.Thirdperson;
using PlayerRoles.PlayableScps.Scp3114;
using PlayerRoles.Voice;
using PlayerStatsSystem;
using Respawning.NamingRules;
using VeloxSL.Bridge.Acts;
using VeloxSL.Bridge.Events;
using VoiceChat;
using P = Patina;

[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|DeadmanSwitch", "InitiateProtocol")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Items.Usables.Consumable", "ActivateEffects *OnEffectsActivated")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Items.Usables.Scp1344.Scp1344Item", "ActivateFinalEffects")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Items.MicroHID.Modules.ChargeFireModeModule", "ServerExplode")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Items.MicroHID.Modules.EnergyManagerModule", "&ServerSetEnergy")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Items.ThrowableProjectiles.ThrowableItem", "=ServerThrow@Single")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Items.ItemBase", "ServerDropItem")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Items.Jailbird.JailbirdDeteriorationTracker", "RecheckUsage")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Items.Scp1509.Scp1509Item", "ServerProcessKill ServerApplyResurrectEffects")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|MapGeneration.Distributors.Locker", "FillChamber *FillChamber")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|Achievements.AchievementHandlerBase", "ServerAchieve")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|AlphaWarheadController", "CanBeDetonated")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|PlayerRoles.FirstPersonControl.Thirdperson.AnimatedCharacterModel", "PlayFootstep")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|AdminToys.InvisibleInteractableToy", "SearchTimeForPlayer")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Items.Pickups.ItemPickupBase", "SearchTimeForPlayer *SearchTimeForPlayer")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Searching.PickupSearchCompletor", "ValidateAny")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|PlayerRoles.PlayableScps.Scp3114.Scp3114Strangle", "ValidateTarget")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|InventorySystem.Items.ThrowableProjectiles.FlashbangGrenade", "ProcessPlayer")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|Cassie.CassieScpTerminationAnnouncement", "AnnounceScpTermination")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|Interactables.Interobjects.DoorUtils.DoorPermissionsPolicy", "CheckPermissions@ReferenceHub")]
[assembly: VeloxSL.Bridge.Stop("Northwood.SCPSL|PlayerRoles.Voice.VoiceModuleBase", "ValidateSend *ValidateSend ValidateReceive *ValidateReceive")]

namespace VeloxSL.Bridge.Game
{
    internal static partial class Points
    {
        private static ItemBase Item(uint serial) => Players.Item((ushort)serial) ?? Players.Lately((ushort)serial);
        private static T Item<T>(uint serial) where T : ItemBase => Item(serial) as T;

        // ---- items ------------------------------------------------------------------------------------------------------------------------

        private static void Things()
        {
            On(Point.Consumed, () => Patched.In(typeof(Consumable), nameof(Consumable.ActivateEffects)) || Patched.In(typeof(Consumable), nameof(Consumable.OnEffectsActivated)), (ref P.Reader r) =>
            {
                r.UInt();
                if (!(Item<Consumable>(r.UInt()) is Consumable item)) return;
                if (Patched.Is(typeof(Consumable), nameof(Consumable.ActivateEffects))) Around(item.ActivateEffects);
                else Around(item.OnEffectsActivated);
            });
            On(Point.Goggles, () => Patched.Is(typeof(Scp1344Item), nameof(Scp1344Item.ActivateFinalEffects)), (ref P.Reader r) =>
            {
                r.UInt();
                if (Item<Scp1344Item>(r.UInt()) is Scp1344Item item) Around(item.ActivateFinalEffects);
            });
            On(Point.MicroExplodes, () => Patched.Is(typeof(ChargeFireModeModule), nameof(ChargeFireModeModule.ServerExplode)), (ref P.Reader r) =>
            {
                r.UInt();
                var module = Item<MicroHIDItem>(r.UInt())?.AllSubcomponents.OfType<ChargeFireModeModule>().FirstOrDefault();
                if (module != null) Around(module.ServerExplode);
            });
            On(Point.MicroEnergy, () => Patched.Is(typeof(EnergyManagerModule), nameof(EnergyManagerModule.ServerSetEnergy)), (ref P.Reader r) =>
            {
                var serial = (ushort)r.UInt();
                var amount = r.Bool() ? r.Float() : 0;
                var module = Item<MicroHIDItem>(serial)?.EnergyManager;
                if (module == null) return;
                var reached = Gate.Reaches(() => module.ServerSetEnergy(serial, amount), given => amount = given is object[] all && all[1] is float other ? other : amount);
                Answer(w => { w.Bool(reached); if (reached) w.Float(amount); });
            });
            On(Point.HatCooldown, () => Patched.Is(typeof(Scp268), nameof(Scp268.ServerOnUsingCompleted)), (ref P.Reader r) =>
            {
                r.UInt();
                var item = Item<Scp268>(r.UInt());
                if (item == null) return;
                // What happens to the player is up to the server. Only the time in there can be another one.
                Cooldowns.Seen = r.Float();
                Cooldowns.Watching = true;
                try { using (Handlers.Hush()) item.ServerOnUsingCompleted(); }
                finally { Cooldowns.Watching = false; }
                Answer(w => w.Float(Cooldowns.Seen));
            });
            On(Point.Thrown, () => Patched.How(typeof(ThrowableItem), nameof(ThrowableItem.ServerThrow)) != Patched.Kind.None, (ref P.Reader r) =>
            {
                r.UInt();
                var item = Item<ThrowableItem>(r.UInt());
                var projectile = Of.Get<ThrownProjectile>(r.UInt());
                if (item == null || projectile == null) return;
                var force = item.FullThrowSettings;
                Gate.Judge(projectile, () => item.ServerThrow(force.StartVelocity, force.UpwardsFactor, force.StartTorque, UnityEngine.Vector3.zero));
            });
            On(Point.Dropped, () => Patched.Is(typeof(ItemBase), nameof(ItemBase.ServerDropItem)), (ref P.Reader r) =>
            {
                r.UInt();
                var item = Item(r.UInt());
                var pickup = Of.Get<ItemPickupBase>(r.UInt());
                if (item == null || pickup == null) return;
                // Some items have a method of their own, which ends up here.
                var drop = (Func<bool, ItemPickupBase>)Activator.CreateInstance(typeof(Func<bool, ItemPickupBase>), item, typeof(ItemBase).GetMethod(nameof(ItemBase.ServerDropItem)).MethodHandle.GetFunctionPointer());
                Gate.Judge(pickup, () => drop(true));
            });
            On(Point.Wear, () => Patched.Is(typeof(JailbirdDeteriorationTracker), nameof(JailbirdDeteriorationTracker.RecheckUsage)), (ref P.Reader r) =>
            {
                var serial = (ushort)r.UInt();
                var tracker = Item<JailbirdItem>(serial)?._deterioration;
                if (tracker == null) return;
                void Read() => JailbirdDeteriorationTracker.ReceivedStates[serial] = (JailbirdWearState)(int)Values.Get(serial, Values.Wear);
                Read();
                if (Gate.Reaches(tracker.RecheckUsage, _ => { GoOn(); Read(); })) return;
                // A patch that does this itself says there what came of it.
                if (JailbirdDeteriorationTracker.ReceivedStates.TryGetValue(serial, out var state)) Values.Set(serial, Values.Wear, (int)state);
                Say(false);
            });
            On(Point.BladeKill, () => Patched.Is(typeof(Scp1509Item), nameof(Scp1509Item.ServerProcessKill)), (ref P.Reader r) =>
            {
                r.UInt();
                var item = Item<Scp1509Item>(r.UInt());
                var victim = Copies.Hub(r.UInt());
                if (item != null && victim != null) Around(() => item.ServerProcessKill(victim));
            });
            On(Point.BladeRevives, () => Patched.Is(typeof(Scp1509Item), nameof(Scp1509Item.ServerApplyResurrectEffects)), (ref P.Reader r) =>
            {
                r.UInt();
                var item = Item<Scp1509Item>(r.UInt());
                var (victim, revived, role) = (Copies.Hub(r.UInt()), Copies.Hub(r.UInt()), (RoleTypeId)(sbyte)r.Byte());
                if (item != null && victim != null && revived != null) Around(() => item.ServerApplyResurrectEffects(victim, revived, role), () => Tuned.Tell(item));
            });
            On(Point.SearchTime, () => Patched.In(typeof(ISearchable), nameof(ISearchable.SearchTimeForPlayer)), (ref P.Reader r) =>
            {
                var hub = Copies.Hub(r.UInt());
                var thing = Copies.Find(r.UInt()) is Mirror.NetworkIdentity identity && identity != null ? identity.GetComponent<ISearchable>() : null;
                var own = r.Float();
                if (hub == null || thing == null) return;
                var time = Judge(Patched.How(thing, nameof(ISearchable.SearchTimeForPlayer)), own, () => thing.SearchTimeForPlayer(hub));
                Answer(w => w.Float(time));
            });
            On(Point.MayPickUp, () => Patched.Is(typeof(PickupSearchCompletor), nameof(PickupSearchCompletor.ValidateAny)), (ref P.Reader r) =>
            {
                var hub = Copies.Hub(r.UInt());
                var pickup = Of.Get<ItemPickupBase>(r.UInt());
                var own = r.Bool();
                if (hub == null || pickup == null) return;
                var search = new Search(hub, pickup);
                Say(Judge(Patched.How(typeof(PickupSearchCompletor), nameof(PickupSearchCompletor.ValidateAny)), own, search.ValidateAny));
            });
        }
        /// <summary>A search that only asks what everybody asks first.</summary>
        private sealed class Search : PickupSearchCompletor
        {
            public Search(ReferenceHub hub, ItemPickupBase pickup) : base(hub, pickup, double.MaxValue) { }
            public override void Complete() { }
        }

        // ---- people -----------------------------------------------------------------------------------------------------------------------

        private static void People()
        {
            On(Point.Damage, () => Patched.In(typeof(DamageHandlerBase), "get_Damage") || Patched.In(typeof(DamageHandlerBase), nameof(StandardDamageHandler.ProcessDamage)), (ref P.Reader r) =>
            {
                var hub = Copies.Hub(r.UInt());
                var handler = Damages.Read(r.Bytes(), null) as StandardDamageHandler;
                var own = r.Float();
                if (hub == null || handler == null) return;
                handler.Damage = own;
                // The server did what is in there. A patch may come after it.
                if ((Patched.How(handler, nameof(StandardDamageHandler.ProcessDamage)) & Patched.Kind.After) != 0) Gate.Reaches(() => handler.ProcessDamage(hub));
                var amount = handler.Damage;
                Answer(w => w.Float(amount));
            });
            On(Point.Strangle, () => Patched.Is(typeof(Scp3114Strangle), nameof(Scp3114Strangle.ValidateTarget)), (ref P.Reader r) =>
            {
                var (hub, target, own) = (Copies.Hub(r.UInt()), Copies.Hub(r.UInt()), r.Bool());
                if (hub == null || target == null || !(hub.roleManager.CurrentRole is Scp3114Role role) || !role.SubroutineModule.TryGetSubroutine<Scp3114Strangle>(out var ability)) return;
                Say(Judge(Patched.How(ability, nameof(Scp3114Strangle.ValidateTarget)), own, () => ability.ValidateTarget(target)));
            });
            On(Point.Flashed, () => Patched.Is(typeof(FlashbangGrenade), nameof(FlashbangGrenade.ProcessPlayer)), (ref P.Reader r) =>
            {
                var grenade = Of.Get<FlashbangGrenade>(r.UInt());
                var hub = Copies.Hub(r.UInt());
                if (grenade != null && hub != null) Say(Gate.Reaches(() => grenade.ProcessPlayer(hub)));
            });
            On(Point.Terminated, () => Patched.Is(typeof(CassieScpTerminationAnnouncement), nameof(CassieScpTerminationAnnouncement.AnnounceScpTermination)), (ref P.Reader r) =>
            {
                var hub = Copies.Hub(r.UInt());
                var handler = Damages.Read(r.Bytes(), null);
                if (hub != null && handler != null) Say(Gate.Reaches(() => CassieScpTerminationAnnouncement.AnnounceScpTermination(hub, handler)));
            });
            On(Point.Achieved, () => Patched.Is(typeof(AchievementHandlerBase), nameof(AchievementHandlerBase.ServerAchieve)), (ref P.Reader r) =>
            {
                var connection = Copies.Hub(r.UInt())?.connectionToClient;
                var name = (AchievementName)r.Byte();
                if (connection != null) Around(() => AchievementHandlerBase.ServerAchieve(connection, name));
            });
            On(Point.Detonated, () => Patched.Is(typeof(AlphaWarheadController), nameof(AlphaWarheadController.CanBeDetonated)), (ref P.Reader r) =>
            {
                var hubs = new ReferenceHub[r.UInt()];
                for (var i = 0; i < hubs.Length; i++) hubs[i] = Copies.Hub(r.UInt());
                var hit = new bool[r.UInt()];
                for (var i = 0; i < hit.Length; i++) hit[i] = r.Bool();
                var how = Patched.How(typeof(AlphaWarheadController), nameof(AlphaWarheadController.CanBeDetonated));
                for (var i = 0; i < hit.Length; i++)
                    if (hubs[i] != null && hubs[i].roleManager.CurrentRole is IFpcRole role)
                    {
                        var at = role.FpcModule.Position;
                        hit[i] = Judge(how, hit[i], () => AlphaWarheadController.CanBeDetonated(at, false));
                    }
                Answer(w => { w.UInt((uint)hit.Length); foreach (var one in hit) w.Bool(one); });
            });
            On(Point.Footstep, () => Patched.Is(typeof(AnimatedCharacterModel), nameof(AnimatedCharacterModel.PlayFootstep)), (ref P.Reader r) =>
            {
                var hub = Copies.Hub(r.UInt());
                if (hub != null && hub.roleManager.CurrentRole is IFpcRole role && role.FpcModule.CharacterModelInstance is AnimatedCharacterModel model) Say(Gate.Reaches(model.PlayFootstep));
            });
            On(Point.VoiceSent, () => Patched.In(typeof(VoiceModuleBase), nameof(VoiceModuleBase.ValidateSend)), (ref P.Reader r) =>
            {
                var module = Voice(r.UInt());
                var (channel, own) = ((VoiceChatChannel)r.Byte(), (VoiceChatChannel)r.Byte());
                if (module == null) return;
                var said = Judge(Patched.How(module, nameof(VoiceModuleBase.ValidateSend)), own, () => module.ValidateSend(channel));
                Answer(w => w.Byte((byte)said));
            });
            On(Point.VoiceHeard, () => Patched.In(typeof(VoiceModuleBase), nameof(VoiceModuleBase.ValidateReceive)), (ref P.Reader r) =>
            {
                var module = Voice(r.UInt());
                var speaker = Copies.Hub(r.UInt());
                var (channel, own) = ((VoiceChatChannel)r.Byte(), (VoiceChatChannel)r.Byte());
                if (module == null || speaker == null) return;
                var said = Judge(Patched.How(module, nameof(VoiceModuleBase.ValidateReceive)), own, () => module.ValidateReceive(speaker, channel));
                Answer(w => w.Byte((byte)said));
            });
        }
        private static VoiceModuleBase Voice(uint player) => Copies.Hub(player) is ReferenceHub hub && hub.roleManager.CurrentRole is IVoiceRole role ? role.VoiceModule : null;

        // ---- the map ----------------------------------------------------------------------------------------------------------------------

        private static void Facility()
        {
            On(Point.Lockers, () => Patched.In(typeof(Locker), nameof(Locker.FillChamber)), (ref P.Reader r) =>
            {
                var locker = Of.Locker(new P.Locker(r.UInt())) as Locker;
                var chamber = Of.Chamber(locker, r.UInt());
                if (chamber != null) Say(Gate.Reaches(() => locker.FillChamber(chamber)));
            });
            On(Point.Deadman, () => Patched.Is(typeof(DeadmanSwitch), nameof(DeadmanSwitch.OnUpdate)), (ref P.Reader r) =>
            {
                // It counts down if this gets as far as it would with no time left.
                var left = DeadmanSwitch._countdownTimer;
                DeadmanSwitch._countdownTimer = -1;
                try { Say(Gate.Reaches(DeadmanSwitch.OnUpdate)); }
                finally { DeadmanSwitch._countdownTimer = left; }
            });
            On(Point.Unit, () => Patched.Is(typeof(NamingRulesManager), nameof(NamingRulesManager.ServerGenerateName)), (ref P.Reader r) =>
            {
                if (!NamingRulesManager.TryGetNamingRule(Team.FoundationForces, out var rule)) return;
                NamingRulesManager.ServerGenerateName(Team.FoundationForces, rule);
                Say(true);
            });
            On(Point.Hint, () => Patched.Is(typeof(Hints.HintDisplay), nameof(Hints.HintDisplay.Show)), (ref P.Reader r) =>
            {
                var hub = Copies.Hub(r.UInt());
                var bytes = r.Bytes();
                if (hub == null) return;
                using (var reader = NetworkReaderPool.Get(new ArraySegment<byte>(bytes, 2, bytes.Length - 2))) hub.hints.Show(reader.Read<Hints.HintMessage>().Content);
            });
            On(Point.Roles, () => Patched.All.Any(m => m.DeclaringType?.Namespace == typeof(RoleAssigner).Namespace && m.DeclaringType != typeof(ScpSpawnPreferences)) || Patched.In(typeof(PlayerRoles.PlayableScps.ISpawnableScp), "GetSpawnChance"), (ref P.Reader r) =>
            {
                // Plugins hear of the beginning and the end from the server.
                var (first, last) = (RoleAssigner.OnBeforePlayersSpawned, RoleAssigner.OnPlayersSpawned);
                (RoleAssigner.OnBeforePlayersSpawned, RoleAssigner.OnPlayersSpawned) = (null, null);
                try { RoleAssigner.OnRoundStarted(); }
                finally { (RoleAssigner.OnBeforePlayersSpawned, RoleAssigner.OnPlayersSpawned) = (first, last); }
                // What a plugin wrote into them counts, too.
                Shared.Compare(Shared.Round);
                Say(true);
            });
            On(Point.DoorOpens, () => Patched.Is(typeof(DoorPermissionsPolicy), nameof(DoorPermissionsPolicy.CheckPermissions)), (ref P.Reader r) =>
            {
                var hub = Copies.Hub(r.UInt());
                var door = Of.Door(new P.Door(r.UInt()));
                var own = r.Bool();
                if (hub == null || door == null) return;
                Say(Judge(Patched.How(typeof(DoorPermissionsPolicy), nameof(DoorPermissionsPolicy.CheckPermissions)), own, () => door.PermissionsPolicy.CheckPermissions(hub, door, out _)));
            });
        }
    }

    /// <summary>For how long an item cannot be used. The server keeps the time.</summary>
    internal static class Cooldowns
    {
        /// <summary>Whether somebody only wants to know which time a method sets.</summary>
        public static bool Watching;
        public static float Seen;
        public static void Set(UsableItem item, byte field, float seconds)
        {
            if (Watching) Seen = seconds; else Using.Set(item.ItemSerial, field, seconds);
        }
    }
    [On(typeof(UsableItem))]
    internal static class CooldownPatches
    {
        [Replace] static void ServerSetPersonalCooldown(UsableItem self, float timeSeconds) => Cooldowns.Set(self, Using.Personal, timeSeconds);
        [Replace] static void ServerSetGlobalItemCooldown(UsableItem self, float timeSeconds) => Cooldowns.Set(self, Using.Global, timeSeconds);
    }

#if !V14
    /// <summary>The server has moved those to the overwatch already who want to stay there.</summary>
    [On(typeof(PersistentOverwatchTracker))]
    internal static class OverwatchPatches { [Replace] static void SetOverwatches() { } }
#endif
    /// <summary>SCPs are stronger if there are too many of them, from the first one on.</summary>
    [On(typeof(RoleAssigner))]
    internal static class AssignerPatches
    {
        [Before] static void set_ScpsOverflowing(bool value) => Shared.Tell(Shared.Round, 0, 13, value ? 1 : 0);
        [Before] static void set_ScpOverflowMaxHsMultiplier(float value) => Shared.Tell(Shared.Round, 0, 14, value);
    }
}
