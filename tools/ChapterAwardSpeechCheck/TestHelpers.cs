using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using WkAccess.A11y;
using WkAccess.BM.UI;
using WkAccess.A11y.ChapterAwardProbe;

namespace WkAccess.A11y;

public static partial class Program
{
    static Action<string>? _chapterObserver;
    static Action<string>? _chapterBystander;
    static Action<string>? _itemObserver;
    static Action? _passiveIdleObserver;

    static void Input(string detail) => Sim.Record("input", channel: "Game", detail: detail);
    static void Snapshot(string detail) => Sim.Record("snapshot", channel: "Probe", detail: detail);

    static void AttachObservers(bool withBystander = false)
    {
        _chapterObserver = t => Sim.Record("chapter-event", text: t, channel: "ChapterAward");
        ChapterAwardAnnouncer.OnAnnounce += _chapterObserver;
        _itemObserver = t => Sim.Record("chapter-item-event", text: t, channel: "ChapterAward");
        ChapterAwardAnnouncer.OnItemChanged += _itemObserver;
        if (withBystander)
        {
            _chapterBystander = t => Sim.Record("chapter-bystander", text: t, channel: "ChapterAward");
            ChapterAwardAnnouncer.OnAnnounce += _chapterBystander;
        }
    }

    static void AttachPassiveIdleObserver()
    {
        _passiveIdleObserver = () => Sim.Record("passive-idle-bystander", channel: "PassiveSpeech");
        PassiveSpeech.OnIdle += _passiveIdleObserver;
    }

    static void RemoveTestObservers()
    {
        try { if (_chapterObserver != null) ChapterAwardAnnouncer.OnAnnounce -= _chapterObserver; } catch { }
        try { if (_chapterBystander != null) ChapterAwardAnnouncer.OnAnnounce -= _chapterBystander; } catch { }
        try { if (_itemObserver != null) ChapterAwardAnnouncer.OnItemChanged -= _itemObserver; } catch { }
        try { if (_passiveIdleObserver != null) PassiveSpeech.OnIdle -= _passiveIdleObserver; } catch { }
        _chapterObserver = null;
        _chapterBystander = null;
        _itemObserver = null;
        _passiveIdleObserver = null;
    }

    static void WireAll()
    {
        ModMainChapterSnippet.InitChapterAward();
        ModMainChapterSnippet.InitItemChanged();
        ModMainChapterSnippet.InitPassiveIdle();
    }

    static void UnwireAll()
    {
        ModMainChapterSnippet.DeInitChapterAward();
        ModMainChapterSnippet.DeInitItemChanged();
        ModMainChapterSnippet.DeInitPassiveIdle();
    }

    static void RestartSession()
    {
        try { UnwireAll(); } catch { }
        try { ChapterAwardAnnouncer.Stop(); } catch { }
        try { BannerHold.Stop(); } catch { }
        GSG.UIMgr = new UIManager();
        _expectationSet = false;
        _expectation = "";
    }

    static UIChapterAward NewPage(
        int pageIdx = 2,
        string pre = "第一回",
        string chapter = "火照黑云",
        int dataLevel = 12,
        int addExp = 345,
        string sp = "2",
        string res = "50",
        string widgetLevel = "0",
        string widgetExp = "0")
    {
        var page = new UIChapterAward
        {
            TxtPreChapterName = new UTextBlock { Text = pre },
            TxtChapterName = new UTextBlock { Text = chapter },
            TxtLevel = new UTextBlock { Text = widgetLevel },
            TxtNumExp = new UTextBlock { Text = widgetExp },
            TxtNumSP = new UTextBlock { Text = sp },
            TxtNumResource = new UTextBlock { Text = res },
        };
        page.DataStore.Page.Value = pageIdx;
        page.DataStore.NewLvExpAnim.Value!.Lv = dataLevel;
        page.DataStore.AddExp.Value = addExp;
        page.DataStore.FocusItem.Value!.Num = 1;
        return page;
    }

    static void OpenPage(UIChapterAward page, bool activate = true)
    {
        GSG.UIMgr!.Show(page);
        ChapterAwardAnnouncer.NotifyPageBuilt(page);
        if (!page.IsShowing.Value) page.IsShowing.Fire(false, true);
        if (activate) ChapterAwardAnnouncer.NotifyPageActivated(EnPageID.ChapterAward);
    }

    static void HidePage(UIChapterAward page)
    {
        if (page.IsShowing.Value) page.IsShowing.Fire(true, false);
    }

    static void ResumePage(UIChapterAward page)
    {
        GSG.UIMgr!.Show(page);
        if (!page.IsShowing.Value) page.IsShowing.Fire(false, true);
    }

    static void SetSummary(UIChapterAward page,
        string pre = "第一回", string chapter = "火照黑云",
        int dataLevel = 12, int addExp = 345, string sp = "2", string res = "50")
    {
        page.TxtPreChapterName.Text = pre;
        page.TxtChapterName.Text = chapter;
        page.DataStore.NewLvExpAnim.Value!.Lv = dataLevel;
        page.DataStore.AddExp.Value = addExp;
        page.TxtNumSP.Text = sp;
        page.TxtNumResource.Text = res;
    }

