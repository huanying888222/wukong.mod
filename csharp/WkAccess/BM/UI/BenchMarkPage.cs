using System.Reflection;
using WkAccess.A11y;
using WkAccess.A11y.UI;
using WkAccess.A11y.UE;
using UnrealEngine.UMG;

namespace WkAccess.BM.UI;

/// <summary>页 74 的页面信号和控件原文。只在游戏线程当次回调内读取，不缓存 UE 对象。</summary>
internal sealed class BenchMarkPage
{
    internal enum Change { Activated, Left, Check }
    internal static event Action<Change>? Changed;

    internal static void NotifyPageActivated(EnPageID pageId)
        => Changed?.Invoke(pageId == EnPageID.BenchMark ? Change.Activated : Change.Left);

    internal static void NotifyPageClosed(EnPageID pageId)
    {
        if (pageId == EnPageID.BenchMark) Changed?.Invoke(Change.Left);
    }

    // 沿用 SceneMonitor 原有的检查机会，热重载时页面可能已经显示，没有激活通知。
    internal static void Poll() => Changed?.Invoke(Change.Check);

    const int MaxDepth = 16;
    static bool _dumped;
    static readonly BindingFlags _flags =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    readonly GSUIPage _page;
    BenchMarkPage(GSUIPage page) => _page = page;
    internal string Name => _page.GetType().Name;

    internal static BenchMarkPage? Top()
    {
        var page = GSG.UIMgr?.GetStackTopUIPage();
        return IsBenchPage(page) ? new BenchMarkPage(page!) : null;
    }

    static bool IsBenchPage(GSUIPage? page)
        => page != null
           && page.GetType().Name.IndexOf("BenchMark", StringComparison.OrdinalIgnoreCase) >= 0;

    internal Fields? GetFields()
    {
        var root = PageRoot(_page);
        return root == null ? null : new Fields(root);
    }

    // 延迟读取。探测时只访问平均帧率标题和值，其他字段按需查询。
    internal sealed class Fields
    {
        readonly UWidget _root;
        internal Fields(UWidget root) => _root = root;
        internal string? AverageTitle => Txt(_root, "TxtTitle_AFR");
        internal string? AverageValue => Txt(_root, "Txt_FPSAbs");
        internal string? Title => Txt(_root, "TxtTitle_Results");
        internal string? Timestamp => Txt(_root, "Txt_timeStamp");
        internal string? LowGpuTip => Txt(_root, "Txt_GPULowTips");
        internal List<string> ResultsText => Collect(FindIn(_root, "ResultsCon"));
        internal void DumpOnce() => Dump(_root);

        internal Metric Average => ReadMetric("TxtTitle_AFR", "Txt_FPSAbs", "TxtUnit_5");
        internal Metric Maximum => ReadMetric("TxtTitle_MaxFR", "Txt_FPSMax", "TxtUnit");
        internal Metric Minimum => ReadMetric("TxtTitle_MinFR", "Txt_FPSMin", "TxtUnit_1");
        internal Metric Percentile95 => ReadMetric("TxtTitle_95", "Txt_FPS95", "TxtUnit_2");
        internal Metric Cpu => ReadMetric("TxtTitle_ACL", "Txt_CPUAbs", "TxtUnit_3");
        internal Metric Gpu => ReadMetric("TxtTitle_AGL", "Txt_GPUAbs", "TxtUnit_4");
        internal Metric VideoMemory => ReadMetric("TxtTitle_VRAM", "Txt_VideoMem", "TxtUnit_6");

        Metric ReadMetric(string title, string value, string unit)
            => new Metric(Txt(_root, value), Txt(_root, title), Txt(_root, unit));

        internal IEnumerable<(string? Title, string? Content)> Graphics => Rows("BI_BenchMarkGraphicInfo_", 16);
        internal IEnumerable<(string? Title, string? Content)> SystemInfo => Rows("BI_BenchMarkSystemInfo_", 7);

        // 实机信息行是嵌套 UUserWidget，根可能为空，须按子控件名读取。
        IEnumerable<(string?, string?)> Rows(string prefix, int count)
        {
            for (int i = 0; i < count; i++)
            {
                var row = FindIn(_root, prefix + i);
                if (row != null) yield return (ChildTxt(row, "Txt_Title"), ChildTxt(row, "Txt_Content"));
            }
        }
    }

