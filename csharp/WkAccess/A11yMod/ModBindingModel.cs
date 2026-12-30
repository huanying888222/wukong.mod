using System;
using System.Collections.Generic;
using System.Linq;

namespace WkAccess.A11yMod;

/// <summary>设备独立保存；同一个动作在两台设备上的绑定互不影响。</summary>
internal enum BindingDevice
{
    Keyboard = 0,
    Gamepad = 1,
}

/// <summary>输入真正按下时所在的场景。只有相交的场景才会互抢。</summary>
[Flags]
internal enum BindingContext
{
    None = 0,
    World = 1 << 0,
    /// <summary>旧输入适配层的大类：所有已登记的原生游戏界面。BindingScene.Current 会同时给出更细的页面位。</summary>
    Inventory = 1 << 1,
    StoryMenu = 1 << 2,
    ModSettings = 1 << 3,
    Review = 1 << 4,
    Help = 1 << 5,
    NativeSettings = 1 << 6,
    PlayerAttrMenu = 1 << 7,
    // AD659-06：以下细位只由 BindingScene.Current 填写；旧的大类位仍保留，供旧适配层与旧测试逐位兼容。
    EquipMain = 1 << 8,
    BagMain = 1 << 9,
    Shop = 1 << 10,
    Craft = 1 << 11,
    Shenhou = 1 << 12,
    Collection = 1 << 13,
    Settlement = 1 << 14,
    ConfirmPage = 1 << 15,
    ReadOnlyTable = 1 << 16,
    /// <summary>F3 的提示音子页正停在可试听条目；只修饰 ModSettings，不是独立页面。</summary>
    SoundPreviewReady = 1 << 17,
    /// <summary>当前在跟路线导航；可与 World/原生界面位并存，不单独构成页面。</summary>
    Navigating = 1 << 18,
    OtherNativeUi = 1 << 19,
    /// <summary>仅可查阅当前原生页详情。独立于 Inventory，不授权坐标、导航、解锁或其他操作。</summary>
    NativeDetail = 1 << 20,
    EditableAll = World | Inventory | StoryMenu | ModSettings | Review | Help | NativeSettings | PlayerAttrMenu
        | EquipMain | BagMain | Shop | Craft | Shenhou | Collection | Settlement | SoundPreviewReady | Navigating | OtherNativeUi,
}

/// <summary>持久化的值有三种正常状态，另把损坏单列，绝不把损坏当成玩家清空。</summary>
internal enum BindingValueState
{
    Unset = 0,
    Explicit = 1,
    Cleared = 2,
    Corrupt = 3,
}

/// <summary>键盘修饰键沿用 KeyTable 的三态：Any 兼容旧裸键的宽容匹配，新录入只写 Yes/No。</summary>
internal enum BindingModifier
{
    Any = -1,
    No = 0,
    Yes = 1,
}

internal enum BindingGesture
{
    Tap = 0,
    Double = 1,
    Triple = 2,
    Hold = 3,
    /// <summary>持续按住到松开：只加在末尾，旧枚举数值和旧存储原样保留。</summary>
    Continuous = 4,
}

internal enum BindingResultCode
{
    Ok = 0,
    UnknownAction,
    DeviceUnsupported,
    DeviceNotMigrated,
    InvalidBinding,
    ReservedControl,
    Conflict,
    SaveFailed,
    NotCapturing,
}

/// <summary>所有编辑 API 的统一返回：失败时不改生效值，也不改磁盘。</summary>
internal sealed class BindingResult
{
    internal bool Ok { get; }
    internal BindingResultCode Code { get; }
    internal string Message { get; }
    internal string? ConflictActionId { get; }
    internal string? ConflictActionName { get; }

    BindingResult(bool ok, BindingResultCode code, string message, string? conflictId = null, string? conflictName = null)
    {
        Ok = ok; Code = code; Message = message; ConflictActionId = conflictId; ConflictActionName = conflictName;
    }

    internal static BindingResult Success(string message = "") => new(true, BindingResultCode.Ok, message);
    internal static BindingResult Fail(BindingResultCode code, string message, string? id = null, string? name = null)
        => new(false, code, message, id, name);
    public override string ToString() => Message;
}

