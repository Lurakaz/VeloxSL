// What plugins do to the copies of the game's objects happens on the server.
//
// The methods of the game that change something are replaced by calls of the server's plugin API, or by those here where it has
// none. The server then does what the method would have done, with all events, and the copies show it when the call returns.
using System;
using Patina;
using VeloxSL.Bridge.Events;
using VeloxSL.Bridge.Game;

namespace VeloxSL.Bridge.Acts
{
    /// <summary>Changes the plugin API has no call for. The numbers are those of `crates/sl-game/src/plugins/lab/acts.rs`.</summary>
    internal static class Act
    {
        public const uint Damage = 200, Noclip = 201, AddAhp = 202, KillAhp = 203, Kick = 205, Ban = 206, IssueBan = 207, HumeMax = 208, Spawn = 209, State = 210, Destroy = 211, Fuse = 212, SetItem = 213,
            SetValue = 214, Use = 216, Flicker = 217, Cassie = 218, Termination = 219, StartWarhead = 220, StopWarhead = 221, BlastDoor = 222, PocketExit = 223, Body = 224,
            FillChamber = 225, DamageDoor = 226, RepairDoor = 227, PryGate = 228, DecontaminationText = 229, LeavePocket = 230, DamageWindow = 231, SendLift = 232, Watch = 233, SpawnDummy = 234, SteerDummy = 235, DummyGait = 236, TuneGun = 237, UseItem = 238, Groups = 239, Lists = 240, MuteUser = 241, Unspawn = 242, Respawn = 243, Scale = 244,
            WorkGun = 245, Shelve = 246, Unshelve = 247, ForceWarhead = 248, Rules = 249, Rename = 250, Rage = 251, BodyInfo = 252, CancelAnnouncement = 253, OrderAnnouncements = 254,
            PatchGun = 255, PatchPlayer = 256, TuneBlade = 257, PressKey = 258, HideTag = 259, ShowTag = 260, NameUnit = 261, SetUnit = 262, SetLayer = 263, StopSearch = 264, TuneArmor = 265, Explode = 266, PauseFallDamage = 267, Shoot = 268, WayOut = 269, Recontain = 270, Give = 271, SetAbility = 272, PickupOwner = 273, Permissions = 274, GrantExperience = 275, Place = 276, Stock = 277, Candies = 278, Eaten = 279, Loadouts = 280, Hidden = 281;

        /// <summary>Asks for a change. What comes back is empty if it has to wait for the end of an event.</summary>
        public static byte[] Do(uint number, Action<Writer> args)
        {
            if (Handlers.Quiet) return new byte[0];
            var w = Wire.Args();
            args(w);
            var answer = Wire.Ask(number, w).Rest();
            Copies.Changed();
            return answer;
        }
        public static bool DoBool(uint number, Action<Writer> args) { var answer = Do(number, args); return answer.Length > 0 && answer[0] != 0; }
        public static unsafe uint? DoNumber(uint number, Action<Writer> args)
        {
            var answer = Do(number, args);
            if (answer.Length == 0) return null;
            fixed (byte* data = answer) return new Reader(data, answer.Length).UInt();
        }
    }
}
