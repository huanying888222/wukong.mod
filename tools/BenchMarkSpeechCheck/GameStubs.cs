using System.Collections.Generic;
using UnrealEngine.UMG;

namespace B1UI.GSUI
{
    public class GSUIPage
    {
        public int PageID { get; set; }
        public virtual B1UI.BUI_Widget? GetRootBUIWidget() => null;
    }

    /// <summary>只模拟性能测试页读取所需的“按名找子控件”。</summary>
    public static class GSUIUtil
    {
        public static UWidget? FindChildWidget(UWidget? widget, string name)
        {
            if (widget == null) return null;
            if (widget is UUserWidget uw) return FindInChildren(uw.Children, name);
            if (widget is UPanelWidget panel) return FindInChildren(panel.Children, name);
            return null;
        }

        static UWidget? FindInChildren(IEnumerable<UWidget> children, string name)
        {
            foreach (var child in children)
            {
                if (child == null) continue;
                if (child.GetFName() == name) return child;
                if (child is UUserWidget uw)
                {
                    var hit = FindInChildren(uw.Children, name);
                    if (hit != null) return hit;
                }
                else if (child is UPanelWidget panel)
                {
                    var hit = FindInChildren(panel.Children, name);
                    if (hit != null) return hit;
                }
            }
            return null;
        }
    }
}

namespace B1UI
{
    public class BUI_Widget : UnrealEngine.UMG.UWidget
    {
    }
}

namespace UnrealEngine.Runtime
{
    public class UObject
    {
        public virtual bool IsValidLowLevel() => true;
    }
}

namespace UnrealEngine.UMG
{
    public class UWidget : UnrealEngine.Runtime.UObject
    {
        public string WidgetName { get; set; } = "";
        public bool Invalid { get; set; }

        public virtual string GetFName() => WidgetName;
        public virtual string? GetText() => null;
        public override bool IsValidLowLevel() => !Invalid;
    }

    public class UTextBlock : UWidget
    {
        public string Text { get; set; } = "";
        public override string? GetText() => Text;
    }

    public class UUserWidget : UWidget
    {
        public UWidget? Root { get; set; }
        public List<UWidget> Children { get; } = new();
    }

    public class UPanelWidget : UWidget
    {
        public List<UWidget> Children { get; } = new();
        public virtual int GetChildrenCount() => Children.Count;
        public virtual UWidget? GetChildAt(int index)
            => index >= 0 && index < Children.Count ? Children[index] : null;
    }
}

public enum EnPageID
{
    Settings = 1,
    Defeated = 24,
    BenchMark = 74,
}

public static class GSG
{
    public static UIManager? UIMgr { get; set; }
}

public sealed class UIManager
{
    readonly List<B1UI.GSUI.GSUIPage> _pages = new();

    public void Show(B1UI.GSUI.GSUIPage page) => _pages.Add(page);
    public void Close(B1UI.GSUI.GSUIPage page) => _pages.Remove(page);
    public void Clear() => _pages.Clear();

    public IReadOnlyList<B1UI.GSUI.GSUIPage>? GetAllShowingPage() => _pages;

    public B1UI.GSUI.GSUIPage? GetStackTopUIPage()
        => _pages.Count == 0 ? null : _pages[_pages.Count - 1];
}

namespace WkAccess.BM.UI
{
    internal static class WidgetTreeDumper
    {
        public static UWidget? GetWidgetTreeRoot(UUserWidget widget) => widget.Root;
    }

    /// <summary>性能测试结果页（真实页面类名包含 BenchMark，PageID=74）。</summary>
    public sealed class UIBenchMark : B1UI.GSUI.GSUIPage
    {
        public UWidget? RootUserWidget;

        public UIBenchMark()
        {
            PageID = (int)EnPageID.BenchMark;
        }
    }

    public sealed class UIOtherPage : B1UI.GSUI.GSUIPage
    {
        public UWidget? RootUserWidget;

        public UIOtherPage(int pageId)
        {
            PageID = pageId;
        }
    }
}

namespace WkAccess.A11y.UI
{
    internal static class ToolNamespaceMarker
    {
    }
}

namespace WkAccess.A11y.UE
{
    internal static class ToolNamespaceMarker
    {
    }
}
