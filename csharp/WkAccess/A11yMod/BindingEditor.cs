using System;
using System.Collections.Generic;
using System.Linq;
using WkAccess.A11y;

namespace WkAccess.A11yMod;

internal enum BindingEditorBackResult
{
    PassThrough = 0,
    Consumed = 1,
    Closed = 2,
}

/// <summary>
/// 第 28、29、32 项共用的键盘/手柄改键表。只做列表、确认和录入编排；
/// 生效值、冲突、保存和恢复都回到 ModBindingCore，本类不保存第二份绑定。
/// 没有轮询、线程、定时器或第二语音出口，所有输入都由既有原始按键入口同步送入。
/// </summary>
internal static class BindingEditor
{
    static readonly BindingView[] NoRows = Array.Empty<BindingView>();
    static BindingView[] _rows = NoRows;
    static int _index;
    static BindingDevice _device;
    static bool _open, _confirm, _confirmYes, _capturing, _literalNext;
    static string? _armKey;
    static string _lastInput = "";
    static long _ignoreNativeBackUntil;
    static readonly HashSet<string> Held = new(StringComparer.Ordinal);
    static readonly HashSet<string> PadDown = new(StringComparer.Ordinal);
    static readonly Dictionary<string, long> Suppress = new(StringComparer.Ordinal);
    static bool _bLone, _bJoined;
    static string _lastSpeech = "";
    static long _lastSpeechAt = -100000;

    /// <summary>组合根挂接：仅在某次键盘改键真正保存成功、核心已播报成功之后通知，用于查询原生键冲突。</summary>
    internal static Action<string>? KeyboardSaved;

    internal static bool IsOpen => _open;
    internal static BindingDevice CurrentDevice => _device;
    internal static bool Capturing => _capturing;
    internal static bool WaitingForRelease => _capturing && _armKey != null;
    internal static bool LiteralKeyboardMode => _literalNext;
    internal static bool ConfirmingRestore => _confirm;
    internal static bool RestoreChoiceYes => _confirmYes;
    internal static int Index => _index;
    internal static int Count => _rows.Length;
    internal static bool OnRestoreRow => _open && _index == _rows.Length;
    internal static string LastInput => _lastInput;
    internal static IReadOnlyList<BindingView> CurrentRows => _rows;

    /// <summary>只列真正支持该设备、并且已经交给统一绑定核心分发的动作。顺序取动作目录。</summary>
    internal static IReadOnlyList<BindingView> GetViews(BindingDevice device)
        => ModBindingCore.GetViews(device).Where(v => v.Editable).ToArray();

    static string Token(bool pad, string control) => (pad ? "p:" : "k:") + control;

    static void Say(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        long now = MonotonicClock.Now;
        if (_lastSpeech == text && now - _lastSpeechAt < 120) return;
        _lastSpeech = text;
        _lastSpeechAt = now;
        try { A11yTolk.Speak(text, interrupt: true, bypassSuppress: true); } catch { }
    }

    internal static string Pretty(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        // 手柄核心的普通键名沿用原样；这里只把手持持续键中文化的展示补全。
        text = text.Replace("LeftShift键", "左Shift键").Replace("RightShift键", "右Shift键")
                   .Replace("LeftControl键", "左Ctrl键").Replace("RightControl键", "右Ctrl键")
                   .Replace("LeftAlt键", "左Alt键").Replace("RightAlt键", "右Alt键");
        // 单独按右 Shift/右 Ctrl 时，核心为沿用现有修饰匹配账会把物理键自身记进修饰位。
        // 存储与匹配保持原值，只在朗读中去掉这个多余的自身前缀。
        string[] trim =
        {
            "Shift+Ctrl+Alt+右Shift键", "Shift+Ctrl+右Shift键", "Shift+Alt+右Shift键", "Shift+右Shift键",
            "Shift+Ctrl+Alt+右Ctrl键", "Ctrl+Alt+右Ctrl键", "Shift+Ctrl+右Ctrl键", "Ctrl+右Ctrl键",
        };
        string[] keep =
        {
            "Ctrl+Alt+右Shift键", "Ctrl+右Shift键", "Alt+右Shift键", "右Shift键",
            "Shift+Alt+右Ctrl键", "Alt+右Ctrl键", "Shift+右Ctrl键", "右Ctrl键",
        };
        for (int i = 0; i < trim.Length; i++) text = text.Replace(trim[i], keep[i]);
        return text;
    }

