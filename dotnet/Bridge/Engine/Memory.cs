// The engine's memory functions, for arrays outside of the garbage collector.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace VeloxSL.Bridge.Engine
{
    internal static unsafe class Memory
    {
        /// <summary>What was asked for only until the end of the frame. Threads can still use theirs a little longer.</summary>
        private static List<IntPtr> brief = new List<IntPtr>(), older = new List<IntPtr>();
        private static readonly object gate = new object();

        public static void* Get(long size, int alignment, Allocator allocator)
        {
            if (size < 0) throw new ArgumentOutOfRangeException(nameof(size));
            alignment = Math.Max(alignment, 16);
            // The number before the memory says where it really begins.
            var from = Marshal.AllocHGlobal((IntPtr)(size + alignment + 16));
            var at = ((long)from + 16 + alignment - 1) / alignment * alignment;
            ((IntPtr*)at)[-1] = from;
            if (allocator == Allocator.Temp) lock (gate) brief.Add((IntPtr)at);
            return (void*)at;
        }
        public static void Free(void* memory, Allocator allocator)
        {
            if (memory == null || allocator == Allocator.Temp || allocator == Allocator.None || allocator == Allocator.Invalid) return;
            Marshal.FreeHGlobal(((IntPtr*)memory)[-1]);
        }
        public static void Frame()
        {
            if (brief.Count + older.Count == 0) return;
            lock (gate)
            {
                foreach (var memory in older) Free((void*)memory, Allocator.Persistent);
                older.Clear();
                (brief, older) = (older, brief);
            }
        }
        public static void Move(byte* to, byte* from, long size)
        {
            if (to == from || size <= 0) return;
            if (to < from || to >= from + size)
            {
                for (; size >= 8; size -= 8, to += 8, from += 8) *(long*)to = *(long*)from;
                for (; size > 0; size--) *to++ = *from++;
                return;
            }
            for (; size >= 8; size -= 8) *(long*)(to + size - 8) = *(long*)(from + size - 8);
            for (; size > 0; size--) to[size - 1] = from[size - 1];
        }

        private static readonly Dictionary<Type, int> sizes = new Dictionary<Type, int>();
        private static int Measure<T>() where T : struct => UnsafeUtility.SizeOf<T>();
        public static int Size(Type type)
        {
            lock (sizes)
            {
                if (sizes.TryGetValue(type, out var size)) return size;
                size = (int)typeof(Memory).GetMethod(nameof(Measure), BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).MakeGenericMethod(type).Invoke(null, null);
                return sizes[type] = size;
            }
        }
        /// <summary>Whether a type is nothing but numbers. For others to read them, truth values and letters do not count.</summary>
        public static bool Plain(Type type, bool strict)
        {
            if (type.IsPointer || type.IsEnum) return true;
            if (type.IsPrimitive) return !strict || type != typeof(bool) && type != typeof(char);
            if (!type.IsValueType) return false;
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) if (!Plain(field.FieldType, strict)) return false;
            return true;
        }
    }

    [On(typeof(UnsafeUtility))]
    internal static unsafe class MemoryPatches
    {
        [Replace, Newer] static void* MallocTracked(long size, int alignment, Allocator allocator, int callstacksToSkip, IntPtr label) => Memory.Get(size, alignment, allocator);
        [Replace, Newer] static void* Malloc(long size, int alignment, Allocator allocator, IntPtr label) => Memory.Get(size, alignment, allocator);
#if V14
        [Replace] static void* MallocTracked(long size, int alignment, Allocator allocator, int callstacksToSkip) => Memory.Get(size, alignment, allocator);
        [Replace] static void* Malloc(long size, int alignment, Allocator allocator) => Memory.Get(size, alignment, allocator);
#endif
        [Replace] static void FreeTracked(void* memory, Allocator allocator) => Memory.Free(memory, allocator);
        [Replace] static void Free(void* memory, Allocator allocator) => Memory.Free(memory, allocator);
        [Replace] static void MemCpy(void* destination, void* source, long size) => Memory.Move((byte*)destination, (byte*)source, size);
        [Replace] static void MemMove(void* destination, void* source, long size) => Memory.Move((byte*)destination, (byte*)source, size);
        [Replace] static void MemCpyReplicate(void* destination, void* source, int size, int count) { for (var i = 0; i < count; i++) Memory.Move((byte*)destination + (long)i * size, (byte*)source, size); }
        [Replace] static void MemCpyStride(void* destination, int destinationStride, void* source, int sourceStride, int elementSize, int count)
        {
            for (var i = 0; i < count; i++) Memory.Move((byte*)destination + (long)i * destinationStride, (byte*)source + (long)i * sourceStride, elementSize);
        }
        [Replace] static void MemSwap(void* ptr1, void* ptr2, long size)
        {
            byte* a = (byte*)ptr1, b = (byte*)ptr2;
            for (; size > 0; size--, a++, b++) { var kept = *a; *a = *b; *b = kept; }
        }
        [Replace] static void MemSet(void* destination, byte value, long size)
        {
            var to = (byte*)destination;
            var many = value * 0x0101010101010101UL;
            for (; size >= 8; size -= 8, to += 8) *(ulong*)to = many;
            for (; size > 0; size--) *to++ = value;
        }
        [Replace] static int MemCmp(void* ptr1, void* ptr2, long size)
        {
            byte* a = (byte*)ptr1, b = (byte*)ptr2;
            for (; size > 0; size--, a++, b++) if (*a != *b) return *a < *b ? -1 : 1;
            return 0;
        }
        [Replace] static int SizeOf(Type type) => Memory.Size(type);
        [Replace] static bool IsBlittable(Type type) => Memory.Plain(type, true);
        [Replace] static bool IsUnmanaged(Type type) => Memory.Plain(type, false);
        [Replace] static bool IsValidNativeContainerElementType(Type type) => Memory.Plain(type, false);
        [Replace] static int GetFieldOffsetInStruct(FieldInfo field) => (int)Marshal.OffsetOf(field.DeclaringType, field.Name);
        [Replace] static int GetFieldOffsetInClass(FieldInfo field) => (int)Marshal.OffsetOf(field.DeclaringType, field.Name);
        [Replace] static void* PinSystemArrayAndGetAddress(object target, out ulong gcHandle) => Pin(target, out gcHandle);
        [Replace] static void* PinSystemObjectAndGetAddress(object target, out ulong gcHandle) => Pin(target, out gcHandle);
        private static void* Pin(object target, out ulong number)
        {
            var handle = GCHandle.Alloc(target, GCHandleType.Pinned);
            number = (ulong)(long)GCHandle.ToIntPtr(handle);
            return (void*)handle.AddrOfPinnedObject();
        }
        [Replace] static void ReleaseGCObject(ulong gcHandle) => GCHandle.FromIntPtr((IntPtr)(long)gcHandle).Free();
        [Replace] static int CheckForLeaks() => 0;
        [Replace] static int ForgiveLeaks() => 0;
        [Replace] static NativeLeakDetectionMode GetLeakDetectionMode() => NativeLeakDetectionMode.Disabled;
        [Replace] static void SetLeakDetectionMode(NativeLeakDetectionMode value) { }
        [Replace] static int LeakRecord(IntPtr handle, LeakCategory category, int callstacksToSkip) => 0;
        [Replace] static int LeakErase(IntPtr handle, LeakCategory category) => 0;
    }
}
