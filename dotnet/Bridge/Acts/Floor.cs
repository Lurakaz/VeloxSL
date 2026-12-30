// Things on the floor: what plugins read of them and write into them.
using System;
using System.Collections.Generic;
using Footprinting;
using InventorySystem.Items.Firearms;
using InventorySystem.Items.Firearms.Ammo;
using InventorySystem.Items.Firearms.Attachments;
using InventorySystem.Items.Jailbird;
using InventorySystem.Items.Pickups;
using InventorySystem.Items.Radio;
using InventorySystem.Items.ThrowableProjectiles;
using InventorySystem.Items.Usables.Scp1576;
using InventorySystem.Items.Usables.Scp244;
using InventorySystem.Items.Usables.Scp330;
using VeloxSL.Bridge.Events;
using VeloxSL.Bridge.Game;
using UnityEngine;
using P = Patina;

namespace VeloxSL.Bridge.Acts
{
    [On(typeof(FirearmWorldmodel))]
    internal static class ModelPatches
    {
        /// <summary>The model of a weapon has a lamp, a laser and counters for whoever sees them. Here it knows what it shows.</summary>
        [Replace] static void Setup(FirearmWorldmodel self, ItemIdentifier identifier, FirearmWorldmodelType worldmodelType, uint attachmentCode)
        {
            self.Unlink();
            (self.Identifier, self.WorldmodelType, self.AttachmentCode) = (identifier, worldmodelType, attachmentCode);
            FirearmWorldmodel.Instances[identifier.SerialNumber] = self;
            for (var i = 0; i < self.Attachments.Length; i++) self.Attachments[i].SetActive(i < 32 && (attachmentCode & 1u << i) != 0);
            FirearmWorldmodel.OnSetup?.Invoke(self);
        }
    }
    internal static class Pickups
    {
#if V14
        /// <summary>All there are. The game for 14.2.9 has no list of them.</summary>
        public static readonly List<ItemPickupBase> All = new List<ItemPickupBase>(100);
        [On(typeof(ItemPickupBase))]
        internal static class ListPatches
        {
            [Before] static void Awake(ItemPickupBase self) => All.Add(self);
            [Before] static void OnDestroy(ItemPickupBase self) => Leave(self);
        }
#else
        public static List<ItemPickupBase> All => ItemPickupBase._allInstances;
        [On(typeof(ItemPickupBase))]
        internal static class ListPatches
        {
            // In the game a pickup leaves the list when it destroys itself. Here it is mostly the server that does that.
            [Before] static void OnDestroy(ItemPickupBase self) => Leave(self);
        }
#endif
        private sealed class Same : IEqualityComparer<ItemPickupBase>
        {
            public bool Equals(ItemPickupBase a, ItemPickupBase b) => ReferenceEquals(a, b);
            public int GetHashCode(ItemPickupBase pickup) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(pickup);
        }
        /// <summary>What the server and the bridge agree on about a pickup. Plugins write into these fields without telling anybody.</summary>
        private sealed class Agreed
        {
            public ItemPickupBase Pickup;
            public PickupSyncInfo Info;
            public uint Owner;
            public bool Gone;
        }
        private static readonly Dictionary<ItemPickupBase, Agreed> agreed = new Dictionary<ItemPickupBase, Agreed>(new Same());
        private static readonly List<Agreed> watched = new List<Agreed>();
        private static void Leave(ItemPickupBase pickup)
        {
            All.Remove(pickup);
            if (!agreed.TryGetValue(pickup, out var known)) return;
            known.Gone = true;
            agreed.Remove(pickup);
        }
        /// <summary>What the server knows of a pickup.</summary>
        public static PickupSyncInfo Known(ItemPickupBase pickup) => agreed.TryGetValue(pickup, out var known) ? known.Info : pickup.Info;
        /// <summary>The server or a plugin has just said what a pickup is.</summary>
        public static void Said(ItemPickupBase pickup) { if (agreed.TryGetValue(pickup, out var known)) known.Info = pickup.Info; }
        /// <summary>The server put a pickup into the world. It knows who had it before, and the game keeps that in a field.</summary>
        public static void Met(ItemPickupBase pickup, bool initial)
        {
            if (pickup == null || agreed.ContainsKey(pickup)) return;
            var known = new Agreed { Pickup = pickup, Info = pickup.Info };
            if (!initial && To(pickup)?.PreviousOwner is Patina.Player owner && Of.Hub(owner) is ReferenceHub hub)
            {
                known.Owner = hub.netId;
                if (!pickup.PreviousOwner.IsSet) pickup.PreviousOwner = new Footprinting.Footprint(hub);
            }
            agreed[pickup] = known;
            watched.Add(known);
        }
        public static void Look()
        {
            for (var i = watched.Count - 1; i >= 0; i--)
            {
                var known = watched[i];
                if (known.Gone)
                {
                    watched[i] = watched[watched.Count - 1];
                    watched.RemoveAt(watched.Count - 1);
                    continue;
                }
                var pickup = known.Pickup;
                if (pickup.Info.SyncedFlags != known.Info.SyncedFlags || pickup.Info.WeightKg != known.Info.WeightKg) pickup.NetworkInfo = pickup.Info;
                var owner = pickup.PreviousOwner.NetId;
                if (owner == known.Owner) continue;
                known.Owner = owner;
                Act.Do(Act.PickupOwner, w => { w.UInt(pickup.netId); w.Bool(owner != 0); if (owner != 0) w.UInt(owner); });
            }
        }
        public static ItemPickupBase With(ushort serial)
        {
            foreach (var pickup in All) if (pickup != null && pickup.netId != 0 && pickup.Info.Serial == serial) return pickup;
            return null;
        }
        public static P.Pickup To(ItemPickupBase pickup) => pickup == null || pickup.netId == 0 ? null : new P.Pickup(pickup.netId);

