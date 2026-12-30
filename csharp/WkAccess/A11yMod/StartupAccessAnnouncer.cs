using WkAccess.A11y;
using WkAccess.BM.UI;
using CultureInfo = System.Globalization.CultureInfo;

namespace WkAccess.A11yMod;

/// <summary>
/// 第 33、35 项的播报策略：只说开场实际出现的画面、编译页实际可见时的进度和正常完成。
///
/// <para><b>线程与调度：</b>所有入口都是游戏原生回调经 <see cref="StartupAccess"/> 转来的
/// 游戏线程事实。本类没有定时器、线程、后台任务或帧循环；唯一的时间读数是
/// <see cref="MonotonicClock.Now"/>，只在编译页自己的 Tick / OnStateChanged 回调里用于 10 秒节流。</para>
///
/// <para><b>身份：</b>公告视图、标题页和编译页均按实例引用认领。新实例到来先清旧身份；
/// 页面销毁、Stop 只清自己。Stop 同时退订全部事实，再次 Start 重新认领，旧实例没有新轮资格。</para>
///
/// <para><b>第 34 项边界：</b>本类不解析也不调用 OnUIActionAnyKey，不模拟按键、不替玩家翻页；
/// 标题只在原生状态已进入 AnyKeyShow 且显示/输入条件满足时念一次。</para>
/// </summary>
internal static class StartupAccessAnnouncer
{
    internal const string AdviceText =
        "健康游戏忠告。抵制不良游戏，拒绝盗版游戏。注意自我保护，谨防受骗上当。"
        + "适度游戏益脑，沉迷游戏伤身。合理安排时间，享受健康生活。";
    internal const string LogoSentence = "游戏科学。";
    internal const string TitleSentence = "黑神话：悟空。";
    internal const string CompileDoneSentence = "着色器编译完成。";
    internal const int ProgressIntervalMs = 10_000;
    const string ProgressPrefix = "正在进行着色器编译，";
    const string PercentSuffix = "%。";

    static volatile bool _active;
    // 原生页面销毁前会置 IsShowing=false。只弱引用最新父页，不保留公告控件树。
    static WeakReference<UILoginNotice>? _noticePage;
    static bool _adviceSpoken, _logoSpoken;

    static GSUIPage? _title;
    static bool _titleSpoken;
    static GSUIBiProp<bool>.ValueChangedHandler? _titleShowingHandler;

    static UIShaderCompiling? _shader;
    static bool _shaderProgressStarted;
    static long _nextProgressAt;
    static string? _lastShaderPercent;

    static readonly HashSet<string> WarnedKeys = new(StringComparer.Ordinal);

    /// <summary>订阅事实并开始新一轮。重复调用先摘旧订阅、清本轮身份，绝不叠加。</summary>
    internal static void Start()
    {
        Unsubscribe();
        ResetAll();
        _active = true;
        StartupAccess.NoticeConstructed += OnNoticeConstructed;
        StartupAccess.NoticeShown += OnNoticeShown;
        StartupAccess.TitleConstructed += OnTitleConstructed;
        StartupAccess.TitleStateSignal += OnTitleStateSignal;
        StartupAccess.TitleDestroyed += OnTitleDestroyed;
        StartupAccess.ShaderConstructed += OnShaderConstructed;
        StartupAccess.ShaderTicked += OnShaderTicked;
        StartupAccess.ShaderStateChanged += OnShaderStateChanged;
        StartupAccess.ShaderDestroyed += OnShaderDestroyed;
    }

    /// <summary>退订全部事实并作废旧实例。可在任意时刻重复调用。</summary>
    internal static void Stop()
    {
        Unsubscribe();
        ResetAll();
    }

    static void Unsubscribe()
    {
        _active = false;
        StartupAccess.NoticeConstructed -= OnNoticeConstructed;
        StartupAccess.NoticeShown -= OnNoticeShown;
        StartupAccess.TitleConstructed -= OnTitleConstructed;
        StartupAccess.TitleStateSignal -= OnTitleStateSignal;
        StartupAccess.TitleDestroyed -= OnTitleDestroyed;
        StartupAccess.ShaderConstructed -= OnShaderConstructed;
        StartupAccess.ShaderTicked -= OnShaderTicked;
        StartupAccess.ShaderStateChanged -= OnShaderStateChanged;
        StartupAccess.ShaderDestroyed -= OnShaderDestroyed;
    }

    static void ResetAll()
    {
        DetachTitleShowing();
        _noticePage = null;
        _adviceSpoken = _logoSpoken = _titleSpoken = false;
        _title = null;
        ResetShader();
        WarnedKeys.Clear();
    }

    // ── 第 33 项：公告子画面 ──────────────────────────────────────────────

    static void OnNoticeConstructed(UILoginNotice page)
    {
        if (_active && page != null) _noticePage = new WeakReference<UILoginNotice>(page);
    }

    static void OnNoticeShown(VILoginNotice view)
    {
        if (!_active || view == null || _noticePage == null || !_noticePage.TryGetTarget(out var page)) return;
        try
        {
            if (!StartupAccess.IsCurrentNotice(page, view)) return;
            var kind = StartupAccess.ReadNoticeKind(view);
            if (kind == EnLoginNoticeState.HealthAdvice)
            {
                if (_adviceSpoken) return;
                _adviceSpoken = true;
                Say(AdviceText);
            }
            else if (kind == EnLoginNoticeState.Logo)
            {
                if (_logoSpoken) return;
                _logoSpoken = true;
                Say(LogoSentence);
            }
            // Declaration / ArchiveMark 不归本策略念；存档标记仍由原 LoginNoticeAnnouncer 负责。
        }
        catch (Exception ex) { WarnOnce("notice-read", "读取公告子画面", ex); }
    }

