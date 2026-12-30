// The events of the server, shown to LabAPI plugins as the events they know.
//
// The server tells what happens in the words of its own plugin API. Every row of the table says which event of LabAPI that is, how
// its arguments are made, and what of them the server takes back. Rows are in the files next to this one.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using LabApi.Events;
using LabApi.Events.Arguments.Interfaces;
using LabApi.Events.Handlers;
using LabApi.Loader.Features.Plugins.Enums;
using Patina;
using VeloxSL.Bridge.Game;
using VeloxSL.Bridge.Server;

namespace VeloxSL.Bridge.Events
{
    internal delegate T Read<T>(ref Reader r);

    internal static unsafe partial class Table
    {
        private abstract class Row
        {
            /// <summary>Whoever listens to one of these wants to know.</summary>
            public LabEvent[] For = new LabEvent[0];
            public Func<bool> Also;
            public abstract void Run(ref Reader r);
            public bool Wanted
            {
                get
                {
                    foreach (var one in For) if (Any(one) || Raisers.Patched(one)) return true;
                    return Also != null && Also();
                }
            }
        }
        private sealed class Row<E> : Row where E : Event
        {
            private Read<E> read;
            public Action<E> What;
            public override void Run(ref Reader r)
            {
                read = read ?? (Read<E>)Delegate.CreateDelegate(typeof(Read<E>), typeof(E).GetMethod("Read", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public));
                var e = read(ref r);
                var before = Extra;
                Extra = r.Left > 0 ? r.Rest() : null;
                try
                {
                    What(e);
                    if (e.CanChange)
                    {
                        var w = new Writer();
                        e.Write(w);
                        if (Back != null) { w.Raw(Back); Back = null; }
                        Native.Reply(w);
                    }
                }
                finally { Extra = before; Back = null; }
            }
        }
        private static readonly Row[] rows = new Row[1024];
        /// <summary>What the server added to an event only for LabAPI plugins, and what it gets back.</summary>
        public static byte[] Extra, Back;

        /// <summary>Reads what the server added for LabAPI plugins.</summary>
        private static T More<T>(Read<T> read, T without = default)
        {
            if (Extra == null || Extra.Length == 0) return without;
            fixed (byte* data = Extra)
            {
                var r = new Reader(data, Extra.Length);
                return read(ref r);
            }
        }
        /// <summary>A plugin changed something the event has no field for. `lab_answer` reads it on the other side.</summary>
        private static void Give(Action<Writer> write)
        {
            var w = new Writer();
            write(w);
            Back = new byte[w.Length];
            Buffer.BlockCopy(w.Array, 0, Back, 0, w.Length);
        }
        private static void Give(Writer w, ReferenceHub hub)
        {
            w.Bool(hub != null);
            if (hub != null) w.UInt(hub.netId);
        }

