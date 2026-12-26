using WkAccess.A11y;
using WkAccess.BM.Battle;
using b1.EventDelDefine;

namespace WkAccess.BM.UI;

/// <summary>
/// 剧情 CG 状态 + 播报（2026-09-18 二次定稿：只认电影实例状态机自己的事件）。
///
/// 老办法（2026-08-10 ~ 2026-09-18）：CG 进入瞬间游戏会发一个 SetGamePause(UIAndBattleInput)
/// 瞬时暂停脉冲（3-5ms 立即恢复），靠它判"进 CG 了"。两个硬伤：
/// ① **只有开始没有结束**——CG 里导航线程照跑、声呐照响（2026-09-18 实机日志 07:10 那次 CG
///    里连叮两声，用户反馈严重影响听 CG）；② 脉冲本身很糙，别处也可能出现。
///
/// 第一版新办法（2026-09-18 上午）：改订阅 Evt_PlayMovieInstance（开始）/ Evt_MovieInstanceFinish（结束）。
/// 实机证明**只对了一半**：Evt_PlayMovieInstance 的语义是"某个交互/序列请求播放电影"，触发者只有
/// 打坐(BUIAMeditation)、土地庙(BUIARebirthPoint)、NPC(BUIAToolNpc)、任务序列(QuestNodeInstance_PlayLevelSequence)、
/// 动画通知(BAN_GSPlayLevelSequence)、蟋蟀小游戏、大圣装备/洗髓等入口（Cecil 全 DLL 扫描实锤）；
/// **剧情流程从 UI 的 SeqMediaPlayer（页面 58）播的过场，这些入口一个都不走** → 只有结束事件、
/// 没有开始事件：日志刷"收到没有对应开始的 CG 结束"，而导航在 CG 里照走照响
/// （2026-09-18 11:52 火焰山土地那段实机：11:52:53 CG 开始，声呐一直叮到 11:53:16 之后，
/// 11:58:17 才收到 seq=50107101 的"野结束"）。第五章 50105101/50106101/50107101/50107151/
/// 50107201/50107301/50250021/50309001 这批过场**开头事件一次都没发过**。
///
/// 现在（2026-09-18 定稿）：只认电影实例（MovieInstance）状态机自己的两个事件——它们由电影实例本体发，
/// 不管谁请求播放、走哪条路径都会发，而且天生成对（反编译实锤参数顺序一致）：
///   MovieInstance/MovieState_Idle.Enter     → Evt_NotifyMovieBegin(SequenceId, MovieId)
///   MovieInstance/MovieState_Finished.Enter → Evt_NotifyMovieEnd(SequenceId, MovieId)
/// 老的 Evt_PlayMovieInstance / Evt_MovieInstanceFinish 订阅**已按用户要求删除**，不留备用。
///
/// 记账用"集合"而不是计数（2026-09-18）：键 = (SequenceId, MovieId) 两个 int 拼成的 long，
/// 加/删都幂等——漏发/多发一边不会像计数那样越算越歪（老代码用计数就是被"野结束"逼出来的补丁）。
/// 只认第一段进、最后一段出，播报与导航闸门都不抖。
///
/// 对导航（用户 2026-09-18 定稿）：IsInCg 为真时 RouteFollower 跟随循环整轮静默（线程保活）
/// 且声呐挂起；CG 结束恢复，并对目标重新问一次路刷新路线（静默，不播报）——
/// 若 CG 里玩家已被送到目的地，恢复后第一轮按正常"到达"收尾。
/// 原先还有"战斗静默（CombatGate）照旧，两者互不影响"这一句——**2026-10-07 按盲人玩家反馈，
/// 战斗那道静默已整段撤掉**（战斗中导航/声呐照常），现在导航只剩 CG 这一道闸。
///
/// 剧情提示音由 StoryEvents 根据故事影片与操作权变化决定。交互演出不触发提示音。
/// 已确认播放的剧情媒体也会使导航和战斗追踪静默。
///
/// <para><b>2026-12-04：地名卡不算 CG</b>（用户要求「把地名卡排除出进剧情cg的判定」）。
/// 过场表里 30 条剧情过场的资产名带 <c>name</c>（<c>CMG_hys_name_dzg</c>＝丹灶谷、<c>CMG_HFM02_Name_HFL</c>＝黄风岭…），
/// 它们走 <c>Sequence/Lite/LS_*name*</c> 轻量序列：里面只有一条地标 BGM 轨 + 一条
/// <c>BSNS_ShowSpecialUIV2</c>（<c>UIPageID = EUIPageType::Name</c>，<c>NotifyStateNameForShow</c> 就是地区名），
/// **没有镜头、没有演员**。实机 2026-12-04 02:20:53 的 <c>seq=50309001</c>（丹灶谷）只来开始、从来到不了结束，
/// 把 IsInCg 卡满 10 分钟、导航全程哑——根因就是拿它当过场。现在这类**一开始就判掉**：
/// 不记账（不挂导航/声呐）、不播报。判据只查游戏表自己的资产名，不维护 id 清单（见 <see cref="IsNameCard"/>）。</para>
///
/// CG 结束不播报；不提示能否跳过。
/// 兜底：切场景复位 + 超时强制复位（防事件漏发把导航永久静默）。
///
/// 2026-12-05：**「战斗追踪」也跟着这道闸闭嘴**（用户要求「进入剧情cg的状态下不能再播报了，
/// 影响玩家看 boss 剧情」）。做法是**状态跳变时直调一次** <c>CombatTracker.SetCgMuted</c>（见
/// <see cref="NotifyCombatTracker"/>），不是每拍查 <see cref="IsInCg"/>——状态本身就是事件维护的，
/// 这一层不加任何轮询。
///
/// 2026-09-20 实机修复（用户反馈"CG 里声呐照叮"）：**电影事件集挂在 GameState 上，随地图重建**——
/// 反编译实锤 `BGS_EventCollectionCS.Get` = `UGameplayStatics.GetGameState(WorldCtx)?.GameEventCollection`，
/// 而 GameState 每张地图一份、换图就是新对象。旧代码 `_subscribed` 一旦为真就永不重订（只有 mod 重载
/// 会经过 Stop() 清掉），所以**每换一次图就聋一次**：实机 07:24:46 重载（当时在花果山）→ 中途换 6 次图
/// → 07:46:23 与 07:47:27 两段过场（浮屠塔梅山画卷 → 隐梅山 End_B01）**一个 [Cg] 事件都没收到**
/// （连"没有对应开始的野结束"都没有）→ IsInCg 全程 false → 声呐 07:46:25/30/35/40/45 连叮五声，
/// 跟随循环还照常重新问路。对照实锤：`BGW_EventCollection.Get` 走 `BGWGameInstanceCS.GetObject`
/// （GameInstance 级，跨地图常驻），所以走 BGW 的击败/受击/预警订阅换图照常工作——mod 里只有本类
/// 用 GameState 级的 BGS，这正是它从 2026-09-18 上线起一直没被发现的原因。
/// 修法：① mod 重载之外，**换图也要退订**（SceneMonitor.PreLoadMap → OnSceneChanged）；
/// ② TryInit 每轮对一眼"手里这张还是当前世界的这张吗"，对象换了就自愈重订（订阅/退订与游戏的
/// 事件派发同在游戏线程，中间不会漏事件）。
/// </summary>
public static class CgSpeaker
{
    static volatile bool movieActive;

