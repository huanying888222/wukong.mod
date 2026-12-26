using System;
using System.Collections.Generic;
using System.Threading;
using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.A11yMod;
using WkAccess.BM.UI;

namespace WkAccess.BM.Navigation;

/// <summary>
/// 导航运行状态：会话身份、运行控制、目标切换、剧情暂停恢复、旧任务失效和统一清理。
/// 首次起步在投递前建立身份；运行中切换目标复用会话并请求重算；停止、到达和起步失败各有自己的清理边界。
/// </summary>
internal static partial class RouteFollower
{
    static volatile bool _running;
    /// <summary>本次导航的会话令牌（<b>2026-10-12 性能改造 §4.2</b>：原来这里是"跟随线程"这个引用，
    /// 用来判"我是否还是当前路线线程"——线程撤了，改由令牌认：<c>Stop</c>/<c>StopIfOwner</c>/新导航
    /// 把它清成 null 或换成新对象，旧的那一拍自己安静退场，杜绝双份播报/双份解锁。
    /// <b>2026-12-23（第四阶段第 2 项整改第一批 E3.4）</b>：令牌改在 StartFollowTo 的全新起步
    /// 分支、投递 FollowMain 之前建立，不再等首次算路成功才建——这样排队中的旧 FollowMain 也能
    /// 认出"这次起步已经作废"，不会在 Stop 之后或新导航 B 启动之后重新寻路、播报、登记任务。</summary>
    sealed class FollowSession
    {
        // 只在 Lock 内读写。排队时仍可合并目标，已经开始取角色/寻路时必须另起一次。
        internal bool Starting;
        internal LandingGuard Landing;
    }
    static volatile FollowSession? _session;

    // 起步在游戏线程同步执行。接力、备用、规划都经 ComputePathOnly 询问引擎。
    // 嵌套启动 B 时暂存 A，B 返回后恢复 A 的身份，绝不能借用此刻全局的 B 身份。
    [ThreadStatic] static FollowSession? _startupCall;
    [ThreadStatic] static FollowSession? _stepCall;
    /// <summary>这一拍在游戏每帧泵上的登记项（随会话起、随会话收）。</summary>
    static GameFrameTick.Entry? _tickEntry;
    /// <summary>剧情 CG 期间是否已挂起（原来是跟随循环里的局部变量 <c>cgPaused</c>，现改成跨拍字段）。</summary>
    static bool _cgPaused;
    static volatile bool _stop;   // 2026-08-11：volatile——跟随线程无锁读、游戏线程锁内写，防热重载/停止时序读到旧值
    static object? _owner;                  // 导航发起者（NavMenu 锁槽引用）：解锁时只停自己发起的导航
    const float CgStoryMoveCm = 10000f;      // CG 结束时比 CG 开始时远 100m 以上 = 剧情把玩家挪走了
    static float _lastGoalDistCm = -1f;      // 上一轮"到目标（接力模式=真目标）"的距离
    static float _cgStartDistCm = -1f;       // 进 CG 那一刻的距离（CG 结束比对用）

    /// <summary>导航被自动收工（不是到达、也不是玩家手动解锁）。参数=原因，仅供日志/上层记账。
    /// 目前只有一种：剧情 CG 把玩家挪到别处（2026-09-19 王灵官打完后 CG 送到下一站）。</summary>
    public static event Action<string>? AutoStopped;

    /// <summary>是否正在跟随中（任务引导等入口防重复触发用）。</summary>
    public static bool IsFollowing => _running;

    /// <summary>当前导航发起者（NavMenu 锁槽引用；系统导航已移除 2026-08-11）。</summary>
    public static object? CurrentOwner => _owner;

