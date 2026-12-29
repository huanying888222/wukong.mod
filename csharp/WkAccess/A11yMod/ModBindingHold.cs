using System;
using System.Collections.Generic;
using System.Linq;
using WkAccess.A11y;

namespace WkAccess.A11yMod;

/// <summary>第 3 组的目录增量及录入候选/显示辅助。不改旧枚举数值和旧存储字段。</summary>
internal static class BindingHoldRules
{
    internal static readonly string[] ModifierKeyNames =
    {
        "LeftShift", "RightShift", "LeftControl", "RightControl", "LeftAlt", "RightAlt",
    };

    internal static bool IsKeyboardModifierKey(string keyName)
        => Array.IndexOf(ModifierKeyNames, keyName) >= 0;

    internal static IReadOnlyList<ModAction> BuildContinuousActions()
    {
        var list = new List<ModAction>(8);
        void Add(string id, string name, string? defaultKey, string source)
        {
            list.Add(new ModAction
            {
                Id = id, Name = name, Group = "持续动作",
                SupportsKeyboard = true, SupportsGamepad = true,
                // 旧 J/K、方向键都不看修饰状态；Any 原样保留“按着 Shift 仍可用”的宽容手感。
                DefaultKeyboard = defaultKey == null ? null : new ModKeyChord(defaultKey, BindingModifier.Any, BindingModifier.Any, BindingModifier.Any),
                DefaultGamepadA = null, DefaultGamepadB = null,
                KeyboardScopes = BindingContext.World, GamepadScopes = BindingContext.World,
                CoreNativeKeyboard = true, CoreNativeGamepad = true,
                Source = source,
                Timing = "按下沿立即开始，松开/取消即停；同设备重复不重发，两设备同按按动作引用计数",
                Migration = defaultKey == null ? "键盘和手柄默认未绑定" : "键盘默认沿用旧键，手柄默认未绑定",
            });
        }
        Add(BindingHold.CameraLeft, "手动左转", "Left", "CameraTurnKeys 手动转向（沿用既有30ms游戏帧泵）");
        Add(BindingHold.CameraRight, "手动右转", "Right", "CameraTurnKeys 手动转向（沿用既有30ms游戏帧泵）");
        Add(BindingHold.CameraUp, "手动上转", "Up", "CameraTurnKeys 手动转向（沿用既有30ms游戏帧泵）");
        Add(BindingHold.CameraDown, "手动下转", "Down", "CameraTurnKeys 手动转向（沿用既有30ms游戏帧泵）");
        Add(BindingHold.MouseLeft, "模拟按住鼠标左键", "J", "MouseHoldKeys 持续输出");
        Add(BindingHold.MouseRight, "模拟按住鼠标右键", "K", "MouseHoldKeys 持续输出");
        Add(BindingHold.LeftShift, "模拟左 Shift", null, "RightSideKeys 持续输出（绑定后生效）");
        Add(BindingHold.LeftCtrl, "模拟左 Ctrl", null, "RightSideKeys 持续输出（绑定后生效）");
        return list;
    }

    /// <summary>独立键盘候选：只认 KnownKeys（已加入六颗修饰键）和具体三态，不写盘、不启动作。</summary>
    internal static bool TryBuildKeyboardCandidate(string actionId, string keyName, bool shift, bool ctrl, bool alt,
        out ModKeyChord? chord, out string why)
    {
        chord = null; why = "";
        if (!BindingHold.IsContinuous(actionId)) { why = "不是持续动作"; return false; }
        if (string.IsNullOrEmpty(keyName) || !ModBindingCore.HoldKnownKey(keyName)) { why = "这个键暂不支持"; return false; }
        chord = new ModKeyChord(keyName,
            shift ? BindingModifier.Yes : BindingModifier.No,
            ctrl ? BindingModifier.Yes : BindingModifier.No,
            alt ? BindingModifier.Yes : BindingModifier.No);
        return true;
    }

    /// <summary>从原始修饰位构造候选；单独按下的修饰键本身也计入对应修饰位。</summary>
    internal static ModKeyChord? KeyboardChordFromBits(string keyName, int bits)
    {
        if (string.IsNullOrEmpty(keyName) || !ModBindingCore.HoldKnownKey(keyName)) return null;
        return new ModKeyChord(keyName,
            (bits & 1) != 0 ? BindingModifier.Yes : BindingModifier.No,
            (bits & 2) != 0 ? BindingModifier.Yes : BindingModifier.No,
            (bits & 4) != 0 ? BindingModifier.Yes : BindingModifier.No);
    }