    /// <summary>CG 进行中（volatile：导航跟随线程只读）。原生电影段或已确认实际播放的媒体页都算。</summary>
    public static bool IsInCg => movieActive || StoryEvents.MediaActive;
    internal static bool MovieActive => movieActive;
    internal static int CameraSequence
    {
        get { try { return _events?.Evt_QueryPlayingSequenceID?.Invoke() ?? 0; } catch { return 0; } }
    }
    internal static bool CameraReleased
    {
        get { try { return _events?.Evt_QueryIsPlayingCameraMovie?.Invoke() == false; } catch { return false; } }
    }

    /// <summary>单段 CG 超时（毫秒）：超过就强制复位，只写日志不播报。
    /// 2026-09-18 由 5 分钟放宽到 10 分钟——实机量到火焰山土地那段过场是 5 分 24 秒
    /// （11:52:53 页面 58 起来 → 11:58:17 结束事件），5 分钟的闸门会在 CG 最后 24 秒提前解除静默。
    /// 拉长只在"结束事件真漏发"时才有代价（导航多静默一会儿），正常 CG 都是成对事件立即解除。</summary>
    const int MaxCgMs = 600000;

    /// <summary>超时检查节流（毫秒）。</summary>
    const int PollIntervalMs = 15000;

    static readonly object Sync = new();
    /// <summary>正在放的 CG：键 = (SequenceId, MovieId) 合成 long（见 PairKey），值无意义。
    /// 用集合不用计数：加/删幂等，"没有对应开始的野结束"不会把还在放的 CG 提前判成结束。
    /// 2026-09-18 实机日志出现过"只有结束、没有开始"的 CG（seq=50107101 等，游戏从 UI 播放器播的那批），
    /// 单纯计数器会被这种"野结束"提前归零、把还在放的 CG 判成结束了。</summary>
    static readonly HashSet<long> _active = new();
    static long _lastBeginTick;
    static long _lastPollMs;
    static bool _warnedLong;   // 单段 CG 的"已持续 60 秒"提示只写一次（诊断用）
    static bool _nullLogged;   // "事件集暂不可用"只提示一次（诊断用）
    static bool _subscribed;
    static long _lastRebindLogMs;   // 换图重订日志节流（2026-09-20，防绑定层不缓存包装对象时刷屏）
    static BGS_GSEventCollection? _events;
    static Del_Void_IntInt? _onBegin;    // Evt_NotifyMovieBegin(SequenceId, MovieId)
    static Del_Void_IntInt? _onEnd;      // Evt_NotifyMovieEnd(SequenceId, MovieId)
    static b1.EventDelDefine.Del_Void? _onTerminateAll;   // 全限定：Del_Void 在 B1UI.GSUI 里也有同名类型