    internal readonly struct Metric
    {
        internal readonly string? Value, Title, Unit;
        internal Metric(string? value, string? title, string? unit)
        {
            Value = value;
            Title = title;
            Unit = unit;
        }
    }

    static void Dump(UWidget root)
    {
        if (!_dumped)
        {
            _dumped = true;
            try
            {
                var lines = new List<string>();
                DumpTree(root, 0, 14, lines, 240);
                A11yLog.Info("[BenchMark] ── 控件树转储开始 ──");
                foreach (var l in lines) A11yLog.Info("[BenchMark] " + l);
                A11yLog.Info($"[BenchMark] ── 控件树转储结束（{lines.Count} 行）──");
            }
            catch (Exception ex) { A11yLog.Warning($"[BenchMark] 转储异常: {ex.GetType().Name}: {ex.Message}"); }
        }
    }

    /// <summary>嵌套控件里按名取文本：先走游戏自己的 <c>GSUIUtil.FindChildWidget</c>
    /// （只搜本控件自己的 WidgetTree，对 <c>BI_*Info_n</c> 有效），再退回本类深查找。</summary>
    static string? ChildTxt(UWidget? row, string name)
    {
        if (row == null) return null;
        try
        {
            if (row is UUserWidget uw)
            {
                var w = GSUIUtil.FindChildWidget(uw, name);
                if (w is UTextBlock tb) return tb.GetText()?.ToString();
            }
            var hit = FindIn(row, name);
            if (hit is UTextBlock tb2) return tb2.GetText()?.ToString();
        }
        catch { }
        return null;
    }

    static string? Txt(UWidget? root, string name)
    {
        var w = FindIn(root, name);
        if (w is UTextBlock tb)
        {
            try { return tb.GetText()?.ToString(); } catch { }
        }
        return null;
    }

    // ── 页面根 / 按名查找 ───────────────────────────────────────────────────

    /// <summary>页面控件树根（页面字段 <c>RootUserWidget</c>；取不到退回框架的 <c>GetRootBUIWidget()</c>）。
    /// 与 <c>BossRushSettlementAnnouncer.Root</c> 同口径。</summary>
    static UWidget? PageRoot(GSUIPage page)
    {
        try
        {
            var f = page.GetType().GetField("RootUserWidget", _flags);
            if (f?.GetValue(page) is UWidget r && r.IsValidLowLevel()) return r;
        }
        catch { }
        try
        {
            var m = page.GetType().GetMethod("GetRootBUIWidget", _flags);
            if (m?.Invoke(page, null) is UWidget v && v.IsValidLowLevel()) return v;
        }
        catch { }
        return null;
    }

    /// <summary>按名字深查找（含嵌套 UUserWidget 自己那棵树）。
    /// ⚠ 顺序要紧：<b>先比自己的 FName，再穿透</b>——<c>BI_BenchMarkGraphicInfo_0</c> 这种名字
    /// 挂在 UUserWidget 上，先 Dereference 到根面板就把名字丢了。</summary>
    static UWidget? FindIn(UWidget? w, string name, int depth = 0)
    {
        if (w == null || depth > MaxDepth) return null;
        try
        {
            if (!w.IsValidLowLevel()) return null;

            string n = "";
            try { n = w.GetFName().ToString(); } catch { }
            if (n == name) return w;

            if (w is UUserWidget uw)
            {
                var root = SafeRoot(uw);
                if (root != null && !ReferenceEquals(root, w))
                {
                    var hit = FindIn(root, name, depth + 1);
                    if (hit != null) return hit;
                }
                try
                {
                    var viaGame = GSUIUtil.FindChildWidget(uw, name);
                    if (viaGame != null && viaGame.IsValidLowLevel()) return viaGame;
                }
                catch { }
                return null;
            }

            if (w is UPanelWidget panel)
            {
                int c = panel.GetChildrenCount();
                for (int i = 0; i < c; i++)
                {
                    UWidget? child = null;
                    try { child = panel.GetChildAt(i); } catch { }
                    var hit = FindIn(child, name, depth + 1);
                    if (hit != null) return hit;
                }
            }
        }
        catch { }
        return null;
    }

