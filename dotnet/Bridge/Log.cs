using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace VeloxSL.Bridge
{
    /// <summary>Lines for the log of the server.</summary>
    internal static class Log
    {
        public const int Error = 1, Warn = 2, Info = 3, Debug = 4;
        public static void Write(int level, string text) => Server.Native.Print(level, 0, text);
    }

    /// <summary>What plugins use and VeloxSL does not have.</summary>
    internal static class Missing
    {
        private static readonly HashSet<string> said = new HashSet<string>();
        /// <summary>Something of the engine.</summary>
        public static void Engine(string what) => Say(what, "does nothing on this server");
        /// <summary>Something of the game.</summary>
        public static void Game(string what) => Say(what, "does nothing on this server");
        /// <summary>Something a plugin does to a copy, which the server has no use for.</summary>
        public static void Change(string what)
        {
            if (global::VeloxSL.Bridge.Game.Handlers.Quiet) return;
            lock (said) if (said.Contains(what)) return;
            var culprit = Culprit();
            if (culprit == null) return;
            lock (said) if (said.Count > 500 || !said.Add(what)) return;
            var wait = what.IndexOf(".add_");
            if (wait < 0) Log.Write(Log.Warn, culprit + " uses " + what + ", which only changes what plugins see on this server.");
            else Log.Write(Log.Warn, culprit + " waits for " + what.Remove(wait + 1, 4) + ", which this server never tells.");
        }
        private static void Say(string what, string so)
        {
            lock (said) if (said.Contains(what)) return;
            var culprit = Culprit(true);
            lock (said) if (said.Count > 500 || !said.Add(culprit == null ? "(" + what + ")" : what)) return;
            // What the classes of the game do for the eyes is not missing on a server.
            if (culprit == null) Log.Write(Log.Debug, "The game uses " + what + ", which " + so + " (" + (Culprit() ?? "no plugin") + ").");
            else Log.Write(Log.Warn, culprit + " uses " + what + ", which " + so + ".");
        }
        /// <summary>The first assembly on the stack that is neither part of the game nor of this bridge. `direct`: none if the
        /// game called.</summary>
        public static string Culprit(bool direct = false)
        {
            foreach (var frame in new StackTrace(2, false).GetFrames() ?? new StackFrame[0])
            {
                var assembly = frame.GetMethod()?.DeclaringType?.Assembly;
                if (assembly == null || assembly == typeof(Missing).Assembly || assembly.GlobalAssemblyCache) continue;
                var name = assembly.GetName().Name;
                if (name.StartsWith("UnityEngine") || name.StartsWith("Unity.") || name.StartsWith("System") || name == "mscorlib" || name == "netstandard") continue;
                if (name.StartsWith("Northwood") || name.StartsWith("Mirror") || name == "LabApi" || name == "Assembly-CSharp" || name == "Assembly-CSharp-firstpass" || name == "Pooling" || name == "CommandSystem.Core" || name == "LiteNetLib4Mirror")
                {
                    if (direct) return null;
                    continue;
                }
                return name;
            }
            return null;
        }
    }
}
