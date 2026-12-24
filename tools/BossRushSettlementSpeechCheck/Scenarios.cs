using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using B1UI.GSUI;
using UnrealEngine.UMG;
using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    const string SummaryRech = "Boss战结算。复战，挑战成功。对手 梅山故人。耗时 5分38秒42。难度 行者。";
    const string SummaryIterFail = "Boss战结算。连战，挑战失败。目标 梅山故人。耗时 5分38秒42。难度 行者。耗时新纪录。难度新纪录。禁制 禁制甲、禁制乙。";
    const string SummaryTimeOut = "Boss战结算。复战，挑战超时。对手 梅山故人。耗时 5分38秒42。难度 行者。";
    const string SummaryNoTarget = "Boss战结算。复战，挑战成功。耗时 5分38秒42。难度 行者。";
    const string BattleStd = "目标 梅山故人。难度 行者。耗时 5分38秒42。等级 120。攻击 150。生命 800。气力 300。法力 200。累计造成伤害 22216。单次最高伤害 4567。暴击伤害 8900，占百分之 25.7。造成持续伤害 1234，占百分之 5.6。累计承受伤害 3456。取用丹药 2。饮酒 3。闪身 15。化解攻击 4。使出四段棍 6。使出法术：定身法 3次。使出法宝：辟火罩 1次。使出化身技：幽魂 2次。";
    const string BattleFiltered = "目标 梅山故人。难度 行者。耗时 5分38秒42。等级 120。攻击 150。生命 800。气力 300。法力 200。单次最高伤害 4567。暴击伤害 8900，占百分之 25.7。造成持续伤害 1234，占百分之 5.6。累计承受伤害 3456。取用丹药 2。饮酒 3。闪身 15。化解攻击 4。使出四段棍 6。使出法术：定身法 3次。使出法宝：辟火罩 1次。使出化身技：幽魂 2次。";
    const string BattleFallback = "目标 梅山故人。难度 行者。耗时 5分38秒42。等级 120。累计造成伤害 22216。暴击伤害 8900，占百分之 25.7。";
    const string AwardA = "奖励 虹霓云绦，神珍";
    const string AwardB = "奖励 石虎节，仙品";

    sealed class ChapterDataStore
    {
        public GSUIBiProp<int> Page = new() { Value = 3 };
        public GSUIBiProp<int> FocusItem = new() { Value = 0 };
    }

    sealed class UIChapterAward : GSUIPage
    {
        public UTextBlock TxtItemName = new() { Text = "灵蕴" };
        public UTextBlock TxtItemQuality = new() { Text = "材料" };
        public ChapterDataStore DataStore = new();
        public UIChapterAward() { PageID = (int)EnPageID.ChapterAward; }
    }

    static void StopSession()
    {
        BossRushSettlementAnnouncer.Stop();
        GSG.UIMgr!.Clear();
        if (GSG.GSPageOP?.TopPage != null) GSG.GSPageOP.TopPage.Value = null;
    }

    static void SetRootItem(UIBossRushSettlement page, string name, string quality)
    {
        var root = (UUserWidget)page.RootUserWidget!;
        root.Named["TxtItemName"].Text = name;
        root.Named["TxtItemQuality"].Text = quality;
    }

    static void Case401()
    {
        UseTolk(); AttachBossObservers(); WireBossRush();
        BossRushSettlementAnnouncer.SetEventHooks(true);
        Input("依次核对复战成功/连战失败带双纪录双禁制/超时/占位字段；摘要由数据就位触发，重复事件不重念。");

        var p1 = NewBossPage(mode: "Rechallenge", settlement: "Success", state: "Start", target: "梅山故人");
        OpenBossPage(p1.Page);
        BossRushSettlementAnnouncer.NotifyDataMaybeReady();
        BossRushSettlementAnnouncer.NotifyDataMaybeReady();
        BossRushSettlementAnnouncer.NotifyPageStateSettled();
        Need(SummarySpoken, "摘要应已标记念过");
        Need(BossTimer == null, "事件模式下不得创建内部200ms定时器");

        StopSession();
        var p2 = NewBossPage(mode: "BossIterations", settlement: "Failed", state: "Start",
            betterTime: true, betterScore: true, debuffs: new List<int> { 1, 2 }, target: "梅山故人");
        OpenBossPage(p2.Page);
        BossRushSettlementAnnouncer.NotifyDataMaybeReady();
        BossRushSettlementAnnouncer.NotifyPageStateSettled();

        StopSession();
        var p3 = NewBossPage(mode: "Rechallenge", settlement: "TimeOut", state: "Start", target: "梅山故人");
        OpenBossPage(p3.Page);
        BossRushSettlementAnnouncer.NotifyDataMaybeReady();

        StopSession();
        int beforePlaceholder = Of("tolk-receive").Count;
        var p4 = NewBossPage(mode: "Rechallenge", settlement: "Success", state: "Start", target: "TextBlock", time: "None");
        OpenBossPage(p4.Page);
        BossRushSettlementAnnouncer.NotifyDataMaybeReady();
        Need(Of("tolk-receive").Count == beforePlaceholder, "目标与耗时都为占位时不应开口");
        var r4 = (UUserWidget)p4.Page.RootUserWidget!;
        r4.Named["TxtWinTime_Info"].Text = "5'38\"42";
        r4.Named["RichTxtName_Info"].Text = "None";
        BossRushSettlementAnnouncer.NotifyDataMaybeReady();
        Need(!DeliveryTexts().Any(t => t.Contains("TextBlock") || t.Contains("None")), "占位词不得被念成控件名");

        Expect("摘要组合、占位过滤与一场一次均正确；事件模式无内部200ms定时器。");
        NeedDeliveries(SummaryRech, SummaryIterFail, SummaryTimeOut, SummaryNoTarget);
        NeedModuleEvents(SummaryRech, SummaryIterFail, SummaryTimeOut, SummaryNoTarget);
        NeedRouteDetails(("BossRushSettlement", SummaryRech), ("BossRushSettlement", SummaryIterFail),
            ("BossRushSettlement", SummaryTimeOut), ("BossRushSettlement", SummaryNoTarget));
        Need(Of("tolk-receive").Count == 4, "摘要应共四次");
    }

    static void Case402()
    {
        UseTolk(); AttachBossObservers(); WireBossRush();
        BossRushSettlementAnnouncer.SetEventHooks(true);
        var p = NewBossPage(mode: "BossIterations", settlement: "Failed", state: "Award", betterTime: true, betterScore: true, debuffs: new List<int> { 1, 2 });
        OpenBossPage(p.Page);
        Input("奖励焦点：先补摘要；A A不重念；A→B→A再念A；同件重复不念；翻数据页再回不因同件重念；奖励走统一被动入口。");

        BossRushSettlementAnnouncer.NotifyAwardFocusChanged();
        BossRushSettlementAnnouncer.NotifyAwardFocusChanged();
        SetRootItem(p.Page, "石虎节", "仙品");
        BossRushSettlementAnnouncer.NotifyAwardFocusChanged();
        SetRootItem(p.Page, "虹霓云绦", "神珍");
        BossRushSettlementAnnouncer.NotifyAwardFocusChanged();
        BossRushSettlementAnnouncer.NotifyAwardFocusChanged();

        p.Ds.CurrentDisplayPageState = "BattleInfo";
        BossRushSettlementAnnouncer.NotifyPageStateSettled();
        BossRushSettlementAnnouncer.NotifySpeechIdle();
        p.Ds.CurrentDisplayPageState = "Award";
        BossRushSettlementAnnouncer.NotifyPageStateSettled();
        Need(DeliveryTexts().Last() == BattleStd, "回奖励页前当前件与上次相同，不应重念");
        SetRootItem(p.Page, "石虎节", "仙品");
        BossRushSettlementAnnouncer.NotifyPageStateSettled();

        Expect("摘要先于首件奖励；A A不重复；A B A保留；翻页同件不重复；所有输出均经BossRushSettlement路由到被动通道。");
        NeedDeliveries(SummaryIterFail, AwardA, AwardB, AwardA, BattleStd, AwardB);
        NeedModuleEvents(SummaryIterFail, AwardA, AwardB, AwardA, BattleStd, AwardB);
        NeedRouteDetails(("BossRushSettlement", SummaryIterFail), ("BossRushSettlement", AwardA),
            ("BossRushSettlement", AwardB), ("BossRushSettlement", AwardA),
            ("BossRushSettlement", BattleStd), ("BossRushSettlement", AwardB));
    }

    static void Case403()
    {
        UseTolk(); AttachBossObservers(); WireBossRush();
        BossRushSettlementAnnouncer.SetEventHooks(true);
        var p = NewBossPage(mode: "Rechallenge", settlement: "Success", state: "Award", itemName: "虹霓云绦", quality: "神珍", detail: "防御+30");
        OpenBossPage(p.Page);
        Input("Y键详情：奖励页=名字/品质/数量/描述；数据页=整页数据；其余=摘要；读取本身不额外播报。");
        string? awardDetail = BossRushSettlementAnnouncer.GetCurrentDetail();
        p.Page.RootUserWidget!.Named["TxtItemName"].Text = "";
        string? emptyDetail = BossRushSettlementAnnouncer.GetCurrentDetail();
        p.Page.RootUserWidget!.Named["TxtItemName"].Text = "虹霓云绦";
        p.Ds.CurrentDisplayPageState = "BattleInfo";
        string? battleDetail = BossRushSettlementAnnouncer.GetCurrentDetail();
        p.Ds.CurrentDisplayPageState = "FuncSelect";
        string? summaryDetail = BossRushSettlementAnnouncer.GetCurrentDetail();

        Expect("奖励详情含数量2个与描述；数据页返回整页战绩；功能菜单返回摘要；空奖励返回null；Y读取不触发播报。");
        Need(awardDetail == "虹霓云绦，神珍，2个。防御+30", $"奖励详情不符：{awardDetail}");
        Need(emptyDetail == null, $"空奖励名应返回null，实际：{emptyDetail}");
        Need(battleDetail == BattleStd, $"数据页详情不符：{battleDetail}");
        Need(summaryDetail == SummaryRech, $"非奖励/数据阶段详情不符：{summaryDetail}");
        Need(Of("boss-event").Count == 0 && DeliveryTexts().Length == 0 && Of("boss-route").Count == 0, "GetCurrentDetail 不得自行播报");
    }

    static void Case404()
    {
        UseTolk(); AttachBossObservers(); WireBossRush(); WirePassiveIdle();
        BossRushSettlementAnnouncer.SetEventHooks(true);
        Input("数据页等待摘要：直连摘要占用→挂起→真实OnIdle补；无直连估时窗口上下限、一次性延时、OnIdle与延时同时到、两次空闲均只念一次。");

        // ① 直连：摘要占着，数据页挂起，OnIdle 补念
        UseDirect();
        var gate = new ManualResetEventSlim(false);
        SetDirectHandler(t =>
        {
            if (t.StartsWith("Boss战结算。", StringComparison.Ordinal)) { gate.Wait(); return new DirectReply { Result = NvdaDirect.SpeakResult.Marked }; }
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
        });
        var p1 = NewBossPage(mode: "Rechallenge", settlement: "Success", state: "Start");
        OpenBossPage(p1.Page);
        BossRushSettlementAnnouncer.NotifyDataMaybeReady();
        WaitFor(() => Of("direct-enter").Any(e => e.Text == SummaryRech), 3000, "摘要直连开口");
        SetBossField("_summaryTick", Environment.TickCount);
        SetBossField("_summaryMinHoldMs", 300);
        SetBossField("_summaryMaxHoldMs", 5000);
        p1.Ds.CurrentDisplayPageState = "BattleInfo";
        BossRushSettlementAnnouncer.NotifyPageStateSettled();
        Need(BattlePending && !BattleSpoken, "直连摘要仍在念时数据页应挂起等待");
        gate.Set();
        WaitFor(() => Of("direct-result").Any(e => e.Text == BattleStd && e.Result == "Marked"), 4000, "摘要空闲后数据页直连补念");
        WaitPassiveIdle();
        Need(BattleSpoken && !BattlePending, "OnIdle 后数据页应补念并清挂起");
        Need(Of("direct-result").Count(e => e.Result == "Marked") == 2, "摘要与数据页应各直连一次");
        Need(Of("direct-result").First(e => e.Result == "Marked").Text == SummaryRech, "直连首句应为摘要");

        // ② 无直连：按字数估时窗口，一次性延时兜底
        StopSession();
        WaitPassiveIdle();
        UseTolk();
        var p2 = NewBossPage(mode: "Rechallenge", settlement: "Success", state: "Start");
        OpenBossPage(p2.Page);
        BossRushSettlementAnnouncer.NotifyDataMaybeReady();
        NeedTolkReceives(SummaryRech);
        int expectedHold = 1500 + 250 * SummaryRech.Length;
        if (expectedHold < 4000) expectedHold = 4000;
        if (expectedHold > 30000) expectedHold = 30000;
        Need(BossField<int>("_summaryMinHoldMs") == expectedHold, $"摘要估时下限应为{expectedHold}，实际{BossField<int>("_summaryMinHoldMs")}");
        Need(BossField<int>("_summaryMaxHoldMs") == expectedHold + 8000, "摘要估时上限应为下限+8000");
        SetBossField("_summaryTick", Environment.TickCount);
        SetBossField("_summaryMinHoldMs", 300);
        SetBossField("_summaryMaxHoldMs", 5000);
        p2.Ds.CurrentDisplayPageState = "BattleInfo";
        BossRushSettlementAnnouncer.NotifyPageStateSettled();
        Need(BattlePending, "无直连摘要窗口未到时数据页应挂起");
        WaitFor(() => BattleSpoken && Of("tolk-receive").Any(e => e.Text == BattleStd), 2500, "一次性延时到点补数据页");
        Need(!BattlePending, "一次性延时后应清挂起");

        // ③ OnIdle 与一次性延时同时到：只念一次
        StopSession();
        var p3 = NewBossPage(mode: "Rechallenge", settlement: "Success", state: "Start");
        OpenBossPage(p3.Page);
        BossRushSettlementAnnouncer.NotifyDataMaybeReady();
        SetBossField("_summaryTick", Environment.TickCount);
        SetBossField("_summaryMinHoldMs", 300);
        SetBossField("_summaryMaxHoldMs", 5000);
        p3.Ds.CurrentDisplayPageState = "BattleInfo";
        int battleBefore3 = Of("tolk-receive").Count(e => e.Text == BattleStd);
        BossRushSettlementAnnouncer.NotifyPageStateSettled();
        BossRushSettlementAnnouncer.NotifySpeechIdle();
        Thread.Sleep(450);
        FThreading.PumpAll();
        Need(Of("tolk-receive").Count(e => e.Text == BattleStd) == battleBefore3 + 1, "OnIdle与一次性延时同时到不得双念");

        // ④ 连续两次空闲通知：只念一次
        StopSession();
        var p4 = NewBossPage(mode: "Rechallenge", settlement: "Success", state: "Start");
        OpenBossPage(p4.Page);
        BossRushSettlementAnnouncer.NotifyDataMaybeReady();
        SetBossField("_summaryTick", Environment.TickCount);
        SetBossField("_summaryMinHoldMs", 300);
        SetBossField("_summaryMaxHoldMs", 5000);
        p4.Ds.CurrentDisplayPageState = "BattleInfo";
        int battleBefore4 = Of("tolk-receive").Count(e => e.Text == BattleStd);
        BossRushSettlementAnnouncer.NotifyPageStateSettled();
        BossRushSettlementAnnouncer.NotifySpeechIdle();
        BossRushSettlementAnnouncer.NotifySpeechIdle();
        Need(Of("tolk-receive").Count(e => e.Text == BattleStd) == battleBefore4 + 1, "两次空闲通知不得重复数据页");

        Expect("直连占用挂起后OnIdle补一次；无直连估算4000-30000边界；一次性延时与OnIdle竞争不双念；重复空闲不重复。");
        Need(Of("direct-result").Count(e => e.Text == SummaryRech && e.Result == "Marked") == 1, "直连摘要一次");
        int summaryTolk = Of("tolk-receive").Count(e => e.Text == SummaryRech);
        int battleTolk = Of("tolk-receive").Count(e => e.Text == BattleStd);
        Need(summaryTolk == 3 && battleTolk == 3, $"无直连三段应各一次：摘要{summaryTolk}，数据{battleTolk}");
    }

    static void Case405()
    {
        UseTolk(); AttachBossObservers(); WireBossRush();
        BossRushSettlementAnnouncer.SetEventHooks(true);
        Input("数据页内容：helper 15项、百分比与法术/法宝/化身技；helper缺失走控件兜底；占位值不念。");

        var p1 = NewBossPage(mode: "Rechallenge", settlement: "Success", state: "Start");
        p1.Helper!.TotalDamage = "TextBlock";
        OpenBossPage(p1.Page);
        BossRushSettlementAnnouncer.NotifyDataMaybeReady();
        SetBossField("_summaryTick", Environment.TickCount);
        SetBossField("_summaryMinHoldMs", 300);
        SetBossField("_summaryMaxHoldMs", 5000);
        p1.Ds.CurrentDisplayPageState = "BattleInfo";
        BossRushSettlementAnnouncer.NotifyPageStateSettled();
        BossRushSettlementAnnouncer.NotifySpeechIdle();

        StopSession();
        var p2 = NewBossPage(mode: "Rechallenge", settlement: "Success", state: "Start", useHelper: false, statsWidgets: true);
        OpenBossPage(p2.Page);
        BossRushSettlementAnnouncer.NotifyDataMaybeReady();
        SetBossField("_summaryTick", Environment.TickCount);
        SetBossField("_summaryMinHoldMs", 300);
        SetBossField("_summaryMaxHoldMs", 5000);
        p2.Ds.CurrentDisplayPageState = "BattleInfo";
        BossRushSettlementAnnouncer.NotifyPageStateSettled();
        BossRushSettlementAnnouncer.NotifySpeechIdle();

        Expect("helper路径输出15项与法术/法宝/化身技并过滤占位TextBlock；helper缺失时回落控件文本。");
        NeedTolkReceives(SummaryRech, BattleFiltered, SummaryRech, BattleFallback);
        NeedRouteDetails(("BossRushSettlement", SummaryRech), ("BossRushSettlement", BattleFiltered),
            ("BossRushSettlement", SummaryRech), ("BossRushSettlement", BattleFallback));
    }

    static void Case406()
    {
        UseTolk(); AttachBossObservers(); WireBossRush();
        Input("事件模式无内部200ms定时器；备用模式首延迟500ms、间隔200ms、连续缺页3次退出；外部Poll不造成双读。");

        BossRushSettlementAnnouncer.SetEventHooks(true);
        var p1 = NewBossPage(state: "Start");
        OpenBossPage(p1.Page);
        Need(BossActive && BossTimer == null, "事件模式应激活且不创建定时器");
        BossRushSettlementAnnouncer.NotifyDataMaybeReady();
        BossRushSettlementAnnouncer.Poll();
        BossRushSettlementAnnouncer.Poll();
        Need(Of("tolk-receive").Count(e => e.Text == SummaryRech) == 1, "事件模式下外部Poll不得双读");

        StopSession();
        BossRushSettlementAnnouncer.SetEventHooks(false);
        var p2 = NewBossPage(state: "Start");
        GSG.UIMgr!.Show(p2.Page);
        GSG.GSPageOP!.TopPage.Value = p2.Page;
        var sw = Stopwatch.StartNew();
        BossRushSettlementAnnouncer.NotifyPageActivated(EnPageID.BossRushSettlement);
        Need(BossActive && BossTimer != null, "备用模式应启动内部定时器");
        int summaryBeforeFallback = Of("tolk-receive").Count(e => e.Text == SummaryRech);
        WaitFor(() => Of("tolk-receive").Count(e => e.Text == SummaryRech) >= summaryBeforeFallback + 1, 2500, "500ms首拍摘要");
        long firstMs = sw.ElapsedMilliseconds;
        Need(firstMs >= 400 && firstMs <= 1600, $"备用模式首延迟异常：{firstMs}ms（应约500ms）");
        BossRushSettlementAnnouncer.Poll();
        BossRushSettlementAnnouncer.Poll();
        Need(Of("tolk-receive").Count(e => e.Text == SummaryRech) == summaryBeforeFallback + 1, "备用模式Poll不得重复念摘要");

        GSG.UIMgr.Close(p2.Page);
        GSG.GSPageOP.TopPage.Value = null;
        var removeSw = Stopwatch.StartNew();
        WaitFor(() => !BossActive, 2500, "连续缺页3次退出监听");
        long stopMs = removeSw.ElapsedMilliseconds;
        Need(stopMs >= 400 && stopMs <= 1600, $"连续缺页3次退出耗时异常：{stopMs}ms（应约600ms）");
        Need(BossTimer == null, "退出后定时器应释放");

        var p3 = NewBossPage(state: "Start");
        GSG.UIMgr.Show(p3.Page);
        BossRushSettlementAnnouncer.Poll();
        Need(BossActive && BossTimer != null, "外部Poll在非活动且页面存在时应能补启动");
        BossRushSettlementAnnouncer.Stop();

        Expect($"事件模式无定时器；备用模式首拍约{firstMs}ms、缺页退出约{stopMs}ms；Poll不双读。");
    }

    static void Case407()
    {
        UseTolk();
        AttachBossObservers(withBystander: true);
        WireBossRush(); WirePassiveIdle();
        BossRushSettlementAnnouncer.SetEventHooks(true);
        UseDirect();
        SetDirectHandler(_ => new DirectReply { Result = NvdaDirect.SpeakResult.Marked });
        PassiveSpeech.OnIdle += BystanderIdle;
        Input("共享OnIdle：ModMain只订一份，同时唤醒页53(ChapterAward)挂起奖励与页92(BossRush)挂起数据页，各一次且旁听保留。");

        var boss = NewBossPage(state: "BattleInfo");
        GSG.UIMgr!.Show(boss.Page);
        SetBossField("_active", true);
        SetBossField("_battleSpoken", false);
        SetBossField("_battlePending", true);
        var chapter = new UIChapterAward();
        GSG.UIMgr.Show(chapter);
        SetChapterField("_active", true);
        SetChapterField("_pendingEntry", true);
        SetChapterField("_lastItemName", null);

        PassiveSpeech.Announce("触发共享空闲");
        WaitFor(() => Of("direct-result").Any(e => e.Text == BattleStd && e.Result == "Marked"), 4000, "共享空闲后Boss数据页直连");
        WaitPassiveIdle();
        Need(Of("chapter-item-event").Count == 1, "共享空闲应唤醒页53一次");
        Need(Of("passive-idle-bystander").Count >= 1, "$PassiveSpeech.OnIdle 旁听应保留");
        int expectedRoutes = _mode == RunMode.Baseline ? 0 : 1;
        Need(Of("boss-route").Count == expectedRoutes, "页92经ModMain路由次数不符");
        NeedRouteDetails(("BossRushSettlement", BattleStd));
        Need(Of("chapter-item-event")[0].Text == "获得灵蕴，材料", "页53奖励事件文本不符");
        if (_mode == RunMode.Migrated)
            Need(Of("chapter-item-event")[0].Seq < Of("boss-route")[0].Seq, "共享回调应先通知ChapterAward再通知BossRush");
        BossRushSettlementAnnouncer.NotifySpeechIdle();
        ChapterAwardAnnouncer.NotifySpeechIdle();
        Need(Of("chapter-item-event").Count == 1 && Of("boss-route").Count == expectedRoutes, "重复空闲通知不得重复唤醒");
        PassiveSpeech.OnIdle -= BystanderIdle;
        Expect("同一次 PassiveSpeech.OnIdle 同时唤醒页53与页92各一次，旁听保留，重复通知不再输出。");
        Need(Of("direct-result").Count(e => e.Result == "Marked") == 2, "触发句与数据页各直连一次");
    }

    static void BystanderIdle() => Sim.Record("passive-idle-bystander", channel: "Test");

    static void Case408()
    {
        UseTolk(); AttachBossObservers(); WireBossRush(); WirePassiveIdle();
        BossRushSettlementAnnouncer.SetEventHooks(true);
        Input("快速离页重开：旧场数据页一次性延时任务不得把旧/新页数据串到下一场；每场只播该播内容。");

        var p1 = NewBossPage(state: "Start", target: "旧场目标", time: "1'01\"00");
        OpenBossPage(p1.Page);
        BossRushSettlementAnnouncer.NotifyDataMaybeReady();
        SetBossField("_summaryTick", Environment.TickCount);
        SetBossField("_summaryMinHoldMs", 200);
        SetBossField("_summaryMaxHoldMs", 5000);
        p1.Ds.CurrentDisplayPageState = "BattleInfo";
        BossRushSettlementAnnouncer.NotifyPageStateSettled();
        Need(BattlePending, "旧场应处于等待摘要状态");
        BossRushSettlementAnnouncer.NotifyPageTornDown();
        GSG.UIMgr!.Close(p1.Page);

        var p2 = NewBossPage(state: "Start", target: "新场目标", time: "2'02\"02");
        OpenBossPage(p2.Page);
        BossRushSettlementAnnouncer.NotifyDataMaybeReady();
        Need(!BattlePending, "新场不应继承旧场挂起状态");
        Thread.Sleep(450);
        FThreading.PumpAll();
        Need(!BattleSpoken, "旧场延时任务不得在新场播数据页");
        Need(Of("boss-route").Count == (_mode == RunMode.Baseline ? 0 : 2), "新场只应播自己的摘要，不应出现旧场数据页");
        Expect("离页即清挂起；旧场一次性延时按摘要代号作废，不向新场串页；新场只播自己的摘要。");
        NeedTolkReceives(
            "Boss战结算。复战，挑战成功。对手 旧场目标。耗时 1分01秒00。难度 行者。",
            "Boss战结算。复战，挑战成功。对手 新场目标。耗时 2分02秒02。难度 行者。");
        NeedRouteDetails(
            ("BossRushSettlement", "Boss战结算。复战，挑战成功。对手 旧场目标。耗时 1分01秒00。难度 行者。"),
            ("BossRushSettlement", "Boss战结算。复战，挑战成功。对手 新场目标。耗时 2分02秒02。难度 行者。"));
    }

    static void Case409()
    {
        UseTolk(); AttachBossObservers(withBystander: true);
        WireBossRush(); WireBossRush(); WirePassiveIdle(); WirePassiveIdle();
        BossRushSettlementAnnouncer.SetEventHooks(true);
        Input("迁移后Init两遍：摘要/奖励只订阅一次且旁听保留；DeInit两遍后模块不再路由/播报；重接恢复。");
        var p1 = NewBossPage(state: "Award", mode: "BossIterations", settlement: "Failed", betterTime: true, betterScore: true, debuffs: new List<int> { 1, 2 }, target: "梅山故人");
        OpenBossPage(p1.Page);
        BossRushSettlementAnnouncer.NotifyAwardFocusChanged();
        NeedDeliveries(SummaryIterFail, AwardA);
        NeedModuleEvents(SummaryIterFail, AwardA);
        NeedBystanderEvents(SummaryIterFail, AwardA);
        NeedRouteDetails(("BossRushSettlement", SummaryIterFail), ("BossRushSettlement", AwardA));

        UnwireBossRush(); UnwireBossRush();
        UnwirePassiveIdle(); UnwirePassiveIdle();
        StopSession();
        var p2 = NewBossPage(state: "Start");
        OpenBossPage(p2.Page);
        BossRushSettlementAnnouncer.NotifyDataMaybeReady();
        Need(Of("boss-event").Count == 3, "退订后模块事件仍应发布给旁听");
        Need(DeliveryTexts().Length == 2 && Of("boss-route").Count == 2, "退订后模块订阅不得再路由或送达");

        WireBossRush();
        StopSession();
        var p3 = NewBossPage(state: "Start");
        OpenBossPage(p3.Page);
        BossRushSettlementAnnouncer.NotifyDataMaybeReady();
        Expect("重复Init不叠加；DeInit两遍不抛错且先断模块输出；重接后摘要恢复单次路由与送达；旁听始终保留。");
        NeedDeliveries(SummaryIterFail, AwardA, SummaryRech);
        NeedModuleEvents(SummaryIterFail, AwardA, SummaryRech, SummaryRech);
        NeedBystanderEvents(SummaryIterFail, AwardA, SummaryRech, SummaryRech);
        NeedRouteDetails(("BossRushSettlement", SummaryIterFail), ("BossRushSettlement", AwardA), ("BossRushSettlement", SummaryRech));
    }

    static void Case410()
    {
        UseTolk(); AttachBossObservers(); WireBossRush();
        BossRushSettlementAnnouncer.SetEventHooks(true);
        Input("现状对照（本批不改通道）：奖励格与摘要同走OnAnnounce→SpeechRouter→PassiveSpeech；直连可用时摘要占用则奖励排队，无直连时走Tolk interrupt:true 可打断。");

        UseDirect();
        var gate = new ManualResetEventSlim(false);
        SetDirectHandler(t =>
        {
            if (t.StartsWith("Boss战结算。", StringComparison.Ordinal)) { gate.Wait(); return new DirectReply { Result = NvdaDirect.SpeakResult.Marked }; }
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
        });
        var p1 = NewBossPage(state: "Start");
        OpenBossPage(p1.Page);
        BossRushSettlementAnnouncer.NotifyDataMaybeReady();
        WaitFor(() => Of("direct-enter").Any(e => e.Text == SummaryRech), 3000, "摘要直连占用");
        p1.Ds.CurrentDisplayPageState = "Award";
        BossRushSettlementAnnouncer.NotifyAwardFocusChanged();
        Need(PassiveQueue().Contains(AwardA), "直连摘要占用时奖励格应进入被动FIFO而不是立即抢断");
        Need(!Of("direct-result").Any(e => e.Text == AwardA && e.Result == "Marked"), "摘要未结束前奖励不得立即直连");
        gate.Set();
        WaitPassiveIdle();
        WaitFor(() => Of("direct-result").Any(e => e.Text == AwardA && e.Result == "Marked"), 3000, "奖励在摘要后按队列直连");
        var directOrder = Of("direct-result").Where(e => e.Result == "Marked").OrderBy(e => e.Seq).Select(e => e.Text).ToArray();
        Need(directOrder.SequenceEqual(new[] { SummaryRech, AwardA }), "直连队列顺序应为摘要后奖励");

        WaitPassiveIdle();
        StopSession();
        UseTolk();
        var p2 = NewBossPage(state: "Award");
        OpenBossPage(p2.Page);
        BossRushSettlementAnnouncer.NotifyAwardFocusChanged();
        Expect("现状：直连可用时奖励按被动FIFO排在占用句后；无直连时奖励走Tolk interrupt:true，与摘要同为立即通道。本批保留不改。");
        NeedTolkReceives(SummaryRech, AwardA);
        NeedTolkInterrupts(true, true);
        NeedRouteDetails(("BossRushSettlement", SummaryRech), ("BossRushSettlement", AwardA),
            ("BossRushSettlement", SummaryRech), ("BossRushSettlement", AwardA));
    }

    static void Case411()
    {
        UseTolk(); AttachBossObservers(); WireBossRush();
        BossRushSettlementAnnouncer.SetEventHooks(true);
        Input("静音闸下摘要/奖励被丢且解静音不补；击败横幅占用时摘要被暂存，页面24收起后按原顺序补播。");

        A11yTolk.Suppressed = true;
        var p1 = NewBossPage(state: "Award");
        OpenBossPage(p1.Page);
        BossRushSettlementAnnouncer.NotifyAwardFocusChanged();
        Need(Of("tolk-suppressed").Count == 2, "静音时摘要与奖励都应被静音闸挡下");
        Need(DeliveryTexts().Length == 0, "静音期间不得出声");
        A11yTolk.Suppressed = false;
        Need(DeliveryTexts().Length == 0, "解静音后不得补播");
        StopSession();
        var p2 = NewBossPage(state: "Start");
        OpenBossPage(p2.Page);
        BossRushSettlementAnnouncer.NotifyDataMaybeReady();
        Need(DeliveryTexts().Length == 1 && DeliveryTexts()[0] == SummaryRech, "新一场摘要应正常播报");

        StopSession();
        BannerHold.SpeakBanner("已击败Boss");
        Need(Of("tolk-receive").Any(e => e.Text == "已击败Boss"), "横幅应先开口");
        var p3 = NewBossPage(state: "Start");
        OpenBossPage(p3.Page);
        BossRushSettlementAnnouncer.NotifyDataMaybeReady();
        Need(Of("tolk-held").Any(e => e.Text == SummaryRech), "横幅占用期间摘要应被暂存");
        BannerHold.NotifyPageActive(EnPageID.Defeated, true);
        BannerHold.NotifyPageActive(EnPageID.Defeated, false);
        WaitFor(() => Of("tolk-receive").Count >= 3, 3500, "横幅放闸后补播摘要");
        FThreading.PumpAll();
        Expect("静音丢当前不补；解静音新场正常；横幅暂存摘要并在放闸后补播一次。");
        NeedTolkReceives(SummaryRech, "已击败Boss", SummaryRech);
        NeedRouteDetails(("BossRushSettlement", SummaryRech), ("BossRushSettlement", AwardA), ("BossRushSettlement", SummaryRech), ("BossRushSettlement", SummaryRech));
    }

    static void Case412()
    {
        UseTolk(); AttachBossObservers(); WireBossRush();
        BossRushSettlementAnnouncer.SetEventHooks(true);
        Input("顶层页判断：结算页在顶true、换顶false、切回true；活动期间外部Poll不双读；停止后Poll可补启动且事件模式不起定时器。");

        var p1 = NewBossPage(state: "Start");
        OpenBossPage(p1.Page);
        Need(BossRushSettlementAnnouncer.IsCurrentPage(), "结算页在顶应返回true");
        var other = new GSUIPage { PageID = 999 };
        GSG.GSPageOP!.TopPage.Fire(p1.Page, other);
        Need(!BossRushSettlementAnnouncer.IsCurrentPage(), "换顶到其他页面应返回false");
        GSG.GSPageOP.TopPage.Fire(other, p1.Page);
        Need(BossRushSettlementAnnouncer.IsCurrentPage(), "切回结算页应返回true");
        BossRushSettlementAnnouncer.NotifyDataMaybeReady();
        BossRushSettlementAnnouncer.Poll();
        Need(Of("tolk-receive").Count(e => e.Text == SummaryRech) == 1 && BossTimer == null, "活动期间外部Poll不得双读");

        BossRushSettlementAnnouncer.Stop();
        Need(!BossActive, "Stop后应非活动");
        BossRushSettlementAnnouncer.Poll();
        Need(BossActive && BossTimer == null, "外部Poll应能补启动；事件模式仍不建定时器");
        Expect("顶层页通知正确更新；活动期间Poll不双读；停止后Poll按事件模式补启动。");
        NeedDeliveries(SummaryRech);
        NeedRouteDetails(("BossRushSettlement", SummaryRech));
    }
}