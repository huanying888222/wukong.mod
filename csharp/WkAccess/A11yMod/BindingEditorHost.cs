using System;
using System.Collections.Generic;
using System.Linq;
using UnrealEngine.InputCore;
using UnrealEngine.Runtime;
using UnrealEngine.SlateCore;
using UnrealEngine.UMG;
using WkAccess.A11y;

namespace WkAccess.A11yMod;

/// <summary>
/// 本组独占的宿主适配：原生“设置 → 键盘与鼠标 → 自定义按键”下方一个独立 WK Access 入口，
/// 以及控制器页第三项交给同一个 BindingEditor。这里只建控件、转发原事件和还焦点，
/// 不读写游戏的原生键盘/手柄映射，不建第二套录入或状态机。
/// </summary>
internal static class BindingEditorHost
{
    const string Label = "WK Access";
    sealed class EntryView : BindingMenuEntry
    {
        internal readonly VISettingKeyboard Parent;
        internal readonly GSUIPage Page;
        internal readonly BUI_Button Original;
        internal readonly UUserWidget Template;
        internal readonly FInputSettingTracker Tracker;
        internal bool ReturnToWk;
        internal BUI_Button? FocusedOriginal;
        internal EntryView(VISettingKeyboard parent, GSUIPage page, UUserWidget template, BUI_Button original, FInputSettingTracker tracker)
            : base(parent, "WkAccessKeyEntryKeyboard", BindingEditorHost.Label, template, original, template, 1)
        {
            Parent = parent; Page = page; Template = template; Original = original; Tracker = tracker;
        }

        internal bool IsOriginal(BUI_Button widget)
            => widget.Address == Original.Address || widget.Address == Template.Address;

        internal string OriginalLabel()
        {
            try
            {
                var text = (GSUIUtil.FindChildWidget(Original, "TxtName") as UTextBlock)?.GetText().ToString();
                if (!string.IsNullOrWhiteSpace(text)) return text!.Trim();
            }
            catch (Exception ex) { Warn("native-label", ex); }
            return "自定义键位设置";
        }

        protected override void Open() => BindingEditorHost.Activate(this);
    }

    static readonly Dictionary<VISettingKeyboard, EntryView> Views = new();
    static readonly Dictionary<IntPtr, EntryView> Widgets = new();
    static readonly HashSet<string> Warned = new(StringComparer.Ordinal);
    static bool _armed, _padOpened, _keyboardOpened, _blockOwned;
    static GSUIPage? _blockPage;
    static EntryView? _returnEntry;
    static IntPtr _lastFocusAddress;
    static string _lastFocusText = "";
    static long _lastFocusAt = -100000;

    internal static bool Armed => _armed;
    internal static bool KeyboardHostOpen => _keyboardOpened;
    internal static int HostedEntryCount => Views.Count;
    internal static FInputSettingTracker? KeyboardTracker => Views.Values.LastOrDefault()?.Tracker;

    static T? Field<T>(object? obj, string name) where T : class
        => obj == null ? null : AccessTools.Field(obj.GetType(), name)?.GetValue(obj) as T;

    static void Warn(string where, Exception ex)
    {
        string key = where + ":" + ex.GetType().Name;
        if (!Warned.Add(key)) return;
        try { A11yLog.Warning($"[改键表宿主] {where}: {ex.GetType().Name}"); } catch { }
    }

    static void Say(string text)
    {
        try { A11yTolk.Speak(text, interrupt: true, bypassSuppress: true); } catch { }
    }

    static void AnnounceFocus(IntPtr address, string text)
    {
        long now = MonotonicClock.Now;
        if (_lastFocusAddress == address && _lastFocusText == text && now - _lastFocusAt < 180) return;
        _lastFocusAddress = address; _lastFocusText = text; _lastFocusAt = now;
        Say(text);
    }

    static void ResetAnnouncement()
    {
        _lastFocusAddress = IntPtr.Zero; _lastFocusText = ""; _lastFocusAt = -100000;
    }

    internal static void Start()
    {
        if (_armed) return;
        _armed = true;
        BindingEditor.KeyboardSaved = NativeKeyboardSaved;
        PadTableEditor.Bind(OpenFromGamepad);
        PadTableEditor.PageChanged = SyncDevice;
        PadTableEditor.CurrentRow = EditorRow;
        PadTableEditor.EditorDetached = () => { if (_padOpened) CloseActive(false); };
    }

    internal static void Stop()
    {
        _armed = false;
        BindingEditor.KeyboardSaved = null;
        CloseActive(false);
        PadTableEditor.ClearWithoutCallback();
        foreach (var entry in Views.Values.ToArray()) entry.Detach();
        Views.Clear(); Widgets.Clear(); Warned.Clear();
        _lastFocusAddress = IntPtr.Zero; _lastFocusText = ""; _lastFocusAt = -100000;
    }

