// Prepares the game's own .NET files, on the computer of whoever runs the server, so that plugins written for LabAPI can
// run without the game: what would talk to the engine or to the original server talks to VeloxSL instead.
//
// Nothing of the game is part of VeloxSL. This program reads the files of the dedicated server next to it and writes
// changed copies to a cache. It runs once per version of these files.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

namespace VeloxSL.Weaving
{
    /// <summary>One method of the bridge and the member it takes the place of.</summary>
    internal sealed class Patch
    {
        public MethodDefinition By;
        public TypeReference On;
        public string Name;
        public bool Before;
        public bool Optional;
        public bool Used;
        public override string ToString() => On.FullName + "::" + Name;
    }

    public static class Weaver
    {
        private const string Bridge = "VeloxSL.Bridge";
        /// <summary>What the bridge calls the file with the game's own code. That is its name in 15.0.</summary>
        private const string Game = "Northwood.SCPSL";
        private static bool older;
        private static string Its(string name) => older && name.Split('|')[0] == Game ? "Assembly-CSharp" + name.Substring(Game.Length) : name;

        /// <summary>weaver [managed folder] [bridge dll] [output folder] [more folders with DLLs]
        /// or, to build the bridge: weaver --open [managed folder] [output folder] [more folders with DLLs]</summary>
        public static int Main(string[] args)
        {
            try
            {
                if (args[0] == "--public") { Public(args[1], args.Skip(2).ToArray()); return 0; }
                if (args[0] == "--open") { Open(new[] { args[1] }.Concat(args.Skip(3)).ToArray(), args[2]); return 0; }
                Run(args[0], args[1], args[2], args.Skip(3).ToArray(), Console.Error.WriteLine);
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("The game's .NET files could not be prepared: " + e);
                return 1;
            }
        }

        public static void Run(string managed, string bridgePath, string output, string[] more, Action<string> log)
        {
            Directory.CreateDirectory(output);
            older = !File.Exists(Path.Combine(managed, Game + ".dll"));
            var resolver = new Resolver(new[] { managed, Path.GetDirectoryName(Path.GetFullPath(bridgePath)) }.Concat(more).ToArray());
            var reading = new ReaderParameters { AssemblyResolver = resolver, InMemory = true };
            using (var bridge = AssemblyDefinition.ReadAssembly(bridgePath, reading))
            {
                resolver.Add(bridge);
                var patches = Patches(bridge.MainModule).ToList();
                var wanted = new HashSet<string>();
                foreach (var patch in patches) wanted.Add(Scope(patch.On));
                var told = new HashSet<string>(bridge.CustomAttributes.Where(a => a.AttributeType.Name == "TellsAttribute").Select(a => Its((string)a.ConstructorArguments[0].Value)));
                wanted.UnionWith(told);
                // Plugins can use any part of the engine, and none of them is there.
                wanted.UnionWith(Directory.GetFiles(managed, "UnityEngine*.dll").Select(Path.GetFileNameWithoutExtension));
                var deaf = bridge.CustomAttributes.Where(a => a.AttributeType.Name == "DeafAttribute").Select(a => (Its((string)a.ConstructorArguments[0].Value), (string)a.ConstructorArguments[1].Value)).ToList();
                (string Type, string Methods, string But)[] Lists(string attribute) => bridge.CustomAttributes.Where(a => a.AttributeType.Name == attribute)
                    .Select(a => a.ConstructorArguments.Select(c => (string)c.Value).ToArray()).Select(a => (Its(a[0]), a[1], a.Length > 2 ? a[2] : "")).ToArray();
                var plain = new HashSet<string>(Lists("PlainAttribute").SelectMany(p => p.Methods.Split(' ').Select(m => p.Type + "::" + m)));
                var stops = Lists("StopAttribute");
                wanted.UnionWith(stops.Select(s => s.Type.Split('|')[0]));
                var missing = bridge.MainModule.Types.First(t => t.FullName == "VeloxSL.Bridge.Missing");
                var problems = new List<string>();
                foreach (var name in wanted.OrderBy(n => n))
                {
                    var path = Path.Combine(managed, name + ".dll");
                    if (!File.Exists(path)) { problems.Add("There is no " + name + ".dll."); continue; }
                    var assembly = resolver.Read(path, reading);
                    var module = assembly.MainModule;
                    foreach (var patch in patches.Where(p => Scope(p.On) == name)) Apply(patch, module, problems);
                    foreach (var (type, methods) in deaf) if (type.StartsWith(name + "|")) Warn(module, type.Substring(name.Length + 1), methods, missing, problems);
                    if (name.StartsWith("UnityEngine")) Silence(module, missing);
                    if (told.Contains(name)) Tell(module, bridge.MainModule, plain);
                    if (stops.Any(s => s.Type.StartsWith(name + "|")))
                    {
                        var types = module.GetAllTypes().ToDictionary(t => t.FullName);
                        foreach (var (type, methods, but) in stops) if (type.StartsWith(name + "|")) Stop(types, module, type.Substring(name.Length + 1), methods, but, bridge.MainModule, problems);
                    }
                    if (!name.StartsWith("UnityEngine")) Whole(module);
                    assembly.Write(Path.Combine(output, name + ".dll"));
                }
                foreach (var patch in patches.Where(p => !p.Used && !p.Optional && !problems.Any(q => q.Contains(p.ToString()))))
                    problems.Add("Nothing uses the replacement of " + patch + ".");
                foreach (var problem in problems) log(problem);
                File.WriteAllLines(Path.Combine(output, "problems.txt"), problems.ToArray());
            }
        }

