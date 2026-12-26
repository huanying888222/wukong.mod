using WkAccess.A11y;
using WkAccess.A11yMod;

namespace WkAccess.BM.Navigation;

/// <summary>
/// 偏离判断：投影当前路线、判断是否换层、是否真的走偏、是否在向前赶路，以及重算后的等待。
/// 到达和接力由主流程先处理；这里返回本拍是否继续去桥面、节点和信标，并交回节点播报用的投影进度。
/// </summary>
internal static partial class RouteFollower
{
    // 弯道播报阈值 TurnAheadCm(15m)/TurnNowCm(3m) 已于 2026-10-03 随 AnnounceTurn 一起删除
    const float OffRouteCm = 1800f;                 // 偏离 18m 触发（2026-09-03 接大佬，原 40m）
    const int OffRouteConfirmMs = 3500;             // 偏离持续 3.5 秒才重规划（确认窗口，防误触发）
    const float OffRouteProgressGraceCm = 900f;     // 偏离期间路径进度前进 ≥9m 视为赶路，不算偏离
    static int _offRouteCount;              // 连续偏离次数（防重规划死循环）
    static long _offRouteSince;             // 偏离开始时间戳（0=未偏离；2026-09-03 接大佬确认窗口）
    static double _offRouteStartProgress;   // 偏离起始的路径进度 cm（用于 9 米前进容忍；按双精度保存）
    /// <summary>下一次允许跑的时刻（TickCount）：偏离重规划后的静默期用
    /// （原来那句 <c>Thread.Sleep(2000)</c>，现在换成时间闸，不占线程）。</summary>
    static long _nextStepAtMs;

    // ── 同层判定与换层重算（2026-10-24，用户转达的"先把高度查清楚再指路"落地第一、二步）──
    /// <summary>同层带（±3m）：路线点跟玩家高度差在这个范围内，才算"脚下这一层"的路段。
    /// <para><b>由来</b>（2026-10-24 04:08 浮屠界实测）：人在塔里上了一层，折线上"离他最近的点"落到了
    /// **楼下那层**——层高 33m，但楼下那截就在脚底下；他这一层往上走的那截虽然同层，却在一百多米外。
    /// 三维最近点选出来在**身后 6 米**，信标一路指后（日志 <c>接回最近点（在身后6m）</c>）。
    /// 毛病在于**「近」和「同层」不是一回事**：选点只看三维直线距离，上下叠着的图里必然挑错层。
    /// 现在三处选点（<see cref="NearestIndex"/> / <see cref="ProjectNearestPoint"/> /
    /// <see cref="ProjectPolyline"/>）先把不同层的路段从候选里剔掉，再比远近。</para>
    /// <para><b>为什么是 3m</b>：真到过点的实测高差是 0.03~1.6m（见 <see cref="ArriveZCm"/> 的注释），
    /// 再留出台阶和折线插值的余量；而盘丝洞/浮屠界的层间距是 10~33m——3m 挡得住上下层、放得过
    /// 同一层里的坡度起伏。</para></summary>
    const float FloorBandCm = 300f;

    /// <summary>换层重算的 Z 跳变阈值（5m）：单拍（200ms）内玩家高度变了这么多 = 掉下去/跳下去/被托上去，
    /// 脚下的路线已经不作数，当场重算，不等"偏离持续 3.5 秒"。平地上跳一下约 1.5m、爬 32° 的坡每拍
    /// 约 1.3m，都够不到 5m。</summary>
    const float FloorJumpCm = 500f;

    /// <summary>换层重算的高度门槛（5m）：同层投影落空、且最近那段跟自己差这么多高，才算"人真的在另一层"。
    /// 不只凭"落空"就重算，是因为 NavMesh 把起点吸附到网格上、人站在矮台/箱子上时，同层带也可能落空
    /// （那种落差一般只有一两米）。盘丝洞/浮屠界的层间距是 10~33m，5m 只放真换层进来。</summary>
    const float FloorDriftCm = 500f;

