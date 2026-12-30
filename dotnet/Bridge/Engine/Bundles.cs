// Files of Unity with things for the eyes in them, which plugins load. Nothing here can open them.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VeloxSL.Bridge.Engine
{
    /// <summary>Most of them hold the animations of what a plugin builds. It gets a controller that does nothing. So the rest of it is there, only still.</summary>
    [On(typeof(AssetBundle))]
    internal static class BundlePatches
    {
        private sealed class Bundle : Thing { public RuntimeAnimatorController Controller; }
        private static readonly List<AssetBundle> open = new List<AssetBundle>();
        private static AssetBundle Open(string name)
        {
            var by = Missing.Culprit() ?? "A plugin";
            Game.Copies.Once("bundle " + by, by + " loads animations" + (name.Length > 0 ? " from " + name : "") + ". This server cannot play them: what they would move stands still.");
            var made = World.New<AssetBundle>();
            var bundle = World.Add(new Bundle { Name = name, Controller = World.New<RuntimeAnimatorController>() }, made);
            World.Add(new Thing { Name = name }, bundle.Controller);
            open.Add(made);
            return made;
        }
        private static RuntimeAnimatorController In(AssetBundle bundle, Type type) =>
            World.Get(bundle) is Bundle known && type != null && type.IsAssignableFrom(typeof(RuntimeAnimatorController)) ? known.Controller : null;
        [Replace] static AssetBundle LoadFromFile_Internal(string path, uint crc, ulong offset) => File.Exists(path) ? Open(Path.GetFileName(path)) : null;
        [Replace] static AssetBundle LoadFromMemory_Internal(byte[] binary, uint crc) => binary == null ? null : Open("");
        [Replace] static AssetBundle LoadFromStreamInternal(Stream stream, uint crc, uint managedReadBufferSize) => stream == null ? null : Open("");
        [Replace] static AssetBundle[] GetAllLoadedAssetBundles_Native() => open.ToArray();
        [Replace] static Object returnMainAsset(AssetBundle bundle) => In(bundle, typeof(Object));
        [Replace] static Object LoadAsset_Internal(AssetBundle self, string name, Type type) => In(self, type);
        [Replace] static Object[] LoadAssetWithSubAssets_Internal(AssetBundle self, string name, Type type) => In(self, type) is RuntimeAnimatorController there ? new Object[] { there } : new Object[0];
        [Replace] static void Unload(AssetBundle self, bool unloadAllLoadedObjects) => open.Remove(self);
        [Replace] static void UnloadAllAssetBundles(bool unloadAllObjects) => open.Clear();
    }
}