    /// <summary>(SequenceId, MovieId) → 唯一键：两个 int 各占 long 的一半，不会撞。</summary>
    static long PairKey(int sequenceId, int movieId) => ((long)(uint)sequenceId << 32) | (uint)movieId;

    /// <summary>电影事件订上了没有（2026-10-12 性能改造 §0.3：供 2 秒心跳做"订上就不再每 2 秒重试"的闸）。</summary>
    public static bool Subscribed => _subscribed;

    /// <summary>订阅游戏电影事件（SceneMonitor 每轮调用；world = WkUtils.GetWorld()）。
    /// BGS 系列事件集与 BUS/BPS 同族：一串事件挂在 GameState（BGGGameStateCS.GameEventCollection）上。
    /// 2026-09-20：除"还没订上"外，还负责**换图自愈**——拿到的集合对象不是当初订阅的那个就退掉重订
    /// （见类注释：GameState 随地图重建，旧集合会变成哑巴）。</summary>
    public static void TryInit(UObject world)
    {
        try
        {
            var col = BGS_EventCollectionCS.Get(world);
            if (col == null)
            {
                if (!_nullLogged)   // 只提示一次，方便从日志判断"订阅到底成没成"
                {
                    _nullLogged = true;
                    A11yLog.Info("[Cg] 电影事件集暂不可用（BGS_EventCollectionCS.Get 返回空），下轮继续重试");
                }
                return;
            }
            if (_subscribed)
            {
                if (ReferenceEquals(col, _events)) return;   // 还是同一张集子，什么都不用做
                // 换图/新世界：旧集合已作废（事件不会再从它发出来），退订后重订到新集合。
                // 日志节流：万一某天绑定层不再缓存包装对象（每轮都返回新实例），这里会每轮重订，
                // 那种情况只留一行 5 秒一条的 Info，别刷屏。
                long now = (long)Environment.TickCount;
                if (now - _lastRebindLogMs > 5000) { _lastRebindLogMs = now; A11yLog.Info("[Cg] 电影事件集已更换（换图/新世界），退订旧集合并重新订阅"); }
                else A11yLog.Debug("[Cg] 电影事件集已更换，重新订阅");
                Unbind();
                Reset("电影事件集替换");
            }
            _onBegin = OnMovieBegin;
            _onEnd = OnMovieEnd;
            _onTerminateAll = OnTerminateAllMovies;
            col.Evt_NotifyMovieBegin += _onBegin;
            col.Evt_NotifyMovieEnd += _onEnd;
            col.Evt_TerminateAllMovies += _onTerminateAll;
            _events = col;
            _subscribed = true;
            StoryEvents.Recheck();
            A11yLog.Info("[Cg] ✅ 电影事件订阅完成（电影实例状态机：开始=NotifyMovieBegin / 结束=NotifyMovieEnd / 全部终止）");
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[Cg] 电影事件订阅失败: {ex.Message}");
        }
    }

