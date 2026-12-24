namespace WkAccess.A11yMod.Features.Travel;

/// <summary>
/// 自动转视角的运行资格。把“暂停来源、战斗状态、声呐、锚点”这些事实的
/// 纯判断从镜头泵和外层调用条件中独立出来，避免战斗暂停后外层因 <c>Armed=false</c>
/// 永远拿不到下一次 Step 调用。
/// </summary>
internal static class TravelAutoPathPolicy
{
    /// <summary>
    /// true 表示本拍应允许外层调用 Step。正常时要求未暂停；唯一的暂停例外是
    /// “因战斗退出且战斗已结束”，由 Step 核对原生锁和锚点后恢复。
    /// 手动接管、原生锁定、强制锁敌待命和开关关闭都不在这里放行。
    /// </summary>
    public static bool CanRun(
        bool paused,
        bool pausedByCombat,
        bool combatActive,
        bool beaconEnabled,
        bool hasFreshAnchor)
    {
        if (!beaconEnabled || !hasFreshAnchor) return false;
        if (!paused) return true;
        return pausedByCombat && !combatActive;
    }
}
