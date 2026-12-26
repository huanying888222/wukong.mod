using WkAccess.A11y;
using WkAccess.BM.Navigation;

namespace WkAccess.A11yMod.Features.Travel;

/// <summary>
/// 第 71 项：导航接近八处特殊地形入口时的“请手动通过”提示。
/// 这里只做提示规则和去重，不拥有路线、不改变移动或镜头。调用方只传当前这一轮
/// 路线已经确定的玩家位置和下一路线顶点；没有有效方向时不猜测、不发声。
/// </summary>
internal static class TerrainHintPolicy
{
    // 触发只认这组平面厘米阈值（任务书 §三 第二步）。
    internal const double ApproachHorizontalCm = 250d;
    internal const double ApproachVerticalCm = 180d;
    internal const double ApproachLateralCm = 120d;

    // 复位留滞：已提示后，要真的离开入口（任一项超过留滞边界）、换图、结束导航或重开导航
    // 才清掉该点的“已提示”。阈值外沿的来回抖动因此不会连读；离开再回来会重新提示。
    internal const double RearmHorizontalCm = 500d;
    internal const double RearmVerticalCm = 360d;

    static readonly HashSet<int> _latched = new();
    static string? _map;

    /// <summary>结束、取消、重开或切换目标时清空本次靠近账；不触碰任何路线或音频状态。</summary>
    internal static void Reset()
    {
        _latched.Clear();
        _map = null;
    }

    /// <summary>
    /// 一次既有导航更新结束后调用。先按位置/地图维护留滞，再仅在方向有效时判断是否提示。
    /// <paramref name="hasNext"/> 为 false 时只做离开复位，绝不以零方向或旧方向补报。
    /// </summary>
    internal static void Observe(
        string? map,
        FVector player,
        FVector next,
        bool hasNext,
        IReadOnlyList<RouteMarks.ManualPoint>? points,
        FVector? segmentStart = null)
    {
        string currentMap = map ?? "";
        if (!string.Equals(_map, currentMap, StringComparison.Ordinal))
        {
            _latched.Clear();
            _map = currentMap;
        }

        if (points == null || points.Count == 0) return;
        if (!Finite(player.X) || !Finite(player.Y) || !Finite(player.Z)) return;
        bool directionFinite = Finite(next.X) && Finite(next.Y) && Finite(next.Z);

        for (int i = 0; i < points.Count; i++)
        {
            var point = points[i];
            if (point == null || string.IsNullOrEmpty(point.Note)) continue;
            double ux = (double)point.X - player.X;
            double uy = (double)point.Y - player.Y;
            double uz = (double)point.Z - player.Z;
            double horizontal = Math.Sqrt(ux * ux + uy * uy);
            double vertical = Math.Abs(uz);

            if (!string.Equals(currentMap, point.Map, StringComparison.Ordinal)
                || !Finite(horizontal) || !Finite(vertical)
                || horizontal > RearmHorizontalCm || vertical > RearmVerticalCm)
            {
                _latched.Remove(i);
                continue;
            }
            if (_latched.Contains(i)) continue;
            if (!hasNext || !directionFinite) continue;
            if (horizontal > ApproachHorizontalCm || vertical > ApproachVerticalCm) continue;

            double vx = (double)next.X - player.X;
            double vy = (double)next.Y - player.Y;
            double lengthSquared = vx * vx + vy * vy;
            if (!(lengthSquared > 0d) || !Finite(lengthSquared)) continue;
            double dot = ux * vx + uy * vy;
            if (!(dot > 0d) || !Finite(dot)) continue; // v 为零、入口在侧面或已越过：不猜。
            double length = Math.Sqrt(lengthSquared);
            double lateral = Math.Abs(ux * vy - uy * vx) / length;
            if (!Finite(lateral) || lateral > ApproachLateralCm) continue;

            if (segmentStart.HasValue && FromExit(point.Source, segmentStart.Value, next)) continue;

            _latched.Add(i);
            A11yLog.Info($"[地形提示] {point.Note}｜来源={point.Source}｜水平={horizontal / 100d:F2}m 高差={vertical / 100d:F2}m 横向={lateral:F0}cm");
            try
            {
                A11yTolk.Speak(point.Note, interrupt: true);
            }
            catch (Exception ex)
            {
                // 读屏异常只影响这一次输出：仍按“本轮已处理”去重，不能反复抛异常把导航拖停。
                A11yLog.Warning($"[地形提示] 朗读异常: {ex.Message}");
            }
        }
    }

    // 单向入口的出口方向取自本地 bundled-paths.json 中该点到下一顶点的水平位移。
    // 只排除沿出口段反向折返的情形。第二处网滑在入口急转，不能要求来路和出口同向。
    static bool FromExit(string source, FVector start, FVector next)
    {
        double x, y;
        switch (source)
        {
            case "#203 p23": x = 125.4; y = 192.6; break;
            case "#206 p11": x = 345.2; y = 407.9; break;
            case "#120 p21 / #121 p25": x = -760; y = -551; break;
            case "#146 p3": x = -514.8; y = 22.2; break;
            case "#264 p22": x = 28.5; y = -4068.1; break;
            default: return false; // 石缝双向
        }
        double dx = (double)start.X - next.X, dy = (double)start.Y - next.Y;
        double length = Math.Sqrt((x * x + y * y) * (dx * dx + dy * dy));
        return length > 0 && x * dx + y * dy >= 0.9 * length;
    }

    static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
