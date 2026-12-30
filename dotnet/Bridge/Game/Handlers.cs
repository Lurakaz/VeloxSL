// Who waits for something to happen: plugins, and other parts of the game.
//
// When a copy appears or changes, the game's own classes tell each other, and some would tell the clients. The server did that
// already. So while the bridge works on the copies, the game's own code is quiet: what it sends, spawns or writes goes nowhere. What
// a plugin does in the same moment counts.
using System;
using System.Collections.Generic;
using System.Reflection;

[assembly: VeloxSL.Bridge.Tells("Northwood.SCPSL")]
// These only run for clients, and an anticheat may want to see that they are the ones it knows.
[assembly: VeloxSL.Bridge.Plain("Northwood.SCPSL|InventorySystem.Items.Autosync.SubcomponentBase", "SendCmd")]
[assembly: VeloxSL.Bridge.Plain("Northwood.SCPSL|InventorySystem.Items.Firearms.Modules.Misc.SubsequentShotsCounter", "OnShot Update")]

namespace VeloxSL.Bridge.Game
{
    internal static class Handlers
    {
        private static int quiet;
        /// <summary>Whether what happens now only concerns the copies.</summary>
        public static bool Quiet => quiet > 0;

        /// <summary>From here to the end of the block only plugins can do something that others notice.</summary>
        public static Block Hush() { quiet++; return new Block(true); }
        /// <summary>A plugin runs in this block.</summary>
        public static Block Plugin() { var block = new Block(false); quiet = 0; return block; }
        public readonly struct Block : IDisposable
        {
            private readonly int before;
            public Block(bool deeper) => before = deeper ? quiet - 1 : quiet;
            public void Dispose() => quiet = before;
        }

        private static readonly Dictionary<Module, bool> games = new Dictionary<Module, bool>();
        private static bool OfGame(Delegate handler)
        {
            var module = handler.Method.Module;
            if (!games.TryGetValue(module, out var own)) games[module] = own = handler.Method.DeclaringType == null || Lives.IsGames(module.Assembly.GetName().Name);
            return own;
        }

        /// <summary>Whether a plugin waits for something of the game.</summary>
        public static bool HasPlugins(Delegate handlers)
        {
            if (handlers == null) return false;
            foreach (var handler in handlers.GetInvocationList()) if (!OfGame(handler)) return true;
            return false;
        }
        /// <summary>Calls the plugins among those who wait for something.</summary>
        public static void ToPlugins<T>(T handlers, params object[] what) where T : Delegate
        {
            if (handlers == null || what == null) return;
            foreach (var handler in handlers.GetInvocationList())
            {
                if (OfGame(handler)) continue;
                try { using (Plugin()) handler.DynamicInvoke(what); }
                catch (Exception e) { Log.Write(Log.Error, handler.Method.DeclaringType?.FullName + "." + handler.Method.Name + " failed: " + (e.InnerException ?? e)); }
            }
        }