    /// <summary>退订当前事件集（不碰 CG 状态）。换图/卸载共用。</summary>
    static void Unbind()
    {
        try
        {
            if (_events != null)
            {
                if (_onBegin != null) _events.Evt_NotifyMovieBegin -= _onBegin;
                if (_onEnd != null) _events.Evt_NotifyMovieEnd -= _onEnd;
                if (_onTerminateAll != null) _events.Evt_TerminateAllMovies -= _onTerminateAll;
            }
        }
        catch { }
        _events = null;
        _onBegin = null;
        _onEnd = null;
        _onTerminateAll = null;
        _subscribed = false;
    }

    /// <summary>
    /// 换图（SceneMonitor 收到 PreLoadMap 时调用）：退订旧事件集 + CG 状态清零。
    /// 2026-09-20：旧事件集随 GameState 一起没了，不退订就会一直攥着一张哑巴集子（本类 2026-09-20 修复的根因）；
    /// 状态清零是因为旧图上的电影也随地图结束了，新的订阅由 SceneMonitor 每轮的 TryInit 自动补上。
    /// </summary>
    public static void OnSceneChanged(string reason)
    {
        bool wasSubscribed = _subscribed;
        Unbind();
        Reset(reason);
        if (wasSubscribed) A11yLog.Info($"[Cg] {reason}：电影事件集退订，等新地图的集子重新订阅（不再攥着旧图那张哑巴集子）");
    }

    /// <summary>退订并复位（mod 卸载/热重载）。</summary>
    public static void Stop()
    {
        Unbind();
        Reset("mod 卸载");
    }

    /// <summary>按电影实例维护导航与战斗状态，将剧情片段身份交给 StoryEvents。</summary>
    static void OnMovieBegin(int sequenceId, int movieId)
    {
        // 2026-12-04：地名卡（见 IsNameCard）**先判掉**——它不是过场，既不记账（不挂导航/声呐），也不播报。
        var info = DescOf(sequenceId);
        if (IsNameCard(info.Path))
        {
            A11yLog.Info($"[Cg] 地名卡开始（seq={sequenceId}, movie={movieId}，{AssetName(info.Path)}）"
                         + "→ 不算剧情CG：不记账、不挂导航、不播报");
            return;
        }

        bool added, first;
        int activeCount;
        lock (Sync)
        {
            added = _active.Add(PairKey(sequenceId, movieId));
            activeCount = _active.Count;
            if (added)
            {
                _lastBeginTick = (long)Environment.TickCount;
                _warnedLong = false;
                movieActive = true;
            }
            first = activeCount == 1;
        }
        if (!added)
        {
            A11yLog.Debug($"[Cg] 重复的电影开始通知被忽略（seq={sequenceId}, movie={movieId}）");
            return;
        }

        // 只有游戏表认定的原生 StorySequence 才进入连续接管判定；表演、演出、地名卡都不进。
        // 不再按备注或资产名筛掉 Boss 开场/转阶段：新提示音由真实接管与交还决定，不是旧播报文案。
        bool story = info.Kind == BtlB1.ESequenceType.StorySequence;
        StoryEvents.MovieOpened(sequenceId, movieId, story);
        if (first) NotifyCombatTracker(true);
        if (!first)
            A11yLog.Info($"[Cg] 又一段 CG 开始（seq={sequenceId}, movie={movieId}，当前 {activeCount} 段在放）");
        A11yLog.Info($"[Cg] begin seq={sequenceId} movie={movieId} story={story} active={activeCount}");
    }

