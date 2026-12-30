// Numbers of items and grenades that plugins write into their fields, and what they put into a new one of their own.
//
// The server knows what is in the game's own ones, and nobody hears of a change to a field. What they hold at the start is noted down before any plugin
// is there. The server asks when it needs the numbers of one of them, and gets an answer only if they are others than these.
using System;
using System.Collections.Generic;
using System.Linq;
using InventorySystem;
using InventorySystem.Items;
using InventorySystem.Items.Armor;
using InventorySystem.Items.Autosync;
using InventorySystem.Items.Jailbird;
using InventorySystem.Items.Scp1509;
using InventorySystem.Items.ThrowableProjectiles;
using InventorySystem.Items.Usables.Scp244;
using VeloxSL.Bridge.Acts;
using VeloxSL.Bridge.Events;
using UnityEngine;
using P = Patina;

namespace VeloxSL.Bridge.Game
{
    internal static class Own
    {
        private static readonly Dictionary<(Type, ItemType), float[]> usual = new Dictionary<(Type, ItemType), float[]>();
        public static void Begin()
        {
            foreach (var pair in InventoryItemLoader.AvailableItems)
            {
                Note(pair.Value, pair.Key);
                if (pair.Value is ThrowableItem throwable) Note(throwable.Projectile, pair.Key);
            }
        }
        private static void Note(UnityEngine.Object thing, ItemType kind)
        {
            if (thing != null && Of(thing) is float[] numbers) usual[(thing.GetType(), kind)] = numbers;
        }

        /// <summary>What the server wants to know of a thing, in the order in which it reads it. Null if there is nothing of that kind.</summary>
        private static float[] Of(UnityEngine.Object thing)
        {
            switch (thing)
            {
                case JailbirdItem blade: return Strike(blade, blade._chargeDamage, blade._concussionDuration, blade._flashedDuration);
#if V14
                case Scp1509Item blade: return Strike(blade, blade.MeleeDamage / 2, 0, 0);
#else
                case Scp1509Item blade: return Strike(blade, blade._secondaryTargetDamage, 0, 0);
#endif
                case BodyArmor armor: return new[] { armor.HelmetEfficacy, armor.VestEfficacy, armor._staminaUseMultiplier, armor.CivilianClassDownsidesMultiplier };
                case ExplosionGrenade grenade:
                    return Table.Power(grenade).Concat(Keys(grenade._playerDamageOverDistance)).Concat(Keys(grenade._effectDurationOverDistance)).Concat(Keys(grenade._doorDamageOverDistance)).ToArray();
                case FlashbangGrenade flash:
                    return new[] { flash.BlindTime, flash._surfaceZoneDistanceIntensifier, flash._additionalBlurDuration, flash._minimalEffectDuration }
                        .Concat(Keys(flash._blindingOverDistance)).Concat(Keys(flash._turnedAwayBlindingDistance)).Concat(Keys(flash._deafenDurationOverDistance)).Concat(Keys(flash._turnedAwayDeafenDurationOverDistance)).ToArray();
                default: return null;
            }
        }
        // Jailbirds keep some of these in fields, and patches can change what any of them say.
        private static float[] Strike(MeleeAutoSync blade, float first, float second, float third) =>
            new[] { blade.HitregRadius, blade.HitregOffset, blade.MaxDotProduct, blade.MeleeDamage, first, second, third };
        private static IEnumerable<float> Keys(AnimationCurve curve)
        {
            var keys = curve?.keys ?? new Keyframe[0];
            yield return keys.Length;
            foreach (var key in keys) { yield return key.time; yield return key.value; yield return key.inTangent; yield return key.outTangent; }
        }

        /// <summary>The numbers of a thing if they are not the usual ones.</summary>
        public static float[] Changed(UnityEngine.Object thing, ItemType kind)
        {
            if (thing == null || !(Of(thing) is float[] now)) return null;
            // Equals, because a number that is none is not even the same as itself.
            return usual.TryGetValue((thing.GetType(), kind), out var before) && before.Length == now.Length && !before.Where((n, i) => !n.Equals(now[i])).Any() ? null : now;
        }

        private static readonly Dictionary<ushort, (BodyArmor Of, float[] Numbers)> armors = new Dictionary<ushort, (BodyArmor, float[])>();
        /// <summary>Whether somebody's armor makes him tire more or less than others of its kind.</summary>
        public static bool Lighter { get; private set; }
        /// <summary>Looks what plugins made of everybody's armor.</summary>
        public static void Look(IEnumerable<BodyArmor> all)
        {
            var lighter = false;
            foreach (var armor in all)
            {
                var numbers = Changed(armor, armor.ItemTypeId);
                if (numbers != null && usual.TryGetValue((armor.GetType(), armor.ItemTypeId), out var before) && !(before[2].Equals(numbers[2]) && before[3].Equals(numbers[3]))) lighter = true;
                var serial = armor.ItemSerial;
                if (armors.TryGetValue(serial, out var told) && ReferenceEquals(told.Of, armor) ? numbers == null ? told.Numbers == null : told.Numbers != null && told.Numbers.SequenceEqual(numbers) : numbers == null) continue;
                if (armors.Count > 1024) armors.Clear();
                armors[serial] = (armor, numbers);
                Act.Do(Act.TuneArmor, w =>
                {
                    w.UInt(serial);
                    w.Bool(numbers != null);
                    if (numbers != null) { w.Int((int)numbers[0]); w.Int((int)numbers[1]); }
                });
            }
            Lighter = lighter;
        }
    }

    internal static partial class Points
    {
        /// <summary>What plugins wrote into something. No answer if that is nothing.</summary>
        private static void Tell(float[] numbers)
        {
            if (numbers == null) return;
            Answer(w => { w.UInt((uint)numbers.Length); foreach (var number in numbers) w.Float(number); });
        }
        private static void Written()
        {
            On(Point.Blast, () => true, (ref P.Reader r) => { if (Of.Get<ThrownProjectile>(r.UInt()) is ThrownProjectile grenade) Tell(Own.Changed(grenade, grenade.Info.ItemId)); });
            On(Point.Swing, () => true, (ref P.Reader r) => { if (Item<MeleeAutoSync>(r.UInt()) is MeleeAutoSync blade) Tell(Own.Changed(blade, blade.ItemTypeId)); });
            On(Point.Primed, () => true, (ref P.Reader r) => { if (Item<Scp244Item>(r.UInt()) is Scp244Item vase && vase._primed) Say(true); });
        }
    }
}
