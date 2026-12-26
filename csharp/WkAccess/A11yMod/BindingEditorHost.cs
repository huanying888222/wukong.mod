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
    sealed class EntryView : GSUIView
    {
        internal readonly VISettingKeyboard Parent;
        internal readonly BUI_Button Original, Button;
        internal readonly BUI_Button? Inner;
        internal readonly UTextBlock Text;
        internal readonly UUserWidget Template;
        internal readonly FInputSettingTracker? Tracker;
        internal bool Attached = true;
        internal EntryView(VISettingKeyboard parent, UUserWidget template, BUI_Button original, FInputSettingTracker? tracker)
        {
            Parent = parent; Template = template; Original = original; Button = null!; Tracker = tracker;
            var widget = UGSE_UMGFuncLib.CreateUserWidgetWithClass(template, new TSubclassOf<UObject>(template.GetClass()))
                ?? throw new InvalidOperationException("WK Access 控件创建失败");
            try
            {
                Button = widget as BUI_Button ?? throw new InvalidOperationException("WK Access 入口不是按钮");
                Inner = GSUIUtil.FindChildWidget(widget, "BI_Btn") as BUI_Button;
                Text = GSUIUtil.FindChildWidget(Inner ?? widget, "TxtName") as UTextBlock
                    ?? throw new InvalidOperationException("WK Access 入口标签缺失");
                var oldInner = GSUIUtil.FindChildWidget(template, "BI_Btn") as UUserWidget;
                var oldText = GSUIUtil.FindChildWidget(oldInner ?? template, "TxtName");
                if (Button.Address == template.Address || Button.Address == original.Address
                    || (Inner != null && (Inner.Address == original.Address || Inner.Address == Button.Address))
                    || Text.Address == oldText?.Address || Text.Address == Button.Address || Text.Address == Inner?.Address)
                    throw new InvalidOperationException("WK Access 与原生入口共享控件，拒绝写入");
                Init(new FName("WkAccessBindingEditorKeyboard"), parent, widget);
                var panel = template.GetParent() ?? throw new InvalidOperationException("原生自定义按键入口容器缺失");
                panel.AddChild(widget);
                GSUIPanelSlotHelper.WidgetSlotCopy(template, widget);
                widget.SetVisibility(ESlateVisibility.SelfHitTestInvisible);
                if (Inner != null) Button.InitBindSetBtnState(Inner);
                BindButton(Button);
                if (Inner != null && Inner.Address != Button.Address) BindButton(Inner);
                Text.SetText(FText.FromString(Label));
                A11yLog.Info($"[改键表] 独立入口：原生={original.Address}，模组={Button.Address}，内按钮={Inner?.Address}");
            }
            catch
            {
                if (widget.Address != template.Address && widget.Address != original.Address)
                    try { widget.RemoveFromParent(); } catch { }
                try { if (AccessTools.Field(parent.GetType(), "ChildViewList")?.GetValue(parent) is System.Collections.IList list) list.Remove(this); } catch { }
                throw;
            }
        }

        void BindButton(BUI_Button button)
        {
            button.OnGSButtonActived += OnActivated;
            button.InitCustomWidgetNavigationDelegate();
            button.SetCustomWidgetNavigation(EUINavigation.Up);
            button.SetCustomWidgetNavigation(EUINavigation.Down);
        }

        void OnActivated(int _) => BindingEditorHost.Activate(this);

        internal bool Owns(UUserWidget widget)
            => widget.Address == Button.Address || (Inner != null && widget.Address == Inner.Address);

        internal void Detach()
        {
            Attached = false;
            try { Button.OnGSButtonActived -= OnActivated; } catch { }
            try { if (Inner != null && Inner.Address != Button.Address) Inner.OnGSButtonActived -= OnActivated; } catch { }
            try { Button.RemoveFromParent(); } catch { }
            try
            {
                if (AccessTools.Field(Parent.GetType(), "ChildViewList")?.GetValue(Parent) is System.Collections.IList list)
                    list.Remove(this);
            }
            catch { }
        }
    }

    static readonly Dictionary<VISettingKeyboard, EntryView> Views = new();
    static readonly Dictionary<IntPtr, EntryView> Widgets = new();
    static readonly HashSet<string> Warned = new(StringComparer.Ordinal);
    static bool _armed, _padOpened, _keyboardOpened, _blockOwned, _returnToEntry;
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
        var entry = new EntryView(parent, template, button, tracker);
        Views.Add(parent, entry);
        Widgets[entry.Button.Address] = entry;
        if (entry.Inner != null && entry.Inner.Address != entry.Button.Address) Widgets[entry.Inner.Address] = entry;
        A11yLog.Info("[改键表] WK Access 入口已加入原生键盘与鼠标页面");
    }

    static bool NativeOpenFromKeyboard(EntryView entry)
    {
        if (!entry.Attached || BindingEditor.IsOpen) return false;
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
        _keyboardOpened = true; _returnEntry = entry; _returnToEntry = true;
        ResetAnnouncement();
        return true;
    }

    static bool OpenFromGamepad()
    {
        if (!_armed || BindingEditor.IsOpen) return false;
        bool opened;
        try { opened = BindingEditor.Open(BindingDevice.Gamepad); }
        catch (Exception ex) { Warn("open-gamepad", ex); return false; }
        if (!opened) return false;
        _padOpened = true; _keyboardOpened = false;
        return true;
    }

    static void Activate(EntryView entry)
    {
        if (!_armed || !entry.Attached || BindingEditor.IsOpen) return;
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
        if (entry == null || !entry.Attached) return;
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
        _padOpened = _keyboardOpened = false;
        _returnEntry = null;
        ReleaseKeyboardBlock();
        if (keyboard) { _returnToEntry = true; RestoreEntryFocus(entry); }
        if (pad)
        {
            try { PadTableEditor.Return(); }
            catch (Exception ex) { Warn("pad-return", ex); }
        }
    }

    static void CloseActive(bool restoreFocus)
    {
        bool wasOpen = BindingEditor.IsOpen;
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

    internal static void OnSettingHidden()
    {
        CloseActive(false);
        _returnToEntry = false;
    }

    internal static void OnSettingDestroyed()
    {
        CloseActive(false);
        _returnToEntry = false;
        foreach (var entry in Views.Values.ToArray()) entry.Detach();
        Views.Clear(); Widgets.Clear();
    }

    /// <summary>既有 BUI_Button 焦点钩子的扩展点；返回真时通用文本提取不再重复读本入口或编辑态。</summary>
    internal static bool OnFocus(BUI_Button? widget)
    {
        if (widget == null) return false;
        if (BindingEditor.IsOpen) return true;
        if (Widgets.TryGetValue(widget.Address, out var entry))
        {
            if (!entry.Attached) return false;
            _returnToEntry = true;
            ResetAnnouncement();
            AnnounceFocus(widget.Address, Label);
            return true;
        }
        foreach (var candidate in Views.Values)
        {
            if (!candidate.Attached) continue;
            if (widget.Address == candidate.Original.Address || widget.Address == candidate.Parent.GetRootUserWidget().Address)
            {
                _returnToEntry = false;
                break;
            }
        }
        return false;
    }

    internal static bool TryNavigate(BUI_Button source, EUINavigation direction, out UWidget target)
    {
        target = source;
        if (source == null) return false;
        if (BindingEditor.IsOpen) return true;
        foreach (var entry in Views.Values)
        {
            if (!entry.Attached) continue;
            if (source.Address == entry.Original.Address && direction == EUINavigation.Down)
            {
                target = entry.Button; return true;
            }
            if (entry.Owns(source) && direction == EUINavigation.Up)
            {
                target = entry.Original; return true;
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
        if (!Views.TryGetValue(parent, out var entry) || !entry.Attached) return true;
        _returnToEntry = false;
        return true;
    }

    /// <summary>页面自己要把焦点还给原自定义按键时，如果用户从我们入口离开则还给我们的控件。</summary>
    internal static bool RestoreFocus(VISettingKeyboard parent)
    {
        if (BindingEditor.IsOpen) return false;
        if (!_returnToEntry || !Views.TryGetValue(parent, out var entry) || !entry.Attached) return true;
        RestoreEntryFocus(entry);
        return false;
    }

    internal static bool NativeBack(long now)
    {
        var before = BindingEditor.IsOpen;
        var result = BindingEditor.NativeBack(now);
        if (result == BindingEditorBackResult.Closed && before) RestoreAfterUserClose();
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
        if (BindingEditor.IsOpen) CloseActive(true);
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
