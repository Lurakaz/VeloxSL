// The way from here to the server and back.
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace VeloxSL.Bridge.Server
{
    /// <summary>What the server offers.</summary>
    internal static unsafe class Native
    {
        /// <summary>Runs a call of the plugin API, or one of <see cref="Op"/>. Gives back the length of the answer, of which as much as fits was written, or
        /// -1 for calls the server does not know, -2 outside of the main thread or while the server does not run, -3 if something broke.</summary>
        [MethodImpl(MethodImplOptions.InternalCall)]
        private static extern int Call(uint id, byte* args, int length, byte* answer, int room);

        /// <summary>The calls that are not part of the plugin API. Theirs are hashes, which are never that small.</summary>
        public static class Op
        {
            public const uint Print = 1, Shutdown = 2, Answer = 3, Reply = 4, News = 5, Calm = 6, Send = 7, Listened = 8, Commands = 9, Pose = 10, Secret = 11, Run = 12, Item = 13, Value = 14, Ray = 15, Overlap = 16, Tls = 17, Relative = 18, Own = 19, Who = 20, Tell = 21, Forgive = 22, Again = 23, Affected = 24, Examined = 25, LetOn = 26, Points = 27, SendTo = 28, Admit = 29, GoOn = 30, Bounds = 31, Sweep = 32, Pending = 33, Eyes = 34, Prefab = 35;
        }

        public static string DataPath, Managed, AppFolder, ConfigFolder, GameVersion, UnityVersion, VeloxSL;
        public static ushort Port;

        private static int room = 1 << 16;
        private static byte* answers = (byte*)Marshal.AllocHGlobal(room);
        /// <summary>How many calls are under way: what the server does at once can make it call back.</summary>
        private static int depth;
        private static readonly System.Collections.Generic.List<IntPtr> old = new System.Collections.Generic.List<IntPtr>();
        /// <summary>Changes whenever something of the server may have changed.</summary>
        public static int Version;

        /// <summary>Asks something. What comes back is only good until the next call.</summary>
        public static Patina.Reader Ask(uint id, byte[] args, int count)
        {
            if (Game.Net.Waiting) Game.Net.Flush();
            if (Host.Stale && id != Op.Listened && id != Op.Commands) Host.Refresh();
            var into = answers;
            int length;
            depth++;
            try { fixed (byte* a = args) length = Call(id, a, count, into, room); }
            finally { depth--; }
            if (length < 0) Refused(length, id);
            if (length > room || into != answers)
            {
                if (length > room)
                {
                    // It did not fit, so the server kept it. Somebody may still read or write the old place.
                    old.Add((IntPtr)answers);
                    room = length * 2;
                    answers = (byte*)Marshal.AllocHGlobal(room);
                    into = answers;
                    Call(Op.Answer, null, 0, into, room);
                }
            }
            else if (depth == 0 && old.Count > 0)
            {
                foreach (var place in old) Marshal.FreeHGlobal(place);
                old.Clear();
            }
            return new Patina.Reader(into, length);
        }
        public static void Tell(uint id, byte[] args, int count) => Ask(id, args, count);
        private static void Refused(int why, uint id)
        {
            switch (why)
            {
                case -1: throw new NotSupportedException("The server does not know the call " + id.ToString("x8") + ".");
                case -2: throw new UnityEngine.UnityException("The server can only be used on its main thread, from an event, a command, a coroutine or an update.");
                default: throw new InvalidOperationException("The server could not do this. Its log says why.");
            }
        }

        public static void Print(int level, int color, string text)
        {
            var bytes = new byte[2 + Encoding.UTF8.GetByteCount(text ?? "")];
            bytes[0] = (byte)level;
            bytes[1] = (byte)color;
            Encoding.UTF8.GetBytes(text ?? "", 0, (text ?? "").Length, bytes, 2);
            // Other threads can print, too.
            fixed (byte* b = bytes) Call(Op.Print, b, bytes.Length, null, 0);
        }
        /// <summary>Whether the process survives a failure on a thread of a plugin. Works on every thread.</summary>
        public static void Forgive(bool on)
        {
            var b = (byte)(on ? 1 : 0);
            Call(Op.Forgive, &b, 1, null, 0);
        }
        public static void Shutdown() => Call(Op.Shutdown, null, 0, null, 0);
        /// <summary>The answer to what the server just asked.</summary>
        public static void Reply(Patina.Writer w) { fixed (byte* b = w.Array) Call(Op.Reply, b, w.Length, null, 0); }
    }
}

