// Items, weapons, things on the floor, explosions.
using System;
using System.Collections.Generic;
using System.Linq;
using AdminToys;
using InventorySystem.Items;
using InventorySystem.Items.Coin;
using InventorySystem.Items.Firearms;
using InventorySystem.Items.Firearms.Ammo;
using InventorySystem.Items.Firearms.Modules;
using InventorySystem.Items.Firearms.Modules.Misc;
using InventorySystem.Items.Armor;
using InventorySystem.Items.Keycards;
using InventorySystem.Items.Pickups;
using InventorySystem.Items.Radio;
using InventorySystem.Items.ThrowableProjectiles;
using InventorySystem.Items.ToggleableLights;
using InventorySystem.Items.Usables;
using InventorySystem.Items.Usables.Scp330;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Events.Arguments.ServerEvents;
using LabApi.Events.Handlers;
using PlayerStatsSystem;
using VeloxSL.Bridge.Game;
using UnityEngine;
using P = Patina;

namespace VeloxSL.Bridge.Events
{
    internal static partial class Table
    {
        private static void Things()
        {
            Before(PlayerEvents.ChangingItem, (P.PlayerChangingItem e) => new(Of.Hub(e.Player), Of.Item(e.Old), Of.Item(e.Item)));
            After(PlayerEvents.ChangedItem, (P.PlayerChangedItem e) => new(Of.Hub(e.Player), Of.Item(e.Old), Of.Item(e.Item)));
            Before(PlayerEvents.DroppingItem, (P.PlayerDroppingItem e) => new(Of.Hub(e.Player), Of.Item(e.Item), e.Throw), (a, e) => e.Throw = a.Throw);
            Add<P.PlayerDroppedItem>(e =>
            {
                var (hub, pickup) = (Of.Hub(e.Player), Of.Pickup(e.Pickup));
                if (hub == null || pickup == null) return;
                var a = new LabApi.Events.Arguments.PlayerEvents.PlayerDroppedItemEventArgs(hub, pickup, e.Throw);
                PlayerEvents.OnDroppedItem(a);
                if (!a.Throw) dropped = e.Pickup.Id;
            }, PlayerEvents.DroppedItem);
            // Whatever a plugin writes into this one, the game drops what the player chose.
            Before(PlayerEvents.DroppingAmmo, (P.PlayerDroppingAmmo e) => new(Of.Hub(e.Player), (ItemType)(int)e.Kind, e.Amount));
            After(PlayerEvents.DroppedAmmo, (P.PlayerDroppedAmmo e) => Of.Pickup(e.Pickup) is AmmoPickup ammo ? new(Of.Hub(e.Player), (ItemType)(int)e.Kind, e.Amount, ammo) : null);
            Add<P.PlayerSearchingPickup>(e =>
            {
                var (hub, pickup) = (Of.Hub(e.Player), Of.Pickup(e.Pickup));
                if (pickup == null) return;
                // The server asks a second time about these.
                if (!Marked) Ask(PlayerEvents.SearchingPickup, e, new(hub, pickup));
                else if (pickup is AmmoPickup ammo) Ask(PlayerEvents.SearchingAmmo, e, new(hub, ammo));
                else if (pickup is BodyArmorPickup armor) Ask(PlayerEvents.SearchingArmor, e, new(hub, armor));
            }, PlayerEvents.SearchingPickup, PlayerEvents.SearchingAmmo, PlayerEvents.SearchingArmor);
            Add<P.PlayerPickingUp>(e =>
            {
                var hub = Of.Hub(e.Player);
                searched.Remove(e.Player.Id);
                switch (Of.Pickup(e.Pickup))
                {
                    case null: break;
                    case AmmoPickup ammo:
                        PlayerEvents.OnSearchedPickup(new(hub, ammo));
                        Ask(PlayerEvents.PickingUpAmmo, e, new(hub, ammo.Info.ItemId, More(Amount), ammo), (a, _) => { if (a.AmmoAmount != More(Amount)) Give(w => w.UInt(a.AmmoAmount)); });
                        searched[e.Player.Id] = ammo;
                        break;
                    case BodyArmorPickup armor:
                        PlayerEvents.OnSearchedPickup(new(hub, armor));
                        Ask(PlayerEvents.PickingUpArmor, e, new(hub, armor));
                        break;
                    case Scp330Pickup candy:
                        PlayerEvents.OnSearchedPickup(new(hub, candy));
                        Ask(PlayerEvents.PickingUpScp330, e, new(hub, candy));
                        searched[e.Player.Id] = candy;
                        break;
                    case ItemPickupBase pickup:
                        PlayerEvents.OnSearchedPickup(new(hub, pickup));
                        Ask(PlayerEvents.PickingUpItem, e, new(hub, pickup));
                        break;
                }
            }, PlayerEvents.PickingUpItem, PlayerEvents.PickingUpAmmo, PlayerEvents.PickingUpArmor, PlayerEvents.PickingUpScp330, PlayerEvents.SearchedPickup,
                PlayerEvents.PickedUpAmmo, PlayerEvents.PickedUpScp330);
            Add<P.PlayerPickedUp>(e =>
            {
                var hub = Of.Hub(e.Player);
                searched.TryGetValue(e.Player.Id, out var from);
                searched.Remove(e.Player.Id);
                var item = Of.Item(e.Item);
                if (from is AmmoPickup ammo) PlayerEvents.OnPickedUpAmmo(new(hub, ammo.Info.ItemId, More(Amount), ammo));
                else if (from is Scp330Pickup candy) PlayerEvents.OnPickedUpScp330(new(hub, candy, item as Scp330Bag));
                else if (item is BodyArmor armor) PlayerEvents.OnPickedUpArmor(new(hub, armor));
                else if (item != null) PlayerEvents.OnPickedUpItem(new(hub, item));
            }, PlayerEvents.PickedUpItem, PlayerEvents.PickedUpAmmo, PlayerEvents.PickedUpArmor, PlayerEvents.PickedUpScp330);
            Before(PlayerEvents.UsingItem, (P.PlayerUsingItem e) => new(Of.Hub(e.Player), Of.Item<UsableItem>(e.Item)), (a, e) => Tuned.Use(Of.Item<UsableItem>(e.Item)));
            After(PlayerEvents.UsedItem, (P.PlayerUsedItem e) => new(Of.Hub(e.Player), Of.Item<UsableItem>(e.Item)));
            Before(PlayerEvents.CancellingUsingItem, (P.PlayerCancellingItem e) => new(Of.Hub(e.Player), Of.Item<UsableItem>(e.Item)));
            After(PlayerEvents.CancelledUsingItem, (P.PlayerCancelledItem e) => new(Of.Hub(e.Player), Of.Item<UsableItem>(e.Item)));
            Before(PlayerEvents.ThrowingProjectile, (P.PlayerThrowingProjectile e) =>
            {
                var item = Of.Item<ThrowableItem>(e.Item);
                return item == null ? null : new(Of.Hub(e.Player), item, Force(e.FullForce ? item.FullThrowSettings : item.WeakThrowSettings), e.FullForce);
            }, (a, e) =>
            {
                var (before, now) = (Force(a.ProjectileSettings), a.ProjectileSettings);
                // How hard it is thrown is in the settings, the rest is how it sounds.
                if (a.FullForce != e.FullForce || now.StartVelocity != before.StartVelocity || now.UpwardsFactor != before.UpwardsFactor || now.StartTorque != before.StartTorque)
                    Give(w => { w.Float(now.StartVelocity); w.Float(now.UpwardsFactor); w.Vector3(now.StartTorque); });
                e.FullForce = a.FullForce;
            });
            After(PlayerEvents.ThrewProjectile, (P.PlayerThrewProjectile e) =>
            {
                if (!(Of.Pickup(e.Pickup) is ThrownProjectile projectile)) return null;
                var item = InventorySystem.InventoryItemLoader.TryGetItem<ThrowableItem>((ItemType)(int)e.Kind, out var template) ? template : null;
                return new(Of.Hub(e.Player), Players.Item((ushort)projectile.Info.Serial) as ThrowableItem ?? item, projectile, Force(item == null ? default : e.FullForce ? item.FullThrowSettings : item.WeakThrowSettings), e.FullForce);
            });
            Before(PlayerEvents.FlippingCoin, (P.PlayerFlippingCoin e) => new(Of.Hub(e.Player), Of.Item<Coin>(e.Item), e.Tails), (a, e) => e.Tails = a.IsTails);
            After(PlayerEvents.FlippedCoin, (P.PlayerFlippedCoin e) => new(Of.Hub(e.Player), Of.Item<Coin>(e.Item), e.Tails));
            Add<P.PlayerInspectingItem>(e =>
            {
                if (Of.Item(e.Item) is KeycardItem card) Ask(PlayerEvents.InspectingKeycard, e, new(Of.Hub(e.Player), card));
                else Ask(PlayerEvents.InspectingItem, e, new(Of.Hub(e.Player), Of.Item(e.Item)));
            }, PlayerEvents.InspectingItem, PlayerEvents.InspectingKeycard);
            Add<P.PlayerInspectedItem>(e =>
            {
                if (Of.Item(e.Item) is KeycardItem card) PlayerEvents.OnInspectedKeycard(new(Of.Hub(e.Player), card));
                else PlayerEvents.OnInspectedItem(new(Of.Hub(e.Player), Of.Item(e.Item)));
            }, PlayerEvents.InspectedItem, PlayerEvents.InspectedKeycard);
            Before(PlayerEvents.TogglingFlashlight, (P.PlayerTogglingLight e) => new(Of.Hub(e.Player), Of.Item<ToggleableLightItemBase>(e.Item), e.Enabled), (a, e) => e.Enabled = a.NewState);
            After(PlayerEvents.ToggledFlashlight, (P.PlayerToggledLight e) => new(Of.Hub(e.Player), Of.Item<ToggleableLightItemBase>(e.Item), e.Enabled));
            Before(PlayerEvents.TogglingRadio, (P.PlayerTogglingRadio e) => new(Of.Hub(e.Player), Of.Item<RadioItem>(e.Item), e.Enabled));
            After(PlayerEvents.ToggledRadio, (P.PlayerToggledRadio e) => new(Of.Hub(e.Player), Of.Item<RadioItem>(e.Item), e.Enabled));
            Before(PlayerEvents.ChangingRadioRange, (P.PlayerChangingRadioRange e) => new(Of.Hub(e.Player), Of.Item<RadioItem>(e.Item), (RadioMessages.RadioRangeLevel)(sbyte)e.Range), (a, e) => e.Range = (byte)a.Range);
            After(PlayerEvents.ChangedRadioRange, (P.PlayerChangedRadioRange e) => new(Of.Hub(e.Player), Of.Item<RadioItem>(e.Item), (RadioMessages.RadioRangeLevel)(sbyte)e.Range));
            Before(PlayerEvents.InteractingScp330, (P.PlayerTakingCandy e) => new(Of.Hub(e.Player), (int)e.Uses, true, More(Yes), (CandyKindID)(int)e.Candy), (a, e) =>
            {
                e.Candy = (P.Candy)(int)a.CandyType;
                if (!a.PlaySound || a.AllowPunishment != More(Yes) || a.Uses != (int)e.Uses) Give(w => { w.Bool(a.PlaySound); w.Bool(a.AllowPunishment); w.Int(a.Uses); });
            });
            After(PlayerEvents.InteractedScp330, (P.PlayerTookCandy e) => { var (sound, punish) = More(Two); return new(Of.Hub(e.Player), (int)e.Uses, sound, punish, (CandyKindID)(int)e.Candy); });

            Before(PlayerEvents.ShootingWeapon, (P.PlayerShooting e) => new(Of.Hub(e.Player), Of.Item<Firearm>(e.Item)));
            After(PlayerEvents.ShotWeapon, (P.PlayerShot e) => new(Of.Hub(e.Player), Of.Item<Firearm>(e.Item)));
            Before(PlayerEvents.DryFiringWeapon, (P.PlayerDryFiring e) => new(Of.Hub(e.Player), Of.Item<Firearm>(e.Item)));
            After(PlayerEvents.DryFiredWeapon, (P.PlayerDryFired e) => new(Of.Hub(e.Player), Of.Item<Firearm>(e.Item)));
            Before(PlayerEvents.ReloadingWeapon, (P.PlayerReloading e) => new(Of.Hub(e.Player), Of.Item<Firearm>(e.Item)));
            After(PlayerEvents.ReloadedWeapon, (P.PlayerReloaded e) => new(Of.Hub(e.Player), Of.Item<Firearm>(e.Item)));
            Before(PlayerEvents.UnloadingWeapon, (P.PlayerUnloading e) => new(Of.Hub(e.Player), Of.Item<Firearm>(e.Item)));
            After(PlayerEvents.UnloadedWeapon, (P.PlayerUnloaded e) => new(Of.Hub(e.Player), Of.Item<Firearm>(e.Item)));
            After(PlayerEvents.AimedWeapon, (P.PlayerAimed e) => new(Of.Hub(e.Player), Of.Item<Firearm>(e.Item), e.Aiming));
            Before(PlayerEvents.ChangingAttachments, (P.PlayerChangingAttachments e) => new(Of.Hub(e.Player), Of.Item<Firearm>(e.Item), (uint)e.Old, (uint)e.Code), (a, e) => e.Code = (int)a.NewAttachments);
            After(PlayerEvents.ChangedAttachments, (P.PlayerChangedAttachments e) => new(Of.Hub(e.Player), Of.Item<Firearm>(e.Item), (uint)e.Old, (uint)e.Code));
            Before(PlayerEvents.TogglingWeaponFlashlight, (P.PlayerTogglingWeaponLight e) => new(Of.Hub(e.Player), Of.Item<Firearm>(e.Item), e.Enabled), (a, e) => e.Enabled = a.NewState);
            After(PlayerEvents.ToggledWeaponFlashlight, (P.PlayerToggledWeaponLight e) => new(Of.Hub(e.Player), Of.Item<Firearm>(e.Item), e.Enabled));
            Before(PlayerEvents.SendingHitmarker, (P.HitmarkerSending e) => { var (sound, kind) = More(Mark); return new(Of.Hub(e.Player), e.Size, sound, kind); }, (a, e) =>
            {
                e.Size = a.Size;
                var player = a.Player?.NetworkId ?? e.Player.Id;
                if (player != e.Player.Id || (a.PlayAudio, a.Hitmarker) != More(Mark)) Give(w => { w.UInt(player); w.Bool(a.PlayAudio); w.Int((int)a.Hitmarker); });
            });
            After(PlayerEvents.SentHitmarker, (P.HitmarkerSent e) => { var (sound, kind) = More(Mark); return new(Of.Hub(e.Player), e.Size, sound, kind); });
            // The game goes on with the damage it had, whatever plugins write into the description of it.
            Before(PlayerEvents.DamagingWindow, (P.WindowDamaging e) => new(Of.Hub(e.Player), Of.Window(e.Window), Simple(e.Player, e.Amount)));
            After(PlayerEvents.DamagedWindow, (P.WindowDamaged e) => new(Of.Hub(e.Player), Of.Window(e.Window), Simple(e.Player, e.Amount)));
            Before(PlayerEvents.DamagingShootingTarget, (P.ShootingTargetDamaging e) => new(Of.Hub(e.Player), Of.Toy<ShootingTarget>(e.Toy), Simple(e.Player, e.Amount)));
            After(PlayerEvents.DamagedShootingTarget, (P.ShootingTargetDamaged e) => new(Of.Hub(e.Player), Of.Toy<ShootingTarget>(e.Toy), Simple(e.Player, e.Amount)));

            Before(ServerEvents.ItemSpawning, (P.ItemSpawning e) => new((ItemType)(int)e.Kind), (a, e) => e.Kind = (P.ItemType)(int)a.ItemType);
            After(ServerEvents.ItemSpawned, (P.ItemSpawned e) => Of.Pickup(e.Pickup) is ItemPickupBase pickup ? new(pickup) : null);
            After(ServerEvents.ItemSpawned, (P.ItemHidden e) => Game.Hidden.With((ushort)e.Serial) is ItemPickupBase hidden ? new(hidden) : null);
#if !V14
            Before(PlayerEvents.HitregApplyingDamage, (P.ShotLanding e) => Landing(e), (a, e) =>
            {
                for (var i = 0; i < e.Kept.Count; i++)
                    e.Kept[i] = a.HitscanResult != null && (landing[i] is DestructibleHitPair pair ? a.HitscanResult.Destructibles.Contains(pair) : a.HitscanResult.Obstacles.Contains((HitRayPair)landing[i]));
            });
#endif
            Before(ServerEvents.ProjectileExploding, (P.ProjectileExploding e) => Of.Pickup(e.Pickup) is TimeGrenade grenade ? new(grenade, Of.Hub(e.Player), e.Position) : null, (a, e) =>
            {
                e.Position = a.Position;
                if (a.Player?.NetworkId != e.Player?.Id) Give(w => Give(w, a.Player?.ReferenceHub));
            });
            Before(ServerEvents.ExplosionSpawning, (P.ExplosionSpawning e) => new(Of.Hub(e.Player), e.Position, Bomb(More(Which).Item1), (ExplosionType)(int)e.Kind, true), (a, e) =>
            {
                e.Position = a.Position;
                var (which, known) = More(Which);
                var numbers = Power(a.Settings ?? Bomb(which)) ?? known;
                if (a.DestroyDoors && (int)a.ExplosionType == (int)e.Kind && a.Player?.NetworkId == e.Player?.Id && numbers.SequenceEqual(known)) return;
                Give(w =>
                {
                    w.Bool(a.DestroyDoors);
                    w.Byte((byte)a.ExplosionType);
                    Give(w, a.Player?.ReferenceHub);
                    foreach (var number in numbers) w.Float(number);
                });
            });
            After(ServerEvents.ExplosionSpawned, (P.ExplosionSpawned e) => { var (which, doors) = More(Blast); return new(Of.Hub(e.Player), e.Position, Bomb(which), (ExplosionType)(int)e.Kind, doors); });
        }

#if !V14
        /// <summary>What the shot plugins are asked about hits, in the order of the server.</summary>
        private static readonly List<object> landing = new List<object>();
        private static LabApi.Events.Arguments.PlayerEvents.PlayerHitregApplyingDamageEventArgs Landing(P.ShotLanding e)
        {
            var firearm = Of.Item<Firearm>(e.Item);
            if (firearm == null) return null;
            var result = new HitscanResult();
            landing.Clear();
            foreach (var (what, who, part, from, to, distance) in e.Hits)
            {
                var one = Struck((byte)what, (uint)who, (byte)part, from, to, distance);
                if (one is DestructibleHitPair pair) result.Destructibles.Add(pair); else result.Obstacles.Add((HitRayPair)one);
                landing.Add(one);
            }
            firearm.TryGetModule<HitscanHitregModuleBase>(out var module);
            return new(Of.Hub(e.Player), firearm, result, module);
        }
#endif

