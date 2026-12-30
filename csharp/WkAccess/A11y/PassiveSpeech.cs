using System;
using System.Collections.Generic;
using System.Threading;

namespace WkAccess.A11y;

/// <summary>一次被动队列提交的引用身份凭据。凭据只按引用相等认归属，不写入朗读文本、不进入复查记录；
/// 需要精确撤回的调用方（当前是片尾直连逐行）每行创建一个新实例。</summary>
public sealed class SpeechTicket
{
    // 只按引用身份认归属；没有文本、来源或序号，避免被误当作可比较的内容键。
}

/// <summary>
/// 被动播报协调（2026-10-07，用户拍板的"路线 B"）。
///
/// ── 哪些算"被动播报"（用户 2026-10-07 定的口径）──────────────────────────
/// **游戏自己要说的话**：掉落/开箱/采集的东西、教学弹窗、升级/灵光点、打坐奖励、
/// 「已击败 XXX」、通关结算…… 这些错过了没法让游戏再喊一遍——历史上"掉落念一半就没了"
/// 就是这么来的（2026-09-23 实机日志：掉落开口 23 毫秒后被 DefeatSpeaker 延迟 3.5 秒的
/// 「已击败」抢断，而且它永不重念）。
/// 玩家按键触发的播报（跳焦点/扫描/导航/详情/报方位…）**不走这里**——那是"你要的反馈"，
/// 必须跟手；让它排队等被动播报念完＝把跟手改坏，所以一个字不碰（仍旧 <see cref="A11yTolk"/>）。
/// 2026-10-08 起还有第三种走这里：<c>BM/Battle/CombatTracker</c>（「战斗追踪」）每 3 秒那句
/// Boss 方位播报——它既不是游戏说的话、也不是按键触发的，但同样是"错过一次不心疼、
/// 绝不能掐掉别人的话"，所以出口用 <see cref="Announce"/>，开口前先问 <see cref="IsSpeaking"/>。
///
/// ── 做法 ──────────────────────────────────────────────────────────
/// ① 同一时刻只让**一条**被动播报占着喇叭；占着期间后面来的被动播报**压着不念**（不抢断，
///    也不再"补念"——补念会让同一句听两遍，2026-10-01 用户已拍板不要）；
/// ② 什么时候放行不再按字数估：那一句走 <see cref="NvdaDirect"/> 直连 NVDA 的 SSML 通道，
///    句尾挂哨子，**哨子响 = 真念完了**（这是本次改动的全部意义）；
/// ③ 哨子没响/没念成的几种情况分开归因，绝不混成一句"没念完"：
///    · 期间有主动播报抢断（<see cref="NotifyActiveInterrupt"/> 记过账）→ 预期内，记 Info；
///    · 开口前被 cancelSpeech 掐掉（返回码 1223，一个字都没念）→ **重发**（<see cref="NvdaDirect"/> 内部做），
///      重发完还不行就把这一句交给 Tolk，通道继续用（2026-10-07 实机教训：这里原来会误停用整条通道）；
///    · NVDA 还在朗读、却已经同步返回（2026.3 起问得到）→ 前提不成立，立刻停用直连；
///    · 接口报错（返回码非 0 且不是 1223，例如 1717 不支持）→ 立刻停用直连；
///    · 其它（哨子静默，也不在朗读）→ 连续 3 次才停用直连（一次可能是玩家自己掐了话）。
/// ④ 停用直连 = **退回 Tolk 老路 = 回到今天的行为**，压着的那些立刻用老路补念一遍，
///    绝不出现"被动播报从此刻起彻底哑巴"；
/// ⑤ 非 NVDA 读屏（保益/争渡/JAWS/SA/SAPI）、NVDA 2024.1 以下、Tolk 没认到 NVDA —— 
///    一切照旧走 Tolk，行为与改动前**一字不差**。
///
/// 与 <see cref="A11yTolk"/> 的关系是单向通知 + 回退调用（同一程序集内互相引用，没有事件订阅，
/// 热重载时不留悬挂的委托）。
/// </summary>
public static class PassiveSpeech
{
    const string Prefix = "[被动播报]";

