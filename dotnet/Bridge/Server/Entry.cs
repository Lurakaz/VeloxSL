// What the server calls.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using Patina;

[assembly: AssemblyTitle("VeloxSL.Bridge")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace VeloxSL.Bridge.Server
{
    /// <summary>The server calls <see cref="Run"/>, and nothing else.</summary>
    public static unsafe class Entry
    {
        private enum Op { Start, Event, Tick, Command, Message, Stop, Describe, Examine }

        /// <summary>1 if it went well, 0 if the log has more.</summary>
        public static int Run(int op, int index, IntPtr data, int length)
        {
            Native.Version++;
            try
            {
                switch ((Op)op)
                {
                    case Op.Start:
                    {
                        var r = new Reader((byte*)data, length);
                        Native.DataPath = r.Text();
                        Native.Managed = r.Text();
                        Native.AppFolder = r.Text();
                        Native.ConfigFolder = r.Text();
                        Native.GameVersion = r.Text();
                        Native.UnityVersion = r.Text();
                        Native.VeloxSL = r.Text();
                        Native.Port = (ushort)r.UInt();
                        Engine.Clock.Offset = r.Double();
                        Host.Begin();
                        return 1;
                    }
                    case Op.Event: Host.Event(index, (byte*)data, length); return 1;
                    case Op.Tick:
                    {
                        var r = new Reader((byte*)data, length);
                        Host.Tick(r.Double(), r.Float());
                        return 1;
                    }
                    case Op.Command: Host.Command(index, (byte*)data, length); return 1;
                    case Op.Message: Host.Message((uint)index, (byte*)data, length); return 1;
                    case Op.Examine: Game.Gate.Examine((uint)index, (byte*)data, length); return 1;
                    case Op.Stop: Host.Stop(); return 1;
                    case Op.Describe: Host.Describe(); return 1;
                    default: return 0;
                }
            }
            catch (Exception e)
            {
                Log.Write(Log.Error, "LabAPI support failed in " + (Op)op + ": " + e);
                return 0;
            }
            finally { Host.Leave(); }
        }
    }
}

namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit { }
}
namespace Patina
{
    /// <summary>Something that happens in the game.</summary>
    public abstract class Event
    {
        /// <summary>Whether handlers can change it.</summary>
        public abstract bool CanChange { get; }
        internal abstract void Write(Writer w);
    }
    /// <summary>Something that is about to happen.</summary>
    public abstract class CancellableEvent : Event
    {
        public bool Allowed { get; set; }
    }
}