    static string Label(BindingView row)
        => Pretty(ModBindingCore.GetLabel(row.ActionId, row.Device == BindingDevice.Gamepad) ?? "") is { Length: > 0 } s ? s : "未绑定";

    internal static string DescribeRow(BindingView row) => row.Name + "，" + Label(row) + "。";
    internal static string DescribeCurrent() => _index >= _rows.Length ? "恢复本设备默认。" : DescribeRow(_rows[_index]);

    static string GroupOf(string actionId)
        => ModBindingCore.Actions.FirstOrDefault(a => a.Id == actionId)?.Group ?? "";

    static List<int> GroupStarts()
    {
        var groups = new List<string>();
        var starts = new List<int>();
        for (int i = 0; i < _rows.Length; i++)
        {
            string group = GroupOf(_rows[i].ActionId);
            if (groups.Contains(group, StringComparer.Ordinal)) continue;
            groups.Add(group); starts.Add(i);
        }
        return starts;
    }

    internal static bool Open(BindingDevice device)
    {
        if (_open || !Enum.IsDefined(typeof(BindingDevice), device) || ModBindingCore.IsCapturing) return false;
        var views = GetViews(device);
        if (views.Count == 0) return false;
        ResetAll();
        _rows = views.ToArray();
        _device = device;
        _index = 0;
        _open = true;
        _lastInput = "open:" + device;
        ModBindingCore.ResetPadEdges();
        string title = device == BindingDevice.Keyboard ? "WK Access 键盘按键表" : "WK Access 手柄按键表";
        string help = device == BindingDevice.Keyboard
            ? "上下浏览，左右换组，回车修改，Delete清空，末项恢复默认，Esc返回。"
            : "上下浏览，左右换组，A修改，X清空，末项恢复默认，B返回。";
        Say(title + "。" + help + DescribeCurrent());
        A11yLog.Info($"[改键表] 打开 {title}：可编辑 {_rows.Length} 项，默认未写盘");
        return true;
    }

    static void ClearCaptureLocal()
    {
        _capturing = false;
        _literalNext = false;
        _armKey = null;
        _bLone = _bJoined = false;
    }

    static void ResetAll()
    {
        _rows = NoRows;
        _index = 0;
        _open = _confirm = _confirmYes = _capturing = _literalNext = false;
        _armKey = null;
        _bLone = _bJoined = false;
        _ignoreNativeBackUntil = 0;
        _lastInput = "";
        _lastSpeech = "";
        _lastSpeechAt = -100000;
        Held.Clear();
        PadDown.Clear();
        Suppress.Clear();
    }

    /// <summary>宿主隐藏、销毁、失焦、换宿主或卸载：不朗读，不收尾层，立即释放录入与按键账。</summary>
    internal static void Close()
    {
        if (_capturing) ModBindingCore.NotifyFocusLost();
        ResetAll();
    }

    static void AddSuppress(string token, long until)
    {
        if (until > 0) Suppress[token] = until;
    }

    static void SuppressBackKeys(long now)
    {
        long until = now + 700;
        AddSuppress(Token(false, "Escape"), until);
        AddSuppress(Token(false, "BackSpace"), until);
        AddSuppress(Token(true, "B"), until);
    }

    /// <summary>用户从原始输入正常返回：保留仍按着之键的松开拦截，避免同一下穿透成父页返回。</summary>
    static void CloseFromInput(long now)
    {
        var pending = Held.ToArray();
        ResetAll();
        foreach (var token in pending) AddSuppress(token, now + 5000);
        _ignoreNativeBackUntil = now + 250;
    }

