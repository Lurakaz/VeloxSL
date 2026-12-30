// The mathematics the engine does in native code.
using System;
using UnityEngine;

namespace VeloxSL.Bridge.Engine
{
    [On(typeof(Bounds))]
    internal static class CrossingPatches
    {
#if V14
        [Replace] static bool IntersectRayAABB(Ray ray, Bounds bounds, out float dist) => IntersectRayAABB(ref ray, ref bounds, out dist);
#endif
        [Replace, Newer] static bool IntersectRayAABB(ref Ray ray, ref Bounds bounds, out float dist)
        {
            float near = float.NegativeInfinity, far = float.PositiveInfinity;
            dist = 0;
            for (var i = 0; i < 3; i++)
            {
                float from = ray.origin[i], along = ray.direction[i], least = bounds.min[i], most = bounds.max[i];
                if (along == 0)
                {
                    if (from < least || from > most) return false;
                    continue;
                }
                float a = (least - from) / along, b = (most - from) / along;
                near = Math.Max(near, Math.Min(a, b));
                far = Math.Min(far, Math.Max(a, b));
            }
            // From inside the way back to where the ray came in counts.
            if (near > far || far < 0) return false;
            dist = near;
            return true;
        }
    }
    [On(typeof(Quaternion))]
    internal static class QuaternionPatches
    {
        [Replace, Newer] static Quaternion Internal_FromToRotation(ref Vector3 fromDirection, ref Vector3 toDirection)
        {
            float a = fromDirection.magnitude, b = toDirection.magnitude;
            if (a < 1e-6f || b < 1e-6f) return Quaternion.identity;
            Vector3 from = fromDirection / a, to = toDirection / b;
            var dot = Vector3.Dot(from, to);
            if (dot > 1 - 1e-6f) return Quaternion.identity;
            if (dot < -1 + 1e-6f)
            {
                // Half a turn around anything that stands upright on it.
                var side = Vector3.Cross(Vector3.right, from);
                if (side.sqrMagnitude < 1e-6f) side = Vector3.Cross(Vector3.up, from);
                side.Normalize();
                return new Quaternion(side.x, side.y, side.z, 0);
            }
            var axis = Vector3.Cross(from, to);
            var s = (float)Math.Sqrt((1 + dot) * 2);
            return new Quaternion(axis.x / s, axis.y / s, axis.z / s, s * 0.5f);
        }
        [Replace, Newer] static Quaternion Internal_Inverse(ref Quaternion rotation) => new Quaternion(-rotation.x, -rotation.y, -rotation.z, rotation.w);
        [Replace, Newer] static Quaternion Internal_Slerp(ref Quaternion a, ref Quaternion b, float t) => Slerp(a, b, Mathf.Clamp01(t));
        [Replace, Newer] static Quaternion Internal_SlerpUnclamped(ref Quaternion a, ref Quaternion b, float t) => Slerp(a, b, t);
        [Replace, Newer] static Quaternion Internal_Lerp(ref Quaternion a, ref Quaternion b, float t) => Lerp(a, b, Mathf.Clamp01(t));
        [Replace, Newer] static Quaternion Internal_LerpUnclamped(ref Quaternion a, ref Quaternion b, float t) => Lerp(a, b, t);
        private static Quaternion Slerp(Quaternion a, Quaternion b, float t)
        {
            var dot = Quaternion.Dot(a, b);
            if (dot < 0) { dot = -dot; b = new Quaternion(-b.x, -b.y, -b.z, -b.w); }
            if (dot >= 0.95f) return Lerp(a, b, t);
            var angle = Math.Acos(dot);
            var over = 1 / Math.Sin(angle);
            float p = (float)(Math.Sin(angle * (1 - t)) * over), q = (float)(Math.Sin(angle * t) * over);
            return new Quaternion(a.x * p + b.x * q, a.y * p + b.y * q, a.z * p + b.z * q, a.w * p + b.w * q);
        }
        private static Quaternion Lerp(Quaternion a, Quaternion b, float t)
        {
            var sign = Quaternion.Dot(a, b) < 0 ? -1 : 1;
            float p = 1 - t, q = t * sign;
            return Quaternion.Normalize(new Quaternion(a.x * p + b.x * q, a.y * p + b.y * q, a.z * p + b.z * q, a.w * p + b.w * q));
        }
        [Replace, Newer] static Quaternion Internal_FromEulerRad(ref Vector3 euler)
        {
            float sx = (float)Math.Sin(euler.x * 0.5f), cx = (float)Math.Cos(euler.x * 0.5f);
            float sy = (float)Math.Sin(euler.y * 0.5f), cy = (float)Math.Cos(euler.y * 0.5f);
            float sz = (float)Math.Sin(euler.z * 0.5f), cz = (float)Math.Cos(euler.z * 0.5f);
            // Around Z, then X, then Y.
            return new Quaternion(cy * sx * cz + sy * cx * sz, sy * cx * cz - cy * sx * sz, cy * cx * sz - sy * sx * cz, cy * cx * cz + sy * sx * sz);
        }
        [Replace, Newer] static Vector3 Internal_ToEulerRad(ref Quaternion rotation)
        {
            var q = Quaternion.Normalize(rotation);
            // The parts of the matrix that say how the turns around Y, X and Z were combined.
            float m12 = 2 * (q.y * q.z - q.x * q.w), m02 = 2 * (q.x * q.z + q.y * q.w), m22 = 1 - 2 * (q.x * q.x + q.y * q.y);
            float m10 = 2 * (q.x * q.y + q.z * q.w), m11 = 1 - 2 * (q.x * q.x + q.z * q.z), m01 = 2 * (q.x * q.y - q.z * q.w), m00 = 1 - 2 * (q.y * q.y + q.z * q.z);
            Vector3 euler;
            if (m12 >= 0.999f) euler = new Vector3(-Mathf.PI / 2, (float)Math.Atan2(-m01, m00), 0);
            else if (m12 <= -0.999f) euler = new Vector3(Mathf.PI / 2, (float)Math.Atan2(m01, m00), 0);
            else euler = new Vector3((float)Math.Asin(-m12), (float)Math.Atan2(m02, m22), (float)Math.Atan2(m10, m11));
            return new Vector3(Positive(euler.x), Positive(euler.y), Positive(euler.z));
        }
        private static float Positive(float angle) => angle < -0.0001f ? angle + 2 * Mathf.PI : angle;
        [Replace, Newer] static void Internal_ToAxisAngleRad(ref Quaternion q, out Vector3 axis, out float angle)
        {
            var n = Quaternion.Normalize(q);
            angle = 2 * (float)Math.Acos(Mathf.Clamp(n.w, -1, 1));
            var s = (float)Math.Sqrt(Math.Max(0, 1 - n.w * n.w));
            axis = s < 1e-4f ? Vector3.right : new Vector3(n.x / s, n.y / s, n.z / s);
        }
        [Replace, Newer] static Quaternion Internal_AngleAxis(float angle, ref Vector3 axis)
        {
            var length = axis.magnitude;
            if (length < 1e-6f) return Quaternion.identity;
            var half = angle * Mathf.Deg2Rad * 0.5f;
            var s = (float)Math.Sin(half) / length;
            return new Quaternion(axis.x * s, axis.y * s, axis.z * s, (float)Math.Cos(half));
        }
        [Replace, Newer] static Quaternion Internal_LookRotation(ref Vector3 forward, ref Vector3 upwards)
        {
            var length = forward.magnitude;
            if (length < 1e-6f) { Debug.Log("Look rotation viewing vector is zero"); return Quaternion.identity; }
            var z = forward / length;
            var x = Vector3.Cross(upwards, z);
            if (x.sqrMagnitude < 1e-12f) return Quaternion.FromToRotation(Vector3.forward, z);
            x.Normalize();
            var y = Vector3.Cross(z, x);
            return FromAxes(x, y, z);
        }
#if V14
        [Replace] static Quaternion FromToRotation(Vector3 fromDirection, Vector3 toDirection) => Internal_FromToRotation(ref fromDirection, ref toDirection);
        [Replace] static Quaternion Inverse(Quaternion rotation) => Internal_Inverse(ref rotation);
        [Replace("Slerp")] static Quaternion ClampedSlerp(Quaternion a, Quaternion b, float t) => Slerp(a, b, Mathf.Clamp01(t));
        [Replace] static Quaternion SlerpUnclamped(Quaternion a, Quaternion b, float t) => Slerp(a, b, t);
        [Replace("Lerp")] static Quaternion ClampedLerp(Quaternion a, Quaternion b, float t) => Lerp(a, b, Mathf.Clamp01(t));
        [Replace] static Quaternion LerpUnclamped(Quaternion a, Quaternion b, float t) => Lerp(a, b, t);
        [Replace] static Quaternion Internal_FromEulerRad(Vector3 euler) => Internal_FromEulerRad(ref euler);
        [Replace] static Vector3 Internal_ToEulerRad(Quaternion rotation) => Internal_ToEulerRad(ref rotation);
        [Replace] static void Internal_ToAxisAngleRad(Quaternion q, out Vector3 axis, out float angle) => Internal_ToAxisAngleRad(ref q, out axis, out angle);
        [Replace] static Quaternion AngleAxis(float angle, Vector3 axis) => Internal_AngleAxis(angle, ref axis);
        [Replace] static Quaternion LookRotation(Vector3 forward, Vector3 upwards) => Internal_LookRotation(ref forward, ref upwards);
#endif
        public static Quaternion FromAxes(Vector3 x, Vector3 y, Vector3 z)
        {
            var trace = x.x + y.y + z.z;
            Quaternion q;
            if (trace > 0)
            {
                var s = (float)Math.Sqrt(trace + 1) * 2;
                q = new Quaternion((y.z - z.y) / s, (z.x - x.z) / s, (x.y - y.x) / s, s / 4);
            }
            else if (x.x > y.y && x.x > z.z)
            {
                var s = (float)Math.Sqrt(1 + x.x - y.y - z.z) * 2;
                q = new Quaternion(s / 4, (y.x + x.y) / s, (z.x + x.z) / s, (y.z - z.y) / s);
            }
            else if (y.y > z.z)
            {
                var s = (float)Math.Sqrt(1 + y.y - x.x - z.z) * 2;
                q = new Quaternion((y.x + x.y) / s, s / 4, (z.y + y.z) / s, (z.x - x.z) / s);
            }
            else
            {
                var s = (float)Math.Sqrt(1 + z.z - x.x - y.y) * 2;
                q = new Quaternion((z.x + x.z) / s, (z.y + y.z) / s, s / 4, (x.y - y.x) / s);
            }
            return Quaternion.Normalize(q);
        }
    }

