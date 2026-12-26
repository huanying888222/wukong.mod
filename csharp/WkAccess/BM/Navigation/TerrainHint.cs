using UnrealEngine.Runtime;
using WkAccess.A11y;
using WkAccess.A11yMod.Features.Travel;

namespace WkAccess.BM.Navigation;

/// <summary>
/// 第 71 项的导航侧入口：只消费本轮已经算好的路线进度，不再寻路、不建任务、不订事件。
/// “下一有效信标”是本轮路线中沿线进度尚未到达的首个路径顶点；已到路线尽头、进度无效、
/// 未在跟随或没有有效玩家位置时调用方根本不会调用这里。
/// </summary>
internal static class TerrainHint
{
    /// <summary>导航结束/取消/重开或换目标时复位靠近去重。</summary>
    internal static void Reset() => TerrainHintPolicy.Reset();

    /// <summary>既有导航更新尾部或既定到达收尾前调用；读取当前路径和本轮沿路进度，只判断一次。</summary>
    internal static void AfterNavigationUpdate(
        FVector player,
        IReadOnlyList<FVector>? path,
        IReadOnlyList<float>? cumulative,
        float progressCm)
    {
        try
        {
            bool hasNext = false;
            FVector next = default;
            FVector? previous = null;
            if (path != null && cumulative != null && path.Count >= 2 && cumulative.Count == path.Count
                && !float.IsNaN(progressCm) && !float.IsInfinity(progressCm))
            {
                for (int i = 0; i < cumulative.Count; i++)
                {
                    float at = cumulative[i];
                    if (float.IsNaN(at) || float.IsInfinity(at)) continue;
                    if (at > progressCm)
                    {
                        next = path[i];
                        if (i > 0) previous = path[i - 1];
                        hasNext = true;
                        break;
                    }
                }
            }
            TerrainHintPolicy.Observe(GameState.CurrentMapName, player, next, hasNext, RouteMarks.ManualPoints, previous);
        }
        catch (Exception ex)
        {
            // 新提示是导航的旁路：任何意外只记一条，不能影响路线、转向或既有播报。
            A11yLog.Warning($"[地形提示] 本轮忽略: {ex.Message}");
        }
    }
}
