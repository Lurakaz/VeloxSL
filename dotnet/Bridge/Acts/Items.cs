// Items in inventories: giving and taking them, and what single items keep to themselves.
using System;
using System.Collections.Generic;
using InventorySystem;
using InventorySystem.Items;
using InventorySystem.Items.Autosync;
using InventorySystem.Items.Firearms;
using InventorySystem.Items.Firearms.Ammo;
using InventorySystem.Items.Firearms.Attachments;
using InventorySystem.Items.Firearms.Modules;
using InventorySystem.Items.Jailbird;
using InventorySystem.Items.MicroHID.Modules;
using InventorySystem.Items.Pickups;
using InventorySystem.Items.Radio;
using InventorySystem.Items.ThrowableProjectiles;
using InventorySystem.Items.ToggleableLights;
using InventorySystem.Items.Usables;
using InventorySystem.Items.Usables.Scp330;
using PlayerRoles.FirstPersonControl;
using VeloxSL.Bridge.Events;
using VeloxSL.Bridge.Game;
using VeloxSL.Bridge.Server;
using UnityEngine;
using P = Patina;

namespace VeloxSL.Bridge.Acts
{
    /// <summary>The numbers the server keeps for an item.</summary>
    internal static class Values
    {
        public const byte Magazine = 0, Chambered = 1, Cocked = 2, Bolt = 3, Code = 4, Light = 5, Battery = 6, Range = 7, Enabled = 8, Energy = 9, Broken = 10, Charges = 11, Damage = 12, Wear = 13,
            Phase = 14, Wind = 15, Mode = 16, Since = 17, Held = 18, Charging = 19, Worn = 20, Tier = 21, Experience = 22, Busy = 23, Firing = 24, Chambers = 25, Single = 26, Size = 27, Resurrects = 28, State = 29, Aim = 30;
        /// <summary>What plugins wrote while the game waited for an answer. It happens after that, but they want to read it at once.</summary>
        public static readonly Dictionary<(ushort Serial, byte Field), double> Soon = new Dictionary<(ushort, byte), double>();
        public static void Later(ushort serial, byte field, double value) { if (!Copies.Calm && !Handlers.Quiet) { Soon[(serial, field)] = value; Players.Promising = true; } }
        private static readonly double[] last = new double[32];
        private static ushort of;
        private static int version = -1;
        public static double Get(ushort serial, byte field, double otherwise = 0)
        {
            if (serial == 0) return otherwise;
            if (Soon.Count > 0 && Soon.TryGetValue((serial, field), out var soon)) return soon;
            if (of != serial || version != Native.Version)
            {
                (of, version) = (serial, Native.Version);
                for (var i = 0; i < last.Length; i++) last[i] = double.NaN;
                var w = P.Wire.Args();
                w.UInt(serial);
                var r = P.Wire.Ask(Native.Op.Item, w);
                for (var count = r.UInt(); count > 0; count--) { var at = r.Byte(); last[at & 31] = r.Double(); }
            }
            return double.IsNaN(last[field]) ? otherwise : last[field];
        }
        public static void Set(ushort serial, byte field, double value)
        {
            Later(serial, field, value);
            Act.Do(Act.SetItem, w => { w.UInt(serial); w.Byte(field); w.Double(value); });
        }
        /// <summary>The rounds in a magazine. If there is none, one is put in.</summary>
        public static void SetMagazine(ushort serial, int rounds)
        {
            rounds = Math.Max(0, rounds);
            Later(serial, Magazine, rounds + 1);
            Item(serial).Magazine = rounds;
        }
        public static P.Item Item(ushort serial) => new P.Item(serial);
        public static ushort Of(SubcomponentBase part) => part.Item != null ? part.Item.ItemSerial : (ushort)0;
    }

