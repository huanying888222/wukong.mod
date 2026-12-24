using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Patches;

namespace WkAccess.BM.UI;

/// <summary>
/// 片尾自动报幕（2026-11-08 用户定稿）：**演职表一出来就念**。
///
/// <para><b>口径（用户原话）</b>：「识别到演职表一出来，就开始念演职表，先播报一句片尾报幕开始，
/// 然后就开始念，别管他能不能念完，念到多少是多少，直到片尾结束」。所以：
/// ① 页 71 一打开就开口，<b>不等</b>结局动画那一分半（会叠着动画声音，用户知道并接受）；
/// ② 从头按「段标题 + 条目」的顺序一条一条喂，念到哪算哪；
/// ③ 片尾一跳过/放完就<b>直接断掉</b>正在念的那句（<see cref="A11yTolk.Silence"/>）。</para>
///
/// <para><b>怎么喂（2026-11-08 用户改口径）</b>：走 mod 现成的**排队播报机制**
/// <see cref="PassiveSpeech"/>（「被动播报」那条通道：同一时刻只让一条占着喇叭，
/// NVDA 直连时句尾挂哨子、**哨子响 = 真念完了**，见 <see cref="NvdaDirect"/>）。
/// 具体做法：挂 <see cref="GameFrameTick"/> 100ms 一拍，<b>一句念完再发下一句</b>——
/// 判据是 <see cref="PassiveSpeech.IsSpeaking"/>（直连时是"真话"）。
/// 好处：念得快的人听到的是"一句接一句"、没有估时留下的空档；念得慢的人上一句还在念，
/// 我们就不发，天然不叠字。停的时候一次 <see cref="A11yTolk.Silence"/> 全清。</para>
///
/// <para><b>兜底节拍（2026-11-08 用户第二次拍板）</b>：那条腿用不了的时候（哨子通道被降级、
/// 非 NVDA、NVDA 太老），<b>固定每行 0.8 秒</b>（<see cref="FallbackLineMs"/>），
/// 用排队式开口（<c>interrupt: false</c>）——读屏念得慢就自己往后排，绝不掐半句。
/// 起因：2026-11-08 17:57 实机，用户手动掐了一次读屏，连着三条没等到哨子，
/// 通道按设计降级成 Tolk，之后退回「按字数自估」＝一行约 1.3 秒，比原来那个 0.8 秒版本还慢。
/// 所以兜底也统一到 0.8 秒：降级只是"没了真信号"，不该顺带把节奏也拖慢。</para>
///
/// <para><b>怎么认页</b>：复用现成的 <see cref="GSUIPagePropWatch.PageConstructed"/>
/// （任意页面构造的后置转发），页号 71 或类型 <c>UIEndCredits</c> 都认。
/// 停止条件只看两样：页不在台上了，或 <c>GetEndingCreditsStat() != Playing</c>
/// ——实测跳过时 0.3 秒内就变，100ms 一拍照样跟得上。</para>
/// </summary>
public static class EndCreditsAnnouncer
{
    /// <summary>直连排队模式下逐行发布的整行演职表文本与本行凭据（第三阶段第 3 项第六批及后续 215）。
    /// 由 ModMain 订阅后原样交 SpeechRouter；无直连备用节奏仍直接走 Tolk(interrupt:false)，不经过此事件。</summary>
    public static event Action<string, SpeechTicket>? OnAnnounce;

    const string T = "[片尾报幕]";
    /// <summary>泵的节拍：一句念完之后最多 100ms 就发下一句（读屏念完到下一句开口的间隔）。</summary>
    const int TickMs = 100;
    /// <summary>兜底节拍：排队播报那条腿用不了时（哨子通道被降级／非 NVDA／NVDA 太老），
    /// **每行固定 0.8 秒**（2026-11-08 用户拍板）。用排队式开口（<c>interrupt: false</c>）：
    /// 读屏念得慢由它自己往后排，一句接一句，绝不掐半句；片尾一停 <c>Tolk_Silence</c>
    /// 把嘴上和 NVDA 队里的一起清掉。</summary>
    const int FallbackLineMs = 800;