    readonly struct QueuedSpeech
    {
        public readonly string Text;
        public readonly SpeechTicket? Ticket;
        public QueuedSpeech(string text, SpeechTicket? ticket) { Text = text; Ticket = ticket; }
    }

    static readonly object _lock = new();
    // 文本与凭据放在同一个复合项里，入队、出队、精确撤回都在 _lock 内按这两项一起处理。
    static readonly List<QueuedSpeech> _queue = new();
    // 一次 Init 到 DeInit 共用一个对象。旧线程、定时器及已投递的任务只认各自那一轮。
    internal sealed class Session
    {
        internal volatile bool Alive = true;
        internal bool CanDeliver(int generation) => Alive && A11yTolk.CanDeliver(generation);
        internal readonly AutoResetEvent Wake = new(false);
        internal bool ProbeStarted;
        internal int NoMarkStreak;
        internal bool MarkEverWorked;
        internal bool RetrySavedLogged;
    }

    static volatile Session _current = new();
    internal static Session Current => _current;
    internal static bool IsStopped => !_current.Alive;
    static Timer? _watchdog;

    internal static void DiscardPending()
    {
        lock (_lock)
        {
            _queue.Clear();
            _held = _inFlight = _interrupted = false;
            _inFlightText = _interruptReason = "";
            _current.NoMarkStreak = 0;
        }
    }

    internal static void Start()
    {
        lock (_lock)
        {
            if (_current.Alive) return; // 重复初始化不清空在播内容，也不启动第二个线程
            _held = _inFlight = _interrupted = false;
            _inFlightText = _interruptReason = "";
            _current = new Session();
        }
    }

    /// <summary>击败横幅占用期（2026-10-17，见 <see cref="BannerHold"/>）：本通道一条都不开。
    /// 必堵这里：本通道是**绕过 <see cref="A11yTolk.Speak"/> 直接对 NVDA 开口**的，
    /// 不堵它，横幅念到一半就会被一条掉落/战斗追踪掐掉（那是最典型的"横幅被抢"）。
    /// 放行由 <see cref="SetBannerHold"/> 负责，即时唤醒，不靠轮询发现。</summary>
    static bool _held;                // 与取队列、卸载一起受 _lock 保护

    static bool _inFlight;            // 有一条被动播报正占着喇叭（直连通道里）
    static int _inFlightAt;           // 它是什么时候开口的（TickCount，看门狗/问话用）
    static string _inFlightText = ""; // 它是什么（给估算兜底 + 日志）
    static bool _interrupted;         // 这条占着喇叭期间，有没有主动播报来抢断
    static string _interruptReason = "";   // 抢断来自谁（只用于日志措辞：按键播报／击败横幅）

    /// <summary>被动播报现在是否占着喇叭（正在念，或压着还没念）。给别的模块问话用，
    /// 例如 <see cref="WkAccess.BM.UI.ChapterAwardAnnouncer"/> 用它判断"摘要念完没有"
    /// （此前只能按字数估 4~30 秒）。
    /// <para>2026-10-08：原来还有一个问话方——<c>NavMenu</c> 的 3 秒锁怪雷达（念之前问一句
    /// "现在有没有人在念"好让路），雷达当天撤掉、那处问话随之消失；同一天「战斗追踪」
    /// （<c>BM/Battle/CombatTracker.cs</c>）把这条问话接了回去：它每 3 秒开口前问
    /// <see cref="IsSpeaking"/>，有人念就跳过这一跳，自己的播报也走 <see cref="Announce"/>。
    /// 本类仍是"被动播报念完没有"的唯一准信。</para></summary>
    public static bool IsSpeaking
    {
        get
        {
            lock (_lock)
            {
                if (_queue.Count > 0) return true;
                if (!_inFlight) return false;
                // 挂死护栏：估时 + 10 秒还没结束就不算"在念"（问话方别被一个卡住的通道永远堵着）
                return Environment.TickCount - _inFlightAt < HangCapMs(_inFlightText);
            }
        }
    }

