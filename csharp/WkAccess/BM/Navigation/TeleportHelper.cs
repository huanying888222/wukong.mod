using System.Diagnostics;
using System.Threading.Tasks;
using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.BM.Battle;

namespace WkAccess.BM.Navigation;

/// <summary>一次传送的明确结果：成功、失败、无法确认，或被新操作/热重载取代。</summary>
public enum TeleportResult
{
    /// <summary>角色存在、位置可读、水平距离和高度差都在允许范围内。</summary>
    ConfirmedArrived,
    /// <summary>移动接口报错，或明确确认没有移动到目标附近。</summary>
    Failed,
    /// <summary>角色消失、位置读取异常或目标状态无法确认。</summary>
    Unconfirmed,
    /// <summary>已被新传送或热重载取代，旧任务安静退出。</summary>
    Superseded,
}

/// <summary>
/// 传送执行（2026-08-18 初版，2026-08-19 加"落地核验+自动重试"）：
/// 复刻游戏原生传送的体验（探针实测：游戏传送 = 坐标瞬间跳变 + 黑屏/读条仪式感）。
/// 盲人视角的"仪式感"用语音+停顿模拟，且停顿放在"咻之后"——
/// 恰好符合游戏真实加载逻辑：角色先到新坐标，场景才以新位置为中心流式加载。
///
/// 流程：播"正在前往XX" → 约 0.8s 后坐标瞬移（BGUSetActorLocation，游戏官方封装，同图有效）
///      → 落地核验（2026-08-19：瞬移后确认玩家真离开原地，没走就自动补踢，最多3次）
///      → 静置约 1.8s → 播"已到达XX" → 交给 NavMenu 解除导航。
/// 2026-10-20 起**怪物传送**是另一条更短的线：不预载、不等那 0.8s，按下就搬人；
/// "已到达"也只等 400ms（用户实机反馈"秒传了、可播报姗姗来迟"），且不念"正在前往"。
///
/// 2026-12-21（第二阶段第 2 项）：移动和到达播报合并成一条结果链；
/// 只有角色存在、位置可读、最终位置对"最后一次实际落点"的水平距离和高度差都在阈值内，
/// 才播报到达并执行出发时保存的导航清理动作。失败、无法确认、被新传送取代时都不清理导航。
/// 每次 StartTeleport 生成新的操作编号；旧任务在每个关键动作前核对编号，发现失效就安静结束。
/// 2026-09-24 落点统一（用户要求"所有传送都改交互点锚点"）：
///   ① 落点计算收到本类里做（原先只有锁定点传送走锚点、剧情站点传送走固定 2 米偏移）：
///      目标带交互数据（土地庙/宝箱/门/机关/NPC…）→ 一律用游戏自己的交互锚点，
///      Z 取锚点高度；拿不到交互数据的（Boss/怪/纯坐标）才退回调用方给的固定偏移（见 offsetCm）。
///      起因（用户实测）：浮屠界-上层站点用"重生点坐标 + 固定 2 米偏移"，人落在平台外，
///      0.5 秒就比落点低 3.6 米、当场摔 420 血，再往下掉到锚点下方 13 米；
///      同一处改走锚点落点就稳稳站在地板上（日志 09-24 02:16 vs 02:17）。
///   ② 落空保护：锚点落点靠"锚点高度=地板高度"这个假设，一旦核验时发现人已掉到落点下方
///      FallCm 以上，就判定那块是空的 → 分两种收拾（2026-09-29 分开）：
///        非活体（土地庙等）：改用"目标原点 + 0 偏移"重踢（土地庙的目标原点就是游戏的重生点，最保险）；
///        活体（怪/Boss）：**它的目标原点就是它自己的身体**，踢过去就是卡在它身上
///        （2026-09-29 蟋蟀击杀点实锤）→ 改成"同一个落点 XY、顺着已经掉到的高度往下钉"。
///   ③ 落点距离/方向由游戏自己的配置算（见 InteractLanding）：够得着距离用
///      InteractDistance、方向优先取"玩家来向那一侧"，不合格才落到物件正前方。
///
/// 2026-09-24 晚：**撤掉"落点微调"机制**（用户要求："不要那个挪移的机制了，就先用着游戏自带的算法"）。
/// 原机制是落地后拿游戏的最佳交互目标当裁判、没提示就绕着锚点换 5 个站位把人"站"出提示。
/// 撤掉的原因（实机 + 日志）：同一落点三次结果不一样（没提示/没提示/有提示），
/// "没提示"那两次提示都在落定 1~2 秒后自己弹了出来——主要矛盾是"落定瞬间还在下落/翻滚、
/// 游戏按规则不给交互"，不是落点错；这时换站位纯属白挪，还把人挪到别处，
/// 用户体感就是"挪了好几次还要自己找"。现在只保留：按游戏配置算好的落点 + 落地后自动转向。
///
/// 2026-10-03 晚（用户拍板）：**入口加"传送预加载"**——传送先在目的地放一个游戏自己的流送源，
/// 让那个点附近的地面先加载出来，再走下面的搬人节奏，落地之后源再留 2 秒才撤。
/// 依据是当天 5 轮"传送预加载探针"的实机数据（放源真能把 4 公里外的那一片地拉起来，而撤源会把它卸回去）。
/// **2026-10-10 用户改了口径**：不再"远距才预载、近距跳过"——"距离近"不等于"地在那儿"（10-10 两次传
/// `1004 黑风洞崖岸前`，直线 232 / 262 米，跳过预载后摔穿虚空），现在**每条传送都放源**，
/// 距离只用来决定"至少等多久"：近距离至少 2 秒、越远越久、最多 8 秒。实现与全部参数见
/// <see cref="TeleportPreloader"/>；预载不可用时（游戏接口缺失/放源失败/异常）会静默退回原来的传送。
/// </summary>
public static partial class TeleportHelper
{
    const int PreDelayMs = 800;     // "正在前往" → 第一次坐标瞬移（模拟过场开始）
    const int PostDelayMs = 1800;   // 坐标就位 → 最终到达核验（场景加载 + 落地稳定）
    /// <summary>怪物传送首轮核验/播报的目标延时（2026-10-20 用户实机反馈："怪物秒传了，但我都把怪物打死了，
    /// 播报才姗姗来迟"）。怪物传送本来就不预载、不跨区，1.8 秒只是在拖播报；
    /// 400 毫秒够第一跳落地（搬人任务在下一帧执行），又不会让人先砍两刀才听见。
    /// 现在这个值只决定首轮核验和正常到达的节奏，不再让另一条任务按时间直接报成功。</summary>
    const int MonsterArriveDelayMs = 400;
    const int VerifyGapMs = 500;    // 每次瞬移后核验落地的间隔（2026-08-19）
    /// <summary>到达判定的水平误差（2026-12-21 按正常样本核对）：历史正常传送样本水平误差
    /// 0.5~5.79 米；这里沿用路线到达闸门已有的 8 米，并保留约 2.2 米余量。失败样本 79/120 米会被拒绝。</summary>
    const double ArriveHorizontalM = 8.0;
    /// <summary>到达判定的高度差误差（2026-12-21 按正常样本核对）：历史正常到达高度差最大约 1.9 米；
    /// 这里沿用路线端点高度差闸门已有的 5 米，并保留超过 3 米余量。30 米高度差会被拒绝。</summary>
    const double ArriveVerticalM = 5.0;
    const double FallCm = 250;      // 人已掉到落点下方 ≥ 此值 = 锚点落点悬空，改保底落点重踢（2026-09-24）