    /// <summary>每次挂载前清掉本组上次的入口和临时输入屏蔽；不碰原生按钮。</summary>
    internal static void ResetForMount() => Stop();

    internal static void Attach(VISettingKeyboard parent)
    {
        if (!_armed || parent == null || Views.ContainsKey(parent)) return;
        var template = Field<UUserWidget>(parent, "BIKeyboradEnter");
        var button = Field<BUI_Button>(parent, "MainBtn");
        var tracker = Field<FInputSettingTracker>(parent, "InputSettingTracker");
        if (template == null || button == null || tracker == null) throw new MissingMemberException("原生键鼠入口未就绪");
        var page = parent.GetOwnerPage() ?? throw new InvalidOperationException("设置页缺失");
        var entry = new EntryView(parent, page, template, button, tracker);
        Views.Add(parent, entry);
        Widgets[entry.Button.Address] = entry;
        if (entry.Inner != null && entry.Inner.Address != entry.Button.Address) Widgets[entry.Inner.Address] = entry;
        A11yLog.Info("[改键表] WK Access 入口已加入原生键盘与鼠标页面");
    }

    static void SyncDevice(VISettingKeyboard? keyboard, ESettingInputStat device)
    {
        if (keyboard == null || !Views.TryGetValue(keyboard, out var entry) || !entry.HasButton) return;
        bool show = device == ESettingInputStat.Keyboard;
        if (!show && _returnEntry == entry) CloseActive(false);
        entry.Button.SetVisibility(show ? ESlateVisibility.SelfHitTestInvisible : ESlateVisibility.Collapsed);
        if (!show) entry.ReturnToWk = false;
    }

    static string EditorRow() => !BindingEditor.IsOpen ? "" :
        BindingEditor.ConfirmingRestore ? "恢复默认？" + (BindingEditor.RestoreChoiceYes ? "确认" : "取消")
        : BindingEditor.DescribeCurrent();

    static void Present()
    {
        if (_keyboardOpened) _returnEntry?.ShowRow(EditorRow());
        if (_padOpened) PadTableRuntime.PresentEditor();
    }

    static bool NativeOpenFromKeyboard(EntryView entry)
    {
        if (!entry.Visible || BindingEditor.IsOpen) return false;
        var page = entry.Parent.GetOwnerPage();
        if (page == null || page.GetIsBlockInput()) return false;
        try
        {
            page.SetBlockInput(EBlockInputReason.Manual, true);
            _blockPage = page; _blockOwned = true;
        }
        catch (Exception ex) { Warn("block", ex); Say("无法打开改键页面，请稍后再试。"); return false; }
        bool opened;
        try { opened = BindingEditor.Open(BindingDevice.Keyboard); }
        catch (Exception ex)
        {
            Warn("open-keyboard", ex); opened = false;
        }
        if (!opened)
        {
            ReleaseKeyboardBlock();
            return false;
        }
        _keyboardOpened = true; _returnEntry = entry; entry.ReturnToWk = true;
        Present();
        ResetAnnouncement();
        return true;
    }

    static bool OpenFromGamepad()
    {
        if (BindingInput.Loading || !_armed || BindingEditor.IsOpen) return false;
        bool opened;
        try { opened = BindingEditor.Open(BindingDevice.Gamepad); }
        catch (Exception ex) { Warn("open-gamepad", ex); return false; }
        if (!opened) return false;
        _padOpened = true; _keyboardOpened = false;
        return true;
    }

    static void Activate(EntryView entry)
    {
        if (BindingInput.Loading || !_armed || !entry.Visible || BindingEditor.IsOpen) return;
        if (NativeOpenFromKeyboard(entry)) return;
        if (!BindingEditor.IsOpen)
        {
            RestoreEntryFocus(entry);
            Say("无法打开改键页面，请稍后再试。");
        }
    }

    static void ReleaseKeyboardBlock()
    {
        if (!_blockOwned) return;
        var page = _blockPage;
        _blockOwned = false; _blockPage = null;
        if (page == null) return;
        try { page.SetBlockInput(EBlockInputReason.Manual, false); }
        catch (Exception ex) { Warn("unblock", ex); }
    }

    static void RestoreEntryFocus(EntryView? entry)
    {
        if (entry == null || !entry.Visible) return;
        ResetAnnouncement();
        try { entry.Button.SetFocusOn(EFocusReason.ManualSet); }
        catch (Exception ex) { Warn("refocus", ex); }
        // 引擎可能因焦点地址没变就不派发焦点回调；同一次同步回调由 AnnounceFocus 去重。
        AnnounceFocus(entry.Button.Address, Label);
    }