    static bool ConsumeSuppress(string token, bool down, long now)
    {
        if (!Suppress.TryGetValue(token, out long until)) return false;
        if (now <= until)
        {
            if (!down) Suppress.Remove(token);
            return true;
        }
        Suppress.Remove(token);
        return false;
    }

    internal static bool Handle(string control, bool pad, bool down, bool shift, bool ctrl, bool alt, long now)
    {
        if (string.IsNullOrEmpty(control)) return _open;
        string token = Token(pad, control);
        if (ConsumeSuppress(token, down, now)) return true;
        if (!_open) return false;
        if (!down)
        {
            bool wasHeld = Held.Remove(token);
            if (pad) PadDown.Remove(control);
            if (_armKey == token)
            {
                _armKey = null;
                if (_capturing)
                {
                    // 核心可能原本见过这个开门键的按下边沿；让它的松开账能够清掉。
                    if (pad) ModBindingCore.OnGamepadButton(control, false, now, BindingContext.NativeSettings);
                    else ModBindingCore.OnKeyboardKey(control, false, false, false, false, now);
                    SyncCaptureLocal();
                }
                return true;
            }
            if (_capturing)
            {
                bool consumed = CaptureUp(pad, control, now);
                SyncCaptureLocal();
                return consumed;
            }
            // 键盘核心的成功/冲突/取消只清录入态，仍保留按键按下的账直到收到松开；
            // 编辑器已接管该设备的松开，必须把正常松开补回，否则同名键下一次录入会被误当自动重复。
            if (!pad) ModBindingCore.OnKeyboardKey(control, false, false, false, false, now);
            return true;
        }

        if (!Held.Add(token)) return true;
        if (pad) PadDown.Add(control);
        _lastInput = (pad ? "pad:" : "key:") + control + ":down";
        return HandleDown(control, pad, shift, ctrl, alt, now, token);
    }

    static void SyncCaptureLocal()
    {
        if (_capturing && !ModBindingCore.IsCapturing) ClearCaptureLocal();
    }

    static void NotifyKeyboardSavedIfOk(string control)
    {
        if (_capturing || ModBindingCore.CaptureInfo.LastCode != BindingResultCode.Ok) return;
        try { KeyboardSaved?.Invoke(control); }
        catch (Exception ex) { A11yLog.Warning($"[改键表] 原生键提醒查询失败: {ex.GetType().Name}"); }
    }

    static bool HandleDown(string control, bool pad, bool shift, bool ctrl, bool alt, long now, string token)
    {
        if (_armKey != null)
        {
            // 开门键仍按着时普通候选一律不录；取消键仍应随时可退出，不必等玩家先松开。
            bool cancel = (!pad && control is "Escape" or "BackSpace") || (pad && control == "B");
            if (cancel && _capturing)
            {
                ModBindingCore.CancelCapture();
                ClearCaptureLocal();
                if (!pad) _ignoreNativeBackUntil = now + 250;
            }
            return true;
        }
        if (_capturing) return CaptureDown(control, pad, shift, ctrl, alt, now);
        if (_confirm) return ConfirmDown(control, pad, now);
        return BrowseDown(control, pad, now, token);
    }

    static bool ConfirmDown(string control, bool pad, long now)
    {
        bool nav = (!pad && control is "Up" or "Down" or "Left" or "Right")
                || (pad && control is "Up" or "Down" or "Left" or "Right");
        bool back = (!pad && control is "Escape" or "BackSpace") || (pad && control == "B");
        bool confirm = (!pad && control == "Enter") || (pad && control == "A");
        if (back)
        {
            _confirm = _confirmYes = false;
            _ignoreNativeBackUntil = now + 250;
            Say("已取消恢复，保留原绑定。");
            return true;
        }
        if (nav)
        {
            _confirmYes = !_confirmYes;
            Say(_confirmYes ? "确认恢复。" : "取消恢复。");
            return true;
        }
        if (confirm)
        {
            bool yes = _confirmYes;
            _confirm = _confirmYes = false;
            if (!yes) { Say("已取消恢复，保留原绑定。"); return true; }
            var result = ModBindingCore.RestoreDefaults(_device);
            Say(Pretty(result.Message) + "。");
            return true;
        }
        return true;
    }

