// What happens every frame: Update and its relatives, coroutines, delayed calls and destroyed objects.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VeloxSL.Bridge.Engine
{
    /// <summary>The clocks of the engine.</summary>
    internal static class Clock
    {
        private static readonly System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        public static double Now, Fixed, Level;
        public static float Delta = 1 / 60f, Smooth = 1 / 60f, Step = 0.02f, Most = 1 / 3f, Scale = 1;
        public static double Unscaled;
        public static float UnscaledDelta = 1 / 60f;
        public static int Frame;
        public static bool InFixed;
        /// <summary>When the server started, as this clock counts.</summary>
        public static double Offset;
        public static double Real => watch.Elapsed.TotalSeconds + Offset;
    }

    internal static class Loop
    {
        private sealed class Runner
        {
            public Part Part;
            public Action Update, Late, Fixed;
        }
        private static readonly List<Runner> runners = new List<Runner>();
        private static readonly List<Part> starting = new List<Part>();
        private static readonly List<Routine> routines = new List<Routine>();
        private static readonly List<Call> calls = new List<Call>();
        private static readonly List<(Thing Thing, double At)> dying = new List<(Thing, double)>();
        private static UnitySynchronizationContext context;
        public static int Thread;

        /// <summary>A coroutine.</summary>
        public sealed class Routine
        {
            public Part Owner;
            public readonly Stack<IEnumerator> Steps = new Stack<IEnumerator>();
            public IEnumerator First;
            public string Name;
            public bool Done;
            public Coroutine Handle;
            /// <summary>What it waits for.</summary>
            public double Until;
            public Routine Other;
            public AsyncOperation Operation;
            public Phase Phase;
        }
        public enum Phase { Update, Fixed, End }
        private sealed class Call
        {
            public MonoBehaviour On;
            public Part Part;
            public string Name;
            public double At;
            public float Every;
        }

        public static void Begin()
        {
            Thread = System.Threading.Thread.CurrentThread.ManagedThreadId;
            context = new UnitySynchronizationContext(Thread);
            SynchronizationContext.SetSynchronizationContext(context);
        }
        public static bool OnMainThread => System.Threading.Thread.CurrentThread.ManagedThreadId == Thread;

        public static void Add(Part part)
        {
            var m = part.Messages;
            if (m == null) return;
            if (!part.Started && m.Start != null) starting.Add(part);
            else part.Started = true;
            if (m.Update == null && m.LateUpdate == null && m.FixedUpdate == null) return;
            foreach (var r in runners) if (r.Part == part) return;
            Action Bind(MethodInfo method) => method == null || method.ReturnType != typeof(void) ? null : Messages.Exactly(part.Managed, method);
            runners.Add(new Runner { Part = part, Update = Bind(m.Update), Late = Bind(m.LateUpdate), Fixed = Bind(m.FixedUpdate) });
        }

        private static void Guard(Action action, Object about)
        {
            try { action(); }
            catch (Exception e) { Debug.LogException(e, about); }
        }
        private static void Start()
        {
            // What starts can add more that has to start.
            for (var i = 0; i < starting.Count; i++)
            {
                var part = starting[i];
                if (part.Gone || part.Started || !part.Shown) continue;
                part.Started = true;
                part.Messages.Run(part, part.Messages.Start);
            }
            starting.Clear();
        }
        private static void Run(Func<Runner, Action> which)
        {
            var dead = 0;
            for (var i = 0; i < runners.Count; i++)
            {
                var r = runners[i];
                if (r.Part.Gone) { dead++; continue; }
                if (!r.Part.Shown || !r.Part.Started) continue;
                var action = which(r);
                if (action != null) Guard(action, r.Part.Managed);
            }
            if (dead > 0) runners.RemoveAll(r => r.Part.Gone);
        }

        /// <summary>What else happens in every step of the physics.</summary>
        public static Action Step;
        public static void Frame(double now, float delta, float unscaled)
        {
            Clock.Frame++;
            Clock.Delta = delta * Clock.Scale;
            Clock.UnscaledDelta = unscaled;
            Clock.Smooth += (Clock.Delta - Clock.Smooth) * 0.2f;
            Clock.Now += Clock.Delta;
            Clock.Unscaled = now;
            Clock.InFixed = true;
            for (var steps = 0; Clock.Fixed + Clock.Step <= Clock.Now && steps < 20; steps++)
            {
                Clock.Fixed += Clock.Step;
                Start();
                Run(r => r.Fixed);
                if (Game.Calls.Any) Game.Calls.Run("FixedUpdate");
                Step?.Invoke();
                Resume(Phase.Fixed);
            }
            if (Clock.Fixed + Clock.Step <= Clock.Now) Clock.Fixed = Clock.Now;
            Clock.InFixed = false;
            Start();
            Contacts.Frame();
            RigidbodyPatches.Look();
            Memory.Frame();
            if (Web.Waiting) Web.Frame();
            // What comes after one that fails has its turn in the next frame.
            try { UnitySynchronizationContext.ExecuteTasks(); }
            catch (Exception e) { Debug.LogException(e); }
            Run(r => r.Update);
            if (Game.Calls.Any) Game.Calls.Run("Update");
            Delayed();
            Resume(Phase.Update);
            Run(r => r.Late);
            if (Game.Calls.Any) Game.Calls.Run("LateUpdate");
            Resume(Phase.End);
            Bury();
        }

        // Coroutines.
        public static Coroutine StartRoutine(MonoBehaviour on, IEnumerator steps, string name = null)
        {
            if (steps == null) throw new NullReferenceException("routine is null");
            var part = World.Of<Part>(on);
            if (!part.Body.ActiveInHierarchy && !part.Still)
            {
                Debug.LogError("Coroutine couldn't be started because the the game object '" + part.Body.Name + "' is inactive!");
                return null;
            }
            var routine = new Routine { Owner = part, First = steps, Name = name, Handle = World.New<Coroutine>() };
            GC.SuppressFinalize(routine.Handle);
            routine.Steps.Push(steps);
            routines.Add(routine);
            handles.Add(routine.Handle, routine);
            Advance(routine);
            return routine.Handle;
        }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Coroutine, Routine> handles = new System.Runtime.CompilerServices.ConditionalWeakTable<Coroutine, Routine>();
        private static void Advance(Routine routine)
        {
            routine.Until = 0; routine.Other = null; routine.Operation = null; routine.Phase = Phase.Update;
            while (!routine.Done)
            {
                if (routine.Steps.Count == 0) { routine.Done = true; return; }
                bool more;
                var steps = routine.Steps.Peek();
                try { more = steps.MoveNext(); }
                catch (Exception e) { Debug.LogException(e, routine.Owner.Managed); routine.Done = true; return; }
                if (!more) { routine.Steps.Pop(); continue; }
                switch (steps.Current)
                {
                    case WaitForSeconds wait: routine.Until = Clock.Now + wait.m_Seconds; return;
                    case WaitForFixedUpdate _: routine.Phase = Phase.Fixed; return;
                    case WaitForEndOfFrame _: routine.Phase = Phase.End; return;
                    case Coroutine other:
                        if (handles.TryGetValue(other, out var o) && !o.Done) { routine.Other = o; return; }
                        return;
                    case AsyncOperation operation: routine.Operation = operation; return;
                    case IEnumerator inner: routine.Steps.Push(inner); continue;
                    default: return;
                }
            }
        }
        private static void Resume(Phase phase)
        {
            var count = routines.Count;
            var done = false;
            for (var i = 0; i < count; i++)
            {
                var r = routines[i];
                if (r.Done || r.Owner.Gone) { r.Done = true; done = true; continue; }
                if (r.Phase != phase) continue;
                if (r.Until > Clock.Now || r.Other != null && !r.Other.Done || r.Operation != null && !r.Operation.isDone) continue;
                Advance(r);
            }
            if (done) routines.RemoveAll(r => r.Done);
        }
        public static void Stop(Part owner, Func<Routine, bool> which)
        {
            foreach (var r in routines) if (r.Owner == owner && !r.Done && which(r)) r.Done = true;
        }
        public static void Stop(Coroutine handle) { if (handle != null && handles.TryGetValue(handle, out var r)) r.Done = true; }
        public static void StopAll(Part owner)
        {
            Stop(owner, _ => true);
            if (owner.Gone || !owner.Body.ActiveInHierarchy) return;
        }

        // Invoke and InvokeRepeating.
        public static void Later(MonoBehaviour on, string name, float seconds, float every) =>
            calls.Add(new Call { On = on, Part = World.Of<Part>(on), Name = name, At = Clock.Now + seconds, Every = every });
        public static bool Waits(MonoBehaviour on, string name) => calls.Exists(c => ReferenceEquals(c.On, on) && (name == null || c.Name == name));
        public static void Cancel(MonoBehaviour on, string name) => calls.RemoveAll(c => ReferenceEquals(c.On, on) && (name == null || c.Name == name));
        private static void Delayed()
        {
            foreach (var call in calls.ToArray())
            {
                if (call.Part.Gone) { calls.Remove(call); continue; }
                if (call.At > Clock.Now || !calls.Contains(call)) continue;
                if (call.Every > 0) call.At += call.Every; else calls.Remove(call);
                Send(call.On, call.Name, null, false);
            }
        }
        /// <summary>Calls a method by its name. True if there is one.</summary>
        public static bool Send(MonoBehaviour on, string name, object value, bool hasValue)
        {
            var type = on.GetType();
            var method = hasValue ? Messages.Find(type, name, 1) ?? Messages.Find(type, name) : Messages.Find(type, name);
            if (method == null) return false;
            try
            {
                var result = method.Invoke(on, method.GetParameters().Length == 1 ? new[] { value } : null);
                if (result is IEnumerator routine) on.StartCoroutine(routine);
            }
            catch (TargetInvocationException e) { Debug.LogException(e.InnerException, on); }
            return true;
        }

        // Objects go away at the end of the frame.
        public static void DestroyLater(Thing thing, float seconds) => dying.Add((thing, seconds <= 0 ? 0 : Clock.Now + seconds));
        private static void Bury()
        {
            for (var i = 0; i < dying.Count; i++)
            {
                if (dying[i].At > Clock.Now) continue;
                var thing = dying[i].Thing;
                dying.RemoveAt(i--);
                try { World.Destroy(thing); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }
    }
}
