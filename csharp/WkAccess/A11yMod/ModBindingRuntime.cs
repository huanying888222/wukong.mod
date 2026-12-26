using System;
using System.Collections.Generic;
using System.Linq;
using WkAccess.A11y;

namespace WkAccess.A11yMod;

internal static partial class ModBindingCore
{
    static bool _capPadInvalid;
    static bool _capPadSuppressUntilRelease;
    static long _capPadFirstDownAt;
    static readonly List<string> _capPadReleaseOrder = new();

    static void Speak(string text)
    {
        try { A11yTolk.Speak(text, interrupt: true, bypassSuppress: true); } catch { }
    }

    static void ResetCaptureTransientUnsafe()
    {
        _captureDevice = null;
        _captureActionId = null;
        _capturePhase = BindingCapturePhase.Idle;
        _captureModifierBits = 0;
        _capPadTaps = 0;
        _capPadCombo = null;
        _capPadLastRelease = 0;
        _capPadReady = false;
        _capPadInvalid = false;
        _capPadSuppressUntilRelease = false;
        _capPadDownOrder.Clear();
        _capPadDownAt.Clear();
        _capPadReleaseOrder.Clear();
        HoldResetCaptureUnsafe();
    }

    static readonly HashSet<string> _usedModifiers = new(StringComparer.Ordinal);
    static readonly Dictionary<string, string[]> _chordAtPress = new(StringComparer.Ordinal);
    static readonly Dictionary<string, string[]> _tapModifiers = new(StringComparer.Ordinal);
    static readonly Dictionary<string, long> _priorPress = new(StringComparer.Ordinal);
    static string? _lastControl;
    static BindingContext _padContext;

    internal static void ResetPadEdges()
    {
        if (BindingPad.IsInstalled) BindingPad.Reset();
        lock (Gate) ClearRuntimePadUnsafe();
    }

    static void ClearRuntimePadUnsafe()
    {
        _usedModifiers.Clear();
        _chordAtPress.Clear();
        _tapModifiers.Clear();
        _priorPress.Clear();
        _lastControl = null;
        _padContext = BindingContext.None;
        _padHeldOrder.Clear();
        _padDownAt.Clear();
        _padLastRelease.Clear();
        _padPrevRelease.Clear();
        _padHoldFired.Clear();
        _padHoldConsumed.Clear();
        _padExternalLong.Clear();
    }

    static void ResetTransientUnsafe()
    {
        ResetCaptureTransientUnsafe();
        _keyDown.Clear();
        ClearRuntimePadUnsafe();
    }

    internal static BindingResult BeginCapture(string actionId, BindingDevice device)
    {
        lock (Gate)
        {
            EnsureLoadedUnsafe();
            if (!_byId.TryGetValue(actionId, out var a)) return BindingResult.Fail(BindingResultCode.UnknownAction, "没有这个动作");
            if (!a.Supports(device)) return BindingResult.Fail(BindingResultCode.DeviceUnsupported, "该动作不支持此设备");
            if (!IsOwnedUnsafe(actionId, device)) return BindingResult.Fail(BindingResultCode.DeviceNotMigrated, "该项仍由旧设置管理，下一批迁移后再录");
            // 进入录入即终止同设备正按住的旧归属；不能把录入键或旧按住尾沿当作世界动作。
            BindingHold.Cancel(device == BindingDevice.Gamepad);
            ResetCaptureTransientUnsafe();
            _captureDevice = device;
            _captureActionId = actionId;
            _lastCaptureCode = null;
            if (device == BindingDevice.Keyboard)
            {
                _capturePhase = BindingCapturePhase.Recording;
                _captureModifierBits = HeldModifierBitsUnsafe();
                _lastCaptureMessage = $"{a.Name}，当前{GetLabel(actionId, false) ?? "未绑定"}，请按下新键；Esc或退格取消";
            }
            else
            {
                // 进录入先清运行账；此刻仍按着的键必须先全部松开，避免把旧动作的尾沿当新输入。
                bool clean = _padHeldOrder.Count == 0;
                _capPadDownOrder.Clear();
                _capPadDownOrder.AddRange(_padHeldOrder);
                ClearRuntimePadUnsafe();
                _capPadReady = clean;
                _capturePhase = clean ? BindingCapturePhase.Recording : BindingCapturePhase.WaitingForRelease;
                _capPadSuppressUntilRelease = !clean;
                _lastCaptureMessage = clean
                    ? $"{a.Name}，当前{GetLabel(actionId, true) ?? "未绑定"}，请按手柄手势；Esc或退格取消"
                    : $"{a.Name}，请先松开全部手柄键；Esc或退格取消";
                if (!clean) _capPadSuppressUntilRelease = false;   // WaitingForRelease 自己会跟踪松开
            }
            if (BindingHold.IsContinuous(actionId))
                _lastCaptureMessage = device == BindingDevice.Keyboard
                    ? $"{a.Name}，当前{GetLabel(actionId, false) ?? "未绑定"}，请按下新键；右Shift等修饰键可单独按住再松开；Esc或退格取消"
                    : $"{a.Name}，当前{GetLabel(actionId, true) ?? "未绑定"}，请按下并松开要绑定的手柄组合；Esc或退格取消";
            A11yLog.Info($"[绑定核心] 进入{(device == BindingDevice.Keyboard ? "键盘" : "手柄")}录入：{a.Name}");
            Speak(_lastCaptureMessage);
            return BindingResult.Success(_lastCaptureMessage);
        }
    }

