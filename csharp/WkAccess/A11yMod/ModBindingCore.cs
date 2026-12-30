using System;
using System.Collections.Generic;
using System.Linq;
using WkAccess.A11y;
using WkAccess.BM.Navigation;

namespace WkAccess.A11yMod;

internal enum BindingCapturePhase
{
    Idle = 0,
    WaitingForRelease = 1,
    Recording = 2,
}

internal sealed class BindingCaptureInfo
{
    internal bool Active { get; set; }
    internal BindingCapturePhase Phase { get; set; }
    internal string? ActionId { get; set; }
    internal string? Name { get; set; }
    internal BindingDevice? Device { get; set; }
    internal BindingResultCode? LastCode { get; set; }
    internal string Message { get; set; } = "";
    internal int Taps { get; set; }
}

/// <summary>
/// 第 28、29、32 项的共同底层。正式入口按交接约定为
/// <see cref="GetLabel"/> 与 <see cref="SetHandler"/>；编辑界面使用本类同组的查询、录入、
/// 提交和恢复方法。主副本公共输入原件不指向这里，只有完整接线镜像从既有事件入口调用。
///
/// <para>不是轮询器：没有线程、计时器或后台任务。游戏手柄长按只由既有帧泵在真正有键按住时
/// 调 <c>OnGamepadHeartbeat</c>；键盘与手柄都只消费传进来的按下/松开沿。</para>
/// </summary>
internal static partial class ModBindingCore
{
    static readonly List<ModAction> _actions = new(ModBindingCatalog.Build());
    static readonly Dictionary<string, ModAction> _byId = _actions.ToDictionary(a => a.Id, StringComparer.Ordinal);
    static readonly object Gate = new();

    static IBindingStore _store = new WkConfigBindingStore();
    static readonly Dictionary<string, BindingValueState> _kbState = new(StringComparer.Ordinal);
    static readonly Dictionary<string, BindingValueState> _padState = new(StringComparer.Ordinal);
    static readonly Dictionary<string, ModKeyChord> _kbExplicit = new(StringComparer.Ordinal);
    static readonly HashSet<string> _occupiedDefaults = new(StringComparer.Ordinal);
    static readonly Dictionary<string, ModPadBinding> _padExplicit = new(StringComparer.Ordinal);
    static readonly Dictionary<string, string> _kbDiagnostic = new(StringComparer.Ordinal);
    static readonly Dictionary<string, string> _padDiagnostic = new(StringComparer.Ordinal);
    static readonly HashSet<string> _claimedKeyboard = new(StringComparer.Ordinal);
    static readonly HashSet<string> _claimedGamepad = new(StringComparer.Ordinal);
    static readonly Dictionary<string, Func<bool, bool>> _handlers = new(StringComparer.Ordinal);

    static bool _loaded;
    static bool _started;
    static Func<bool> _gamepadTypeA = () => GamepadScheme.IsTypeA;

    // 输入与录入的运行账；不含任何持久化值。
    static BindingDevice? _captureDevice;
    static string? _captureActionId;
    static BindingCapturePhase _capturePhase;
    static BindingResultCode? _lastCaptureCode;
    static string _lastCaptureMessage = "";
    static readonly HashSet<string> _keyDown = new(StringComparer.OrdinalIgnoreCase);
    static int _captureModifierBits;
    static readonly List<string> _padHeldOrder = new();
    static readonly Dictionary<string, long> _padDownAt = new(StringComparer.Ordinal);
    static readonly Dictionary<string, long> _padLastRelease = new(StringComparer.Ordinal);
    static readonly Dictionary<string, long> _padPrevRelease = new(StringComparer.Ordinal);
    static readonly HashSet<string> _padHoldFired = new(StringComparer.Ordinal);
    static readonly HashSet<string> _padHoldConsumed = new(StringComparer.Ordinal);
    static readonly HashSet<string> _padExternalLong = new(StringComparer.Ordinal);

