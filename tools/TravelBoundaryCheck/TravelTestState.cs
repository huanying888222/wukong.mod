using UnrealEngine.Runtime;
using WkAccess.A11yMod;
using WkAccess.BM.Navigation;

namespace WkAccess.TravelBoundaryCheck;

/// <summary>
/// 本工具独有的回放输入。路线点由测试给，但寻路结果仍交给正式 RouteFollower.ComputeRoute；
/// 工具不在测试里再写一份匹配、偏离、到达或清理算法。
/// </summary>
public static class TravelTestState
{
    public static List<FVector>? NextPath;
    public static int FailNextPathCount;
    public static int PathRequestCount;
    public static int PathReturnedCount;
    public static int ArrivedEventCount;
    public static int AutoStoppedEventCount;

    public static void ResetAll()
    {
        NextPath = null;
        FailNextPathCount = 0;
        PathRequestCount = 0;
        PathReturnedCount = 0;
        ArrivedEventCount = 0;
        AutoStoppedEventCount = 0;
        FThreading.ResetForScenario();
        GameFrameTick.ResetForScenario();
        NavigationBeacon.SetEnabled(true);
        RouteFollower.Stop();
        AutoPath.ResetRuntime();
        CombatGate.IsActive = false;
        NavTestState.NativeLockActor = null;
        // 上一场景/静态清理产生的日志不应混进本场景。
        lock (NavTestState.Sync)
        {
            NavTestState.Logs.Clear();
            NavTestState.Speeches.Clear();
            NavTestState.RouteCalls.Clear();
            NavTestState.TeleportCalls.Clear();
            NavTestState.GenericCalls.Clear();
        }
    }

    public static List<FVector>? MakePath(FVector origin, FVector goal)
    {
        PathRequestCount++;
        if (FailNextPathCount > 0)
        {
            FailNextPathCount--;
            return null;
        }
        if (NextPath != null)
        {
            PathReturnedCount++;
            return NextPath.ToList();
        }
        // 默认给三段直线；仍然由正式代码做累计、投影、到达与偏离判断。
        var mid = new FVector((origin.X + goal.X) / 2f, (origin.Y + goal.Y) / 2f, (origin.Z + goal.Z) / 2f);
        PathReturnedCount++;
        return new List<FVector> { origin, mid, goal };
    }
}
