// The bowl of candies, which knows who took some in this life. Plugins read that, and forgive somebody by taking him out of it.
using System.Collections.Generic;
using Footprinting;
using Interactables.Interobjects;
using Mirror;
using VeloxSL.Bridge.Engine;

namespace VeloxSL.Bridge.Acts
{
    internal static class Bowls
    {
        /// <summary>How many uses the server knows of.</summary>
        private static readonly Dictionary<Scp330Interobject, int> known = new Dictionary<Scp330Interobject, int>(ReferenceComparer.Instance);

        /// <summary>A player took one, and may have paid for it.</summary>
        public static void Took(ReferenceHub hub, bool punished)
        {
            if (hub == null || !(Nearest(hub.transform.position) is Scp330Interobject bowl)) return;
            Look();
            if (punished) bowl.ClearUsesForRole(hub.roleManager.CurrentRole);
            else bowl.PreviousUses.Add(new Footprint(hub));
            known[bowl] = bowl.PreviousUses.Count;
        }
        private static Scp330Interobject Nearest(UnityEngine.Vector3 place)
        {
            if (known.Count == 0)
                foreach (var identity in NetworkServer.spawned.Values)
                    foreach (var part in identity.NetworkBehaviours) if (part is Scp330Interobject bowl) known[bowl] = bowl.PreviousUses.Count;
            Scp330Interobject nearest = null;
            foreach (var bowl in known.Keys)
                if (bowl != null && (nearest == null || (bowl.transform.position - place).sqrMagnitude < (nearest.transform.position - place).sqrMagnitude)) nearest = bowl;
            return nearest;
        }
        /// <summary>Tells the server what plugins changed.</summary>
        public static void Look()
        {
            Scp330Interobject changed = null;
            foreach (var pair in known)
            {
                if (pair.Key == null) { known.Clear(); return; }
                if (pair.Key.PreviousUses.Count != pair.Value) changed = pair.Key;
            }
            if (changed == null) return;
            var uses = changed.PreviousUses;
            known[changed] = uses.Count;
            // Only this life counts.
            var there = uses.FindAll(use => use.Hub != null && use.Hub.netId != 0 && use.Hub.roleManager.CurrentRole.UniqueLifeIdentifier == use.LifeIdentifier);
            Act.Do(Act.Candies, w =>
            {
                w.UInt(changed.netId);
                w.UInt((uint)there.Count);
                foreach (var use in there) { w.UInt(use.Hub.netId); w.Double(use.Stopwatch.Elapsed.TotalSeconds); }
            });
        }

        [On(typeof(Scp330Interobject))]
        internal static class BowlPatches
        {
            [Before] static bool ServerInteract(Scp330Interobject self, ReferenceHub ply, byte colliderId) => Places.Use(self, ply, 0);
        }
    }
}