    [On(typeof(InventoryExtensions))]
    internal static class InventoryPatches
    {
        private static P.ItemType Kind(ItemType kind) => (P.ItemType)(int)kind;
        [Replace] static ItemBase ServerAddItem(Inventory inv, ItemType type, ItemAddReason addReason, ushort itemSerial, ItemPickupBase pickup)
        {
            var player = Of.To(inv._hub);
            if (player is null || Handlers.Quiet || !InventoryItemLoader.AvailableItems.TryGetValue(type, out var template)) return null;
            if (template.Category == ItemCategory.Ammo) { Players.SetAmmo(inv, type, Players.GetAmmo(inv, type) + 1); return null; }
            if (itemSerial == 0) itemSerial = ItemSerialGenerator.GenerateNext();
            Act.Do(Act.Give, w => { w.UInt(player.Id); w.UInt(itemSerial); w.Byte((byte)(sbyte)(int)type); w.Byte((byte)addReason); w.UInt(pickup == null ? 0 : pickup.netId); });
            // During an event it comes later, but plugins expect it to be there.
            return Players.Item(itemSerial) ?? Players.Expect(inv._hub, itemSerial, type, addReason);
        }
        [Replace] static void ServerRemoveItem(Inventory inv, ushort itemSerial, ItemPickupBase ipb) => Values.Item(itemSerial).Remove();
        [Replace] static ItemPickupBase ServerDropItem(Inventory inv, ushort itemSerial) => Drop(itemSerial);
        public static ItemPickupBase Drop(ushort serial)
        {
            Values.Item(serial).Drop();
            return Pickups.With(serial);
        }
#if V14
        [Replace] static void ServerDropEverything(Inventory inv) => ServerDropEverything(inv, null);
#endif
        [Replace, Newer] static void ServerDropEverything(Inventory inv, List<ItemPickupBase> spawnedPickups)
        {
            if (!(Of.To(inv._hub) is P.Player player)) return;
            var before = new HashSet<ItemPickupBase>(Pickups.All);
            player.DropEverything();
            if (spawnedPickups == null) return;
            foreach (var pickup in Pickups.All) if (pickup != null && !before.Contains(pickup)) spawnedPickups.Add(pickup);
        }
        [Replace] static List<AmmoPickup> ServerDropAmmo(Inventory inv, ItemType ammoType, ushort amount, bool checkMinimals)
        {
            var dropped = new List<AmmoPickup>();
            if (!(Of.To(inv._hub) is P.Player player)) return dropped;
            var before = new HashSet<ItemPickupBase>(Pickups.All);
            player.DropAmmo(Kind(ammoType), amount);
            foreach (var pickup in Pickups.All) if (pickup is AmmoPickup ammo && !before.Contains(ammo)) dropped.Add(ammo);
            return dropped;
        }
        [Replace] static ushort GetCurAmmo(Inventory inv, ItemType ammoType) => Players.GetAmmo(inv, ammoType);
        [Replace] static void ServerSetAmmo(Inventory inv, ItemType ammoType, int amount) => Players.SetAmmo(inv, ammoType, amount);
        [Replace] static void ServerAddAmmo(Inventory inv, ItemType ammoType, int amountToAdd) => Players.SetAmmo(inv, ammoType, Players.GetAmmo(inv, ammoType) + amountToAdd);
        [Replace] static Scp330Bag GrantCandy(ReferenceHub hub, CandyKindID candyId, ItemAddReason itemAddReason)
        {
            Of.To(hub)?.GiveCandy((P.Candy)(int)candyId);
            return Scp330Bag.TryGetBag(hub, out var bag) ? bag : null;
        }
    }
    [On(typeof(ItemBase))]
    internal static class ItemBasePatches
    {
        [Replace] static ItemPickupBase ServerDropItem(ItemBase self, bool spawn)
        {
            if (spawn || self.PickupDropModel == null) return InventoryPatches.Drop(self.ItemSerial);
            // Nobody sees this one unless whoever wanted it spawns it.
            var made = InventoryExtensions.ServerCreatePickup(self.OwnerInventory, self, new PickupSyncInfo(self.ItemTypeId, self.Weight, self.ItemSerial, false), false);
            made.PreviousOwner = new Footprinting.Footprint(self.Owner);
            self.OwnerInventory.ServerRemoveItem(self.ItemSerial, made);
            return made;
        }
    }
    [On(typeof(Inventory))]
    internal static class SelectPatches
    {
        [Replace] static void ServerSelectItem(Inventory self, ushort itemSerial) => Of.To(self._hub)?.Hold(itemSerial == 0 ? null : Values.Item(itemSerial));
        [Replace, Newer] static void ServerDropItem(Inventory self, ushort itemSerial, bool isThrowing) => Values.Item(itemSerial).Drop();

        // What the items of a player do to how he walks. The game adds it up in every frame, here only when somebody asks.
        [Before] static void get_StaminaUsageMultiplier(Inventory self) => AddUp(self);
        [Before] static void get_SprintingDisabled(Inventory self) => AddUp(self);
        [Before] static void get_MovementSpeedMultiplier(Inventory self) => AddUp(self);
        [Before] static void get_MovementSpeedLimit(Inventory self) => AddUp(self);
        [Before] static void get_SprintSpeedMultiplier(Inventory self) => AddUp(self);
        private static void AddUp(Inventory self)
        {
            float stamina = 1, limit = float.MaxValue, speed = 1, sprint = 1;
            var tired = false;
            foreach (var item in self.UserInventory.Items.Values)
            {
                if (item == null) continue;
                var moves = item.GetMobilityController();
                if (moves is IStaminaModifier worn && worn.StaminaModifierActive) { stamina *= worn.StaminaUsageMultiplier; tired |= worn.SprintingDisabled; }
                if (moves is IMovementSpeedModifier heavy && heavy.MovementModifierActive) { limit = Mathf.Min(limit, heavy.MovementSpeedLimit); speed *= heavy.MovementSpeedMultiplier; }
                if (moves is ISprintSpeedModifier fast && fast.SprintModifierActive) sprint *= fast.SprintSpeedMultiplier;
            }
            (self._staminaModifier, self._movementLimiter, self._movementMultiplier, self._sprintMultiplier, self._sprintingDisabled) = (stamina, limit, speed, sprint, tired);
        }
    }
    [On(typeof(ItemSerialGenerator))]
    internal static class SerialPatches
    {
        [Replace] static ushort GenerateNext() => (ushort)P.Server.NextSerial;
    }