    /// <summary>
    /// 把目标相关的运行状态集中清掉。运行中切换目标复用会话但请求重算；全新起步使用新会话。
    /// 在 Lock 内调用。发起人和到达半径由调用方设置；全新起步和切目标保留各自的写入次序。
    /// </summary>
    static void ResetForNewDestination(string name, float goalX, float goalY, float goalZ,
        FVector? backup, bool switching)
    {
        TerrainHint.Reset();   // 新目标/重开即新的一次靠近过程，旧账不跨路线继承。
        // 切目标复用正在运行的任务，立即清换层记录。全新起步等 FollowMain 成功登记前再清。
        if (switching)
        {
            if (_session != null) _session.Landing = default;
            _floorReplanCount = 0;
            _floorReplanTick = 0L;
            _lastTickZ = float.NaN;
        }
        _targetName = name;
        _goalX = goalX; _goalY = goalY; _goalZ = goalZ;
        _backupGoal = backup;
        if (switching)
        {
            _needReplan = true;
        }
        else
        {
            // IsFollowing 和 RequestRepath 在锁外读 _running，保留拆分前的设置时机。
            _running = true;
            _stop = false;
        }
        _offRouteCount = 0;
        _offRouteSince = 0L;
        _offRouteStartProgress = 0d;
        _endReachedSpoken = false;
        _endReplanCount = 0;
        if (!switching) _needReplan = false;
        _interimMode = false;   // 新目标：接力状态清零（2026-09-19）
        _interimHops = 0;
        _interimBestCm = float.MaxValue;
        _relayActive = false; _relayList = null; _relayIndex = 0; _relayLastIndex = -1; _relaySameLegCount = 0;   // 接力点链清零（2026-09-20）
        _relayRejoinActive = false; _relayRejoinIdx = -1; _relayRejoinTries = 0; _relayLegBestCm = float.MaxValue;   // 回路线状态清零（2026-09-20）
        _cachePath = null; _cacheGoal = default;   // 内置折线续接状态清零（2026-09-29）
        // 2026-12-23 第二批：新目标不能继承旧目标的待消费重询、等待闸或内置末端闸门。
        // 同一目标的重询/续航/换层不走这里，仍保留各自原有的等待与末端保护。
        _needRepath = false;
        _repathSilent = false;
        _nextStepAtMs = 0;
        _cacheRouteNarrow = false;
        _cacheEndPt = default;
        _cacheGateSpoke = false;
        _lastGoalDistCm = -1f;
        _cgStartDistCm = -1f;
        _finalX = goalX; _finalY = goalY; _finalZ = goalZ;
    }

