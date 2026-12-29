// The whitelist and the reserved slots. The game reads them from the same files as the server, and plugins change them.
using System.Collections.Generic;
using VeloxSL.Bridge.Acts;

namespace VeloxSL.Bridge.Game
{
    internal static class Lists
    {
        private static ulong known;
        private static bool on, asks, started;

        // The order in a set says nothing.
        private static ulong Sum(ulong start, HashSet<string> of)
        {
            var sum = start + (ulong)of.Count;
            foreach (var one in of)
            {
                var hash = 14695981039346656037;
                foreach (var c in one) hash = (hash ^ c) * 1099511628211;
                sum += hash;
            }
            return sum;
        }
        private static int counts, frames;
        /// <summary>Hands the server what plugins changed. The game does not tell.</summary>
        public static void Look()
        {
            var now = WhiteList.WhitelistEnabled;
            var patched = Patched.Is(nameof(WhiteList.IsWhitelisted));
            var count = WhiteList.Users.Count * 65537 + ReservedSlot.Users.Count;
            if (started && now == on && patched == asks && count == counts && ++frames % 60 != 0) return;
            counts = count;
            var sum = Sum(Sum(1, WhiteList.Users) * 31, ReservedSlot.Users);
            var same = started && now == on && patched == asks && sum == known;
            // The server has read the same files.
            var first = !started && !patched;
            (started, on, asks, known) = (true, now, patched, sum);
            if (same || first) return;
            Act.Do(Act.Lists, w =>
            {
                w.Bool(on);
                w.Bool(asks);
                foreach (var list in new[] { WhiteList.Users, ReservedSlot.Users })
                {
                    w.UInt((uint)list.Count);
                    foreach (var user in list) w.Text(user);
                }
            });
        }
    }
}
