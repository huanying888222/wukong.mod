using System.Collections.Generic;

namespace WkAccess.BM.UI
{
    /// <summary>引导弹窗只验证文本拼装和提交路径；按键图标解析不是本项范围。</summary>
    internal static class InputKeyDisplay
    {
        public static string Resolve(string? text) => text ?? "";
    }

    public sealed class UIGuidePopbox : B1UI.GSUI.GSUIPage
    {
        public string? TxtTitle;
        public string? TxtGuide;
        public string? TxtInputGuide;

        public UIGuidePopbox(string? title = null, string? guide = null, string? input = null)
        {
            TxtTitle = title;
            TxtGuide = guide;
            TxtInputGuide = input;
        }
    }
}

namespace WkAccess.BM.Locale
{
    internal static class KeyNameLocale
    {
        public static string ScrubInputIconNames(string text) => text;
    }
}

namespace WkAccess.A11y.UE
{
    internal static class PlatformPlaceholder
    {
    }
}

namespace B1UI.GSUI
{
    public class GSUIPage
    {
    }
}

namespace UnrealEngine.Runtime
{
    public class UObject
    {
    }
}

namespace UnrealEngine.UMG
{
    public class UWidget : UnrealEngine.Runtime.UObject
    {
    }

    public class UTextBlock : UWidget
    {
        public string? GetText() => "";
    }
}

public enum EnPageID
{
    GuidePopbox = 67,
    Defeated = 24,
}

public static class GSG
{
    public static UIManager? UIMgr { get; set; }
}

public sealed class UIManager
{
    readonly List<B1UI.GSUI.GSUIPage> _pages = new();

    public void Show(B1UI.GSUI.GSUIPage page) => _pages.Add(page);

    public IReadOnlyList<B1UI.GSUI.GSUIPage>? GetAllShowingPage() => _pages;

    public B1UI.GSUI.GSUIPage? GetStackTopUIPage()
        => _pages.Count == 0 ? null : _pages[_pages.Count - 1];
}