    // 手柄录入的自动手势识别：先松开，再以 400ms 窗口区分一次/两次/三次；到点由既有帧泵推进。
    static bool _capPadReady;
    static readonly List<string> _capPadDownOrder = new();
    static readonly Dictionary<string, long> _capPadDownAt = new(StringComparer.Ordinal);
    static int _capPadTaps;
    static string? _capPadCombo;
    static long _capPadLastRelease;
    const int PadCaptureWindowMs = 400;

    static readonly HashSet<string> KnownKeys = new(StringComparer.Ordinal)
    {
        "A","B","C","D","E","F","G","H","I","J","K","L","M","N","O","P","Q","R","S","T","U","V","W","X","Y","Z",
        "Zero","One","Two","Three","Four","Five","Six","Seven","Eight","Nine",
        "F1","F2","F3","F4","F5","F6","F7","F8","F9","F10","F11","F12",
        "Enter","Escape","Tab","BackSpace","SpaceBar","Up","Down","Left","Right","PageUp","PageDown","Home","End","Insert","Delete",
        "Backslash","Comma","Period","Slash","Semicolon","Apostrophe","LeftBracket","RightBracket","Equals",
        "NumPadZero","NumPadOne","NumPadTwo","NumPadThree","NumPadFour","NumPadFive","NumPadSix","NumPadSeven","NumPadEight","NumPadNine",
    };

    internal static IReadOnlyList<ModAction> Actions => _actions;
    internal static bool IsStarted { get { lock (Gate) return _started; } }
    internal static bool IsCapturing { get { lock (Gate) return _captureDevice.HasValue; } }

    /// <summary>组合根（主副本休眠；接线镜像 ModMain）在 WkConfig 已读后调用。重复调用不清 Handler。</summary>
    internal static void Start()
    {
        lock (Gate)
        {
            ResetTransientUnsafe();
            if (_started && _loaded) return;
            ReloadUnsafe();
            _started = true;
            A11yLog.Info($"[绑定核心] 已加载：动作 {_actions.Count}，键盘有效 {CountEffectiveUnsafe(false)}，手柄有效 {CountEffectiveUnsafe(true)}");
        }
    }

    /// <summary>卸载：取消录入、丢弃半截手势与按住账、解绑回调；下次 Init 必须重新登记。</summary>
    internal static void Stop()
    {
        if (BindingPad.IsInstalled) BindingPad.Stop();
        lock (Gate)
        {
            _started = false;
            ResetTransientUnsafe();
            _handlers.Clear();
            _claimedKeyboard.Clear();
            _claimedGamepad.Clear();
        }
    }

    /// <summary>只用于组合根注入/专项替身；正式默认是 WkConfig 文件事务。</summary>
    internal static void ConfigureStore(IBindingStore store)
    {
        if (BindingPad.IsInstalled) BindingPad.Reset();
        lock (Gate)
        {
            ResetTransientUnsafe();
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _loaded = false; _started = false;
            _kbState.Clear(); _padState.Clear(); _kbExplicit.Clear(); _padExplicit.Clear();
            _kbDiagnostic.Clear(); _padDiagnostic.Clear();
            _handlers.Clear(); _claimedKeyboard.Clear(); _claimedGamepad.Clear();
        }
    }

    /// <summary>仅供测试/组合根替换当前游戏手柄输入类型判断；生产默认实时读 GamepadScheme.IsTypeA。</summary>
    internal static void SetGamepadTypeAProvider(Func<bool> provider)
    {
        lock (Gate) _gamepadTypeA = provider ?? (() => GamepadScheme.IsTypeA);
    }

    internal static void Reload()
    {
        lock (Gate) { ReloadUnsafe(); }
    }

    static bool IsTypeAUnsafe()
    {
        try { return _gamepadTypeA(); } catch { return false; }   // 两路读不到时旧口径为类型二
    }