        // What a pickup keeps beside its item, by the numbers of `World::pickup_value`.
        public const byte Weight = 0, InUse = 1, On = 2, Range = 3, Battery = 4, Horn = 5, Exposed = 6, Vase = 7, Size = 8, Wear = 9, Candies = 10;
        /// <summary>Whether the server has this pickup already.</summary>
        public static bool There(ItemPickupBase pickup) => pickup != null && Copies.Find(pickup.netId) != null;
        public static double Ask(ItemPickupBase pickup, byte field) => Shared.Ask(Shared.Pickup, pickup.netId, field);
        public static void Tell(ItemPickupBase pickup, byte field, double value) => Shared.Tell(Shared.Pickup, pickup.netId, field, value);
        /// <summary>A plugin wrote into the synchronized fields of a pickup. False if the server does not know one of them.</summary>
        public static bool Written(ItemPickupBase pickup)
        {
            if (!Shared.Knows(pickup)) return false;
            switch (pickup)
            {
                case RadioPickup radio: Tell(radio, On, radio.SavedEnabled ? 1 : 0); Tell(radio, Range, radio.SavedRange); return true;
                case Scp1576Pickup phonograph: Tell(phonograph, Horn, phonograph._syncHorn); return true;
                case Scp330Pickup candy: Tell(candy, Exposed, (double)candy.ExposedCandy); return true;
                case Scp244DeployablePickup vase: Tell(vase, Vase, vase._syncState); return true;
                case JailbirdPickup blade: Tell(blade, Wear, (double)blade.Wear); return true;
                default: return (pickup.syncVarDirtyBits & ~1ul) == 0;
            }
        }
        /// <summary>What a plugin made of a pickup before the server had it. The first news about it say nothing of that: what this returns puts it back, and
        /// tells the server.</summary>
        public static Action Keep(ItemPickupBase pickup)
        {
            var used = pickup.Info.InUse;
            Action back = null, give = null;
            switch (pickup)
            {
                case RadioPickup radio:
                    var (on, range) = (radio.SavedEnabled, radio.SavedRange);
                    back = () => { radio.SavedEnabled = on; radio.SavedRange = range; };
                    give = () => Tell(radio, Battery, radio.SavedBattery * 100);
                    break;
                case Scp1576Pickup phonograph:
                    var horn = phonograph._syncHorn;
                    back = () => phonograph._syncHorn = horn;
                    break;
                case Scp330Pickup bag:
                    var exposed = bag.ExposedCandy;
                    back = () => bag.ExposedCandy = exposed;
                    give = () => Sweets.Give(bag);
                    break;
                case Scp244DeployablePickup vase:
                    var state = vase._syncState;
                    back = () => vase._syncState = state;
                    break;
                case JailbirdPickup blade:
                    var (wear, melee, charges) = (blade.Wear, blade.TotalMelee, blade.TotalCharges);
                    back = () => blade.Wear = wear;
                    give = () => { if (melee != 0) blade.TotalMelee = melee; if (charges != 0) blade.TotalCharges = charges; };
                    break;
                case FirearmPickup _:
                    give = () => { if (AttachmentCodeSync.ReceivedCodes.TryGetValue(pickup.Info.Serial, out var code)) Values.Set(pickup.Info.Serial, Values.Code, code); };
                    break;
            }
            return () =>
            {
                if (used) pickup.Info.InUse = true;
                back?.Invoke();
                Copies.Then(() =>
                {
                    if (!There(pickup)) return;
                    if (used) Tell(pickup, InUse, 1);
                    if (back != null) Written(pickup);
                    give?.Invoke();
                });
            };
        }
    }
    /// <summary>The candies in bags on the floor. Plugins find a list there, and change what is in it.</summary>
    internal static class Sweets
    {
        // Four bits for each of them, which a number has room for.
        private const int Most = 13;
        private static readonly Dictionary<Scp330Pickup, double> known = new Dictionary<Scp330Pickup, double>(Engine.ReferenceComparer.Instance);
        private static double Sum(List<CandyKindID> candies)
        {
            var sum = 0ul;
            if (candies != null) for (var i = 0; i < candies.Count && i < Most; i++) sum |= ((ulong)candies[i] & 15) << 4 * i;
            return sum;
        }
        public static void Give(Scp330Pickup bag)
        {
            var now = Sum(bag.StoredCandies);
            // One without anything in it goes away in the next frame. Until then a plugin can fill it.
            if (known.ContainsKey(bag) || now != 0) Pickups.Tell(bag, Pickups.Candies, now);
            known[bag] = now;
        }
        /// <summary>Reads what is in a bag of the server.</summary>
        public static void Read(Scp330Pickup bag)
        {
            var now = Pickups.Ask(bag, Pickups.Candies);
            known[bag] = now;
            var candies = bag.StoredCandies;
            if (candies == null) bag.StoredCandies = candies = new List<CandyKindID>();
            if (Sum(candies) == now) return;
            candies.Clear();
            for (var left = (ulong)now; left != 0; left >>= 4) candies.Add((CandyKindID)(left & 15));
        }
        /// <summary>Finds what plugins did to the lists, and shows them what players took.</summary>
        public static void Look()
        {
            if (known.Count == 0) return;
            foreach (var bag in new List<Scp330Pickup>(known.Keys))
            {
                if (bag == null || !Pickups.There(bag)) known.Remove(bag);
                else if (Sum(bag.StoredCandies) != known[bag]) Give(bag);
                else Read(bag);
            }
        }
    }
    /// <summary>Explosions plugins make without a grenade.</summary>
    [On(typeof(ExplosionGrenade))]
    internal static class Blasts
    {
        /// <summary>The grenade whose numbers a plugin takes for it, as long as that goes on.</summary>
        public static ExplosionGrenade Settings;
        [Replace] static void Explode(Footprint attacker, Vector3 position, ExplosionGrenade settingsReference, ExplosionType explosionType)
        {
            var before = Settings;
            Settings = settingsReference;
            try
            {
                var numbers = Own.Changed(settingsReference, ItemType.GrenadeHE);
                Act.Do(Act.Explode, w =>
                {
                    w.Vector3(position);
                    var by = Of.To(attacker.Hub);
                    w.Bool(by is object); if (by is object) w.UInt(by.Id);
                    w.Byte((byte)explosionType);
                    w.Bool(numbers != null); if (numbers == null) return;
                    w.UInt((uint)numbers.Length); foreach (var number in numbers) w.Float(number);
                });
            }
            finally { Settings = before; }
        }
    }
    /// <summary>What plugins write into vases on the floor: how much they stand, how far the fog goes and how far they may lean.</summary>
    internal static class Vases
    {
        private const byte First = 11;
        private static readonly Dictionary<Scp244DeployablePickup, float[]> known = new Dictionary<Scp244DeployablePickup, float[]>(Engine.ReferenceComparer.Instance);
        private static float[] Now(Scp244DeployablePickup vase) => new[] { vase._health, vase.MaxDiameter, vase._activationDot };
        public static void Look()
        {
            if (Scp244DeployablePickup.Instances.Count == 0) { known.Clear(); return; }
            foreach (var vase in new List<Scp244DeployablePickup>(Scp244DeployablePickup.Instances))
            {
                if (vase == null || !Pickups.There(vase)) continue;
                var now = Now(vase);
                var before = known.TryGetValue(vase, out var last) ? last : null;
                for (byte i = 0; i < now.Length; i++)
                    if (!now[i].Equals(before == null ? (float)Pickups.Ask(vase, (byte)(First + i)) : before[i])) Pickups.Tell(vase, (byte)(First + i), now[i]);
                // Explosions wear it down.
                now[0] = vase._health = (float)Pickups.Ask(vase, First);
                known[vase] = now;
            }
        }
    }
    [On(typeof(LabApi.Features.Wrappers.RadioPickup))]
    internal static class RadioPickupPatches
    {
        [Before] static void get_Battery(LabApi.Features.Wrappers.RadioPickup self) { if (Pickups.There(self.Base)) self.Base.SavedBattery = (float)Pickups.Ask(self.Base, Pickups.Battery) / 100; }
        [Before] static void set_Battery(LabApi.Features.Wrappers.RadioPickup self, float value) { if (Pickups.There(self.Base)) Pickups.Tell(self.Base, Pickups.Battery, value * 100); }
    }
    [On(typeof(JailbirdPickup))]
    internal static class BladePickupPatches
    {
        private static bool reading;
        private static void Read(Action write)
        {
            reading = true;
            try { write(); }
            finally { reading = false; }
        }
        [Before] static void get_TotalMelee(JailbirdPickup self) { if (Pickups.There(self)) Read(() => self.TotalMelee = (float)Values.Get(self.Info.Serial, Values.Damage)); }
        [Before] static void set_TotalMelee(JailbirdPickup self, float value) { if (!reading && Pickups.There(self)) Values.Set(self.Info.Serial, Values.Damage, value); }
        [Before] static void get_TotalCharges(JailbirdPickup self) { if (Pickups.There(self)) Read(() => self.TotalCharges = (int)Values.Get(self.Info.Serial, Values.Charges)); }
        [Before] static void set_TotalCharges(JailbirdPickup self, int value) { if (!reading && Pickups.There(self)) Values.Set(self.Info.Serial, Values.Charges, value); }
    }
    [On(typeof(Scp244DeployablePickup))]
    internal static class VasePickupPatches
    {
        [Before] static void get_CurrentSizePercent(Scp244DeployablePickup self) { if (Pickups.There(self)) self.CurrentSizePercent = (float)Pickups.Ask(self, Pickups.Size); }
    }
    [On(typeof(AttachmentCodeSync))]
    internal static class CodePatches
    {
        /// <summary>Which attachments a weapon has, wherever it is. If the server does not know it yet, it gets this with the weapon.</summary>
        public static void Set(ushort serial, uint code)
        {
            AttachmentCodeSync.ReceivedCodes[serial] = code;
            if (Handlers.Quiet || serial == 0 || Values.Get(serial, Values.Code, -1) == code) return;
            if (Players.Item(serial) != null) { Values.Later(serial, Values.Code, code); Values.Item(serial).Attachments = (int)code; }
            else if (Pickups.With(serial) != null || Hidden.With(serial) != null || Shelves.With(serial) != null) Values.Set(serial, Values.Code, code);
        }
        [Replace] static bool TryGet(ushort serial, out uint code)
        {
            var known = Values.Get(serial, Values.Code, -1);
            code = known < 0 ? 0 : (uint)known;
            return known >= 0 || AttachmentCodeSync.ReceivedCodes.TryGetValue(serial, out code);
        }
        [Replace] static void ServerSetCode(ushort serial, uint code) => Set(serial, code);
        [Replace] static void ServerResendAttachmentCode(Firearm firearm) => Set(firearm.ItemSerial, AttachmentsUtils.GetCurrentAttachmentsCode(firearm));
    }
    [On(typeof(AttachmentCodeSync.AttachmentCodeMessage))]
    internal static class CodeMessagePatches { [Replace] static void Apply(ref AttachmentCodeSync.AttachmentCodeMessage self) => CodePatches.Set(self.WeaponSerial, self.AttachmentCode); }
    [On(typeof(ItemPickupBase))]
    internal static class PickupPatches
    {
        [Replace] static void set_Position(ItemPickupBase self, Vector3 value) => self.transform.position = value;
        [Replace] static void set_Rotation(ItemPickupBase self, Quaternion value) => self.transform.rotation = value;
        [Replace] static void set_NetworkInfo(ItemPickupBase self, PickupSyncInfo value)
        {
            // Some plugins write into the field first, and then into the property.
            var before = Pickups.Known(self);
            self.Info = value;
            Pickups.Said(self);
            if (!(Pickups.To(self) is P.Pickup pickup)) return;
            if (before.Locked != value.Locked) pickup.IsLocked = value.Locked;
            if (before.WeightKg != value.WeightKg) Pickups.Tell(self, Pickups.Weight, value.WeightKg);
            if (before.InUse != value.InUse) Pickups.Tell(self, Pickups.InUse, value.InUse ? 1 : 0);
        }
        [Replace] static void DestroySelf(ItemPickupBase self) => Mirror.NetworkServer.Destroy(self.gameObject);
    }
    [On(typeof(AmmoPickup))]
    internal static class AmmoPatches
    {
        [Replace] static void set_NetworkSavedAmmo(AmmoPickup self, ushort value)
        {
            self.SavedAmmo = value;
            if (Pickups.To(self) is P.Pickup pickup) pickup.Ammo = value;
        }
    }
    [On(typeof(TimeGrenade))]
    internal static class GrenadePatches
    {
        [Replace] static void set_TargetTime(TimeGrenade self, double value)
        {
            self._syncTargetTime = value;
            if (Pickups.To(self) is P.Pickup pickup) Act.Do(Act.Fuse, w => { w.UInt(pickup.Id); w.Double(value - Mirror.NetworkTime.time); });
        }
        [Replace] static void ServerActivate(TimeGrenade self) { }
        [Replace] static bool ServerFuseEnd(TimeGrenade self)
        {
            var e = new LabApi.Events.Arguments.ServerEvents.ProjectileExplodingEventArgs(self, self.PreviousOwner.Hub, self.transform.position);
            LabApi.Events.Handlers.ServerEvents.OnProjectileExploding(e);
            if (!e.IsAllowed) return false;
            if (self.PreviousOwner.Hub != e.Player?.ReferenceHub) self.PreviousOwner = new Footprint(e.Player?.ReferenceHub);
            self.transform.position = e.Position;
            if (Pickups.To(self) is P.Pickup pickup) Act.Do(Act.Fuse, w => { w.UInt(pickup.Id); w.Double(0); });
            return true;
        }
    }
    [On(typeof(ThrownProjectile))]
    internal static class ProjectilePatches
    {
        [Replace] static void ServerActivate(ThrownProjectile self) { }
    }
    [On(typeof(Scp2176Projectile))]
    internal static class ShatterPatches
    {
        [Replace] static void ServerImmediatelyShatter(Scp2176Projectile self) => Pickups.To(self)?.Shatter();
    }
}