namespace Patina
{
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>Reads what the server wrote: the postcard format of Rust. The end reads as zeros.</summary>
    internal unsafe ref struct Reader
    {
        public delegate T Item<T>(ref Reader r);
        private readonly byte* data;
        private readonly int length;
        private int at;
        public Reader(byte* data, int length) { this.data = data; this.length = length; at = 0; }
        public int Left => length - at;

        public byte Byte() => at < length ? data[at++] : (byte)0;
        public bool Bool() => Byte() != 0;
        public ulong ULong()
        {
            ulong value = 0;
            for (var shift = 0; shift < 64; shift += 7)
            {
                var part = Byte();
                value |= (ulong)(part & 0x7f) << shift;
                if (part < 0x80) break;
            }
            return value;
        }
        public uint UInt() => (uint)ULong();
        public long Long() { var v = ULong(); return (long)(v >> 1) ^ -(long)(v & 1); }
        public int Int() => (int)Long();
        public float Float()
        {
            if (Left < 4) { at = length; return 0; }
            var bits = (uint)(data[at] | data[at + 1] << 8 | data[at + 2] << 16 | data[at + 3] << 24);
            at += 4;
            return *(float*)&bits;
        }
        public double Double()
        {
            if (Left < 8) { at = length; return 0; }
            ulong bits = 0;
            for (var i = 7; i >= 0; i--) bits = bits << 8 | data[at + i];
            at += 8;
            return *(double*)&bits;
        }
        private int Count() => (int)Math.Min(UInt(), (uint)Left);
        public string Text()
        {
            var count = Count();
            if (count == 0) return "";
            var text = Encoding.UTF8.GetString(data + at, count);
            at += count;
            return text;
        }
        public byte[] Bytes()
        {
            var bytes = new byte[Count()];
            if (bytes.Length > 0) Marshal.Copy((IntPtr)(data + at), bytes, 0, bytes.Length);
            at += bytes.Length;
            return bytes;
        }
        /// <summary>Everything that is left.</summary>
        public byte[] Rest()
        {
            var bytes = new byte[Left];
            Marshal.Copy((IntPtr)(data + at), bytes, 0, bytes.Length);
            at = length;
            return bytes;
        }
        public List<T> List<T>(Item<T> read)
        {
            var count = Count();
            var list = new List<T>(count);
            for (var i = 0; i < count; i++) list.Add(read(ref this));
            return list;
        }
        public Vector2 Vector2() => new Vector2(Float(), Float());
        public Vector3 Vector3() => new Vector3(Float(), Float(), Float());
        public Quaternion Quaternion() => new Quaternion(Float(), Float(), Float(), Float());
        public Look Look() => new Look(Float(), Float());
        public Color Color() => new Color(Float(), Float(), Float(), Float());
    }

    internal sealed unsafe class Writer
    {
        private byte[] data = new byte[256];
        private int length;