    static void ReloadUnsafe()
    {
        _kbState.Clear(); _padState.Clear(); _kbExplicit.Clear(); _padExplicit.Clear();
        _kbDiagnostic.Clear(); _padDiagnostic.Clear();
        int changedKb = 0, changedPad = 0;
        foreach (var a in _actions)
        {
            if (a.SupportsKeyboard)
            {
                string prefix = "key." + a.Id;
                BindingValueState state = BindingValueState.Unset;
                if (_store.Has(prefix))
                {
                    if (!_store.TryGetString(prefix, out var raw))
                    {
                        state = BindingValueState.Corrupt; _kbDiagnostic[a.Id] = "存储值不是字符串";
                    }
                    else if (raw.Length == 0) state = BindingValueState.Cleared;
                    else if (!KnownKeys.Contains(raw))
                    {
                        state = BindingValueState.Corrupt; _kbDiagnostic[a.Id] = "键名不可识别：" + raw;
                        A11yLog.Warning($"[绑定核心] {a.Id} 的键名不可识别，保留文件原值并暂按默认");
                    }
                    else
                    {
                        var def = a.DefaultKeyboard;
                        BindingModifier shift = BindingModifier.No, ctrl = BindingModifier.No, alt = BindingModifier.No;
                        bool ok = TryReadModifier(prefix + ".shift", def?.Shift ?? BindingModifier.No, out shift, out var why);
                        if (ok) ok = TryReadModifier(prefix + ".ctrl", def?.Ctrl ?? BindingModifier.No, out ctrl, out why);
                        if (ok) ok = TryReadModifier(prefix + ".alt", def?.Alt ?? BindingModifier.No, out alt, out why);
                        if (!ok) { state = BindingValueState.Corrupt; _kbDiagnostic[a.Id] = why; }
                        else { state = BindingValueState.Explicit; _kbExplicit[a.Id] = new ModKeyChord(raw, shift, ctrl, alt); }
                    }
                }
                _kbState[a.Id] = state;
                if (state == BindingValueState.Explicit) changedKb++;
            }
            if (a.SupportsGamepad)
            {
                string prefix = "pad." + a.Id;
                BindingValueState state = BindingValueState.Unset;
                if (_store.Has(prefix))
                {
                    if (!_store.TryGetString(prefix, out var raw))
                    {
                        state = BindingValueState.Corrupt; _padDiagnostic[a.Id] = "存储值不是字符串";
                    }
                    else if (raw.Length == 0) state = BindingValueState.Cleared;
                    else if (!ModPadBinding.TryParse(raw, out var parsed)
                             || BindingHold.IsContinuous(a.Id) != (parsed!.Gesture == BindingGesture.Continuous))
                    {
                        state = BindingValueState.Corrupt; _padDiagnostic[a.Id] = "手柄绑定不可识别：" + raw;
                        A11yLog.Warning($"[绑定核心] {a.Id} 的手柄绑定不可识别，保留文件原值并视为未绑定");
                    }
                    else { state = BindingValueState.Explicit; _padExplicit[a.Id] = parsed!; }
                }
                _padState[a.Id] = state;
                if (state == BindingValueState.Explicit) changedPad++;
            }
        }
        RefreshOccupiedDefaultsUnsafe();
        _loaded = true;
        A11yLog.Info($"[绑定核心] WkConfig 读取完成：键盘显式改键 {changedKb} 条，手柄显式改键 {changedPad} 条；损坏项不改盘");
    }

    static bool TryReadModifier(string key, BindingModifier fallback, out BindingModifier value, out string why)
    {
        value = fallback; why = "";
        if (!_store.Has(key)) return true;
        if (!_store.TryGetBool(key, out var held)) { why = "修饰键标记不是布尔值：" + key.Substring(key.LastIndexOf('.') + 1); return false; }
        value = held ? BindingModifier.Yes : BindingModifier.No;
        return true;
    }

    static void EnsureLoadedUnsafe()
    {
        if (!_loaded) ReloadUnsafe();
    }

    static int CountEffectiveUnsafe(bool gamepad)
    {
        int n = 0;
        foreach (var a in _actions)
            if (a.Supports(gamepad ? BindingDevice.Gamepad : BindingDevice.Keyboard)
                && EffectiveUnsafe(a, gamepad ? BindingDevice.Gamepad : BindingDevice.Keyboard) != null) n++;
        return n;
    }

