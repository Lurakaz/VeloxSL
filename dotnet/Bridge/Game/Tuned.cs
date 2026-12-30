// Numbers the server works with, and that plugins change by patching the method that says them.
//
// The server knows these numbers itself and has no need to ask the game's code. So once a plugin patched such a method, it is called here for everybody it concerns,
// some times per second, and the server learns what came out of it. The other half is in points.rs and in the inventory of crates/sl-game.
using System;
using System.Collections.Generic;
using System.Linq;
using InventorySystem;
using InventorySystem.Configs;
using InventorySystem.Items;
using InventorySystem.Items.Armor;
using InventorySystem.Items.Firearms;
using InventorySystem.Items.Firearms.Attachments;
using InventorySystem.Items.Firearms.Modules;
using InventorySystem.Items.Firearms.Modules.Scp127;
using InventorySystem.Items.Scp1509;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using PlayerRoles.PlayableScps.Scp049;
using Respawning.Waves;
using VeloxSL.Bridge.Acts;

namespace VeloxSL.Bridge.Game
{
    internal static class Tuned
    {
        /// <summary>The time between two looks, in seconds.</summary>
        private const double Pause = 0.1;
        private static double next;

        private sealed class Row<T> where T : class
        {
            public byte Which;
            public Func<bool> When;
            public Func<T, float?> Read;
            /// <summary>What the server knows of whom, with what the number depends on besides the patch.</summary>
            public readonly Dictionary<uint, (T Of, uint With, float? Value)> Told = new Dictionary<uint, (T, uint, float?)>();
        }
        private static readonly List<Row<ReferenceHub>> people = new List<Row<ReferenceHub>>();
        private static readonly List<Row<Firearm>> guns = new List<Row<Firearm>>();
        private static void Person(byte which, Func<bool> when, Func<ReferenceHub, float?> read) => people.Add(new Row<ReferenceHub> { Which = which, When = when, Read = read });
        private static void Gun(byte which, Func<bool> when, Func<Firearm, float?> read) => guns.Add(new Row<Firearm> { Which = which, When = when, Read = read });

        static Tuned()
        {
            Person(0, () => Patched.In(typeof(IStaminaModifier), "get_" + nameof(IStaminaModifier.StaminaUsageMultiplier)) || Own.Lighter, hub => Moves(hub) ? Stamina(hub) : (float?)null);
            Person(1, () => Patched.In(typeof(IStaminaModifier), "get_" + nameof(IStaminaModifier.SprintingDisabled)), hub => Moves(hub) ? Exhausted(hub) ? 1 : 0 : (float?)null);
            Person(2, () => Patched.In(typeof(PlayerRoleManager), "get_" + nameof(PlayerRoleManager.CurrentRole)) || Patched.In(typeof(PlayerRolesUtils), nameof(PlayerRolesUtils.GetTeam)) ||
                Patched.In(typeof(PlayerRolesUtils), nameof(PlayerRolesUtils.GetRoleId)), hub => (int)Side.Of(hub));
            for (byte i = 0; i < 10; i++)
            {
                var category = (ItemCategory)i;
                Person((byte)(3 + i), () => Patched.In(typeof(InventoryLimits), nameof(InventoryLimits.GetCategoryLimit)), hub => Moves(hub) ? InventoryLimits.GetCategoryLimit(category, hub) : (float?)null);
            }
            Person(13, () => Patched.Is(typeof(WaveSpawner), nameof(WaveSpawner.CanBeSpawned)), hub => WaveSpawner.CanBeSpawned(hub) ? 1 : 0);
            Person(14, () => Patched.Is(typeof(Scp049ResurrectAbility), nameof(Scp049ResurrectAbility.IsSpawnableSpectator)), hub => Scp049ResurrectAbility.IsSpawnableSpectator(hub) ? 1 : 0);

            // Most numbers of a firearm depend on its attachments. Each question is asked, for asking also tells which patches count.
            Gun(5, () => Fitted() | Patched.In(typeof(AutomaticActionModule), "get_" + nameof(AutomaticActionModule.BaseFireRate)), gun => Module<AutomaticActionModule>(gun)?.BaseFireRate);
            Gun(6, () => Fitted() | Patched.In(typeof(IAmmoContainerModule), "get_" + nameof(IAmmoContainerModule.AmmoMax)) | resized, gun =>
                Module<MagazineModule>(gun) is MagazineModule magazine ? magazine.AmmoMax : Module<CylinderAmmoModule>(gun) is CylinderAmmoModule cylinder ? cylinder.AmmoMax : (float?)null);
            Gun(7, () => Patched.In(typeof(AutomaticActionModule), "get_" + nameof(AutomaticActionModule.ChamberSize)), gun => Module<AutomaticActionModule>(gun)?.ChamberSize);
            bool Exact(string which) => Fitted() | Patched.In(typeof(LinearAdsModule), "get_Base" + which) | Patched.In(typeof(LinearAdsModule), "get_Effective" + which);
            Gun(8, () => Exact("HipInaccuracy"), gun => Module<LinearAdsModule>(gun)?.EffectiveHipInaccuracy);
            Gun(9, () => Exact("AdsInaccuracy"), gun => Module<LinearAdsModule>(gun)?.EffectiveAdsInaccuracy);
            Gun(10, Fed, gun => Module<Scp127MagazineModule>(gun)?.ActiveSettings.BulletsPerSecond);
            Gun(11, Fed, gun => Module<Scp127MagazineModule>(gun)?.ActiveSettings.PostFireDelay);
            Gun(12, () => Patched.In(typeof(Scp127HumeModule), "get_" + nameof(Scp127HumeModule.HsMax)), gun => Module<Scp127HumeModule>(gun)?.HsMax);
        }
        /// <summary>Whether patches say what the attachments of a firearm do.</summary>
        public static bool Fitted() => Patched.Is(typeof(AttachmentsUtils), nameof(AttachmentsUtils.AttachmentsValue)) | Patched.Is(typeof(AttachmentsUtils), nameof(AttachmentsUtils.ProcessValue));
        private static bool Fed() => Patched.In(typeof(Scp127MagazineModule), "get_" + nameof(Scp127MagazineModule.ActiveSettings));
        private static T Module<T>(Firearm gun) where T : class => gun.AllSubcomponents.OfType<T>().FirstOrDefault();
        private static bool Moves(ReferenceHub hub) => hub.roleManager.CurrentRole is IFpcRole;