    internal static BindingResult CancelCapture()
    {
        lock (Gate)
        {
            if (!_captureDevice.HasValue) return BindingResult.Fail(BindingResultCode.NotCapturing, "当前没有录入");
            ResetCaptureTransientUnsafe();
            _lastCaptureCode = null;
            _lastCaptureMessage = "已取消修改";
            A11yLog.Info("[绑定核心] 录入取消，未改任何键");
            Speak(_lastCaptureMessage);
            return BindingResult.Success(_lastCaptureMessage);
        }
    }

    /// <summary>失焦：取消录入并清空所有半截按住/多击账。不写配置、不播报。</summary>
    internal static void NotifyFocusLost()
    {
        if (BindingPad.IsInstalled) BindingPad.Reset();
        lock (Gate)
        {
            if (_captureDevice.HasValue)
            {
                ResetCaptureTransientUnsafe();
                _lastCaptureMessage = "失焦，已取消录入";
                A11yLog.Info("[绑定核心] 失焦，取消录入");
            }
            _keyDown.Clear();
            _captureModifierBits = 0;
            ClearRuntimePadUnsafe();
        }
    }

    /// <summary>手柄断开/换局/换事件集：清设备账；若正在录手柄则取消，键盘绑定不动。</summary>
    internal static void NotifyGamepadReset(string reason)
    {
        if (BindingPad.IsInstalled) BindingPad.Reset();
        lock (Gate)
        {
            if (_captureDevice == BindingDevice.Gamepad)
            {
                ResetCaptureTransientUnsafe();
                _lastCaptureMessage = "手柄已断开，已取消录入";
            }
            ClearRuntimePadUnsafe();
            A11yLog.Info($"[绑定核心] 手柄运行账清空：{reason}");
        }
    }

    static bool IsKeyboardModifier(string keyName)
        => keyName == "LeftShift" || keyName == "RightShift" || keyName == "LeftControl" || keyName == "RightControl"
           || keyName == "LeftAlt" || keyName == "RightAlt";

    static int HeldModifierBitsUnsafe()
    {
        int bits = 0;
        foreach (var k in _keyDown)
        {
            if (k == "LeftShift" || k == "RightShift") bits |= 1;
            else if (k == "LeftControl" || k == "RightControl") bits |= 2;
            else if (k == "LeftAlt" || k == "RightAlt") bits |= 4;
        }
        return bits;
    }

    static void SetCaptureFailureUnsafe(BindingResultCode code, string message)
    {
        _lastCaptureCode = code;
        _lastCaptureMessage = message;
    }

