// What the weaver looks for. See Weaver.cs.
using System;

namespace VeloxSL.Bridge
{
    /// <summary>The methods of this class take the place of methods of a type.</summary>
    [AttributeUsage(AttributeTargets.Class)]
    internal sealed class OnAttribute : Attribute
    {
        public OnAttribute(Type type) { }
        /// <summary>For types nobody else can see: <c>Assembly|Full.Name/Nested</c>.</summary>
        public OnAttribute(string name) { }
    }
    /// <summary>Takes the place of the method with this name and these parameters. The object itself comes first.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class ReplaceAttribute : Attribute
    {
        public ReplaceAttribute() { }
        public ReplaceAttribute(string name) { }
    }
    /// <summary>Runs before the method. False keeps the method from running.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class BeforeAttribute : Attribute
    {
        public BeforeAttribute() { }
        public BeforeAttribute(string name) { }
    }
    /// <summary>It is no problem if the method is not there.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class OptionalAttribute : Attribute { }
#if !V14
    /// <summary>The method came with the version after 14.2.9.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class NewerAttribute : Attribute { }
#endif
    /// <summary>A file in which <see cref="Game.Handlers"/> calls who waits for something to happen.</summary>
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    internal sealed class TellsAttribute : Attribute
    {
        public TellsAttribute(string name) { }
    }
    /// <summary>Methods in which <see cref="Game.Handlers"/> has nothing to do, in a class called <c>Assembly|Full.Name</c>. They stay as they are.</summary>
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    internal sealed class PlainAttribute : Attribute
    {
        public PlainAttribute(string type, string methods) { }
    }
    /// <summary>Methods that do what a message of a client says, in a class called <c>Assembly|Full.Name</c>. When the server only asks what plugins say about
    /// a message, they tell <see cref="Game.Gate"/> that it came this far, and do nothing. With a star in front, the methods with this name in the classes
    /// that derive from it, without those in <paramref name="but"/>. With an ampersand, they also tell what they were called with. With an equals sign they leave
    /// at their very end, so that what plugins put in there runs. <c>Name@Type</c> is the one whose first parameter has this type.</summary>
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    internal sealed class StopAttribute : Attribute
    {
        public StopAttribute(string type, string methods, string but = "") { }
    }
    /// <summary>Methods that only change a copy, in a class called <c>Assembly|Full.Name</c>. A plugin that uses one gets a warning.</summary>
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    internal sealed class DeafAttribute : Attribute
    {
        public DeafAttribute(string type, string methods) { }
    }
}
