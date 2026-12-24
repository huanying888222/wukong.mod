using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static readonly TimeSpan WaitSummary = TimeSpan.FromMilliseconds(3800);

    static string SummaryOf(UIChapterAward page)
    {
        int level = page.DataStore.NewLvExpAnim.Value?.Lv ?? 0;
        if (level <= 0) int.TryParse(page.TxtLevel.Text, out level);
        int exp = page.DataStore.AddExp.Value;
        if (exp <= 0) int.TryParse(page.TxtNumExp.Text.TrimStart('+', '＋'), out exp);
        return SummaryText(page.TxtPreChapterName.Text, page.TxtChapterName.Text, level, exp, page.TxtNumSP.Text, page.TxtNumResource.Text);
    }

    static void Case101()
    {
        UseTolk(); AttachObservers(); WireAll();
        var page = NewPage(dataLevel: 3, addExp: 10, widgetLevel: "1", widgetExp: "+0");
        Input("打开页53摘要页，初始仍显示动画中间值；1.5秒内不念，到点读数据 store 最终值。");
        OpenPage(page);
        PumpFor(500);
        Need(Of("chapter-event").Count == 0, "1.5秒前不应提前播报摘要");
        page.DataStore.NewLvExpAnim.Value!.Lv = 12;
        page.DataStore.AddExp.Value = 345;
        ChapterAwardAnnouncer.NotifyPageActivated(EnPageID.ChapterAward);
        ChapterAwardAnnouncer.Poll();
        WaitOrFail(() => Of("chapter-event").Count >= 1, 4000, "1.5秒后摘要事件");
        PumpFor(300);
        var summary = SummaryOf(page);
        Expect($"只播一次最终摘要：{summary}");
        NeedModuleEvents(summary);
        NeedDeliveries(summary);
        NeedTolkReceives(summary);
        NeedTolkInterrupts(true);
        NeedRouteDetails(("ChapterAward", summary));
    }

    static void Case102()
    {
        UseTolk(); AttachObservers(); WireAll();
        var page = NewPage(pre: "第一回", chapter: "旧章", dataLevel: 9, addExp: 90);
        Input("第一次打开摘要页后300ms关闭并立即重开，修改为新一场摘要，再放行旧任务与新任务。");
        OpenPage(page);
        PumpFor(300);
        page.TxtPreChapterName.Text = "第二回";
        page.TxtChapterName.Text = "新章";
        page.DataStore.NewLvExpAnim.Value!.Lv = 20;
        page.DataStore.AddExp.Value = 999;
        HidePage(page);
        ResumePage(page);
        WaitOrFail(() => Of("chapter-event").Count >= 1, 4500, "重开后的新摘要事件");
        PumpFor(350);
        var summary = SummaryOf(page);
        Expect($"旧任务不落到新页，只播新页摘要一次：{summary}");
        NeedModuleEvents(summary);
        NeedDeliveries(summary);
        NeedRouteDetails(("ChapterAward", summary));
    }

    static void Case103()
    {
        UseTolk(); AttachObservers(); WireAll();
        var rewardPage = NewPage(pageIdx: 3);
        Input("延时期间已在奖励页（Page=3）：旧任务醒来不得播摘要。");
        OpenPage(rewardPage);
        PumpFor(1650);
        PumpFor(1700);
        Need(Of("chapter-event").Count == 0, "Page=3 时旧任务不应播摘要");

        RestartSession();
        var endPage = NewPage(pageIdx: 2);
        WireAll();
        Input("延时期间翻到结束页（Page=4）：旧任务醒来不得播摘要。");
        OpenPage(endPage);
        PumpFor(300);
        SetPageIndex(endPage, 4);
        PumpFor(1700);
        Need(Of("chapter-event").Count == 0, "Page=4 时旧任务不应播摘要");

        RestartSession();
        var coveredPage = NewPage(pageIdx: 2);
        WireAll();
        Input("延时期间栈顶切到无关页：旧任务不得在别的页播摘要。");
        OpenPage(coveredPage);
        PumpFor(300);
        GSG.UIMgr!.SetStackTop(new GSUIPage { PageID = 999 });
        PumpFor(1700);
        Need(Of("chapter-event").Count == 0, "栈顶不是 UIChapterAward 时旧任务不应播摘要");

        RestartSession();
        var badIndexPage = NewPage(pageIdx: 2);
        badIndexPage.DataStore.Page = null!;
        WireAll();
        Input("页码读取失败（DSChapterAward.Page 为空）：按原规则 PageIndex=-1，摘要继续播。");
        OpenPage(badIndexPage);
        WaitOrFail(() => Of("chapter-event").Count >= 1, 4000, "页码读取失败时摘要事件");
        PumpFor(200);
        var summary = SummaryOf(badIndexPage);
        Expect($"页未落在已知奖励/结束页时按原规则播摘要：{summary}");
        NeedModuleEvents(summary);
        NeedDeliveries(summary);
        NeedRouteDetails(("ChapterAward", summary));
    }

    static void Case104()
    {
        UseTolk(); AttachObservers(); WireAll();
        var empty = NewPage(pre: "", chapter: "", dataLevel: 0, addExp: 0, sp: "", res: "", widgetLevel: "0", widgetExp: "0");
        Input("摘要所有字段为空：BuildSummaryText 返回 null，不发布、不送达。");
        OpenPage(empty);
        PumpFor(1700);
        Need(Of("chapter-event").Count == 0, "空摘要不应发布事件");
        NeedDeliveries();

        RestartSession();
        var fallback = NewPage(pre: "", chapter: "火照黑云", dataLevel: 0, addExp: 0, sp: "0", res: "",
            widgetLevel: "7", widgetExp: "+88");
        WireAll();
        Input("数据 store 等级/经验为0，改用控件文本；灵光点0仍念，空灵蕴跳过。");
        OpenPage(fallback);
        WaitOrFail(() => Of("chapter-event").Count >= 1, 4000, "回退控件后的摘要事件");
        PumpFor(200);
        var summary = SummaryOf(fallback);
        Expect($"摘要按原字段优先级生成：{summary}");
        NeedModuleEvents(summary);
        NeedDeliveries(summary);
        NeedRouteDetails(("ChapterAward", summary));
    }

    static void Case105()
    {
        UseTolk(); AttachObservers(); WireAll();
        var page = NewPage(pageIdx: 3);
        OpenPage(page);
        Input("直连关闭、第3页：空名不污染防重；A A 不重念；A B A 再念；非第3页焦点不念；进页立即念。");
        SetFocus(page, "", "上品");
        ChapterAwardAnnouncer.NotifyPageSwitched(page, 3);
        SetFocus(page, "龙胆", "");
        ChapterAwardAnnouncer.NotifyFocusChanged(page);
        ChapterAwardAnnouncer.NotifyFocusChanged(page);
        SetFocus(page, "");
        ChapterAwardAnnouncer.NotifyFocusChanged(page);
        SetFocus(page, "龙胆", "");
        ChapterAwardAnnouncer.NotifyFocusChanged(page);
        SetFocus(page, "火铃", "上品");
        ChapterAwardAnnouncer.NotifyFocusChanged(page);
        SetFocus(page, "龙胆", "");
        ChapterAwardAnnouncer.NotifyFocusChanged(page);
        SetPageIndex(page, 2);
        SetFocus(page, "非第3页", "");
        ChapterAwardAnnouncer.NotifyFocusChanged(page);
        SetPageIndex(page, 3);
        SetFocus(page, "玄铁", "");
        ChapterAwardAnnouncer.NotifyPageSwitched(page, 3);
        PumpFor(150);
        Expect("奖励格始终立即 Tolk：获得龙胆 ｜ 获得火铃，上品 ｜ 获得龙胆 ｜ 获得玄铁；直连关闭时不等待 OnIdle。");
        NeedDeliveries("获得龙胆", "获得火铃，上品", "获得龙胆", "获得玄铁");
        NeedTolkReceives("获得龙胆", "获得火铃，上品", "获得龙胆", "获得玄铁");
        NeedTolkInterrupts(true, true, true, true);
        NeedNoDirect();
        NeedRouteDetails();
    }

    static void Case106()
    {
        UseTolk(); AttachObservers(); WireAll();
        var page = NewPage(pageIdx: 3);
        GSG.UIMgr!.Show(page);
        Input("Y键详情：名称、品质、数量>1、描述；空名返回空；单件不念数量。");
        SetFocus(page, "灵蕴", "材料", "可供使用", 2);
        var full = ChapterAwardAnnouncer.GetCurrentDescription();
        SetFocus(page, "", "材料", "不应读出", 2);
        var empty = ChapterAwardAnnouncer.GetCurrentDescription();
        SetFocus(page, "龙胆", "", "", 1);
        var single = ChapterAwardAnnouncer.GetCurrentDescription();
        SetFocus(page, "龙胆", "", "", 3);
        var count3 = ChapterAwardAnnouncer.GetCurrentDescription();
        SetFocus(page, "龙胆", "上品", "", 1);
        var quality = ChapterAwardAnnouncer.GetCurrentDescription();
        Snapshot($"Y详情实际：full={full ?? "<null>"} | empty={empty ?? "<null>"} | single={single ?? "<null>"} | count3={count3 ?? "<null>"} | quality={quality ?? "<null>"}");
        Expect("Y键：灵蕴，材料，2个。可供使用 | 空 | 龙胆 | 龙胆，3个 | 龙胆，上品；不经过 SpeechRouter。");
        Need(full == "灵蕴，材料，2个。可供使用", "完整Y键详情不符");
        Need(empty == null, "空名时Y键详情应为空");
        Need(single == "龙胆", "单件无品质无描述格式不符");
        Need(count3 == "龙胆，3个", "数量>1格式不符");
        Need(quality == "龙胆，上品", "品质格式不符");
        NeedDeliveries();
        NeedRouteDetails();
    }

    static void Case107()
    {
        UseDirect();
        var gate = new ManualResetEventSlim(false);
        SetDirectHandler(t =>
        {
            if (t.StartsWith("通关结算", StringComparison.Ordinal))
            {
                Sim.Record("direct-block", text: t, channel: "Direct");
                gate.Wait();
                return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
            }
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
        });
        AttachObservers(); WireAll();
        var page = NewPage(pageIdx: 2);
        Input("摘要直连占用中翻到第3页：首件挂起；真实OnIdle只补一次，重复通知不再补。");
        OpenPage(page);
        WaitOrFail(() => Of("direct-enter").Count >= 1, 4200, "摘要直连开口");
        SetPageIndex(page, 3);
        SetFocus(page, "龙胆", "上品");
        ChapterAwardAnnouncer.NotifyPageSwitched(page, 3);
        PumpFor(150);
        Need(Of("tolk-receive").Count == 0, "摘要未念完前不得提前读第3页首件");
        gate.Set();
        WaitOrFail(() => Of("tolk-receive").Any(e => e.Text == "获得龙胆，上品"), 3500, "OnIdle补第3页首件");
        WaitOrFail(() => BossRushSettlementAnnouncer.IdleCallCount == 1, 2500, "真实OnIdle通知");
        // 挂起已在首次补播时清除：即使此刻详情文本变成另一件，再来空闲通知也不得擅自开口。
        SetFocus(page, "火铃", "上品");
        ChapterAwardAnnouncer.NotifySpeechIdle();
        PumpFor(250);
        var summary = SummaryOf(page);
        Expect($"摘要直连Marked后，OnIdle只补一次首件：{summary} ｜ 获得龙胆，上品");
        NeedDeliveries(summary, "获得龙胆，上品");
        NeedRouteDetails(("ChapterAward", summary));
        NeedBossRushIdle(1);
    }

    static void Case108()
    {
        UseDirect();
        var gate = new ManualResetEventSlim(false);
        SetDirectHandler(t =>
        {
            if (t.StartsWith("通关结算", StringComparison.Ordinal)) { gate.Wait(); return new DirectReply { Result = NvdaDirect.SpeakResult.Marked }; }
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
        });
        AttachObservers(); WireAll();
        var page = NewPage(pageIdx: 2);
        Input("第3页首件挂起后，玩家先按方向键到新格：立即读新格，OnIdle不得补旧件。");
        OpenPage(page);
        WaitOrFail(() => Of("direct-enter").Count >= 1, 4200, "摘要直连开口");
        SetPageIndex(page, 3);
        SetFocus(page, "龙胆", "上品");
        ChapterAwardAnnouncer.NotifyPageSwitched(page, 3);
        SetFocus(page, "火铃", "上品");
        ChapterAwardAnnouncer.NotifyFocusChanged(page);
        PumpFor(120);
        NeedTolkReceives("获得火铃，上品");
        gate.Set();
        WaitOrFail(() => BossRushSettlementAnnouncer.IdleCallCount == 1, 3500, "OnIdle通知");
        PumpFor(250);
        var summary = SummaryOf(page);
        Expect($"玩家先翻格时立即Tolk先送达，摘要随后直连Marked；不再补旧件：获得火铃，上品 ｜ {summary}");
        NeedDeliveries("获得火铃，上品", summary);
        Need(Of("tolk-receive").All(e => e.Text != "获得龙胆，上品"), "不得补播挂起旧件");
        NeedRouteDetails(("ChapterAward", summary));
    }

    static void Case109()
    {
        UseDirect();
        AttachObservers(); WireAll();

        // 1) 页面被其他页盖住
        var gate1 = new ManualResetEventSlim(false);
        SetDirectHandler(t => { if (t.StartsWith("通关结算", StringComparison.Ordinal)) { gate1.Wait(); return new DirectReply { Result = NvdaDirect.SpeakResult.Marked }; } return new DirectReply { Result = NvdaDirect.SpeakResult.Marked }; });
        var page1 = NewPage(pageIdx: 2);
        Input("直连摘要占用中第3页挂起，随后栈顶被其他页盖住，放行OnIdle。");
        OpenPage(page1);
        WaitOrFail(() => Of("direct-enter").Count >= 1, 4200, "摘要1直连开口");
        SetPageIndex(page1, 3); SetFocus(page1, "龙胆", "上品"); ChapterAwardAnnouncer.NotifyPageSwitched(page1, 3);
        GSG.UIMgr!.SetStackTop(new GSUIPage { PageID = 999 });
        gate1.Set(); WaitOrFail(() => BossRushSettlementAnnouncer.IdleCallCount == 1, 3000, "OnIdle1"); PumpFor(200);

        // 2) 页面隐藏/离开
        RestartSession(); WireAll();
        int idleBefore = BossRushSettlementAnnouncer.IdleCallCount;
        int directBefore = Of("direct-enter").Count;
        var gate2 = new ManualResetEventSlim(false);
        SetDirectHandler(t => { if (t.StartsWith("通关结算", StringComparison.Ordinal)) { gate2.Wait(); return new DirectReply { Result = NvdaDirect.SpeakResult.Marked }; } return new DirectReply { Result = NvdaDirect.SpeakResult.Marked }; });
        var page2 = NewPage(pageIdx: 2);
        Input("直连摘要占用中第3页挂起，随后页面隐藏，放行OnIdle。");
        OpenPage(page2);
        WaitOrFail(() => Of("direct-enter").Count > directBefore, 4200, "摘要2直连开口");
        SetPageIndex(page2, 3); SetFocus(page2, "火铃", "上品"); ChapterAwardAnnouncer.NotifyPageSwitched(page2, 3);
        HidePage(page2);
        gate2.Set(); WaitOrFail(() => BossRushSettlementAnnouncer.IdleCallCount == idleBefore + 1, 3000, "OnIdle2"); PumpFor(200);

        // 3) 模块卸载先断输出
        RestartSession(); WireAll();
        idleBefore = BossRushSettlementAnnouncer.IdleCallCount;
        directBefore = Of("direct-enter").Count;
        var gate3 = new ManualResetEventSlim(false);
        SetDirectHandler(t => { if (t.StartsWith("通关结算", StringComparison.Ordinal)) { gate3.Wait(); return new DirectReply { Result = NvdaDirect.SpeakResult.Marked }; } return new DirectReply { Result = NvdaDirect.SpeakResult.Marked }; });
        var page3 = NewPage(pageIdx: 2);
        Input("直连摘要占用中第3页挂起，随后卸载退订OnIdle，放行旧OnIdle。");
        OpenPage(page3);
        WaitOrFail(() => Of("direct-enter").Count > directBefore, 4200, "摘要3直连开口");
        SetPageIndex(page3, 3); SetFocus(page3, "玄铁", "上品"); ChapterAwardAnnouncer.NotifyPageSwitched(page3, 3);
        UnwireAll();
        gate3.Set(); PumpFor(500);
        Need(Of("tolk-receive").Count == 0, "被盖、隐藏、卸载后都不得补错页物品");
        Need(BossRushSettlementAnnouncer.IdleCallCount == idleBefore, "卸载后旧OnIdle不应再唤醒已退订处理函数");
        Expect("三种离场均不补第3页挂起物品：直连摘要各自正常完成，Tolk 物品为0。");
        NeedDirectMarked(SummaryOf(page1), SummaryOf(page2), SummaryOf(page3));
        NeedRouteDetails(("ChapterAward", SummaryOf(page1)), ("ChapterAward", SummaryOf(page2)), ("ChapterAward", SummaryOf(page3)));
    }

    static void Case110()
    {
        UseTolk(); AttachObservers(); WireAll();
        var page = NewPage(pageIdx: 2);
        Input("第4页及以后结束提示每场只一次；重开下一场可再读；第3页不误触。");
        OpenPage(page);
        WaitOrFail(() => Of("chapter-event").Count >= 1, 4000, "第一场摘要");
        SetPageIndex(page, 3); SetFocus(page, ""); ChapterAwardAnnouncer.NotifyPageSwitched(page, 3);
        SetPageIndex(page, 4);
        ChapterAwardAnnouncer.NotifyPageSwitched(page, 4);
        ChapterAwardAnnouncer.NotifyPageSwitched(page, 4);
        const string endText = "本章结束，且听下回分解。可以打开行囊查看获得的物品。按Y键进入下一章。";
        PumpFor(120);
        NeedDeliveries(SummaryOf(page), endText);
        int eventsBeforeReopen = Of("chapter-event").Count;
        SetPageIndex(page, 2);
        HidePage(page);
        PumpFor(150);
        ResumePage(page);
        WaitOrFail(() => Of("chapter-event").Count >= eventsBeforeReopen + 1, 4000, "第二场摘要");
        SetPageIndex(page, 4);
        ChapterAwardAnnouncer.NotifyPageSwitched(page, 4);
        PumpFor(150);
        Expect("两场各摘要一次，第4页结束提示各一次；重复翻到第4页不重复。");
        NeedDeliveries(SummaryOf(page), endText, SummaryOf(page), endText);
        NeedModuleEvents(SummaryOf(page), endText, SummaryOf(page), endText);
        NeedRouteDetails(("ChapterAward", SummaryOf(page)), ("ChapterAward", endText),
            ("ChapterAward", SummaryOf(page)), ("ChapterAward", endText));
    }

    static void Case111()
    {
        UseDirect();
        SetDirectHandler(_ => new DirectReply { Result = NvdaDirect.SpeakResult.Marked });
        AttachObservers(); AttachPassiveIdleObserver(); WireAll();
        Input("真实 PassiveSpeech.OnIdle 触发一次：共享处理函数仍只订一份，同时通知 ChapterAward 与 BossRush，旁听保留。");
        PassiveSpeech.Announce("触发共享空闲");
        WaitOrFail(() => BossRushSettlementAnnouncer.IdleCallCount == 1 && Of("passive-idle-bystander").Count == 1,
            3500, "共享OnIdle与旁听");
        PumpFor(200);
        Expect("一次OnIdle：BossRush收到1次、旁听收到1次、ChapterAward事件0、无重复订阅。");
        NeedBossRushIdle(1);
        Need(Of("passive-idle-bystander").Count == 1, "旁听者未被保留或通知次数不符");
        NeedModuleEvents();
        NeedDeliveries("触发共享空闲");
        NeedRouteDetails();
    }

    static void Case112()
    {
        UseTolk(); AttachObservers(); WireAll();
        var page = NewPage(pageIdx: 2, dataLevel: 14, addExp: 777);
        Input("直连关闭：摘要经 SpeechRouter 交 PassiveSpeech，最终只走 Tolk 一次 interrupt=true。");
        OpenPage(page);
        WaitOrFail(() => Of("chapter-event").Count >= 1, 4000, "摘要事件");
        PumpFor(200);
        var summary = SummaryOf(page);
        Expect($"无直连只Tolk一次：{summary}");
        NeedDeliveries(summary);
        NeedTolkReceives(summary);
        NeedTolkInterrupts(true);
        NeedNoDirect();
        NeedRouteDetails(("ChapterAward", summary));
    }

    static void Case113()
    {
        UseDirect();
        SetDirectHandler(_ => new DirectReply { Result = NvdaDirect.SpeakResult.Marked });
        AttachObservers(); WireAll();
        var page = NewPage(pageIdx: 2, dataLevel: 15, addExp: 888);
        Input("NVDA直连可用：摘要经路由交 PassiveSpeech，直连 Marked 一次，Tolk 零次。");
        OpenPage(page);
        WaitOrFail(() => Of("direct-result").Any(e => e.Result == "Marked"), 4200, "直连Marked摘要");
        PumpFor(250);
        var summary = SummaryOf(page);
        Expect($"直连Marked且Tolk零：{summary}");
        NeedDirectMarked(summary);
        NeedTolkReceives();
        NeedRouteDetails(("ChapterAward", summary));
    }

    static void Case114()
    {
        UseDirect();
        var gate = new ManualResetEventSlim(false);
        SetDirectHandler(t =>
        {
            if (t.StartsWith("通关结算", StringComparison.Ordinal))
            {
                gate.Wait();
                return new DirectReply { Result = NvdaDirect.SpeakResult.Failed, ErrorCode = 1717 };
            }
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
        });
        AttachObservers(); WireAll();
        var page = NewPage(pageIdx: 2, dataLevel: 16, addExp: 999);
        Input("摘要直连1717开口前失败；此时队列已有后续句。放行后当前句补Tolk，后续按序补，不丢不重排。");
        OpenPage(page);
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text.StartsWith("通关结算", StringComparison.Ordinal)), 4200, "摘要直连开口");
        PassiveSpeech.Announce("后续句");
        gate.Set();
        WaitOrFail(() => Of("tolk-receive").Count >= 2, 3500, "1717后Tolk补播两句");
        PumpFor(250);
        var summary = SummaryOf(page);
        Expect($"1717当前句先补、后续句随后：{summary} ｜ 后续句");
        NeedDeliveries(summary, "后续句");
        NeedTolkReceives(summary, "后续句");
        NeedTolkInterrupts(true, true);
        Need(Of("direct-result").Any(e => e.Result == "Failed" && e.Detail == "1717"), "应记录1717直连失败");
        NeedRouteDetails(("ChapterAward", summary));
    }

    static void Case115()
    {
        UseTolk(); AttachObservers(); WireAll();
        A11yTolk.Suppressed = true;
        var page = NewPage(pageIdx: 2, dataLevel: 17, addExp: 111);
        Input("摘要提交时设置菜单静音：复查/事件仍走，Tolk静音挡下；解静音不补旧句；换场新句正常。");
        OpenPage(page);
        WaitOrFail(() => Of("chapter-event").Count >= 1, 4000, "静音时摘要事件");
        PumpFor(200);
        NeedTolkReceives();
        Need(Of("tolk-suppressed").Any(e => e.Text == SummaryOf(page)), "静音时应留挡下记录");
        A11yTolk.Suppressed = false;
        PumpFor(350);
        NeedTolkReceives();
        ChapterAwardAnnouncer.Stop();
        var page2 = NewPage(pageIdx: 2, dataLevel: 18, addExp: 222);
        OpenPage(page2);
        WaitOrFail(() => Of("tolk-receive").Count >= 1, 4000, "解静音后新摘要");
        PumpFor(200);
        var newSummary = SummaryOf(page2);
        Expect($"静音旧句不补，解静音后新场新句只念一次：{newSummary}");
        NeedTolkReceives(newSummary);
        NeedRouteDetails(("ChapterAward", SummaryOf(page)), ("ChapterAward", newSummary));
    }

    static void Case116()
    {
        UseTolk(); AttachObservers(); WireAll();
        Input("击败横幅占用：横幅先Tolk开口；摘要被压住；页面24收起放闸后按原路径补摘要一次。");
        BannerHold.SpeakBanner("已击败Boss");
        PumpFor(100);
        Need(Of("tolk-receive").Any(e => e.Text == "已击败Boss" && e.BypassBannerHold), "横幅应绕占用开口");
        var page = NewPage(pageIdx: 2, dataLevel: 19, addExp: 333);
        OpenPage(page);
        WaitOrFail(() => Of("chapter-event").Count >= 1, 4000, "横幅占用期间摘要事件");
        PumpFor(150);
        Need(Of("tolk-receive").Count == 1, "横幅占用期间摘要不得提前开口");
        Need(Of("tolk-held").Any(e => e.Text == SummaryOf(page)), "摘要应被Tolk占用暂存");
        BannerHold.NotifyPageActive(EnPageID.Defeated, true);
        BannerHold.NotifyPageActive(EnPageID.Defeated, false);
        WaitOrFail(() => Of("tolk-receive").Count >= 2, 3000, "放闸后摘要");
        PumpFor(150);
        Expect($"横幅先开口，放闸后摘要补一次：已击败Boss ｜ {SummaryOf(page)}");
        NeedTolkReceives("已击败Boss", SummaryOf(page));
        NeedTolkInterrupts(true, true);
        Need(Of("tolk-hold-end").Count == 1, "应正常放闸一次");
        NeedRouteDetails(("ChapterAward", SummaryOf(page)));
    }

    static void Case117()
    {
        UseDirect();
        var gate = new ManualResetEventSlim(false);
        SetDirectHandler(t =>
        {
            if (t.StartsWith("通关结算", StringComparison.Ordinal))
            {
                gate.Wait();
                return new DirectReply { Result = NvdaDirect.SpeakResult.NoMark };
            }
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
        });
        AttachObservers(); WireAll();
        var page = NewPage(pageIdx: 2, dataLevel: 21, addExp: 444);
        Input("摘要直连占用中玩家主动按键打断（interrupt=true），之后直连NoMark：旧摘要不得强补；新排队句照常。");
        OpenPage(page);
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text.StartsWith("通关结算", StringComparison.Ordinal)), 4200, "摘要直连开口");
        A11yTolk.Speak("玩家按键", interrupt: true);
        PassiveSpeech.Announce("后续新句");
        gate.Set();
        WaitOrFail(() => Of("direct-result").Any(e => e.Result == "Marked" && e.Text == "后续新句"), 3500, "后续新句直连");
        PumpFor(250);
        var summary = SummaryOf(page);
        Expect($"主动打断的摘要不强补：Tolk只收玩家按键，后续新句直连Marked：{summary} 不被补播");
        NeedTolkReceives("玩家按键");
        NeedDirectMarked("后续新句");
        Need(Of("direct-result").Where(e => e.Text == summary).All(e => e.Result != "Marked"), "旧摘要不得重新送达");
        NeedRouteDetails(("ChapterAward", summary));
    }

    static void Case118()
    {
        UseTolk(); AttachObservers(withBystander: true); WireAll(); WireAll();
        var page = NewPage(pageIdx: 2, dataLevel: 22, addExp: 555);
        Input("迁移后同一接线 Init 执行两遍：事件、路由、送达均只一次，第二旁听保留。");
        OpenPage(page);
        WaitOrFail(() => Of("chapter-event").Count >= 1, 4000, "摘要事件");
        PumpFor(200);
        var summary1 = SummaryOf(page);
        Expect($"Init两遍只送一次、旁听1：{summary1}");
        NeedModuleEvents(summary1);
        NeedBystanderEvents(summary1);
        NeedDeliveries(summary1);
        NeedRouteDetails(("ChapterAward", summary1));

        Input("DeInit 执行两遍后触发结束提示：模块不再送达，旁听仍收到。");
        UnwireAll(); UnwireAll();
        SetPageIndex(page, 4);
        ChapterAwardAnnouncer.NotifyPageSwitched(page, 4);
        PumpFor(150);
        NeedDeliveries(summary1);
        Need(Of("chapter-event").Count == 2 && Of("chapter-bystander").Count == 2, "DeInit后模块事件与旁听次数不符");

        Input("重新接线并进入新场：摘要与新焦点恢复，奖励格仍直接Tolk而非进路由。");
        ChapterAwardAnnouncer.Stop();
        var page2 = NewPage(pageIdx: 2, dataLevel: 23, addExp: 666);
        WireAll();
        OpenPage(page2);
        WaitOrFail(() => Of("chapter-event").Count >= 3, 4000, "重接后摘要");
        var summary2 = SummaryOf(page2);
        SetPageIndex(page2, 3);
        SetFocus(page2, "龙胆", "上品");
        ChapterAwardAnnouncer.NotifyFocusChanged(page2);
        PumpFor(150);
        NeedDeliveries(summary1, summary2, "获得龙胆，上品");
        NeedTolkReceives(summary1, summary2, "获得龙胆，上品");
        NeedTolkInterrupts(true, true, true);
        NeedRouteDetails(("ChapterAward", summary1), ("ChapterAward", summary2));
    }

    static void Case119()
    {
        UseTolk(); AttachObservers(); WireAll();
        var page = NewPage(pageIdx: 2, dataLevel: 24, addExp: 777);
        Input("keep-alive页隐藏后被别的页盖住，Poll不启场；恢复显示后新场可读；重复激活与Poll不启第二场。");
        OpenPage(page);
        WaitOrFail(() => Of("chapter-event").Count >= 1, 4000, "首场摘要");
        PumpFor(150);
        HidePage(page);
        GSG.UIMgr!.SetStackTop(new GSUIPage { PageID = 999 });
        ChapterAwardAnnouncer.Poll();
        PumpFor(200);
        Need(Of("chapter-event").Count == 1, "隐藏并被盖住时Poll不应启新场");
        SetSummary(page, pre: "第二回", chapter: "复章", dataLevel: 25, addExp: 888);
        GSG.UIMgr.Show(page);
        ResumePage(page);
        ChapterAwardAnnouncer.NotifyPageActivated(EnPageID.ChapterAward);
        ChapterAwardAnnouncer.Poll();
        WaitOrFail(() => Of("chapter-event").Count >= 2, 4200, "恢复后第二场摘要");
        ChapterAwardAnnouncer.NotifyPageActivated(EnPageID.ChapterAward);
        ChapterAwardAnnouncer.Poll();
        PumpFor(250);
        var s1 = SummaryText("第一回", "火照黑云", 24, 777, "2", "50");
        var s2 = SummaryOf(page);
        Expect($"两场各一次，重复激活/Poll不叠加：{s1} ｜ {s2}");
        NeedModuleEvents(s1, s2);
        NeedDeliveries(s1, s2);
        NeedRouteDetails(("ChapterAward", s1), ("ChapterAward", s2));
    }
}