internal sealed class BindingView
{
    internal string ActionId { get; set; } = "";
    internal string Name { get; set; } = "";
    internal BindingDevice Device { get; set; }
    internal BindingValueState State { get; set; }
    internal string? Label { get; set; }
    internal string? StoredRaw { get; set; }
    internal string? Diagnostic { get; set; }
    internal bool Editable { get; set; }
    internal IReadOnlyList<string> Keys { get; set; } = Array.Empty<string>();
}

/// <summary>键盘一键 + 修饰键要求。旧键表的 Any(不关心) 与精确 No/Yes 一并保留。</summary>
internal sealed class ModKeyChord : IEquatable<ModKeyChord>
{
    internal string Key { get; }
    internal BindingModifier Shift { get; }
    internal BindingModifier Ctrl { get; }
    internal BindingModifier Alt { get; }

    internal ModKeyChord(string key, BindingModifier shift, BindingModifier ctrl, BindingModifier alt)
    {
        Key = key; Shift = shift; Ctrl = ctrl; Alt = alt;
    }

    internal bool Matches(bool shift, bool ctrl, bool alt)
        => MatchesOne(Shift, shift) && MatchesOne(Ctrl, ctrl) && MatchesOne(Alt, alt);

    static bool MatchesOne(BindingModifier want, bool held)
        => want == BindingModifier.Any || (want == BindingModifier.Yes) == held;

    /// <summary>是否至少有一个真实修饰键状态会同时命中两者。Any 与任何取值相交。</summary>
    internal bool Overlaps(ModKeyChord other)
        => string.Equals(Key, other.Key, StringComparison.Ordinal)
           && Overlap(Shift, other.Shift) && Overlap(Ctrl, other.Ctrl) && Overlap(Alt, other.Alt);

    static bool Overlap(BindingModifier a, BindingModifier b)
        => a == BindingModifier.Any || b == BindingModifier.Any || a == b;

    internal bool IsConcrete
        => Shift != BindingModifier.Any && Ctrl != BindingModifier.Any && Alt != BindingModifier.Any;

    public bool Equals(ModKeyChord? other)
        => other != null && string.Equals(Key, other.Key, StringComparison.Ordinal)
           && Shift == other.Shift && Ctrl == other.Ctrl && Alt == other.Alt;
    public override bool Equals(object? obj) => Equals(obj as ModKeyChord);
    public override int GetHashCode()
    {
        unchecked { return ((Key?.GetHashCode() ?? 0) * 397 ^ (int)Shift) * 397 ^ (int)Ctrl * 397 ^ (int)Alt; }
    }

    internal string Encode()
        => Key + "|" + (int)Shift + "," + (int)Ctrl + "," + (int)Alt;
}

/// <summary>
/// 手柄一次 Mod 动作的触发形：一个主控件 + 可选修饰控件 + Tap/Double/Triple/Hold。
/// 不要求也不允许 LB；修饰键与主键均精确匹配，空闲的其他手柄键不会遮住它。
/// </summary>
internal sealed class ModPadBinding : IEquatable<ModPadBinding>
{
    internal string Control { get; }
    internal IReadOnlyList<string> Modifiers { get; }
    internal BindingGesture Gesture { get; }

    ModPadBinding(string control, IEnumerable<string> modifiers, BindingGesture gesture)
    {
        Control = control;
        Modifiers = modifiers.ToArray();
        Gesture = gesture;
    }

    internal static readonly string[] ControlOrder =
    {
        "Up", "Down", "Left", "Right", "A", "B", "X", "Y", "RB", "RT", "LT", "L3", "R3", "Start", "Back",
    };

    internal static readonly string[] ControlLabels =
    {
        "十字键上", "十字键下", "十字键左", "十字键右", "A键", "B键", "X键", "Y键", "RB键", "RT扳机", "LT扳机",
        "左摇杆按下L3", "右摇杆按下R3", "Start键", "Back键",
    };

    internal static readonly string[] GestureLabels =
    {
        "单次短按", "连续短按两次", "连续短按三次", "长按500毫秒", "按住到松开",
    };