    /// <summary>换层重算的节流：冷却 3 秒 + 一轮导航最多 3 次（两条闸门防"重算完还是找不到同层"时每拍都算）。
    /// 一旦回到正常的同层状态，<see cref="_floorReplanCount"/> 清零、重新计数。</summary>
    const int FloorReplanCooldownMs = 3000;
    const int MaxFloorReplans = 3;
    static int _floorReplanCount;
    static long _floorReplanTick;
    /// <summary>上一拍的玩家高度（单拍 Z 跳变的判据；没在导航时是 NaN）。</summary>
    static float _lastTickZ = float.NaN;

    enum GroundState { Unknown, Airborne, Grounded }

    // 和坐标共用一次游戏线程取样。JumpMoving 由游戏跳跃组件的起跳、结束事件维护，
    // IsFalling 也覆盖没有按跳跃键就跌落的情形。飞行等特殊移动不能直接当成落地。
    static GroundState ReadGroundState(APawn player)
    {
        try
        {
            if (player is not ACharacter character) return GroundState.Unknown;
            var movement = character.CharacterMovement;
            if (movement == null || movement.IsDestroyed) return GroundState.Unknown;
            if (movement.IsFalling() || BGUFunctionLibraryCS.BGUHasUnitState(player, EBGUUnitState.JumpMoving))
                return GroundState.Airborne;
            return movement.IsMovingOnGround() ? GroundState.Grounded : GroundState.Unknown;
        }
        catch (Exception ex)
        {
            FailureLog.Report("导航", "路线跟随", "读取跳跃状态", ex, "保留原有地面判断");
            return GroundState.Unknown;
        }
    }

    struct LandingGuard
    {
        const int StableMs = 500;
        int? _lastAir;
        int? _groundSince;

        internal void InterruptGroundContact() => _groundSince = null;

        internal bool Wait(GroundState state, int now)
        {
            if (state == GroundState.Airborne)
            {
                _lastAir = now;
                _groundSince = null;
                return true;
            }
            if (!_lastAir.HasValue) return false;
            if (state == GroundState.Grounded)
            {
                _groundSince ??= now;
                if (unchecked((uint)(now - _groundSince.Value)) < StableMs) return true;
            }
            else
            {
                // 短暂读空不能算连续站稳。若换成无地面状态的角色，避免永久关掉换层判断。
                _groundSince = null;
                if (unchecked((uint)(now - _lastAir.Value)) < 1000) return true;
            }
            this = default;
            return false;
        }
    }

    enum DeviationTickResult
    {
        Continue,
        Stop,
    }