    /// <summary>被动播报通道**念空**了（队列空、也没有正在念的那一条）——2026-10-08 新增。
    /// <para>为什么要有它：以前"念完没有"只能反复问 <see cref="IsSpeaking"/>，那就是轮询
    /// （用户 2026-10-08 原话「我最讨厌轮询」）。现在多一条**事件式**的路：
    /// 需要"等摘要念完再开口"的模块（<c>BossRushSettlementAnnouncer</c> 的数据页）
    /// 挂在这里，不必自己起表。</para>
    /// <para>在**游戏线程**上回调（内部 <c>FThreading.RunOnGameThread</c>）；
    /// 通知方只做一次"从忙到闲"的跳变通知，重复订阅由订阅方自己负责拆线。
    /// 订阅方抛异常一律吞掉，不影响这条通道。</para></summary>
    public static event Action? OnIdle;

    /// <summary>
    /// 被动播报入口。等价于 <c>A11yTolk.Speak(text, interrupt: true)</c>，只是**能走直连时**
    /// 会带上哨子保护并与其他被动播报排队。任何一条走不通都自动退回 Tolk，调用方不用管。
    /// 线程不限（内部只做入队 + 唤醒）。
    /// </summary>
    public static void Announce(string text) => Announce(text, null);

    /// <summary>带凭据的被动播报入口；普通来源仍走上面的单文本入口（凭据为空）。</summary>
    public static void Announce(string text, SpeechTicket? ticket)
    {
        int generation = A11yTolk.OutputGeneration;
        var session = Current;
        if (!session.CanDeliver(generation) || string.IsNullOrEmpty(text)) return;

        // 静音闸（设置菜单开着）一律交回 Tolk：那一条留痕（"🔇 静音闸挡下"）只在它那儿，
        // 别在两处各写一份口径。
        if (A11yTolk.Suppressed)
        {
            if (!session.CanDeliver(generation)) return;
            A11yTolk.Speak(text, interrupt: true);
            return;
        }

        bool nvda = A11yTolk.IsNvdaReader();
        if (nvda && NvdaDirect.DirectOn)
        {
            lock (_lock)
            {
                if (!session.CanDeliver(generation)) return;   // 判断读屏期间可能已经开始卸载
                // 重启时桥可能已可用，确保本轮确有消费者。降级与入队共用这把锁。
                if (NvdaDirect.DirectOn)
                {
                    StartWorker(session);
                    _queue.Add(new QueuedSpeech(text, ticket));
                    session.Wake.Set();
                    return;
                }
            }
        }

        // 今天那条路：没读屏 / 别家读屏 / 老 NVDA / 探测还没跑完 / 直连已停用
        if (!session.CanDeliver(generation)) return;
        A11yTolk.Speak(text, interrupt: true);

        // 第一次遇到被动播报（且读屏确实是 NVDA）→ 把能力探测丢到后台线程去，别占游戏线程；
        // 从**下一次**被动播报起走直连。探测结论见 NvdaDirect 那行「直连通道探测：…」日志。
        if (nvda) StartWorker(session);
    }

    /// <summary>主动播报要抢断了（<see cref="A11yTolk.Speak"/> 里 interrupt:true 时调用）。
    /// 只用来给"哨子没响"归因：正在念被动播报时被玩家按键的播报抢断，哨子自然不响，
    /// 这不是通道不灵——把这两件事混在一起会导致误降级，也会把真正的诊断信息埋掉。</summary>
    public static void NotifyActiveInterrupt()
    {
        try
        {
            lock (_lock) { if (_inFlight) { _interrupted = true; _interruptReason = "按键播报"; } }
        }
        catch { }
    }

    /// <summary>击败横幅要抢断（<see cref="BannerHold"/> 调，在它 cancelSpeech **之前**调）。
    /// 与 <see cref="NotifyActiveInterrupt"/> 同一件事，只是把归因写成"击败横幅"，
    /// 免得日志把横幅抢断说成"被按键播报掐断"，也免得把它算成"哨子不灵"（连着三次会误停用直连）。</summary>
    public static void NotifyBannerInterrupt()
    {
        try
        {
            lock (_lock) { if (_inFlight) { _interrupted = true; _interruptReason = "击败横幅"; } }
        }
        catch { }
    }