        // The parts of the game that call these are found by the weaver. While copies are brought up to date, a plugin that fails must not
        // keep the rest from it. What it says is what the game would write about it.
        public static void Tell(Action handlers)
        {
            if (quiet == 0) { handlers(); return; }
            foreach (Action handler in handlers.GetInvocationList())
                if (OfGame(handler)) handler();
                else try { using (Plugin()) handler(); }
                catch (Exception e) { UnityEngine.Debug.LogException(e); }
        }
        public static void Tell<A>(Action<A> handlers, A a)
        {
            if (quiet == 0) { handlers(a); return; }
            foreach (Action<A> handler in handlers.GetInvocationList())
                if (OfGame(handler)) handler(a);
                else try { using (Plugin()) handler(a); }
                catch (Exception e) { UnityEngine.Debug.LogException(e); }
        }
        public static void Tell<A, B>(Action<A, B> handlers, A a, B b)
        {
            if (quiet == 0) { handlers(a, b); return; }
            foreach (Action<A, B> handler in handlers.GetInvocationList())
                if (OfGame(handler)) handler(a, b);
                else try { using (Plugin()) handler(a, b); }
                catch (Exception e) { UnityEngine.Debug.LogException(e); }
        }
        public static void Tell<A, B, C>(Action<A, B, C> handlers, A a, B b, C c)
        {
            if (quiet == 0) { handlers(a, b, c); return; }
            foreach (Action<A, B, C> handler in handlers.GetInvocationList())
                if (OfGame(handler)) handler(a, b, c);
                else try { using (Plugin()) handler(a, b, c); }
                catch (Exception e) { UnityEngine.Debug.LogException(e); }
        }
        public static void Tell(PlayerRoles.PlayerRoleManager.RoleChanged handlers, ReferenceHub hub, PlayerRoles.PlayerRoleBase old, PlayerRoles.PlayerRoleBase now)
        {
            foreach (PlayerRoles.PlayerRoleManager.RoleChanged handler in handlers.GetInvocationList())
                if (quiet == 0 || OfGame(handler)) handler(hub, old, now);
                else try { using (Plugin()) handler(hub, old, now); }
                catch (Exception e) { UnityEngine.Debug.LogException(e); }
        }
    }

#if V14
    [On(typeof(LabApi.Events.EventManager))]
    internal static class LabEventPatches
    {
        private static void Failed(Delegate handler, Exception e) => LabApi.Features.Console.Logger.Error(LabApi.Events.EventManager.FormatErrorMessage(handler, e));

        [Replace] static void InvokeEvent(LabApi.Events.LabEventHandler eventHandler)
        {
            if (eventHandler == null) return;
            using (Handlers.Plugin())
                foreach (LabApi.Events.LabEventHandler handler in eventHandler.GetInvocationList())
                    try { handler(); }
                    catch (Exception e) { Failed(handler, e); }
        }
        [Replace] static void InvokeEvent<T>(LabApi.Events.LabEventHandler<T> eventHandler, T args) where T : EventArgs
        {
            if (eventHandler == null) return;
            using (Handlers.Plugin())
                foreach (LabApi.Events.LabEventHandler<T> handler in eventHandler.GetInvocationList())
                    try { handler(args); }
                    catch (Exception e) { Failed(handler, e); }
        }
    }
#else
    [On(typeof(LabApi.Events.LabEvent))]
    internal static class LabEventPatches
    {
        private static readonly Stack<List<Delegate>> spare = new Stack<List<Delegate>>();
        public static List<Delegate> Sorted(LabApi.Events.LabEvent of)
        {
            var list = spare.Count > 0 ? spare.Pop() : new List<Delegate>();
            of.GetSortedHandlers(list);
            return list;
        }
        public static void Return(List<Delegate> list) { list.Clear(); spare.Push(list); }
        public static void Failed(Delegate handler, Exception e) => LabApi.Features.Console.Logger.Error(LabApi.Events.LabEvent.FormatErrorMessage(handler, e));

        [Replace] static void Invoke(LabApi.Events.LabEvent self)
        {
            if (self.SortedHandlers.Count == 0) return;
            var list = Sorted(self);
            using (Handlers.Plugin())
                foreach (var handler in list)
                    try { (handler as LabApi.Events.LabEventHandler)?.Invoke(); }
                    catch (Exception e) { Failed(handler, e); }
            Return(list);
        }
    }
    [On(typeof(LabApi.Events.LabEvent<>))]
    internal static class LabEventPatches1
    {
        [Replace] static void Invoke<T>(LabApi.Events.LabEvent<T> self, T args) where T : EventArgs
        {
            if (self.SortedHandlers.Count == 0) return;
            var list = LabEventPatches.Sorted(self);
            using (Handlers.Plugin())
                foreach (var handler in list)
                    try { (handler as LabApi.Events.LabEventHandler<T>)?.Invoke(args); }
                    catch (Exception e) { LabEventPatches.Failed(handler, e); }
            LabEventPatches.Return(list);
        }
    }
#endif
}