    /// <summary>以指定目标启动路线跟随（左键/右键/剧情锁定调用）：完整跟随循环（弯道/进度/偏离/到达）。
    /// owner = 导航发起者（锁槽引用），解锁对应锁槽时只有 owner 匹配才会停导航（互不误伤）。
    /// backup = 备用坐标（可选）：主坐标（Boss 实测活动区，水面/崖下）NavMesh 不可达时重试用（2026-08-14）。
    /// arriveRadiusM = 本站到达半径覆盖（米，0=默认 ArriveCm 的 3 米）：剧情站的坐标压在过场触发盒正中时收紧它，
    /// 免得"已到达"落在盒子外面、人停下却触发不了剧情（2026-09-29 铁球路，见 _arriveOverrideCm）。
    /// 导航进行中再次调用 = 切换目标（2026-08-09 修复"只停不启"：写入新坐标+插重规划旗子，
    /// 跟随线程下一轮检测到即重新寻路，不断线不重启线程）。</summary>
    public static void StartFollowTo(string name, float goalX, float goalY, float goalZ, object? owner = null, FVector? backup = null, float arriveRadiusM = 0f)
    {
        // 2026-10-27：告诉自动转视角"新的一段导航开始了"——它据此结算"锁怪待 Tab"那道闸
        // （只管锁怪那一段：换成锁建筑/交互物/剧情站的导航时，镜头该跟信标就跟）。
        AutoPath.OnNavigationStarting();
        float arriveOverride = arriveRadiusM > 0f ? arriveRadiusM * 100f : 0f;
        bool startFollow = false;   // 2026-10-12 §4.2：FollowMain 现在当拍跑，必须"出锁再叫"（见方法尾）
        FollowSession? startSession = null;   // 2026-12-23 E3.4：全新起步的身份，投递前就在锁内建立
        lock (Lock)
        {
            _owner = owner;
            _arriveOverrideCm = arriveOverride;
            _narrowDirectionPending = true;
            if (_running)
            {
                // 起步回调还在排队时可合并目标，已登记的跟随可在下一拍重算。
                // 唯独起步已经执行、尚未登记时不能复用旧身份，否则旧结果会覆盖新目标。
                if (_stop || _session?.Starting == true)
                {
                    _stop = false;
                    _running = false;
                }
                else
                {
                    // 切目标复用跟随任务，但旧高度、换层次数和冷却都只属于上一条路线。
                    ResetForNewDestination(name, goalX, goalY, goalZ, backup, switching: true);
                    // 复用跟随任务时也须立刻撤销旧锚点，避免下一次重算前还向旧目标偏航。
                    if (!_cgPaused) NavigationBeacon.ResetRoute(); // 剧情已挂起，等角色恢复后统一重置
                    A11yLog.Info($"[路线跟随] 导航中切换目标: {name}");
                    return;
                }
            }
            ResetForNewDestination(name, goalX, goalY, goalZ, backup, switching: false);
            NavigationBeacon.ResetRoute();   // 声呐信标：全新路线重置锚点（2026-09-03）
            // 2026-12-23 E3.4：本次会话从全新起步就成立。FollowMain 还没执行就被 Stop、匹配的
            // StopIfOwner、卸载或另一条全新导航取代时，它会在锁内发现令牌已换，一个字都不做。
            // 只在"全新起步"分支创建；运行中的目标切换仍复用原会话（见上面的提前返回）。
            // 若还有上一轮没摘掉的节拍，先摘掉——否则它下一拍会读成这条新会话，出现两份跟随。
            if (_tickEntry != null)
            {
                GameFrameTick.Unregister(_tickEntry);
                _tickEntry = null;
            }
            _session = new FollowSession();
            startSession = _session;
            // 2026-10-12 性能改造 §4.2：不再起跟随线程——起步（首次寻路 + 起步播报）照旧一次性做完，
            // 之后的"每 200ms 一拍"登记到游戏每帧泵上（见 FollowMain 末尾与 FollowStep）。
            // ⚠ 必须出了这把锁再叫：FollowMain 里有 FThreading.RunOnGameThread（不在游戏线程时会等
            // 游戏线程），而它自己的收尾路径要拿同一把锁——持锁等 = 死锁。
            startFollow = true;
        }
        if (startFollow)
        {
            var session = startSession!;
            try
            {
                FThreading.RunOnGameThread(() => FollowMain(session));
            }
            catch (Exception ex)
            {
                // 2026-12-23 A1.8：投递本身失败也不能留下本次起步的运行标记、会话或发起人。
                A11yLog.Error($"[路线跟随] 起步投递异常: {ex}");
                FailStartup(session);
            }
        }
    }

    /// <summary>玩家主动向当前目标重新询问一次路线（2026-09-16 用户要求，触发方式：导航中双击左摇杆）。
    /// 由来：盘丝洞上下交错，NavMesh 实时寻路经常在落差口/未加载瓦片处截断，静态中继点又不可靠，
    /// 改为把"重新问一次路"交给玩家自己掌握时机。
    /// 与自动"截断续航"的区别：不受 MaxEndReplans 限制、失败也不中断导航，只播报一句结果。</summary>
    public static void RequestRepath()
    {
        if (!_running)
        {
            A11yTolk.Speak("未在导航中", true);
            return;
        }
        _needRepath = true;
        _repathSilent = false;   // 玩家自己按的：永远要出声（防被 CG 恢复留下的静默标记吞掉播报）
        A11yLog.Info("[路线跟随] 玩家主动重询路线（左摇杆双击）");
        // 2026-10-27：锁怪（非原生）之后"镜头先不动、等你按 Tab"的那道闸，唯一的出口就在这一下。
        // 只管"玩家按的"这一条——CG 结束那种静默自动重询是内部直接置 _needRepath，不走这里。
        AutoPath.OnPlayerRequestedRepath();
    }