    /// <summary>击败横幅占用闸（2026-10-17，见 <see cref="BannerHold"/>）：开＝本通道一条都不开；
    /// 关＝立刻唤醒后台线程继续（<c>Wake.Set()</c>，不是等下一轮 500 毫秒兜底）。</summary>
    public static void SetBannerHold(bool on)
    {
        var session = Current;
        lock (_lock)
        {
            if (!session.Alive) return;   // 旧横幅可能已通过代次检查，直到卸载中才来放行
            _held = on;
        }
        if (!on)
        {
            try { session.Wake.Set(); } catch { }
        }
    }

    /// <summary>把直连能力探测踢起来（后台线程，幂等）。给 <see cref="BannerHold"/> 用：
    /// 横幅要靠"哨子回报真念完"才能精确放行；万一这次会话还没被动播报过、探测还没跑，
    /// 就先踢一脚——本局那次仍走退化路线（页面收起），下一次横幅就能吃到哨子。</summary>
    public static void EnsureDirectProbe()
    {
        StartWorker(Current);
    }

    /// <summary>兼容旧调用方的按文本撤回：只撤一条同文，不能区分来源或批次。
    /// 当前片尾已不再使用这条路径，改用 <see cref="TryRemoveQueued(SpeechTicket)"/> 按凭据精确撤回。</summary>
    public static bool TryRemoveQueued(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        try
        {
            lock (_lock)
            {
                for (int i = 0; i < _queue.Count; i++)
                {
                    if (string.Equals(_queue[i].Text, text, StringComparison.Ordinal))
                    {
                        _queue.RemoveAt(i);
                        return true;
                    }
                }
                return false;
            }
        }
        catch { return false; }
    }

    /// <summary>只查询这次提交是否仍在排队。工作线程已取走的消息不再属于待播队列。</summary>
    internal static bool IsQueued(SpeechTicket? ticket)
    {
        if (ticket == null) return false;
        lock (_lock)
        {
            foreach (var item in _queue)
                if (ReferenceEquals(item.Ticket, ticket)) return true;
            return false;
        }
    }

    /// <summary>把**还没开口**的一条撤掉（只按本次提交的凭据引用身份，只撤一条）。
    /// <para>用途（2026-11-08 片尾报幕）：报幕那边一句一条地喂，收到"片尾结束了"就收工——
    /// 但工作线程可能还没把最后那条取走，它会在收工之后自己冒出来。收工前按凭据精确撤一次；
    /// 已经在念的那条不受影响（那边由 <c>Tolk_Silence</c> 掐断）。
    /// 只删除队列里凭据引用相等的那一项；无凭据、已不存在、重复撤回、备用通道行都安全落空。</para>
    /// <para>不做成"清空整个队列"：这个队列里可能还压着别处的被动播报（掉落/成就），
    /// 别为了关片尾把别人的话一起吞了。</para></summary>
    public static bool TryRemoveQueued(SpeechTicket? ticket)
    {
        if (ticket == null) return false;
        try
        {
            lock (_lock)
            {
                for (int i = 0; i < _queue.Count; i++)
                {
                    if (ReferenceEquals(_queue[i].Ticket, ticket))
                    {
                        _queue.RemoveAt(i);
                        return true;
                    }
                }
                return false;
            }
        }
        catch { return false; }
    }

    /// <summary>卸载的第一步。停止收发与清队列在同一把锁内完成，不等读屏返回。</summary>
    internal static void BeginStop()
    {
        lock (_lock)
        {
            _current.Alive = false;
            _queue.Clear();
            _inFlight = false;
            _inFlightText = "";
            _current.Wake.Set();
        }
    }

    /// <summary>单独调用也能停播。即使已提前停收，仍须释放看门狗和原生回调。</summary>
    public static void Stop()
    {
        BeginStop();
        Timer? watchdog;
        lock (_lock)
        {
            watchdog = _watchdog;
            _watchdog = null;
        }
        try { watchdog?.Dispose(); } catch { }
        NvdaDirect.ClearCallback();         // 别让哨子还回调旧程序集（每次开口都会重注册，清掉无害）
    }

    // ── 后台线程 ────────────────────────────────────────────────────────