    static bool BrowseDown(string control, bool pad, long now, string token)
    {
        bool up = control == "Up", down = control == "Down", left = control == "Left", right = control == "Right";
        bool back = (!pad && control is "Escape" or "BackSpace") || (pad && control == "B");
        bool confirm = (!pad && control == "Enter") || (pad && control == "A");
        bool clear = (!pad && control == "Delete") || (pad && control == "X");
        if (back)
        {
            CloseFromInput(now);
            return true;
        }
        int total = _rows.Length + 1;
        if (up || down)
        {
            _index = (_index + (up ? total - 1 : 1)) % total;
            Say(DescribeCurrent());
            return true;
        }
        if (left || right)
        {
            var starts = GroupStarts();
            if (starts.Count == 0) return true;
            int target;
            if (_index >= _rows.Length) target = right ? starts[0] : starts[starts.Count - 1];
            else
            {
                int g = -1;
                for (int i = 0; i < starts.Count; i++) if (starts[i] <= _index) g = i;
                if (g < 0) g = 0;
                target = (g + (right ? 1 : -1) + starts.Count) % starts.Count;
                target = starts[target];
            }
            _index = target;
            Say(DescribeCurrent());
            return true;
        }
        if (clear)
        {
            if (_index >= _rows.Length) return true;
            string id = _rows[_index].ActionId;
            var result = _device == BindingDevice.Keyboard
                ? ModBindingCore.ClearKeyboardBinding(id)
                : ModBindingCore.ClearGamepadBinding(id);
            Say(Pretty(result.Message) + "。");
            return true;
        }
        if (!confirm) return true;
        if (_index >= _rows.Length)
        {
            _confirm = true;
            _confirmYes = false;
            Say("恢复本设备默认？当前取消。左右切换，回车或A确认，Esc或B取消。");
            return true;
        }
        string actionId = _rows[_index].ActionId;
        var begin = ModBindingCore.BeginCapture(actionId, _device);
        if (begin.Ok)
        {
            _capturing = true;
            _literalNext = false;
            _armKey = token;
            _bLone = _bJoined = false;
            A11yLog.Info($"[改键表] 录入 {actionId}，等待{_device}；开门键 {control} 先松开");
        }
        // BeginCapture 已经播报提示；失败也由核心结果字符串说明，不重复朗读。
        else Say(Pretty(begin.Message) + "。");
        return true;
    }

    static void CompleteCaptureLocal()
    {
        ClearCaptureLocal();
    }

    static bool CaptureDown(string control, bool pad, bool shift, bool ctrl, bool alt, long now)
    {
        if (pad) return CapturePadDown(control, now);
        return CaptureKeyboardDown(control, shift, ctrl, alt, now);
    }

    static bool CaptureKeyboardDown(string control, bool shift, bool ctrl, bool alt, long now)
    {
        if (_device != BindingDevice.Keyboard)
        {
            // 回车/退格仍是取消；其他键盘键交给既有核心，它会只提示目标设备而不写绑定。
            bool cancelKey = control is "Escape" or "BackSpace";
            ModBindingCore.OnKeyboardKey(control, true, shift, ctrl, alt, now);
            if (cancelKey) _ignoreNativeBackUntil = now + 250;
            SyncCaptureLocal();
            return true;
        }
        if (_literalNext)
        {
            if (control == "Escape")
            {
                ModBindingCore.OnKeyboardKey(control, true, shift, ctrl, alt, now);
                _ignoreNativeBackUntil = now + 250;
                SyncCaptureLocal();
                return true;
            }
            _literalNext = false;
            bool ok = ModBindingCore.EditorLiteralKeyboard(control, shift, ctrl, alt);
            if (!ok) Say("这个键暂不支持，请再按一个键。");
            SyncCaptureLocal();
            if (ok) NotifyKeyboardSavedIfOk(control);
            return true;
        }
        if (control == "Insert")
        {
            _literalNext = true;
            Say("特殊录入：请按要绑定的键，可按退格键；Esc取消。");
            return true;
        }
        if (control is "Escape" or "BackSpace")
        {
            ModBindingCore.OnKeyboardKey(control, true, shift, ctrl, alt, now);
            _ignoreNativeBackUntil = now + 250;
            SyncCaptureLocal();
            if (control == "BackSpace" && !_capturing)
                Say("要绑定退格键，请重新进入修改，按Insert，再按退格键。");
            return true;
        }
        // 持续动作等修饰键松开再决定是单键还是组合。
        ModBindingCore.OnKeyboardKey(control, true, shift, ctrl, alt, now);
        SyncCaptureLocal();
        NotifyKeyboardSavedIfOk(control);
        return true;
    }