        /// <summary>Makes everything in the bridge public: the game's files call it, and not all of them may call what is not.</summary>
        private static void Public(string path, string[] folders)
        {
            var module = ModuleDefinition.ReadModule(path, new ReaderParameters { AssemblyResolver = new Resolver(folders), InMemory = true });
            foreach (var type in module.GetAllTypes())
            {
                if (type.IsNested) type.IsNestedPublic = true; else if (type.Name != "<Module>") type.IsPublic = true;
                foreach (var method in type.Methods) if (!method.HasOverrides && !(method.IsConstructor && method.IsStatic)) method.IsPublic = true;
            }
            module.Write(path);
        }

        /// <summary>Copies of the game's files in which everything is public, to compile against. They never leave the computer that builds the bridge.</summary>
        private static void Open(string[] folders, string output)
        {
            Directory.CreateDirectory(output);
            var resolver = new Resolver(folders);
            foreach (var path in folders.SelectMany(f => Directory.GetFiles(f, "*.dll")).GroupBy(Path.GetFileName).Select(g => g.First()))
            {
                var name = Path.GetFileNameWithoutExtension(path);
                if (name == "mscorlib" || name == "netstandard" || name == "System" || name.StartsWith("System.")) continue;
                var module = resolver.Read(path, new ReaderParameters { AssemblyResolver = resolver, InMemory = true }).MainModule;
                foreach (var type in module.GetAllTypes())
                {
                    if (type.Name.StartsWith("<")) continue;
                    if (type.IsNested) type.IsNestedPublic = true; else type.IsPublic = true;
                    foreach (var method in type.Methods) if (!method.HasOverrides && !method.Name.StartsWith("<")) method.IsPublic = true;
                    foreach (var field in type.Fields) if (!field.Name.StartsWith("<")) { field.IsPublic = true; field.IsInitOnly = false; }
                    // The bridge raises events itself, so it needs what is behind them instead.
                    foreach (var e in type.Events) if (type.Fields.Any(f => f.Name == e.Name)) e.Name += "_";
                }
                module.Write(Path.Combine(output, name + ".dll"));
            }
        }

