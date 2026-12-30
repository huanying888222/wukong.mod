using WkAccess.A11yMod.NativeUI;
using static WkAccess.A11yMod.NativeUI.StartupWidgets;

namespace WkAccess.BM.UI;

/// <summary>页 74 的事件和原生结果控件。只有在游戏线程确认结果时才读取 UI。</summary>
internal static class BenchMarkPage
{
    internal enum Change { Activated, Left, Check }
    internal static event Action<Change>? Changed;

    internal static void NotifyPageActivated(EnPageID pageId)
        => Changed?.Invoke(pageId == EnPageID.BenchMark ? Change.Activated : Change.Left);

    internal static void NotifyPageClosed(EnPageID pageId)
    {
        if (pageId == EnPageID.BenchMark) Changed?.Invoke(Change.Left);
    }

    // 只处理热重载、激活和 CurrentData 变更后尚待控件刷新的少数检查。
    internal static void Poll() => Changed?.Invoke(Change.Check);

    internal static UIBenchMark? Top() =>
        FThreading.IsInGameThread() && GSG.UIMgr?.GetStackTopUIPage() is UIBenchMark page &&
        page.IsShowing.Value && page.IsActiveShowing() ? page : null;

    // RefreshReportPage 对画质和系统行共用 SysInfoItems。读取实际生成的行，
    // 插帧条目也随游戏的语言和设置显示，不扫描折叠控件或旧版固定行数。
    internal static IEnumerable<(string Title, string Content, bool System)> Info(DSBenchMark data)
    {
        foreach (var row in data.SysInfoItems)
        {
            if (row?.GetRootUserWidget() is not { } root || !Visible(root)) continue;
            string title = Text(row, "Txt_Title");
            string content = Text(row, "Txt_Content");
            bool system = root.GetFName().ToString().StartsWith("BI_BenchMarkSystemInfo_", StringComparison.Ordinal);
            yield return (title, content, system);
        }
    }
}