    /// <summary>这句 seq 的过场表记录（一次取回类型/备注/资产名；查不到或异常只留日志、按"不播"处理）。</summary>
    static (BtlB1.ESequenceType? Kind, string Note, string Path) DescOf(int sequenceId)
    {
        try
        {
            var d = BGW_GameDB.GetMovieSequenceDesc(sequenceId);
            return (d?.SequenceType, d?.SeqDesc ?? "", d?.MovieGraphPath ?? "");
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[Cg] 过场表查询异常 seq={sequenceId}: {ex.Message}");
            return (null, "", "");
        }
    }

    /// <summary><b>地名卡（区域名卡）判据</b>——2026-12-04 立，用户要求「把地名卡排除出进剧情cg的判定」。
    ///
    /// <para>过场表 <c>FUStMovieSequenceDesc</c> 476 条里，资产名 <c>MovieGraphPath</c> 含 <c>name</c> 的正好 30 条：
    /// <c>CMG_hys_name_dzg</c>（丹灶谷）、<c>CMG_HFM02_Name_HFL</c>（黄风岭）、<c>CMG_name_zys</c>（紫云山）…
    /// 全游戏每个地区一张；476 条逐条查过，**没有一条真过场的资产名带 name**，零误伤。</para>
    ///
    /// <para>为什么不能当 CG（解包实锤，2026-12-04）：它引用的是 <c>Sequence/Lite/LS_*name*</c> 轻量序列，
    /// 序列里只有一条地标 BGM 轨（<c>MovieSceneAkAudioEventTrack</c> → <c>EVT_music_landmark_*</c>）
    /// 和一条 <c>BSNS_ShowSpecialUIV2</c>（<c>UIPageID = EUIPageType::Name</c>、
    /// <c>NotifyStateNameForShow</c> = 地区名）；无镜头、无演员、无对白——
    /// 就是"进新地区时弹一下地名 + 放一段地标音乐"。真过场走 <c>Sequence/InGameCinematic/</c>。</para>
    ///
    /// <para>实机证据：2026-12-04 02:20:53（第五章跳崖落地，seq=50309001/movie=1）只发开始、
    /// 结束事件一次都没有，IsInCg 卡到 10 分钟超时才复位，这十分钟里导航/声呐/自动转视角全哑。</para>
    ///
    /// <para>判据用游戏表自己的资产名，**不维护 id 清单**：含 <c>name</c>（不分大小写）即算。</para></summary>
    static bool IsNameCard(string? graphPath)
        => !string.IsNullOrEmpty(graphPath) && graphPath!.IndexOf("name", StringComparison.OrdinalIgnoreCase) >= 0;

    /// <summary>资产名（路径最后一段，去掉 <c>.对象名'</c> 尾巴，日志用；空则"无"）。</summary>
    static string AssetName(string? graphPath)
    {
        if (string.IsNullOrEmpty(graphPath)) return "无";
        string s = graphPath!;
        int slash = s.LastIndexOf('/');
        if (slash >= 0 && slash + 1 < s.Length) s = s.Substring(slash + 1);
        int dot = s.IndexOf('.');          // 表里存的是 BED_MovieAsset'/…/CMG_x.CMG_x'，掐掉后面那截
        if (dot > 0) s = s.Substring(0, dot);
        return s.TrimEnd('\'');
    }

    /// <summary>只移除已登记的实例。结束音等待游戏明确交还操作权。</summary>
    static void OnMovieEnd(int sequenceId, int movieId)
    {
        bool known, last, leftCg;
        int activeCount;
        lock (Sync)
        {
            known = _active.Remove(PairKey(sequenceId, movieId));
            activeCount = _active.Count;
            last = activeCount == 0;
            leftCg = last && movieActive;      // 只有"真从 CG 里退出来"这一下才要通知（野结束不算）
            if (activeCount == 0) { movieActive = false; _warnedLong = false; }
        }
        if (known) StoryEvents.MovieClosed(sequenceId, movieId);
        if (leftCg) NotifyCombatTracker(false);
        if (!known)
        {
            // 2026-12-04：地名卡不记账，所以它的结束必然"账里没有"——单列一行，免得看着像漏发的野结束
            var info = DescOf(sequenceId);
            if (IsNameCard(info.Path))
                A11yLog.Info($"[Cg] 地名卡结束（seq={sequenceId}, movie={movieId}，{AssetName(info.Path)}）"
                             + "——本来就不算 CG，忽略");
            else
                A11yLog.Info($"[Cg] 收到没有对应开始的 CG 结束（seq={sequenceId}, movie={movieId}），不影响 CG 状态（当前在放 {activeCount} 段）");
        }
        else if (last) A11yLog.Info($"[Cg] 剧情CG结束（seq={sequenceId}, movie={movieId}）");
        else A11yLog.Info($"[Cg] 一段 CG 结束（seq={sequenceId}, movie={movieId}），还剩 {activeCount} 段");
    }

