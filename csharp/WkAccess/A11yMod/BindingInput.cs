using UnrealEngine.InputCore;
using WkAccess.A11y;
using WkAccess.BM;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod;

// 两个订阅都收到同一游戏事件。键盘只交非手柄键，手柄只交手柄键。
// 按键事件在游戏线程内同步判定和执行，避免跨页补发。
internal static class BindingInput
{
    static readonly Dictionary<string, FKey> SlotKeys = new(StringComparer.Ordinal);
    static readonly HashSet<FKey> CapturedPad = new();
    static readonly HashSet<FKey> HelpPad = new();
    static bool _lt, _rt;
    static bool _active;
    static volatile int _loadingGeneration;
    internal static bool Loading => SceneMonitor.LoadingLocked;
    internal static int LoadingGeneration => _loadingGeneration;

    // Called on the game thread when a new loading screen takes ownership.
    // Cancel the gesture, including the pending release, without dispatching it.
    internal static void BeginLoading()
    {
        unchecked { ++_loadingGeneration; }
        KeyboardPoller.BeginLoading();
        XInputPoller.BeginLoading();
        CameraTurnKeys.BeginLoading();
        NativeKeySettings.BeginLoading();
        Reset();
        MouseHoldKeys.RecheckGates();
        RightSideKeys.RecheckGates();
    }

    internal static void Dispatch(Action action)
    {
        int generation = _loadingGeneration;
        if (Loading) return;
        FThreading.RunOnGameThread(() =>
        {
            if (generation == _loadingGeneration && !Loading) action();
        });
    }
    internal static bool Editing => BindingEditor.IsOpen;
    internal static bool Modal => PageHelpAction.IsOpen || PadTableRuntime.IsReading
        || PadTableRuntime.IsEditorActive || ReviewMode.IsOpen || ModBindingCore.IsCapturing || BindingEditor.IsOpen;

    internal static void Start()
    {
        if (_active && ModBindingCore.IsStarted && BindingPad.IsInstalled) return;
        ModBindingCore.RegisterHoldActions();
        ModBindingCore.Start();
        BindingHold.Start();
        PageHelpInput.Start();
        PageHelpAction.ModKeyLabel = BindingScene.Label;
        BindingScene.ResetDevice();
        ReviewShortcutGamepad.ResetWorldInput = XInputPoller.ResetBindingInput;
        QuickSlotAction.RegisterBindings();
        QuickSlotAction.SetPressedBindingProbe(id => SlotKeys.TryGetValue(id, out var key) ? key : (FKey?)null);
        ModBindingCore.SetHandler("kb.ui.help", pad =>
        {
            bool handled = PageHelpAction.TryOpen(pad);
            if (PageHelpAction.IsOpen) XInputPoller.ResetBindingInput();
            return handled;
        });
        ModBindingCore.SetHandler("kb.menu.history", pad =>
        {
            bool handled = ReviewShortcutAction.TryOpen(pad);
            // 已在分发层消费开门键，下一颗方向键就是第一次浏览。
            if (pad && ReviewMode.IsOpen) ReviewShortcutGamepad.Reset();
            return handled;
        });
        BindingActions.Install();
        foreach (var id in new[] { "kb.stance.heavy", "kb.stance.prop", "kb.stance.poke", "kb.cloud.toggle" })
        {
            ModBindingCore.SetHandler(id, pad => pad && BindingNative.TryRun(id, pad));
            ModBindingCore.ClaimForDispatch(id, BindingDevice.Gamepad);
        }
        BindingPad.Install(new BindingPadEndpoints
        {
            ActionCanRun = (id, pad, context) => BindingScene.Allows(id, pad, context)
                && (BindingHold.IsContinuous(id) || id is "kb.ui.help" or "kb.menu.history"
                    || BindingActions.CanRun(id, pad, context)),
            ActionTryRun = ModBindingCore.RunClaimed,
            HoldIsContinuous = BindingHold.IsContinuous,
            HoldPress = BindingHold.Press,
            HoldRelease = BindingHold.Release,
            HoldCancel = BindingHold.Cancel,
            NativeUsesOriginalGesture = BindingNative.UsesOriginalGesture,
            NativeCanRun = BindingNative.CanRun,
            NativeTryRun = BindingNative.TryRun,
            MenuRevision = () => NavMenu.MenuRevision,
            NativeReset = BindingNative.Reset,
        });
        _active = true;
    }

