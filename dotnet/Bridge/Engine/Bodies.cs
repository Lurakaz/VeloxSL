// Bodies in the physics: those of pickups are the server's. And a few things of the engine around them.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using InventorySystem.Items.Pickups;
using VeloxSL.Bridge.Acts;
using UnityEngine;
using UnityEngine.LowLevel;

namespace VeloxSL.Bridge.Engine
{
    [On(typeof(Rigidbody))]
    internal static class RigidbodyPatches
    {
        private static uint Of(Rigidbody body) => body != null && body.TryGetComponent<ItemPickupBase>(out var pickup) ? Game.Copies.Known(pickup.netIdentity) : 0;
        private const byte Mass = 8;
        /// <summary>What plugins wrote into a body the server does not have, or does not have yet.</summary>
        private sealed class Values { public readonly double?[] Of = new double?[Mass + 3]; }
        private static readonly ConditionalWeakTable<Rigidbody, Values> written = new ConditionalWeakTable<Rigidbody, Values>();
        private static double Get(Rigidbody body, byte field)
        {
            if (Of(body) is uint id && id != 0) return Shared.Ask(Shared.Body, id, field);
            return written.TryGetValue(body, out var values) && values.Of[field] is double value ? value : field == Mass ? 1 : 0;
        }
        private static void Set(Rigidbody body, byte field, double value)
        {
            if (Of(body) is uint id && id != 0) Shared.Tell(Shared.Body, id, field, value);
            else written.GetOrCreateValue(body).Of[field] = value;
        }
        /// <summary>The server has the body of a pickup now.</summary>
        public static void Give(ItemPickupBase pickup)
        {
            if (!pickup.TryGetComponent<Rigidbody>(out var body) || !written.TryGetValue(body, out var values)) return;
            written.Remove(body);
            for (byte i = 0; i < values.Of.Length; i++) if (values.Of[i] is double value) Set(body, i, value);
        }
        private static Vector3 Get3(Rigidbody body, byte first) => new Vector3((float)Get(body, first), (float)Get(body, (byte)(first + 1)), (float)Get(body, (byte)(first + 2)));
        private static void Set3(Rigidbody body, byte first, Vector3 value) { Set(body, first, value.x); Set(body, (byte)(first + 1), value.y); Set(body, (byte)(first + 2), value.z); }

        /// <summary>Bodies plugins just made, who did, and when to look at them.</summary>
        private static readonly List<(Rigidbody Body, string By, double At)> fresh = new List<(Rigidbody, string, double)>();
        private static readonly HashSet<string> told = new HashSet<string>();
        public static void Made(Rigidbody body)
        {
            var by = Missing.Culprit();
            if (by != null && !told.Contains(by)) fresh.Add((body, by, Clock.Now + 1));
        }
        /// <summary>Tells once about plugins whose objects would fall: only pickups do on this server.</summary>
        public static void Look()
        {
            for (var i = fresh.Count - 1; i >= 0; i--)
            {
                var (body, by, at) = fresh[i];
                if (at > Clock.Now) continue;
                fresh.RemoveAt(i);
                if (body == null || Of(body) != 0 || get_isKinematic(body) || body.GetComponentInChildren<AdminToys.AdminToyBase>() == null || !told.Add(by)) continue;
                Log.Write(Log.Warn, by + " wants objects to fall and to be pushed (Rigidbody). On this server only pickups do, so they stay where they are.");
            }
        }

