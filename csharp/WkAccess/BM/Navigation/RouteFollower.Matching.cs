using System.Collections.Generic;

namespace WkAccess.BM.Navigation;

/// <summary>
/// 路线匹配：当前位置和目的地能命中哪条内置路线，以及沿哪个方向走。
/// 这里只负责“选哪条路线”。接力问路、内置路线续接、投影、备用点和路径采纳仍由主流程处理。
/// </summary>
internal static partial class RouteFollower
{
    const float CacheMatchCm = 5000f; // 起点/终点匹配半径上限 50m（2026-08-16：30→50，覆盖广谋Boss场地离NavMesh端点约37m的断口）
    /// <summary>端点闸门随路线长度收缩（2026-10-25 用户报的"50 米判定"问题）：闸门 = min(50m, max(10m, 0.45×全长))。
    /// <para><b>为什么</b>：50m 这个固定半径对长路线是"你在这个入口附近"，对**整条不到 50m 的路线就等于没判定**——
    /// 一条 12.1m 的路线（#126 袁守诚→赤尻马猴）用 50m 半径，等于"你站它 50m 外也算在它头上"。
    /// 实测 2026-10-24 19:06:06（一念壁→不白 #140，全长 49.8m）：人已经走到起点前方 44m 仍然命中，
    /// 折线首点还是起点 → 紧接着「起点顺移到脚下 / 全长=51m / 剩余50m」，把走掉的 44m 又还给人，
    /// 人被迫回头重走 → 用户原话"在中间转圈圈，从而无法到达目的地"。</para>
    /// <para><b>为什么正好是 0.45</b>：必须 &lt; 0.5。两端相距 L 时，闸门 &lt; L/2 意味着
    /// 「起点贴着 From」和「起点贴着 To」在三角不等式下不可能同时成立——**正向/反向的歧义分支直接消失**，
    /// 也就没有"人走到路线中段时方向翻面"这回事（那是老口径的方向判据含玩家位置的病根）。
    /// 0.45 还顺手留出 0.1L 的中段死区（路线正中间不单独命中任何一头）。</para>
    /// <para><b>影响面</b>：L ≥ 111.1m 时 0.45L ≥ 50m，**长路线一个字节不变**（广谋那条 #0 长 116.8m、
    /// 断口 37m，照旧 50m）。145 条里 32 条闸门变小：10 条 ≤50m、22 条 50~110m。最险的是
    /// #6 黑风山敲钟↔广谋（86.7m，要跨 37.6m 断口 → 新闸门 39.0m，余量 1.4m）——2026-10-25 用户确认可收：
    /// 「第一和第二章有路线规划器，你放心改就是了」（少了单条直达，规划器还能用接驳+换乘走到）。</para></summary>
    const float CacheGateRatio = 0.45f;
    /// <summary>闸门下限 10m（见 <see cref="CacheGateRatio"/>）：再短的路线也不低于这个，留给站点坐标误差
    /// （实测同图坐标点与路线端点差 0~3.6m）。</summary>
    const float CacheMinGateCm = 1000f;
    /// <summary>端点匹配的高度闸门（2026-09-26）：内置路线端点原先只看平面距离，盘丝洞这类叠层图会把
    /// 「同一 X/Y、差几十米高」的两层误判成同一条路线的两端——实测 10:50/11:19 从落点b（落点a 同样）
    /// 导航到「猪八戒剧情」，躺在 z≈8781~398 的「碎玉池→花间桥」那条（33 点/313 米）被误命中，
    /// 播报「沿内置路线行走」并把 313 米折线当成路线走。现有 10 条路线两端跟最近站点的最大高差只有
    /// 1.1 米，所以 5 米闸门放行全部真命中、挡掉这种几十米的假命中（判定见 EndpointHit）。</summary>
    const float CacheMatchZCm = 500f; // 端点高度容差 5m（配合上面 50m 平面半径）