    // Weapons.
    [On(typeof(MagazineModule))]
    internal static class MagazinePatches
    {
        [Replace] static int get_AmmoStored(MagazineModule self) => Math.Max(0, (int)Values.Get(Values.Of(self), Values.Magazine) - 1);
        [Replace] static void set_AmmoStored(MagazineModule self, int value) => Values.SetMagazine(Values.Of(self), value);
        [Replace] static bool get_MagazineInserted(MagazineModule self) => Values.Get(Values.Of(self), Values.Magazine) > 0;
        [Replace] static bool GetMagazineInserted(ushort serial) => Values.Get(serial, Values.Magazine) > 0;
        [Replace] static int get_AmmoMax(MagazineModule self) => Size(self, self._defaultCapacity);
        /// <summary>How many rounds go into a firearm. The server knows that, unless patches say what its attachments do.</summary>
        public static int Size(FirearmSubcomponentBase part, int plain) =>
            part.Firearm != null && (Tuned.Fitted() || part is MagazineModule magazine && Tuned.Resized(magazine)) ? plain + (int)part.Firearm.AttachmentsValue(AttachmentParam.MagazineCapacityModifier) : (int)Values.Get(Values.Of(part), Values.Size);
        [Replace] static void ServerModifyAmmo(MagazineModule self, int amt) => self.AmmoStored += amt;
        [Replace] static void ServerSetInstanceAmmo(MagazineModule self, ushort serial, int amount) => Values.SetMagazine(serial, amount);
        [Replace] static int GetAmmoStoredForSerial(MagazineModule self, ushort serial) => Math.Max(0, (int)Values.Get(serial, Values.Magazine) - 1);
        [Replace] static void ServerInsertEmptyMagazine(MagazineModule self) => Values.SetMagazine(Values.Of(self), 0);
        [Replace] static void ServerRemoveMagazine(MagazineModule self) => Values.Set(Values.Of(self), Values.Magazine, 0);
        /// <summary>What somebody wrote into the game's own list goes out with this.</summary>
        [Replace] static void ServerResyncData(MagazineModule self)
        {
            foreach (var pair in MagazineModule.SyncData)
                if (pair.Value > 0) Values.SetMagazine(pair.Key, pair.Value - 1);
                else Values.Set(pair.Key, Values.Magazine, 0);
            MagazineModule.SyncData.Clear();
        }
    }
    /// <summary>What a held weapon can be made to do.</summary>
    internal static class Working
    {
        public const byte Spin = 0, Pump = 1, Reload = 2, Unload = 3;
        public static bool Begin(SubcomponentBase part, byte what, int shots = 0) => Values.Of(part) != 0 && Act.DoBool(Act.WorkGun, w => { w.UInt(Values.Of(part)); w.Byte(what); w.Byte((byte)Mathf.Clamp(shots, 0, 255)); });
    }
    /// <summary>The game keeps the chambers of a revolver in a list by the serial, and plugins change what is in it.</summary>
    [On(typeof(CylinderAmmoModule))]
    internal static class CylinderPatches
    {
        /// <summary>What the server said last.</summary>
        private static readonly Dictionary<ushort, uint> known = new Dictionary<ushort, uint>();
        private static uint Sum(CylinderAmmoModule.Chamber[] chambers)
        {
            var sum = 0u;
            for (var i = 0; i < chambers.Length && i < 16; i++) sum |= ((uint)chambers[i].ServerSyncState & 3) << 2 * i;
            return sum;
        }
        [Replace] static CylinderAmmoModule.Chamber[] GetChambersArrayForSerial(ushort serial, int minLength)
        {
            CylinderAmmoModule.ChambersCache.TryGetValue(serial, out var chambers);
            if (chambers == null || chambers.Length < minLength)
            {
                var had = chambers?.Length ?? 0;
                Array.Resize(ref chambers, minLength);
                for (var i = had; i < minLength; i++) chambers[i] = new CylinderAmmoModule.Chamber();
                CylinderAmmoModule.ChambersCache[serial] = chambers;
                known.Remove(serial);
            }
            var now = Values.Get(serial, Values.Chambers, -1);
            if (now < 0 || known.TryGetValue(serial, out var last) && last == now) return chambers;
            known[serial] = (uint)now;
            for (var i = 0; i < chambers.Length; i++) chambers[i].ServerSyncState = (CylinderAmmoModule.ChamberState)(i < 16 ? (uint)now >> 2 * i & 3 : 0);
            return chambers;
        }
        [Replace] static int get_AmmoMax(CylinderAmmoModule self) => MagazinePatches.Size(self, self._defaultCapacity);
        [Replace] static void ServerResync(CylinderAmmoModule self)
        {
            if (Values.Of(self) is var serial && serial != 0 && CylinderAmmoModule.ChambersCache.TryGetValue(serial, out var chambers)) Values.Set(serial, Values.Chambers, Sum(chambers));
        }
        [Replace] static void ServerModifyAmmo(CylinderAmmoModule self, int amt)
        {
            self.ModifyAmmo(amt);
            ServerResync(self);
        }
        [Replace] static void RotateCylinder(CylinderAmmoModule self, int rotations)
        {
            var chambers = self.Chambers.ToArray();
            if (chambers.Length == 0) return;
            var before = Array.ConvertAll(chambers, c => c.ServerSyncState);
            for (var i = 0; i < chambers.Length; i++) chambers[i].ServerSyncState = before[((i + rotations) % chambers.Length + chambers.Length) % chambers.Length];
            ServerResync(self);
        }
        [Replace] static void UnloadAllChambers(CylinderAmmoModule self)
        {
            var loaded = self.AmmoStored;
            foreach (var chamber in self.Chambers.ToArray()) chamber.ServerSyncState = CylinderAmmoModule.ChamberState.Empty;
            ServerResync(self);
            if (self.Firearm != null && self.Firearm.HasOwner) self.Firearm.OwnerInventory.ServerAddAmmo(self.AmmoType, loaded);
        }
    }
    [On(typeof(RevolverRouletteModule))]
    internal static class RoulettePatches { [Replace] static bool ServerTrySpin(RevolverRouletteModule self) => Working.Begin(self, Working.Spin); }
    [On(typeof(AnimatorReloaderModuleBase))]
    internal static class ReloadPatches
    {
        [Replace] static bool get_IsReloading(AnimatorReloaderModuleBase self) => ((int)Values.Get(Values.Of(self), Values.Busy) & 1) != 0;
        [Replace] static bool get_IsUnloading(AnimatorReloaderModuleBase self) => ((int)Values.Get(Values.Of(self), Values.Busy) & 2) != 0;
        [Replace] static bool GetDisplayReloadingOrUnloading(AnimatorReloaderModuleBase self, ushort serial) => Values.Get(serial, Values.Busy) != 0;
        [Replace] static bool ServerTryReload(AnimatorReloaderModuleBase self) => Working.Begin(self, Working.Reload);
        [Replace] static bool ServerTryUnload(AnimatorReloaderModuleBase self) => Working.Begin(self, Working.Unload);
    }
    /// <summary>What the modules of a weapon say about themselves.</summary>
    internal static class Saying
    {
        private const int Ready = 1, Acting = 2, Spinning = 4, Aiming = 8, Inspecting = 16;
        private static bool Says(SubcomponentBase part, int what) => Says(Values.Of(part), what);
        private static bool Says(ushort serial, int what) => ((int)Values.Get(serial, Values.State) & what) != 0;
        [On(typeof(EventBasedEquipperModule))]
        internal static class EquipperPatches { [Replace] static bool get_IsEquipped(EventBasedEquipperModule self) => Says(self, Ready); }
        [On(typeof(AutomaticActionModule))]
        internal static class AutomaticPatches { [Replace] static bool get_IsBusy(AutomaticActionModule self) => Says(self, Acting); }
        [On(typeof(PumpActionModule))]
        internal static class PumpPatches { [Replace] static bool get_IsBusy(PumpActionModule self) => Says(self, Acting); }
        [On(typeof(DoubleActionModule))]
        internal static class DoublePatches { [Replace] static bool get_IsBusy(DoubleActionModule self) => Says(self, Acting); }
        [On(typeof(RevolverRouletteModule))]
        internal static class SpinPatches { [Replace] static bool get_IsBusy(RevolverRouletteModule self) => Says(self, Spinning); }
        [On(typeof(SimpleInspectorModule))]
        internal static class InspectorPatches { [Replace] static bool get_DisplayInspecting(SimpleInspectorModule self) => Says(self, Inspecting); }
        [On(typeof(LinearAdsModule))]
        internal static class AimPatches
        {
            [Replace] static bool GetAdsTargetForSerial(ushort serial) => Says(serial, Aiming);
            [Replace] static float GetAdsAmountForSerial(ushort serial) => (float)Values.Get(serial, Values.Aim);
        }
    }
    [On(typeof(DisruptorActionModule))]
    internal static class DisruptorPatches
    {
        [Replace] static DisruptorActionModule.FiringState get_CurFiringState(DisruptorActionModule self) => (DisruptorActionModule.FiringState)(int)Values.Get(Values.Of(self), Values.Firing);
        [Replace] static bool GetDisplayReloadingOrUnloading(DisruptorActionModule self, ushort serial) => Values.Get(serial, Values.Busy) != 0;
    }
    [On(typeof(DisruptorModeSelector))]
    internal static class DisruptorModePatches { [Replace] static bool get_SingleShotSelected(DisruptorModeSelector self) => Values.Get(Values.Of(self), Values.Single) != 0; }
    [On(typeof(InventorySystem.Items.Firearms.Modules.Scp127.Scp127TierManagerModule))]
    internal static class TierPatches
    {
        private static InventorySystem.Items.Firearms.Modules.Scp127.Scp127Tier Of(ushort serial) => (InventorySystem.Items.Firearms.Modules.Scp127.Scp127Tier)(int)Values.Get(serial, Values.Tier);
        [Replace] static InventorySystem.Items.Firearms.Modules.Scp127.Scp127Tier GetTierForItem(ItemBase item) => Of(item.ItemSerial);
        [Replace] static float get_ServerExp(InventorySystem.Items.Firearms.Modules.Scp127.Scp127TierManagerModule self) => (float)Values.Get(Values.Of(self), Values.Experience);
        [Replace] static void ServerSetStats(InventorySystem.Items.Firearms.Modules.Scp127.Scp127TierManagerModule self, float exp) => Values.Set(Values.Of(self), Values.Experience, exp);
        [Replace] static void GetTierAndProgressForItem(ItemBase item, out InventorySystem.Items.Firearms.Modules.Scp127.Scp127Tier tier, out float progress)
        {
            tier = Of(item.ItemSerial);
            progress = item is Firearm firearm && firearm.TryGetModule<InventorySystem.Items.Firearms.Modules.Scp127.Scp127TierManagerModule>(out var module) ? module.GetProgress(tier, module.ServerExp) : 0;
        }
    }
    [On(typeof(AutomaticActionModule))]
    internal static class ActionPatches
    {
        [Replace] static int get_AmmoStored(AutomaticActionModule self) => (int)Values.Get(Values.Of(self), Values.Chambered);
        [Replace] static void set_AmmoStored(AutomaticActionModule self, int value) => Values.Set(Values.Of(self), Values.Chambered, value);
        [Replace] static bool get_Cocked(AutomaticActionModule self) => Values.Get(Values.Of(self), Values.Cocked) != 0;
        [Replace] static void set_Cocked(AutomaticActionModule self, bool value) => Values.Set(Values.Of(self), Values.Cocked, value ? 1 : 0);
        [Replace] static bool get_BoltLocked(AutomaticActionModule self) => Values.Get(Values.Of(self), Values.Bolt) != 0;
        [Replace] static void set_BoltLocked(AutomaticActionModule self, bool value) => Values.Set(Values.Of(self), Values.Bolt, value ? 1 : 0);
        [Replace] static int GetAmmoStoredForSerial(AutomaticActionModule self, ushort serial) => (int)Values.Get(serial, Values.Chambered);
        [Replace] static void ServerResync(AutomaticActionModule self) { }
        [Replace] static void ServerShoot(AutomaticActionModule self, ReferenceHub primaryTarget)
        {
            var serial = Values.Of(self);
            if (serial == 0) return;
            Act.Do(Act.Shoot, w => { w.UInt(serial); var target = Of.To(primaryTarget); w.Bool(target is object); if (target is object) w.UInt(target.Id); });
        }
    }
    [On(typeof(PumpActionModule))]
    internal static class PumpPatches
    {
        [Replace] static int get_SyncChambered(PumpActionModule self) => (int)Values.Get(Values.Of(self), Values.Chambered);
        [Replace] static void set_SyncChambered(PumpActionModule self, int value) => Values.Set(Values.Of(self), Values.Chambered, value);
        [Replace] static int GetAmmoStoredForSerial(PumpActionModule self, ushort serial) => (int)Values.Get(serial, Values.Chambered);
        [Replace] static int get_SyncCocked(PumpActionModule self) => (int)Values.Get(Values.Of(self), Values.Cocked);
        [Replace] static void set_SyncCocked(PumpActionModule self, int value) => Values.Set(Values.Of(self), Values.Cocked, value);
        [Replace] static void ServerResync(PumpActionModule self) { }
        [Replace] static void SchedulePumping(PumpActionModule self, int shotsFired) => Working.Begin(self, Working.Pump, shotsFired);
    }
    [On(typeof(DoubleActionModule))]
    internal static class HammerPatches
    {
        [Replace] static bool get_Cocked(DoubleActionModule self) => Values.Get(Values.Of(self), Values.Cocked) != 0;
        [Replace] static void set_Cocked(DoubleActionModule self, bool value) => Values.Set(Values.Of(self), Values.Cocked, value ? 1 : 0);
        [Replace] static bool GetCocked(ushort serial) => Values.Get(serial, Values.Cocked) != 0;
    }
    /// <summary>LabAPI and plugins change the attachments of a weapon and then tell the clients.</summary>
    [On(typeof(FlashlightAttachment))]
    internal static class TorchPatches
    {
        [Replace] static bool get_IsEmittingLight(FlashlightAttachment self) => self.IsEnabled && Values.Get(Values.Of(self), Values.Light) != 0;
        [Replace] static bool GetEnabled(ushort serial) => Values.Get(serial, Values.Light, 1) != 0;
        [Replace] static void ServerSendStatus(FlashlightAttachment self, bool status) => Values.Set(Values.Of(self), Values.Light, status ? 1 : 0);
    }