    static void StartWorker(Session session)
    {
        lock (_lock)
        {
            if (!session.Alive || session.ProbeStarted) return;
            session.ProbeStarted = true;
            // 不存字段：线程在跑的时候由运行时保活，存着反而落一个"只赋不读"的字段
            var t = new Thread(() => WorkerLoop(session)) { IsBackground = true };
            try { t.Name = "WkAccess.PassiveSpeech"; } catch { }
            t.Start();
        }
    }

    static void WorkerLoop(Session session)
    {
        if (!session.Alive) return;
        try { NvdaDirect.Probe(); }
        catch { }
        if (!NvdaDirect.DirectOn) return;    // 探测不过 → 线程收工，之后一切照 Tolk（Announce 已经这么走了）

        lock (_lock)
        {
            if (!session.Alive) return;    // 探测可能在 Stop 返回后才结束
            try { _watchdog = new Timer(WatchdogTick, session, 1000, 1000); } catch { }
        }

        while (session.Alive && NvdaDirect.DirectOn)
        {
            string? text;
            int generation;
            lock (_lock)
            {
                // 循环条件检查后可能刚好开始卸载。取消息和判断横幅占用必须一起做。
                if (!session.Alive) return;
                generation = A11yTolk.OutputGeneration;
                if (session.CanDeliver(generation) && !_held && _queue.Count > 0)
                {
                    var item = _queue[0];
                    _queue.RemoveAt(0);
                    text = item.Text;
                    _inFlight = true;
                    _inFlightAt = Environment.TickCount;
                    _inFlightText = text;
                    _interrupted = false;
                    _interruptReason = "";
                }
                else
                {
                    text = null;
                    _inFlight = false;
                    _inFlightText = "";
                }
            }

            if (text == null)
            {
                session.Wake.WaitOne(500);   // 空闲或横幅占用，入队、放行和卸载都会唤醒
                continue;
            }

            try { SpeakOne(session, text, generation); }
            catch (Exception e)
            {
                A11yLog.Warning($"{Prefix} 直连开口异常：{e.GetType().Name}: {e.Message}");
                Degrade(session, generation, "开口异常");
            }
            finally
            {
                bool idle;
                lock (_lock)
                {
                    if (session.Alive)
                    {
                        _inFlight = false;
                        _inFlightText = "";
                    }
                    idle = session.CanDeliver(generation) && _queue.Count == 0;
                }
                if (idle) NotifyIdle(session, generation);
            }
        }
    }