    /// <summary>仅当导航由该发起者开启时才停止（锁槽解锁专用：长按哪里解锁就只停哪里的导航，不误停别人的）。</summary>
    public static void StopIfOwner(object? owner)
    {
        lock (Lock)
        {
            if (owner == null || !_running || !ReferenceEquals(_owner, owner)) return;
            TerrainHint.Reset();
            _stop = true;
            _running = false;
            _session = null;   // 2026-10-12 §4.2：作废这一拍（原 _thread = null）
            GameFrameTick.Unregister(_tickEntry);
            _tickEntry = null;
            _owner = null;
            _backupGoal = null;   // 备用坐标一次性（2026-08-14）
            // 声呐信标：只挂起本次路线，绝不动 Ctrl+A 总开关（2026-09-18 修复）。
            // NavigationBeacon.Stop() 内部就是 SetEnabled(false)——那是总开关，不是"停这一条路线"。
            // 手动解除导航（长按解锁/传送到达/交互物自动解锁）全走这里，于是总开关被悄悄关掉，
            // 下次发起导航 Update() 直接因 !_enabled 返回：叮声再也不响，只能再按一次 Ctrl+A 才回来。
            // 到达目标是线程自然收尾、走下面的 SuspendRoute()，所以"自动到达没事、手动解除出事"。
            NavigationBeacon.SuspendRoute();
            A11yLog.Debug("[路线跟随] 按发起者停止导航");
        }
    }

    /// <summary>停止路线跟随（mod 卸载/重载时调用，防止线程残留继续播报）。</summary>
    public static void Stop()
    {
        lock (Lock)
        {
            TerrainHint.Reset();
            _stop = true;
            _running = false;
            _session = null;   // 2026-10-12 §4.2：作废这一拍（原 _thread = null）
            GameFrameTick.Unregister(_tickEntry);
            _tickEntry = null;
            _owner = null;
            _backupGoal = null;   // 备用坐标一次性（2026-08-14）
            NavigationBeacon.SuspendRoute();   // 同上：路线级停止只挂起，不动 Ctrl+A 总开关（2026-09-18）
            // （mod 卸载/重载时 ModMain.DeInit 紧接着会调 NavigationBeacon.Stop() 关总开关，这里不必也不该代替它关）
        }
    }