        [Replace] static Vector3 get_linearVelocity(Rigidbody self) => Get3(self, 0);
        [Replace] static void set_linearVelocity(Rigidbody self, Vector3 value) => Set3(self, 0, value);
        [Replace] static Vector3 get_angularVelocity(Rigidbody self) => Get3(self, 3);
        [Replace] static void set_angularVelocity(Rigidbody self, Vector3 value) => Set3(self, 3, value);
        [Replace] static bool IsSleeping(Rigidbody self) => Get(self, 6) != 0;
        [Replace] static void Sleep(Rigidbody self) => Set(self, 6, 1);
        [Replace] static void WakeUp(Rigidbody self) => Set(self, 6, 0);
        [Replace] static bool get_isKinematic(Rigidbody self) => Get(self, 7) != 0;
        [Replace] static void set_isKinematic(Rigidbody self, bool value) => Set(self, 7, value ? 1 : 0);
        [Replace] static float get_mass(Rigidbody self) => (float)Get(self, Mass);
        [Replace] static void set_mass(Rigidbody self, float value) => Set(self, Mass, value);
        [Replace] static bool get_useGravity(Rigidbody self) => Get(self, 9) == 0;
        [Replace] static void set_useGravity(Rigidbody self, bool value) => Set(self, 9, value ? 0 : 1);
        // The lowest bit means nothing.
        [Replace] static RigidbodyConstraints get_constraints(Rigidbody self) => (RigidbodyConstraints)((int)Get(self, 10) << 1);
        [Replace] static void set_constraints(Rigidbody self, RigidbodyConstraints value) => Set(self, 10, (int)value >> 1);
        [Replace] static bool get_detectCollisions(Rigidbody self) => true;
        [Replace] static float get_maxAngularVelocity(Rigidbody self) => 7;
        [Replace] static float get_maxLinearVelocity(Rigidbody self) => 1e16f;
        [Replace] static float get_linearDamping(Rigidbody self) => 0;
        [Replace] static float get_angularDamping(Rigidbody self) => 0.05f;
        [Replace] static Vector3 get_centerOfMass(Rigidbody self) => Vector3.zero;
        [Replace] static Vector3 get_worldCenterOfMass(Rigidbody self) => self.transform.position;
        [Replace] static Vector3 GetPointVelocity(Rigidbody self, Vector3 worldPoint) => get_linearVelocity(self) + Vector3.Cross(get_angularVelocity(self), worldPoint - self.transform.position);
        [Replace] static void Move(Rigidbody self, Vector3 position, Quaternion rotation) { self.transform.position = position; self.transform.rotation = rotation; }
        [Replace] static void AddRelativeForce(Rigidbody self, Vector3 force, ForceMode mode) => AddForce(self, self.transform.TransformDirection(force), mode);
        [Replace] static void AddRelativeTorque(Rigidbody self, Vector3 torque, ForceMode mode) => AddTorque(self, self.transform.TransformDirection(torque), mode);
        [Replace] static void AddForceAtPosition(Rigidbody self, Vector3 force, Vector3 position, ForceMode mode) { AddForce(self, force, mode); AddTorque(self, Vector3.Cross(position - self.transform.position, force), mode); }
        [Replace] static void AddExplosionForce(Rigidbody self, float explosionForce, Vector3 explosionPosition, float explosionRadius, float upwardsModifier, ForceMode mode)
        {
            var away = self.transform.position - explosionPosition;
            var weaker = explosionRadius <= 0 ? 1 : 1 - Mathf.Clamp01(away.magnitude / explosionRadius);
            away.y += upwardsModifier;
            AddForce(self, away.normalized * explosionForce * weaker, mode);
        }
        [Replace] static Vector3 get_position(Rigidbody self) => self.transform.position;
        [Replace] static void set_position(Rigidbody self, Vector3 value) => self.transform.position = value;
        [Replace] static Quaternion get_rotation(Rigidbody self) => self.transform.rotation;
        [Replace] static void set_rotation(Rigidbody self, Quaternion value) => self.transform.rotation = value;
        [Replace] static void MovePosition(Rigidbody self, Vector3 position) => self.transform.position = position;
        [Replace] static void MoveRotation(Rigidbody self, Quaternion rot) => self.transform.rotation = rot;
        [Replace] static void AddForce(Rigidbody self, Vector3 force, ForceMode mode)
        {
            var push = mode == ForceMode.VelocityChange ? force : mode == ForceMode.Acceleration ? force * Clock.Step : (mode == ForceMode.Force ? force * Clock.Step : force) / Math.Max(1e-3f, get_mass(self));
            set_linearVelocity(self, get_linearVelocity(self) + push);
        }
        [Replace] static void AddTorque(Rigidbody self, Vector3 torque, ForceMode mode) => set_angularVelocity(self, get_angularVelocity(self) + (mode == ForceMode.Force || mode == ForceMode.Acceleration ? torque * Clock.Step : torque));
    }

    [On(typeof(SystemInfo))]
    internal static class SystemPatches
    {
        [Replace] static string GetOperatingSystem() => Environment.OSVersion.ToString();
        [Replace] static OperatingSystemFamily GetOperatingSystemFamily() => Environment.OSVersion.Platform == PlatformID.Win32NT ? OperatingSystemFamily.Windows : OperatingSystemFamily.Linux;
        [Replace] static string GetProcessorType() => Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "x86-64";
        [Replace] static int GetProcessorCount() => Environment.ProcessorCount;
        [Replace] static int GetPhysicalMemoryMB() => Machine.Memory;
        [Replace] static string GetDeviceName() => Environment.MachineName;
        [Replace] static string GetDeviceModel() => "Dedicated server";
        [Replace] static string GetDeviceUniqueIdentifier() => SystemInfo.unsupportedIdentifier;
        [Replace] static DeviceType GetDeviceType() => DeviceType.Desktop;
        [Replace] static string GetGraphicsDeviceName() => "Null Device";
        [Replace] static UnityEngine.Rendering.GraphicsDeviceType GetGraphicsDeviceType() => UnityEngine.Rendering.GraphicsDeviceType.Null;
    }