    static bool _installed;
    /// <summary>本次安装的身份；旧订阅回调释放时即使跨过 Stop/Apply 也只能失效。</summary>
    static object? _installToken;
    /// <summary>Apply 实际订到 GSUIPagePropWatch 的委托；Stop 按原委托对称退订，不碰其他订阅者。</summary>
    static Action<GSUIPage>? _pageBuiltHandler;
    static GSUIPage? _page;
    static GameFrameTick.Entry? _tick;
    /// <summary>本场片尾的身份；换页、Stop 或重新安装后，旧帧回调不得推进新场。</summary>
    static object? _sceneToken;
    static List<string>? _lines;
    static int _idx;
    static bool _started;
    static int _speechChars;
    /// <summary>兜底节拍下"下一行什么时候可以发"（TickCount）。只在 <see cref="QueueMode"/> 为假时用。</summary>
    static int _nextDueMs;
    /// <summary>最后一条交给逐行播报的原文，仅作日志/兼容观察；收工撤队只按 <see cref="_lastTicket"/>。</summary>
    static string _lastSent = "";
    /// <summary>本场最后一条直连逐行的独立凭据；只用于精确撤回队列里本场尚未开口的那一项。</summary>
    static SpeechTicket? _lastTicket;

    /// <summary>总开关（2026-11-28 用户要求）：<b>默认关</b>——片尾一出来不再自动念，
    /// 想听的人自己到设置菜单 →「片尾报幕」组第一条打开（用户原话：「默认是关的，只有玩家
    /// 主动打开才能播报片尾的演职表」）。
    /// <para>值落盘在 <c>WkConfig.json</c> 的 <c>credits.announce</c>，冷启动/热重载由
    /// <see cref="SettingsRegistry"/> 贴回来（那一步在 <see cref="Apply"/> 之前，见 ModMain.Init）。</para>
    /// <para>读它的地方只有两处：<see cref="OnPageBuilt"/>（关着就连定时器都不挂）与
    /// <see cref="Tick"/>（万一念到一半被关掉，当场收工）。</para></summary>
    public static bool Enabled { get; private set; }

    /// <summary>设置菜单/贴配置用：只改状态，不播报、不落盘（落盘在 <c>SettingsRegistry.SetBool</c>）。
    /// 关掉时若正在念，立刻按"跳过"那一套收工（撤掉还没开口的那条 → 记账 → 掐断）。</summary>
    public static void SetEnabled(bool on)
    {
        Enabled = on;
        A11yLog.Info($"{T} 自动播报开关 = {(on ? "开" : "关")}");
        if (!on && (_page != null || _tick != null)) StopCore("开关关了");
    }

    /// <summary>挂订阅（<c>ModMain.Init</c> 里调一次）。</summary>
    public static void Apply()
    {
        if (_installed) return;
        var install = new object();
        var handler = new Action<GSUIPage>(page => OnPageBuilt(page, install));
        _installed = true;
        _installToken = install;
        _pageBuiltHandler = handler;
        try
        {
            GSUIPagePropWatch.Subscribe(handler);
        }
        catch (Exception ex)
        {
            // 安装事件若抛错，撤掉可能已经挂上的同一委托并恢复“未安装”，允许以后重新 Apply。
            _pageBuiltHandler = null;
            _installToken = null;
            _installed = false;
            try { GSUIPagePropWatch.Unsubscribe(handler); } catch { }
            A11yLog.Warning($"{T} 挂页面构造订阅失败: {ex.GetType().Name}: {ex.Message}");
            throw;
        }
        A11yLog.Info(Enabled
            ? $"{T} 已挂：页 71 一开就念演职表（念不完正常，片尾一结束就断）"
            : $"{T} 已挂，但自动播报开关是关的（默认关；设置菜单→片尾报幕→播报片尾演职表 可打开）");
    }

    /// <summary>mod 卸载/热重载：把嘴闭上、把表摘了。</summary>
    public static void Stop()
    {
        var handler = _pageBuiltHandler;
        _pageBuiltHandler = null;
        _installToken = null;
        _installed = false;
        if (handler != null)
        {
            try { GSUIPagePropWatch.Unsubscribe(handler); }
            catch (Exception ex) { A11yLog.Warning($"{T} 摘页面构造订阅失败: {ex.GetType().Name}: {ex.Message}"); }
        }

        // 没有页面或任务时也要让安装失效；只有确实存在这一场时才走收尾，空闲停止不误发 Silence。
        if (_page != null || _tick != null || _started) StopCore("mod 卸载");
        else _sceneToken = null;
    }

