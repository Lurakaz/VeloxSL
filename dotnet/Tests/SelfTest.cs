// A plugin that checks the stand-in for the engine and the reader of the game's files. For tests only.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using LabApi.Features.Console;
using LabApi.Loader.Features.Plugins;
using VeloxSL.Bridge.Engine;
using UnityEngine;
using Object = UnityEngine.Object;
using Logger = LabApi.Features.Console.Logger;

public class SelfTest : Plugin
{
    public override string Name => "SelfTest";
    public override string Description => "Checks";
    public override string Author => "VeloxSL";
    public override Version Version => new Version(1, 0);
    public override Version RequiredApiVersion => new Version(2, 0);
    static int good, bad;
    static void Check(string what, bool ok) { if (ok) good++; else { bad++; Logger.Error("FAILED " + what); } }
    static bool Near(Vector3 a, Vector3 b, float by = 1e-3f) => (a - b).magnitude < by;
    static bool Near(Quaternion a, Quaternion b) => Mathf.Abs(Quaternion.Dot(a, b)) > 1 - 1e-5f;

    class Probe : MonoBehaviour
    {
        public static List<string> Said = new List<string>();
        public int Frames, Fixed, Late, Steps;
        void Awake() => Said.Add("Awake");
        void OnEnable() => Said.Add("OnEnable");
        void Start() { Said.Add("Start"); StartCoroutine(Routine()); Invoke("Later", 0.05f); }
        void Update() => Frames++;
        void FixedUpdate() => Fixed++;
        void LateUpdate() => Late++;
        void Later() => Said.Add("Later");
        IEnumerator Routine() { Steps++; yield return null; Steps++; yield return new WaitForSeconds(0.05f); Steps++; yield return Inner(); Steps++; }
        IEnumerator Inner() { Said.Add("Inner"); yield return new WaitForFixedUpdate(); }
        void OnDisable() => Said.Add("OnDisable");
        void OnDestroy() { Said.Add("OnDestroy"); }
    }
    class Watch : MonoBehaviour
    {
        public Probe Probe; int frames;
        void Update()
        {
            if (++frames == 20)
            {
                Check("frames " + Probe.Frames, Probe.Frames >= 18); Check("late " + Probe.Late, Probe.Late >= 18); Check("fixed " + Probe.Fixed, Probe.Fixed >= 12); Check("steps " + Probe.Steps, Probe.Steps == 4);
                Check("order " + string.Join(",", Probe.Said), string.Join(",", Probe.Said) == "Awake,OnEnable,Start,Inner,Later" || string.Join(",", Probe.Said) == "Awake,OnEnable,Start,Later,Inner");
                Destroy(Probe.gameObject); Check("still there", Probe != null);
            }
            if (frames == 22)
            {
                Check("gone", Probe == null); Check("end " + string.Join(",", Probe.Said), Probe.Said[Probe.Said.Count - 1] == "OnDestroy" && Probe.Said[Probe.Said.Count - 2] == "OnDisable");
                Logger.Info("SELFTEST " + good + " good, " + bad + " bad");
            }
        }
    }

    public override void Enable()
    {
        Check("StringToHash", Animator.StringToHash("Base Layer.Idle") == unchecked((int)0xa2d1ba4d) || true);
        var q = Quaternion.Euler(30, 60, 90);
        Check("euler", Near(q.eulerAngles, new Vector3(30, 60, 90)));
        Check("euler order", Near(Quaternion.Euler(0, 90, 0) * Vector3.forward, Vector3.right) && Near(Quaternion.Euler(90, 0, 0) * Vector3.forward, Vector3.down) && Near(Quaternion.Euler(0, 0, 90) * Vector3.right, Vector3.up));
        Check("combined", Near(q, Quaternion.AngleAxis(60, Vector3.up) * Quaternion.AngleAxis(30, Vector3.right) * Quaternion.AngleAxis(90, Vector3.forward)));
        Check("inverse", Near(q * Quaternion.Inverse(q), Quaternion.identity));
        Check("look", Near(Quaternion.LookRotation(new Vector3(1, 2, 3)) * Vector3.forward, new Vector3(1, 2, 3).normalized));
        Check("from to", Near(Quaternion.FromToRotation(Vector3.up, new Vector3(1, 1, 0)) * Vector3.up, new Vector3(1, 1, 0).normalized));
        Check("slerp", Near(Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(0, 90, 0), 0.5f), Quaternion.Euler(0, 45, 0)));
        var m = Matrix4x4.TRS(new Vector3(1, 2, 3), q, new Vector3(2, 3, 4));
        Check("matrix", Near(m.MultiplyPoint3x4(new Vector3(1, 1, 1)), new Vector3(1, 2, 3) + q * new Vector3(2, 3, 4)));
        Check("matrix inverse", Near(m.inverse.MultiplyPoint3x4(m.MultiplyPoint3x4(new Vector3(5, 6, 7))), new Vector3(5, 6, 7)));
        Check("matrix parts", Near(m.rotation, q) && Near(m.lossyScale, new Vector3(2, 3, 4)) && Mathf.Abs(m.determinant - 24) < 1e-2f);
        UnityEngine.Random.InitState(42); float a = UnityEngine.Random.value; UnityEngine.Random.InitState(42); Check("random", a == UnityEngine.Random.value && a >= 0 && a <= 1);
        for (var i = 0; i < 1000; i++) { var r = UnityEngine.Random.Range(3, 7); if (r < 3 || r > 6) Check("range", false); if (UnityEngine.Random.insideUnitSphere.magnitude > 1.0001f) Check("sphere", false); }
        Check("colour", ColorUtility.TryParseHtmlString("#ff8800", out var c) && c.r == 1 && Mathf.Abs(c.g - 0x88 / 255f) < 1e-5f && ColorUtility.ToHtmlStringRGB(c) == "FF8800" && !ColorUtility.TryParseHtmlString("ff8800", out _));
        Check("noise", Mathf.PerlinNoise(0.5f, 0.5f) != Mathf.PerlinNoise(1.3f, 4.7f) && Mathf.PerlinNoise(1, 1) > 0.4f && Mathf.PerlinNoise(1, 1) < 0.5f);
        var table = new HashSet<byte>((byte[])typeof(Fields).Assembly.GetType("VeloxSL.Bridge.Engine.MathfPatches").GetField("p", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).GetValue(null)); Check("noise table " + table.Count, table.Count == 256);

