using WkAccess.A11y;

namespace WkAccess.BM.UI;

/// <summary>
/// 开场与着色器页的原生事实出口。只把游戏回调转成事实，不在数据层决定播报时机、去重或文案；
/// 这些策略全部在 <c>WkAccess.A11yMod.StartupAccessAnnouncer</c>。
///
/// <para>核对自本副本引用程序集（B1UI_GSE.Script / BtlSvr.Main）：<br/>
/// • <c>VILoginNotice.ShowNotice(Action)</c> 是页 61 内各子画面开始展示的入口；同一公告页还承载
///   ArchiveMark，必须按子画面的 <c>GetLoginNotice()</c> 区分，不能按页号猜。<br/>
/// • <c>UIStartGame</c> 是 internal，真正的 <c>UIState</c>（EUIState）是私有枚举字段；进入
///   AnyKeyShow 的写入点只有动画完成回调和 <c>OnUIAniSequenceImpl("EnableAnykey")</c>，
///   没有对应的事件属性。这里只转出原生回调后的状态事实，不提供轮询入口。<br/>
/// • <c>UIShaderCompiling.OnUIPageTickImpl</c> / <c>OnStateChanged</c> 是页面自己的回调；
///   进度来自 <c>BGW_PSOAdaptorMgr.GetCurrentCompliedPercent()</c>，只在该页自己的回调里读。<br/>
/// • 以上回调都是游戏线程上的普通托管方法；本类不排队、不起线程、不调用任何输入入口。</para>
/// </summary>
internal static class StartupAccess
{
    internal static event Action<UILoginNotice>? NoticeConstructed;
    internal static event Action<VILoginNotice>? NoticeShown;
    internal static event Action<GSUIPage>? TitleConstructed;
    internal static event Action<GSUIPage>? TitleStateSignal;
    internal static event Action<GSUIPage>? TitleDestroyed;
    internal static event Action<UIShaderCompiling>? ShaderConstructed;
    internal static event Action<UIShaderCompiling>? ShaderTicked;
    internal static event Action<UIShaderCompiling, EFullCompilationState, EFullCompilationState>? ShaderStateChanged;
    internal static event Action<UIShaderCompiling>? ShaderDestroyed;

    internal static void ObserveNoticeConstructed(UILoginNotice page)
        => NoticeConstructed?.Invoke(page);
    internal static void ObserveNoticeShown(VILoginNotice view)
        => NoticeShown?.Invoke(view);

    internal static void ObserveTitleConstructed(GSUIPage page)
        => TitleConstructed?.Invoke(page);
    internal static void ObserveTitleStateSignal(GSUIPage page)
        => TitleStateSignal?.Invoke(page);
    internal static void ObserveTitleDestroyed(GSUIPage page)
        => TitleDestroyed?.Invoke(page);

    internal static void ObserveShaderConstructed(UIShaderCompiling page)
        => ShaderConstructed?.Invoke(page);
    internal static void ObserveShaderTicked(UIShaderCompiling page)
        => ShaderTicked?.Invoke(page);
    internal static void ObserveShaderStateChanged(
        UIShaderCompiling page, EFullCompilationState oldState, EFullCompilationState newState)
        => ShaderStateChanged?.Invoke(page, oldState, newState);
    internal static void ObserveShaderDestroyed(UIShaderCompiling page)
        => ShaderDestroyed?.Invoke(page);

    // UpdateNotice 会先移动 NoticeIdx，再对对应的子画面调用 ShowNotice。
    // 同一页也会为本次不展示的条目创建对象，仅凭构造记录无法确认正在显示哪一屏。
    internal static bool IsCurrentNotice(UILoginNotice page, VILoginNotice view)
        => page.IsShowing.Value
           && ReflectCache.FieldValue(page, "NoticeList") is List<VILoginNotice> items
           && ReflectCache.FieldValue(page, "NoticeIdx") is int index
           && (uint)index < (uint)items.Count
           && ReferenceEquals(items[index], view);

    /// <summary>只读当前子画面的身份。</summary>
    internal static EnLoginNoticeState ReadNoticeKind(VILoginNotice view) => view.GetLoginNotice();

    /// <summary>读原生私有 EUIState 字段的枚举名；不改它，也不在这里播报。</summary>
    internal static string? ReadTitleState(GSUIPage page)
        => ReflectCache.FieldValue(page, "UIState")?.ToString();

    /// <summary>标题页此刻确实在台上、在栈顶、没有阻塞且没有共存确认框。</summary>
    internal static bool IsTitleAudible(GSUIPage page)
        => page.IsShowing.Value
           && !page.GetIsBlockInput()
           && !ConfirmSpeaker.IsHandling
           && ReferenceEquals(GSG.UIMgr?.GetStackTopUIPage(), page);

    /// <summary>
    /// 只读当前编译页自己的 manager；未处于 Compiling 时连进度 getter 都不调用。
    /// 比例的有效区间由策略层核对。
    /// </summary>
    internal static bool TryReadShaderProgress(UIShaderCompiling page, out float ratio)
    {
        ratio = 0f;
        if (ReflectCache.FieldValue(page, "_psoAdaptorMgr") is not BGW_PSOAdaptorMgr mgr ||
            mgr.State != EFullCompilationState.Compiling)
            return false;
        ratio = mgr.GetCurrentCompliedPercent();
        return true;
    }

    /// <summary>
    /// 编译页可见且没有被确认框盖住。IsShowing 是页面自己的显示事实；
    /// ConfirmSpeaker.IsHandling 与 GameState 的 86 页账沿用现有确认播报口径。
    /// </summary>
    internal static bool IsShaderAudible(UIShaderCompiling page)
        => page.IsShowing.Value
           && !ConfirmSpeaker.IsHandling
           && !GameState.IsPageOpen((int)EnPageID.ShaderCompilingConfirm);
}