    static void OnPageBuilt(GSUIPage page, object install)
    {
        try
        {
            if (!ReferenceEquals(install, _installToken) || !_installed) return;
            if (page == null) return;
            if (!IsCreditsPage(page)) return;
            // 总开关（2026-11-28）：关着就什么都不做——连定时器都不挂，页面上不留任何痕迹，
            // 只在日志里留一句"为什么没念"，以后查问题时一眼能分清是开关还是坏了。
            if (!Enabled)
            {
                A11yLog.Info($"{T} 片尾页打开，但自动播报开关是关的（设置菜单→片尾报幕→播报片尾演职表），不念");
                return;
            }
            if (ReferenceEquals(_page, page)) return;

            // 同一模块连续进入两个不同片尾页：先让上一场按原顺序收尾，再为新页建立独立帧身份，
            // 不能复用旧帧任务，否则已复制出去的旧回调会推进新场。
            if (_page != null || _tick != null || _started) StopCore("新片尾页");

            _page = page;
            _lines = null;
            _idx = 0;
            _started = false;
            _speechChars = 0;
            _lastSent = "";
            _lastTicket = null;
            _nextDueMs = 0;
            var scene = new object();
            _sceneToken = scene;

            A11yLog.Info($"{T} 片尾页打开（page{Safe(() => page.PageID, -1)}），等第一拍拿数据");
            _tick = GameFrameTick.Register($"{T} 自动报幕（{TickMs}ms）", TickMs, () => Tick(install, scene));
        }
        catch (Exception ex) { A11yLog.Warning($"{T} 认页异常: {ex.GetType().Name}: {ex.Message}"); }
    }

    static bool IsCreditsPage(GSUIPage? page)
    {
        if (page == null) return false;
        if (page is UIEndCredits) return true;
        return Safe(() => page.PageID, -1) == (int)EnPageID.EndCredits;
    }