    /// <summary>
    /// 键盘事件先送这里：只有正在录入才会消费。按下重复不重复报错；修饰键单独按下不结单；
    /// Esc/退格取消且不写任何键；冲突保留旧值并继续等。成功时当场事务提交，失败保留旧值。
    /// </summary>
    internal static bool OnKeyboardKey(string keyName, bool down, bool shift, bool ctrl, bool alt, long nowMs = 0)
    {
        lock (Gate)
        {
            if (!_started || string.IsNullOrEmpty(keyName)) return false;
            if (down)
            {
                if (!_keyDown.Add(keyName)) return _captureDevice.HasValue;
                if (IsKeyboardModifier(keyName))
                    _captureModifierBits = HeldModifierBitsUnsafe();
                if (!_captureDevice.HasValue) return false;
                if (keyName == "Escape" || keyName == "BackSpace")
                {
                    ResetCaptureTransientUnsafe();
                    _lastCaptureCode = null; _lastCaptureMessage = "已取消修改";
                    A11yLog.Info("[绑定核心] 录入取消，未改任何键");
                    Speak(_lastCaptureMessage);
                    return true;
                }
                if (_captureDevice != BindingDevice.Keyboard)
                {
                    Speak("正在录入手柄，请按手柄键；Esc或退格取消");
                    return true;
                }
                if (HoldKeyboardCaptureActiveUnsafe())
                    return OnHoldKeyboardDownUnsafe(keyName, shift, ctrl, alt);
                if (IsKeyboardModifier(keyName))
                {
                    _lastCaptureMessage = "请再按一个主键；Esc或退格取消";
                    return true;
                }
                if (!KnownKeys.Contains(keyName))
                {
                    SetCaptureFailureUnsafe(BindingResultCode.InvalidBinding, "这个键暂不支持，请再按一个键");
                    Speak(_lastCaptureMessage);
                    return true;
                }
                int bits = _captureModifierBits | (shift ? 1 : 0) | (ctrl ? 2 : 0) | (alt ? 4 : 0);
                var chord = new ModKeyChord(keyName,
                    (bits & 1) != 0 ? BindingModifier.Yes : BindingModifier.No,
                    (bits & 2) != 0 ? BindingModifier.Yes : BindingModifier.No,
                    (bits & 4) != 0 ? BindingModifier.Yes : BindingModifier.No);
                if (!_byId.TryGetValue(_captureActionId ?? "", out var action)) { ResetCaptureTransientUnsafe(); return true; }
                var conflict = FindConflictKeyboardUnsafe(action, chord);
                if (conflict != null)
                {
                    _lastCaptureCode = BindingResultCode.Conflict;
                    _lastCaptureMessage = $"{DescribeChord(chord)}，{conflict.Name}在用，换个键";
                    A11yLog.Info($"[绑定核心] 拒绝录入：{_lastCaptureMessage}；旧绑定未覆盖，仍等新键");
                    Speak(_lastCaptureMessage);
                    return true;
                }
                var result = SetKeyboardBinding(action.Id, chord);
                _lastCaptureCode = result.Code;
                _lastCaptureMessage = result.Message;
                if (result.Ok) ResetCaptureTransientUnsafe();
                Speak(result.Message);
                return true;
            }
            else
            {
                if (HoldKeyboardCaptureActiveUnsafe() && IsKeyboardModifier(keyName))
                    return OnHoldKeyboardModifierUpUnsafe(keyName);
                _keyDown.Remove(keyName);
                if (IsKeyboardModifier(keyName)) _captureModifierBits = HeldModifierBitsUnsafe();
                return _captureDevice.HasValue;
            }
        }
    }