    /// <summary>手柄候选取按下顺序的最后一颗为主键，其余为修饰；持续枚举值 4 放在旧 0..3 之后。</summary>
    internal static bool TryBuildGamepadCandidate(IReadOnlyList<string> orderedDown, out ModPadBinding? binding)
    {
        binding = null;
        if (orderedDown == null || orderedDown.Count == 0 || orderedDown.Count > 3) return false;
        string primary = orderedDown[orderedDown.Count - 1];
        var mods = new string[orderedDown.Count - 1];
        for (int i = 0; i < mods.Length; i++) mods[i] = orderedDown[i];
        binding = ModPadBinding.Create(primary, mods, ContinuousGesture);
        return binding != null;
    }

    internal static string DescribeCandidate(ModKeyChord? chord) => ModBindingCore.DescribeKeyboard(chord) ?? "未绑定";
    internal static string DescribeCandidate(ModPadBinding? binding) => binding?.Describe() ?? "未绑定";

    /// <summary>旧模型值 0..3 不动；补齐模型增量时新值为 4。主副本未接公共模型时只按旧值编译，不冒充已接线。</summary>
    internal static BindingGesture ContinuousGesture
        => Enum.IsDefined(typeof(BindingGesture), 4) ? (BindingGesture)4 : BindingGesture.Hold;

    internal static bool IsModifierName(string name)
        => ModBindingCore.HoldModifierKeyName(name);

    /// <summary>仅用于显示：单独右修饰主键应跳过同类别前缀，避免“Shift+右Shift键”。</summary>
    internal static bool ModifierOwnsPrefix(string keyName, int bit)
        => (bit == 1 && (keyName == "LeftShift" || keyName == "RightShift"))
           || (bit == 2 && (keyName == "LeftControl" || keyName == "RightControl"))
           || (bit == 4 && (keyName == "LeftAlt" || keyName == "RightAlt"));
}

internal static partial class ModBindingCore
{
    // 持续键的录入辅助状态。只由既有 OnKeyboardKey / OnCaptureGamepadButtonUnsafe 的同一线程流程使用。
    static readonly List<string> _holdCapModifierOrder = new();
    static bool _holdCaptureMainAttempted;

    static void HoldResetCaptureUnsafe()
    {
        _holdCapModifierOrder.Clear();
        _holdCaptureMainAttempted = false;
    }

    internal static bool HoldKnownKey(string keyName) => KnownKeys.Contains(keyName);
    internal static bool HoldModifierKeyName(string keyName) => IsKeyboardModifier(keyName);

    /// <summary>
    /// 目录增量在真实入口 Start 之后登记。旧核心回归若不启动 BindingInput 仍看到旧目录；
    /// 正式接线由 BindingInput.Start 调用这里，随后 GetViews/录入/保存全部按新目录工作。
    /// 只加新 ID，不覆盖或重排旧动作；重复 Start 幂等。
    /// </summary>
    internal static void RegisterHoldActions()
    {
        lock (Gate)
        {
            bool added = false;
            foreach (var action in BindingHoldRules.BuildContinuousActions())
            {
                if (_byId.ContainsKey(action.Id)) continue;
                _actions.Add(action); _byId.Add(action.Id, action); added = true;
            }
            foreach (var name in BindingHoldRules.ModifierKeyNames) KnownKeys.Add(name);
            if (added && _loaded) ReloadUnsafe();
            A11yLog.Info($"[持续键] 目录登记完成：持续动作 {_actions.Count(a => BindingHold.IsContinuous(a.Id))} 条");
        }
    }

    static bool HoldKeyboardCaptureActiveUnsafe()
        => _captureDevice == BindingDevice.Keyboard && !string.IsNullOrEmpty(_captureActionId)
           && BindingHold.IsContinuous(_captureActionId!);

    static bool HoldCaptureTargetUnsafe()
        => _captureDevice.HasValue && !string.IsNullOrEmpty(_captureActionId) && BindingHold.IsContinuous(_captureActionId!);