    static void FollowMain(FollowSession session)
    {
        lock (Lock)
        {
            if (!IsSessionCurrent(session)) return;
            session.Starting = true;
        }
        var previous = _startupCall;
        _startupCall = session;
        try
        {
            FVector origin = default;
            bool hasOrigin = false;
            FThreading.RunOnGameThread(() =>
            {
                var player = WkUtils.GetControlledPawn();
                if (player == null || player.IsDestroyed) return;
                origin = player.GetActorLocation();
                hasOrigin = true;
            });
            if (!IsSessionCurrent(session)) return;   // 等游戏线程返回期间可能已经停止或换新导航
            if (!hasOrigin)
            {
                A11yTolk.Speak("未找到目标", true);
                FailStartup(session);
                return;
            }

            // 2026-12-23：首次起步还在等待时若直接切换了目标，StartFollowTo 会把 _needReplan 置位；
            // 但下面的首次寻路本来就会按当前目标算一次，不能再让第一拍重复算一遍。
            lock (Lock)
            {
                if (!IsSessionCurrent(session)) return;
                _needReplan = false;
            }

            // 2) 首次寻路（NavMesh 实时寻路）
            if (!ComputeRoute(origin, reason: "发起导航"))
            {
                FailStartup(session);
                return;
            }
            if (!IsSessionCurrent(session)) return;   // 算路返回时已被停止或新导航接管
            A11yLog.Warning($"[路线跟随] 目标={_targetName}{(_interimMode ? "（接力落脚点）" : "")}"
                            + $"{(_relayActive ? $"（接力点第 {_relayIndex + 1}/{(_relayList?.Count ?? 0)} 段）" : "")}"
                            + $"{(_planTransfers > 0 ? $"（规划路线，换乘 {_planTransfers} 次）" : "")}"
                            + $" 全长={_totalCm / 100f:F0}m 路径点={_path.Count}");

            // 2.5) 起步播报（立即执行，不等循环——避免被进度播报抢占/吞掉）
            //     排队式（interrupt:false）：不掐断"剧情：下一站…已锁定"等先行播报（2026-08-09 吞播报修复）
            {
                // 进度基准初始化为全长 bucket：首次循环 remaining≈全长 时不再报进度（防打断起步播报）
                _lastProgressM = (int)(_totalCm / (ProgressStepM * 100f)) * ProgressStepM;
                // 接力模式：这一段不是"前往王灵官"，是"走到落脚点"，别说成全长的距离（2026-09-19）
                // 接力点链（2026-09-29 用户要求）：过程播报全静音——开始导航只在启用链子时播一句
                // 「沿内置接力点行走」（在 TryRelayLegPlan 里），这里不再报"第 N 段/多少米/朝哪直行"。
                // 2026-10-03：句尾的方向词（"右前方直行"）也按用户要求去掉，只剩目标名+全长；
                // 方向提前一步由"已锁定，XX，方位，N米"那句给过，随时可用短按上键再问。
                string? startLine = _relayActive
                    ? null
                    : _interimMode
                        ? $"先走到落脚点，{_totalCm / 100f:F0}米"
                        // 2026-10-24：路线网规划出来的行程，在原来那句后面补一句换乘次数
                        // （用户口径「播报不要太啰嗦，发起导航的时候在原话上加句换乘x点就好」）。
                        : $"前往{_targetName}，全长{_totalCm / 100f:F0}米"
                          + (_planTransfers > 0 ? $"，换乘{_planTransfers}次" : "");
                CheckRouteOwner();
                if (startLine != null) A11yTolk.Speak(startLine, interrupt: false);
            }

            // 3) 跟随的每一拍（2026-10-12 性能改造 §4.2）
            // 原来这里是一支跟随线程里的 while 循环 + Thread.Sleep(200)；现在把循环体原样搬进
            // FollowStep，由游戏每帧泵按 200ms 节流调用——节拍、判据、播报一个字没改，
            // 省掉的是那支线程与"每拍往游戏线程投一趟"的往返。
            // 会话令牌（替原来的"线程身份校验"）：Stop/StopIfOwner/新导航 换掉它，旧的那一拍自己退场。
            // 2026-12-23 E3.4：会话令牌已在 StartFollowTo 的全新起步分支建立。这里只登记任务，
            // 并且在同一把锁里确认自己仍是当前会话——过期回调绝不覆盖、注销或接管新导航。
            lock (Lock)
            {
                if (!IsSessionCurrent(session)) return;
                _cgPaused = false;   // 剧情 CG 挂起状态复位（原来是循环里的局部变量）
                _nextStepAtMs = 0;
                // 换层闸门状态复位（2026-10-24）：新的一次导航从头计数、也不拿上一次的高度做"单拍跳变"判据
                _floorReplanCount = 0;
                _floorReplanTick = 0L;
                _lastTickZ = float.NaN;
                _tickEntry = GameFrameTick.Register("[路线跟随] 每 200ms 一拍", 200, FollowStep);
                session.Starting = false;
            }
            A11yLog.Debug("[路线跟随] ✅ 已交给游戏每帧泵驱动（200ms 一拍，不再自起跟随线程）");
        }
        catch (OperationCanceledException) when (!IsSessionCurrent(session))
        {
            // 过期结果不是寻路失败，不能再试备用点、播报或清理新目标。
        }
        catch (Exception ex)
        {
            A11yLog.Error($"[路线跟随] 起步异常: {ex}");
            FailStartup(session);   // 2026-12-23 A1.8：只清本次起步，不能误伤已经接管的新导航
        }
        finally
        {
            _startupCall = previous;
        }
    }