    internal static void Stop()
    {
        _active = false;
        BindingEditorHost.Stop();
        BindingPad.Stop();
        BindingHold.Stop();
        BindingActions.Stop();
        QuickSlotAction.SetPressedBindingProbe(null);
        ReviewShortcutGamepad.ResetWorldInput = null;
        Reset();
        PageHelpAction.Stop();
        PageHelpFacts.Stop();
        ModBindingCore.Stop();
    }

    internal static void Reset()
    {
        try { BindingEditorHost.FocusLost(); }
        catch (Exception ex) { A11yLog.Warning("[改键] 释放输入时无法恢复焦点 " + ex.Message); }
        BindingScene.ResetDevice();
        BindingHold.Cancel();
        BindingNative.Reset();
        SlotKeys.Clear();
        CapturedPad.Clear();
        HelpPad.Clear();
        _lt = _rt = false;
        PageHelpInput.Stop();
        ReviewShortcutGamepad.Reset();
        ModBindingCore.NotifyFocusLost();
    }

    internal static void ClearGestures()
    {
        if (!ModBindingCore.IsCapturing) ModBindingCore.ResetPadEdges();
    }

    internal static void Disconnect()
    {
        if (!_active) return;
        BindingEditorHost.GamepadDisconnected();
        BindingScene.ResetDevice();
        BindingHold.Cancel(true);
        BindingNative.Reset();
        CapturedPad.Clear();
        HelpPad.Clear();
        _lt = _rt = false;
        ReviewShortcutGamepad.Reset();
        ModBindingCore.NotifyGamepadReset("断连");
    }

    static BindingContext Context() => BindingScene.Current();

    internal static void NotifyKeyboardStale() => ModBindingCore.NotifyKeyboardStale();

    internal static BindingContext CurrentBindingContext() => Context();

    internal static bool IsPad(FKey key) => KeyTable.KeyName(key).StartsWith("Gamepad_", StringComparison.Ordinal);

    internal static bool KeyDown(FKey key, bool shift, bool ctrl, bool alt)
    {
        if (Loading) return true;
        if (!_active) return false;
        if (RightSideKeys.IsSyntheticEcho(key)) return true;
        BindingScene.Observe(false);
        if (BindingEditorHost.HandleKey(key, true, shift, ctrl, alt, Now)) return true;
        if (PadTableRuntime.OnGameKeyDown(key)) return true;
        if (PageHelpInput.TryHandleKeyDown(key, shift, ctrl, alt)) return true;
        string name = KeyTable.KeyName(key);
        if (ModBindingCore.OnKeyboardKey(name, true, shift, ctrl, alt)) return true;
        var context = Context();
        if (context == BindingContext.None) return false;
        if ((context & (BindingContext.World | BindingContext.Inventory)) == 0)
        {
            // 弹层内固定浏览、确认、退出和原有菜单键优先。
            if (name is "Escape" or "BackSpace" or "Enter" or "E" or "Up" or "Down" or "Left" or "Right"
                or "Home" or "End" or "PageUp" or "PageDown") return false;
            var legacy = KeyTable.Match(key, shift, ctrl, alt);
            if (legacy != null && !ModBindingCore.IsClaimedForDispatch(legacy.Id, BindingDevice.Keyboard)) return false;
        }
        if ((context & BindingContext.World) != 0 && ModBindingCore.SlotForPress(name, shift, ctrl, alt) is string slot)
            SlotKeys[slot] = key;
        return ModBindingCore.DispatchKeyboard(name, shift, ctrl, alt, context);
    }

    internal static bool KeyUp(FKey key)
    {
        if (Loading) return true;
        if (!_active) return false;
        if (RightSideKeys.IsSyntheticEcho(key)) return true;
        BindingHold.Release(false, KeyTable.KeyName(key));
        if (BindingEditorHost.HandleKey(key, false, false, false, false, Now)) return true;
        foreach (var slot in QuickSlotAction.Slots)
            if (SlotKeys.TryGetValue(slot.Id, out var held) && held.Equals(key)) SlotKeys.Remove(slot.Id);
        bool captured = ModBindingCore.OnKeyboardKey(KeyTable.KeyName(key), false, false, false, false);
        bool table = PadTableRuntime.OnGameKeyUp(key);
        bool help = PageHelpInput.TryHandleKeyUp(key);
        return captured || table || help;
    }

    static string? Control(FKey key) => KeyTable.KeyName(key) switch
    {
        "Gamepad_DPad_Up" => "Up", "Gamepad_DPad_Down" => "Down",
        "Gamepad_DPad_Left" => "Left", "Gamepad_DPad_Right" => "Right",
        "Gamepad_FaceButton_Bottom" => "A", "Gamepad_FaceButton_Right" => "B",
        "Gamepad_FaceButton_Left" => "X", "Gamepad_FaceButton_Top" => "Y",
        "Gamepad_RightShoulder" => "RB", "Gamepad_LeftThumbstick" => "L3",
        "Gamepad_RightThumbstick" => "R3", "Gamepad_Special_Right" => "Start",
        "Gamepad_Special_Left" => "Back", _ => null
    };