    [On(typeof(Matrix4x4))]
    internal static class MatrixPatches
    {
#if V14
        [Replace] static Matrix4x4 TRS(Vector3 pos, Quaternion q, Vector3 s) => Internal_TRS(ref pos, ref q, ref s);
        [Replace] static bool Inverse3DAffine(Matrix4x4 input, ref Matrix4x4 result) => Internal_Inverse3DAffine(ref input, ref result);
        [Replace] static Matrix4x4 Inverse(Matrix4x4 m) => Internal_Inverse(ref m);
        [Replace] static Matrix4x4 Transpose(Matrix4x4 m) => Internal_Transpose(ref m);
        [Replace] static Matrix4x4 LookAt(Vector3 from, Vector3 to, Vector3 up) => TRS(from, Quaternion.LookRotation(to - from, up), Vector3.one);
#endif
        [Replace, Newer] static Matrix4x4 Internal_TRS(ref Vector3 pos, ref Quaternion q, ref Vector3 s)
        {
            Vector3 x = q * Vector3.right * s.x, y = q * Vector3.up * s.y, z = q * Vector3.forward * s.z;
            return new Matrix4x4(x, y, z, new Vector4(pos.x, pos.y, pos.z, 1));
        }
        [Replace, Newer] static void Internal_SetTRS(ref Matrix4x4 m, ref Vector3 pos, ref Quaternion q, ref Vector3 s) => m = Internal_TRS(ref pos, ref q, ref s);
        [Replace, Newer] static bool Internal_Inverse3DAffine(ref Matrix4x4 input, ref Matrix4x4 result) { result = Internal_Inverse(ref input); return Determinant(ref input) != 0; }
        [Replace, Newer] static Matrix4x4 Internal_Inverse(ref Matrix4x4 m)
        {
            // Gauss and Jordan, with the largest number of each column.
            var a = new double[4, 8];
            for (var i = 0; i < 4; i++) for (var j = 0; j < 4; j++) { a[i, j] = m[i, j]; a[i, j + 4] = i == j ? 1 : 0; }
            for (var c = 0; c < 4; c++)
            {
                var pivot = c;
                for (var i = c + 1; i < 4; i++) if (Math.Abs(a[i, c]) > Math.Abs(a[pivot, c])) pivot = i;
                if (Math.Abs(a[pivot, c]) < 1e-20) return Matrix4x4.zero;
                for (var j = 0; j < 8; j++) { var t = a[c, j]; a[c, j] = a[pivot, j]; a[pivot, j] = t; }
                var over = 1 / a[c, c];
                for (var j = 0; j < 8; j++) a[c, j] *= over;
                for (var i = 0; i < 4; i++)
                {
                    if (i == c) continue;
                    var f = a[i, c];
                    for (var j = 0; j < 8; j++) a[i, j] -= f * a[c, j];
                }
            }
            var r = new Matrix4x4();
            for (var i = 0; i < 4; i++) for (var j = 0; j < 4; j++) r[i, j] = (float)a[i, j + 4];
            return r;
        }
        [Replace, Newer] static Matrix4x4 Internal_Transpose(ref Matrix4x4 m)
        {
            var r = new Matrix4x4();
            for (var i = 0; i < 4; i++) for (var j = 0; j < 4; j++) r[i, j] = m[j, i];
            return r;
        }
        [Replace("GetDeterminant")] static float Determinant(ref Matrix4x4 m)
        {
            float Minor(ref Matrix4x4 n, int row)
            {
                int a = row == 0 ? 1 : 0, b = row <= 1 ? 2 : 1, c = row <= 2 ? 3 : 2;
                return n[a, 1] * (n[b, 2] * n[c, 3] - n[c, 2] * n[b, 3]) - n[b, 1] * (n[a, 2] * n[c, 3] - n[c, 2] * n[a, 3]) + n[c, 1] * (n[a, 2] * n[b, 3] - n[b, 2] * n[a, 3]);
            }
            return m[0, 0] * Minor(ref m, 0) - m[1, 0] * Minor(ref m, 1) + m[2, 0] * Minor(ref m, 2) - m[3, 0] * Minor(ref m, 3);
        }
        [Replace] static bool IsIdentity(ref Matrix4x4 m) => m == Matrix4x4.identity;
        [Replace] static bool ValidTRS(ref Matrix4x4 m) => m.m30 == 0 && m.m31 == 0 && m.m32 == 0 && m.m33 == 1;
        [Replace] static Quaternion GetRotation(ref Matrix4x4 m)
        {
            Vector3 x = ((Vector3)m.GetColumn(0)).normalized, y = ((Vector3)m.GetColumn(1)).normalized, z = ((Vector3)m.GetColumn(2)).normalized;
            if (Vector3.Dot(Vector3.Cross(x, y), z) < 0) x = -x;
            return QuaternionPatches.FromAxes(x, y, z);
        }
        [Replace] static Vector3 GetLossyScale(ref Matrix4x4 m)
        {
            Vector3 x = m.GetColumn(0), y = m.GetColumn(1), z = m.GetColumn(2);
            return new Vector3(Vector3.Dot(Vector3.Cross(x, y), z) < 0 ? -x.magnitude : x.magnitude, y.magnitude, z.magnitude);
        }
    }