    // 在寻路返回和写入路线前校验。嵌套起步只认自己的身份，旧跟随在返回后再自行退出。
    // 运行中切目标会复用会话，但会置 _needReplan，由下一拍消费。
    static void CheckRouteOwner()
    {
        if (_startupCall is FollowSession active && !IsSessionCurrent(active))
            throw new OperationCanceledException();
        if (_startupCall == null && _stepCall is FollowSession step && (!ReferenceEquals(step, _session) || _needReplan))
            throw new OperationCanceledException();
    }

    /// <summary>当前会话仍是这一个吗（同一把锁里读，调用方不得持锁等待游戏线程）。</summary>
    static bool IsSessionCurrent(object session)
    {
        lock (Lock) return ReferenceEquals(_session, session);
    }

    /// <summary>2026-12-23 A1.8：起步失败只清本次起步持有的状态。
    /// owner、运行标记、待用备用点和任务引用都只在会话仍是自己时清；会话已换（Stop/StopIfOwner/
    /// 新导航）就一个字都不碰。这里故意不用全局 <see cref="Stop"/> 或 <see cref="FinishFollow"/>：
    /// 那会顺手挂起新导航的信标、走全局收尾，甚至把刚启动的新导航清掉。</summary>
    static void FailStartup(object session)
    {
        lock (Lock)
        {
            if (!IsSessionCurrent(session)) return;
            TerrainHint.Reset();
            _running = false;
            _owner = null;
            _backupGoal = null;
            _session = null;
            var entry = _tickEntry;
            _tickEntry = null;
            if (entry != null) GameFrameTick.Unregister(entry);
        }
    }

    /// <summary>导航收尾（原来的 <c>finally</c> 块，2026-10-12 §4.2 搬成方法：一拍式调用里
    /// "退出"分好几种，收尾集中在这里）。
    /// <b>只在自己仍是会话主人时做</b>（2026-09-18 的高危修复口径）：<c>StopIfOwner</c> 打旗/换令牌后，
    /// 旧的那一拍最多还要 200ms 才轮到，这期间玩家若已重新发起导航，旧的再挂起信标、清
    /// <c>_running/_owner</c>，就会连新路线一起干掉（新导航没叮声）。</summary>
    static void FinishFollow(object session)
    {
        if (!ReferenceEquals(_session, session)) return;   // 已被新会话接管：一个字都不碰
        TerrainHint.Reset();
        GameFrameTick.Unregister(_tickEntry);   // 2026-10-12 §4.2：从每帧泵上摘掉这一拍
        _tickEntry = null;
        _session = null;
        NavigationBeacon.SuspendRoute();   // 声呐信标挂起（2026-09-03）：导航结束/这一路退出后不再响
        _narrowWarnSide = 0;               // 窄桥纠偏状态复位（2026-09-26；2026-11-02 恢复播报时一并恢复）
        _cacheRouteNarrow = false;         // 内置折线到达闸门复位（2026-09-27）
        _cacheGateSpoke = false;
        _floorReplanCount = 0;             // 换层闸门复位（2026-10-24）
        _floorReplanTick = 0L;
        _lastTickZ = float.NaN;
        _cachePath = null;                 // 内置折线续接状态复位（2026-09-29）
        _cacheGoal = default;
        // 自动转视角（2026-10-24）：导航收工→运行时状态清零（不出声；开关与"退出"标记不动，
        // 下一次导航的第一次路线重算会把它们理顺）。位置在 _running=false 之前无所谓：它只清自己的字段。
        AutoPath.OnRouteStopped();
        lock (Lock)
        {
            _running = false;
            _owner = null;   // 导航结束：发起者解除绑定
            _backupGoal = null;   // 备用坐标一次性（2026-08-14）
        }
    }