    /// <summary>说一条（阻塞到哨子响/被掐断/通道报错）。**只在后台线程上调用。**</summary>
    static void SpeakOne(Session session, string text, int generation)
    {
        // 入队时查过静音，但真正开口前设置菜单可能已经打开。旧的 Tolk 路径在放行时会
        // 再查一次静音并留痕；直连路线必须同样在**开口这一拍**再查，而且这一条已经
        // 入队，不能再交回 Tolk（否则菜单关闭后会突然补念旧引导）。这里直接丢弃这一条。
        if (A11yTolk.Suppressed)
        {
            A11yLog.Info($"{Prefix} 🔇 静音闸挡下（设置菜单开着，未出声）: \"{Head(text)}\"");
            return;
        }

        if (!session.CanDeliver(generation)) return;   // 取出后也可能卸载。同步读屏可能阻塞，不能持队列锁调用。
        var r = NvdaDirect.SpeakWithEndMark(text, out int elapsed, out int err, out int attempts, () => session.CanDeliver(generation));
        if (!session.CanDeliver(generation)) return;
        bool interrupted;
        string why;
        lock (_lock) { interrupted = _interrupted; why = _interruptReason.Length != 0 ? _interruptReason : "按键播报"; }

        switch (r)
        {
            case NvdaDirect.SpeakResult.Marked:
                session.NoMarkStreak = 0;
                if (!session.MarkEverWorked)
                {
                    session.MarkEverWorked = true;
                    // 这一行是"哨子真的在工作"的实机证据，特意留 Info
                    A11yLog.Info($"{Prefix} ✅ 哨子通道打通：第一句被动播报由哨子确认念完（{elapsed}ms）: \"{Head(text)}\"");
                }
                else
                {
                    A11yLog.Debug($"{Prefix} 念完（哨子 {elapsed}ms）: \"{Head(text)}\"");
                }
                // 重发救回来的那一句也留一条 Info（每局最多一条）：这是"1223 不再弄死通道"的实机证据。
                // 平时念完只记 Debug（文件日志门槛 Info），所以默认看不见——这条要特意看得见。
                if (attempts > 1 && !session.RetrySavedLogged)
                {
                    session.RetrySavedLogged = true;
                    A11yLog.Info($"{Prefix} ✅ 重发救回一句：开口前被掐（1223），第 {attempts} 次开口念完（{elapsed}ms）: \"{Head(text)}\"");
                }
                break;

            case NvdaDirect.SpeakResult.NoMark:
                if (interrupted)
                {
                    A11yLog.Info($"{Prefix} ⚡被动播报被{why}掐断（哨子没响，期间有抢断）: \"{Head(text)}\"");
                    session.NoMarkStreak = 0;
                    break;
                }
                bool? still = NvdaDirect.StillSpeaking();
                session.NoMarkStreak++;
                A11yLog.Warning($"{Prefix} 哨子没响，期间也没有抢断"
                                + (still == null ? "" : still.Value ? "，且 NVDA 仍在朗读（「同步返回＝念完」这个前提不成立）" : "，NVDA 已不在朗读")
                                + $": \"{Head(text)}\"（连续 {session.NoMarkStreak} 次）");
                if (still == true || session.NoMarkStreak >= NoMarkStreakLimit) Degrade(session, generation, "哨子不回调");
                break;

            // 1223：这一句**在开口前**被 cancelSpeech 掐掉了，一个字都没念出来。NvdaDirect
            // 那边已经自己重发过 MaxAttempts 次；这里只做两件事：① 把这一句交给老路念（不补就是
            // 静默丢失——第一次实机就是这么丢掉「等级提升，灵光点 +1」的）；② **通道照旧用**，
            // 绝不因为"这一句黄了"停掉整条腿（2026-10-07 实机教训，见 NvdaDirect.ErrorCancelled）。
            case NvdaDirect.SpeakResult.Cancelled:
                if (!session.CanDeliver(generation)) return;   // 卸载取消的直连不再安排备用播报
                session.NoMarkStreak = 0;
                if (interrupted)
                {
                    A11yLog.Info($"{Prefix} ⚡这一句在开口前被{why}掐掉（返回码 {err}，重发 {attempts} 次都没成）→ 按主动打断处理，不补播: \"{Head(text)}\"");
                    break;
                }
                A11yLog.Warning($"{Prefix} ⚡这一句在开口前被掐掉（返回码 {err}，重发 {attempts} 次都没成"
                                + $"）→ 这一句改走 Tolk，哨子通道继续用: \"{Head(text)}\"");
                SpeakViaTolk(session, text, generation);
                break;

            case NvdaDirect.SpeakResult.Failed:
                if (interrupted)
                {
                    A11yLog.Info($"{Prefix} ⚡直连开口失败时这句已被{why}掐断（返回码 {err}"
                                + (err == 1717 ? " = RPC_S_UNKNOWN_IF" : "")
                                + "）→ 按主动打断处理，不补播: \"" + Head(text) + "\"");
                    session.NoMarkStreak = 0;
                    break;
                }
                A11yLog.Warning($"{Prefix} 直连开口失败（返回码 {err}"
                                + (err == 1717 ? " = RPC_S_UNKNOWN_IF" : "")
                                + $"）→ 当前句改走 Tolk: \"{Head(text)}\"");
                // 当前句已经从队列取出，Degrade 看不到它。必须先排到 Tolk，
                // 再由 Degrade 按原顺序补念剩余队列，避免当前句漏读或排到后句之后。
                SpeakViaTolk(session, text, generation);
                Degrade(session, generation, $"返回码 {err}");
                break;
        }
    }