    /// <summary>内置路线端点命中判定（2026-09-26）：平面 ≤ gateCm 且高差 ≤ CacheMatchZCm。
    /// 只用平面距离是 2026-09-26 之前的老口径，盘丝洞叠层图上会跨层误命中（见 CacheMatchZCm 注释）。
    /// 无 gate 参数的重载保留 50m 固定半径，给**接力点链**用（<see cref="TryRelayRoute"/>：那一套没有折线、
    /// 两端是怪物站位，谈不上"路线全长"，不该跟着折线一起收）。折线匹配一律走带 gate 的重载。</summary>
    static bool EndpointHit(FVector a, FVector b)
        => EndpointHit(a, b, CacheMatchCm);

    /// <summary>带闸门的端点命中（2026-10-25）：闸门由 <see cref="CacheGateRatio"/> 按折线全长算出来，
    /// 见 <see cref="CacheMatchCm"/> 上面那段注释。</summary>
    static bool EndpointHit(FVector a, FVector b, float gateCm)
        => DistanceCm(a, b) <= gateCm && Math.Abs(a.Z - b.Z) <= CacheMatchZCm;

    /// <summary>端点闸门（2026-10-25）：min(50m, max(10m, 0.45×折线平面全长))。由来见 <see cref="CacheGateRatio"/>。</summary>
    static float EndpointGateCm(float lenCm)
    {
        float g = lenCm * CacheGateRatio;
        if (g < CacheMinGateCm) g = CacheMinGateCm;
        return g < CacheMatchCm ? g : CacheMatchCm;
    }

    // 水帘洞上坡不到 20 米就比洞内站点高出 5 米。首次选站也要能从实录中段起步。
    // 只认显式开放的线路和对应终点，按脚下路段核对楼层，不放宽全图的端点门槛。
    static bool TryJoinRecording(FVector origin, FVector goal, out List<FVector> path)
    {
        path = null!;
        foreach (var cp in _bundledPaths)
        {
            if (!cp.AllowMidJoin || cp.Map != GameState.CurrentMapName || cp.Points.Count < 2) continue;
            bool forward = EndpointHit(goal, cp.To, 100f) && Math.Abs(goal.Z - cp.To.Z) <= 100f;
            bool reverse = !cp.OneWay && EndpointHit(goal, cp.From, 100f) && Math.Abs(goal.Z - cp.From.Z) <= 100f;
            if (forward == reverse) continue;
            var from = reverse ? cp.To : cp.From;
            if (EndpointHit(origin, from, 300f) || DistanceCm(origin, goal) < CacheRejoinDoneCm) continue;
            if (!ProjectNearestPoint(cp.Points, origin, out var foot, out int seg, out float off, out _)
                || off > 500f) continue;

            // 只拷接入点前方的原始点，反向沿相反次序取点。投影恰在顶点时跳过重复点。
            int step = reverse ? -1 : 1;
            int next = reverse ? seg : seg + 1;
            if (DistanceCm(foot, cp.Points[next]) < 1f) next += step;
            if (next < 0 || next >= cp.Points.Count) continue;
            path = new List<FVector>(cp.Points.Count + 1) { foot };
            for (int i = next; i >= 0 && i < cp.Points.Count; i += step)
                path.Add(cp.Points[i]);
            return true;
        }
        return false;
    }