    /// <summary>
    /// 从既有输入入口到回调。只分发已交给核心的设备动作（新六项 + 镜像已登记的旧代表）；
    /// 同一按键只会命中最先登记的一个有效项，Handler 返回 false 也不会落到另一个动作。
    /// </summary>
    internal static bool DispatchKeyboard(string keyName, bool shift, bool ctrl, bool alt, BindingContext context = BindingContext.World)
    {
        string? actionId = null;
        string? holdId = null;
        string[]? holdParticipants = null;
        lock (Gate)
        {
            if (!_started || !_loaded || _captureDevice.HasValue || string.IsNullOrEmpty(keyName)) return false;
            foreach (var a in _actions)
            {
                if (!IsOwnedUnsafe(a.Id, BindingDevice.Keyboard)) continue;
                if (!BindingScene.Allows(a.Id, false, context)) continue;
                var chord = EffectiveKeyboardUnsafe(a);
                if (chord == null || !string.Equals(chord.Key, keyName, StringComparison.Ordinal) || !chord.Matches(shift, ctrl, alt)) continue;
                if (BindingHold.IsContinuous(a.Id))
                {
                    // 只留状态快照，离开公共锁后再开始真实持续动作。
                    holdId = a.Id;
                    var parts = new List<string> { keyName };
                    if (chord.Shift == BindingModifier.Yes && !BindingHoldRules.ModifierOwnsPrefix(keyName, 1))
                        foreach (var held in _keyDown)
                            if ((held == "LeftShift" || held == "RightShift") && !parts.Contains(held)) parts.Add(held);
                    if (chord.Ctrl == BindingModifier.Yes && !BindingHoldRules.ModifierOwnsPrefix(keyName, 2))
                        foreach (var held in _keyDown)
                            if ((held == "LeftControl" || held == "RightControl") && !parts.Contains(held)) parts.Add(held);
                    if (chord.Alt == BindingModifier.Yes && !BindingHoldRules.ModifierOwnsPrefix(keyName, 4))
                        foreach (var held in _keyDown)
                            if ((held == "LeftAlt" || held == "RightAlt") && !parts.Contains(held)) parts.Add(held);
                    holdParticipants = parts.ToArray();
                    break;
                }
                actionId = a.Id;
                break;
            }
        }
        if (actionId != null) return RunClaimed(actionId, false);
        if (holdId == null) return false;
        bool began = BindingHold.Press(holdId!, false, keyName, holdParticipants);
        A11yLog.Info($"[绑定核心] 持续键分发 {keyName} → {holdId}（{(began ? "已认领" : "闸门未开始；仍由绑定占用，不落旧表")}）");
        // 配到了持续绑定就归它：即使开始被闸门拒绝（未记按下），也不能继续落给旧表或别的动作。
        return true;
    }

    internal static bool RunClaimed(string id, bool pad)
    {
        Func<bool, bool>? run;
        lock (Gate)
        {
            if (!_started || _captureDevice.HasValue || !IsOwnedUnsafe(id, pad ? BindingDevice.Gamepad : BindingDevice.Keyboard)
                || !_handlers.TryGetValue(id, out run)) return false;
        }
        try { return run(pad); }
        catch (Exception ex)
        {
            A11yLog.Warning($"[绑定核心] {id} 回调异常: {ex.GetType().Name}，该键已消费");
            return true;
        }
    }

    static bool InvokeUnsafe(ModAction a, bool gamepad, string what)
    {
        if (!_handlers.TryGetValue(a.Id, out var handler) || handler == null) return false;
        try
        {
            A11yLog.Info($"[绑定核心] 分发 {what} → {a.Name}（{a.Id}，{(gamepad ? "手柄" : "键盘")}）");
            return handler(gamepad);
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[绑定核心] {a.Id} 回调异常: {ex.GetType().Name}; 按已消费处理，不落到另一动作");
            return true;
        }
    }

    static string[] ModifierSetForReleaseUnsafe(string released)
    {
        return _padHeldOrder.Where(c => !string.Equals(c, released, StringComparison.Ordinal))
            .OrderBy(c => Array.IndexOf(ModPadBinding.ControlOrder, c)).ToArray();
    }

    static bool PadMatches(ModPadBinding b, string released, BindingGesture gesture, string[] modifiers)
    {
        if (!string.Equals(b.Control, released, StringComparison.Ordinal) || b.Gesture != gesture) return false;
        if (b.Modifiers.Count != modifiers.Length) return false;
        for (int i = 0; i < modifiers.Length; i++)
            if (!string.Equals(b.Modifiers[i], modifiers[i], StringComparison.Ordinal)) return false;
        return true;
    }

    static bool HasTripleBindingUnsafe(string released, string[] modifiers)
    {
        foreach (var a in _actions)
        {
            if (!IsOwnedUnsafe(a.Id, BindingDevice.Gamepad)) continue;
            var b = EffectiveGamepadUnsafe(a);
            if (b != null && PadMatches(b, released, BindingGesture.Triple, modifiers)) return true;
        }
        return false;
    }

