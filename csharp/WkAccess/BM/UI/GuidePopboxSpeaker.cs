using WkAccess.BM.Locale;

namespace WkAccess.BM.UI;

/// <summary>页 67 的游戏通知入口。只保留一组回调，旁听者独立订阅输出。</summary>
public static class GuidePopboxSpeaker
{
    public static event Action<string>? OnAnnounce;
    static Action? _reset, _opened;
    static Action<GSUIPage?>? _updated;
    static volatile bool _active;

    internal static void Connect(Action reset, Action opened, Action<GSUIPage?> updated)
    {
        _reset = reset;
        _opened = opened;
        _updated = updated;
    }

    public static void Start()
    {
        _reset?.Invoke();
        _active = true;
    }

    public static void Stop()
    {
        _active = false;
        _reset?.Invoke();
    }

    public static void NotifyPageActivated(EnPageID pageId)
    {
        if (_active && pageId == EnPageID.GuidePopbox) _opened?.Invoke();
    }

    public static void NotifyPageClosed(EnPageID pageId)
    {
        if (_active && pageId == EnPageID.GuidePopbox) _reset?.Invoke();
    }

    public static void NotifyPageContentUpdated(GSUIPage? page)
    {
        if (_active) _updated?.Invoke(page);
    }

    internal static void Publish(string text)
    {
        if (_active) OnAnnounce?.Invoke(text);
    }

    // 引导、教学条与普通弹窗共用，清洗不依赖引导页启停或业务策略。
    internal static string Clean(string s)
    {
        s = KeyNameLocale.ScrubInputIconNames(s);
        s = System.Text.RegularExpressions.Regex.Replace(s, @"</?[A-Za-z0-9_]*(\s+[^>]*)?>", "");
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim();
        return s;
    }
}