        /// <summary>Whether a plugin listens to an event of LabAPI.</summary>
        public static bool Any(LabEvent of)
        {
#if V14
            return of.Handlers() != null;
#else
            foreach (var pair in of.SortedHandlers) if (pair.Value.Count > 0) return true;
            return false;
#endif
        }
        private static void Add<E>(Action<E> what, params LabEvent[] of) where E : Event => rows[Index<E>()] = new Row<E> { What = what, For = of };
        private static readonly List<Func<Delegate>> watched = new List<Func<Delegate>>();
        private static readonly List<Delegate> before = new List<Delegate>();
        /// <summary>More reasons to hear of an event: plugins that listen to one the classes of the game have.</summary>
        private static void Also<E>(Func<Delegate> of) where E : Event
        {
            var row = rows[Index<E>()];
            if (row == null) rows[Index<E>()] = row = new Row<E> { What = _ => { } };
            var other = row.Also;
            row.Also = () => other != null && other() || Handlers.HasPlugins(of());
            watched.Add(of);
            before.Add(null);
        }
        private static void Also<E>(Func<bool> why) where E : Event
        {
            var row = rows[Index<E>()];
            var other = row.Also;
            row.Also = () => other != null && other() || why();
        }
        /// <summary>Whether the server put a yes behind the event.</summary>
        private static bool Marked => Extra != null && Extra.Length > 0 && Extra[0] != 0;
        /// <summary>Whether this is about something a plugin wanted, so that patches of the game's code have seen it.</summary>
        private static bool Past => Marked;
        /// <summary>No event, because a patch took care of it.</summary>
        private static A Refused<A>(CancellableEvent e) where A : class
        {
            e.Allowed = false;
            return null;
        }
        /// <summary>Whether plugins started or stopped to listen to one of them. The game does not tell.</summary>
        public static void Look()
        {
#if V14
            // LabAPI doesn't tell either.
            if (heard == null) { LabEvent.Make(); heard = new Delegate[LabEvent.All.Count]; }
            for (var i = 0; i < heard.Length; i++)
            {
                var now = LabEvent.All[i].Handlers();
                if (ReferenceEquals(now, heard[i])) continue;
                var known = heard[i]?.GetInvocationList() ?? new Delegate[0];
                heard[i] = now;
                Dirty = true;
                if (now != null) foreach (var handler in now.GetInvocationList()) if (Array.IndexOf(known, handler) < 0) Missed(LabEvent.All[i], handler);
            }
#endif
            for (var i = 0; i < watched.Count; i++)
            {
                var now = watched[i]();
                if (ReferenceEquals(now, before[i])) continue;
                before[i] = now;
                Dirty = true;
            }
        }
#if V14
        private static Delegate[] heard;
#endif
        private static int Index<E>() where E : Event => (int)typeof(E).GetField("Index").GetRawConstantValue();
        /// <summary>Something that happened.</summary>
        private static void After<E, A>(LabEvent<A> of, Func<E, A> make) where E : Event where A : EventArgs
        {
            var raise = Raisers.Of(of);
            Add<E>(e => { var a = make(e); if (a != null) raise(a); }, of);
        }
        private static void After<E>(LabEvent of) where E : Event
        {
            var raise = Raisers.Of(of);
            Add<E>(e => raise(), of);
        }
        /// <summary>Something that can be prevented, and changed with <paramref name="back"/>.</summary>
        private static void Before<E, A>(LabEvent<A> of, Func<E, A> make, Action<A, E> back = null) where E : CancellableEvent where A : EventArgs, ICancellableEvent => Add<E>(e => Ask(of, e, make(e), back), of);
        private static bool Ask<E, A>(LabEvent<A> of, E e, A a, Action<A, E> back = null) where E : CancellableEvent where A : EventArgs, ICancellableEvent
        {
            if (a == null) return e.Allowed;
            a.IsAllowed = e.Allowed;
            Raisers.Of(of)(a);
            e.Allowed = a.IsAllowed;
            back?.Invoke(a, e);
            return e.Allowed;
        }

        private static readonly HashSet<LabEvent> raised = new HashSet<LabEvent>();
        /// <summary>Tells about an event a plugin waits for in vain.</summary>
        public static void Missed(LabEvent of, Delegate handler)
        {
            if (Lives.IsGames(handler.Method.DeclaringType)) return;
            if (!made) Make();
            if (raised.Count == 0)
            {
                foreach (var row in rows) if (row != null) raised.UnionWith(row.For);
                // The bridge and LabAPI raise these themselves.
                raised.UnionWith(new LabEvent[] { PlayerEvents.Left, ServerEvents.PickupCreated, ServerEvents.PickupDestroyed });
                // The game has these, and never raises them.
                raised.UnionWith(new LabEvent[] { PlayerEvents.SearchedAmmo, PlayerEvents.SearchedArmor });
#if V14
                raised.UnionWith(new LabEvent[] { ServerEvents.CassieAnnouncing, ServerEvents.CassieAnnounced });
#else
                raised.UnionWith(new LabEvent[] { PlayerEvents.Leaving, ServerEvents.PluginsEnabled, ServerEvents.CassieCancellingAnnouncement, ServerEvents.CassieCancelledAnnouncement });
#endif
            }
            if (!raised.Add(of)) return;
            Log.Write(Log.Warn, handler.Method.DeclaringType.Assembly.GetName().Name + " waits for " + Name(of) + ", which this server never tells.");
        }
#if V14
        private static string Name(LabEvent of) => of.Of.Name + "." + of.Name;
#else
        private static string Name(LabEvent of)
        {
            foreach (var type in typeof(PlayerEvents).Assembly.GetTypes())
            {
                if (type.Namespace != typeof(PlayerEvents).Namespace) continue;
                foreach (var field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)) if (ReferenceEquals(field.GetValue(null), of)) return type.Name + "." + field.Name.Trim('<').Split('>')[0];
            }
            return "an event";
        }
#endif