    static bool IsOwnedUnsafe(string id, BindingDevice device)
    {
        if (!_byId.TryGetValue(id, out var a) || !a.Supports(device)) return false;
        if (device == BindingDevice.Keyboard) return a.CoreNativeKeyboard || _claimedKeyboard.Contains(id);
        return a.CoreNativeGamepad || _claimedGamepad.Contains(id);
    }

    /// <summary>
    /// 组合根把旧入口的某设备某动作正式交给核心分发时登记。新六个动作天然由核心负责，
    /// 其它旧动作在未登记前仍由原 F3/原输入分发拥有，避免两套逻辑同时改同一项。
    /// </summary>
    internal static bool ClaimForDispatch(string actionId, BindingDevice device)
    {
        lock (Gate)
        {
            if (!_byId.TryGetValue(actionId, out var a) || !a.Supports(device)) return false;
            (device == BindingDevice.Keyboard ? _claimedKeyboard : _claimedGamepad).Add(actionId);
            return true;
        }
    }

    internal static bool IsClaimedForDispatch(string actionId, BindingDevice device)
    {
        lock (Gate) return IsOwnedUnsafe(actionId, device);
    }

    internal static void SetHandler(string actionId, Func<bool, bool>? handler)
    {
        lock (Gate)
        {
            if (!_byId.ContainsKey(actionId)) return;
            if (handler == null) _handlers.Remove(actionId);
            else _handlers[actionId] = handler;
        }
    }

    // An older profile could already have assigned a newly introduced default.
    // Keep its explicit owner. Re-evaluate only when bindings change, never per key event.
    static void RefreshOccupiedDefaultsUnsafe()
    {
        _occupiedDefaults.Clear();
        if (_kbExplicit.Count == 0) return;
        foreach (var action in _actions)
        {
            if (action.DefaultKeyboard is not { } chord || _kbExplicit.ContainsKey(action.Id)) continue;
            foreach (var other in _kbExplicit)
            {
                if (!chord.Overlaps(other.Value) || !BindingScene.Overlaps(action.Id, other.Key, false)) continue;
                _occupiedDefaults.Add(action.Id);
                break;
            }
        }
    }

    static ModKeyChord? EffectiveKeyboardUnsafe(ModAction a)
    {
        if (!a.SupportsKeyboard) return null;
        _kbState.TryGetValue(a.Id, out var state);
        if (state == BindingValueState.Explicit) return _kbExplicit.TryGetValue(a.Id, out var c) ? c : null;
        if (state == BindingValueState.Unset || state == BindingValueState.Corrupt)
            return _occupiedDefaults.Contains(a.Id) ? null : a.DefaultKeyboard;
        return null;   // 明确清空
    }

    static ModPadBinding? EffectiveGamepadUnsafe(ModAction a, bool? typeAOverride = null)
    {
        if (!a.SupportsGamepad) return null;
        _padState.TryGetValue(a.Id, out var state);
        if (state == BindingValueState.Explicit) return _padExplicit.TryGetValue(a.Id, out var b) ? b : null;
        if (state == BindingValueState.Unset) return a.DefaultGamepad(typeAOverride ?? IsTypeAUnsafe());
        return null;   // 明确清空或损坏：不猜手势，绝不把损坏当成默认
    }

    static object? EffectiveUnsafe(ModAction a, BindingDevice device)
        => device == BindingDevice.Keyboard ? EffectiveKeyboardUnsafe(a) : EffectiveGamepadUnsafe(a);

    internal static string? GetLabel(string actionId, bool gamepad)
    {
        lock (Gate)
        {
            EnsureLoadedUnsafe();
            if (string.IsNullOrEmpty(actionId) || !_byId.TryGetValue(actionId, out var a)) return null;
            if (gamepad)
            {
                var pad = EffectiveGamepadUnsafe(a);
                return pad == null ? null : pad.Describe();
            }
            var chord = EffectiveKeyboardUnsafe(a);
            return chord == null ? null : DescribeChord(chord);
        }
    }