    /// <summary>
    /// 偏离判断（2026-09-03 接大佬确认窗口）：离路线 >18m 先不慌——持续 3.5 秒且没在前进才算偏离。
    /// 前进容忍：偏离期间路径进度又前进 ≥9m 说明在赶路/抄近道，不算偏离。连续 3 次才停；刚切换目标本轮跳过。
    /// <para>2026-09-08 重写：距离改"到路线的垂直投影距离"、进度改"沿路投影进度"——稀疏内置路线
    /// （寺门↔劫波/寺门↔入口，长直段无中间点）走路段中点时距最近顶点 >18m，旧"距最近点"
    /// 判定把正常走路误判成偏离，每 3.5 秒重规划一次（实测"走反了↔回头"横跳的另一半根因）。</para>
    /// <para>调用前外层已经确认本拍有有效位置，并且完成了到达、接力等前序分支。
    /// 返回 <see cref="DeviationTickResult.Stop"/> 表示这一拍到此结束；返回 Continue 时把唯一一次投影的
    /// <paramref name="projWalked"/> 交给节点提示。</para>
    /// </summary>
    static DeviationTickResult HandleDeviation(FVector pos, float prevZ, bool replanned, bool waitForLanding,
        FollowSession session, out float projWalked)
    {
        ProjectPolyline(_path, pos, out projWalked, out float projOff, out bool noSameFloor, out float projZGap, out int projSegment);

        // 仍更新进度、信标和转向。空中的偏移不计入连续走偏时间，也不消耗换层次数。
        if (waitForLanding)
        {
            _offRouteSince = 0L;
            return DeviationTickResult.Continue;
        }

        // ── 换层闸门（2026-10-24）──
        // 两条触发，都是"脚下的路线已经不作数了"：
        //   ① 同层投影落空（noSameFloor）、且最近那段差 ≥5m（FloorDriftCm）——人换了一层
        //      （上楼走的是别的楼梯/从旁边跳上去/掉到下一层），离得最近的那段在另一层；
        //   ② 单拍 Z 跳 ≥5m：掉下去了/被托上去了/被传送了，路线同样作废。
        // 以前这两种都得等「偏离 18m 持续 3.5 秒」才重算；这 3.5 秒里信标一直在指楼下那截
        // （浮屠界 04:08 实录：接回点落到楼下、播"在身后 6 米"）。现在当场重问一次。
        // 节流：3 秒冷却 + 一轮导航最多 3 次，回到正常同层就清零（防"算完还是找不到同层"每拍重算）。
        bool zJump = !float.IsNaN(prevZ) && Math.Abs(pos.Z - prevZ) >= FloorJumpCm;
        bool floorLost = noSameFloor && projZGap >= FloorDriftCm;
        if (!replanned && (floorLost || zJump)
            && _floorReplanCount < MaxFloorReplans
            && Environment.TickCount - _floorReplanTick >= FloorReplanCooldownMs)
        {
            _floorReplanCount++;
            _floorReplanTick = Environment.TickCount;
            if (_floorReplanCount == 1) A11yTolk.Speak("换了一层，重新找路", interrupt: true);   // 第二次起静默，只记日志
            A11yLog.Warning($"[路线跟随] 换层重算（第 {_floorReplanCount}/{MaxFloorReplans} 次）："
                            + (zJump
                                ? $"人 z 单拍跳 {Math.Abs(pos.Z - prevZ) / 100f:F1}m（掉下去/被托上去）"
                                : $"折线上没有同层路段（±{FloorBandCm / 100f:F0}m），最近那段差 {projZGap / 100f:F1}m 高")
                            + $"，人=({pos.X:F0},{pos.Y:F0},{pos.Z:F0})");
            if (ComputeRoute(pos, reason: "换层重算"))
            {
                _offRouteSince = 0L;
                _offRouteStartProgress = 0d;
                _offRouteCount = 0;
                _endReplanCount = 0;
                // 800ms 静默：别跟刚播的「沿内置路线行走」抢耳朵（原来是偏离重规划后的 2 秒静默）
                _nextStepAtMs = Environment.TickCount + 800;
            }
            else
            {
                A11yLog.Warning("[路线跟随] 换层重算失败（NavMesh 无路径），保持原路线继续跟随");
            }
            return DeviationTickResult.Stop;   // 这一拍收工，下一拍按新路线再看
        }
        // 回到正常同层：计数复位（下次真换层还能重算 3 次）
        if (!floorLost && !zJump) { _floorReplanCount = 0; }

        if (!replanned && projOff > OffRouteCm)
        {
            // 2026-12-23 B1.6：只把偏离进度的计算与存储提升到双精度；候选段选择仍沿用原投影。
            double offRouteProgressCm = PreciseProgressAt(_path, projSegment, pos);
            // 首次触发：记录偏离开始时刻 + 起始进度
            if (_offRouteSince == 0L)
            {
                _offRouteSince = Environment.TickCount;
                _offRouteStartProgress = offRouteProgressCm;
            }
            // 前进容忍：偏离期间路径进度前进 ≥9m → 清零，当没偏过
            // 两个累计里程各有投影、前缀相加的舍入，再相减时可能少几个末位。
            // 仅补较大里程的 4 个双精度相对间距，20 万厘米时不足 2e-10 厘米。
            double roundoff = 4d * 2.2204460492503131e-16 * Math.Max(offRouteProgressCm, _offRouteStartProgress);
            if (offRouteProgressCm - _offRouteStartProgress + roundoff >= OffRouteProgressGraceCm)
            {
                _offRouteSince = 0L;
                _offRouteCount = 0;
                return DeviationTickResult.Stop;   // 2026-10-12 §4.2：原 continue —— 这一拍收工，下一拍再看
            }
            // 确认窗口：持续不足 3.5 秒 → 继续观察，不重规划
            if (Environment.TickCount - _offRouteSince < OffRouteConfirmMs)
            {
                return DeviationTickResult.Stop;   // 2026-10-12 §4.2：原 Thread.Sleep(100) + continue —— 下一拍（200ms 后）再看
            }
            // 确认偏离 → 重规划
            _offRouteCount++;
            if (_offRouteCount >= 3)
            {
                A11yTolk.Speak("当前位置离路线太远，无法导航，请返回道路上再试", true);
                A11yLog.Warning("[路线跟随] 连续偏离 3 次，停止跟随");
                FinishFollow(session); return DeviationTickResult.Stop;
            }
            // 内置路线续接（2026-09-29）：人还在这条内置折线的管辖里（本次导航用过折线、目标没换）
            // → 由 ComputeRoute 播报"带你回到路线上最近的点…"，这里别先叠一句"正在重新规划"。
            bool toCache = CacheRejoinApplies(pos, new FVector(_goalX, _goalY, _goalZ));
            if (!toCache) A11yTolk.Speak("已偏离路线，正在重新规划", true);
            if (!ComputeRoute(pos, reason: toCache ? "偏离回到内置路线" : "偏离重规划"))
            {
                A11yLog.Warning("[路线跟随] 重规划失败，停止");
                FinishFollow(session); return DeviationTickResult.Stop;
            }
            _offRouteSince = 0L;
            _offRouteStartProgress = 0d;
            _endReplanCount = 0;   // 偏离重规划=全新路线，截断续航计数清零
            _nextStepAtMs = Environment.TickCount + 2000;   // 2026-10-12 §4.2：原 Thread.Sleep(2000) 的静默期（时间闸，不占线程）
            return DeviationTickResult.Stop;   // 2026-10-12 §4.2：原 continue —— 这一拍收工，下一拍再看
        }
        // 未偏离：清空偏离状态
        _offRouteSince = 0L;
        _offRouteStartProgress = 0d;
        _offRouteCount = 0;
        return DeviationTickResult.Continue;
    }

