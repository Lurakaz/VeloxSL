// Methods of the game that plugins patch, and that do something which the server does without them.
//
// The server asks here at the same point: the method runs as far as the patches let it, and what they say goes back. The other half, with the same
// numbers, is crates/sl-game/src/plugins/lab/points.rs.
using System;
using System.Collections.Generic;
using System.Linq;
using PlayerRoles.FirstPersonControl.NetworkMessages;
using VeloxSL.Bridge.Server;
using P = Patina;

namespace VeloxSL.Bridge.Game
{
    internal static partial class Points
    {
        /// <summary>Everything the server asks about, in the order of points.rs.</summary>
        public enum Point
        {
            Prescan, AdminConfig, Title, TitleCommand, PlayerLists, AdminData, Authenticated, Sight,
            Consumed, Goggles, MicroExplodes, MicroEnergy, HatCooldown, Thrown, Dropped, BladeKill, BladeRevives, Lockers, Achieved, Detonated, Footstep, SearchTime, MayPickUp, Damage,
            Strangle, Flashed, Terminated, DoorOpens, VoiceSent, VoiceHeard, Roles, Deadman, Unit, Hint, Struck, Wear, Blast, Swing, Primed, Posing,
        }
        /// <summary>Where the numbers for these begin among those of the events.</summary>
        public const int First = 1 << 21;

        private delegate void Asked(ref P.Reader r);
        private sealed class Row
        {
            public Func<bool> When;
            public Asked Run;
        }
        private static readonly Row[] rows = new Row[Enum.GetValues(typeof(Point)).Length];

        private static void On(Point point, Func<bool> when, Asked run) => rows[(int)point] = new Row { When = when, Run = run };
        /// <summary>What the server reads as the answer.</summary>
        private static void Answer(Action<P.Writer> write)
        {
            var w = new P.Writer();
            write(w);
            Native.Reply(w);
        }

        /// <summary>Whether something may happen.</summary>
        private static void Say(bool allowed) => Answer(w => w.Bool(allowed));
        /// <summary>Lets the server do now what it asked about.</summary>
        private static void GoOn()
        {
            P.Wire.Ask(Native.Op.GoOn, P.Wire.Args());
            Copies.Changed();
            Copies.Look();
        }
        /// <summary>For what the server does as soon as the patches let it. Whatever comes after it, on the way back, finds it done.</summary>
        private static void Around(Action call, Action first = null)
        {
            if (Gate.Reaches(call, _ =>
            {
                first?.Invoke();
                GoOn();
            })) return;
            Say(false);
        }
        /// <summary>What the patches of a method make of the server's <paramref name="own"/> answer. If a plugin changed what is inside of it, the method has to find the answer itself.</summary>
        private static T Judge<T>(Patched.Kind how, T own, Func<T> call) => (how & Patched.Kind.Inside) != 0 ? call() : Gate.Judge(own, call);

        private static (ulong, ulong) told;
        /// <summary>Those who say what role somebody is shown with. Nobody tells when they change.</summary>
        private static Delegate posing;
        private static bool changed = true;
        /// <summary>Plugins patched something, or no longer do.</summary>
        public static void Choose() => changed = true;
        /// <summary>Tells the server what to ask.</summary>
        public static void Look()
        {
            Round();
            if (!ReferenceEquals(FpcServerPositionDistributor._roleSyncEvent, posing)) { posing = FpcServerPositionDistributor._roleSyncEvent; changed = true; }
            if (!changed) return;
            changed = false;
            var wanted = (0ul, 0ul);
            for (var i = 0; i < rows.Length; i++)
            {
                if (rows[i]?.When() != true) continue;
                if (i < 64) wanted.Item1 |= 1ul << i; else wanted.Item2 |= 1ul << i - 64;
            }
            if (wanted == told) return;
            told = wanted;
            var w = P.Wire.Args();
            w.ULong(told.Item1);
            w.ULong(told.Item2);
            P.Wire.Ask(Native.Op.Points, w);
        }
        public static unsafe void Run(int point, byte* data, int length)
        {
            if (point < 0 || point >= rows.Length || rows[point] == null) return;
            var r = new P.Reader(data, length);
            try { rows[point].Run(ref r); }
            catch (Exception e) { Copies.Once("point " + point + e.GetType(), "A patch of a plugin on " + (Point)point + " failed, so the server did what it does without it: " + e); }
        }
    }
}