        // What the getters of an inventory start from is worked out every frame in the game, from what is in there.
        private static float Stamina(ReferenceHub hub)
        {
            var usage = 1f;
            foreach (var item in hub.inventory.UserInventory.Items.Values)
                if (item.GetMobilityController() is IStaminaModifier modifier && modifier.StaminaModifierActive) usage *= modifier.StaminaUsageMultiplier;
            hub.inventory._staminaModifier = usage;
            return hub.inventory.StaminaUsageMultiplier;
        }
        private static bool Exhausted(ReferenceHub hub)
        {
            hub.inventory._sprintingDisabled = hub.inventory.UserInventory.Items.Values.Any(i => i.GetMobilityController() is IStaminaModifier modifier && modifier.StaminaModifierActive && modifier.SprintingDisabled);
            return hub.inventory.SprintingDisabled;
        }

        public static void Look(double now)
        {
            if (now < next) return;
            next = now + Pause;
            Players.Written();
            Look(people, Act.PatchPlayer, People, _ => 0u);
            Look(guns, Act.PatchGun, Guns, gun => gun.GetCurrentAttachmentsCode());
            armors.Clear();
            foreach (var hub in ReferenceHub.AllHubs)
                foreach (var item in hub.inventory.UserInventory.Items.Values)
                    if (item is Scp1509Item blade) Tell(blade);
                    else if (item is InventorySystem.Items.Usables.UsableItem usable) Use(usable);
                    else if (item is Firearm gun) resized |= gun != null && Module(gun, out MagazineModule magazine) && Resized(magazine);
                    else if (item is BodyArmor armor && armor != null) armors.Add(armor);
            Own.Look(armors);
        }
        private static readonly List<BodyArmor> armors = new List<BodyArmor>();
        private static bool Module<T>(Firearm gun, out T module) => gun.TryGetModule(out module);

