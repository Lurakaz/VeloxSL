// What plugins let SCP-914 make of items.
using System;
using InventorySystem.Items;
using InventorySystem.Items.Pickups;
using LabApi.Events.Arguments.Scp914Events;
using LabApi.Events.Handlers;
using Scp914;
using Scp914.Processors;
using VeloxSL.Bridge.Events;
using VeloxSL.Bridge.Game;
using UnityEngine;

namespace VeloxSL.Bridge.Acts
{
    /// <summary>The server knows the recipes of the game. Those of plugins take the place of what it would do, right after everybody was asked whether it may.</summary>
    internal static class Recipes
    {
        /// <summary>Whether a plugin has given something a recipe, so that the server has to say what it is about to upgrade.</summary>
        public static bool Any { get; private set; }
        /// <summary>A component with a recipe came to an item.</summary>
        public static void Added()
        {
            if (Any) return;
            Any = true;
            Table.Dirty = true;
        }
        private static bool Own(InventorySystem.Items.ItemType type, out Scp914ItemProcessor processor)
        {
            processor = null;
            return Any && Scp914Upgrader.TryGetProcessor(type, out processor) && processor.GetType().Assembly != typeof(Scp914ItemProcessor).Assembly;
        }
        private static bool Run(Func<Scp914Result> upgrade, Action<Scp914Result> done)
        {
            // The item stays what it is if this fails, like in the game.
            try { done(upgrade()); }
            catch (Exception e) { Log.Write(Log.Error, "SCP-914 could not use the recipe of a plugin: " + e); }
            return true;
        }
        /// <summary>False if the recipe is one of the game's.</summary>
        public static bool Upgrade(ItemPickupBase pickup, Scp914KnobSetting knob, Vector3 position)
        {
            var old = pickup.Info.ItemId;
            return Own(old, out var own) && Run(() => own.UpgradePickup(knob, pickup), result =>
            {
                var made = result.ResultingPickups != null && result.ResultingPickups.Length > 0 ? result.ResultingPickups[0] : null;
                Scp914Events.OnProcessedPickup(new Scp914ProcessedPickupEventArgs(old, position, knob, made));
            });
        }
        public static bool Upgrade(ItemBase item, Scp914KnobSetting knob, ReferenceHub owner)
        {
            var old = item.ItemTypeId;
            return Own(old, out var own) && Run(() => own.UpgradeInventoryItem(knob, item), result =>
            {
                var made = result.ResultingItems != null && result.ResultingItems.Length > 0 ? result.ResultingItems[0] : null;
                if (made != null) Scp914Events.OnProcessedInventoryItem(new Scp914ProcessedInventoryItemEventArgs(old, made, knob, owner));
            });
        }
    }
}