        /// <summary>Something a bullet met: what it is, who, which part of him, and the ray up to there.</summary>
        internal static object Struck(byte what, uint who, byte part, Vector3 from, Vector3 to, float distance)
        {
            var ray = new Ray(from, to - from);
            var hit = new RaycastHit { m_Point = to, m_Normal = -ray.direction, m_Distance = distance };
            IDestructible struck = null;
            switch (what)
            {
                case 0: struck = Models.Hitbox(Copies.Hub(who), (HitboxType)part); break;
                case 1: struck = Map.Part<BreakableGlass>(Map.Windows, who); break;
                case 2: struck = Of.Get<AdminToys.ShootingTarget>(who); break;
            }
            return struck == null ? (object)new HitRayPair(ray, hit) : new DestructibleHitPair(struck, hit, ray);
        }

        // What the server adds to these events.
        private static ushort Amount(ref P.Reader r) => (ushort)r.UInt();
        private static (bool, HitmarkerType) Mark(ref P.Reader r) => (r.Bool(), (HitmarkerType)r.Int());
        private static (float, float, Vector3) Throw(ref P.Reader r) => (r.Float(), r.Float(), r.Vector3());
        private static ThrowableItem.ProjectileSettings Force(ThrowableItem.ProjectileSettings settings)
        {
            if (Extra != null && Extra.Length > 0) (settings.StartVelocity, settings.UpwardsFactor, settings.StartTorque) = More(Throw);
            return settings;
        }
        /// <summary>Something a player let go of that a plugin does not want to be thrown.</summary>
        private static uint dropped;