    static void SetPageIndex(UIChapterAward page, int idx) => page.DataStore.Page.Value = idx;

    static void SetFocus(UIChapterAward page, string name, string quality = "", string detail = "", int num = 1)
    {
        page.TxtItemName.Text = name;
        page.TxtItemQuality.Text = quality;
        page.TxtItemDetail.Text = detail;
        page.DataStore.FocusItem.Value!.Num = num;
    }

    static void UseDirect(bool available = true)
    {
        Sim.NvdaAvailable = available;
        Sim.DirectOn = false;
        if (!available) return;
        PassiveSpeech.EnsureDirectProbe();
        WaitOrFail(() => Sim.DirectOn, 3000, "NVDA 直连探测通过");
    }

    static void UseTolk()
    {
        Sim.NvdaAvailable = false;
        Sim.DirectOn = false;
    }

    static void SetDirectHandler(Func<string, DirectReply> handler) => Sim.DirectHandler = handler;

    static void PumpFor(int ms)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms)
        {
            FThreading.PumpAll();
            Thread.Sleep(10);
        }
    }

    static void PumpUntilQuiet(int quietMs = 180, int maxMs = 2500)
    {
        var sw = Stopwatch.StartNew();
        int last = Sim.Snapshot().Count;
        int quietStart = 0;
        while (sw.ElapsedMilliseconds < maxMs)
        {
            FThreading.PumpAll();
            Thread.Sleep(5);
            int now = Sim.Snapshot().Count;
            if (now != last) { last = now; quietStart = (int)sw.ElapsedMilliseconds; }
            else if ((int)sw.ElapsedMilliseconds - quietStart >= quietMs) { FThreading.PumpAll(); return; }
        }
        FThreading.PumpAll();
    }

    static string SummaryText(string pre, string chapter, int level, int exp, string sp, string res)
    {
        var parts = new List<string>();
        var c = string.Join(" ", new[] { pre, chapter }.Where(x => !string.IsNullOrEmpty(x)));
        if (!string.IsNullOrEmpty(c)) parts.Add(c);
        if (level > 0) parts.Add($"等级 {level}");
        if (exp > 0) parts.Add($"获得经验 {exp}");
        if (!string.IsNullOrEmpty(sp)) parts.Add($"灵光点 {sp}");
        if (!string.IsNullOrEmpty(res)) parts.Add($"灵蕴 {res}");
        return "通关结算。" + string.Join("。", parts);
    }

    static void NeedBossRushIdle(int expected)
    {
        int actual = BossRushSettlementAnnouncer.IdleCallCount;
        if (actual != expected)
            throw new CaseFailure($"共享空闲通知到 BossRush 的次数不符：预期 {expected}，实际 {actual}");
    }

    static List<Ev> DeliveryEvents()
        => Sim.Snapshot().Where(e => (e.Kind == "direct-result" && e.Result == "Marked") || e.Kind == "tolk-receive")
            .OrderBy(e => e.Seq).ToList();

    static string[] DeliveryDetails()
        => DeliveryEvents().Select(e => e.Kind == "tolk-receive"
            ? $"Tolk:{e.Text}[interrupt={e.Interrupt}]"
            : $"Direct:{e.Text}[Marked]").ToArray();

    static string[] RouteDetails()
        => Of("chapter-route").OrderBy(e => e.Seq).Select(e => $"source={e.Result} text={e.Text}").ToArray();

    static string[] Timeline()
        => Sim.Snapshot()
            .Where(e => e.Kind is "input" or "snapshot" or "chapter-event" or "chapter-bystander" or "chapter-item-event"
                        or "chapter-route" or "direct-enter" or "direct-result" or "tolk-receive" or "tolk-held"
                        or "tolk-suppressed" or "tolk-hold-begin" or "tolk-hold-end" or "tolk-hold-abandon"
                        or "bossrush-idle" or "passive-idle-bystander" or "game-queued" or "game-executed" or "unload")
            .OrderBy(e => e.Seq)
            .Select(e =>
            {
                var t = e.Text.Length > 0 ? $" text={e.Text}" : "";
                var d = e.Detail.Length > 0 ? $" detail={e.Detail}" : "";
                var r = e.Result.Length > 0 ? $" result={e.Result}" : "";
                return $"{e.Seq}@{e.AtMs}ms {e.Kind}{t}{r}{d}";
            })
            .ToArray();

    static void CleanupCase()
    {
        try { Sim.ReleaseAllGates(); } catch { }
        try { UnwireAll(); } catch { }
        try { RemoveTestObservers(); } catch { }
        try { ChapterAwardAnnouncer.Stop(); } catch { }
        try { BannerHold.Stop(); } catch { }
        try { PassiveSpeech.Stop(); } catch { }
        try { FThreading.PumpAll(); } catch { }
        try { GSG.UIMgr?.Clear(); } catch { }
    }
}