    internal static string? DescribeKeyboard(ModKeyChord? chord) => chord == null ? null : DescribeChord(chord);

    static string DescribeChord(ModKeyChord chord)
    {
        string s = "";
        // 主键自己就是右 Shift/右 Ctrl 等修饰键时，不再重复写同类别前缀。
        if (chord.Shift == BindingModifier.Yes && !BindingHoldRules.ModifierOwnsPrefix(chord.Key, 1)) s += "Shift+";
        if (chord.Ctrl == BindingModifier.Yes && !BindingHoldRules.ModifierOwnsPrefix(chord.Key, 2)) s += "Ctrl+";
        if (chord.Alt == BindingModifier.Yes && !BindingHoldRules.ModifierOwnsPrefix(chord.Key, 4)) s += "Alt+";
        return s + KeyLabel(chord.Key);
    }

    internal static string KeyLabel(string name)
    {
        if (name.Length == 1 && char.IsLetter(name[0])) return name + "键";
        if (name.Length == 2 && name[0] == 'F' && char.IsDigit(name[1])) return name + "键";
        switch (name)
        {
            case "Backslash": return "反斜杠键";
            case "RightBracket": return "右中括号键";
            case "Semicolon": return "分号键";
            case "Comma": return "逗号键";
            case "Period": return "句号键";
            case "Slash": return "正斜杠键";
            case "BackSpace": return "退格键";
            case "Enter": return "回车键";
            case "Escape": return "Esc键";
            case "SpaceBar": return "空格键";
            case "Tab": return "Tab键";
            case "PageUp": return "PageUp键";
            case "PageDown": return "PageDown键";
            case "Up": return "方向上键";
            case "Down": return "方向下键";
            case "Left": return "方向左键";
            case "Right": return "方向右键";
            case "LeftBracket": return "左中括号键";
            case "Apostrophe": return "单引号键";
            case "Equals": return "等号键";
            case "Insert": return "Insert键";
            case "Delete": return "Delete键";
            case "Home": return "Home键";
            case "End": return "End键";
            case "LeftShift": return "左Shift键";
            case "RightShift": return "右Shift键";
            case "LeftControl": return "左Ctrl键";
            case "RightControl": return "右Ctrl键";
            case "LeftAlt": return "左Alt键";
            case "RightAlt": return "右Alt键";
            default: return name + "键";
        }
    }

    internal static BindingView? GetView(string actionId, BindingDevice device)
    {
        lock (Gate)
        {
            EnsureLoadedUnsafe();
            if (!_byId.TryGetValue(actionId, out var a) || !a.Supports(device)) return null;
            return ViewUnsafe(a, device);
        }
    }

    internal static IReadOnlyList<BindingView> GetViews(BindingDevice device)
    {
        lock (Gate)
        {
            EnsureLoadedUnsafe();
            var list = new List<BindingView>();
            foreach (var a in _actions) if (a.Supports(device)) list.Add(ViewUnsafe(a, device));
            return list;
        }
    }

    static BindingView ViewUnsafe(ModAction a, BindingDevice device)
    {
        bool keyboard = device == BindingDevice.Keyboard;
        BindingValueState state;
        string? raw = null, diag = null, label = null;
        if (keyboard)
        {
            _kbState.TryGetValue(a.Id, out state);
            var chord = EffectiveKeyboardUnsafe(a);
            label = chord == null ? null : DescribeChord(chord);
            _kbDiagnostic.TryGetValue(a.Id, out diag);
            if (_store.Has("key." + a.Id))
            {
                if (_store.TryGetString("key." + a.Id, out var text)) raw = text;
                else raw = "<非字符串>";
            }
        }
        else
        {
            _padState.TryGetValue(a.Id, out state);
            var pad = EffectiveGamepadUnsafe(a);
            label = pad?.Describe();
            _padDiagnostic.TryGetValue(a.Id, out diag);
            if (_store.Has("pad." + a.Id))
            {
                if (_store.TryGetString("pad." + a.Id, out var text)) raw = text;
                else raw = "<非字符串>";
            }
        }
        return new BindingView
        {
            ActionId = a.Id, Name = a.Name, Device = device, State = state, Label = label,
            StoredRaw = raw, Diagnostic = diag, Editable = IsOwnedUnsafe(a.Id, device),
            Keys = keyboard ? new[] { "key." + a.Id, "key." + a.Id + ".shift", "key." + a.Id + ".ctrl", "key." + a.Id + ".alt" }
                            : new[] { "pad." + a.Id },
        };
    }