    [On(typeof(Mathf))]
    internal static class MathfPatches
    {
        [Replace] static float GammaToLinearSpace(float value) =>
            value <= 0.04045f ? value / 12.92f : value < 1 ? (float)Math.Pow((value + 0.055f) / 1.055f, 2.4f) : (float)Math.Pow(value, 2.2f);
        [Replace] static float LinearToGammaSpace(float value) =>
            value <= 0 ? 0 : value <= 0.0031308f ? 12.92f * value : value < 1 ? 1.055f * (float)Math.Pow(value, 1 / 2.4) - 0.055f : (float)Math.Pow(value, 1 / 2.2);
        [Replace] static float PerlinNoise1D(float x) => PerlinNoise(x, 0);
        // The improved noise of Ken Perlin, moved to the numbers from 0 to 1.
        [Replace] static float PerlinNoise(float x, float y)
        {
            x = Math.Abs(x); y = Math.Abs(y);
            int xi = (int)x & 255, yi = (int)y & 255;
            x -= (int)x; y -= (int)y;
            float u = Fade(x), v = Fade(y);
            int a = p[xi] + yi, b = p[(xi + 1) & 255] + yi;
            float Corner(int hash, float dx, float dy) => Slope(p[p[hash & 255] & 255], dx, dy);
            var low = Mix(Corner(a, x, y), Corner(b, x - 1, y), u);
            var high = Mix(Corner(a + 1, x, y - 1), Corner(b + 1, x - 1, y - 1), u);
            return (Mix(low, high, v) + 0.69f) / 1.483f;
        }
        private static float Fade(float t) => t * t * t * (t * (t * 6 - 15) + 10);
        private static float Mix(float a, float b, float t) => a + (b - a) * t;
        private static float Slope(int hash, float x, float y)
        {
            var h = hash & 15;
            float u = h < 8 ? x : y, v = h < 4 ? y : h == 12 || h == 14 ? x : 0;
            return ((h & 1) == 0 ? u : -u) + ((h & 2) == 0 ? v : -v);
        }
        private static readonly byte[] p =
        {
            151,160,137,91,90,15,131,13,201,95,96,53,194,233,7,225,140,36,103,30,69,142,8,99,37,240,21,10,23,190,6,148,247,120,234,75,0,26,197,62,94,252,219,203,117,35,11,32,57,177,33,
            88,237,149,56,87,174,20,125,136,171,168,68,175,74,165,71,134,139,48,27,166,77,146,158,231,83,111,229,122,60,211,133,230,220,105,92,41,55,46,245,40,244,102,143,54,65,25,63,161,
            1,216,80,73,209,76,132,187,208,89,18,169,200,196,135,130,116,188,159,86,164,100,109,198,173,186,3,64,52,217,226,250,124,123,5,202,38,147,118,126,255,82,85,212,207,206,59,227,47,
            16,58,17,182,189,28,42,223,183,170,213,119,248,152,2,44,154,163,70,221,153,101,155,167,43,172,9,129,22,39,253,19,98,108,110,79,113,224,232,178,185,112,104,218,246,97,228,251,34,
            242,193,238,210,144,12,191,179,162,241,81,51,145,235,249,14,239,107,49,192,214,31,181,199,106,157,184,84,204,176,115,121,50,45,127,4,150,254,138,236,205,93,222,114,67,29,24,72,
            243,141,128,195,78,66,215,61,156,180,
        };
    }

