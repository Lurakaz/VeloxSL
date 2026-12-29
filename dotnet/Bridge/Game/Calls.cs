// Patches of what the engine calls on the components of the game.
//
// The server does not run these methods (see Lives.cs), but patches wait for them: in every frame something flies, or when it hits something.
// So patched ones are called as the engine would, only without the game's own code in them, because the server did that already.
using System;
using System.Collections.Generic;
using System.Reflection;
using InventorySystem.Items.Pickups;
using VeloxSL.Bridge.Engine;
using UnityEngine;

namespace VeloxSL.Bridge.Game
{
    internal static class Calls
    {
        private sealed class One
        {
            public MethodInfo Method;
            public bool Hit;
            public readonly List<(Part Part, Action Run)> On = new List<(Part, Action)>();
        }
        private static readonly List<One> all = new List<One>();
        public static bool Any => all.Count > 0;
        public static bool Knows(MethodBase method) => all.Exists(one => one.Method == method);

        private static bool Hits(MethodInfo method) => method.Name == "OnCollisionEnter" || method.Name == "ProcessCollision" && typeof(CollisionDetectionPickup).IsAssignableFrom(method.DeclaringType);
        private static bool Frames(MethodInfo method) => (method.Name == "Update" || method.Name == "LateUpdate" || method.Name == "FixedUpdate") && method.GetParameters().Length == 0;
        /// <summary>Plugins patched something, or took a patch back.</summary>
        public static void Choose()
        {
            all.RemoveAll(one => !Patched.Is(one.Method));
            foreach (var patched in Patched.All)
            {
                if (!(patched is MethodInfo method) || method.IsStatic || method.ReturnType != typeof(void) || method.ContainsGenericParameters || !typeof(MonoBehaviour).IsAssignableFrom(method.DeclaringType) || !Lives.IsGames(method.DeclaringType)) continue;
                var hit = Hits(method);
                if (!hit && (!Frames(method) || Lives.Runs(method)) || all.Exists(one => one.Method == method)) continue;
                Patched.Empty(method);
                var made = new One { Method = method, Hit = hit };
                all.Add(made);
                foreach (var part in World.Shown()) Add(made, part);
            }
        }
        /// <summary>Something is there now.</summary>
        public static void Add(Part part) { foreach (var one in all) Add(one, part); }
        private static void Add(One one, Part part)
        {
            if (!one.Method.DeclaringType.IsInstanceOfType(part.Managed)) return;
            if (one.Hit) Contacts.Watch(part, one.Method);
            else if (!one.On.Exists(o => o.Part == part)) one.On.Add((part, Messages.Exactly(part.Managed, one.Method)));
        }
        public static void Run(string name)
        {
            foreach (var one in all)
            {
                if (one.Method.Name != name || one.On.Count == 0) continue;
                one.On.RemoveAll(o => o.Part.Gone);
                foreach (var (part, run) in one.On.ToArray())
                {
                    if (!part.Shown || part.Gone) continue;
                    try { run(); }
                    catch (Exception e) { Debug.LogException(e, part.Managed); }
                }
            }
        }
    }
}