    /// <summary>
    /// 游戏手柄按下/松开沿。松开即判：第三下优先三连，否则第二下双击，否则第一次短按；
    /// 第一下立刻回调，不为等后两下挂起。长按由 OnGamepadHeartbeat 到点判，释放尾沿不再算点击。
    /// </summary>
    internal static bool OnGamepadButton(string control, bool down, long nowMs, BindingContext context = BindingContext.World)
    {
        if (BindingPad.IsInstalled && !IsCapturing) return BindingPad.Button(control, down, nowMs, context);
        lock (Gate)
        {
            if (!_started || Array.IndexOf(ModPadBinding.ControlOrder, control) < 0) return false;
            if (_captureDevice.HasValue)
            {
                OnCaptureGamepadButtonUnsafe(control, down, nowMs);
                return true;
            }
            if (_padContext != context) { ClearRuntimePadUnsafe(); _padContext = context; }
            if (down)
            {
                if (_padHeldOrder.Contains(control)) return false;
                if (_lastControl != control)
                {
                    _padLastRelease.Clear();
                    _padPrevRelease.Clear();
                    _priorPress.Clear();
                    _lastControl = control;
                }
                // 与录入相同，最后按下的是主键，先松哪一颗都只派发一次。
                var mods = ModifierSetForReleaseUnsafe(control);
                if (mods.Length != 0)
                {
                    foreach (var action in _actions)
                    {
                        if (!BindingScene.Allows(action.Id, true, context) || !IsOwnedUnsafe(action.Id, BindingDevice.Gamepad)) continue;
                        var binding = EffectiveGamepadUnsafe(action);
                        if (binding == null || !PadMatches(binding, control, binding.Gesture, mods)) continue;
                        _chordAtPress[control] = mods;
                        foreach (var mod in mods) _usedModifiers.Add(mod);
                        break;
                    }
                }
                _padExternalLong.Remove(control);
                _padHeldOrder.Add(control);
                _padDownAt[control] = nowMs;
                _padHoldFired.Remove(control);
                _padHoldConsumed.Remove(control);
                return false;
            }
            if (!_padDownAt.TryGetValue(control, out var downAt)) return false;
            _padHeldOrder.Remove(control);
            _padDownAt.Remove(control);
            _chordAtPress.TryGetValue(control, out var savedMods);
            _chordAtPress.Remove(control);
            if (_usedModifiers.Remove(control))
            {
                _padHoldFired.Remove(control); _padHoldConsumed.Remove(control);
                _padLastRelease.Remove(control); _padPrevRelease.Remove(control);
                return true;
            }
            if (_padExternalLong.Remove(control))
            {
                // 旧手柄入口已按长按处理（例如 R3 到点解锁在旧看门狗里）；这次释放不得在核心凑成双击。
                _padHoldFired.Remove(control); _padHoldConsumed.Remove(control);
                _padLastRelease.Remove(control); _padPrevRelease.Remove(control);
                return false;
            }
            bool holdFired = _padHoldFired.Remove(control);
            bool holdConsumed = _padHoldConsumed.Remove(control);
            if (holdFired)
            {
                _padLastRelease.Remove(control); _padPrevRelease.Remove(control);
                return holdConsumed;
            }
            if (nowMs < downAt) { _padLastRelease.Remove(control); _padPrevRelease.Remove(control); return false; }
            long heldMs = nowMs - downAt;
            var modifiers = savedMods ?? ModifierSetForReleaseUnsafe(control);
            if (!_tapModifiers.TryGetValue(control, out var priorMods) || !priorMods.SequenceEqual(modifiers))
            {
                _padLastRelease.Remove(control); _padPrevRelease.Remove(control); _priorPress.Remove(control);
            }
            _tapModifiers[control] = modifiers;
            bool hasLast = _padLastRelease.TryGetValue(control, out var last);
            bool hasPrev = _padPrevRelease.TryGetValue(control, out var prev);
            _priorPress.TryGetValue(control, out var priorDown);
            _priorPress[control] = downAt;
            if (heldMs >= 500)
            {
                // 长按/超短按上限：不参与单击、双击或三连计时。
                _padLastRelease.Remove(control); _padPrevRelease.Remove(control);
                return false;
            }

            var triple = new List<ModAction>();
            var dbl = new List<ModAction>();
            var tap = new List<ModAction>();
            foreach (var a in _actions)
            {
                if (!IsOwnedUnsafe(a.Id, BindingDevice.Gamepad) || !BindingScene.Allows(a.Id, true, context)) continue;
                var b = EffectiveGamepadUnsafe(a);
                if (b == null || !string.Equals(b.Control, control, StringComparison.Ordinal)) continue;
                if (heldMs > a.PadTapMaxMs) continue;
                if (PadMatches(b, control, BindingGesture.Triple, modifiers)
                    && hasLast && hasPrev && nowMs >= last && last >= prev
                    && nowMs - last <= a.PadTripleWindowMs && last - prev <= a.PadTripleWindowMs) triple.Add(a);
                else if (PadMatches(b, control, BindingGesture.Double, modifiers)
                        && hasLast && nowMs >= last && (a.Id == "kb.route.repath"
                            ? downAt >= priorDown && downAt - priorDown <= a.PadDoubleWindowMs
                            : nowMs - last <= a.PadDoubleWindowMs)) dbl.Add(a);
                else if (PadMatches(b, control, BindingGesture.Tap, modifiers) && heldMs <= a.PadTapMaxMs) tap.Add(a);
            }

            List<ModAction> chosen;
            if (triple.Count > 0)
            {
                chosen = triple;
                _padLastRelease.Remove(control); _padPrevRelease.Remove(control);
            }
            else if (dbl.Count > 0)
            {
                chosen = dbl;
                if (HasTripleBindingUnsafe(control, modifiers)) { if (hasLast) _padPrevRelease[control] = last; _padLastRelease[control] = nowMs; }
                else { _padLastRelease.Remove(control); _padPrevRelease.Remove(control); }
            }
            else
            {
                chosen = tap;
                if (hasLast) _padPrevRelease[control] = last;
                _padLastRelease[control] = nowMs;
            }
            foreach (var a in chosen)
            {
                var b = EffectiveGamepadUnsafe(a)!;
                if (InvokeUnsafe(a, true, b.Describe())) return true;
                if (a.Id.StartsWith("kb.teleport.", StringComparison.Ordinal))
                {
                    foreach (var scan in tap)
                        if (scan.Id.StartsWith("kb.scan.", StringComparison.Ordinal))
                            return InvokeUnsafe(scan, true, EffectiveGamepadUnsafe(scan)!.Describe());
                }
            }
            return false;
        }
    }