    /// <summary>
    /// 沿路投影（2026-09-08 重写偏离判定）：玩家位置向折线作垂直投影，输出 沿路进度 progressCm
    /// （落点距路径首端的累计距离）与 偏离量 offCm。
    /// 稀疏内置路线（寺门↔入口这类几百米长直段没有中间点）下，走路段中点时"距最近顶点"就
    /// 会超过 18m——旧判定把正常走路误判成偏离，每 3.5 秒重规划一次，判定必须用投影。
    /// <para><b>2026-10-19 改三维</b>（原来只有 2D）：浮屠界「下层→上层」那条 1168m 螺旋里，同一平面位置
    /// 上下叠着两段（相差 33.6m），2D 投影会挑中另一层的那一段——实测 09:15:23 起开始走、才 35 秒就报
    /// <c>「到点播报（第 87/121 点，沿线 843m）」</c>，而同一时刻 <c>「进度: 剩余1100m」</c>（NearestIndex 是
    /// 三维的，只走了 68m）。两个口径打架，播出来的方位是"另一层那段路"的方位 → 玩家照着走就是撞墙。
    /// 三维之后同一平面位置的上下两层靠 Z 分开（同 <see cref="NearestIndex"/> 2026-09-26 那次改动）。</para>
    /// </summary>
    static void ProjectPolyline(List<FVector> path, FVector pos, out float progressCm, out float offCm)
    {
        ProjectPolylineCore(path, pos, 0f, out progressCm, out offCm, out _, out _);
    }

    /// <summary>同层版沿路投影（2026-10-24）：先只让同层（±<see cref="FloorBandCm"/>）的路段参与比远近；
    /// 一段同层都没有时退回全路径最近（保持老口径的偏离判定不会失灵），并置
    /// <paramref name="noSameFloor"/> = 人换了一层、<paramref name="zGapCm"/> = 最近那段差多少高。
    /// 调用方（<see cref="FollowStep"/>）拿它触发"当场重算"，不再等偏离 3.5 秒。
    /// <para>为什么进度也要按同层算：<c>projWalked</c> 是"到点播报/进度播报"的里程口径，挑到楼下那截
    /// 会凭空跨过几十上百个点（2026-10-19 实测两个口径打架：一个报 843m、一个报 68m）。</para></summary>
    static void ProjectPolyline(List<FVector> path, FVector pos, out float progressCm, out float offCm,
                                out bool noSameFloor, out float zGapCm, out int segIdx)
    {
        noSameFloor = !ProjectPolylineCore(path, pos, FloorBandCm, out progressCm, out offCm, out zGapCm, out segIdx);
        if (noSameFloor) ProjectPolylineCore(path, pos, 0f, out progressCm, out offCm, out zGapCm, out segIdx);
    }