    /// <summary>游戏一次性终止全部电影（切场景/异常收尾）：直接清零，不留残影。</summary>
    static void OnTerminateAllMovies()
    {
        int was;
        bool leftCg;
        lock (Sync) { was = _active.Count; leftCg = movieActive; _active.Clear(); movieActive = false; _lastBeginTick = 0; _warnedLong = false; }
        if (leftCg) NotifyCombatTracker(false);
        StoryEvents.Reset();
        NotifyCombatTracker(false);
        if (was > 0) A11yLog.Info($"[Cg] 电影全部终止（原有 {was} 段 CG），CG 状态清零");
    }

    /// <summary>复位（切场景 / mod 卸载 / 超时兜底）：直接清零，不播报。</summary>
    public static void Reset(string reason)
    {
        int was;
        bool leftCg;
        lock (Sync) { was = _active.Count; leftCg = movieActive; _active.Clear(); movieActive = false; _lastBeginTick = 0; _warnedLong = false; }
        if (leftCg) NotifyCombatTracker(false);
        StoryEvents.Reset();
        NotifyCombatTracker(false);
        if (was > 0) A11yLog.Info($"[Cg] CG 状态复位（{reason}，原有 {was} 段）");
    }

    /// <summary>把 CG 状态跳变告诉「战斗追踪」（2026-12-05 用户要求：进剧情 CG 期间不许再念 Boss 方位，
    /// CG 结束恢复）。<b>单向直调、不起事件</b>——与 <c>PassiveSpeech</c> 对 <c>A11yTolk</c> 的做法同款，
    /// 热重载时不留悬挂的委托；而且这条通知只发生在"第一段开始"与"最后一段结束/复位/超时"两拍，
    /// <b>没有任何轮询</b>（状态由电影实例自己的事件维护，见类注释）。</summary>
    static void NotifyCombatTracker(bool inCg)
    {
        try { CombatTracker.SetCgMuted(IsInCg); }
        catch (Exception ex) { A11yLog.Warning($"[Cg] 通知战斗追踪失败: {ex.Message}"); }
    }

    /// <summary>媒体真正播放/结束或整轮复位后，用同一部状态机刷新现有战斗追踪静默旗。</summary>
    internal static void RefreshCombatMute() => NotifyCombatTracker(IsInCg);

    // Some graphs hand control back while a camera-less tail is still running.
    internal static void GiveBack(int sequenceId, int movieId)
    {
        if (CameraReleased && StoryEvents.IsStory(sequenceId, movieId)) OnMovieEnd(sequenceId, movieId);
    }

    /// <summary>超时兜底（SceneMonitor.OnTick 每轮调用，内部节流）：万一结束事件没来，
    /// 别把导航永久静默在 CG 状态里（只写日志、不播报）。</summary>
    public static void Poll()
    {
        long now = (long)Environment.TickCount;
        if (now - _lastPollMs < PollIntervalMs) return;
        _lastPollMs = now;
        if (!movieActive) return;
        long begin;
        bool warned;
        lock (Sync) { begin = _lastBeginTick; warned = _warnedLong; }
        if (begin == 0) return;
        long held = now - begin;
        if (held >= 60000 && !warned)
        {
            lock (Sync) _warnedLong = true;
            // 长过场是正常的（章节收尾 CG 能到两三分钟）；这行只是给排查留证据
            A11yLog.Info("[Cg] CG 状态已持续 60 秒（若是长过场属正常；若画面早没在放 CG，请把这行日志反馈）");
        }
        if (held >= MaxCgMs) Reset($"超时 {MaxCgMs / 1000} 秒没收到结束事件");
    }
}