    /// <summary>
    /// 现有帧泵每拍可调用；只有核心已收到按下且到长按阈值才工作，空闲时零动作。
    /// 不是新轮询：不注册回调、不起线程、不安排计时器。
    /// </summary>
    internal static bool OnGamepadHeartbeat(long nowMs, BindingContext context = BindingContext.World)
    {
        if (BindingPad.IsInstalled && !IsCapturing) return BindingPad.Heartbeat(nowMs, context);
        lock (Gate)
        {
            if (!_started) return false;
            if (_captureDevice == BindingDevice.Gamepad)
            {
                CaptureGamepadHeartbeatUnsafe(nowMs);
                return true;
            }
            if (_captureDevice.HasValue || _padHeldOrder.Count == 0) return false;
            if (_padContext != context) { ClearRuntimePadUnsafe(); return false; }
            bool any = false;
            foreach (var control in _padHeldOrder.ToArray())
            {
                if (_usedModifiers.Contains(control) || _padHoldFired.Contains(control) || !_padDownAt.TryGetValue(control, out var downAt)) continue;
                long heldMs = nowMs - downAt;
                if (heldMs < 0) continue;
                if (_chordAtPress.TryGetValue(control, out var chordMods) && chordMods.Any(m => !_padHeldOrder.Contains(m))) continue;
                var modifiers = _padHeldOrder.Where(c => c != control)
                    .OrderBy(c => Array.IndexOf(ModPadBinding.ControlOrder, c)).ToArray();
                foreach (var a in _actions)
                {
                    if (!IsOwnedUnsafe(a.Id, BindingDevice.Gamepad) || !BindingScene.Allows(a.Id, true, context)) continue;
                    var b = EffectiveGamepadUnsafe(a);
                    if (b == null || !PadMatches(b, control, BindingGesture.Hold, modifiers) || heldMs < a.PadHoldMs) continue;
                    _padHoldFired.Add(control);
                    if (InvokeUnsafe(a, true, b.Describe())) { _padHoldConsumed.Add(control); any = true; }
                    break;
                }
            }
            return any;
        }
    }