        /// <summary>The runtime puts short methods into those that call them, where no plugin can patch them anymore. The bridge calls many before a plugin is there.</summary>
        private static void Whole(ModuleDefinition module)
        {
            foreach (var type in module.GetAllTypes())
                foreach (var method in type.Methods)
                    if (method.HasBody && !method.IsConstructor && !method.AggressiveInlining) method.NoInlining = true;
        }

        private static string Scope(TypeReference type)
        {
            while (type.DeclaringType != null) type = type.DeclaringType;
            return type.Scope is ModuleDefinition m ? m.Assembly.Name.Name : type.Scope.Name;
        }

        private static IEnumerable<Patch> Patches(ModuleDefinition bridge)
        {
            foreach (var type in bridge.GetAllTypes())
            {
                var on = type.CustomAttributes.FirstOrDefault(a => a.AttributeType.Name == "OnAttribute");
                if (on == null) continue;
                var argument = on.ConstructorArguments[0].Value;
                TypeReference target;
                if (argument is TypeReference t) target = t;
                else
                {
                    // "Assembly|Full.Name/Nested", for types nobody else may see.
                    var parts = Its((string)argument).Split('|');
                    target = new Named(parts[1], new AssemblyNameReference(parts[0], new Version()));
                }
                foreach (var method in type.Methods)
                {
                    var replace = method.CustomAttributes.FirstOrDefault(a => a.AttributeType.Name == "ReplaceAttribute" || a.AttributeType.Name == "BeforeAttribute");
                    if (replace == null) continue;
                    var name = replace.HasConstructorArguments ? (string)replace.ConstructorArguments[0].Value : null;
                    yield return new Patch
                    {
                        By = method,
                        On = target,
                        Name = name ?? method.Name,
                        Before = replace.AttributeType.Name == "BeforeAttribute",
                        Optional = method.CustomAttributes.Any(a => a.AttributeType.Name == "OptionalAttribute"),
                    };
                }
            }
        }

        /// <summary>A type only its name is known of.</summary>
        private sealed class Named : TypeReference
        {
            private readonly string name;
            public Named(string name, IMetadataScope scope) : base("", name, null, scope) => this.name = name;
            public override string FullName => name;
        }

        private static string Key(TypeReference type)
        {
            // What a parameter is called does not matter, only where it comes from.
            if (type is GenericParameter g) return (g.Type == GenericParameterType.Method ? "!!" : "!") + g.Position;
            if (type is ByReferenceType r) return Key(r.ElementType) + "&";
            if (type is ArrayType a) return Key(a.ElementType) + "[" + new string(',', a.Rank - 1) + "]";
            if (type is PointerType p) return Key(p.ElementType) + "*";
            if (type is IModifierType m) return Key(m.ElementType);
            if (type is GenericInstanceType i) return Key(i.ElementType) + "<" + string.Join(",", i.GenericArguments.Select(Key)) + ">";
            return type.FullName;
        }

