namespace WkAccess.BM.Features.Page;

/// <summary>
/// 引导弹窗（<c>UIGuidePopbox</c>，页 67）这一次显示时读到的普通数据。
/// 只承载"页面在不在、三个控件原文是什么"，不含占位判断、拼句、防重等策略。
/// </summary>
public readonly struct PageGuidePopboxData
{
    public PageGuidePopboxData(bool pagePresent, string? title, string? guide, string? input)
    {
        PagePresent = pagePresent;
        Title = title;
        Guide = guide;
        Input = input;
    }

    /// <summary>本次是否真的读到了页面实例（找不到时整组字段为 null）。</summary>
    public bool PagePresent { get; }

    /// <summary><c>TxtTitle</c> 原文。</summary>
    public string? Title { get; }

    /// <summary><c>TxtGuide</c> 原文。</summary>
    public string? Guide { get; }

    /// <summary><c>TxtInputGuide</c> 原文（仍未解析按键图标，也未清富文本）。</summary>
    public string? Input { get; }

    public static PageGuidePopboxData Missing => new(false, null, null, null);
}

/// <summary>
/// 只读层：找当前显示的引导弹窗，并把标题/正文/按键引导三个字段读成 <see cref="PageGuidePopboxData"/>。
/// 2026-08-12 起查找与 <c>PopupSpeaker</c> 一致，用 <c>GetAllShowingPage</c> 遍历而不是只看栈顶
/// （弹窗打开时栈顶可能被掉落展示等盖住）。读法不变：页面实例字段反射。
/// </summary>
public static class PageGuidePopboxReader
{
    static readonly System.Reflection.BindingFlags _flags =
        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
        | System.Reflection.BindingFlags.Instance;

    internal static bool IsGuide(GSUIPage? page)
        => page != null && page.GetType().Name == "UIGuidePopbox";

    internal static PageGuidePopboxData Read(GSUIPage page)
        => new(true, ReadFieldText(page, "TxtTitle"), ReadFieldText(page, "TxtGuide"),
            ReadFieldText(page, "TxtInputGuide"));

    // 只返回本次调用所需的引用。弹窗被遮住时仍查全部显示页，不猜列表先后。
    internal static GSUIPage? FindShowingPage(GSUIPage? current, Func<GSUIPage, bool> retired)
    {
        try
        {
            var top = GSG.UIMgr?.GetStackTopUIPage();
            if (IsGuide(top)) return top;
        }
        catch { }
        try
        {
            var pages = GSG.UIMgr?.GetAllShowingPage();
            if (pages == null) return null;
            GSUIPage? sole = null, fresh = null;
            int count = 0, candidates = 0;
            bool visible = false;
            foreach (var page in pages)
            {
                if (page == null || !IsGuide(page)) continue;
                count++;
                sole = page;
                if (ReferenceEquals(page, current)) visible = true;
                else if (!retired(page)) { candidates++; fresh = page; }
            }
            if (count == 1) return sole;
            if (candidates == 1) return fresh;
            return visible ? current : null;
        }
        catch { return null; }
    }

    /// <summary>
    /// 字段值转文本：普通 TextBlock 取 <c>GetText</c>；其它控件先试 <c>GetText</c>；
    /// UE 对象未读到文本时返回 null（避免把类名当文本读出来）。
    /// </summary>
    static string? ReadFieldText(object page, string name)
    {
        try
        {
            var v = page.GetType().GetField(name, _flags)?.GetValue(page);
            if (v is UnrealEngine.UMG.UTextBlock tb) return tb.GetText()?.ToString();
            if (v is UnrealEngine.UMG.UWidget w)
            {
                var m = w.GetType().GetMethod("GetText", Type.EmptyTypes);
                var s = m?.Invoke(w, null)?.ToString();
                if (!string.IsNullOrEmpty(s)) return s;
            }
            if (v is UObject) return null;
            return v?.ToString();
        }
        catch { }
        return null;
    }
}