    /// <summary>内置路线匹配（2026-08-16）：起点/终点与内置路线两端命中即复用（正向/反向）。
    /// 2026-09-26 加高度闸门（见 EndpointHit）：平面命中之外还要求高差 ≤ 5m，挡掉叠层图的跨层假命中。
    /// 2026-10-25 两处改口径（用户报"整条不超过 50 米的路线会让玩家在中间转圈圈"）：
    /// ① 闸门随折线全长收缩（<see cref="EndpointGateCm"/>）：短的路线不再"50m 外也算在它头上"；
    /// ② 命中多条时按**端点贴合度**挑，长度只做平手时的次判据（老口径"取最短"结构上偏袒短路线）。
    /// 返回 false = 无匹配。</summary>
    static bool TryCacheRoute(FVector origin, FVector goal, out List<FVector> path)
    {
        path = new List<FVector>();
        CachedPath? best = null;
        bool bestReverse = false;
        double bestFit = double.MaxValue;
        double bestLen = double.MaxValue;
        foreach (var cp in _bundledPaths)
        {
            if (cp.Map != GameState.CurrentMapName) continue;
            if (cp.Points.Count < 2) continue;   // 接力点链条目（relays）不走折线匹配（2026-09-20）
            float gate = EndpointGateCm(cp.LenCm);
            bool directHit = EndpointHit(origin, cp.From, gate) && EndpointHit(goal, cp.To, gate);
            bool reverseHit = !cp.OneWay && EndpointHit(origin, cp.To, gate) && EndpointHit(goal, cp.From, gate);
            if (!directHit && !reverseHit) continue;
            // 方向只看目标（2026-10-25）：老口径是「起点距+终点距之和最小」，含**玩家位置**——
            // 玩家一走动这个和就变，短路线两端又都在闸门圈里，人走到路线中段附近方向就有翻面的可能
            // （翻一次 = 整条折线连同信标、末端闸门一起掉头，用户看到的就是"转圈"）。
            // 改成只看"目标离哪一头更近"（留 5m 迟滞，防目标正好卡在两头中间时来回翻），
            // 一次导航里方向恒定。⚠️ 闸门收到 0.45L 之后正向/反向本来就不可能同时成立
            // （两端相距 L > 2×闸门），下面两行 if 只是兜底，正常走不到。
            bool reverse = DistanceCm(goal, cp.From) + 500f < DistanceCm(goal, cp.To);
            if (reverse && !reverseHit) reverse = false;
            if (!reverse && !directHit) reverse = true;
            // 贴合度（2026-10-25）：这一方向下"起点离线头多远 + 终点离线尾多远"，越小越贴。
            // 老口径是 `if (len < bestLen)`（取最短折线）——一条 12m 的线只要挨着，就能顶掉
            // 一条 300m、端点正好对得上的正路，短路线因此特别容易被错误地认下来。
            double fit = reverse
                ? DistanceCm(origin, cp.To) + DistanceCm(goal, cp.From)
                : DistanceCm(origin, cp.From) + DistanceCm(goal, cp.To);
            double len = cp.LenCm;
            bool better = fit < bestFit - 100.0                           // 贴合度差 1m 以上：比贴合
                       || (Math.Abs(fit - bestFit) <= 100.0 && len < bestLen);   // 贴合度打平：比长短
            if (better)
            {
                bestFit = fit;
                bestLen = len;
                best = cp;
                bestReverse = reverse;
            }
        }
        if (best == null || best.Points.Count < 2) return false;
        path = new List<FVector>(best.Points);
        if (bestReverse) path.Reverse();
        return true;
    }

    /// <summary>
    /// 接力点链匹配（2026-09-20）：起点/终点与数据条目两端 50m 内命中即启用（正向/反向）。
    /// 反向命中时把接力点序列反过来（从天真顶往下走）。
    /// </summary>
    static bool TryRelayRoute(FVector origin, FVector goal, out List<FVector> relays, out string note)
    {
        relays = new List<FVector>();
        note = "";
        foreach (var cp in _bundledPaths)
        {
            if (cp.Map != GameState.CurrentMapName) continue;
            if (cp.Relays.Count < 2) continue;
            bool reverse;
            if (EndpointHit(origin, cp.From) && EndpointHit(goal, cp.To))
                reverse = false;
            else if (EndpointHit(origin, cp.To) && EndpointHit(goal, cp.From))
            {
                if (cp.OneWay) continue;   // 单向路线（如六跳落差路）不反向复用（2026-09-26）
                reverse = true;
            }
            else
                continue;
            relays = new List<FVector>(cp.Relays);
            if (reverse) relays.Reverse();
            note = cp.Note;
            return true;
        }
        return false;
    }
}