        private static void Apply(Patch patch, ModuleDefinition module, List<string> problems)
        {
            var type = module.GetAllTypes().FirstOrDefault(t => t.FullName == patch.On.FullName);
            if (type == null) { if (!patch.Optional) problems.Add("There is no " + patch.On.FullName + " for " + patch + "."); patch.Used = true; return; }
            var given = patch.By.Parameters.Select(p => p.ParameterType).ToList();
            // The generic parameters of the type come first, then those of the method.
            string Shift(string key, int owners)
            {
                if (!key.Contains("!")) return key;
                for (var i = patch.By.GenericParameters.Count - 1; i >= 0; i--)
                    key = key.Replace("!!" + i, i < owners ? "\u0001" + i : "\u0002" + (i - owners));
                return key.Replace("\u0001", "!").Replace("\u0002", "!!");
            }
            var owning = type.GenericParameters.Count;
            MethodDefinition Find()
            {
                foreach (var method in type.Methods)
                {
                    if (method.Name != patch.Name) continue;
                    if (method.GenericParameters.Count + owning != patch.By.GenericParameters.Count) continue;
                    var takes = new List<string>();
                    if (!method.IsStatic) takes.Add(type.IsValueType ? "&" : "");
                    takes.AddRange(method.Parameters.Select(p => Key(p.ParameterType)));
                    if (takes.Count != given.Count) continue;
                    var fits = true;
                    for (var i = 0; i < takes.Count && fits; i++)
                    {
                        var key = Shift(Key(given[i]), owning);
                        // Anything can stand for the object itself.
                        fits = !method.IsStatic && i == 0 ? takes[0] != "&" || key.EndsWith("&") : takes[i] == key || Object(given[i], method.Parameters[i - (method.IsStatic ? 0 : 1)].ParameterType);
                    }
                    if (fits) return method;
                }
                return null;
            }
            var target = Find();
            patch.Used = true;
            if (target == null)
            {
                if (!patch.Optional) problems.Add("There is no " + patch + "(" + string.Join(", ", given.Select(g => g.Name)) + ").");
                return;
            }
            var by = module.ImportReference(patch.By);
            MethodReference call = by;
            if (patch.By.HasGenericParameters)
            {
                var generic = new GenericInstanceMethod(by);
                foreach (var p in type.GenericParameters) generic.GenericArguments.Add(p);
                foreach (var p in target.GenericParameters) generic.GenericArguments.Add(p);
                call = generic;
            }
            if (patch.Before)
            {
                // A method of the bridge that runs first. False keeps the original from running.
                if (!target.HasBody) { problems.Add(patch + " has no code to run something before."); return; }
                var il = target.Body.GetILProcessor();
                var decides = patch.By.ReturnType.FullName == "System.Boolean";
                var over = decides ? End(target.Body) : null;
                var first = target.Body.Instructions[0];
                foreach (var i in Arguments(il, target)) il.InsertBefore(first, i);
                il.InsertBefore(first, il.Create(OpCodes.Call, call));
                if (decides)
                {
                    il.InsertBefore(first, il.Create(OpCodes.Brtrue, first));
                    foreach (var i in Default(il, target)) il.InsertBefore(first, i);
                    il.InsertBefore(first, il.Create(OpCodes.Br, over));
                }
                return;
            }
            // Some plugins change what is inside of a method. What they look for stays there, although nothing runs it anymore: whoever finds nothing gives up,
            // often with everything else the plugin does. What they put before its end runs. The new instructions are the long ones the game's code never has.
            var kept = target.HasBody && !module.Assembly.Name.Name.StartsWith("UnityEngine");
            Instruction before, end;
            if (kept)
            {
                target.ImplAttributes = MethodImplAttributes.IL | MethodImplAttributes.Managed;
                end = End(target.Body);
                before = target.Body.Instructions[0];
            }
            else
            {
                Empty(target);
                end = Instruction.Create(OpCodes.Ret);
                target.Body.Instructions.Add(end);
                before = end;
            }
            {
                var il = target.Body.GetILProcessor();
                void Put(Instruction i) => il.InsertBefore(before, i);
                foreach (var i in Arguments(il, target)) Put(i);
                Put(il.Create(OpCodes.Call, call));
                var returns = target.ReturnType.MetadataType != MetadataType.Void;
                var gives = patch.By.ReturnType.MetadataType != MetadataType.Void;
                if (gives && !returns) Put(il.Create(OpCodes.Pop));
                if (!gives && returns) foreach (var i in Default(il, target)) Put(i);
                if (gives && returns && patch.By.ReturnType.FullName == "System.Object" && target.ReturnType.FullName != "System.Object")
                    Put(il.Create(OpCodes.Unbox_Any, target.ReturnType));
                if (kept) Put(il.Create(OpCodes.Br, end));
            }
        }
        /// <summary>A place right before the end of a method, where everything that leaves it comes past. Patches put something before the last instruction or
        /// before the one in front of it, so there are two of them after it.</summary>
        private static Instruction End(MethodBody body)
        {
            var all = body.Instructions;
            var last = all[all.Count - 1];
            if (last.OpCode != OpCodes.Ret) all.Add(last = Instruction.Create(OpCodes.Ret));
            var end = Instruction.Create(OpCodes.Nop);
            foreach (var i in all)
            {
                if (i.Operand == last) i.Operand = end;
                else if (i.Operand is Instruction[] many) for (var n = 0; n < many.Length; n++) if (many[n] == last) many[n] = end;
            }
            foreach (var handler in body.ExceptionHandlers)
            {
                if (handler.TryEnd == last) handler.TryEnd = end;
                if (handler.HandlerEnd == last || handler.HandlerEnd == null) handler.HandlerEnd = end;
            }
            all.Insert(all.Count - 1, end);
            all.Insert(all.Count - 1, Instruction.Create(OpCodes.Nop));
            return end;
        }
        private static bool Object(TypeReference given, TypeReference wanted) => given.FullName == "System.Object" && !wanted.IsValueType && !wanted.IsByReference && !wanted.IsGenericParameter;

