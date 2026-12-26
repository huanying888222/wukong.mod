using WkAccess.A11y;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod;

/// <summary>
/// AD659-05 第 23 项：语音复查的独立动作入口（统一动作 ID <see cref="ActionId"/>）。
///
/// <para><b>只开不关</b>：直接打开既有 <see cref="ReviewMode"/>，不经过 F3 设置菜单；
/// 门已经开着时同键再来只吞掉，不重开一层、也不切换为关闭。F3、ESC、退格原有开关不变。</para>
///
/// <para><b>互斥</b>：必须能在战斗主界面呼出（沿用 <see cref="MenuGate.CanOpenInBattle"/>）；
/// F3 设置菜单、F2 剧情菜单/传送确认、披挂属性菜单、原生确认弹窗处理中、改键态均不让开门。
/// 不改写、不代关这些界面；改键态返回 false，把这一下留给 <see cref="KeyCapture"/>。</para>
///
/// <para><b>消费语义</b>：返回 true 表示这一下已归复查快捷动作（不一定真开了门，例如页面不允许）；
/// 除改键态外不把已匹配的键透传为世界动作。真正的输入绑定、冲突判断、匹配与设备分发由第 5 组
/// 的统一绑定层负责；本类不建第二张绑定表，也不轮询。</para>
/// </summary>
internal static class ReviewShortcutAction
{
    internal const string ActionId = "kb.menu.history";

    /// <summary>统一绑定层回调：参数表示是否来自手柄。仅在当前游戏线程调用。</summary>
    public static bool TryOpen(bool gamepad)
    {
        try
        {
            if (ReviewMode.IsOpen) return true;       // 已打开：幂等吞下，绝不 Toggle 成关闭
            if (KeyCapture.IsActive) return false;    // 录入下一个键：归改键，不能开门
            if (!CanOpen(out string why))
            {
                A11yLog.Info($"[ReviewShortcut] 快捷入口不打开复查：{why}（{Device(gamepad)}）");
                return true;                           // 已匹配的 MOD 动作由本入口负责，不透传
            }

            bool opened = ReviewMode.OpenAtLatest();
            if (!opened)
            {
                A11yLog.Info("[ReviewShortcut] 复查未启动或本轮已失效，快捷入口静默");
                return true;
            }
            A11yLog.Info($"[ReviewShortcut] {Device(gamepad)}快捷入口直接打开复查");
            // 开门时清掉手柄旧按住账；同一只手的这次手柄按下是“开门键”，门内适配器只吞掉它，
            // 不再当成翻阅/确认/返回。重置回调由公共 XInputPoller 补丁装配，主副本单独编译时为空。
            ReviewShortcutGamepad.OnOpened(gamepad);
            return true;
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[ReviewShortcut] 打开复查异常: {ex.GetType().Name}");
            return true;
        }
    }

    static string Device(bool gamepad) => gamepad ? "手柄" : "键盘";

    /// <summary>直接快捷入口的呼出条件。F3/F2 已有入口仍由各自原类判，因此不动它们。</summary>
    internal static bool CanOpen(out string why)
    {
        why = "";
        if (SettingsMenu.IsOpen) { why = "F3 设置菜单开着"; return false; }
        if (NavMenu.CurrentMode != NavMenu.Mode.Idle) { why = "F2 剧情菜单或传送确认开着"; return false; }
        if (PlayerAttrMenu.IsOpen) { why = "披挂属性菜单开着"; return false; }
        if (ConfirmSpeaker.IsHandling) { why = "确认弹窗正在处理"; return false; }
        return MenuGate.CanOpenInBattle(out why);
    }
}