    internal static bool Pad(FKey key, bool down)
    {
        if (Loading) return true;
        if (!_active || !IsPad(key)) return false;
        if (!GameWindow.IsForeground()) { Reset(); return true; }
        if (down) BindingScene.Observe(true);
        if (BindingEditorHost.HandleKey(key, down, false, false, false, Now)) return true;
        if (!down && CapturedPad.Remove(key) && !ModBindingCore.IsCapturing) return true;
        if (down && CapturedPad.Contains(key)) return true;
        if (down ? PadTableRuntime.OnGameKeyDown(key) : PadTableRuntime.OnGameKeyUp(key)) return true;
        if (down && HelpPad.Contains(key)) return true;
        if (!down) HelpPad.Remove(key);
        if (down ? PageHelpInput.TryHandlePadDown(key) : PageHelpInput.TryHandlePadUp(key))
        {
            if (down) HelpPad.Add(key);
            return true;
        }
        if ((!ReviewMode.IsOpen || Control(key) is "Up" or "Down" or "Left" or "Right" or "A" or "B")
            && ReviewShortcutGamepad.HandleKey(key, down)) return true;
        // 第六批接线后，手柄运行账归 BindingPad 的唯一引擎；数字键/扳机由 XInputPoller
        // 与既有帧拍送入。第五批核心仍负责它自己的录入和旧测试，不能再喂同一沿。
        if (BindingPad.IsInstalled && !ModBindingCore.IsCapturing) return false;
        if (!ModBindingCore.HasPadWork) return false;
        string? control = Control(key);
        if (control == null) return false;
        if (ModBindingCore.IsCapturing)
        {
            if (down) CapturedPad.Add(key);
            ModBindingCore.OnGamepadButton(control, down, Now);
            return true;
        }
        var context = Context();
        if ((context & (BindingContext.World | BindingContext.Inventory | BindingContext.NativeDetail)) == 0)
        {
            ModBindingCore.ResetPadEdges();
            return false;
        }
        return ModBindingCore.OnGamepadButton(control, down, Now, context);
    }

    static long Now => BindingPad.Clock();

    // 复用既有手柄采样，只转发扳机边沿和已按住的手势。
    internal static bool Tick(bool left, bool right)
    {
        if (Loading) return true;
        if (!_active) return false;
        if (!GameWindow.IsForeground()) { Reset(); return true; }
        if ((left && !_lt) || (right && !_rt)) BindingScene.Observe(true);
        bool editorTrigger = BindingEditorHost.HandleTriggers(left, right, Now);
        if (BindingEditorHost.Heartbeat(Now) || editorTrigger)
        {
            _lt = left; _rt = right;
            return true;
        }
        bool capture = ModBindingCore.IsCapturing;
        if (!capture && (PageHelpAction.IsOpen || PadTableRuntime.IsReading || PadTableRuntime.IsEditorActive))
        {
            _lt = left; _rt = right;
            if (BindingPad.HasLiveState) ModBindingCore.ResetPadEdges();
            return true;
        }
        if (!capture && left == _lt && right == _rt && !BindingPad.HasLiveState) return Modal;
        var context = Context();
        long now = Now;
        bool consumed = false;
        if (left != _lt) { _lt = left; consumed = ModBindingCore.OnGamepadButton("LT", left, now, context); }
        if (right != _rt) { _rt = right; consumed |= ModBindingCore.OnGamepadButton("RT", right, now, context); }
        return ModBindingCore.OnGamepadHeartbeat(now, context) || consumed || capture || Modal;
    }
}

internal static partial class ModBindingCore
{
    internal static bool HasPadWork
    {
        get
        {
            lock (Gate) return _started && (_captureDevice.HasValue || _claimedGamepad.Count > 0
                || _padExplicit.Count > 0 || _padHeldOrder.Count > 0);
        }
    }

    internal static string? SlotForPress(string key, bool shift, bool ctrl, bool alt)
    {
        lock (Gate)
        {
            foreach (var slot in QuickSlotAction.Slots)
            {
                var chord = EffectiveKeyboardUnsafe(_byId[slot.Id]);
                if (chord != null && chord.Key == key && chord.Matches(shift, ctrl, alt)) return slot.Id;
            }
            return null;
        }
    }
}