        private static IEnumerable<Instruction> Arguments(ILProcessor il, MethodDefinition method)
        {
            if (!method.IsStatic) yield return il.Create(OpCodes.Ldarg, method.Body.ThisParameter);
            foreach (var p in method.Parameters) yield return il.Create(OpCodes.Ldarg, p);
        }
        /// <summary>The instructions that leave the zero of the return type.</summary>
        private static IEnumerable<Instruction> Default(ILProcessor il, MethodDefinition method)
        {
            var type = method.ReturnType;
            if (type.MetadataType == MetadataType.Void) yield break;
            if (type.IsByReference || type.IsPointer) { yield return il.Create(OpCodes.Ldc_I4_0); yield return il.Create(OpCodes.Conv_U); yield break; }
            var zero = new VariableDefinition(type);
            method.Body.Variables.Add(zero);
            method.Body.InitLocals = true;
            yield return il.Create(OpCodes.Ldloc, zero);
        }
        private static void Empty(MethodDefinition method)
        {
            // Setting this marks the method as one of a native library, even with nothing.
            if (method.HasPInvokeInfo) method.PInvokeInfo = null;
            method.Attributes &= ~MethodAttributes.PInvokeImpl;
            method.ImplAttributes = MethodImplAttributes.IL | MethodImplAttributes.Managed;
            method.IsInternalCall = false;
            method.Body = new MethodBody(method);
        }

        /// <summary>Wherever these files call who waits for something to happen, the bridge does it instead, because it treats plugins and the game
        /// itself differently.</summary>
        private static void Tell(ModuleDefinition module, ModuleDefinition bridge, HashSet<string> plain)
        {
            var by = new Dictionary<string, MethodReference>();
            foreach (var method in bridge.Types.First(t => t.FullName == "VeloxSL.Bridge.Game.Handlers").Methods.Where(m => m.Name == "Tell"))
                by[method.Parameters[0].ParameterType.GetElementType().FullName] = module.ImportReference(method);
            foreach (var type in module.GetAllTypes())
            {
                foreach (var method in type.Methods)
                {
                    if (!method.HasBody || plain.Contains(module.Assembly.Name.Name + "|" + type.FullName + "::" + method.Name)) continue;
                    foreach (var i in method.Body.Instructions)
                    {
                        if (i.OpCode != OpCodes.Callvirt || !(i.Operand is MethodReference called) || called.Name != "Invoke") continue;
                        if (!by.TryGetValue(called.DeclaringType.GetElementType().FullName, out var instead)) continue;
                        if (called.DeclaringType is GenericInstanceType kinds)
                        {
                            var made = new GenericInstanceMethod(instead);
                            foreach (var kind in kinds.GenericArguments) made.GenericArguments.Add(kind);
                            instead = made;
                        }
                        i.OpCode = OpCodes.Call;
                        i.Operand = instead;
                    }
                }
            }
        }

