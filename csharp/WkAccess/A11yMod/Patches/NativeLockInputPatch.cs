using System.Reflection;
using WkAccess.A11y;
using WkAccess.BM.Battle;

namespace WkAccess.A11yMod.Patches;

/// <summary>
/// AD659-48：只包住玩家两个原生输入动作——切换锁敌键（BUIACameraLock）与换敌轴（BUIAAxisCameraLockSwitchTarget）。
/// 键鼠/手柄改键由游戏 Enhanced Input 汇入同一动作，本补丁不装键盘钩子、不模拟键、不改返回值。
/// 动作入口只提供“这一次是谁触发”的边界；是否真换到另一只活敌由观察器比较实际目标，故失败/未变/自动锁不报。
/// MOD 的 GameTargetLock 直接调游戏函数不经这两个动作，另有程序化来源标记处理嵌套。
/// </summary>
internal static class NativeLockInputPatch
{
    static readonly string[] InputActions =
    {
        "b1.BUIACameraLock",
        "b1.BUIAAxisCameraLockSwitchTarget",
    };

    internal static void Apply(Harmony harmony)
    {
        var prefix = AccessTools.Method(typeof(NativeLockInputPatch), nameof(Prefix));
        var postfix = AccessTools.Method(typeof(NativeLockInputPatch), nameof(Postfix));
        var finalizer = AccessTools.Method(typeof(NativeLockInputPatch), nameof(Finalizer));
        int hooked = 0;
        foreach (string typeName in InputActions)
        {
            try
            {
                var type = AccessTools.TypeByName(typeName);
                var target = type == null ? null : AccessTools.Method(type, "OnTriggerInputAction");
                if (target == null)
                {
                    A11yLog.Warning("[锁敌血量] 找不到原生输入动作 " + typeName + ".OnTriggerInputAction，仍保留另一入口");
                    continue;
                }
                harmony.Patch(target, new HarmonyMethod(prefix), new HarmonyMethod(postfix), finalizer: new HarmonyMethod(finalizer));
                hooked++;
            }
            catch (Exception ex)
            {
                A11yLog.Warning("[锁敌血量] 挂原生输入动作失败 " + typeName + ": " + ex.GetType().Name);
            }
        }
        A11yLog.Info("[锁敌血量] 玩家原生锁敌动作入口 " + hooked + "/2（键盘、手柄共用游戏动作）");
    }

    internal static void Prefix(out NativeLockObserver.PlayerLockAction? __state)
    {
        __state = null;
        try { __state = NativeLockObserver.BeginPlayerLockAction(); }
        catch (Exception ex) { A11yLog.Warning("[锁敌血量] 原生锁敌入口前缀异常: " + ex.GetType().Name); }
    }

    internal static void Postfix(NativeLockObserver.PlayerLockAction? __state)
    {
        try { NativeLockObserver.CompletePlayerLockAction(__state); }
        catch (Exception ex) { A11yLog.Warning("[锁敌血量] 原生锁敌入口后缀异常: " + ex.GetType().Name); }
    }

    internal static Exception? Finalizer(Exception? __exception, NativeLockObserver.PlayerLockAction? __state)
    {
        try { NativeLockObserver.CancelPlayerLockAction(__state); }
        catch { }
        return __exception;
    }
}