    /// <summary>UUserWidget 的根控件。先问 <c>WidgetTreeDumper</c>（反射 GetRootWidget / WidgetTree 属性），
    /// 再接两条它没覆盖的：<c>WidgetTree</c> 是<b>字段</b>的情况、以及 <c>Root</c> 属性。</summary>
    static UWidget? SafeRoot(UUserWidget uw)
    {
        try
        {
            var r = WidgetTreeDumper.GetWidgetTreeRoot(uw);
            if (r != null) return r;
        }
        catch { }

        try
        {
            object? wt = null;
            var p = uw.GetType().GetProperty("WidgetTree", _flags);
            if (p != null) wt = p.GetValue(uw);
            if (wt == null)
            {
                var f = uw.GetType().GetField("WidgetTree", _flags);
                if (f != null) wt = f.GetValue(uw);
            }
            if (wt != null)
            {
                var rp = wt.GetType().GetProperty("RootWidget", _flags);
                if (rp?.GetValue(wt) is UWidget r2 && r2.IsValidLowLevel()) return r2;
                var rf = wt.GetType().GetField("RootWidget", _flags);
                if (rf?.GetValue(wt) is UWidget r3 && r3.IsValidLowLevel()) return r3;
            }
        }
        catch { }

        try
        {
            var p = uw.GetType().GetProperty("RootWidget", _flags);
            if (p?.GetValue(uw) is UWidget r4 && r4.IsValidLowLevel()) return r4;
        }
        catch { }

        return null;
    }

    // ── 控件树遍历（转储 + 兜底整块收）──────────────────────────────────────

    static List<string> Collect(UWidget? w)
    {
        var outp = new List<string>();
        WalkText(w, 0, MaxDepth, outp);
        return outp;
    }

    static void WalkText(UWidget? w, int depth, int maxDepth, List<string> outp)
    {
        if (w == null || depth > maxDepth) return;
        try
        {
            if (!w.IsValidLowLevel()) return;

            if (w is UTextBlock tb)
            {
                string? t = null;
                try { t = tb.GetText()?.ToString(); } catch { }
                if (!string.IsNullOrWhiteSpace(t)) outp.Add(t!);
                return;
            }

            if (w is UUserWidget uw)
            {
                var root = SafeRoot(uw);
                if (root != null && !ReferenceEquals(root, w)) WalkText(root, depth + 1, maxDepth, outp);
                return;
            }

            if (w is UPanelWidget panel)
            {
                int c = panel.GetChildrenCount();
                for (int i = 0; i < c; i++)
                {
                    UWidget? child = null;
                    try { child = panel.GetChildAt(i); } catch { }
                    if (child != null) WalkText(child, depth + 1, maxDepth, outp);
                }
            }
        }
        catch { }
    }

    /// <summary>诊断转储：<c>名字(类名)="文本"</c>，带缩进，最多 <paramref name="maxNodes"/> 行。</summary>
    static void DumpTree(UWidget? w, int depth, int maxDepth, List<string> outp, int maxNodes)
    {
        if (w == null || depth > maxDepth || outp.Count >= maxNodes) return;
        try
        {
            if (!w.IsValidLowLevel()) return;

            string name = "";
            try { name = w.GetFName().ToString(); } catch { }
            string cls = w.GetType().Name;
            string text = "";
            if (w is UTextBlock tb)
            {
                try { text = tb.GetText()?.ToString() ?? ""; } catch { }
            }

            var indent = new string(' ', Math.Min(depth, 12) * 2);
            string extra = "";
            if (w is UUserWidget && !(w is UPanelWidget))
            {
                // 嵌套 UUserWidget 若穿不进去，标一下，免得看转储的人以为它本来就是空的
                if (SafeRoot((UUserWidget)w) == null) extra = "  [根取不到]";
            }
            outp.Add($"{indent}{name}({cls})" + (text.Length > 0 ? $"=\"{text}\"" : "") + extra);

            if (w is UUserWidget uw)
            {
                var root = SafeRoot(uw);
                if (root != null && !ReferenceEquals(root, w)) DumpTree(root, depth + 1, maxDepth, outp, maxNodes);
                return;
            }

            if (w is UPanelWidget panel)
            {
                int c = panel.GetChildrenCount();
                for (int i = 0; i < c; i++)
                {
                    UWidget? child = null;
                    try { child = panel.GetChildAt(i); } catch { }
                    if (child != null) DumpTree(child, depth + 1, maxDepth, outp, maxNodes);
                }
            }
        }
        catch { }
    }
}