        /// <summary>Lets these methods say that a message reached them, instead of doing anything, while that is all the server wants to know.</summary>
        private static void Stop(Dictionary<string, TypeDefinition> all, ModuleDefinition module, string name, string methods, string but, ModuleDefinition bridge, List<string> problems)
        {
            var gate = bridge.Types.First(t => t.FullName == "VeloxSL.Bridge.Game.Gate");
            var asking = module.ImportReference(gate.Fields.First(f => f.Name == "Asking"));
            var plain = module.ImportReference(gate.Methods.First(m => m.Name == "Stop" && m.Parameters.Count == 0));
            var message = module.ImportReference(gate.Methods.First(m => m.Name == "Stop" && m.HasGenericParameters));
            var given = module.ImportReference(gate.Methods.First(m => m.Name == "Stop" && m.Parameters.Count == 1 && m.Parameters[0].ParameterType is ArrayType));
            var own = module.ImportReference(gate.Methods.First(m => m.Name == "Given"));
            all.TryGetValue(name, out var most);
            bool Below(TypeDefinition type)
            {
                for (var t = type.BaseType; t != null; t = all.TryGetValue(t.GetElementType().FullName, out var found) ? found.BaseType : null)
                    if (t.GetElementType().FullName == name) return true;
                return false;
            }
            var left = but.Split(' ');
            foreach (var each in methods.Split(' '))
            {
                var parts = each.TrimStart('*', '&', '=').Split('@');
                var one = parts[0];
                var types = each[0] != '*' ? new[] { most } : all.Values.Where(t => Below(t) && !left.Contains(t.FullName)).ToArray();
                var found = types.Where(t => t != null).SelectMany(t => t.Methods).Where(m => m.Name == one && m.HasBody && (parts.Length == 1 || m.Parameters.Count > 0 && m.Parameters[0].ParameterType.Name == parts[1])).ToList();
                if (found.Count == 0) { problems.Add("There is no " + name + "::" + each + " to stop messages in."); continue; }
                foreach (var method in found)
                {
                    method.Body.SimplifyMacros();
                    var il = method.Body.GetILProcessor();
                    // On to its end, for patches that put something there.
                    var end = each[0] == '=' ? End(method.Body) : null;
                    var first = method.Body.Instructions[0];
                    void Put(params Instruction[] some) { foreach (var i in some) il.InsertBefore(first, i); }
                    Put(il.Create(OpCodes.Ldsfld, asking), il.Create(OpCodes.Brfalse, first));
                    var shown = method.Parameters.FirstOrDefault(p => p.ParameterType.IsValueType && p.ParameterType.Resolve()?.Interfaces.Any(i => i.InterfaceType.FullName == "Mirror.NetworkMessage") == true);
                    if (shown != null)
                    {
                        var made = new GenericInstanceMethod(message);
                        made.GenericArguments.Add(shown.ParameterType);
                        Put(il.Create(OpCodes.Ldarg, shown), il.Create(OpCodes.Call, made));
                    }
                    else if (each[0] == '&')
                    {
                        Put(il.Create(OpCodes.Ldc_I4, method.Parameters.Count), il.Create(OpCodes.Newarr, module.TypeSystem.Object));
                        for (var i = 0; i < method.Parameters.Count; i++)
                        {
                            Put(il.Create(OpCodes.Dup), il.Create(OpCodes.Ldc_I4, i), il.Create(OpCodes.Ldarg, method.Parameters[i]));
                            if (method.Parameters[i].ParameterType.IsValueType) Put(il.Create(OpCodes.Box, method.Parameters[i].ParameterType));
                            Put(il.Create(OpCodes.Stelem_Ref));
                        }
                        Put(il.Create(OpCodes.Call, given));
                    }
                    else Put(il.Create(OpCodes.Call, plain));
                    var returns = method.ReturnType;
                    if (returns.MetadataType == MetadataType.Void || returns.IsByReference || returns.IsPointer || returns.ContainsGenericParameter) foreach (var i in Default(il, method)) Put(i);
                    else
                    {
                        // What the server says itself, for whatever comes after it.
                        var made = new GenericInstanceMethod(own);
                        made.GenericArguments.Add(returns);
                        Put(il.Create(OpCodes.Call, made));
                    }
                    Put(end != null ? il.Create(OpCodes.Br, end) : il.Create(OpCodes.Ret));
                    method.Body.OptimizeMacros();
                }
            }
        }