        private static uint? Maybe(ref P.Reader r) => r.Bool() ? r.UInt() : (uint?)null;
        /// <summary>Who gave a command, if it was a player.</summary>
        private static ReferenceHub Admin(ref P.Reader r) => Maybe(ref r) is uint id ? Copies.Hub(id) : null;
        private static (uint?, float[]) Which(ref P.Reader r)
        {
            var which = Maybe(ref r);
            var numbers = new float[9];
            for (var i = 0; i < numbers.Length; i++) numbers[i] = r.Float();
            return (which, numbers);
        }
        private static (uint?, bool) Blast(ref P.Reader r) => (Maybe(ref r), r.Bool());
        /// <summary>Where the game looks how strong an explosion is: in the grenade, or in the one everybody knows.</summary>
        private static ExplosionGrenade Bomb(uint? which) =>
            which is uint net && Of.Get<ExplosionGrenade>(net) is ExplosionGrenade grenade ? grenade : Acts.Blasts.Settings is ExplosionGrenade given && given != null ? given
                : InventorySystem.InventoryItemLoader.TryGetItem<ThrowableItem>(ItemType.GrenadeHE, out var item) ? item.Projectile as ExplosionGrenade : null;
        internal static float[] Power(ExplosionGrenade grenade) => grenade == null ? null : new[]
        {
            grenade.MaxRadius, grenade.ScpDamageMultiplier, grenade._humeShieldMultipler, grenade._rigidbodyBaseForce, grenade._rigidbodyLiftForce,
            grenade._burnedDuration, grenade._deafenedDuration, grenade._concussedDuration, grenade._minimalDuration,
        };

        /// <summary>What players are picking up that does not become an item of its own.</summary>
        private static readonly Dictionary<uint, ItemPickupBase> searched = new Dictionary<uint, ItemPickupBase>();
        /// <summary>Damage of which the server only says how much it is.</summary>
        private static DamageHandlerBase Simple(P.Player player, float amount)
        {
            if (Extra != null) return Damages.Read(Extra, null);
            var hub = Of.Hub(player);
            return hub != null && hub.inventory.CurInstance is Firearm weapon ? new FirearmDamageHandler(weapon, amount, 0) : new UniversalDamageHandler(amount, DeathTranslations.Unknown);
        }
    }
}
