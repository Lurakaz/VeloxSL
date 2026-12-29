// The other modules of the engine: animations, sounds, physics.
using System;
using System.Collections.Generic;
using VeloxSL.Bridge;
using UnityEngine;

namespace VeloxSL.Bridge.Engine
{
    [On("UnityEngine.CoreModule|UnityEngine.Bindings.ThrowHelper")]
    internal static class ThrowPatches
    {
        /// <summary>Materials and the like have nothing behind them here. What is done to them does nothing, as long as they exist.</summary>
        [Replace] static void ThrowNullReferenceException(object obj)
        {
            if (!(obj is UnityEngine.Object thing) || thing == null) throw new NullReferenceException("Object reference not set to an instance of an object.");
        }
    }
    [On(typeof(Animator))]
    internal static class AnimatorPatches
    {
        private static readonly uint[] table = Table();
        private static uint[] Table()
        {
            var table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                var c = i;
                for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xedb88320 ^ (c >> 1) : c >> 1;
                table[i] = c;
            }
            return table;
        }
        /// <summary>The engine knows names of animations by their CRC-32.</summary>
        [Replace] static int StringToHash(string name)
        {
            var hash = 0xffffffff;
            foreach (var b in System.Text.Encoding.UTF8.GetBytes(name ?? "")) hash = table[(hash ^ b) & 0xff] ^ (hash >> 8);
            return (int)~hash;
        }
    }
}