    static bool CapturePadDown(string control, long now)
    {
        if (_device == BindingDevice.Keyboard)
        {
            if (control == "B")
            {
                ModBindingCore.CancelCapture();
                ClearCaptureLocal();
                return true;
            }
            ModBindingCore.OnGamepadButton(control, true, now, BindingContext.NativeSettings);
            SyncCaptureLocal();
            return true;
        }
        if (control == "B")
        {
            bool other = PadDown.Any(x => x != "B");
            var info = ModBindingCore.CaptureInfo;
            bool recording = info.Phase == BindingCapturePhase.Recording;
            if (recording)
            {
                _bLone = !other;
                _bJoined = other;
            }
            else _bLone = _bJoined = false;
        }
        else if (_bLone && !_bJoined) _bJoined = true;
        ModBindingCore.OnGamepadButton(control, true, now, BindingContext.NativeSettings);
        SyncCaptureLocal();
        return true;
    }

    static bool CaptureUp(bool pad, string control, long now)
    {
        if (pad)
        {
            if (control == "B" && _device == BindingDevice.Gamepad && _bLone && !_bJoined)
            {
                // B 单独按：不把这次松开交给核心凑短按，直接取消录入。
                ModBindingCore.CancelCapture();
                ClearCaptureLocal();
                return true;
            }
            bool lone = _bLone;
            if (control == "B") _bLone = _bJoined = false;
            bool consumed = ModBindingCore.OnGamepadButton(control, false, now, BindingContext.NativeSettings);
            return consumed || lone;
        }
        return ModBindingCore.OnKeyboardKey(control, false, false, false, false, now);
    }

    /// <summary>既有帧泵每拍调用，是录入手柄时唯一的手势超时推进口；空闲时这里立即返回。</summary>
    internal static bool Heartbeat(long now)
    {
        if (!_open) return false;
        if (_capturing && _device == BindingDevice.Gamepad && !(_bLone && !_bJoined))
        {
            ModBindingCore.OnGamepadHeartbeat(now, BindingContext.NativeSettings);
            SyncCaptureLocal();
        }
        return true;
    }

    /// <summary>
    /// 原生页返回回调可能和原始 Esc/B 同时到达。编辑器打开时只接这一层：
    /// 录入/确认先取消，否则返回列表；前 250ms 内的重复返回或迟到原始键交给消抖账，不再穿透父页。
    /// </summary>
    internal static BindingEditorBackResult NativeBack(long now)
    {
        if (now <= _ignoreNativeBackUntil) return BindingEditorBackResult.Consumed;
        if (!_open) return BindingEditorBackResult.PassThrough;
        _ignoreNativeBackUntil = now + 250;
        SuppressBackKeys(now);
        if (_capturing)
        {
            ModBindingCore.CancelCapture();
            ClearCaptureLocal();
            return BindingEditorBackResult.Consumed;
        }
        if (_confirm)
        {
            _confirm = _confirmYes = false;
            Say("已取消恢复，保留原绑定。");
            return BindingEditorBackResult.Consumed;
        }
        var pending = Held.ToArray();
        ResetAll();
        foreach (var token in pending) AddSuppress(token, now + 5000);
        SuppressBackKeys(now);
        _ignoreNativeBackUntil = now + 250;
        return BindingEditorBackResult.Closed;
    }
}
