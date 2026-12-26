using System.Reflection;
using System.Text;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Features.Control;
using WkAccess.A11y.UE;
using WkAccess.BM;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;
using UnrealEngine.InputCore;

namespace WkAccess.A11y;

public static partial class Program
{
    internal sealed class MemoryBindingStore : IBindingStore
    {
        internal readonly Dictionary<string, object> Values = new(StringComparer.Ordinal);
        public bool FailCommit;
        public bool Has(string key) => Values.ContainsKey(key);
        public bool TryGetString(string key, out string value)
        {
            if (Values.TryGetValue(key, out var v) && v is string s) { value = s; return true; }
            value = ""; return false;
        }
        public bool TryGetBool(string key, out bool value)
        {
            if (Values.TryGetValue(key, out var v) && v is bool b) { value = b; return true; }
            value = false; return false;
        }
        public bool Commit(IReadOnlyDictionary<string, object?> changes)
        {
            if (FailCommit) return false;
            foreach (var kv in changes)
            {
                if (kv.Value == null) Values.Remove(kv.Key); else Values[kv.Key] = kv.Value;
            }
            return true;
        }
    }

    internal static void Teardown()
    {
        try { BindingInput.Stop(); } catch { }
        try { XInputPoller.Stop(); } catch { }
        try { MouseHoldKeys.Stop(); } catch { }
        try { CameraTurnKeys.Stop(); } catch { }
        try { KeyboardPoller.Stop(); } catch { }
        try { RightSideKeys.Stop(); } catch { }
    }

    internal static void Setup()
    {
        Teardown();
        Store = new MemoryBindingStore();
        ModBindingCore.ConfigureStore(Store);
        ModBindingCore.SetGamepadTypeAProvider(() => false);
        Sim.Reset();
        Sim.LogInfos = true;
        A11yLog.ResetForTest();
        Events.Clear(); MouseOut.Clear(); KeyOut.Clear(); _deliver = true; _echoSynthetic = false;
        MouseHoldKeys.OutputSink = (left, down) =>
        {
            string tag = (left ? "L" : "R") + (down ? "D" : "U");
            MouseOut.Add(tag); Note("fake.mouse." + tag);
            return _deliver;
        };
        RightSideKeys.OutputSink = (shift, down) =>
        {
            string tag = (shift ? "Shift" : "Ctrl") + (down ? "Down" : "Up");
            KeyOut.Add(tag); Note("fake.key." + tag);
            if (_echoSynthetic)
            {
                var key = shift ? EKeys.LeftShift : EKeys.LeftControl;
                if (down) { bool used = BindingInput.KeyDown(key, shift, !shift, false); Note("echo.down.Left" + (shift ? "Shift" : "Control") + ".consumed=" + used); }
                else { bool used = BindingInput.KeyUp(key); Note("echo.up.Left" + (shift ? "Shift" : "Control") + ".consumed=" + used); }
            }
            return _deliver;
        };
        Sim.GlobalCollection = new BGW_EventCollection();
        GSG.Context = null;
        var pawn = new APawn { Name = "hold-player" };
        var pc = new APlayerController();
        WkUtils.ControlledPawn = pawn; WkUtils.PlayerController = pc;
        RightSideKeys.SetEnabled(false);
        BindingInput.Start();
        // 主副本用同一公开新接口逐项验核心；完整镜像这两句已由真实 BindingInput.Start 调用，幂等。
        ModBindingCore.RegisterHoldActions();
        BindingHold.Start();
        XInputPoller.Start();
        MouseHoldKeys.Start();
        CameraTurnKeys.Start();
        KeyboardPoller.Start();
        RightSideKeys.Start();
        CameraTurnKeys.SetEnabled(true);
        Check(BindingHold.IsStarted, "SETUP.hold", "持续核心已启动");
        Check(KeyboardPoller.Subscribed, "SETUP.kb", "真实 KeyboardPoller 已订阅内存键事件");
        Check(XInputPoller.Subscribed, "SETUP.pad", "真实 XInputPoller 已订阅内存键事件");
        Note("setup.done wired=" + _wired);
        Note("speech=" + string.Join("|", Sim.Speech.Select(s => s.Text)));
    }

    internal static ModKeyChord BK(string key, bool shift = false, bool ctrl = false, bool alt = false)
        => new(key, shift ? BindingModifier.Yes : BindingModifier.No, ctrl ? BindingModifier.Yes : BindingModifier.No, alt ? BindingModifier.Yes : BindingModifier.No);
    internal static ModPadBinding BP(string control, params string[] modifiers)
        => ModPadBinding.Create(control, modifiers, BindingHoldRules.ContinuousGesture)!;
    internal static ModPadBinding BPG(string control, BindingGesture gesture, params string[] modifiers)
        => ModPadBinding.Create(control, modifiers, gesture)!;
    internal static BindingResult SetKb(string id, ModKeyChord chord)
    {
        var r = ModBindingCore.SetKeyboardBinding(id, chord);
        Note($"setkb {id} {chord.Encode()} ok={r.Ok} code={r.Code} msg={r.Message}");
        return r;
    }
    internal static BindingResult SetPad(string id, ModPadBinding b)
    {
        var r = ModBindingCore.SetGamepadBinding(id, b);
        Note($"setpad {id} {b.Encode()} ok={r.Ok} code={r.Code} msg={r.Message}");
        return r;
    }
    internal static BindingResult ClearKb(string id) { var r = ModBindingCore.ClearKeyboardBinding(id); Note($"clearkb {id} ok={r.Ok}"); return r; }
    internal static BindingResult ClearPad(string id) { var r = ModBindingCore.ClearGamepadBinding(id); Note($"clearpad {id} ok={r.Ok}"); return r; }
    internal static BindingResult RestoreKb() { var r = ModBindingCore.RestoreKeyboardDefaults(); Note($"restorekb ok={r.Ok}"); return r; }
    internal static BindingResult RestorePad() { var r = ModBindingCore.RestoreGamepadDefaults(); Note($"restorepad ok={r.Ok}"); return r; }
    internal static string? Lbl(string id, bool pad = false) => ModBindingCore.GetLabel(id, pad);

    internal static void RawDown(FKey key) { Note("raw.down." + key.Name); Sim.GlobalCollection!.Down!(new FKeyEvent(key)); }
    internal static void RawUp(FKey key) { Note("raw.up." + key.Name); Sim.GlobalCollection!.Up!(new FKeyEvent(key)); }

    const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12;
    const int VK_LEFT = 0x25, VK_UP = 0x26, VK_RIGHT = 0x27, VK_DOWN = 0x28;
    internal static void SetModifierVk(int vk, bool down)
    {
        if (down) ControlCameraInput.Down.Add(vk); else ControlCameraInput.Down.Remove(vk);
    }

    internal static void TickFrame()
    {
        var e = GameFrameTick.Last;
        Check(e != null, "TICK.entry", "真实 CameraTurnKeys 注册的既有帧入口存在");
        e!.Callback();
    }
    internal static void TickAfter(int ms = 35) { Thread.Sleep(ms); TickFrame(); }
    internal static void NoSleepTick() => TickFrame();

    internal static void SetStatic(string typeName, string field, object? value)
    {
        var t = typeof(Program).Assembly.GetTypes().First(x => x.FullName == typeName);
        var f = t.GetField(field, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        Check(f != null, "REFLECT.field", $"反射字段存在 {typeName}.{field}");
        f!.SetValue(null, value);
    }

    internal static int MouseCount(string tag) => MouseOut.Count(x => x == tag);
    internal static int KeyCount(string tag) => KeyOut.Count(x => x == tag);
}