    /// <summary>沿已选中的段重算双精度进度。只算里程，不重新选段、不改路线长度或节点口径。</summary>
    static double PreciseProgressAt(List<FVector> path, int segIdx, FVector pos)
    {
        if (path == null || segIdx < 0 || segIdx >= path.Count - 1) return 0d;
        double before = 0d;
        for (int i = 0; i < segIdx; i++)
        {
            double dx = (double)path[i + 1].X - path[i].X;
            double dy = (double)path[i + 1].Y - path[i].Y;
            before += Math.Sqrt(dx * dx + dy * dy);
        }
        double ax = (double)path[segIdx + 1].X - path[segIdx].X;
        double ay = (double)path[segIdx + 1].Y - path[segIdx].Y;
        double len2 = ax * ax + ay * ay;
        if (len2 <= 0.01) return before;
        // 直接用点积除以段长得到厘米，避免先除长度平方再乘长度引入第二次舍入。
        double dot = ((double)pos.X - path[segIdx].X) * ax + ((double)pos.Y - path[segIdx].Y) * ay;
        if (dot <= 0d) return before;
        double len = Math.Sqrt(len2);
        return before + (dot >= len2 ? len : dot / len);
    }

    /// <summary>沿路投影核心：bandCm &gt; 0 时只让同层（插值后高差 ≤bandCm）的路段参与；
    /// 返回 false = 没有任何路段可用（band 下没找到，调用方自己决定要不要退回全路径）。
    /// <paramref name="zGapCm"/> = 选中那段投影点跟玩家差多少高（band 命中时 ≤bandCm，退回全路径时
    /// 就是"另一层差多高"）。</summary>
    static bool ProjectPolylineCore(List<FVector> path, FVector pos, float bandCm,
                                    out float progressCm, out float offCm, out float zGapCm, out int segIdx)
    {
        progressCm = 0f;
        offCm = 0f;
        zGapCm = 0f;
        segIdx = -1;
        if (path == null || path.Count < 2) return false;
        float bestOff = float.MaxValue;
        float bestZGap = 0f;
        float segStart = 0f;
        for (int i = 0; i + 1 < path.Count; i++)
        {
            float ax = path[i + 1].X - path[i].X, ay = path[i + 1].Y - path[i].Y;
            float len2 = ax * ax + ay * ay;
            float segLen = len2 > 0f ? (float)Math.Sqrt(len2) : 0f;
            float t = 0f;
            if (len2 > 0.01f)
            {
                t = ((pos.X - path[i].X) * ax + (pos.Y - path[i].Y) * ay) / len2;
                if (t < 0f) t = 0f;
                else if (t > 1f) t = 1f;
            }
            float fx = path[i].X + ax * t, fy = path[i].Y + ay * t;
            float fz = path[i].Z + (path[i + 1].Z - path[i].Z) * t;
            if (bandCm > 0f && Math.Abs(fz - pos.Z) > bandCm)
            {
                segStart += segLen;
                continue;   // 不同层：不参战（里程照常累加，别把后面的段位错位）
            }
            float dx = pos.X - fx, dy = pos.Y - fy, dz = pos.Z - fz;
            float d = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (d < bestOff)
            {
                bestOff = d;
                bestZGap = Math.Abs(dz);
                progressCm = segStart + segLen * t;
                segIdx = i;
            }
            segStart += segLen;
        }
        if (bestOff == float.MaxValue) { progressCm = 0f; offCm = 0f; return false; }
        offCm = bestOff;
        zGapCm = bestZGap;
        return true;
    }
}