    /// <summary>剧情 CG 闸门：CG 期间整拍挂起，直到下一拍再看。</summary>
    static bool PauseForCgIfNeeded()
    {
        // 剧情 CG 闸门（2026-09-18 用户定稿）：CG 期间导航"暂停"——整轮静默（不读坐标、不播报、
        // 不重规划、不判到达，线程保活）+ 声呐挂起（连正在响的那一声一起掐掉），别盖住 CG。
        // CG 结束即恢复；若 CG 里玩家已被演出送到目的地，恢复后第一轮就走原有的到达逻辑收尾结束导航
        // （用户要求：恢复的前提是"确实还没到目的地"——到了就让它正常报到达）。
        // 放在战斗闸门之前：两个闸门同时开着时先进 CG 分支，挂起/恢复的记账不会错位。
        // （战斗闸门 2026-10-07 已整段撤掉，这里只剩 CG 这一道。）
        if (CgSpeaker.IsInCg)
        {
            if (!_cgPaused)
            {
                _cgPaused = true;
                _cgStartDistCm = _lastGoalDistCm;   // 记住进 CG 那一刻离目标多远（CG 结束比对）
                NavigationBeacon.SuspendRoute();   // 声呐立即挂起（含停掉专用声道正在响的样本）
                A11yLog.Info("[路线跟随] 进入剧情CG：导航挂起（声呐停、播报静默，CG 结束自动恢复）");
            }
            return true;   // 2026-10-12 §4.2：原来是 Thread.Sleep(600) + continue —— 下一拍（200ms 后）再看
        }
        return false;
    }

    /// <summary>
    /// 剧情结束后，用本拍第一份有效位置判断是否恢复。角色暂时不存在时外层已经结束这一拍，
    /// 不会拿零坐标做剧情推进判断。剧情把玩家送远时安静收工；否则只置静默自动重询。
    /// 返回 false 表示已经收尾，本拍不再继续。
    /// </summary>
    static bool ResumeAfterCgIfPaused(FVector pos, FollowSession session)
    {
        if (!_cgPaused) return true;
        _cgPaused = false;
        NavigationBeacon.ResetRoute();   // CG 里角色可能被演出挪走：重置声呐锚点，按当前进度重新起叮
        // 2026-09-19（王灵官实测）：CG 里剧情可能把玩家送去下一站/另一片地图。若 CG 结束时
        // 离目标比 CG 开始时远了超过 100m，那就不是"走偏"而是"剧情推进"——不恢复导航
        // （否则会朝旧目标一路接力，声呐响着把玩家往回带），静默收工。
        // 2026-09-20 用户要求：这种「剧情把玩家送走」的场景**一律不播报**——原句
        // 「剧情已推进，导航结束，距X还有N米」又长又没用、还跟过场抢耳朵，已删；
        // 只留日志 + 解掉锁槽，一个声音都不出。
        float nowDist = GetDistToTargetCm(pos);
        if (_cgStartDistCm > 0f && nowDist > _cgStartDistCm + CgStoryMoveCm)
        {
            A11yLog.Warning($"[路线跟随] 剧情CG结束：玩家被剧情挪走"
                            + $"（{_cgStartDistCm / 100f:F0}m -> {nowDist / 100f:F0}m），导航不恢复（不播报）");
            try { AutoStopped?.Invoke("剧情推进"); } catch { }
            FinishFollow(session);
            return false;
        }
        // 用户要求（2026-09-18）：CG 打断后恢复时，直接对目标重新问一次路、刷新路线——不播报。
        // 复用"玩家主动重询"那条通道（失败保持原路线继续跟随，不会把导航问没了）。
        // 切目标会自行算新路线，玩家主动重询也保留原来的有声反馈。
        if (!_needReplan && !_needRepath)
        {
            _needRepath = true;
            _repathSilent = true;
        }
        A11yLog.Info("[路线跟随] 剧情CG结束：导航恢复（自动重询路线，不播报）");
        return true;
    }
}