        public byte[] Array => data;
        public int Length => length;
        public Writer Clear() { length = 0; return this; }
        private int Next(int count)
        {
            if (length + count > data.Length) System.Array.Resize(ref data, Math.Max(data.Length * 2, length + count));
            length += count;
            return length - count;
        }
        public void Byte(byte v)
        {
            // This can be another array afterwards.
            var i = Next(1);
            data[i] = v;
        }
        public void Bool(bool v) => Byte(v ? (byte)1 : (byte)0);
        public void ULong(ulong v)
        {
            for (; v >= 0x80; v >>= 7) Byte((byte)(v | 0x80));
            Byte((byte)v);
        }
        public void UInt(uint v) => ULong(v);
        public void Long(long v) => ULong((ulong)((v << 1) ^ (v >> 63)));
        public void Int(int v) => Long(v);
        public void Float(float v)
        {
            var bits = *(uint*)&v;
            var i = Next(4);
            for (var n = 0; n < 4; n++) data[i + n] = (byte)(bits >> n * 8);
        }
        public void Double(double v)
        {
            var bits = *(ulong*)&v;
            var i = Next(8);
            for (var n = 0; n < 8; n++) data[i + n] = (byte)(bits >> n * 8);
        }
        public void Text(string v)
        {
            v = v ?? "";
            var count = Encoding.UTF8.GetByteCount(v);
            UInt((uint)count);
            var i = Next(count);
            Encoding.UTF8.GetBytes(v, 0, v.Length, data, i);
        }
        public void Bytes(byte[] v)
        {
            UInt((uint)v.Length);
            var i = Next(v.Length);
            Buffer.BlockCopy(v, 0, data, i, v.Length);
        }
        public void Bytes(byte[] v, int from, int count)
        {
            UInt((uint)count);
            var i = Next(count);
            Buffer.BlockCopy(v, from, data, i, count);
        }
        /// <summary>Bytes without their number.</summary>
        public void Raw(byte[] v)
        {
            var i = Next(v.Length);
            Buffer.BlockCopy(v, 0, data, i, v.Length);
        }
        public void Vector2(Vector2 v) { Float(v.x); Float(v.y); }
        public void Vector3(Vector3 v) { Float(v.x); Float(v.y); Float(v.z); }
        public void Quaternion(Quaternion v) { Float(v.x); Float(v.y); Float(v.z); Float(v.w); }
        public void Look(Look v) { Float(v.Yaw); Float(v.Pitch); }
        public void Color(Color v) { Float(v.r); Float(v.g); Float(v.b); Float(v.a); }
    }

    internal static class Wire
    {
        // Calls can come in the middle of others: what the server does at once can make it show events.
        private static readonly Stack<Writer> spare = new Stack<Writer>();
        public static Writer Args()
        {
            if (!global::VeloxSL.Bridge.Engine.Loop.OnMainThread) throw new UnityException("The server can only be used on its main thread, from an event, a command, a coroutine or an update.");
            return spare.Count > 0 ? spare.Pop().Clear() : new Writer();
        }
        public static Reader Ask(uint id, Writer args)
        {
            try { return global::VeloxSL.Bridge.Server.Native.Ask(id, args.Array, args.Length); }
            finally { spare.Push(args); }
        }
        public static void Tell(uint id, Writer args)
        {
            // What the game's own code does while the copies are made has happened on the server already.
            if (global::VeloxSL.Bridge.Game.Handlers.Quiet) { spare.Push(args); return; }
            Ask(id, args);
            global::VeloxSL.Bridge.Game.Copies.Changed();
        }
    }

    /// <summary>Something of the server: a player, a door, an item...</summary>
    public abstract class Handle : IEquatable<Handle>
    {
        public uint Id { get; }
        protected Handle(uint id) => Id = id;
        public bool Equals(Handle other) => other is object && other.Id == Id && other.GetType() == GetType();
        public override bool Equals(object other) => Equals(other as Handle);
        public override int GetHashCode() => (int)Id;
        public static bool operator ==(Handle a, Handle b) => a is null ? b is null : a.Equals(b);
        public static bool operator !=(Handle a, Handle b) => !(a == b);
        public override string ToString() => GetType().Name + " " + Id;
    }

    /// <summary>Where a player looks, in degrees. -88 looks straight up and 88 straight down.</summary>
    public readonly struct Look
    {
        public readonly float Yaw, Pitch;
        public Look(float yaw, float pitch) { Yaw = yaw; Pitch = pitch; }
    }
}