    /// <summary>连续几次"哨子没响、也没人抢断"就认定通道不灵。取 3 而不是 1：
    /// 玩家自己按 NVDA 的"停止朗读"、或别的程序调了 cancelSpeech，都会表现成一模一样的
    /// "没哨子且没我们的抢断账"——一次就降级太容易误伤；而多等两次的代价很小
    /// （同步返回＝这句已经不在念了，下一条开口并不会真的掐掉谁）。
    /// 注：开口前就被掐掉（1223）**不走这条**——那种一个字都没念出来，处理方式是重发 + 交给 Tolk，
    /// 见 <see cref="SpeakOne"/> 的 Cancelled 分支。</summary>
    const int NoMarkStreakLimit = 3;

    /// <summary>停用直连并把手头压着的那些用 Tolk 老路补念一遍。绝不静默丢播报。</summary>
    static void Degrade(Session session, int generation, string reason)
    {
        List<string> leftover;
        lock (_lock)
        {
            if (!session.CanDeliver(generation)) return;
            NvdaDirect.Disable(reason); // 仅更新托管开关，不调用原生接口
            leftover = new List<string>(_queue.Count);
            foreach (var item in _queue) leftover.Add(item.Text);
            _queue.Clear();
        }
        A11yLog.Warning($"{Prefix} ⚠ 哨子通道停用（{reason}）：被动播报退回 Tolk 老路，"
                        + "＝回到改动前的行为（不再有哨子保护，也不会更差）");
        if (leftover.Count > 0)
        {
            var text = string.Join("。", leftover);
            A11yLog.Info($"{Prefix} 退回老路补念压着的 {leftover.Count} 条: \"{Head(text)}\"");
            SpeakViaTolk(session, text, generation);
        }
    }

    /// <summary>看门狗：哨子和"同步返回"都没来 → 认定卡住。
    /// 官方变更日志记过这个坑（#20220：speechCanceled 没被接住会让同步调用**永久阻塞**，2026.2 已修），
    /// 这条就是防"撞上它＝被动播报从此哑巴"。上限取"估时 + 10 秒"。</summary>
    static void WatchdogTick(object? state)
    {
        if (!(state is Session session)) return;
        try
        {
            int generation = A11yTolk.OutputGeneration;
            if (!session.CanDeliver(generation) || !NvdaDirect.DirectOn) return;
            string text;
            int at;
            bool inFlight;
            lock (_lock) { inFlight = _inFlight; text = _inFlightText; at = _inFlightAt; }
            if (!inFlight) return;
            int cap = HangCapMs(text);
            if (Environment.TickCount - at < cap) return;
            A11yLog.Warning($"{Prefix} ⚠ 直连开口卡住（{cap / 1000} 秒既没返回也没哨子）——本次放弃");
            Degrade(session, generation, "同步开口卡住不返回");
        }
        catch { }
    }

    static int HangCapMs(string text) => A11yTolk.EstimateSpeechMs(text) + 10_000;

    /// <summary>通道念空了：把 <see cref="OnIdle"/> 挪到游戏线程上通知（订阅方要碰游戏对象）。
    /// 只通知一次"从忙到闲"的跳变；订阅方自己 try/catch，这里再兜一层。</summary>
    static void NotifyIdle(Session session, int generation)
    {
        try
        {
            var h = OnIdle;
            if (h == null) return;
            FThreading.RunOnGameThread(() => { try { if (session.CanDeliver(generation)) h(); } catch { } });
        }
        catch { }
    }

    /// <summary>从后台线程用 Tolk 说话：挪回游戏线程再开口。
    /// 理由：Tolk 那条路（读屏驱动/COM）一直是游戏线程在用，别在后台线程上另开一路。</summary>
    static void SpeakViaTolk(Session session, string text, int generation)
    {
        try
        {
            FThreading.RunOnGameThread(() =>
            {
                // 任务可能已经投递，但执行前模块已经卸载；停止返回后旧程序集不得再开口。
                if (session.CanDeliver(generation)) A11yTolk.Speak(text, interrupt: true);
            });
        }
        catch
        {
            // 游戏线程投递失败时的同步备用分支也必须看当前会话是否还有效。
            if (session.CanDeliver(generation))
            {
                try { A11yTolk.Speak(text, interrupt: true); } catch { }
            }
        }
    }

    static string Head(string? t, int n = 20)
        => string.IsNullOrEmpty(t) ? "" : (t!.Length > n ? t.Substring(0, n) + "…" : t);
}