    static readonly object _gate = new();
    static long _operation;
    static volatile bool _alive = true;

    /// <summary>mod 初始化/热重载时调用（静态字段复用必须复位，2026-08-18）。
    /// 同时作废旧程序集留下的操作编号，避免旧任务在新实例启动后继续执行。</summary>
    public static void SetAlive()
    {
        lock (_gate)
        {
            _alive = true;
            _operation++;
        }
    }

    /// <summary>mod 卸载时调用：后续延迟任务放弃执行（防残留播报/清导航，2026-08-18）。
    /// 也作废当前操作编号，不能只靠 _alive：旧任务可能在热重载后看到 _alive=true。</summary>
    public static void Stop()
    {
        lock (_gate)
        {
            _alive = false;
            _operation++;
        }
    }

    /// <summary>
    /// 执行一次传送（调用方已确认同图+已解析坐标；游戏线程）。
    /// 完成后由结果链决定播报与清理；只有 ConfirmedArrived 才执行本次导航清理。
    /// interactTarget（2026-09-19 加，2026-09-24 起要求所有入口都传）：
    ///   ① 落点：它带交互数据就用游戏自己的交互锚点 + 游戏配置算落点（见类注释 ①，统一后的主路径）；
    ///   ② 朝向：落地后自动转向它的交互点（游戏要求"人在它正面 90° 内"才给交互提示，盲人没法自己转）。
    /// offsetCm：只在"拿不到交互锚点"时生效的固定偏移（默认 2 米；活体敌人由调用方给 2 米）。
    /// monsterTeleport（2026-10-20 用户拍板）：**怪物传送专用**——
    ///   ① 不放流送源、不预载（用户原话："我既然扫到了怪物，就说明它在我附近，大概率不需要预加载"）；
    ///   ② 连"正在前往"后的那 0.8 秒停顿也省掉，按下就搬人（"直接传送"）；
    ///   ③ 落点固定 2 米（调用方 offsetCm 给 200，见 NavMenu.LockedTargetOffsetCm）；
    ///   ④ 不念"正在前往"，"已到达"只等 400ms（<see cref="MonsterArriveDelayMs"/>）——
    ///      2026-10-20 实机反馈"秒传了，可我都把怪打死了播报才来"。
    /// 其余传送（剧情站/宝箱/交互物）一个字不变：照样预载、照样 0.8 秒。
    /// 道理：预载是给"跨区传送"防摔虚空用的（2026-09-30 / 10-03 实录），战斗中的怪物就在同一片
    /// 已加载的地面上，那 2 秒纯属白等——2026-10-20 用户实机抱怨"传送要等两秒"就是它。
    /// liveTarget（2026-11-08 加）：只是"这是个活体"的标记，管的是**落点与落空兜底**怎么算
    /// （活体不许贴到"锚点=它身体"的位置、悬空时钉在落点正下方而不是踢进它身体里），
    /// 与"要不要预载、要不要等"（monsterTeleport）**解耦**。第六章蟋蟀击杀点就是这种：
    /// 它是活体、身上带血条，但同时也是**交互点**（有交互数据、单独摆了交互锚点），
    /// 必须像宝箱一样先加载再搬人（调用方传 monsterTeleport=false + liveTarget=true）。
    /// </summary>
    public static void StartTeleport(string name, float x, float y, float z, float offsetCm = 200f,
                                    AActor? interactTarget = null, bool monsterTeleport = false,
                                    bool liveTarget = false)
    {
        long operation;
        lock (_gate) operation = ++_operation;

        var session = new Session
        {
            Operation = operation,
            Name = name,
            TargetX = x, TargetY = y, TargetZ = z,
            LandX = x, LandY = y, LandZ = z,
            OffsetCm = offsetCm,
            InteractTarget = interactTarget,
            MonsterTeleport = monsterTeleport,
            LiveTarget = liveTarget,
        };

        try
        {
            A11yLog.Info($"[传送] 操作#{operation} 开始: {name} @ ({x:F0},{y:F0},{z:F0})");

            // 先确认现场角色和位置；这一步失败时仍让编号立即失效，并给出未确认提示。
            var initial = ReadPawnOnGameThread(operation);
            if (initial.State == PawnReadState.Stale)
            {
                CheckCurrent(operation, "开始传送");
                return;
            }
            if (initial.State != PawnReadState.Ok)
            {
                CompleteFailure(session, TeleportResult.Unconfirmed, initial.Detail);
                return;
            }

            float landX = x, landY = y, landZ = z;
            bool anchorLanding = false;
            float offset = offsetCm;
            bool liveEnemy = monsterTeleport || liveTarget || offsetCm >= 400f;
            try
            {
                if (interactTarget != null && !interactTarget.IsDestroyed &&
                    InteractLanding.TryComputeLanding(interactTarget, initial.Position, liveEnemy, out var landingPt, out var diag))
                {
                    landX = landingPt.X; landY = landingPt.Y; landZ = landingPt.Z;
                    offset = 0f;
                    anchorLanding = true;
                    A11yLog.Info($"[传送] 操作#{operation} 交互落点: {name} {diag}");
                }
            }
            catch (Exception ex) { A11yLog.Warning($"[传送] 交互落点计算失败: {ex.Message}"); }

            session.LandX = landX; session.LandY = landY; session.LandZ = landZ;
            session.AnchorLanding = anchorLanding;
            session.OffsetCm = offset;

            // 预加载（2026-10-03 用户拍板；2026-10-10 改成"每条传送都预载"）：
            // 先在目的地放一个游戏自己的流送源、把那个点附近的地面加载出来，
            // 再按下面的节奏搬人；落地之后源再多留一会儿才撤（撤早了目的地那几块地会被卸回去）。
            // 返回 null = 读现场异常，本次不预载（放源失败返回的是"已完成的任务"：马上搬人，
            // 并由预载那边念"正在前往"）→ 一切照旧，包含下面那句"正在前往"。
            // 怪物传送例外（2026-10-20）：不放源、不等，见方法注释。
            Task? preload = null;
            if (!monsterTeleport)
            {
                if (!CheckCurrent(operation, "预加载前")) return;
                preload = TeleportPreloader.Arm(name, x, y, z);
                session.Preloaded = preload != null;
            }
            int preDelay = monsterTeleport ? 0 : PreDelayMs;
            if (!CheckCurrent(operation, "预加载后")) return;

            A11yLog.Info($"[传送] 操作#{operation} 落点: {name} @ ({landX:F0},{landY:F0},{landZ:F0}) "
                         + $"偏移{offset / 100.0:F1}米"
                         + (anchorLanding ? "（交互锚点）" : "")
                         + $"；水平阈值{ArriveHorizontalM:F1}米 高度差阈值{ArriveVerticalM:F1}米");

            // 预载时"正在前往XX"由 TeleportPreloader 在"可以搬人"的那一刻念（免得玩家干等几秒听不到动静）。
            // 怪物传送（2026-10-20）：**这句不念**——它是秒传，紧接着就是"已到达"，两句抢断式开口撞在一起
            // 只会听见半句"正在前往…"被掐掉；直接等对应延时核验后报结果更干净。
            if (!session.Preloaded && !monsterTeleport) Speak($"正在前往{name}");

            // 只有一条结果链：等待预载 → 等待延时 → 搬人/核验/补踢 → 最终核验 → 成功或失败。
            _ = Task.Run(() => RunTeleportAsync(session, preload, preDelay));
        }
        catch (Exception ex)
        {
            A11yLog.Error($"[传送] 操作#{operation} 启动异常: {ex.GetType().Name}: {ex.Message}");
            CompleteFailure(session, TeleportResult.Failed, "传送启动异常");
        }
    }