    /// <summary>
    /// 旧分发仍拥有某个长按动作时，在到点沿通知核心：本轮已属长按，释放沿不能拿来凑双击。
    /// 仅作跨新旧路径的手势对账；核心不因此执行任何旧动作。
    /// </summary>
    internal static void NotifyExternalLongPress(string control)
    {
        lock (Gate)
        {
            if (!_padDownAt.ContainsKey(control)) return;
            _padExternalLong.Add(control);
            _padLastRelease.Remove(control); _padPrevRelease.Remove(control);
        }
    }

    // ── 手柄录入：事件驱动；既有帧泵只负责“按住到点”和“等待多击窗口结束” ──

    static string CaptureComboUnsafe(IReadOnlyList<string> orderedDown)
    {
        var primary = orderedDown[orderedDown.Count - 1];
        var mods = orderedDown.Take(orderedDown.Count - 1).ToArray();
        var b = ModPadBinding.Create(primary, mods, BindingGesture.Tap);
        if (b == null) return "";
        var encoded = b.Encode();
        return encoded.Substring(0, encoded.Length - ":Tap".Length);
    }

    static void ResetCapturePadProgressUnsafe()
    {
        _capPadTaps = 0; _capPadCombo = null; _capPadLastRelease = 0;
        _capPadInvalid = false; _capPadReleaseOrder.Clear();
    }

    static void CompleteGamepadCaptureUnsafe(ModPadBinding candidate)
    {
        if (!_byId.TryGetValue(_captureActionId ?? "", out var action)) { ResetCaptureTransientUnsafe(); return; }
        var conflict = FindConflictGamepadUnsafe(action, candidate);
        if (conflict != null)
        {
            _lastCaptureCode = BindingResultCode.Conflict;
            _lastCaptureMessage = $"{candidate.Describe()}，{conflict.Name}在用，请换一个组合";
            A11yLog.Info($"[绑定核心] 拒绝手柄录入：{_lastCaptureMessage}；旧绑定未覆盖，仍等新输入");
            Speak(_lastCaptureMessage);
            ResetCapturePadProgressUnsafe();
            return;
        }
        var result = SetGamepadBinding(action.Id, candidate);
        _lastCaptureCode = result.Code; _lastCaptureMessage = result.Message;
        Speak(result.Message);
        if (result.Ok) ResetCaptureTransientUnsafe();
        else ResetCapturePadProgressUnsafe();
    }