    static void Tick(object install, object scene)
    {
        // 已经复制出去的旧页面/旧帧回调可能晚到；重新 Apply 会换安装身份，换页会换场身份。
        if (!ReferenceEquals(install, _installToken) || !ReferenceEquals(scene, _sceneToken) || !_installed) return;
        if (_page == null) { StopCore("页没了"); return; }
        // 兜底：开关在念到一半时被关掉（设置菜单能改，理论上片尾页里进不去菜单，但热重载/手改
        // WkConfig.json 也能让它变）→ 立刻按"跳过"收工，别把已经关掉的播报念完。
        if (!Enabled) { StopCore("开关关了"); return; }
        try
        {
            // 停止：页不在台上 / 状态已经不是 Playing（跳过或放完）
            bool showing = Safe(() => _page!.IsShowing.Value, false);
            bool playing = Safe(() => GSB1UIUtil.GetEndingCreditsStat() == EEndingCreditsStat.Playing, false);
            if (!showing) { StopCore("页不在台上了"); return; }
            if (!playing) { StopCore("片尾结束（跳过或放完）"); return; }

            if (!_started) { TryStart(); return; }

            var lines = _lines;
            if (lines == null || _idx >= lines.Count)
            {
                // 最后一条还在念（被动通道占着喇叭）→ 等它念完再收工，别把尾巴掐了
                if (Busy()) return;
                StopCore("念完了");
                return;
            }
            // ① 排队播报那条腿能用 → 一句念完再发下一句（哨子/自估兜着）
            if (QueueMode())
            {
                if (Busy()) return;   // 上一句还没念完：排队播报的规矩就是一句接一句
                var line = lines[_idx++];
                _speechChars += line.Length;
                _lastSent = line;
                var ticket = new SpeechTicket();
                _lastTicket = ticket;
                // 第三阶段第 3 项第六批：直连排队模式只发布整行，由 ModMain 交 SpeechRouter；
                // 排队、直连哨子和失败回退仍由 PassiveSpeech 决定。
                OnAnnounce?.Invoke(line, ticket);
                return;
            }

            // ② 兜底：固定每行 0.8 秒，排队式开口（读屏念得慢自己往后排，不掐半句）。
            // 2026-11-08 用户拍板：哨子通道被降级后，原来退回"按字数自估"是一行约 1.3 秒，
            // 比 0.8 秒那版还慢——降级只该丢真信号，不该顺带拖慢节奏。
            if (Environment.TickCount - _nextDueMs < 0) return;
            // 读屏识别可能先于直连队列变化。上一行还在排队时保留撤回凭据，下一拍再试。
            if (PassiveSpeech.IsQueued(_lastTicket)) return;
            var fb = lines[_idx++];
            _speechChars += fb.Length;
            _lastSent = fb;
            // 备用 Tolk 逐行不进入被动队列，不产生可撤回项。
            _lastTicket = null;
            A11yTolk.Speak(fb, interrupt: false);
            _nextDueMs = Environment.TickCount + FallbackLineMs;
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"{T} 报幕异常: {ex.GetType().Name}: {ex.Message}");
            StopCore("异常");
        }
    }

    /// <summary>第一拍：拿“页 71 此刻真正在放的那份”，摊平，开口。</summary>
    static void TryStart()
    {
        if (_page == null) return;
        var sections = EndCreditsCatalog.FromRuntimePage(_page);
        if (sections == null || sections.Count == 0) return;   // 数据还没就绪：下一拍再试

        var lines = new List<string>();
        foreach (var s in sections)
        {
            if (!string.IsNullOrWhiteSpace(s.Title)) lines.Add(s.Title);
            lines.AddRange(s.Lines);
        }
        if (lines.Count == 0) { StopCore("表是空的"); return; }

        _lines = lines;
        _idx = 0;
        _started = true;

        const string First = "片尾报幕开始";
        A11yTolk.Speak(First, interrupt: true);   // 抢断式报幕：先把这一句说出去，后面才一条条排队
        // 兜底节拍的第一行从"开场白念完"起算（按字数估，约 1.5 秒），别让 0.8 秒把开场白掐成半句；
        // 排队播报那条腿不看这个值。
        _nextDueMs = Environment.TickCount + A11yTolk.EstimateSpeechMs(First);

        A11yLog.Info($"{T} 开始：{sections.Count} 段 / {lines.Count} 行，"
                     + (QueueMode()
                         ? "走排队播报（一句念完再发下一句）"
                         : $"排队播报用不了（哨子通道停用/非 NVDA）→ 兜底每行 {FallbackLineMs}ms 排队发")
                     + "，念不完正常");
    }

    /// <summary>排队播报那条腿现在能不能用：读屏是 NVDA（Tolk 认到）**且**哨子的直连通道没被降级。
    /// 用不了就走 <see cref="FallbackLineMs"/> 的固定节拍——2026-11-08 实机：用户手动掐了一次读屏，
    /// 连着三次没等到哨子，通道按设计降级，之后退回"按字数自估"（一行约 1.3 秒）。
    /// 用户拍板：兜底也按 0.8 秒一行，降级只该丢真信号，不该顺带把节奏拖慢。</summary>
    static bool QueueMode()
    {
        try { return A11yTolk.IsNvdaReader() && NvdaDirect.DirectOn; }
        catch { return false; }
    }

    /// <summary>喇叭是不是还占着（2026-11-08 用户口径：用 mod 现成的排队播报机制）。
    /// <para>① <see cref="PassiveSpeech.IsSpeaking"/>：被动播报通道还在念/刚入队。NVDA 直连时这是
    /// **真话**（句尾哨子响才算念完），也就是"一句念完再发下一句"的准信。</para>
    /// <para>② <see cref="A11yTolk.IsLikelySpeaking"/>：兜底。非 NVDA／老 NVDA／直连停用时，
    /// <see cref="PassiveSpeech.Announce"/> 会退回 Tolk，而 Tolk 那边问不到"念完没有"，
    /// 只能按字数自估（NVDA 的 Tolk 驱动 <c>Tolk_IsSpeaking</c> 恒 false，老账）。
    /// 注意：兜底节拍（每行 0.8 秒）**不拿它挡发下一句**——那样等于又回到自估的 1.3 秒；
    /// 它只在"表已经发完、等最后一句念完再收工"那一处用。</para></summary>
    static bool Busy()
    {
        try { if (PassiveSpeech.IsSpeaking) return true; } catch { }
        try { if (A11yTolk.IsLikelySpeaking) return true; } catch { }
        return false;
    }

    static void StopCore(string reason)
    {
        bool started = _started;
        int sent = _idx;
        int total = _lines?.Count ?? 0;

        if (started)
        {
            // 用户口径：片尾一结束就把正在念的那句直接断掉，不留半句拖尾。
            // 三件事，顺序不能反：
            // ① 先把"还没开口"的那条从排队通道里撤掉（工作线程可能还没取走它，
            //    不撤就会在收工之后自己冒出来一句；兜底节拍下它不在我们自己队里，撤不到，
            //    那些由下面 Tolk_Silence 连同 NVDA 自己排的队一起清）；
            // ② 再给被动通道记一笔"这是被抢断"——否则它会把"哨子没响"当成通道不灵，
            //    连着三次（跳过三回）就整条直连降级成 Tolk 了（见 PassiveSpeech 的 NoMark 分支）；
            // ③ 最后 Silence 掐断正在念的那句。
            try { if (_lastTicket != null) PassiveSpeech.TryRemoveQueued(_lastTicket); } catch { }
            try { PassiveSpeech.NotifyActiveInterrupt(); } catch { }
            try { A11yTolk.Silence(); } catch { }
        }

        A11yLog.Info($"{T} 停：{reason}（已念 {sent}/{total} 行，约 {_speechChars} 字）");

        var e = _tick;
        _tick = null;
        if (e != null) { try { GameFrameTick.Unregister(e); } catch { } }

        _page = null;
        _lines = null;
        _idx = 0;
        _started = false;
        _speechChars = 0;
        _lastSent = "";
        _lastTicket = null;
        _nextDueMs = 0;
        _sceneToken = null;
    }

    static T Safe<T>(Func<T> f, T fallback)
    {
        try { return f(); } catch { return fallback; }
    }
}