    // Other items.
    [On(typeof(RadioItem))]
    internal static class RadioPatches
    {
        [Replace] static byte get_BatteryPercent(RadioItem self) => (byte)Mathf.RoundToInt((float)Values.Get(self.ItemSerial, Values.Battery, self._battery * 100));
        [Replace] static void set_BatteryPercent(RadioItem self, byte value)
        {
            Values.Later(self.ItemSerial, Values.Battery, value);
            Values.Item(self.ItemSerial).Battery = value;
        }
        [Replace] static bool get_IsUsable(RadioItem self) => Values.Get(self.ItemSerial, Values.Enabled) != 0 && Values.Get(self.ItemSerial, Values.Battery) > 0;
        [Replace] static RadioMessages.RadioRangeLevel get_RangeLevel(RadioItem self) => (RadioMessages.RadioRangeLevel)(sbyte)Values.Get(self.ItemSerial, Values.Range, 1);
    }
    [On(typeof(ToggleableLightItemBase))]
    internal static class LightPatches
    {
        [Replace] static bool get_IsEmittingLight(ToggleableLightItemBase self) => Values.Get(self.ItemSerial, Values.Light) != 0;
        [Replace] static void set_IsEmittingLight(ToggleableLightItemBase self, bool value) => Values.Set(self.ItemSerial, Values.Light, value ? 1 : 0);
    }
    [On(typeof(EnergyManagerModule))]
    internal static class EnergyPatches
    {
        // A new one is full.
        [Replace] static float GetEnergy(ushort serial) => (float)Values.Get(serial, Values.Energy, 1);
        [Replace] static float get_Energy(EnergyManagerModule self) => (float)Values.Get(Values.Of(self), Values.Energy, 1);
        [Replace] static void ServerSetEnergy(EnergyManagerModule self, ushort serial, float amount) => Values.Set(serial, Values.Energy, amount);
    }
    [On(typeof(BrokenSyncModule))]
    internal static class BrokenPatches
    {
        [Replace] static bool GetBroken(ushort serial) => Values.Get(serial, Values.Broken) != 0;
        [Replace] static void ServerSetBroken(BrokenSyncModule self, ushort serial, bool broken) => Values.Set(serial, Values.Broken, broken ? 1 : 0);
    }
    [On(typeof(CycleController))]
    internal static class CyclePatches
    {
        [Replace] static MicroHidPhase get_Phase(CycleController self) => (MicroHidPhase)(int)Values.Get(self.Serial, Values.Phase);
        [Replace] static void set_Phase(CycleController self, MicroHidPhase value) => Values.Set(self.Serial, Values.Phase, (int)value);
        [Replace] static MicroHidFiringMode get_LastFiringMode(CycleController self) => (MicroHidFiringMode)(int)Values.Get(self.Serial, Values.Mode);
        [Replace] static void set_LastFiringMode(CycleController self, MicroHidFiringMode value) => Values.Set(self.Serial, Values.Mode, (int)value);
        [Replace] static float get_ServerWindUpProgress(CycleController self) => (float)Values.Get(self.Serial, Values.Wind);
        [Replace] static void set_ServerWindUpProgress(CycleController self, float value) => Values.Set(self.Serial, Values.Wind, Mathf.Clamp01(value));
        [Replace] static bool TryGetElapsed(CycleController self, MicroHidPhase phase, out float elapsed)
        {
            var there = phase == self.Phase && Values.Get(self.Serial, Values.Since, -1) >= 0;
            elapsed = there ? (float)(Mirror.NetworkTime.time - Values.Get(self.Serial, Values.Since)) : 0;
            return there;
        }
    }
    [On(typeof(InputSyncModule))]
    internal static class TriggerPatches
    {
        [Replace] static bool get_Primary(InputSyncModule self) => ((int)Values.Get(Values.Of(self), Values.Held) & 1) != 0;
        [Replace] static bool get_Secondary(InputSyncModule self) => ((int)Values.Get(Values.Of(self), Values.Held) & 2) != 0;
    }
    [On(typeof(Scp268))]
    internal static class CapPatches
    {
        [Replace] static bool get_IsWorn(Scp268 self) => Values.Get(self.ItemSerial, Values.Worn) != 0;
        [Replace] static void set_IsWorn(Scp268 self, bool value) => Values.Set(self.ItemSerial, Values.Worn, value ? 1 : 0);
        [Before] static bool ServerOnUsingCompleted(Scp268 self)
        {
            if (Cooldowns.Watching) return true;
            Using.Finish(self);
            return false;
        }
    }
    [On(typeof(InventorySystem.Items.Usables.Scp1344.Scp1344Item))]
    internal static class GogglesPatches
    {
        [Replace] static InventorySystem.Items.Usables.Scp1344.Scp1344Status get_Status(InventorySystem.Items.Usables.Scp1344.Scp1344Item self) => (InventorySystem.Items.Usables.Scp1344.Scp1344Status)(int)Values.Get(self.ItemSerial, Values.Worn);
        [Replace] static void set_Status(InventorySystem.Items.Usables.Scp1344.Scp1344Item self, InventorySystem.Items.Usables.Scp1344.Scp1344Status value) => Values.Set(self.ItemSerial, Values.Worn, (int)value);
        [Replace] static void ServerOnUsingCompleted(InventorySystem.Items.Usables.Scp1344.Scp1344Item self) => Using.Finish(self);
    }
    [On(typeof(JailbirdItem))]
    internal static class JailbirdPatches
    {
        [Replace] static int get_TotalChargesPerformed(JailbirdItem self) => (int)Values.Get(self.ItemSerial, Values.Charges);
        [Replace] static void set_TotalChargesPerformed(JailbirdItem self, int value) => Values.Set(self.ItemSerial, Values.Charges, value);
        [Replace] static float get_TotalMeleeDamageDealt(JailbirdItem self) => (float)Values.Get(self.ItemSerial, Values.Damage);
        [Replace] static void set_TotalMeleeDamageDealt(JailbirdItem self, float value) => Values.Set(self.ItemSerial, Values.Damage, value);
        [Replace] static void ServerReset(JailbirdItem self) { Values.Set(self.ItemSerial, Values.Charges, 0); Values.Set(self.ItemSerial, Values.Damage, 0); }
        [Replace] static bool get_MovementOverrideActive(JailbirdItem self) => Values.Get(self.ItemSerial, Values.Charging) != 0;
    }
    [On(typeof(LabApi.Features.Wrappers.JailbirdItem))]
    internal static class JailbirdWrapperPatches { [Replace] static JailbirdWearState get_WearState(LabApi.Features.Wrappers.JailbirdItem self) => (JailbirdWearState)(int)Values.Get(self.Serial, Values.Wear); }
    [On(typeof(Scp330Bag))]
    internal static class BagPatches
    {
        /// <summary>The list plugins get to see, and what the server had in the bag when it was told last.</summary>
        private sealed class Shown
        {
            public readonly List<CandyKindID> List = new List<CandyKindID>();
            public CandyKindID[] Known = new CandyKindID[0];
            public bool Changed { get { if (List.Count != Known.Length) return true; for (var i = 0; i < Known.Length; i++) if (List[i] != Known[i]) return true; return false; } }
        }
        private static readonly Dictionary<ushort, Shown> shown = new Dictionary<ushort, Shown>();
        /// <summary>Plugins change this list and refresh the bag afterwards. What they changed stays until then.</summary>
        [Replace] static List<CandyKindID> get_Candies(Scp330Bag self)
        {
            if (!shown.TryGetValue(self.ItemSerial, out var bag)) shown[self.ItemSerial] = bag = new Shown();
            if (self.ItemSerial == 0 || bag.Changed) return bag.List;
            bag.List.Clear();
            foreach (var candy in Values.Item(self.ItemSerial).Candies) bag.List.Add((CandyKindID)(int)candy);
            bag.Known = bag.List.ToArray();
            return bag.List;
        }
        private static void Put(Scp330Bag self, List<CandyKindID> value)
        {
            if (shown.TryGetValue(self.ItemSerial, out var bag)) { bag.Known = value.ToArray(); if (!ReferenceEquals(bag.List, value)) { bag.List.Clear(); bag.List.AddRange(value); } }
            Values.Item(self.ItemSerial).Candies = value.ConvertAll(c => (P.Candy)(int)c);
        }
        [Replace] static void set_Candies(Scp330Bag self, List<CandyKindID> value) => Put(self, value);
        [Replace] static void ServerRefreshBag(Scp330Bag self) { if (shown.TryGetValue(self.ItemSerial, out var bag)) Put(self, bag.List); }
        [Replace] static bool TryAddSpecific(Scp330Bag self, CandyKindID kind)
        {
            var list = self.Candies;
            if (list.Count >= Scp330Bag.MaxCandies) return false;
            list.Add(kind);
            Put(self, list);
            return true;
        }
        [Replace] static CandyKindID TryRemove(Scp330Bag self, int index)
        {
            var list = self.Candies;
            if (index < 0 || index >= list.Count) return CandyKindID.None;
            var kind = list[index];
            list.RemoveAt(index);
            Put(self, list);
            return kind;
        }
        [Replace] static void AddSimpleRegeneration(ReferenceHub hub, float rate, float duration) => Of.To(hub)?.Regenerate(rate, duration);
    }