    static void OnCaptureGamepadButtonUnsafe(string control, bool down, long nowMs)
    {
        if (_captureDevice != BindingDevice.Gamepad) { Speak("正在录入键盘，请按键盘键；Esc或退格取消"); return; }
        if (HoldCaptureTargetUnsafe()) { OnHoldCaptureGamepadButtonUnsafe(control, down, nowMs); return; }
        if (_capturePhase == BindingCapturePhase.WaitingForRelease)
        {
            if (down) { if (!_capPadDownOrder.Contains(control)) _capPadDownOrder.Add(control); }
            else _capPadDownOrder.Remove(control);
            if (_capPadDownOrder.Count == 0)
            {
                _capturePhase = BindingCapturePhase.Recording;
                _capPadReady = true;
                _lastCaptureMessage = "请按手柄手势；Esc或退格取消";
            }
            return;
        }
        if (!_capPadReady) return;
        if (_capPadSuppressUntilRelease)
        {
            if (down) { if (!_capPadDownOrder.Contains(control)) _capPadDownOrder.Add(control); }
            else if (!_capPadDownOrder.Remove(control) && _capPadDownOrder.Count == 0) _capPadSuppressUntilRelease = false;
            else if (_capPadDownOrder.Count == 0) _capPadSuppressUntilRelease = false;
            return;
        }
        if (down)
        {
            if (_capPadDownOrder.Contains(control)) return;
            if (_capPadDownOrder.Count == 0)
            {
                _capPadFirstDownAt = nowMs;
                _capPadReleaseOrder.Clear();
            }
            _capPadDownOrder.Add(control);
            _capPadDownAt[control] = nowMs;
            if (_capPadDownOrder.Count > 3)
            {
                _capPadInvalid = true;
                _lastCaptureCode = BindingResultCode.InvalidBinding;
                _lastCaptureMessage = "最多一个主键加两个修饰键，请松开后重试";
                Speak(_lastCaptureMessage);
            }
            return;
        }
        if (!_capPadDownOrder.Contains(control)) return;
        // 首次松开前仍有完整的组合，补判恰好跨过长按阈值的输入。
        if (_capPadReleaseOrder.Count == 0 && nowMs - _capPadFirstDownAt >= 500)
        {
            CaptureGamepadHeartbeatUnsafe(nowMs);
            if (_captureDevice != BindingDevice.Gamepad) return;
            if (_capPadSuppressUntilRelease)
            {
                _capPadDownOrder.Remove(control);
                _capPadDownAt.Remove(control);
                if (_capPadDownOrder.Count == 0) _capPadSuppressUntilRelease = false;
                return;
            }
        }
        if (_capPadReleaseOrder.Count == 0) _capPadReleaseOrder.AddRange(_capPadDownOrder);
        _capPadDownOrder.Remove(control);
        _capPadDownAt.Remove(control);
        if (_capPadDownOrder.Count != 0) return;
        var ordered = _capPadReleaseOrder.ToArray();
        long heldMs = nowMs - _capPadFirstDownAt;
        if (_capPadInvalid) { ResetCapturePadProgressUnsafe(); _lastCaptureMessage = "请重新输入"; return; }
        if (ordered.Length > 3) { ResetCapturePadProgressUnsafe(); return; }
        string combo = CaptureComboUnsafe(ordered);
        if (combo.Length == 0) { ResetCapturePadProgressUnsafe(); return; }
        if (heldMs > 400)
        {
            ResetCapturePadProgressUnsafe();
            _lastCaptureCode = BindingResultCode.InvalidBinding;
            _lastCaptureMessage = "请短按，或按住全部按键半秒后松开";
            Speak(_lastCaptureMessage);
            return;
        }
        if (_capPadTaps > 0 && !string.Equals(_capPadCombo, combo, StringComparison.Ordinal)) ResetCapturePadProgressUnsafe();
        if (_capPadTaps == 0) _capPadCombo = combo;
        _capPadTaps++;
        _capPadLastRelease = nowMs;
        _capPadReleaseOrder.Clear();
        if (_capPadTaps >= 3)
        {
            var candidate = ModPadBinding.TryParse(_capPadCombo + ":Triple", out var parsed) ? parsed : null;
            if (candidate == null) { ResetCapturePadProgressUnsafe(); return; }
            CompleteGamepadCaptureUnsafe(candidate);
        }
        else
        {
            _lastCaptureCode = null;
            _lastCaptureMessage = _capPadTaps == 1 ? "已识别一次短按，继续等待" : "已识别两次短按，继续等待";
        }
    }

    static void CaptureGamepadHeartbeatUnsafe(long nowMs)
    {
        if (_captureDevice != BindingDevice.Gamepad) return;
        // 持续键不使用 500ms 到点或 400ms 多击窗口；等的是整个组合松开，不是旧长按一次性手势。
        if (HoldCaptureTargetUnsafe()) return;
        if (_capturePhase == BindingCapturePhase.Recording && _capPadReady && !_capPadSuppressUntilRelease)
        {
            if (_capPadDownOrder.Count > 0 && _capPadReleaseOrder.Count == 0 && !_capPadInvalid && nowMs - _capPadFirstDownAt >= 500)
            {
                var ordered = _capPadDownOrder.ToArray();
                if (ordered.Length <= 3)
                {
                    string combo = CaptureComboUnsafe(ordered);
                    if (combo.Length > 0 && ModPadBinding.TryParse(combo + ":Hold", out var candidate))
                    {
                        _capPadSuppressUntilRelease = true;
                        CompleteGamepadCaptureUnsafe(candidate!);
                        return;
                    }
                }
            }
            if (_capPadDownOrder.Count == 0 && _capPadTaps > 0
                && nowMs - _capPadLastRelease >= PadCaptureWindowMs)
            {
                string gesture = _capPadTaps == 1 ? "Tap" : "Double";
                if (ModPadBinding.TryParse(_capPadCombo + ":" + gesture, out var candidate))
                    CompleteGamepadCaptureUnsafe(candidate!);
                else ResetCapturePadProgressUnsafe();
            }
        }
    }
}