    internal static class Machine
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Status { public uint Length, Load; public ulong Total, Free, TotalPaged, FreePaged, TotalVirtual, FreeVirtual, Extended; }
        [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref Status status);
        /// <summary>How many megabytes the computer has.</summary>
        public static int Memory
        {
            get
            {
                try
                {
                    if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                    {
                        var status = new Status { Length = (uint)Marshal.SizeOf<Status>() };
                        return GlobalMemoryStatusEx(ref status) ? (int)(status.Total >> 20) : 0;
                    }
                    foreach (var line in System.IO.File.ReadLines("/proc/meminfo"))
                        if (line.StartsWith("MemTotal:")) return (int)(long.Parse(line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)[1]) >> 10);
                }
                catch (Exception e) { Log.Write(Log.Debug, e.ToString()); }
                return 0;
            }
        }
    }
    [On(typeof(UnityEngine.Profiling.Profiler))]
    internal static class ProfilerPatches
    {
        [Replace] static bool get_supported() => false;
        [Replace] static bool get_enabled() => false;
        [Replace] static void set_enabled(bool value) { }
        [Replace] static bool GetAreaEnabled(UnityEngine.Profiling.ProfilerArea area) => false;
        [Replace] static void SetAreaEnabled(UnityEngine.Profiling.ProfilerArea area, bool enabled) { }
        [Replace] static long GetMonoHeapSizeLong() => GC.GetTotalMemory(false);
        [Replace] static long GetMonoUsedSizeLong() => GC.GetTotalMemory(false);
        [Replace] static long GetTotalAllocatedMemoryLong() => Environment.WorkingSet;
        [Replace] static long GetTotalReservedMemoryLong() => Environment.WorkingSet;
        [Replace] static long GetTotalUnusedReservedMemoryLong() => 0;
    }
    [On(typeof(Physics))]
    internal static class GravityPatches
    {
        // What falls on this server falls like this.
        [Replace] static Vector3 get_gravity() => new Vector3(0, -9.81f, 0);
        [Replace] static bool GetIgnoreLayerCollision(int layer1, int layer2) => (Assets.Layers()[layer1 & 31] >> (layer2 & 31) & 1) == 0;
        [Replace] static void IgnoreLayerCollision(int layer1, int layer2, bool ignore)
        {
            var all = Assets.Layers();
            foreach (var (a, b) in new[] { (layer1 & 31, layer2 & 31), (layer2 & 31, layer1 & 31) }) all[a] = ignore ? all[a] & ~(1u << b) : all[a] | 1u << b;
        }
    }
    [On(typeof(Bounds))]
    internal static class BoundsPatches
    {
        [Replace] static Vector3 ClosestPoint(ref Bounds self, Vector3 point) => Vector3.Max(self.min, Vector3.Min(self.max, point));
        [Replace] static float SqrDistance(ref Bounds self, Vector3 point) => (Vector3.Max(self.min, Vector3.Min(self.max, point)) - point).sqrMagnitude;
        [Replace] static bool Contains(ref Bounds self, Vector3 point) { var d = point - self.m_Center; return Math.Abs(d.x) <= self.m_Extents.x && Math.Abs(d.y) <= self.m_Extents.y && Math.Abs(d.z) <= self.m_Extents.z; }
    }

    /// <summary>Libraries for tasks put their own steps into the loop of the engine.</summary>
    [On(typeof(PlayerLoop))]
    internal static class LoopPatches
    {
        private static readonly Type[] phases =
        {
            typeof(UnityEngine.PlayerLoop.TimeUpdate), typeof(UnityEngine.PlayerLoop.Initialization), typeof(UnityEngine.PlayerLoop.EarlyUpdate), typeof(UnityEngine.PlayerLoop.FixedUpdate),
            typeof(UnityEngine.PlayerLoop.PreUpdate), typeof(UnityEngine.PlayerLoop.Update), typeof(UnityEngine.PlayerLoop.PreLateUpdate), typeof(UnityEngine.PlayerLoop.PostLateUpdate),
        };
        private static PlayerLoopSystem? current;
        private static readonly List<(bool, PlayerLoopSystem.UpdateFunction)> added = new List<(bool, PlayerLoopSystem.UpdateFunction)>();

        /// <summary>Every phase has the parts plugins may look for to put theirs next to them.</summary>
        [Replace] static PlayerLoopSystem GetDefaultPlayerLoop() => new PlayerLoopSystem { subSystemList = Array.ConvertAll(phases, p => new PlayerLoopSystem { type = p, subSystemList = Array.ConvertAll(p.GetNestedTypes(), t => new PlayerLoopSystem { type = t }) }) };
        [Replace] static PlayerLoopSystem GetCurrentPlayerLoop() => current ?? GetDefaultPlayerLoop();
        [Replace] static void SetPlayerLoop(PlayerLoopSystem loop)
        {
            current = loop;
            added.Clear();
            Collect(loop, false);
        }
        private static void Collect(PlayerLoopSystem system, bool steps)
        {
            steps |= system.type == typeof(UnityEngine.PlayerLoop.FixedUpdate);
            if (system.updateDelegate != null) added.Add((steps, system.updateDelegate));
            if (system.subSystemList != null) foreach (var one in system.subSystemList) Collect(one, steps);
        }
        /// <summary>Runs what plugins put there: in every step of the physics, or in every frame.</summary>
        public static void Run(bool steps)
        {
            for (var i = 0; i < added.Count; i++)
            {
                if (added[i].Item1 != steps) continue;
                try { added[i].Item2(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }
    }
}