    internal static BindingCaptureInfo CaptureInfo
    {
        get
        {
            lock (Gate)
            {
                return new BindingCaptureInfo
                {
                    Active = _captureDevice.HasValue, Phase = _captureDevice.HasValue ? _capturePhase : BindingCapturePhase.Idle,
                    ActionId = _captureActionId, Name = _captureActionId != null && _byId.TryGetValue(_captureActionId, out var a) ? a.Name : null,
                    Device = _captureDevice, LastCode = _lastCaptureCode, Message = _lastCaptureMessage,
                    Taps = _captureDevice == BindingDevice.Gamepad ? _capPadTaps : 0,
                };
            }
        }
    }

    static ModAction? FindConflictKeyboardUnsafe(ModAction target, ModKeyChord candidate)
    {
        var reserved = BindingScene.ReservedConflict(target, candidate);
        if (reserved != null) return reserved;
        foreach (var other in _actions)
        {
            if (other.Id == target.Id || !other.SupportsKeyboard) continue;
            if (!BindingScene.Overlaps(target.Id, other.Id, false)) continue;
            var bound = EffectiveKeyboardUnsafe(other);
            if (bound != null && bound.Overlaps(candidate)) return other;
        }
        return null;
    }


    static ModAction? FindConflictGamepadUnsafe(ModAction target, ModPadBinding candidate)
    {
        foreach (var other in _actions)
        {
            if (other.Id == target.Id || !other.SupportsGamepad) continue;
            if (!BindingScene.Overlaps(target.Id, other.Id, true)) continue;
            var bound = EffectiveGamepadUnsafe(other);
            if (bound != null && GamepadBindingsOverlap(candidate, bound)) return other;
            // 切换手柄类型后，原本空闲的 X 或 RB 可能变成状态键。
            if (other.DefaultGamepadA != null && _padState.TryGetValue(other.Id, out var state)
                && state == BindingValueState.Unset
                && other.DefaultGamepad(!IsTypeAUnsafe()) is ModPadBinding alternate
                && GamepadBindingsOverlap(candidate, alternate))
                return other;
        }
        return null;
    }

    // 普通手势仍按“同主键+同修饰+同手势”判重；持续键占据整个主控件的按下到松开，
    // 因此和同主键的任何普通手势（以及另一持续键）不可共存，不能先启动再让释放沿误触别的动作。
    static bool GamepadBindingsOverlap(ModPadBinding first, ModPadBinding second)
        => first.Equals(second)
           || ((first.Gesture == BindingGesture.Continuous || second.Gesture == BindingGesture.Continuous)
               && string.Equals(first.Control, second.Control, StringComparison.Ordinal));