        // Plugins write into these fields without telling anybody. What is usual says the item every new one is made from.
        private static bool resized;
        private static readonly Dictionary<ItemType, int> sizes = new Dictionary<ItemType, int>();
        /// <summary>Whether a plugin made a magazine larger or smaller than those of its kind.</summary>
        public static bool Resized(MagazineModule magazine)
        {
            if (magazine.Firearm == null) return false;
            var kind = magazine.Firearm.ItemTypeId;
            if (!sizes.TryGetValue(kind, out var usual))
                sizes[kind] = usual = InventoryItemLoader.TryGetItem<Firearm>(kind, out var template) && Module(template, out MagazineModule own) ? own._defaultCapacity : magazine._defaultCapacity;
            return magazine._defaultCapacity != usual;
        }
        private static readonly Dictionary<ItemType, float> times = new Dictionary<ItemType, float>();
        private static readonly Dictionary<ushort, float> given = new Dictionary<ushort, float>();
        /// <summary>How long it takes to use an item.</summary>
        public static void Use(InventorySystem.Items.Usables.UsableItem item)
        {
            if (item == null) return;
            if (!given.TryGetValue(item.ItemSerial, out var known) && !times.TryGetValue(item.ItemTypeId, out known))
                times[item.ItemTypeId] = known = InventoryItemLoader.TryGetItem<InventorySystem.Items.Usables.UsableItem>(item.ItemTypeId, out var template) ? template.UseTime : item.UseTime;
            if (item.UseTime == known) return;
            if (given.Count > 512) given.Clear();
            given[item.ItemSerial] = item.UseTime;
            Using.Set(item.ItemSerial, Using.Duration, item.UseTime);
        }
        private static readonly List<(uint, ReferenceHub)> hubs = new List<(uint, ReferenceHub)>();
        private static List<(uint, ReferenceHub)> People()
        {
            hubs.Clear();
            foreach (var hub in ReferenceHub.AllHubs) if (!hub.isLocalPlayer && hub.netId != 0) hubs.Add((hub.netId, hub));
            return hubs;
        }
        private static readonly List<(uint, Firearm)> held = new List<(uint, Firearm)>();
        private static List<(uint, Firearm)> Guns()
        {
            held.Clear();
            foreach (var hub in ReferenceHub.AllHubs) foreach (var item in hub.inventory.UserInventory.Items.Values) if (item is Firearm gun && gun != null) held.Add((gun.ItemSerial, gun));
            return held;
        }
        private static void Look<T>(List<Row<T>> rows, uint act, Func<List<(uint, T)>> all, Func<T, uint> with) where T : class
        {
            List<(uint, T)> now = null;
            foreach (var row in rows)
            {
                if (!row.When())
                {
                    // Without the patch everything is as before.
                    foreach (var id in row.Told.Keys) Tell(act, id, row.Which, null);
                    row.Told.Clear();
                    continue;
                }
                now = now ?? all();
                foreach (var (id, one) in now)
                {
                    float? value;
                    try { value = row.Read(one); }
                    catch (Exception e)
                    {
                        Copies.Once("tuned " + typeof(T).Name + row.Which, "A patch of a plugin failed, so the server goes by its own number: " + e);
                        value = null;
                    }
                    var known = (one, with(one), value);
                    if (row.Told.TryGetValue(id, out var before) ? ReferenceEquals(before.Of, one) && before.With == known.Item2 && before.Value == value : value == null) continue;
                    row.Told[id] = known;
                    Tell(act, id, row.Which, value);
                }
                if (row.Told.Count > now.Count + 64) foreach (var id in row.Told.Keys.Except(now.Select(n => n.Item1)).ToList()) row.Told.Remove(id);
            }
        }
        private static void Tell(uint act, uint id, byte which, float? value) => Act.Do(act, w => { w.UInt(id); w.Byte(which); w.Bool(value != null); if (value != null) w.Float(value.Value); });

        // ---- SCP-1509 ---------------------------------------------------------------------------------------------------------------------

        private static readonly Dictionary<ushort, (Scp1509Item, float[])> blades = new Dictionary<ushort, (Scp1509Item, float[])>();
        /// <summary>Everything a plugin can change about one of them, in its fields or with patches.</summary>
        public static void Tell(Scp1509Item blade)
        {
            float Maybe(string name, Func<float> read) => Patched.Is(typeof(Scp1509Item), "get_" + name) ? read() : float.NaN;
            var numbers = new[]
            {
                blade.EquippedHS, blade.ShieldRegenRate, blade.ShieldDecayRate, blade.ShieldOnDamagePause, blade.UnequipDecayDelay, (float)blade.ReviveCooldown, blade.RevivedPlayerBlurTime,
                blade.RevivedPlayerAOEBonusAHP, blade.RevivedPlayerAOEBonusAHPDistance, Maybe(nameof(blade.HsMax), () => blade.HsMax), Maybe(nameof(blade.HsRegeneration), () => blade.HsRegeneration),
                Maybe(nameof(blade.CanResurrect), () => blade.CanResurrect ? 1 : 0),
            };
            if (blades.TryGetValue(blade.ItemSerial, out var before) && ReferenceEquals(before.Item1, blade) && before.Item2.SequenceEqual(numbers)) return;
            if (blades.Count > 64) blades.Clear();
            blades[blade.ItemSerial] = (blade, numbers);
            Act.Do(Act.TuneBlade, w => { w.UInt(blade.ItemSerial); foreach (var number in numbers) w.Float(number); });
        }
    }

    /// <summary>In which team the game takes somebody to be, when it asks whether he is an enemy. Plugins change that in several places.</summary>
    internal static class Side
    {
        private static bool watching;
        private static Team seen;
        public static Team Of(ReferenceHub hub)
        {
            watching = true;
            try
            {
                seen = hub.GetTeam();
                HitboxIdentity.IsEnemy(hub, hub);
                return seen;
            }
            finally { watching = false; }
        }
        [On(typeof(HitboxIdentity))]
        internal static class EnemyPatches { [Before] static void IsEnemy(Team attackerTeam, Team victimTeam) { if (watching) seen = victimTeam; } }
    }
    [On(typeof(Scp1509Item))]
    internal static class BladePatches
    {
        [Replace] static double get_NextResurrectTime(Scp1509Item self) => Values.Get(self.ItemSerial, Values.Resurrects);
        [Replace] static void set_NextResurrectTime(Scp1509Item self, double value) => Values.Set(self.ItemSerial, Values.Resurrects, value);
    }
}