    static void RestoreAfterUserClose()
    {
        bool pad = _padOpened, keyboard = _keyboardOpened;
        var entry = _returnEntry;
        entry?.ShowRow("");
        _padOpened = _keyboardOpened = false;
        _returnEntry = null;
        ReleaseKeyboardBlock();
        if (keyboard) RestoreEntryFocus(entry);
        if (pad)
        {
            try { PadTableEditor.Return(); }
            catch (Exception ex) { Warn("pad-return", ex); }
        }
    }

    static void CloseActive(bool restoreFocus)
    {
        bool wasOpen = BindingEditor.IsOpen;
        if (!BindingInput.Loading) _returnEntry?.ShowRow("");
        _padOpened = _keyboardOpened = false;
        _returnEntry = null;
        if (wasOpen) BindingEditor.Close();
        ReleaseKeyboardBlock();
        // 控制器宿主的屏幕屏蔽和焦点归 PadTableRuntime；正常用户关闭和外部终止走不同路径。
        if (restoreFocus && wasOpen)
        {
            try { PadTableEditor.Return(); } catch (Exception ex) { Warn("teardown-return", ex); }
        }
    }

    internal static void OnSettingHidden(object page)
    {
        if (ReferenceEquals(_returnEntry?.Page, page)) CloseActive(false);
        foreach (var entry in Views.Values)
            if (ReferenceEquals(entry.Page, page)) entry.ReturnToWk = false;
    }

    internal static void OnSettingDestroyed(object page)
    {
        OnSettingHidden(page);
        foreach (var entry in Views.Values.Where(e => ReferenceEquals(e.Page, page)).ToArray())
        {
            Views.Remove(entry.Parent);
            // A recycled UE address may already point at the replacement page.
            foreach (var key in Widgets.Where(p => ReferenceEquals(p.Value, entry)).Select(p => p.Key).ToArray())
                Widgets.Remove(key);
            entry.Detach();
        }
    }

    /// <summary>既有 BUI_Button 焦点钩子的扩展点；返回真时通用文本提取不再重复读本入口或编辑态。</summary>
    internal static bool OnFocus(BUI_Button? widget)
    {
        if (widget == null) return false;
        if (BindingEditor.IsOpen) return true;
        if (Widgets.TryGetValue(widget.Address, out var entry))
        {
            if (!entry.Visible) return false;
            entry.ReturnToWk = true;
            A11yLog.Info("[改键表] 焦点：WK Access");
            AnnounceFocus(entry.Button.Address, Label);
            return true;
        }
        foreach (var candidate in Views.Values)
        {
            if (!candidate.IsOriginal(widget) || !candidate.Visible) continue;
            candidate.FocusedOriginal = widget;
            candidate.ReturnToWk = false;
            // 外层与 BI_Btn 会先后收到同一次焦点。用同一个地址去重，换到 WK 再回来仍立即读。
            AnnounceFocus(candidate.Template.Address, candidate.OriginalLabel());
            return true;
        }
        return false;
    }

    internal static bool TryNavigate(BUI_Button source, EUINavigation direction, out UWidget target)
    {
        target = source;
        if (BindingInput.Loading || source == null) return false;
        if (BindingEditor.IsOpen) return true;
        foreach (var entry in Views.Values)
        {
            if ((!entry.IsOriginal(source) && !entry.Owns(source)) || !entry.Visible) continue;
            if (entry.IsOriginal(source) && direction == EUINavigation.Down)
            {
                entry.FocusedOriginal = source;
                target = entry.Button; return true;
            }
            if (entry.Owns(source) && direction == EUINavigation.Up)
            {
                target = entry.FocusedOriginal ?? entry.Original; return true;
            }
            if (entry.Owns(source) && direction == EUINavigation.Down)
            {
                target = entry.Button; return true;
            }
        }
        return false;
    }

    internal static bool OriginalActivated(VISettingKeyboard parent)
    {
        if (BindingInput.Loading) return true;
        if (!Views.TryGetValue(parent, out var entry)) return true;
        if (!entry.Visible) return false;
        entry.ReturnToWk = false;
        return true;
    }

    /// <summary>页面自己要把焦点还给原自定义按键时，如果用户从我们入口离开则还给我们的控件。</summary>
    internal static bool RestoreFocus(VISettingKeyboard parent)
    {
        if (BindingInput.Loading) return true;
        if (BindingEditor.IsOpen) return false;
        if (!Views.TryGetValue(parent, out var entry) || !entry.ReturnToWk || !entry.Visible) return true;
        RestoreEntryFocus(entry);
        return false;
    }

    internal static bool NativeBack(long now)
    {
        if (BindingInput.Loading) return false;
        var before = BindingEditor.IsOpen;
        var result = BindingEditor.NativeBack(now);
        if (result == BindingEditorBackResult.Closed && before) RestoreAfterUserClose();
        else if (before) Present();
        return result != BindingEditorBackResult.PassThrough;
    }