        /// <summary>These change a copy, which nobody hears of. Whoever calls one of them learns that.</summary>
        private static void Warn(ModuleDefinition module, string name, string methods, TypeDefinition missing, List<string> problems)
        {
            var type = module.GetAllTypes().FirstOrDefault(t => t.FullName == name);
            var change = module.ImportReference(missing.Methods.First(m => m.Name == "Change"));
            foreach (var one in methods.Split(' '))
            {
                var found = type?.Methods.Where(m => m.Name == one && m.HasBody).ToList();
                if (found == null || found.Count == 0) { problems.Add("There is no " + name + "::" + one + " to warn about."); continue; }
                foreach (var method in found)
                {
                    var il = method.Body.GetILProcessor();
                    var first = method.Body.Instructions[0];
                    il.InsertBefore(first, il.Create(OpCodes.Ldstr, type.Name + "." + one.Replace("set_", "")));
                    il.InsertBefore(first, il.Create(OpCodes.Call, change));
                }
            }
        }

        /// <summary>The engine is not there. What has no replacement does nothing, and says so once.</summary>
        private static void Silence(ModuleDefinition module, TypeDefinition missing)
        {
            var once = module.ImportReference(missing.Methods.First(m => m.Name == "Engine"));
            foreach (var type in module.GetAllTypes())
            {
                foreach (var method in type.Methods)
                {
                    if (method.HasBody || method.IsAbstract || method.IsRuntime) continue;
                    var name = method.Name.EndsWith("_Injected") ? method.Name.Substring(0, method.Name.Length - 9) : method.Name;
                    Empty(method);
                    var il = method.Body.GetILProcessor();
                    il.Emit(OpCodes.Ldstr, type.FullName + "." + name);
                    il.Emit(OpCodes.Call, once);
                    // Nobody expects nothing at all where the engine gives a list or a text.
                    if (method.ReturnType is ArrayType list && list.Rank == 1) { il.Emit(OpCodes.Ldc_I4_0); il.Emit(OpCodes.Newarr, list.ElementType); }
                    else if (method.ReturnType.MetadataType == MetadataType.String) il.Emit(OpCodes.Ldstr, "");
                    else foreach (var i in Default(il, method)) il.Append(i);
                    il.Emit(OpCodes.Ret);
                }
            }
        }

        private sealed class Resolver : BaseAssemblyResolver
        {
            private readonly string[] folders;
            private readonly Dictionary<string, AssemblyDefinition> known = new Dictionary<string, AssemblyDefinition>();
            public Resolver(string[] folders) => this.folders = folders;
            public void Add(AssemblyDefinition assembly) => known[assembly.Name.Name] = assembly;
            public AssemblyDefinition Read(string path, ReaderParameters parameters)
            {
                var name = Path.GetFileNameWithoutExtension(path);
                if (!known.TryGetValue(name, out var assembly)) known[name] = assembly = AssemblyDefinition.ReadAssembly(path, parameters);
                return assembly;
            }
            public override AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters)
            {
                if (known.TryGetValue(name.Name, out var assembly)) return assembly;
                foreach (var folder in folders)
                {
                    var path = Path.Combine(folder, name.Name + ".dll");
                    if (File.Exists(path)) return Read(path, new ReaderParameters { AssemblyResolver = this, InMemory = true });
                }
                throw new AssemblyResolutionException(name);
            }
        }
    }
}