    internal static BindingResult SetKeyboardBinding(string actionId, ModKeyChord chord)
    {
        BindingResult result;
        lock (Gate)
        {
            EnsureLoadedUnsafe();
            if (!_byId.TryGetValue(actionId, out var a)) return BindingResult.Fail(BindingResultCode.UnknownAction, "没有这个动作");
            if (!a.SupportsKeyboard) return BindingResult.Fail(BindingResultCode.DeviceUnsupported, "该动作不支持键盘");
            if (!IsOwnedUnsafe(actionId, BindingDevice.Keyboard)) return BindingResult.Fail(BindingResultCode.DeviceNotMigrated, "该项仍由旧键位设置管理");
            if (!KnownKeys.Contains(chord.Key) || !chord.IsConcrete) return BindingResult.Fail(BindingResultCode.InvalidBinding, "这个键暂不支持");
            var conflict = FindConflictKeyboardUnsafe(a, chord);
            if (conflict != null)
                return BindingResult.Fail(BindingResultCode.Conflict, $"{DescribeChord(chord)}，{conflict.Name}在用，换个键", conflict.Id, conflict.Name);
            string prefix = "key." + a.Id;
            var changes = new Dictionary<string, object?>
            {
                [prefix] = chord.Key,
                [prefix + ".shift"] = chord.Shift == BindingModifier.Yes,
                [prefix + ".ctrl"] = chord.Ctrl == BindingModifier.Yes,
                [prefix + ".alt"] = chord.Alt == BindingModifier.Yes,
            };
            if (!_store.Commit(changes)) return BindingResult.Fail(BindingResultCode.SaveFailed, "保存失败，原绑定保留");
            _kbState[a.Id] = BindingValueState.Explicit; _kbExplicit[a.Id] = chord; _kbDiagnostic.Remove(a.Id);
            RefreshOccupiedDefaultsUnsafe();
            A11yLog.Info($"[绑定核心] 键盘 {a.Name} → {DescribeChord(chord)}");
            result = BindingResult.Success($"{a.Name}，{DescribeChord(chord)}");
        }
        BindingHold.OnBindingChanged(actionId, false);   // 公共锁外；正在进行的旧归属补释放一次
        return result;
    }

    internal static BindingResult ClearKeyboardBinding(string actionId)
    {
        BindingResult result;
        lock (Gate)
        {
            EnsureLoadedUnsafe();
            if (!_byId.TryGetValue(actionId, out var a)) return BindingResult.Fail(BindingResultCode.UnknownAction, "没有这个动作");
            if (!a.SupportsKeyboard) return BindingResult.Fail(BindingResultCode.DeviceUnsupported, "该动作不支持键盘");
            if (!IsOwnedUnsafe(actionId, BindingDevice.Keyboard)) return BindingResult.Fail(BindingResultCode.DeviceNotMigrated, "该项仍由旧键位设置管理");
            string prefix = "key." + a.Id;
            var changes = new Dictionary<string, object?> { [prefix] = "", [prefix + ".shift"] = false, [prefix + ".ctrl"] = false, [prefix + ".alt"] = false };
            if (!_store.Commit(changes)) return BindingResult.Fail(BindingResultCode.SaveFailed, "保存失败，原绑定保留");
            _kbState[a.Id] = BindingValueState.Cleared; _kbExplicit.Remove(a.Id); _kbDiagnostic.Remove(a.Id);
            RefreshOccupiedDefaultsUnsafe();
            A11yLog.Info($"[绑定核心] 已清空 {a.Name} 的键盘绑定；重载仍为未绑定");
            result = BindingResult.Success($"{a.Name}，已清空");
        }
        BindingHold.OnBindingChanged(actionId, false);
        return result;
    }

    internal static BindingResult SetGamepadBinding(string actionId, ModPadBinding binding)
    {
        BindingResult result;
        lock (Gate)
        {
            EnsureLoadedUnsafe();
            if (!_byId.TryGetValue(actionId, out var a)) return BindingResult.Fail(BindingResultCode.UnknownAction, "没有这个动作");
            if (!a.SupportsGamepad) return BindingResult.Fail(BindingResultCode.DeviceUnsupported, "该动作不支持手柄");
            if (!IsOwnedUnsafe(actionId, BindingDevice.Gamepad)) return BindingResult.Fail(BindingResultCode.DeviceNotMigrated, "该项仍由旧手柄分发管理");
            if (binding == null || Array.IndexOf(ModPadBinding.ControlOrder, binding.Control) < 0
                || BindingHold.IsContinuous(a.Id) != (binding.Gesture == BindingGesture.Continuous))
                return BindingResult.Fail(BindingResultCode.InvalidBinding, "手柄绑定无效");
            var conflict = FindConflictGamepadUnsafe(a, binding);
            if (conflict != null)
                return BindingResult.Fail(BindingResultCode.Conflict, $"{binding.Describe()}，{conflict.Name}在用，请换一个组合", conflict.Id, conflict.Name);
            var changes = new Dictionary<string, object?> { ["pad." + a.Id] = binding.Encode() };
            if (!_store.Commit(changes)) return BindingResult.Fail(BindingResultCode.SaveFailed, "保存失败，原绑定保留");
            _padState[a.Id] = BindingValueState.Explicit; _padExplicit[a.Id] = binding; _padDiagnostic.Remove(a.Id);
            A11yLog.Info($"[绑定核心] 手柄 {a.Name} → {binding.Describe()}");
            result = BindingResult.Success($"{a.Name}，{binding.Describe()}");
        }
        BindingHold.OnBindingChanged(actionId, true);
        return result;
    }