    /// <summary>Numbers of weapons plugins change: how hard, how far, how fast and how exactly they shoot.</summary>
    internal static class Tuning
    {
        public static void Tell(InventorySystem.Items.Firearms.FirearmSubcomponentBase part, byte which, float value)
        {
            // Those of the game's own templates and of weapons on the floor are not in use.
            if (part.Firearm is InventorySystem.Items.Firearms.Firearm gun && gun != null && gun.HasOwner && gun.ItemSerial != 0) Act.Do(Act.TuneGun, w => { w.UInt(gun.ItemSerial); w.Byte(which); w.Float(value); });
        }
    }
    [On(typeof(InventorySystem.Items.Firearms.Modules.HitscanHitregModuleBase))]
    internal static class HitscanPatches
    {
        [Before] static void set_BaseDamage(InventorySystem.Items.Firearms.Modules.HitscanHitregModuleBase self, float value) => Tuning.Tell(self, 0, value);
        [Before] static void set_BasePenetration(InventorySystem.Items.Firearms.Modules.HitscanHitregModuleBase self, float value) => Tuning.Tell(self, 1, value);
        [Before] static void set_FullDamageDistance(InventorySystem.Items.Firearms.Modules.HitscanHitregModuleBase self, float value) => Tuning.Tell(self, 2, value);
        [Before] static void set_DamageFalloffDistance(InventorySystem.Items.Firearms.Modules.HitscanHitregModuleBase self, float value) => Tuning.Tell(self, 3, value);
        [Before] static void set_BaseBulletInaccuracy(InventorySystem.Items.Firearms.Modules.HitscanHitregModuleBase self, float value) => Tuning.Tell(self, 4, value);
    }
    [On(typeof(InventorySystem.Items.Firearms.Modules.AutomaticActionModule))]
    internal static class RatePatches
    {
        [Before] static void set_BaseFireRate(InventorySystem.Items.Firearms.Modules.AutomaticActionModule self, float value) => Tuning.Tell(self, 5, value);
    }
    /// <summary>How items are used. The server keeps the time and does what they do.</summary>
    internal static class Using
    {
        public const byte Personal = 1, Global = 2, Duration = 3;
        private const byte Finished = 2;
        public static double Get(ushort serial, byte field) => serial == 0 ? 0 : Shared.Ask(Shared.Use, serial, field);
        public static void Set(ushort serial, byte field, double value) { if (serial != 0) Shared.Tell(Shared.Use, serial, field, value); }
        public static void Do(ushort serial, byte what) => Act.Do(Act.UseItem, w => { w.UInt(serial); w.Byte(what); });
        public static void Finish(UsableItem item) { if (item.ItemSerial != 0) Do(item.ItemSerial, Finished); }
    }
    [On(typeof(UsableItemsController))]
    internal static class UsingPatches
    {
        [Replace] static void ServerEmulateMessage(ushort serial, StatusMessage.StatusType status) => Using.Do(serial, (byte)status);
        /// <summary>With the item somebody is using right now.</summary>
        [Replace] static PlayerHandler GetHandler(ReferenceHub ply)
        {
            if (!UsableItemsController.Handlers.TryGetValue(ply, out var handler)) UsableItemsController.Handlers.Add(ply, handler = new PlayerHandler());
            var held = ply.inventory.CurInstance as UsableItem;
            if (held == null || Using.Get(held.ItemSerial, 0) == 0) handler.CurrentUsable = CurrentlyUsedItem.None;
            else if (handler.CurrentUsable.ItemSerial != held.ItemSerial) handler.CurrentUsable = new CurrentlyUsedItem(held, held.ItemSerial, Time.timeSinceLevelLoad);
            return handler;
        }
    }
    /// <summary>Healing over time that a plugin puts on somebody's list itself.</summary>
    internal static class Healing
    {
        private static readonly Dictionary<PlayerHandler, int> lives = new Dictionary<PlayerHandler, int>();
        private static readonly List<KeyValuePair<ReferenceHub, PlayerHandler>> now = new List<KeyValuePair<ReferenceHub, PlayerHandler>>();
        public static void Frame()
        {
            foreach (var pair in UsableItemsController.Handlers)
                if (pair.Value.ActiveRegenerations.Count > 0) now.Add(pair);
            if (now.Count == 0) { if (lives.Count > 0) lives.Clear(); return; }
            foreach (var pair in now)
            {
                var (hub, handler) = (pair.Key, pair.Value);
                var list = handler.ActiveRegenerations;
                var life = hub == null ? -1 : hub.roleManager.CurrentRole.UniqueLifeIdentifier;
                if (!lives.TryGetValue(handler, out var before)) lives[handler] = before = life;
                // Whoever gets another role begins anew.
                if (hub == null || life != before) { list.Clear(); lives.Remove(handler); continue; }
                var health = hub.playerStats.GetModule<PlayerStatsSystem.HealthStat>();
                for (var i = list.Count - 1; i >= 0; i--)
                {
                    list[i].GetValue(out var done, out var points);
                    if (points != 0) health.ServerHeal(points);
                    if (done) list.RemoveAt(i);
                }
                if (list.Count == 0) lives.Remove(handler);
            }
            now.Clear();
        }
    }
    [On(typeof(Consumable))] internal static class ConsumablePatches { [Replace] static void ServerOnUsingCompleted(Consumable self) => Using.Finish(self); }
    [On(typeof(InventorySystem.Items.Usables.Scp1576.Scp1576Item))] internal static class PhonographPatches { [Replace] static void ServerOnUsingCompleted(InventorySystem.Items.Usables.Scp1576.Scp1576Item self) => Using.Finish(self); }
    [On(typeof(InventorySystem.Items.Usables.Scp244.Scp244Item))] internal static class VasePatches { [Replace] static void ServerOnUsingCompleted(InventorySystem.Items.Usables.Scp244.Scp244Item self) => Using.Finish(self); }
    [On(typeof(Scp330Bag))] internal static class BagUsePatches { [Replace] static void ServerOnUsingCompleted(Scp330Bag self) => Using.Finish(self); }
    [On(typeof(LabApi.Features.Wrappers.UsableItem))]
    internal static class UsableWrapperPatches
    {
        [Replace] static bool get_IsUsing(LabApi.Features.Wrappers.UsableItem self) => self.Base.IsUsing = Using.Get(self.Serial, 0) != 0;
        [Replace] static float get_GlobalCooldownDuration(LabApi.Features.Wrappers.UsableItem self) => (float)Using.Get(self.Serial, Using.Global);
        [Replace] static void set_GlobalCooldownDuration(LabApi.Features.Wrappers.UsableItem self, float value) => Using.Set(self.Serial, Using.Global, value);
        [Replace] static float get_PersonalCooldownDuration(LabApi.Features.Wrappers.UsableItem self) => (float)Using.Get(self.Serial, Using.Personal);
        [Replace] static void set_PersonalCooldownDuration(LabApi.Features.Wrappers.UsableItem self, float value) => Using.Set(self.Serial, Using.Personal, value);
        [Before] static void set_UseDuration(LabApi.Features.Wrappers.UsableItem self, float value) => Using.Set(self.Serial, Using.Duration, value);
    }
}