        private static bool made;
        private static void Make()
        {
            made = true;
            Round();
            People();
            Things();
            Places();
            Scps();
            Others();
            Statics();
        }
        /// <summary>Whether somebody started or stopped listening.</summary>
        public static bool Dirty = true;
        private static bool[] told;
        /// <summary>Tells the server which events it has to show.</summary>
        public static void Listen()
        {
            if (!made) Make();
            Dirty = false;
            var last = rows.Length;
            while (last > 0 && rows[last - 1] == null) last--;
            var wanted = new bool[last];
            for (var i = 0; i < last; i++) wanted[i] = rows[i] != null && rows[i].Wanted;
            if (told != null && told.Length == last && ((ReadOnlySpan<bool>)told).SequenceEqual(wanted)) return;
            told = wanted;
            var w = Wire.Args();
            foreach (var one in wanted) w.Bool(one);
            try { Wire.Ask(Native.Op.Listened, w); }
            catch
            {
                // Not on the main thread, for example.
                Dirty = true;
                told = null;
                throw;
            }
        }
        public static void Run(int index, byte* data, int length)
        {
            var row = index < rows.Length ? rows[index] : null;
            if (row == null) return;
            var r = new Reader(data, length);
            row.Run(ref r);
        }
    }

    /// <summary>LabAPI has a method for every event that raises it. Plugins that want to see all of them patch these.</summary>
    internal static class Raisers
    {
        private static Dictionary<LabEvent, MethodInfo> methods;
        private static readonly Dictionary<LabEvent, Delegate> calls = new Dictionary<LabEvent, Delegate>();
        /// <summary>Events there are too many of to raise them all only because of a plugin that patched every one of these methods.</summary>
        private static readonly HashSet<LabEvent> many = new HashSet<LabEvent> { PlayerEvents.ValidatedVisibility, PlayerEvents.ReceivingVoiceMessage };
        private const int All = 40;
        private static MethodInfo Method(LabEvent of)
        {
            const BindingFlags any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
#if V14
            methods = methods ?? new Dictionary<LabEvent, MethodInfo>();
            if (!methods.ContainsKey(of)) methods[of] = of.Of.GetMethod("On" + of.Name, any);
#else
            if (methods == null)
            {
                methods = new Dictionary<LabEvent, MethodInfo>();
                foreach (var type in typeof(PlayerEvents).Assembly.GetTypes())
                    if (type.Namespace == typeof(PlayerEvents).Namespace)
                        foreach (var field in type.GetFields(any))
                            if (field.GetValue(null) is LabEvent one && type.GetMethod("On" + field.Name.Trim('<').Split('>')[0], any) is MethodInfo method) methods[one] = method;
            }
#endif
            return methods.TryGetValue(of, out var found) ? found : null;
        }
        private static T Call<T>(LabEvent of, T otherwise) where T : Delegate
        {
            if (!calls.TryGetValue(of, out var call)) calls[of] = call = Method(of) is MethodInfo method ? Delegate.CreateDelegate(typeof(T), method) : otherwise;
            return (T)call;
        }
        public static Action<A> Of<A>(LabEvent<A> of) where A : EventArgs => Call<Action<A>>(of, of.Invoke);
        public static Action Of(LabEvent of) => Call<Action>(of, of.Invoke);
        /// <summary>Whether a plugin patched the method that raises an event.</summary>
        public static bool Patched(LabEvent of)
        {
            var all = Game.Patched.All;
            return all.Count > 0 && Game.Patched.Is(Method(of)) && !(many.Contains(of) && all.Count(m => m.DeclaringType.Namespace == typeof(PlayerEvents).Namespace) > All);
        }
    }

#if !V14
    [On(typeof(LabEvent))]
    internal static class ListenPatches
    {
        [Replace] static void Add(LabEvent self, Delegate handler, LoadPriority priority)
        {
            if (!self.SortedHandlers.TryGetValue(priority, out var list)) self.SortedHandlers[priority] = list = new List<Delegate>();
            list.Add(handler);
            Table.Dirty = true;
            Table.Missed(self, handler);
        }
        [Replace] static void Remove(LabEvent self, Delegate handler)
        {
            if (self.SortedHandlers.TryGetValue(LabEvent.GetPriority(handler), out var list)) list.Remove(handler);
            Table.Dirty = true;
        }
    }
#endif
}