    internal static BindingResult ClearGamepadBinding(string actionId)
    {
        BindingResult result;
        lock (Gate)
        {
            EnsureLoadedUnsafe();
            if (!_byId.TryGetValue(actionId, out var a)) return BindingResult.Fail(BindingResultCode.UnknownAction, "没有这个动作");
            if (!a.SupportsGamepad) return BindingResult.Fail(BindingResultCode.DeviceUnsupported, "该动作不支持手柄");
            if (!IsOwnedUnsafe(actionId, BindingDevice.Gamepad)) return BindingResult.Fail(BindingResultCode.DeviceNotMigrated, "该项仍由旧手柄分发管理");
            if (!_store.Commit(new Dictionary<string, object?> { ["pad." + a.Id] = "" }))
                return BindingResult.Fail(BindingResultCode.SaveFailed, "保存失败，原绑定保留");
            _padState[a.Id] = BindingValueState.Cleared; _padExplicit.Remove(a.Id); _padDiagnostic.Remove(a.Id);
            A11yLog.Info($"[绑定核心] 已清空 {a.Name} 的手柄绑定；重载仍为未绑定");
            result = BindingResult.Success($"{a.Name}，已清空");
        }
        BindingHold.OnBindingChanged(actionId, true);
        return result;
    }

    internal static BindingResult RestoreKeyboardDefaults()
    {
        BindingResult result;
        lock (Gate)
        {
            EnsureLoadedUnsafe();
            var changes = new Dictionary<string, object?>();
            int count = 0;
            foreach (var a in _actions)
            {
                if (!a.SupportsKeyboard || !IsOwnedUnsafe(a.Id, BindingDevice.Keyboard)) continue;
                string p = "key." + a.Id;
                changes[p] = null; changes[p + ".shift"] = null; changes[p + ".ctrl"] = null; changes[p + ".alt"] = null; count++;
            }
            if (!_store.Commit(changes)) return BindingResult.Fail(BindingResultCode.SaveFailed, "恢复默认失败，原绑定保留");
            ReloadUnsafe();
            A11yLog.Info($"[绑定核心] 已恢复 {count} 项键盘默认；手柄设置未触碰");
            result = BindingResult.Success("已恢复默认键盘绑定");
        }
        BindingHold.Cancel(false);   // 所有键盘归属的绑定已变化；手柄同按的引用仍保留
        return result;
    }

    internal static BindingResult RestoreGamepadDefaults()
    {
        BindingResult result;
        lock (Gate)
        {
            EnsureLoadedUnsafe();
            var changes = new Dictionary<string, object?>();
            int count = 0;
            foreach (var a in _actions)
            {
                if (!a.SupportsGamepad || !IsOwnedUnsafe(a.Id, BindingDevice.Gamepad)) continue;
                changes["pad." + a.Id] = null; count++;
            }
            if (!_store.Commit(changes)) return BindingResult.Fail(BindingResultCode.SaveFailed, "恢复默认失败，原绑定保留");
            ReloadUnsafe();
            A11yLog.Info($"[绑定核心] 已恢复 {count} 项手柄默认；键盘设置未触碰；帮助仍未绑定");
            result = BindingResult.Success("已恢复默认手柄绑定");
        }
        BindingHold.Cancel(true);
        return result;
    }

    internal static BindingResult RestoreDefaults(BindingDevice device)
        => device == BindingDevice.Keyboard ? RestoreKeyboardDefaults() : RestoreGamepadDefaults();
}
