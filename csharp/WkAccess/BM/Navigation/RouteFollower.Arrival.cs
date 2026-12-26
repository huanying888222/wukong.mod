using WkAccess.A11y;
using WkAccess.A11yMod;

namespace WkAccess.BM.Navigation;

/// <summary>
/// 到达判断：依次处理临时落脚点、正式接力点、最终到达、高度/内置折线末点限制和路线尽头续航。
/// 进入时已经完成目标切换和重询；返回 false 表示本拍到此结束（已到达、已收尾或续航失败），
/// 返回 true 时把更新后的 near/walked/remaining/replanned 交回主流程继续做偏离和播报。
/// </summary>
internal static partial class RouteFollower
{
    /// <summary>
    /// 处理本拍的到达和路线尽头。<paramref name="near"/>/<paramref name="walked"/>/<paramref name="remaining"/>
    /// 在临时落脚或接力换段后会重新计算；<paramref name="replanned"/> 让同一拍跳过偏离检查。
    /// 各类到达的“中间点”“路线尽头”“真正目的地”判断互不代替。
    /// </summary>
    static bool HandleArrival(FVector pos, FollowSession session,
        ref int near, ref float walked, ref float remaining, ref bool replanned)
    {
        // 到达判断（2026-08-09 用户要求：精确走到目标坐标才算到）：
        // 只认"玩家到目标坐标（2D）<ArriveCm"——不再看剩余路径长度/路径尾部，
        // 截断路径（瓦片未加载）不再导致提前报"已到达"。
        // 2026-10-04 用户把 ArriveCm 从 8 米收紧到 3 米（见常量注释）。
        float goalDist = DistanceCm(pos, new FVector(_goalX, _goalY, _goalZ));
        // 接力落脚点到达（2026-09-19）：走到落脚点不算到达——把目标换回真目标再问一次路；
        // 问通了就接着走全程，问不通就再接力一段；连续没进展/到上限就收工（播"没有可走路径"）。
        if (_interimMode && goalDist < ArriveCm)
        {
            _interimHops++;
            float toFinal = DistanceCm(pos, new FVector(_finalX, _finalY, _finalZ));
            if (_interimHops > MaxInterimHops || toFinal > _interimBestCm - InterimProgressCm)
            {
                A11yLog.Warning($"[路线跟随] 接力收工（第{_interimHops}段，距{_targetName}还有 {toFinal / 100f:F0}m，无进展）");
                SpeakNoPath(pos, new FVector(_finalX, _finalY, _finalZ));
                FinishFollow(session);
                return false;
            }
            A11yLog.Info($"[路线跟随] 接力第{_interimHops}段落脚点到（距{_targetName}还有 {toFinal / 100f:F0}m），再问一次路");
            _interimMode = false;
            _goalX = _finalX; _goalY = _finalY; _goalZ = _finalZ;   // 换回真目标
            if (!ComputeRoute(pos, fromInterimArrival: true, reason: "接力到达"))
            {
                A11yLog.Warning("[路线跟随] 接力再问失败，停止");
                FinishFollow(session);
                return false;   // ComputeRoute 内部已播"没有可走路径"
            }
            if (!_interimMode)
                A11yTolk.Speak($"路通了，继续前往{_targetName}", interrupt: false);
            near = NearestIndex(pos);
            walked = _cumCm[near];
            remaining = _totalCm - walked;
            _endReplanCount = 0;
            _endReachedSpoken = false;
            _lastProgressM = (int)(remaining / (ProgressStepM * 100f)) * ProgressStepM;
            replanned = true;                     // 本轮跳过偏离检查（新路径以当前位置为起点）
        }
        // 接力改动过 _goal*（换回真目标或换到新落脚点）→ 距离重新算一次，
        // 否则会拿"旧落脚点"的近距离误报"已到达"（2026-09-19）
        goalDist = DistanceCm(pos, new FVector(_goalX, _goalY, _goalZ));
        // 纵向距离（2026-10-19）：上面那条是**平面**距离，叠层地图里"人在楼下、目标在楼上"也能算 0 ——
        // 下面到达判定必须同时看这一条，否则浮屠界/盘丝洞会报假到达（见 ArriveZCm 的注释）
        float goalZCm = Math.Abs(pos.Z - _goalZ);
        // 记下"到真目标多远"（接力模式取真目标），进 CG 时快照、CG 结束比对用（2026-09-19）
        _lastGoalDistCm = _interimMode
            ? DistanceCm(pos, new FVector(_finalX, _finalY, _finalZ))
            : goalDist;
        // 到达判断：接力点链放宽到 15m（接力点是怪物站位，不必踩正——踩正反而常常够不着）；
        // 剧情站可用 story.json 的 arriveRadius 覆盖默认半径（坐标压在过场触发盒正中时收紧，2026-09-29）
        float arriveCm = (_relayActive && !_interimMode)
            ? RelayArriveCm
            : (_arriveOverrideCm > 0f ? _arriveOverrideCm : ArriveCm);
        // 内置折线到达闸门（2026-09-27 若仙庵实测，详见 CacheArriveEndCm 注释）：本次导航用过内置折线、
        // 且折线末点就在目标 ArriveCm 内（这条路真走到目标脚下）→ 必须真的走到折线末点跟前才算到。
        // 注意盯的是 _cacheEndPt（折线末点），不是当前路径末点——末尾"截断续航"会把路径换成一小段
        // NavMesh 腿（终点=目标），盯当前路径末点等于只要求走到目标附近 4m，实测就会停在庙外 5~7m。
        bool cacheEndGate = _cacheRouteNarrow
            && DistanceCm(_cacheEndPt, new FVector(_goalX, _goalY, _goalZ)) < ArriveCm;
        float endPlanCm = cacheEndGate ? DistanceCm(pos, _cacheEndPt) : 0f;
        float endZCm = cacheEndGate ? Math.Abs(pos.Z - _cacheEndPt.Z) : 0f;
        bool endHit = cacheEndGate && endPlanCm < CacheArriveEndCm && endZCm < CacheArriveZCm;
        if (goalDist < arriveCm && goalZCm < ArriveZCm && (!cacheEndGate || endHit || goalDist < CacheArriveGoalCm))
        {
            // ── 接力点链：到了一个点就自动换下一个（2026-09-20 用户方案）──
            if (_relayActive && !_interimMode && _relayList != null && _relayList.Count > 0)
            {
                _relayIndex++;
                // 这一脚是"回路线"走完的（目标=链上最近点）→ 播"已回到路线"，不播"第N段到了"
                bool rejoined = _relayRejoinActive;
                _relayRejoinActive = false; _relayRejoinIdx = -1; _relayRejoinTries = 0;
                _relayLegBestCm = float.MaxValue;
                // 过程播报静音（2026-09-29 用户要求）：到达每个点／走完全链都只记日志，不出声。
                if (_relayIndex < _relayList.Count)
                {
                    if (rejoined)
                        A11yLog.Warning($"[接力点] 已回到路线（第 {_relayIndex}/{_relayList.Count} 个点），继续往下走");
                    else
                        A11yLog.Warning($"[接力点] 第 {_relayIndex}/{_relayList.Count} 个点到达，继续下一段");
                }
                else
                {
                    _relayActive = false;
                    _goalX = _relayFinalX; _goalY = _relayFinalY; _goalZ = _relayFinalZ;
                    A11yLog.Warning($"[接力点] {_relayList.Count} 个点全部走完，最后一段回真目标 {_targetName}");
                }
                if (!ComputeRoute(pos, reason: "接力点下一段"))
                {
                    A11yLog.Warning("[接力点] 下一段规划失败，停止");
                    FinishFollow(session);
                    return false;
                }
                replanned = true;   // 本轮跳过偏离检查（新路径以当前位置为起点）
                near = NearestIndex(pos);
                walked = _cumCm[near];
                remaining = _totalCm - walked;
                goalDist = DistanceCm(pos, new FVector(_goalX, _goalY, _goalZ));
                _lastGoalDistCm = _interimMode
                    ? DistanceCm(pos, new FVector(_finalX, _finalY, _finalZ))
                    : goalDist;
                _endReplanCount = 0;
                _endReachedSpoken = false;   // 换段后允许再播"已到路线尽头"
                _lastProgressM = (int)(remaining / (ProgressStepM * 100f)) * ProgressStepM;
            }
            else
            {
                // 目标本身就在入口处时，3m 到达闸门可能比 2.5m 提示窗先到。此时仍以本轮
                // 路线和当前位置判定一次：命中才在“已到达”之前说原文，不延长或改写到站逻辑。
                ProjectPolyline(_path, pos, out float terrainProgressCm, out _);
                TerrainHint.AfterNavigationUpdate(pos, _path, _cumCm, terrainProgressCm);
                // 排队式播报：不掐断"已抵达剧情点/已击败"等打勾播报（2026-08-09 吞播报修复）
                A11yTolk.Speak($"已到达{_targetName}", interrupt: false);
                // 到达点坐标（2026-09-27 诊断）：盘丝洞叠层图上核对"报到达的地方跟目标是不是同一层"
                A11yLog.Warning($"[路线跟随] 已到达 人=({pos.X:F0},{pos.Y:F0},{pos.Z:F0}) 目标=({_goalX:F0},{_goalY:F0},{_goalZ:F0}) 高差={(pos.Z - _goalZ) / 100f:F1}m" + (cacheEndGate ? $" 折线末点=({_cacheEndPt.X:F0},{_cacheEndPt.Y:F0},{_cacheEndPt.Z:F0}) 平面差={endPlanCm / 100f:F1}m" : ""));
                try { Arrived?.Invoke(_targetName); } catch { }
                FinishFollow(session);
                return false;
            }
        }
        // 内置折线末端闸门拦下了到达（2026-09-27）：本意是"提示一次就走完最后几米，别让人以为导航卡了"，
        // 2026-10-30 起这声提示已取消、只留日志（原因见下）；闸门本身不变，到达仍要走到折线末点跟前。
        // 2026-10-19：纵向闸门（ArriveZCm）拦下的到达也从这里播——两种拦法对用户是同一句话
        // 2026-10-30（用户实机反馈）：「到了长生大道，播完『还没到』紧接着就播『已到达』」——那一声是
        //   下面 cacheEnd 分支播的（00:50:01.485 日志「内置折线末端闸门 … 平面差 3.7m 高差 0.0m」，
        //   218ms 后 00:50:01.703 就「已到达」）。这个分支只在「离目标 <3m、但离折线末点 ≥3m」这条
        //   一两米的窄带里成立，人再走一步就过，播出来纯属噪音，**改成只记日志、不出声**。
        //   纵向闸门那一声（目标在你上方/下方 = 真上错层，浮屠界 66.1m 那次）保留：那是持续状态，
        //   不播的话人不知道「为什么死活不报到达」。
        else if (goalDist < arriveCm && !_cacheGateSpoke && (cacheEndGate || goalZCm >= ArriveZCm))
        {
            _cacheGateSpoke = true;
            if (goalZCm >= ArriveZCm)
            {
                // 平面已经贴到目标、但差着几十米高 = 人在楼上/楼下（浮屠界 09:18:43 实测 66.1m）
                string vdir = pos.Z > _goalZ ? "，目标在你下方" : "，目标在你上方";
                A11yLog.Warning($"[路线跟随] 到达纵向闸门：人=({pos.X:F0},{pos.Y:F0},{pos.Z:F0}) 目标=({_goalX:F0},{_goalY:F0},{_goalZ:F0}) 平面差 {goalDist / 100f:F1}m 高差 {goalZCm / 100f:F1}m（阈值 {ArriveZCm / 100f:F0}m），不报到达");
                A11yTolk.Speak($"还没到{_targetName}{vdir}，继续朝信标走", interrupt: false);
            }
            else
            {
                // 已经站在目标平面 3m 内、但离折线末点还差几步（2026-09-27 若仙庵那类"停在庙外 5~7m"
                // 的样本就是这条闸门拦下来的）。闸门继续拦到达，**但不再出声**（2026-10-30 见上）：
                // 人跟着信标再走一步就真到了，这里播一句只会和随后的「已到达」撞在一起。
                A11yLog.Warning($"[路线跟随] 内置折线末端闸门：人=({pos.X:F0},{pos.Y:F0},{pos.Z:F0}) 折线末点=({_cacheEndPt.X:F0},{_cacheEndPt.Y:F0},{_cacheEndPt.Z:F0}) 平面差 {endPlanCm / 100f:F1}m 高差 {endZCm / 100f:F1}m（目标 {goalDist / 100f:F0}m），到末点再报到达");
            }
        }
        // 路线走完但目标未到（截断路径）：自动续航（2026-08-15 实测：苍狼林林外约 200m 处
        // NavMesh 瓦片按玩家位置流式加载，超范围寻路被截断，玩家走到截断处需手动重开导航）。
        // 现改为：到达截断处自动重规划续航；重规划后若终点没有前进（瓦片仍未加载/目标不可达），
        // 连续 MaxEndReplans 次后退回原"已到路线尽头"提示（仍继续跟随，不中断方向引导）。
        // 路线尽头判定（2026-10-25 用户确认改法）：**人真的站到折线末点跟前**才算走完——
        // 平面 ≤ ArriveCm（3m）且高差 ≤ ArriveZCm（8m）。
        // 老口径是 `remaining < ArriveCm`，而 remaining = 总长 − **最近路径点**的累计里程，
        // "最近"是空间概念：末段一长（折线末段 23.8m／30.5m 的现在有好几条），人只要侧偏十几米、
        // 被打飞、或者掉下半个台阶，最近的点就变成末点，remaining 当场塌到 0 —— 于是"路线走完"提前
        // 几米到十几米触发。实测 2026-10-24 19:06（#141 一念壁→不白，全长 49.8m）：才走到 33m
        // 就判完，1.4 秒内连播三声「自动续航」，紧接「已到路线尽头，距目标 13m」，人卡在原地打转。
        // 改成空间判定后：站不到末点跟前就不算走完，续航/尽头播报只在真到末点时各响一次。
        if (DistanceCm(pos, _path[_path.Count - 1]) <= ArriveCm
            && Math.Abs(pos.Z - _path[_path.Count - 1].Z) <= ArriveZCm)
        {
            if (_endReplanCount < MaxEndReplans)
            {
                var goalV = new FVector(_goalX, _goalY, _goalZ);
                float oldEndGap = _path.Count > 0 ? DistanceCm(_path[_path.Count - 1], goalV) : float.MaxValue;
                _endReplanCount++;
                A11yTolk.Speak("自动续航", interrupt: true);

                // 自动转视角（2026-10-26 用户口径：「续航成功还是要及时转视角，失败了不准转」）：
                // 先静默退场、且这一次重规划不算恢复；等算完新终点再看有没有前进 5 米——
                // 前进 = 续航成功 → 当场接回镜头；没路/原地打转 → 镜头一直留在玩家手里。
                // 老版本把续航也算"路线重算=恢复"，走到截断处 1.4 秒内连甩三次镜头。
                AutoPath.NoteRouteTruncated();

                if (!ComputeRoute(pos, reason: "截断续航"))
                {
                    AutoPath.NoteTruncationContinued(false, oldEndGap / 100.0);   // 没路：不接回
                    A11yLog.Warning("[路线跟随] 截断续航重规划失败，停止");
                    FinishFollow(session);
                    return false;
                }
                near = NearestIndex(pos);
                walked = _cumCm[near];
                remaining = _totalCm - walked;
                float newEndGap = _path.Count > 0 ? DistanceCm(_path[_path.Count - 1], goalV) : float.MaxValue;
                bool endProgressed = newEndGap < oldEndGap - EndReplanProgressCm;
                if (endProgressed)
                    _endReplanCount = 0;   // 有进展：清零，允许下次截断再续航
                A11yLog.Warning($"[路线跟随] 截断续航: 终点距目标 {oldEndGap / 100f:F0}m -> {newEndGap / 100f:F0}m (count={_endReplanCount})");
                AutoPath.NoteTruncationContinued(endProgressed, newEndGap / 100.0);
                // 抑制续航后的立即进度播报（同初始起步，避免掐断"自动续航"语音）
                _lastProgressM = (int)(remaining / (ProgressStepM * 100f)) * ProgressStepM;
                replanned = true;   // 本轮跳过偏离检查（新路径以当前位置为起点）
            }
            else if (!_endReachedSpoken)
            {
                _endReachedSpoken = true;
                // 接力模式：goalDist 是到落脚点的距离，说给用户听要用真目标的距离（2026-09-19）
                // 接力点链（2026-09-20）：同理，要报"离天真顶还有多远"，不是离本段接力点
                float leftM = _relayActive
                    ? DistanceCm(pos, new FVector(_relayFinalX, _relayFinalY, _relayFinalZ)) / 100f
                    : (_interimMode
                        ? DistanceCm(pos, new FVector(_finalX, _finalY, _finalZ))
                        : goalDist) / 100f;
                A11yTolk.Speak($"已到路线尽头，距{_targetName}还有{leftM:F0}米，继续朝提示方向走", interrupt: true);
                A11yLog.Warning($"[路线跟随] 路径尽头但未到目标: 距目标 {leftM:F0}m（可能路径截断）");
                // 2026-10-26 崖边落差探测（CliffProbe）按用户要求**先撤下**（源码与恢复说明归档在
                // _backup\落差探测-CliffProbe-20261026\）。要用时把那两个文件放回来，这里补一句
                // `FThreading.RunOnGameThread(() => CliffProbe.Scan(pos, "路线尽头"));`，
                // 另见 ComputeRoute 截断分支里那处（搜索「崖边落差探测」）。
            }
        }
        return true;
    }
}