    static async Task RunTeleportAsync(Session s, Task? preload, int preDelayMs)
    {
        try
        {
            if (preload != null) await preload.ConfigureAwait(false);
            if (!CheckCurrent(s.Operation, "等待预加载后")) return;

            if (preDelayMs > 0) await Task.Delay(preDelayMs).ConfigureAwait(false);
            if (!CheckCurrent(s.Operation, "等待延时后")) return;

            var before = ReadPawnOnGameThread(s.Operation);
            if (!EnsureReadable(s, before, "读取传送前位置")) return;
            s.HaveBefore = true;
            s.BeforeX = before.Position.X;
            s.BeforeY = before.Position.Y;

            // 第一次移动的落点：锚点落点（调用前已算好）；没有交互锚点才退回固定偏移——
            // 沿"目标→玩家传送前位置"方向退 offset 米，避免与目标（宝箱/交互物/怪物）重叠导致贴脸无法交互。
            // 方向取"目标→玩家"，落在玩家来向一侧（2026-08-31；2026-09-19 起偏移由调用方给值）。
            s.ExpectedX = s.LandX;
            s.ExpectedY = s.LandY;
            s.ExpectedZ = s.LandZ;
            if (!s.AnchorLanding)
            {
                double odx = s.BeforeX - s.TargetX, ody = s.BeforeY - s.TargetY;
                double olen = Math.Sqrt(odx * odx + ody * ody);
                if (olen > 1.0)
                {
                    double ok = s.OffsetCm / olen;
                    s.ExpectedX = s.TargetX + odx * ok;
                    s.ExpectedY = s.TargetY + ody * ok;
                    s.ExpectedZ = s.TargetZ;
                }
            }
            s.BaseLandX = s.ExpectedX;
            s.BaseLandY = s.ExpectedY;
            s.BaseLandZ = s.ExpectedZ;

            var elapsed = Stopwatch.StartNew();
            int arrivalWaitMs = s.MonsterTeleport ? MonsterArriveDelayMs : PostDelayMs;
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                if (!CheckCurrent(s.Operation, $"第{attempt}次移动前")) return;

                // 落点悬空后的保底（2026-09-24；2026-09-29 按"活体/非活体"分开）：
                //   非活体（土地庙等）：改用"目标原点 + 0 偏移"——土地庙的目标原点就是游戏
                //     自己的重生点（最保险），交互物也一直是这么兜的（原行为不变）。
                //   活体（怪/Boss）：**它的目标原点就是它自己的身体**，踢过去 = 钻进它怀里
                //     （2026-09-29 蟋蟀击杀点 12:11 卡模实锤：人落在距目标 0 米、动不了）。
                //     改成"同一个落点 XY、顺着已经掉到的高度往下钉"——人最后停在落点正下方
                //     能站的地方，离怪远、不会再卡；三次都没钉住就随它落，不再动它。
                bool useSafe = s.FallDetected && s.AnchorLanding && !s.LiveEnemy;
                bool useGround = s.FallDetected && s.AnchorLanding && s.LiveEnemy && s.FallZValid;
                float sx = useGround ? (float)s.BaseLandX : (useSafe ? s.TargetX : (float)s.BaseLandX);
                float sy = useGround ? (float)s.BaseLandY : (useSafe ? s.TargetY : (float)s.BaseLandY);
                float sz = useGround ? (float)s.FallZ : (useSafe ? s.TargetZ : (float)s.BaseLandZ);
                s.ExpectedX = sx;
                s.ExpectedY = sy;
                s.ExpectedZ = sz;
                s.Attempts = attempt;

                var move = DoSet(s, sx, sy, sz, attempt);
                if (move.Stale)
                {
                    CheckCurrent(s.Operation, $"第{attempt}次移动前");
                    return;
                }
                if (move.PawnMissing)
                {
                    CompleteFailure(s, TeleportResult.Unconfirmed, "移动前角色不存在或已销毁");
                    return;
                }
                if (move.Exception)
                    A11yLog.Warning($"[传送] 操作#{s.Operation} 第{attempt}次移动接口异常: {move.Detail}");

                int gap = attempt == 1 ? Math.Min(VerifyGapMs, arrivalWaitMs) : VerifyGapMs;
                await Task.Delay(gap).ConfigureAwait(false);
                if (!CheckCurrent(s.Operation, $"第{attempt}次移动后等待")) return;

                var current = ReadPawnOnGameThread(s.Operation);
                if (!EnsureReadable(s, current, $"第{attempt}次落地核验")) return;
                var check = Evaluate(s, current.Position);
                LogLanding(s, attempt, current.Position, check);

                if (check.Falling)
                {
                    s.FallDetected = true;
                    s.FallZ = current.Position.Z;
                    s.FallZValid = true;
                    A11yLog.Warning($"[传送] 操作#{s.Operation} 落点悬空: {s.Name} 已掉到落点下方"
                                    + $"{-check.VerticalM:F1}米，改用{(s.LiveEnemy ? "落点正下方" : "目标原点")}重踢#{attempt + 1}");
                    continue;
                }
                if (IsArrived(check)) break;
                if (attempt < 3)
                    A11yLog.Info($"[传送] 操作#{s.Operation} 第{attempt}次瞬移未到达"
                                 + $"（距实际落点{check.HorizontalM:F1}米，高度差{check.VerticalM:F1}米），自动补踢#{attempt + 1}");
            }

            // 保留原节奏：普通传送约在第一次移动后 1.8 秒、怪物约在 0.4 秒做最终核验。
            // 只有最终位置仍满足阈值才成功；时间到本身从来不是成功条件。
            int remaining = arrivalWaitMs - (int)elapsed.ElapsedMilliseconds;
            if (remaining > 0)
            {
                await Task.Delay(remaining).ConfigureAwait(false);
                if (!CheckCurrent(s.Operation, "最终核验前")) return;
            }
            if (!CheckCurrent(s.Operation, "最终核验前")) return;

            var finalRead = ReadPawnOnGameThread(s.Operation);
            if (!EnsureReadable(s, finalRead, "最终核验")) return;
            var finalCheck = Evaluate(s, finalRead.Position);
            LogFinal(s, finalRead.Position, finalCheck);

            if (finalCheck.Falling)
            {
                CompleteFailure(s, TeleportResult.Failed, "最终位置仍在实际落点下方超过落空阈值");
                return;
            }
            if (!IsArrived(finalCheck))
            {
                CompleteFailure(s, TeleportResult.Failed,
                    $"最终位置未到达实际落点（水平 {finalCheck.HorizontalM:F1} 米，高度差 {finalCheck.VerticalM:F1} 米）");
                return;
            }

            CompleteConfirmed(s, finalRead.Position, finalCheck);
        }
        catch (Exception ex)
        {
            if (!s.Decided)
            {
                A11yLog.Error($"[传送] 操作#{s.Operation} 任务异常: {ex.GetType().Name}: {ex.Message}");
                CompleteFailure(s, TeleportResult.Unconfirmed, "传送任务异常");
            }
            else
            {
                A11yLog.Error($"[传送] 操作#{s.Operation} 结果处理异常: {ex.GetType().Name}: {ex.Message}");
            }
        }
    }

    sealed class Session
    {
        public long Operation;
        public readonly System.Action ClearNavigation = NavMenu.CaptureTeleportCleanup();
        public string Name = "";
        public float TargetX, TargetY, TargetZ;
        public float LandX, LandY, LandZ;
        public float OffsetCm;
        public AActor? InteractTarget;
        public bool MonsterTeleport;
        public bool LiveTarget;
        public bool AnchorLanding;
        public bool Preloaded;
        public bool FallDetected;
        public double FallZ;
        public bool FallZValid;
        public bool HaveBefore;
        public double BeforeX, BeforeY;
        public double ExpectedX, ExpectedY, ExpectedZ;
        public double BaseLandX, BaseLandY, BaseLandZ;
        public int Attempts;
        public bool Decided;
        /// <summary>AD659-61：主动扫描直传规划的朝向点；null=旧入口仍由 InteractTarget 决定。</summary>
        public FVector? ScanFacing = null; // 普通传送沿用原朝向，仅扫描传送填入目标位置。
        public bool LiveEnemy => MonsterTeleport || LiveTarget || OffsetCm >= 400f;
    }

    sealed class PawnRead
    {
        public PawnReadState State;
        public FVector Position;
        public string Detail = "";
    }

    enum PawnReadState
    {
        Ok,
        Missing,
        Destroyed,
        ReadFailed,
        Stale,
        ThreadFailed,
    }

    static bool IsCurrent(long operation)
        => _alive && System.Threading.Volatile.Read(ref _operation) == operation;

    static bool CheckCurrent(long operation, string phase)
    {
        if (IsCurrent(operation)) return true;
        A11yLog.Info($"[传送] 操作#{operation} 结果=Superseded（{phase}，旧任务丢弃）");
        return false;
    }

    static bool EnsureReadable(Session s, PawnRead read, string phase)
    {
        if (read.State == PawnReadState.Stale)
        {
            CheckCurrent(s.Operation, phase);
            return false;
        }
        if (read.State != PawnReadState.Ok)
        {
            CompleteFailure(s, TeleportResult.Unconfirmed, read.Detail);
            return false;
        }
        return true;
    }

    /// <summary>在游戏线程读角色位置。操作编号在游戏线程内再次核对；新传送一启动，旧任务不能再读取或引用旧位置。</summary>
    static PawnRead ReadPawnOnGameThread(long operation)
    {
        var result = new PawnRead { State = PawnReadState.Stale, Detail = "操作已失效" };
        try
        {
            FThreading.RunOnGameThread(() =>
            {
                lock (_gate)
                {
                    if (!IsCurrent(operation))
                    {
                        result.State = PawnReadState.Stale;
                        result.Detail = "读取角色位置前操作已被取代";
                        return;
                    }
                    var p = WkUtils.GetControlledPawn();
                    if (p == null)
                    {
                        result.State = PawnReadState.Missing;
                        result.Detail = "角色对象为空";
                        return;
                    }
                    if (p.IsDestroyed)
                    {
                        result.State = PawnReadState.Destroyed;
                        result.Detail = "角色对象已销毁";
                        return;
                    }
                    try
                    {
                        result.Position = p.GetActorLocation();
                        result.State = PawnReadState.Ok;
                    }
                    catch (Exception ex)
                    {
                        result.State = PawnReadState.ReadFailed;
                        result.Detail = "读取角色位置异常：" + ex.Message;
                    }
                }
            });
        }
        catch (Exception ex)
        {
            result.State = PawnReadState.ThreadFailed;
            result.Detail = "跳游戏线程读取角色位置失败：" + ex.Message;
        }
        return result;
    }

    static MoveAttemptResult DoSet(Session s, float x, float y, float z, int attempt)
    {
        var result = new MoveAttemptResult { TargetX = x, TargetY = y, TargetZ = z };
        try
        {
            FThreading.RunOnGameThread(() =>
            {
                lock (_gate)
                {
                    if (!IsCurrent(s.Operation))
                    {
                        result.Stale = true;
                        return;
                    }
                    var p = WkUtils.GetControlledPawn();
                    if (p == null || p.IsDestroyed)
                    {
                        result.PawnMissing = true;
                        return;
                    }
                    try
                    {
                        b1.BGUFuncLibActorTransformCS.BGUSetActorLocation(
                            p, new FVector(x, y, z), false, true, false, false);
                        result.Called = true;
                    }
                    catch (Exception ex)
                    {
                        result.Exception = true;
                        result.Detail = ex.Message;
                        return;
                    }
                    try
                    {
                        result.Position = p.GetActorLocation();
                        result.PositionRead = true;
                    }
                    catch (Exception ex)
                    {
                        result.Detail = "移动后读取当前位置失败：" + ex.Message;
                    }
                }
            });
        }
        catch (Exception ex)
        {
            result.Exception = true;
            result.Detail = "跳游戏线程移动失败：" + ex.Message;
        }

        if (result.Stale)
        {
            CheckCurrent(s.Operation, $"第{attempt}次移动前");
            return result;
        }
        if (result.Called)
        {
            A11yLog.Info($"[传送] 瞬移#{attempt}: {s.Name} 操作#{s.Operation} 目标=({x:F0},{y:F0},{z:F0})"
                         + (result.PositionRead ? $" 当前={Text(result.Position)}" : "（移动后未读取到当前位置）"));
        }
        if (result.Exception)
            A11yLog.Error($"[传送] 操作#{s.Operation} 坐标就位异常: {result.Detail}");
        if (result.PawnMissing)
            A11yLog.Warning($"[传送] 操作#{s.Operation} 移动前角色不存在或已销毁");
        return result;
    }

    sealed class MoveAttemptResult
    {
        public float TargetX, TargetY, TargetZ;
        public bool Stale;
        public bool PawnMissing;
        public bool Called;
        public bool Exception;
        public bool PositionRead;
        public FVector Position;
        public string Detail = "";
    }

    sealed class ArrivalCheck
    {
        public double HorizontalM;
        public double VerticalM;
        public double MovedM;
        public bool Falling;
    }

    static ArrivalCheck Evaluate(Session s, FVector pos)
    {
        double dx = pos.X - s.ExpectedX, dy = pos.Y - s.ExpectedY;
        double moved = 0;
        if (s.HaveBefore)
        {
            double mx = pos.X - s.BeforeX, my = pos.Y - s.BeforeY;
            moved = Math.Sqrt(mx * mx + my * my) / 100.0;
        }
        var check = new ArrivalCheck
        {
            HorizontalM = Math.Sqrt(dx * dx + dy * dy) / 100.0,
            VerticalM = (pos.Z - s.ExpectedZ) / 100.0,
            MovedM = moved,
            Falling = s.AnchorLanding && (pos.Z - s.ExpectedZ) < -FallCm,
        };
        return check;
    }

    static bool IsArrived(ArrivalCheck check)
        => !check.Falling
           && check.HorizontalM <= ArriveHorizontalM
           && Math.Abs(check.VerticalM) <= ArriveVerticalM;

    static void LogLanding(Session s, int attempt, FVector pos, ArrivalCheck check)
    {
        string text = $"[传送] 落地核验: {s.Name} 操作#{s.Operation} 第{attempt}次 @ {Text(pos)}"
                      + $" 距实际落点{check.HorizontalM:F2}米 高度差{check.VerticalM:F2}米 离原位{check.MovedM:F2}米"
                      + (check.Falling ? " 落点悬空" : IsArrived(check) ? " 到达" : " 未到达");
        if (check.Falling) A11yLog.Warning(text);
        else A11yLog.Info(text);
    }

    static void LogFinal(Session s, FVector pos, ArrivalCheck check)
    {
        double dx = pos.X - s.TargetX, dy = pos.Y - s.TargetY;
        double targetDist = Math.Sqrt(dx * dx + dy * dy) / 100.0;
        string text = $"[传送] 到达核验: {s.Name} 操作#{s.Operation} @ {Text(pos)}"
                      + $" 距实际落点{check.HorizontalM:F2}米 高度差{check.VerticalM:F2}米"
                      + $" 距原始目标{targetDist:F0}米 离原位{check.MovedM:F2}米"
                      + (IsArrived(check) ? " 已确认到达" : " 未确认到达");
        if (IsArrived(check)) A11yLog.Info(text);
        else A11yLog.Warning(text);
    }

    /// <summary>只有确认到达才进入这里：播报、转向、补报提示、清理导航、释放预加载。全部在当前操作仍有效时执行。</summary>
    static void CompleteConfirmed(Session s, FVector pos, ArrivalCheck check)
    {
        try
        {
            FThreading.RunOnGameThread(() => CompleteConfirmedOnGameThread(s, pos, check));
        }
        catch (Exception ex)
        {
            A11yLog.Error($"[传送] 操作#{s.Operation} 到达收尾失败: {ex.GetType().Name}: {ex.Message}");
        }
    }

    static void CompleteConfirmedOnGameThread(Session s, FVector pos, ArrivalCheck check)
    {
        lock (_gate)
        {
            if (s.Decided) return;
            if (!IsCurrent(s.Operation))
            {
                A11yLog.Info($"[传送] 操作#{s.Operation} 结果=Superseded（最终播报前，旧任务丢弃）");
                return;
            }
            s.Decided = true;

            double dx = pos.X - s.TargetX, dy = pos.Y - s.TargetY;
            double targetDist = Math.Sqrt(dx * dx + dy * dy) / 100.0;
            string arrival = targetDist < 80
                ? $"已到达{s.Name}"
                : $"已到达{s.Name}，距离目标{Math.Max(0, (int)targetDist)}米";

            // 指向目标的空间"叮"（2026-08-31）：落点偏移后盲人听声找目标
            try
            {
                if (SpatialBeep.IsReady && targetDist < 100)
                {
                    var target = new FVector(s.TargetX, s.TargetY, s.TargetZ);
                    double az = EnvironmentScanner.RecalcAzimuth(target);
                    NavMenu.PlayNearBeep(target, az, targetDist);
                }
            }
            catch (Exception ex) { A11yLog.Warning($"[传送] 到达空间提示异常: {ex.Message}"); }

            // 交互目标（2026-09-19）：落地后把镜头/角色转向交互点——游戏的交互提示要求
            // "你在它正面 90° 内"，盲人没法自己转；实测（06:00 日志）不转就没有提示、转了提示就出来。
            // 只转向、不播报交互范围状态（2026-09-19 用户要求：只要精准传送，不要一堆播报）。
            try
            {
                if (s.ScanFacing.HasValue)
                    FaceScanTarget(pos, s.ScanFacing.Value);
                else if (s.InteractTarget != null && !s.InteractTarget.IsDestroyed)
                    FaceInteractTarget(s.InteractTarget);
            }
            catch (Exception ex) { A11yLog.Warning($"[传送] 到达转向异常: {ex.Message}"); }

            A11yLog.Info($"[传送] 操作#{s.Operation} 结果=ConfirmedArrived：{s.Name}"
                         + $" 距实际落点{check.HorizontalM:F2}米 高度差{check.VerticalM:F2}米");
            FailureLog.Recover("传送", "传送", "到达确认", "已确认到达");
            try { Speak(arrival); }
            catch (Exception ex) { A11yLog.Error($"[传送] 到达播报异常: {ex.Message}"); }

            // 传送途中弹过的交互提示会被这句"已到达"抢断——到达之后再补报一遍
            // （走排队线，接在这句后面念，见 InteractMonitor.ForceReannounce）。
            try { InteractMonitor.ForceReannounce(); }
            catch (Exception ex) { A11yLog.Warning($"[传送] 交互提示补报异常: {ex.Message}"); }

            // 清理导航/锁定/确认态只能在确认到达之后，并且只能由当前操作执行。
            try { s.ClearNavigation(); }
            catch (Exception ex) { A11yLog.Warning($"[传送] 到达清理异常: {ex.Message}"); }

            try
            {
                if (s.Preloaded) TeleportPreloader.ReleaseAfterArrival();
            }
            catch (Exception ex) { A11yLog.Warning($"[传送] 释放预加载异常: {ex.Message}"); }
        }
    }

    /// <summary>失败/未确认也只在当前操作仍有效时播报，且一律不执行到达清理。</summary>
    static void CompleteFailure(Session s, TeleportResult result, string reason)
    {
        try
        {
            FThreading.RunOnGameThread(() => CompleteFailureOnGameThread(s, result, reason));
        }
        catch (Exception ex)
        {
            A11yLog.Error($"[传送] 操作#{s.Operation} 失败收尾异常: {ex.GetType().Name}: {ex.Message}");
        }
    }

    static void CompleteFailureOnGameThread(Session s, TeleportResult result, string reason)
    {
        lock (_gate)
        {
            if (s.Decided) return;
            if (!IsCurrent(s.Operation))
            {
                A11yLog.Info($"[传送] 操作#{s.Operation} 结果=Superseded（{reason}前，旧任务丢弃）");
                return;
            }
            s.Decided = true;
            A11yLog.Warning($"[传送] 操作#{s.Operation} 结果={result}：{reason}");
            FailureLog.ReportCode("传送", "传送", "到达确认", result.ToString(),
                result == TeleportResult.Unconfirmed ? "提示无法确认位置，保留导航" : "提示传送失败，保留导航");
            Speak(result == TeleportResult.Unconfirmed ? "无法确认位置，导航保留" : "传送失败，导航保留");
            try
            {
                if (s.Preloaded) TeleportPreloader.ReleaseAfterArrival();
            }
            catch (Exception ex) { A11yLog.Warning($"[传送] 释放预加载异常: {ex.Message}"); }
        }
    }

    static string Text(FVector p) => $"({p.X:F0},{p.Y:F0},{p.Z:F0})";

    /// <summary>把镜头/角色转过去正面朝向交互点（2026-09-19）。
    /// 依据：游戏挑交互目标时要求"玩家正面与目标夹角 ≤90°"（BPS_PlayerInteractComp.GetBestInteractiveActor，
    /// 除非该交互物设了 IgnorePlayerOrientation）；站在它旁边但背对它 → 游戏压根不选它 → 没有交互提示。
    /// 只改 yaw，俯仰角保持玩家原样；拿不到控制器/锚点就静默跳过（不影响落点与到达播报）。</summary>
    /// <summary>AD659-61：按扫描落点规划出的朝向点转角色与镜头；只用于新的已锁扫描直传。</summary>
    static bool FaceScanTarget(FVector from, FVector target)
    {
        try
        {
            var pawn = WkUtils.GetControlledPawn();
            var ctrl = WkUtils.GetPlayerController();
            if (pawn == null || pawn.IsDestroyed || ctrl == null) return false;
            double dx = target.X - from.X, dy = target.Y - from.Y;
            if (dx * dx + dy * dy < 1) return false;
            float yaw = (float)(Math.Atan2(dy, dx) * 180 / Math.PI);
            pawn.SetActorRotation(new FRotator(0, yaw, 0), true);
            var cur = ctrl.GetControlRotation();
            ctrl.SetControlRotation(new FRotator(cur.Pitch, yaw, 0f));
            A11yLog.Info($"[传送] 已按扫描落点转向（yaw={yaw:F1}）");
            return true;
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[传送] 扫描落点转向异常: {ex.Message}");
            return false;
        }
    }

    static bool FaceInteractTarget(AActor target)
    {
        try
        {
            if (!InteractLanding.TryGetFacingYaw(target, out float yaw)) return false;
            var ctrl = WkUtils.GetPlayerController();
            if (ctrl == null) return false;
            var cur = ctrl.GetControlRotation();
            ctrl.SetControlRotation(new FRotator(cur.Pitch, yaw, 0f));
            A11yLog.Info($"[传送] 已转向交互点（yaw={yaw:F1}）");
            return true;
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[传送] 转向交互点失败: {ex.Message}");
            return false;
        }
    }

    static void Speak(string text)
    {
        try { A11yTolk.Speak(text, interrupt: true); }
        catch (Exception ex) { A11yLog.Error($"[传送] 播报异常: {ex.Message}"); }
    }
}
