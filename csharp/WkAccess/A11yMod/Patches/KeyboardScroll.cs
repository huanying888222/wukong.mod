using b1.Plugins.GSInput;
using UnrealEngine.Slate;
using WkAccess.A11y;

namespace WkAccess.A11yMod.Patches;

/// <summary>
/// GSScrollBox 在预构建和切换输入设备时设置焦点跟随。键鼠沿用手柄的 AnimatedScroll，
/// 由游戏处理可见性、边距和首尾跳转。保留特殊列表（如 GSAutoSizeScrollBox）自己的重写。
/// </summary>
internal static class KeyboardScrollPatch
{
    internal static void Apply(Harmony harmony)
    {
        try
        {
            var target = AccessTools.DeclaredMethod(typeof(GSScrollBox), "UpdateFocusScroll", Type.EmptyTypes);
            if (target == null) { A11yLog.Warning("[键盘滚动] 找不到 UpdateFocusScroll，保留游戏原行为"); return; }
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(KeyboardScrollPatch), nameof(BeforeUpdate)));
            A11yLog.Info("[键盘滚动] 已挂接 GSScrollBox.UpdateFocusScroll");
        }
        catch (Exception ex) { A11yLog.Warning($"[键盘滚动] 挂接失败，保留游戏原行为 {ex.GetType().Name}"); }
    }

    // Harmony 注入 GSScrollBox.ScrollBox。只设置一次，避免原方法随后又写回 NoScroll。
    static bool BeforeUpdate(UGSScrollBox? ___ScrollBox)
    {
        try
        {
            if (___ScrollBox == null ||
                BGW_EnhancedInputMgrV2.GetCurrentInputType() != EGSInputType.KeyboardMouse) return true;

            ___ScrollBox.SetScrollWhenFocusChanges(EScrollWhenFocusChanges.AnimatedScroll);
            return false;
        }
        catch (Exception ex)
        {
            FailureLog.Report("界面", "键盘滚动", "设置焦点跟随", ex, "保留原生滚动");
            return true;
        }
    }
}