    // ── 第 33 项：标题 ────────────────────────────────────────────────────

    static void OnTitleConstructed(GSUIPage page)
    {
        if (!_active || page == null) return;
        try
        {
            if (ReferenceEquals(_title, page)) return;
            DetachTitleShowing();
            _titleSpoken = false;
            _title = page;
            // 捕获这一份页面：即使旧 prop 残留了委托，也不能在重启后借新页说话。
            GSUIBiProp<bool>.ValueChangedHandler handler = (_, _, now) =>
            {
                if (now) OnTitleStateSignal(page);
            };
            _titleShowingHandler = handler;
            page.IsShowing.OnValueChanged += handler;
            // 动画完成和页面恢复输入可能先后发生。每次只复核当前实例的真实状态。
            page.CanInput.OnValueChanged += handler;
            OnTitleStateSignal(page);
        }
        catch (Exception ex) { WarnOnce("title-attach", "挂标题显示事实", ex); }
    }

    internal static void ResumeTitle()
    {
        if (_title is { } page) OnTitleStateSignal(page);
    }

    static void OnTitleStateSignal(GSUIPage page)
    {
        if (!_active || BM.SceneMonitor.LoadingLocked || page == null || !ReferenceEquals(_title, page) || _titleSpoken) return;
        try
        {
            string? state = StartupAccess.ReadTitleState(page);
            // EUIState 是游戏程序集的私有枚举，按名比对，不增加编译期依赖。
            if (!string.Equals(state, "AnyKeyShow", StringComparison.Ordinal)) return;
            if (!StartupAccess.IsTitleAudible(page)) return;
            _titleSpoken = true;
            Say(TitleSentence);
        }
        catch (Exception ex) { WarnOnce("title-read", "读取标题状态", ex); }
    }

    static void OnTitleDestroyed(GSUIPage page)
    {
        if (!ReferenceEquals(_title, page)) return;
        DetachTitleShowing();
        _title = null;
        _titleSpoken = false;
    }

    static void DetachTitleShowing()
    {
        var handler = _titleShowingHandler;
        _titleShowingHandler = null;
        if (handler == null) return;
        var page = _title;
        if (page == null) return;
        page.IsShowing.OnValueChanged -= handler;
        page.CanInput.OnValueChanged -= handler;
    }

    // ── 第 35 项：着色器编译 ──────────────────────────────────────────────

    static void OnShaderConstructed(UIShaderCompiling page)
    {
        if (!_active || page == null || ReferenceEquals(_shader, page)) return;
        // 新页一构造就是新的编译会话；旧页以后迟到的任何回调都没有身份。
        _shader = page;
        _shaderProgressStarted = false;
        _nextProgressAt = 0;
        _lastShaderPercent = null;
    }

    static void OnShaderTicked(UIShaderCompiling page)
    {
        if (!_active || page == null || !ReferenceEquals(_shader, page)) return;
        try { TryAnnounceShaderProgress(page); }
        catch (Exception ex) { WarnOnce("shader-tick", "读取着色器进度", ex); }
    }

    static void TryAnnounceShaderProgress(UIShaderCompiling page)
    {
        long now = MonotonicClock.Now;
        if (_shaderProgressStarted && now < _nextProgressAt) return;
        if (!StartupAccess.IsShaderAudible(page)) return;
        if (!StartupAccess.TryReadShaderProgress(page, out float ratio)) return;
        if (float.IsNaN(ratio) || ratio < 0f || ratio > 1f) return;

        _shaderProgressStarted = true;
        _nextProgressAt = now + ProgressIntervalMs;
        string percent = (ratio * 100f).ToString("0.00", CultureInfo.InvariantCulture);
        if (_lastShaderPercent == percent) return;
        _lastShaderPercent = percent;
        Say(ProgressPrefix + percent + PercentSuffix);
    }

    static void OnShaderStateChanged(
        UIShaderCompiling page, EFullCompilationState oldState, EFullCompilationState newState)
    {
        if (!_active || page == null || !ReferenceEquals(_shader, page)) return;
        try
        {
            if (newState == EFullCompilationState.Compiling)
            {
                TryAnnounceShaderProgress(page);
                return;
            }
            if (newState != EFullCompilationState.Finish) return;

            // 管理器只有「清缓存/清内存正常结束」才从 WaitClearMemoryFinish 升到 Finish。
            // 取消是 WaitUserConfirm→Finish；报错后继续是 WaitUserCheckDiskSize→Finish。
            bool completedNormally = oldState == EFullCompilationState.WaitClearMemoryFinish;
            bool audible = completedNormally && StartupAccess.IsShaderAudible(page);
            ResetShader();
            if (audible) Say(CompileDoneSentence);
        }
        catch (Exception ex) { WarnOnce("shader-state", "确认着色器结束状态", ex); }
    }

    static void OnShaderDestroyed(UIShaderCompiling page)
    {
        if (!ReferenceEquals(_shader, page)) return;
        ResetShader();
    }

    static void ResetShader()
    {
        _shader = null;
        _shaderProgressStarted = false;
        _nextProgressAt = 0;
        _lastShaderPercent = null;
    }

    // ── 共用输出与故障记录 ────────────────────────────────────────────────

    static void Say(string text)
    {
        A11yLog.Info("[开场] " + text);
        A11yTolk.Speak(text, interrupt: false);
    }

    static void WarnOnce(string key, string action, Exception ex)
    {
        if (!WarnedKeys.Add(key)) return;
        A11yLog.Warning($"[开场] {action}异常（首条）: {ex.GetType().Name}");
    }
}