    static string? ControlOf(FKey key)
    {
        if (!BindingInput.IsPad(key)) return KeyTable.KeyName(key);
        string name = KeyTable.KeyName(key);
        return name switch
        {
            "Gamepad_DPad_Up" => "Up", "Gamepad_DPad_Down" => "Down", "Gamepad_DPad_Left" => "Left", "Gamepad_DPad_Right" => "Right",
            "Gamepad_FaceButton_Bottom" => "A", "Gamepad_FaceButton_Right" => "B", "Gamepad_FaceButton_Left" => "X", "Gamepad_FaceButton_Top" => "Y",
            "Gamepad_RightShoulder" => "RB", "Gamepad_LeftThumbstick" => "L3", "Gamepad_RightThumbstick" => "R3",
            "Gamepad_Special_Right" => "Start", "Gamepad_Special_Left" => "Back", _ => null
        };
    }

    internal static bool HandleKey(FKey key, bool down, bool shift, bool ctrl, bool alt, long now)
    {
        if (!_armed) return false;
        bool pad = BindingInput.IsPad(key);
        string? control = ControlOf(key);
        if (control == null) return BindingEditor.IsOpen;
        bool before = BindingEditor.IsOpen;
        bool consumed = BindingEditor.Handle(control, pad, down, shift, ctrl, alt, now);
        if (before && !BindingEditor.IsOpen) RestoreAfterUserClose();
        else if (before && consumed) Present();
        return consumed;
    }

    static bool _lt, _rt;
    internal static bool HandleTriggers(bool left, bool right, long now)
    {
        if (!_armed) return false;
        if (!BindingEditor.IsOpen) { _lt = left; _rt = right; return false; }
        bool before = true;
        if (left != _lt) BindingEditor.Handle("LT", true, left, false, false, false, now);
        if (right != _rt) BindingEditor.Handle("RT", true, right, false, false, false, now);
        _lt = left; _rt = right;
        if (before && !BindingEditor.IsOpen) RestoreAfterUserClose();
        return true;
    }

    internal static bool Heartbeat(long now)
    {
        if (!_armed) return false;
        bool before = BindingEditor.IsOpen;
        bool consumed = BindingEditor.Heartbeat(now);
        if (before && !BindingEditor.IsOpen) RestoreAfterUserClose();
        return consumed;
    }

    internal static void FocusLost()
    {
        if (!_armed) return;
        if (BindingEditor.IsOpen) CloseActive(!BindingInput.Loading);
        _lt = _rt = false;
    }

    /// <summary>手柄断开：仅手柄表（含手柄录入）被取消并归还宿主；键盘表和键盘录入保持。</summary>
    internal static void GamepadDisconnected()
    {
        if (!_armed || !BindingEditor.IsOpen || BindingEditor.CurrentDevice != BindingDevice.Gamepad) return;
        CloseActive(true);
        _lt = _rt = false;
    }

    static bool TryNativeKey(string control, out FKey key)
    {
        var known = KeyTable.KeyFromName(control);
        if (known.HasValue) { key = known.Value; return true; }
        key = control switch
        {
            "RightShift" => EKeys.RightShift,
            "RightControl" => EKeys.RightControl,
            _ => default
        };
        return control is "RightShift" or "RightControl";
    }

    /// <summary>
    /// 仅 MOD 保存成功后由核心回调。读取当前原生键鼠追踪器的真实可用项，只提示可能同时触发；
    /// 不改原生映射。追踪器缺失、读取异常或名称不可解析时保持沉默，绝不报“无冲突”。
    /// </summary>
    static void NativeKeyboardSaved(string control)
    {
        var tracker = KeyboardTracker;
        if (tracker == null || !TryNativeKey(control, out var key)) return;
        try
        {
            var names = new List<string>();
            foreach (var pair in tracker.MappableCustomizedKeyConfigs)
            {
                var config = pair.Value;
                if (!tracker.KeyboardSetting.IsUnlock(config.UnlockCondition)) continue;
                if (!tracker.KeyboardSetting.GetCurKey(pair.Key).Equals(key)) continue;
                string name = NativeKeyText.Resolve(null, config.UIWordID);
                if (name.Length == 0 || name == "名称暂不可用") continue;
                if (!names.Contains(name, StringComparer.Ordinal)) names.Add(name);
            }
            if (names.Count == 0) return;
            string hint = "此键同时用于游戏的" + string.Join("、", names) + "，可能同时触发。可在自定义按键中调整。";
            A11yTolk.Speak(hint, interrupt: false, bypassSuppress: true);
            A11yLog.Info("[改键表] MOD 保存成功；已提醒原生同键占用 " + names.Count + " 项");
        }
        catch (Exception ex)
        {
            // 未知时保持沉默，既不改原生也不虚报无冲突。
            Warn("native-conflict", ex);
        }
    }
}
