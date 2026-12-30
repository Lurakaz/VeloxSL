// What places are relative to. The server numbers it. Plugins look it up in the game's own table.
using Interactables.Interobjects;
using RelativePositioning;
using VeloxSL.Bridge.Engine;
using VeloxSL.Bridge.Events;

namespace VeloxSL.Bridge.Game
{
    internal static class Waypoints
    {
        /// <summary>Lifts have the numbers before, rooms and other things of the map those from here on.</summary>
        private const byte First = 32;
        public static void News(ref Patina.Reader r)
        {
            for (var id = First; id < WaypointBase.SetWaypoints.Length; id++) if (WaypointBase.AllWaypoints[id] is NetIdWaypoint) Put(id, null);
            var count = r.UInt();
            for (var i = 0u; i < count; i++)
            {
                if (!(Copies.Find(r.UInt()) is Mirror.NetworkIdentity of) || !of.TryGetComponent<NetIdWaypoint>(out var place)) continue;
                place._targetNetId = of;
                place.SetPosition();
                Put((byte)(First + i), place);
            }
        }
        private static void Put(byte id, WaypointBase waypoint)
        {
            if (id >= WaypointBase.SetWaypoints.Length) return;
            WaypointBase.WaypointIndexes[id] = id;
            WaypointBase.AllWaypoints[id] = waypoint;
            WaypointBase.SetWaypoints[id] = waypoint is object;
            if (waypoint is object) (waypoint._id, waypoint._index) = (id, id);
        }
        public static WaypointBase Find(byte id)
        {
            if (id == 0 || id >= WaypointBase.SetWaypoints.Length) return null;
            var known = WaypointBase.AllWaypoints[id];
            if (known is object && known != null && known._id == id) return known;
            // The others come and go, so they are only looked for when somebody asks.
            WaypointBase found = null;
            if (id < First && Of.Lift(new Patina.Elevator(id - 1u)) is ElevatorChamber lift && lift != null) found = lift.
#if V14
                _waypoint;
#else
                Waypoint;
#endif
            if (found is null) foreach (var toy in LabApi.Features.Wrappers.WaypointToy.List) if (toy.Base != null && toy.Base._waypointId == id) found = toy.Base._waypoint;
            if (found is object || known is object) Put(id, found);
            return found;
        }
    }

    [On(typeof(WaypointBase))]
    internal static class WaypointTable
    {
        [Replace] static bool TryGetWaypoint(byte id, out WaypointBase wp)
        {
            wp = Waypoints.Find(id);
            return wp is object;
        }
    }
}