    static bool FinishHoldKeyboardCandidateUnsafe(string keyName, ModKeyChord? chord)
    {
        if (chord == null)
        {
            SetCaptureFailureUnsafe(BindingResultCode.InvalidBinding, "这个键暂不支持，请再按一个键");
            Speak(_lastCaptureMessage);
            return true;
        }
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

    static bool OnHoldKeyboardDownUnsafe(string keyName, bool shift, bool ctrl, bool alt)
    {
        if (IsKeyboardModifier(keyName))
        {
            if (_holdCapModifierOrder.Count == 0) _holdCaptureMainAttempted = false;
            if (!_holdCapModifierOrder.Contains(keyName)) _holdCapModifierOrder.Add(keyName);
            _lastCaptureCode = null;
            _lastCaptureMessage = "松开可单独绑定此修饰键；或继续按主键组成组合；Esc或退格取消";
            return true;
        }
        _holdCaptureMainAttempted = true;
        int bits = _captureModifierBits | (shift ? 1 : 0) | (ctrl ? 2 : 0) | (alt ? 4 : 0);
        return FinishHoldKeyboardCandidateUnsafe(keyName, BindingHoldRules.KeyboardChordFromBits(keyName, bits));
    }

    static bool OnHoldKeyboardModifierUpUnsafe(string keyName)
    {
        int bitsBefore = _captureModifierBits;
        bool wasCandidate = _holdCapModifierOrder.Remove(keyName);
        _keyDown.Remove(keyName);
        _captureModifierBits = HeldModifierBitsUnsafe();
        if (!wasCandidate || _holdCaptureMainAttempted || _holdCapModifierOrder.Count != 0) return true;
        // 只有修饰键、且全部松开仍没按主键：把最后松开的这颗修饰键本身作为主键，位按松开前包含它。
        return FinishHoldKeyboardCandidateUnsafe(keyName, BindingHoldRules.KeyboardChordFromBits(keyName, bitsBefore));
    }

    static void OnHoldCaptureGamepadButtonUnsafe(string control, bool down, long nowMs)
    {
        if (_capturePhase == BindingCapturePhase.WaitingForRelease)
        {
            if (down) { if (!_capPadDownOrder.Contains(control)) _capPadDownOrder.Add(control); }
            else _capPadDownOrder.Remove(control);
            if (_capPadDownOrder.Count == 0)
            {
                _capturePhase = BindingCapturePhase.Recording;
                _capPadReady = true;
                _lastCaptureMessage = "请按下并松开要绑定的手柄组合；Esc或退格取消";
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
            if (_capPadDownOrder.Count == 0) { _capPadFirstDownAt = nowMs; _capPadReleaseOrder.Clear(); }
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
        if (_capPadReleaseOrder.Count == 0) _capPadReleaseOrder.AddRange(_capPadDownOrder);
        _capPadDownOrder.Remove(control);
        _capPadDownAt.Remove(control);
        if (_capPadDownOrder.Count != 0) return;
        var ordered = _capPadReleaseOrder.ToArray();
        if (_capPadInvalid) { ResetCapturePadProgressUnsafe(); _lastCaptureMessage = "请重新输入"; return; }
        if (!BindingHoldRules.TryBuildGamepadCandidate(ordered, out var candidate))
        {
            ResetCapturePadProgressUnsafe(); _lastCaptureMessage = "请重新输入"; return;
        }
        // 持续键不等 400ms/500ms 手势窗口：整个组合松开就记一条 Continuous，按住多久都不变成长按一次性。
        ResetCapturePadProgressUnsafe();
        CompleteGamepadCaptureUnsafe(candidate!);
    }

    /// <summary>
    /// 手柄按下命中检查（在 OnGamepadButton 更新按下账之前调用）。持续绑定只要求其修饰都在当前按住账里；
    /// 其它同时按着的独立方向/按钮不算修饰，所以多方向可以同时各自成立。候选冲突保证同一主键只有一项。
    /// </summary>
    internal static bool TryMatchContinuousGamepadUnsafe(string control, BindingContext context,
        out string id, out string[] participants)
    {
        id = ""; participants = Array.Empty<string>();
        lock (Gate)
        {
            if (!_started || _captureDevice.HasValue) return false;
            foreach (var a in _actions)
            {
                if (!BindingHold.IsContinuous(a.Id) || !IsOwnedUnsafe(a.Id, BindingDevice.Gamepad)) continue;
                if ((a.GamepadScopes & context) == BindingContext.None) continue;
                var b = EffectiveGamepadUnsafe(a);
                if (b == null || b.Gesture != BindingHoldRules.ContinuousGesture
                    || !string.Equals(b.Control, control, StringComparison.Ordinal)) continue;
                bool ready = true;
                foreach (var m in b.Modifiers) if (!_padHeldOrder.Contains(m)) { ready = false; break; }
                if (!ready) continue;
                id = a.Id;
                var list = new List<string> { control };
                foreach (var m in b.Modifiers) if (!list.Contains(m)) list.Add(m);
                participants = list.ToArray();
                return true;
            }
            return false;
        }
    }

    /// <summary>
    /// 第 4 组在真实手柄按下的同一处调用：先在锁外开始持续归属，再由原手势入口记账。
    /// 返回 true 表示这个主控件已被持续绑定占用（即使闸门拒绝开始），调用端不得再让它落给旧分发。
    /// </summary>
    internal static bool DispatchGamepadHold(string control, BindingContext context)
    {
        if (!TryMatchContinuousGamepadUnsafe(control, context, out var id, out var participants)) return false;
        bool began = BindingHold.Press(id, true, control, participants);
        A11yLog.Info($"[绑定核心] 持续手柄下发 {control} → {id}（{(began ? "已认领" : "闸门未开始；仍占用主控件")}）");
        return true;
    }

    internal static void NotifyKeyboardStale()
    {
        BindingHold.Cancel(false);
        lock (Gate)
        {
            _keyDown.Clear();
            _captureModifierBits = 0;
        }
        A11yLog.Info("[持续键] 键盘事件陈旧，已撤键盘按住账与录入半截修饰");
    }
}