    internal static ModPadBinding? Create(string control, IEnumerable<string>? modifiers, BindingGesture gesture)
    {
        if (!Enum.IsDefined(typeof(BindingGesture), gesture)) return null;
        int ci = Array.IndexOf(ControlOrder, control);
        if (ci < 0) return null;
        var mods = new List<string>();
        if (modifiers != null)
            foreach (var m in modifiers)
            {
                if (!ControlOrder.Contains(m, StringComparer.Ordinal) || m == control || mods.Contains(m)) return null;
                mods.Add(m);
            }
        if (mods.Count > 2) return null;
        mods.Sort((a, b) => Array.IndexOf(ControlOrder, a).CompareTo(Array.IndexOf(ControlOrder, b)));
        return new ModPadBinding(control, mods, gesture);
    }

    internal static bool TryParse(string? text, out ModPadBinding? binding)
    {
        binding = null;
        if (string.IsNullOrEmpty(text)) return false;
        int colon = text!.LastIndexOf(':');
        if (colon <= 0 || colon == text.Length - 1) return false;
        string gestureText = text.Substring(colon + 1);
        if (!Enum.TryParse<BindingGesture>(gestureText, false, out var gesture)
            || !Enum.IsDefined(typeof(BindingGesture), gesture)
            || !string.Equals(gesture.ToString(), gestureText, StringComparison.Ordinal)) return false;
        var parts = text.Substring(0, colon).Split('+');
        if (parts.Length == 0) return false;
        string control = parts[parts.Length - 1];
        var modifiers = parts.Take(parts.Length - 1).ToArray();
        binding = Create(control, modifiers, gesture);
        return binding != null;
    }

    internal string Encode()
        => (Modifiers.Count == 0 ? "" : string.Join("+", Modifiers) + "+") + Control + ":" + Gesture;

    internal string Describe()
    {
        var main = Array.IndexOf(ControlOrder, Control);
        string name = main >= 0 ? ControlLabels[main] : Control;
        string prefix = "";
        foreach (var modifier in Modifiers)
        {
            int mi = Array.IndexOf(ControlOrder, modifier);
            prefix += (mi >= 0 ? ControlLabels[mi] : modifier) + "加";
        }
        return prefix + name + "，" + GestureLabels[(int)Gesture];
    }

    public bool Equals(ModPadBinding? other)
        => other != null && string.Equals(Control, other.Control, StringComparison.Ordinal)
           && Gesture == other.Gesture && Modifiers.SequenceEqual(other.Modifiers, StringComparer.Ordinal);
    public override bool Equals(object? obj) => Equals(obj as ModPadBinding);
    public override int GetHashCode()
    {
        unchecked
        {
            int h = (Control.GetHashCode() * 397) ^ (int)Gesture;
            foreach (var m in Modifiers) h = (h * 397) ^ m.GetHashCode();
            return h;
        }
    }
    public override string ToString() => Encode();
}

/// <summary>动作目录的一条记录。默认值只读，玩家改键另存于分设备的生效表。</summary>
internal sealed class ModAction
{
    internal string Id { get; set; } = "";
    internal string Name { get; set; } = "";
    internal string Group { get; set; } = "";
    internal bool SupportsKeyboard { get; set; } = true;
    internal bool SupportsGamepad { get; set; } = true;
    internal ModKeyChord? DefaultKeyboard { get; set; }
    internal ModPadBinding? DefaultGamepadB { get; set; }
    internal ModPadBinding? DefaultGamepadA { get; set; }
    internal BindingContext KeyboardScopes { get; set; } = BindingContext.World;
    internal BindingContext GamepadScopes { get; set; } = BindingContext.World;
    internal bool CoreNativeKeyboard { get; set; }
    internal bool CoreNativeGamepad { get; set; }
    internal string Source { get; set; } = "";
    internal string Timing { get; set; } = "";
    internal string Migration { get; set; } = "";
    internal int PadTapMaxMs { get; set; } = 400;
    internal int PadDoubleWindowMs { get; set; } = 400;
    internal int PadTripleWindowMs { get; set; } = 400;
    internal int PadHoldMs { get; set; } = 500;

    internal bool Supports(BindingDevice device)
        => device == BindingDevice.Keyboard ? SupportsKeyboard : SupportsGamepad;
    internal ModPadBinding? DefaultGamepad(bool typeA)
        => typeA ? (DefaultGamepadA ?? DefaultGamepadB) : DefaultGamepadB;
}