    /// <summary>The random numbers of the engine: Marsaglia's xorshift with 128 bits, so that a seed gives what it gives in the game.</summary>
    [On(typeof(UnityEngine.Random))]
    internal static class RandomPatches
    {
        private static uint x, y, z, w;
        static RandomPatches() => InitState(Guid.NewGuid().GetHashCode());
        private static uint Next()
        {
            var t = x ^ (x << 11);
            x = y; y = z; z = w;
            return w = w ^ (w >> 19) ^ t ^ (t >> 8);
        }
        private static float Part() => (Next() & 0x7fffff) * (1f / 8388607f);
        private static float Between(float min, float max) { var t = Part(); return min * t + (1 - t) * max; }
        [Replace] static void InitState(int seed)
        {
            x = (uint)seed;
            y = x * 1812433253u + 1;
            z = y * 1812433253u + 1;
            w = z * 1812433253u + 1;
        }
        [Replace] static int get_seed() => (int)x;
        [Replace] static void set_seed(int value) => InitState(value);
        [Replace] static float Range(float minInclusive, float maxInclusive) => Between(minInclusive, maxInclusive);
        [Replace] static int RandomRangeInt(int minInclusive, int maxExclusive)
        {
            if (minInclusive == maxExclusive) return minInclusive;
            return minInclusive < maxExclusive
                ? (int)(Next() % (uint)(maxExclusive - minInclusive)) + minInclusive
                : minInclusive - (int)(Next() % (uint)(minInclusive - maxExclusive));
        }
        [Replace] static float get_value() => Part();
        [Replace] static unsafe UnityEngine.Random.State get_state() { UnityEngine.Random.State s = default; var p = (uint*)&s; p[0] = x; p[1] = y; p[2] = z; p[3] = w; return s; }
        [Replace] static unsafe void set_state(UnityEngine.Random.State value) { var p = (uint*)&value; x = p[0]; y = p[1]; z = p[2]; w = p[3]; }
        private static Vector3 Direction()
        {
            var up = Between(-1, 1);
            var a = Between(0, 2 * Mathf.PI);
            var r = (float)Math.Sqrt(Math.Max(0, 1 - up * up));
            return new Vector3(r * (float)Math.Cos(a), r * (float)Math.Sin(a), up);
        }
        [Replace] static Vector3 get_onUnitSphere() => Direction();
        [Replace] static Vector3 get_insideUnitSphere() { var d = Direction(); return d * (float)Math.Pow(Part(), 1 / 3.0); }
        [Replace] static void GetRandomUnitCircle(out Vector2 output)
        {
            var a = Between(0, 2 * Mathf.PI);
            var r = (float)Math.Sqrt(Between(0, 1));
            output = new Vector2(r * (float)Math.Cos(a), r * (float)Math.Sin(a));
        }
        [Replace, Newer] static Vector2 get_onUnitCircle() { var a = Between(0, 2 * Mathf.PI); return new Vector2((float)Math.Cos(a), (float)Math.Sin(a)); }
        [Replace] static Quaternion get_rotation()
        {
            var q = new Quaternion(Between(-1, 1), Between(-1, 1), Between(-1, 1), Between(-1, 1));
            q = Quaternion.Normalize(q);
            return q.w < 0 ? new Quaternion(-q.x, -q.y, -q.z, -q.w) : q;
        }
        [Replace] static Quaternion get_rotationUniform()
        {
            float u = Part(), v = Between(0, 2 * Mathf.PI), t = Between(0, 2 * Mathf.PI);
            float a = (float)Math.Sqrt(1 - u), b = (float)Math.Sqrt(u);
            return new Quaternion(a * (float)Math.Sin(v), a * (float)Math.Cos(v), b * (float)Math.Sin(t), b * (float)Math.Cos(t));
        }
    }

