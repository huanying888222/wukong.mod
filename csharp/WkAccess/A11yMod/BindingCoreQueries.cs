namespace WkAccess.A11yMod;

/// <summary>
/// AD659 第六批学生 2 的只读适配：普通动作需要知道当前生效的是哪一个物理键/控件。
/// 与第五批同一份 <see cref="ModBindingCore"/> 状态，不缓存、不另存一份绑定。
/// 供同一设备的动作差异（例如布局二 X 是游戏交互键，状态查询仍带交互静默）只读查询。
/// </summary>
internal static partial class ModBindingCore
{
    internal static string? EffectiveKeyboardKey(string actionId)
    {
        lock (Gate)
        {
            return _byId.TryGetValue(actionId, out var action) ? EffectiveKeyboardUnsafe(action)?.Key : null;
        }
    }

    internal static bool EffectiveKeyboardMatches(string actionId, bool shift, bool ctrl, bool alt)
    {
        lock (Gate)
        {
            return _byId.TryGetValue(actionId, out var action)
                   && EffectiveKeyboardUnsafe(action) is ModKeyChord chord && chord.Matches(shift, ctrl, alt);
        }
    }

    internal static string? EffectiveGamepadControl(string actionId)
    {
        lock (Gate)
        {
            return _byId.TryGetValue(actionId, out var action) ? EffectiveGamepadUnsafe(action)?.Control : null;
        }
    }
}
