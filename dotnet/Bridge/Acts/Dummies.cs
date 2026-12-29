// Dummies of plugins: they are the server's, too.
using System;
using System.Collections.Generic;
using NetworkManagerUtils.Dummies;
using VeloxSL.Bridge.Events;
using VeloxSL.Bridge.Game;
using P = Patina;

namespace VeloxSL.Bridge.Acts
{
    [On(typeof(DummyUtils))]
    internal static class DummyPatches
    {
        [Replace] static ReferenceHub SpawnDummy(string nickname)
        {
            var answer = Act.Do(Act.SpawnDummy, w => w.Text(nickname ?? "Dummy"));
            var id = Read(answer);
            if (id == 0) return null;
            Copies.Look();
            return Copies.Hub(id);
        }
        /// <summary>A number that may be missing.</summary>
        private static unsafe uint Read(byte[] answer)
        {
            fixed (byte* data = answer)
            {
                var r = new P.Reader(data, answer.Length);
                return r.Bool() ? r.UInt() : 0;
            }
        }
    }
    [On(typeof(DummyActionCollector))]
    internal static class DummyActionPatches
    {
        [Replace] static bool IsDirty(ReferenceHub hub) => true;
        [Replace] static List<DummyAction> ServerGetActions(ReferenceHub hub)
        {
            if (hub == null || !hub.IsDummy) throw new ArgumentException("Provided argument is not a dummy.", nameof(hub));
            var actions = new List<DummyAction>();
            if (!(Of.To(hub) is P.Player player)) return actions;
            string group = null;
            foreach (var name in player.DummyActions)
            {
                var slash = name.IndexOf('/');
                if (name.Substring(0, slash) != group) actions.Add(new DummyAction(group = name.Substring(0, slash), null));
                actions.Add(new DummyAction(name.Substring(slash + 1), () => player.DummyAction(name)));
            }
            return actions;
        }
    }
    /// <summary>Keys a plugin presses for a dummy.</summary>
    [On(typeof(DummyKeyEmulator))]
    internal static class DummyKeyPatches
    {
        private const byte Click = 0, Hold = 1, Release = 2;
        private static void Press(DummyKeyEmulator self, ActionName action, byte how)
        {
            ushort serial = 0;
            byte ability = 0;
            ReferenceHub hub = null;
            if (self._root is InventorySystem.Inventory inventory)
            {
                hub = inventory._hub;
                foreach (var pair in inventory.UserInventory.Items)
                    if (pair.Value is InventorySystem.Items.Autosync.AutosyncItem item && ReferenceEquals(item._dummyEmulator, self)) serial = pair.Key;
                if (serial == 0) return;
            }
            else if (self._root is PlayerRoles.Subroutines.SubroutineBase part && part.Role != null && part.Role.TryGetOwner(out hub)) ability = part.SyncIndex;
            if (hub != null) Act.Do(Act.PressKey, w => { w.UInt(hub.netId); w.Bool(serial != 0); if (serial != 0) w.UInt(serial); w.Byte(ability); w.Text(action.ToString()); w.Byte(how); });
        }
        [Replace] static void AddEntry(DummyKeyEmulator self, ActionName action, bool onlyOneClick) => Press(self, action, onlyOneClick ? Click : Hold);
        [Replace] static void RemoveEntry(DummyKeyEmulator self, ActionName action) => Press(self, action, Release);
        [Replace] static void LateUpdate(DummyKeyEmulator self) { }
    }
}