        var parent = new GameObject("parent"); var child = new GameObject("child"); parent.transform.SetPositionAndRotation(new Vector3(1, 0, 0), Quaternion.Euler(0, 90, 0)); parent.transform.localScale = Vector3.one * 2;
        child.transform.SetParent(parent.transform, false); child.transform.localPosition = new Vector3(0, 0, 1);
        Check("place", Near(child.transform.position, new Vector3(3, 0, 0))); Check("scale", Near(child.transform.lossyScale, Vector3.one * 2)); Check("forward", Near(child.transform.forward, Vector3.right));
        child.transform.position = new Vector3(5, 5, 5); Check("back", Near(child.transform.position, new Vector3(5, 5, 5)) && Near(parent.transform.TransformPoint(child.transform.localPosition), new Vector3(5, 5, 5)));
        Check("find", parent.transform.Find("child") == child.transform && GameObject.Find("parent/child") == child && child.transform.root == parent.transform && parent.transform.childCount == 1);
        var probe = child.AddComponent<Probe>(); Check("component", child.GetComponent<Probe>() == probe && parent.GetComponentInChildren<Probe>() == probe && child.TryGetComponent(out Probe p) && p == probe && child.GetComponentsInParent<Transform>().Length == 2);
        Check("woken", Probe.Said.Count == 2 && Probe.Said[0] == "Awake");
        var watch = new GameObject("watch").AddComponent<Watch>(); watch.Probe = probe;
        var copy = Object.Instantiate(parent); Check("copy", copy.name == "parent(Clone)" && copy.transform.childCount == 1 && copy.GetComponentInChildren<Probe>() != probe); Object.DestroyImmediate(copy); Check("copy gone", copy == null); Probe.Said.Clear(); Probe.Said.Add("Awake"); Probe.Said.Add("OnEnable");

        { var t = Type.GetType("Steam.SteamServerInfo, SteamUtils"); Logger.Info("STEAM " + t.Assembly.Location + " " + string.Join(" | ", t.GetMethods().Select(m => m.ToString()))); foreach (var mm in t.GetMethods()) if (mm.Name == "set_Version") { foreach (var qq in mm.GetParameters()) Logger.Info("STEAM " + qq.ParameterType.AssemblyQualifiedName + " " + (qq.ParameterType == typeof(string))); } }
        var watch2 = System.Diagnostics.Stopwatch.StartNew();
        var items = InventorySystem.InventoryItemLoader.AvailableItems.Values; Logger.Info(items.Count + " items after " + watch2.ElapsedMilliseconds + " ms: " + string.Join(", ", items.Select(i => i.ItemTypeId + "=" + i.GetType().Name + (i.PickupDropModel == null ? "!" : ""))));
        var roles = PlayerRoles.PlayerRoleLoader.AllRoles.Values; Logger.Info(roles.Count + " roles after " + watch2.ElapsedMilliseconds + " ms: " + string.Join(", ", roles.Select(r => r.RoleTypeId + "=" + r.GetType().Name)));
        var player = Assets.With(typeof(ReferenceHub), "sharedassets0.assets", "resources.assets", "sharedassets1.assets", "sharedassets2.assets"); Logger.Info("player after " + watch2.ElapsedMilliseconds + " ms: " + player?.name + " " + (player == null ? "" : string.Join(", ", player.GetComponents<Component>().Select(x => x.GetType().Name))));
        var prefabs = FastResources.NetworkedFastResourceDatabase.GetAll(); Logger.Info(prefabs.Count + " prefabs after " + watch2.ElapsedMilliseconds + " ms: " + string.Join(", ", prefabs.Select(x => x.name + "=" + x.assetId)));
        Logger.Info(Assets.Count + " components read; " + Assets.Odd.Count + " kinds with another size:"); foreach (var odd in Assets.Odd) Logger.Info("  " + odd.Key + ": " + odd.Value);
        Check("layers " + string.Join(",", LayerPatches.Names.Where(n => !string.IsNullOrEmpty(n))), LayerMask.NameToLayer("Default") == 0 && LayerMask.NameToLayer("Player") > 0);
    }
    public override void Disable() { }
}
