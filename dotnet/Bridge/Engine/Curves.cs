// Curves and gradients, which are native code in the engine. Hints with effects are made of curves.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace VeloxSL.Bridge.Engine
{
    internal sealed class Curve
    {
        public readonly List<Keyframe> Keys = new List<Keyframe>();
        public WrapMode Before = WrapMode.ClampForever, After = WrapMode.ClampForever;
    }
    internal static class Curves
    {
        private static readonly ConditionalWeakTable<AnimationCurve, Curve> all = new ConditionalWeakTable<AnimationCurve, Curve>();
        public static Curve Of(AnimationCurve curve) => all.GetOrCreateValue(curve ?? throw new NullReferenceException());
        public static AnimationCurve Read(ref Assets.Cursor c)
        {
            var made = World.New<AnimationCurve>();
            GC.SuppressFinalize(made);
            var curve = Of(made);
            var count = c.Int();
            for (var i = 0; i < count; i++)
            {
                var k = new Keyframe(c.Float(), c.Float(), c.Float(), c.Float());
                k.weightedMode = (WeightedMode)c.Int();
                k.inWeight = c.Float();
                k.outWeight = c.Float();
                curve.Keys.Add(k);
            }
            curve.Before = Kept(c.Int());
            curve.After = Kept(c.Int());
            c.Int();
            return made;
        }
        /// <summary>A copy of an object has curves of its own.</summary>
        public static AnimationCurve Copy(AnimationCurve from)
        {
            var made = World.New<AnimationCurve>();
            GC.SuppressFinalize(made);
            var (curve, before) = (Of(made), Of(from));
            curve.Keys.AddRange(before.Keys);
            (curve.Before, curve.After) = (before.Before, before.After);
            return made;
        }
        /// <summary>The numbers of the engine's own files.</summary>
        private static WrapMode Kept(int number) => number == 0 ? WrapMode.PingPong : number == 1 ? WrapMode.Loop : WrapMode.ClampForever;

        /// <summary>The time between the first and the last key that stands for one outside.</summary>
        public static float Inside(float time, float first, float last, WrapMode mode)
        {
            if (last <= first) return first;
            switch (mode)
            {
                case WrapMode.Loop: return first + Mathf.Repeat(time - first, last - first);
                case WrapMode.PingPong: return first + Mathf.PingPong(time - first, last - first);
                default: return Mathf.Clamp(time, first, last);
            }
        }
        /// <summary>A slope between those to the keys on both sides.</summary>
        public static void Smooth(List<Keyframe> keys, int index, float weight)
        {
            if (index < 0 || index >= keys.Count || keys.Count < 2) return;
            float Slope(int from) => keys[from + 1].time == keys[from].time ? 0 : (keys[from + 1].value - keys[from].value) / (keys[from + 1].time - keys[from].time);
            var slope = index == 0 ? Slope(0) : index == keys.Count - 1 ? Slope(index - 1) : (1 + weight) * 0.5f * Slope(index - 1) + (1 - weight) * 0.5f * Slope(index);
            var key = keys[index];
            key.inTangent = key.outTangent = slope;
            keys[index] = key;
        }
    }
    [On(typeof(AnimationCurve))]
    internal static class CurvePatches
    {
        [Replace(".ctor")] static void New(AnimationCurve self, Keyframe[] keys) => set_keys(self, keys);
        [Replace(".ctor")] static void New(AnimationCurve self) => Curves.Of(self).Keys.Clear();
        [Replace(".ctor"), Optional] static void New(AnimationCurve self, IntPtr ptr) => Curves.Of(self).Keys.Clear();
        [Replace] static void Finalize(AnimationCurve self) { }
        [Replace] static int get_length(AnimationCurve self) => Curves.Of(self).Keys.Count;
        [Replace] static Keyframe GetKey(AnimationCurve self, int index) => Curves.Of(self).Keys[index];
        [Replace] static Keyframe[] get_keys(AnimationCurve self) => Curves.Of(self).Keys.ToArray();
        [Replace] static void set_keys(AnimationCurve self, Keyframe[] value)
        {
            var keys = Curves.Of(self).Keys;
            keys.Clear();
            if (value == null) return;
            // The first of several at the same time counts.
            foreach (var key in value) Put(keys, key);
        }
        [Replace, Newer] static Keyframe[] GetKeysArray(AnimationCurve self) => Curves.Of(self).Keys.ToArray();
        [Replace, Newer] static void GetKeysWithSpan(AnimationCurve self, Span<Keyframe> keys) { var all = Curves.Of(self).Keys; for (var i = 0; i < all.Count && i < keys.Length; i++) keys[i] = all[i]; }
        [Replace, Newer] static void SetKeys(AnimationCurve self, ReadOnlySpan<Keyframe> keys) => set_keys(self, keys.ToArray());
#if V14
        [Replace] static Keyframe[] GetKeys(AnimationCurve self) => Curves.Of(self).Keys.ToArray();
        [Replace] static void SetKeys(AnimationCurve self, Keyframe[] keys) => set_keys(self, keys);
#endif
        [Replace] static void ClearKeys(AnimationCurve self) => Curves.Of(self).Keys.Clear();
        [Replace] static void RemoveKey(AnimationCurve self, int index) => Curves.Of(self).Keys.RemoveAt(index);
        [Replace] static int MoveKey(AnimationCurve self, int index, Keyframe key) { var keys = Curves.Of(self).Keys; keys.RemoveAt(index); return Put(keys, key); }
        [Replace] static int AddKey(AnimationCurve self, float time, float value)
        {
            var keys = Curves.Of(self).Keys;
            var at = Put(keys, new Keyframe(time, value));
            if (at >= 0) for (var i = at - 1; i <= at + 1; i++) Curves.Smooth(keys, i, 0);
            return at;
        }
        [Replace] static int AddKey_Internal(AnimationCurve self, Keyframe key) => Put(Curves.Of(self).Keys, key);
        private static int Put(List<Keyframe> keys, Keyframe key)
        {
            var at = keys.FindIndex(k => k.time >= key.time);
            if (at >= 0 && keys[at].time == key.time) return -1;
            if (at < 0) at = keys.Count;
            keys.Insert(at, key);
            return at;
        }
        [Replace] static void SmoothTangents(AnimationCurve self, int index, float weight) => Curves.Smooth(Curves.Of(self).Keys, index, weight);
        [Replace] static WrapMode get_preWrapMode(AnimationCurve self) => Curves.Of(self).Before;
        [Replace] static void set_preWrapMode(AnimationCurve self, WrapMode value) => Curves.Of(self).Before = Known(value);
        [Replace] static WrapMode get_postWrapMode(AnimationCurve self) => Curves.Of(self).After;
        [Replace] static void set_postWrapMode(AnimationCurve self, WrapMode value) => Curves.Of(self).After = Known(value);
        private static WrapMode Known(WrapMode mode) => mode == WrapMode.Loop || mode == WrapMode.PingPong ? mode : WrapMode.ClampForever;
        [Replace] static void CopyFrom(AnimationCurve self, AnimationCurve other)
        {
            var (to, from) = (Curves.Of(self), Curves.Of(other));
            if (to == from) return;
            to.Keys.Clear();
            to.Keys.AddRange(from.Keys);
            (to.Before, to.After) = (from.Before, from.After);
        }
        [Replace] static bool Equals(AnimationCurve self, object o) => o is AnimationCurve other && Equals(self, other);
        [Replace] static bool Equals(AnimationCurve self, AnimationCurve other)
        {
            if (other is null) return false;
            var (a, b) = (Curves.Of(self), Curves.Of(other));
            if (a == b) return true;
            if (a.Keys.Count != b.Keys.Count || a.Before != b.Before || a.After != b.After) return false;
            for (var i = 0; i < a.Keys.Count; i++) if (!a.Keys[i].Equals(b.Keys[i])) return false;
            return true;
        }
        [Replace] static int GetHashCode(AnimationCurve self) { var hash = 17; foreach (var key in Curves.Of(self).Keys) hash = hash * 31 + key.time.GetHashCode() * 7 + key.value.GetHashCode(); return hash; }
        [Replace] static float Evaluate(AnimationCurve self, float time)
        {
            var curve = Curves.Of(self);
            var keys = curve.Keys;
            if (keys.Count == 0) return 0;
            var last = keys[keys.Count - 1];
            if (time < keys[0].time) time = Curves.Inside(time, keys[0].time, last.time, curve.Before);
            else if (time > last.time) time = Curves.Inside(time, keys[0].time, last.time, curve.After);
            if (time <= keys[0].time) return keys[0].value;
            if (time >= last.time) return last.value;
            var i = 0;
            while (keys[i + 1].time <= time) i++;
            Keyframe a = keys[i], b = keys[i + 1];
            float width = b.time - a.time, t = (time - a.time) / width;
            if (float.IsInfinity(a.outTangent) || float.IsInfinity(b.inTangent)) return a.value;
            float t2 = t * t, t3 = t2 * t;
            return (2 * t3 - 3 * t2 + 1) * a.value + (t3 - 2 * t2 + t) * width * a.outTangent + (3 * t2 - 2 * t3) * b.value + (t3 - t2) * width * b.inTangent;
        }
    }

    internal sealed class Shades
    {
        public GradientColorKey[] Colors = { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) };
        public GradientAlphaKey[] Alphas = { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) };
        public GradientMode Mode;
        public ColorSpace Space = ColorSpace.Uninitialized;
    }
    internal static class Gradients
    {
        private static readonly ConditionalWeakTable<Gradient, Shades> all = new ConditionalWeakTable<Gradient, Shades>();
        public static Shades Of(Gradient gradient) => all.GetOrCreateValue(gradient ?? throw new NullReferenceException());
        public static Gradient Copy(Gradient from)
        {
            var made = World.New<Gradient>();
            GC.SuppressFinalize(made);
            var (shades, before) = (Of(made), Of(from));
            (shades.Colors, shades.Alphas, shades.Mode, shades.Space) = ((GradientColorKey[])before.Colors.Clone(), (GradientAlphaKey[])before.Alphas.Clone(), before.Mode, before.Space);
            return made;
        }
        /// <summary>Eight keys of four numbers, their times, and how many of them count.</summary>
        public static Gradient Read(ref Assets.Cursor c)
        {
            var made = World.New<Gradient>();
            GC.SuppressFinalize(made);
            var colors = new Color[8];
            for (var i = 0; i < 8; i++) colors[i] = new Color(c.Float(), c.Float(), c.Float(), c.Float());
            var times = new float[16];
            for (var i = 0; i < 16; i++) { times[i] = BitConverter.ToUInt16(c.Data, c.At) / 65535f; c.At += 2; }
            var shades = Of(made);
            shades.Mode = (GradientMode)c.Data[c.At];
            shades.Space = (ColorSpace)(sbyte)c.Data[c.At + 1];
            int some = Math.Min((int)c.Data[c.At + 2], 8), others = Math.Min((int)c.Data[c.At + 3], 8);
            c.At += 4;
            c.Align();
            shades.Colors = new GradientColorKey[some];
            for (var i = 0; i < some; i++) shades.Colors[i] = new GradientColorKey(new Color(colors[i].r, colors[i].g, colors[i].b), times[i]);
            shades.Alphas = new GradientAlphaKey[others];
            for (var i = 0; i < others; i++) shades.Alphas[i] = new GradientAlphaKey(colors[i].a, times[8 + i]);
            return made;
        }
    }
    [On(typeof(Gradient))]
    internal static class GradientPatches
    {
        [Replace(".ctor")] static void New(Gradient self) => Gradients.Of(self);
        [Replace(".ctor")] static void New(Gradient self, IntPtr ptr) => Gradients.Of(self);
        [Replace] static void Finalize(Gradient self) { }
        [Replace] static GradientColorKey[] get_colorKeys(Gradient self) => (GradientColorKey[])Gradients.Of(self).Colors.Clone();
        [Replace] static void set_colorKeys(Gradient self, GradientColorKey[] value)
        {
            var keys = (GradientColorKey[])(value ?? Array.Empty<GradientColorKey>()).Clone();
            Array.Sort(keys, (a, b) => a.time.CompareTo(b.time));
            Gradients.Of(self).Colors = keys;
        }
        [Replace] static GradientAlphaKey[] get_alphaKeys(Gradient self) => (GradientAlphaKey[])Gradients.Of(self).Alphas.Clone();
        [Replace] static void set_alphaKeys(Gradient self, GradientAlphaKey[] value)
        {
            var keys = (GradientAlphaKey[])(value ?? Array.Empty<GradientAlphaKey>()).Clone();
            Array.Sort(keys, (a, b) => a.time.CompareTo(b.time));
            Gradients.Of(self).Alphas = keys;
        }
        [Replace, Newer] static int get_colorKeyCount(Gradient self) => Gradients.Of(self).Colors.Length;
        [Replace, Newer] static int get_alphaKeyCount(Gradient self) => Gradients.Of(self).Alphas.Length;
        [Replace, Newer] static void SetColorKeys(Gradient self, ReadOnlySpan<GradientColorKey> keys) => set_colorKeys(self, keys.ToArray());
        [Replace, Newer] static void SetAlphaKeys(Gradient self, ReadOnlySpan<GradientAlphaKey> keys) => set_alphaKeys(self, keys.ToArray());
        [Replace] static void SetKeys(Gradient self, GradientColorKey[] colorKeys, GradientAlphaKey[] alphaKeys) { set_colorKeys(self, colorKeys); set_alphaKeys(self, alphaKeys); }
        [Replace, Newer] static void SetKeys(Gradient self, ReadOnlySpan<GradientColorKey> colorKeys, ReadOnlySpan<GradientAlphaKey> alphaKeys) => SetKeys(self, colorKeys.ToArray(), alphaKeys.ToArray());
        [Replace] static GradientMode get_mode(Gradient self) => Gradients.Of(self).Mode;
        [Replace] static void set_mode(Gradient self, GradientMode value) => Gradients.Of(self).Mode = value;
        [Replace] static ColorSpace get_colorSpace(Gradient self) => Gradients.Of(self).Space;
        [Replace] static void set_colorSpace(Gradient self, ColorSpace value) => Gradients.Of(self).Space = value;
        [Replace] static bool Equals(Gradient self, object o) => o is Gradient other && Equals(self, other);
        [Replace] static bool Equals(Gradient self, Gradient other)
        {
            if (other is null) return false;
            var (a, b) = (Gradients.Of(self), Gradients.Of(other));
            if (a.Mode != b.Mode || a.Colors.Length != b.Colors.Length || a.Alphas.Length != b.Alphas.Length) return false;
            for (var i = 0; i < a.Colors.Length; i++) if (a.Colors[i].color != b.Colors[i].color || a.Colors[i].time != b.Colors[i].time) return false;
            for (var i = 0; i < a.Alphas.Length; i++) if (a.Alphas[i].alpha != b.Alphas[i].alpha || a.Alphas[i].time != b.Alphas[i].time) return false;
            return true;
        }
        [Replace] static int GetHashCode(Gradient self) { var hash = 17; foreach (var key in Gradients.Of(self).Colors) hash = hash * 31 + key.color.GetHashCode() + key.time.GetHashCode(); return hash; }
        [Replace] static Color Evaluate(Gradient self, float time)
        {
            var g = Gradients.Of(self);
            time = Mathf.Clamp01(time);
            var color = Color.white;
            if (g.Colors.Length > 0)
            {
                var i = Array.FindIndex(g.Colors, k => k.time >= time);
                if (i < 0) color = g.Colors[g.Colors.Length - 1].color;
                else if (i == 0 || g.Mode == GradientMode.Fixed) color = g.Colors[i].color;
                else color = Color.LerpUnclamped(g.Colors[i - 1].color, g.Colors[i].color, (time - g.Colors[i - 1].time) / (g.Colors[i].time - g.Colors[i - 1].time));
            }
            color.a = 1;
            if (g.Alphas.Length > 0)
            {
                var i = Array.FindIndex(g.Alphas, k => k.time >= time);
                if (i < 0) color.a = g.Alphas[g.Alphas.Length - 1].alpha;
                else if (i == 0 || g.Mode == GradientMode.Fixed) color.a = g.Alphas[i].alpha;
                else color.a = Mathf.LerpUnclamped(g.Alphas[i - 1].alpha, g.Alphas[i].alpha, (time - g.Alphas[i - 1].time) / (g.Alphas[i].time - g.Alphas[i - 1].time));
            }
            return color;
        }
    }
}