    [On(typeof(ColorUtility))]
    internal static class ColorUtilityPatches
    {
        private static readonly System.Collections.Generic.Dictionary<string, uint> names = new System.Collections.Generic.Dictionary<string, uint>
        {
            ["red"] = 0xff0000ff, ["cyan"] = 0x00ffffff, ["blue"] = 0x0000ffff, ["darkblue"] = 0x0000a0ff, ["lightblue"] = 0xadd8e6ff, ["purple"] = 0x800080ff, ["yellow"] = 0xffff00ff,
            ["lime"] = 0x00ff00ff, ["fuchsia"] = 0xff00ffff, ["white"] = 0xffffffff, ["silver"] = 0xc0c0c0ff, ["grey"] = 0x808080ff, ["black"] = 0x000000ff, ["orange"] = 0xffa500ff,
            ["brown"] = 0xa52a2aff, ["maroon"] = 0x800000ff, ["green"] = 0x008000ff, ["olive"] = 0x808000ff, ["navy"] = 0x000080ff, ["teal"] = 0x008080ff, ["aqua"] = 0x00ffffff, ["magenta"] = 0xff00ffff,
        };
        [Replace] static bool DoTryParseHtmlColor(string htmlString, out Color32 color)
        {
            color = new Color32(255, 255, 255, 255);
            if (string.IsNullOrEmpty(htmlString)) return false;
            uint value;
            if (htmlString[0] == '#')
            {
                var digits = htmlString.Substring(1);
                if (digits.Length == 3 || digits.Length == 4)
                {
                    var wide = "";
                    foreach (var c in digits) wide += new string(c, 2);
                    digits = wide;
                }
                if (digits.Length == 6) digits += "ff";
                if (digits.Length != 8 || !uint.TryParse(digits, System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out value)) return false;
            }
            else if (!names.TryGetValue(htmlString.ToLowerInvariant(), out value)) return false;
            color = new Color32((byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value);
            return true;
        }
    }
}
