using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static readonly string[] StandardLines = { "制作人员", "制作，张三", "演出，李四" };
    static readonly string[] OpeningPlusStandard = { "片尾报幕开始", "制作人员", "制作，张三", "演出，李四" };

    static void Case201()
    {
        UseTolk(); AttachEndCreditsObservers(); WireAll();
        Input("默认关闭、非片尾页、同页重复构造；启用后重复Apply只注册一个100ms任务；首拍开场一次，未到时不提前出行。");
        var nonCredits = new GSUIPage { PageID = 999 };
        var disabledPage = new ProbeCreditsPage(StandardData());
        EndCreditsAnnouncer.Apply();
        GSUIPagePropWatch.FirePageConstructed(nonCredits);
        EndCreditsAnnouncer.Apply();
        GSUIPagePropWatch.FirePageConstructed(disabledPage);
        Need(!EndCreditsAnnouncer.Enabled, "默认应为关闭");
        Need(GameFrameTick.RegisterCount == 0 && GameFrameTick.ActiveCount == 0, "关闭或非片尾页不应注册任务");

        EndCreditsAnnouncer.SetEnabled(true);
        EndCreditsAnnouncer.Apply();
        OpenCredits(disabledPage, enable: false);
        Need(GameFrameTick.RegisterCount == 1 && GameFrameTick.ActiveCount == 1, "启用后只应注册一个任务");
        var entry = GameFrameTick.Entries.First(e => e.Active);
        Need(entry.IntervalMs == 100, $"100ms 检查节拍不符：{entry.IntervalMs}");
        GSUIPagePropWatch.FirePageConstructed(disabledPage);
        Need(GameFrameTick.RegisterCount == 1, "同页重复构造不得注册第二场");

        FireTick();
        Need(Started, "首拍应完成 TryStart");
        FireTick();
        Expect("默认关/非片尾页不注册；启用后只一份100ms任务；第一拍准备数据，开场只一次，下一条未到期不提前念。");
        NeedDeliveries("片尾报幕开始");
        NeedTolkReceives("片尾报幕开始");
        NeedTolkInterrupts(true);
        NeedRouteDetails();
    }

    static void Case202()
    {
        UseTolk(); AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var page = new ProbeCreditsPage(null);
        Input("片尾页先构造但数据未就绪：首拍不开口；晚填正式数据后下一拍启动，开场只一次。");
        OpenCredits(page, enable: false);
        FireTick();
        Need(!Started, "数据未就绪时不应 TryStart 成功");
        NeedTolkReceives();
        NeedRouteDetails();

        page.SetData(StandardData());
        FireTick();
        Need(Started, "数据就绪后应启动");
        SetNextDue(Environment.TickCount - 1);
        FireTick();
        Expect("首拍无数据不播；数据晚到后开场一次，随后只从第一行继续。");
        NeedDeliveries("片尾报幕开始", "制作人员");
        NeedTolkReceives("片尾报幕开始", "制作人员");
        NeedTolkInterrupts(true, false);
        NeedRouteDetails();
    }

    static void Case203()
    {
        UseTolk(); AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var data = CatalogData(
            ("LTextMiddle", "- 制作人员 -"),
            ("TxtName", "张三"), ("TxtPosition", "制作"),
            ("TxtName", "张三"), ("TxtPosition", "制作"),
            ("TxtPosition", "2024年"),
            ("LTextMiddle", "---"),
            ("TxtName", "李四"), ("TxtPosition", "演出"));
        var expected = new[] { "出品与制作", "2024年", "制作人员", "制作，张三", "制作，张三", "演出，李四" };
        Input("正式目录生成多段多行、连续同名、空标题、年份与装饰短横；按目录结果逐行播放，不按姓名去重。");
        var catalogLines = FlattenSections(data);
        Need(catalogLines.SequenceEqual(expected, StringComparer.Ordinal),
            $"正式目录生成不符：实际 {string.Join(" | ", catalogLines)}");

        var page = new ProbeCreditsPage(data);
        OpenCredits(page, enable: false);
        FireTick();
        foreach (var _ in expected) { SetNextDue(Environment.TickCount - 1); FireTick(); }
        var want = new List<string> { "片尾报幕开始" }; want.AddRange(expected);
        Expect("目录生成与播报顺序一致：2024年提前、空标题跳过、装饰短横擦除、连续同名保留两条。");
        NeedDeliveries(want.ToArray());
        NeedTolkReceives(want.ToArray());
        NeedTolkInterrupts(new[] { true }.Concat(expected.Select(_ => false)).ToArray());
        NeedRouteDetails();
        Need(SpeechChars == expected.Sum(s => s.Length), "字符计数应与发出各行长度之和一致");
    }

    static void Case204()
    {
        UseTolk(); AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var data = CatalogData(("LTextMiddle", "---"));
        var page = new ProbeCreditsPage(data);
        Input("目录只有空标题段，摊平后无任何可念行：不播开场，注销任务并复位。");
        OpenCredits(page, enable: false);
        FireTick();
        Expect("空表：Tolk 零、路由零、任务注销、状态未启动。");
        Need(!Started, "空表不应置为已开始");
        Need(GameFrameTick.RegisterCount == 1 && GameFrameTick.UnregisterCount == 1 && GameFrameTick.ActiveCount == 0,
            "空表应在 TryStart 后注销任务");
        NeedTolkReceives();
        NeedRouteDetails();
    }

    static void Case205()
    {
        UseDirect();
        SetDirectHandler(_ => new DirectReply { Result = NvdaDirect.SpeakResult.Marked });
        AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var page = new ProbeCreditsPage(StandardData());
        Input("直连排队模式：开场仍Tolk打断一次；逐行经EndCredits路由交被动直连Marked；末行完成后正常收尾。");
        OpenCredits(page, enable: false);
        FireTick();
        NeedTolkReceives("片尾报幕开始"); NeedTolkInterrupts(true);
        foreach (var _ in StandardLines) { FireTick(); WaitPassiveIdle(); }
        Need(Index == StandardLines.Length, $"索引应到末尾，实际 {Index}");
        Need(LastSent == StandardLines[^1], $"_lastSent 应为末行，实际 {LastSent}");
        Need(SpeechChars == StandardLines.Sum(s => s.Length), "字符计数不符");
        FireTick();
        Expect("开场Tolk一次，三行依次路由直连Marked；末行后注销任务、Silence、状态清零。");
        NeedDeliveries(OpeningPlusStandard);
        NeedTolkReceives("片尾报幕开始");
        NeedDirectMarked(StandardLines);
        NeedRouteDetails(StandardLines.Select(s => ("EndCredits", s)).ToArray());
        NeedModuleEvents(StandardLines);
        Need(GameFrameTick.ActiveCount == 0 && GameFrameTick.UnregisterCount == 1, "念完后应注销任务");
        Need(!Started && Index == 0 && LastSent == "" && SpeechChars == 0, "念完后状态未复位");
        Need(Of("tolk-silence").Count == 1, "念完收尾应只保留原清理顺序");
    }

    static void Case206()
    {
        UseDirect();
        var gate = new ManualResetEventSlim(false);
        SetDirectHandler(t =>
        {
            if (t == "制作人员")
            {
                Sim.Record("direct-block", text: t, channel: "Direct");
                gate.Wait();
            }
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
        });
        AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var page = new ProbeCreditsPage(StandardData());
        Input("直连下被动通道忙与Tolk估计忙：两种忙时下一拍都不能偷走一行；转空闲后每拍最多送一行。");
        OpenCredits(page, enable: false);
        FireTick();
        FireTick();
        WaitFor(() => Of("direct-enter").Any(e => e.Text == "制作人员"), 3000, "首行直连开口");
        Need(Index == 1, $"发出首行后索引应为1，实际 {Index}");
        int routesAtBusy = Of("endcredits-route").Count;
        FireTick();
        Need(Index == 1 && Of("endcredits-route").Count == routesAtBusy, "被动忙时不得偷走下一行");
        gate.Set(); WaitPassiveIdle();

        A11yTolk.IsLikelySpeaking = true;
        FireTick();
        Need(Index == 1 && Of("endcredits-route").Count == routesAtBusy, "Tolk估计忙时不得偷走下一行");
        A11yTolk.IsLikelySpeaking = false;
        FireTick(); WaitPassiveIdle();
        Need(Index == 2, "转空闲后应只送一行");
        FireTick(); WaitPassiveIdle();
        Need(Index == 3, "再一拍才送末行");
        FireTick();
        Expect("忙时索引不动；放行后逐拍一行，不丢不重，末行后正常收尾。");
        NeedDeliveries(OpeningPlusStandard);
        NeedTolkReceives("片尾报幕开始");
        NeedDirectMarked(StandardLines);
        NeedRouteDetails(StandardLines.Select(s => ("EndCredits", s)).ToArray());
        Need(GameFrameTick.ActiveCount == 0 && GameFrameTick.UnregisterCount == 1, "末行后应注销");
    }

    static void Case207()
    {
        UseTolk(); AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        A11yTolk.IsLikelySpeaking = false;
        var page = new ProbeCreditsPage(StandardData());
        Input("无直连备用节奏：开场Tolk打断；首行从开场估时起算；799ms边界未到不发、到期发一行interrupt=false；末行完成后才收尾。");
        OpenCredits(page, enable: false);
        FireTick();
        int expectedFirst = A11yTolk.EstimateSpeechMs("片尾报幕开始");
        int firstDelta = GetNextDue() - Environment.TickCount;
        Need(firstDelta > 1000 && firstDelta <= expectedFirst + 150, $"首行估时不符：delta={firstDelta}, estimate={expectedFirst}");
        FireTick();
        NeedTolkReceives("片尾报幕开始");
        Need(Index == 0, "首行未到估时不得发");

        SetNextDue(Environment.TickCount + 50);
        FireTick();
        Need(Index == 0, "间隔未满（模拟799ms侧）不得发送");
        SetNextDue(Environment.TickCount - 1);
        FireTick();
        NeedTolkReceives("片尾报幕开始", "制作人员");
        NeedTolkInterrupts(true, false);
        int nextDelta = GetNextDue() - Environment.TickCount;
        Need(nextDelta >= 650 && nextDelta <= 850, $"下一行800ms间隔不符：{nextDelta}");

        SetNextDue(Environment.TickCount + 50);
        FireTick();
        Need(Index == 1, "799ms侧不得提前发第二行");
        SetNextDue(Environment.TickCount - 1); FireTick();
        SetNextDue(Environment.TickCount - 1); FireTick();
        Need(Index == 3, "到期后各行应逐拍发送");
        Need(SpeechChars == StandardLines.Sum(s => s.Length), "字符计数不符");
        A11yTolk.IsLikelySpeaking = true;
        FireTick();
        Need(GameFrameTick.ActiveCount == 1, "末行还没念完时不得提前收尾");
        A11yTolk.IsLikelySpeaking = false;
        FireTick();
        Expect("首句估时与800ms备用间隔保留；每行interrupt=false；末行完成后才注销；不经过路由/被动。");
        NeedDeliveries(OpeningPlusStandard);
        NeedTolkReceives(OpeningPlusStandard);
        NeedTolkInterrupts(true, false, false, false);
        NeedRouteDetails();
        NeedNoDirect();
        Need(GameFrameTick.ActiveCount == 0 && GameFrameTick.UnregisterCount == 1, "末行完成后应注销");
    }

    static void Case208()
    {
        UseTolk(); AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        A11yTolk.IsLikelySpeaking = false;
        var page = new ProbeCreditsPage(StandardData());
        Input("播放中先无直连发首行，再切直连发第二行，再切回无直连发第三行：不重头、不双送。");
        OpenCredits(page, enable: false);
        FireTick();
        SetNextDue(Environment.TickCount - 1); FireTick();
        NeedTolkReceives("片尾报幕开始", "制作人员");
        UseDirect();
        FireTick(); WaitPassiveIdle();
        Need(Index == 2, "切直连后应只前进一行");
        Sim.DirectOn = false;
        SetNextDue(Environment.TickCount - 1); FireTick();
        Expect("能力切换按当前拍连续推进：只多发一行，不重播开场、不重复前文。");
        NeedDeliveries(OpeningPlusStandard);
        NeedTolkReceives("片尾报幕开始", "制作人员", "演出，李四");
        NeedTolkInterrupts(true, false, false);
        NeedDirectMarked("制作，张三");
        NeedRouteDetails(("EndCredits", "制作，张三"));
        NeedModuleEvents("制作，张三");
    }

    static void Case209()
    {
        UseDirect();
        SetDirectHandler(_ => new DirectReply { Result = NvdaDirect.SpeakResult.Marked });
        AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var page = new ProbeCreditsPage(StandardData());
        Input("播到一半模拟跳过，再重开新场；随后页面隐藏。核对撤队/打断/Silence/注销/复位与下一次首行。");
        OpenCredits(page, enable: false);
        FireTick();
        FireTick(); WaitPassiveIdle();
        Need(Index == 1, "首行后索引应为1");
        GSB1UIUtil.EndingStat = EEndingCreditsStat.Finished;
        FireTick();
        Need(GameFrameTick.ActiveCount == 0 && GameFrameTick.UnregisterCount == 1, "跳过后应注销任务");
        Need(!Started && Index == 0 && LastSent == "" && SpeechChars == 0, "跳过后状态未复位");
        Need(Of("tolk-silence").Count == 1, "跳过应仍执行原清理顺序");

        GSB1UIUtil.EndingStat = EEndingCreditsStat.Playing;
        page.IsShowing.Value = true;
        GSUIPagePropWatch.FirePageConstructed(page);
        FireTick();
        FireTick(); WaitPassiveIdle();
        Need(Index == 1, "重开新场应重新从首行开始");
        page.IsShowing.Value = false;
        FireTick();
        Expect("跳过/隐藏各收尾一次；重开新场开场后从首行续播；旧场不串页。");
        NeedDeliveries("片尾报幕开始", "制作人员", "片尾报幕开始", "制作人员");
        NeedTolkReceives("片尾报幕开始", "片尾报幕开始");
        NeedTolkInterrupts(true, true);
        NeedDirectMarked("制作人员", "制作人员");
        NeedRouteDetails(("EndCredits", "制作人员"), ("EndCredits", "制作人员"));
        Need(Of("tolk-silence").Count == 2 && GameFrameTick.ActiveCount == 0, "隐藏后应再次收尾");
    }

    static void Case210()
    {
        UseDirect();
        SetDirectHandler(_ => new DirectReply { Result = NvdaDirect.SpeakResult.Marked });
        AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var page = new ProbeCreditsPage(StandardData());
        Input("播放中关开关立即收工；重新打开开关并进新片尾页可再次启动，开场与首行都正常。");
        OpenCredits(page, enable: false);
        FireTick();
        FireTick(); WaitPassiveIdle();
        EndCreditsAnnouncer.SetEnabled(false);
        Need(GameFrameTick.ActiveCount == 0 && GameFrameTick.UnregisterCount == 1, "关开关应注销任务");
        Need(!Started && Index == 0 && LastSent == "", "关开关状态未复位");
        Need(Of("tolk-silence").Count == 1, "关开关应执行原清理");

        EndCreditsAnnouncer.SetEnabled(true);
        var page2 = new ProbeCreditsPage(StandardData());
        OpenCredits(page2, enable: false);
        FireTick();
        FireTick(); WaitPassiveIdle();
        Expect("关开关立即收工；重新启用后新页可再次开场并逐行播报。");
        NeedDeliveries("片尾报幕开始", "制作人员", "片尾报幕开始", "制作人员");
        NeedTolkReceives("片尾报幕开始", "片尾报幕开始");
        NeedDirectMarked("制作人员", "制作人员");
        NeedRouteDetails(("EndCredits", "制作人员"), ("EndCredits", "制作人员"));
    }

    static void Case211()
    {
        UseDirect();
        SetDirectHandler(_ => new DirectReply { Result = NvdaDirect.SpeakResult.Marked });
        AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var page = new ProbeCreditsPage(StandardData());
        Input("直连排队模式下一行待发；先执行DeInit退订ModMain事件，再放行Tick：模块不得再路由或送达，随后Stop清理。");
        OpenCredits(page, enable: false);
        FireTick();
        UnwireAll();
        FireTick();
        Need(Index == 1, "退订后 Tick 仍只推进自身索引");
        Need(Of("endcredits-event").Any(e => e.Text == "制作人员"), "EndCredits 模块事件应已发布（供旁听）");
        Need(RouteDetails().Length == 0, "ModMain退订后不得再有路由记录");
        NeedDirectMarked();
        NeedDeliveries("片尾报幕开始");
        EndCreditsAnnouncer.Stop();
        Expect("卸载先断输出：DeInit退订后旧Tick只发事件不路由、不直送；Stop注销并清理。");
        Need(GameFrameTick.ActiveCount == 0 && GameFrameTick.UnregisterCount == 1, "Stop应注销任务");
        Need(Of("tolk-silence").Count == 1, "Stop应执行原清理");
    }

    static void Case212()
    {
        UseDirect();
        var gate = new ManualResetEventSlim(false);
        SetDirectHandler(t =>
        {
            if (t == "制作人员") { Sim.Record("direct-block", text: t, channel: "Direct"); gate.Wait(); }
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
        });
        AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var page = new ProbeCreditsPage(StandardData());
        Input("首行在直连占用时停止片尾；被动队列里另有一条无关消息。要求只撤末句、不清空整个队列。");
        OpenCredits(page, enable: false);
        FireTick();
        FireTick();
        WaitFor(() => Of("direct-enter").Any(e => e.Text == "制作人员"), 3000, "首行直连开口");
        PassiveSpeech.Announce("无关消息");
        Need(PassiveQueue().SequenceEqual(new[] { "无关消息" }), "停止前被动队列应含无关消息");
        page.IsShowing.Value = false;
        FireTick();
        Need(GameFrameTick.ActiveCount == 0 && GameFrameTick.UnregisterCount == 1, "隐藏后应注销");
        Need(PassiveQueue().SequenceEqual(new[] { "无关消息" }), "停止不得清空整个被动队列");
        gate.Set();
        WaitFor(() => Of("direct-result").Any(e => e.Result == "Marked" && e.Text == "无关消息"), 3500, "无关消息放行后送达");
        PumpFor(100);
        Expect("停止只撤片尾末句，不整队清空；无关消息放行后仍按原通道送达。");
        Need(Of("tolk-silence").Count == 1, "停止应记一次 Silence");
        Need(DeliveryTexts().Contains("无关消息"), "无关消息必须送达");
        Need(Of("direct-result").Any(e => e.Result == "Marked" && e.Text == "无关消息"), "无关消息应直连Marked");
        NeedRouteDetails(("EndCredits", "制作人员"));
    }

    static void Case213()
    {
        UseDirect();
        SetDirectHandler(_ => new DirectReply { Result = NvdaDirect.SpeakResult.Marked });
        AttachEndCreditsObservers(withBystander: true);
        WireAll(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.Apply();
        EndCreditsAnnouncer.SetEnabled(true);
        var page = new ProbeCreditsPage(StandardData());
        Input("迁移后提取Init执行两遍、Apply执行两遍：事件、路由、送达只一次且旁听保留；随后DeInit两遍、再重接。");
        OpenCredits(page, enable: false);
        FireTick();
        FireTick(); WaitPassiveIdle();
        Need(GameFrameTick.RegisterCount == 1, "Apply两遍只能注册一个任务");
        NeedRouteDetails(("EndCredits", "制作人员"));
        NeedModuleEvents("制作人员");
        NeedBystanderEvents("制作人员");
        NeedDeliveries("片尾报幕开始", "制作人员");

        UnwireAll(); UnwireAll();
        FireTick();
        Need(Index == 2, "DeInit后旧Tick仍可推进索引");
        Need(Of("endcredits-event").Any(e => e.Text == "制作，张三"), "事件仍应发布给旁听");
        NeedRouteDetails(("EndCredits", "制作人员"));
        NeedDeliveries("片尾报幕开始", "制作人员");

        WireAll();
        FireTick(); WaitPassiveIdle();
        Expect("重复Init/DeInit不叠加订阅；旁听保留；重接后下一行恢复单次路由与送达。");
        NeedRouteDetails(("EndCredits", "制作人员"), ("EndCredits", "演出，李四"));
        NeedModuleEvents("制作人员", "制作，张三", "演出，李四");
        NeedBystanderEvents("制作人员", "制作，张三", "演出，李四");
        NeedDeliveries("片尾报幕开始", "制作人员", "演出，李四");
    }

    static void Case214()
    {
        UseTolk(); AttachEndCreditsObservers();
        Input("Apply两遍后无页面连续Stop两遍：自身订阅必须摘掉、旁听保留；旧页面回调迟到不注册不开场；重新Apply后恢复。");
        EndCreditsAnnouncer.SetEnabled(true);
        EndCreditsAnnouncer.Apply();
        EndCreditsAnnouncer.Apply();
        var oldHandlers = PageBuiltHandlers();
        Need(oldHandlers.Length == 1, $"Apply两遍只应有一个片尾页面回调，实际 {oldHandlers.Length}");
        AttachPageBystander();
        Need(PageBuiltSubscriberCount() == 2, $"Stop前应有片尾回调与旁听各一份，实际 {PageBuiltSubscriberCount()}");

        EndCreditsAnnouncer.Stop();
        EndCreditsAnnouncer.Stop();
        Need(PageBuiltSubscriberCount() == 1, $"Stop两遍应只摘掉自身并保留旁听，实际订阅 {PageBuiltSubscriberCount()}");

        var page = new ProbeCreditsPage(StandardData());
        page.IsShowing.Value = true;
        GSG.UIMgr!.Show(page);
        foreach (var handler in oldHandlers) handler(page);
        GSUIPagePropWatch.FirePageConstructed(page);
        Need(GameFrameTick.RegisterCount == 0 && GameFrameTick.ActiveCount == 0, "Stop后旧页面构造回调不得注册任务");
        NeedTolkReceives();
        NeedNoDirect();
        NeedModuleEvents();
        NeedRouteDetails();
        NeedDeliveries();
        Need(Of("page-bystander").Count == 1, "页面构造事件必须继续送达旁听一份");

        EndCreditsAnnouncer.Apply();
        foreach (var handler in oldHandlers) handler(page);
        Need(GameFrameTick.RegisterCount == 0 && GameFrameTick.ActiveCount == 0, "重新Apply后旧安装的页面回调仍应失效");
        OpenCredits(page, enable: false);
        Need(GameFrameTick.RegisterCount == 1 && GameFrameTick.ActiveCount == 1, "重新Apply后新页面应正常登记任务");
        FireTick();
        Need(Started, "重新Apply后新场应正常开场");
        Expect("Apply两遍只有一个安装；Stop两遍摘掉自身且临时回调失效，旁听仍收到页面构造；重新Apply后新场正常开场，旧安装回调不能干扰。");
        NeedTolkReceives("片尾报幕开始");
        NeedTolkInterrupts(true);
        NeedDeliveries("片尾报幕开始");
        NeedModuleEvents();
        NeedRouteDetails();
        Need(GameFrameTick.RegisterCount == 1 && GameFrameTick.UnregisterCount == 0, "重新安装后只应登记一份新任务");
        Need(Of("page-bystander").Count == 2, "旁听应继续收到重新安装后的页面构造");
    }

    static void Case215()
    {
        UseDirect();
        SetDirectHandler(_ => new DirectReply { Result = NvdaDirect.SpeakResult.Marked });
        AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var page = new ProbeCreditsPage(StandardData());
        Input("215订正：末行已念完后停止；被动队列有前后不同文案与两条同文旁听消息，停止必须一条不删，放行后按原顺序送达。");
        OpenCredits(page, enable: false);
        FireTick();
        FireTick(); WaitPassiveIdle();
        Need(LastSent == "制作人员", "先正常念完首行作为末句");
        PassiveSpeech.SetBannerHold(true);
        SpeechRouter.Submit(SpeechSource.GeneralPopup, "前邻居");
        SpeechRouter.Submit(SpeechSource.GeneralPopup, "制作人员");
        SpeechRouter.Submit(SpeechSource.GeneralPopup, "制作人员");
        SpeechRouter.Submit(SpeechSource.GeneralPopup, "后邻居");
        var beforeStop = new[] { "前邻居", "制作人员", "制作人员", "后邻居" };
        Need(PassiveQueue().SequenceEqual(beforeStop), "停止前队列顺序应为前后邻居夹两条同文");
        EndCreditsAnnouncer.SetEnabled(false);
        Need(PassiveQueue().SequenceEqual(beforeStop), "片尾末句已念完时，停止不得删除任何同文或不同文旁听消息");
        EndCreditsAnnouncer.Stop();
        EndCreditsAnnouncer.Stop();
        Need(PassiveQueue().SequenceEqual(beforeStop), "重复停止不得继续删除队列消息");
        PassiveSpeech.SetBannerHold(false);
        WaitPassiveIdle();
        Expect("末句已经念完，停止不按文本删除任何旁听消息；前后不同文与两条同文按原顺序全部送达。");
        NeedTolkReceives("片尾报幕开始");
        NeedDeliveries("片尾报幕开始", "制作人员", "前邻居", "制作人员", "制作人员", "后邻居");
        NeedDirectMarked("制作人员", "前邻居", "制作人员", "制作人员", "后邻居");
        NeedRouteDetails(("EndCredits", "制作人员"));
    }

    static void Case216()
    {
        UseDirect();
        SetDirectHandler(t => t == "制作人员"
            ? new DirectReply { Result = NvdaDirect.SpeakResult.Failed, ErrorCode = 1717 }
            : new DirectReply { Result = NvdaDirect.SpeakResult.Marked });
        AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var page = new ProbeCreditsPage(StandardData());
        Input("直连1717：首行由Tolk补播；此后直连停用，下一拍按无直连备用节奏继续，不乱序不重播开场。");
        OpenCredits(page, enable: false);
        FireTick();
        FireTick();
        WaitFor(() => Of("tolk-receive").Count >= 2, 3500, "1717后首行Tolk补播");
        Need(Index == 1, "首行发出后索引应为1");
        SetNextDue(Environment.TickCount - 1);
        FireTick();
        Expect("1717当前行由Tolk补播，随后按无直连节奏发下一行；不重排、不重播开场。");
        NeedDeliveries("片尾报幕开始", "制作人员", "制作，张三");
        NeedTolkReceives("片尾报幕开始", "制作人员", "制作，张三");
        NeedTolkInterrupts(true, true, false);
        Need(Of("direct-result").Any(e => e.Result == "Failed" && e.Detail == "1717" && e.Text == "制作人员"), "应记录1717直连失败");
        NeedRouteDetails(("EndCredits", "制作人员"));
        NeedModuleEvents("制作人员");
    }

    static void Case217()
    {
        UseTolk(); AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var page = new ProbeCreditsPage(StandardData());
        Input("设置菜单静音：开场与首行均被挡下；解静音不补旧句；后续新行正常按备用节奏念出。");
        A11yTolk.Suppressed = true;
        OpenCredits(page, enable: false);
        FireTick();
        SetNextDue(Environment.TickCount - 1); FireTick();
        Need(Index == 1, "静音时行索引仍按原逻辑前进");
        A11yTolk.Suppressed = false;
        FireTick();
        Need(Of("tolk-receive").Count == 0, "解静音不得补念旧开场或旧行");
        SetNextDue(Environment.TickCount - 1); FireTick();
        Expect("静音旧句不补，解静音后只念后续新行，且仍为interrupt=false。");
        NeedTolkReceives("制作，张三");
        NeedTolkInterrupts(false);
        Need(Of("tolk-suppressed").Select(e => e.Text).SequenceEqual(new[] { "片尾报幕开始", "制作人员" }), "静音挡下记录不符");
        NeedRouteDetails();
    }

    static void Case218()
    {
        UseTolk(); AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        A11yTolk.IsLikelySpeaking = false;
        Input("击败横幅占用期间打开片尾：开场与首行被Tolk暂存；页面24收起放闸后按原顺序补播。");
        BannerHold.SpeakBanner("已击败Boss");
        var page = new ProbeCreditsPage(StandardData());
        OpenCredits(page, enable: false);
        FireTick();
        SetNextDue(Environment.TickCount - 1); FireTick();
        Need(!Of("tolk-receive").Any(e => e.Text == "片尾报幕开始"), "横幅占用中开场不得提前出声");
        Need(!Of("tolk-receive").Any(e => e.Text == "制作人员"), "横幅占用中首行不得提前出声");
        BannerHold.NotifyPageActive(EnPageID.Defeated, true);
        BannerHold.NotifyPageActive(EnPageID.Defeated, false);
        WaitFor(() => Of("tolk-receive").Count >= 3, 3500, "横幅放闸补播");
        FThreading.PumpAll();
        Expect("横幅先开口；放闸后开场与首行按原顺序各补一次。");
        NeedTolkReceives("已击败Boss", "片尾报幕开始", "制作人员");
        NeedTolkInterrupts(true, true, false);
        Need(Of("tolk-held").Count == 2, "应暂存开场与首行两条");
        Need(Of("tolk-hold-end").Count == 1, "应正常放闸一次");
        NeedRouteDetails();
    }

    static void Case219()
    {
        UseDirect();
        var gate = new ManualResetEventSlim(false);
        SetDirectHandler(t =>
        {
            if (t == "制作人员")
            {
                gate.Wait();
                return new DirectReply { Result = NvdaDirect.SpeakResult.NoMark };
            }
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
        });
        AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var page = new ProbeCreditsPage(StandardData());
        Input("首行直连占用中玩家按键打断（interrupt=true），之后NoMark：旧行不强补；下一拍继续发后续行。");
        OpenCredits(page, enable: false);
        FireTick();
        FireTick();
        WaitFor(() => Of("direct-enter").Any(e => e.Text == "制作人员"), 3000, "首行直连开口");
        A11yTolk.Speak("玩家按键", interrupt: true);
        gate.Set(); WaitPassiveIdle();
        NeedDirectMarked();
        Need(Of("direct-result").Any(e => e.Text == "制作人员" && e.Result == "NoMark"), "首行应以NoMark结束");
        FireTick(); WaitPassiveIdle();
        Expect("主动打断的首行不强补；下一拍只发下一行，不重播旧行和开场。");
        NeedDeliveries("片尾报幕开始", "玩家按键", "制作，张三");
        NeedTolkReceives("片尾报幕开始", "玩家按键");
        NeedTolkInterrupts(true, true);
        NeedDirectMarked("制作，张三");
        NeedRouteDetails(("EndCredits", "制作人员"), ("EndCredits", "制作，张三"));
    }

    static void Case220()
    {
        UseDirect();
        SetDirectHandler(_ => new DirectReply { Result = NvdaDirect.SpeakResult.Marked });
        AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var first = new ProbeCreditsPage(null);
        Input("214补充：片尾页已打开但首拍数据未就绪时Stop，以及首行正在播时Stop；核对任务注销、连续Stop不重复清理且重新Apply可恢复。");
        OpenCredits(first, enable: false);
        Need(GameFrameTick.RegisterCount == 1 && GameFrameTick.ActiveCount == 1, "数据未就绪时应有任务等待");
        FireTick();
        Need(!Started, "数据未就绪不应开场");
        EndCreditsAnnouncer.Stop();
        Need(GameFrameTick.ActiveCount == 0 && GameFrameTick.UnregisterCount == 1, "未开场时Stop也必须注销任务");
        Need(Of("tolk-silence").Count == 0, "未开场的空闲Stop不得误发Silence");
        NeedTolkReceives();
        NeedModuleEvents();
        NeedRouteDetails();

        EndCreditsAnnouncer.Apply();
        var second = new ProbeCreditsPage(StandardData());
        OpenCredits(second, enable: false);
        FireTick();
        FireTick(); WaitPassiveIdle();
        Need(Started && Index == 1, "重新Apply后新场应先进入首行");
        EndCreditsAnnouncer.Stop();
        EndCreditsAnnouncer.Stop();
        Need(GameFrameTick.ActiveCount == 0 && GameFrameTick.UnregisterCount == 2, "播放中Stop及其重复调用应只清理一次任务");
        Need(Of("tolk-silence").Count == 1, "重复Stop不得重复发送Silence");
        Need(!Started && Index == 0 && LastSent == "", "Stop后本场状态应复位");
        Expect("空闲与播放中Stop均注销任务；空闲不发Silence，播放中只发一次；连续Stop无重复清理，重新Apply后新场正常。");
        NeedDeliveries("片尾报幕开始", "制作人员");
        NeedTolkReceives("片尾报幕开始");
        NeedDirectMarked("制作人员");
        NeedRouteDetails(("EndCredits", "制作人员"));
        NeedModuleEvents("制作人员");
    }

    static void Case221()
    {
        UseDirect();
        SetDirectHandler(_ => new DirectReply { Result = NvdaDirect.SpeakResult.Marked });
        AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var first = new ProbeCreditsPage(StandardData());
        Input("214补充：旧场首行后保存旧页面回调和旧帧回调；Stop→Apply→新场前后分别放行旧回调，核对新场索引、任务、开场与首行。");
        OpenCredits(first, enable: false);
        FireTick();
        FireTick(); WaitPassiveIdle();
        Need(Index == 1, "旧场首行后索引应为1");
        var oldHandlers = PageBuiltHandlers();
        var oldTick = CaptureActiveTick();
        EndCreditsAnnouncer.Stop();
        Need(GameFrameTick.ActiveCount == 0 && GameFrameTick.UnregisterCount == 1, "旧场Stop应注销任务");
        int routesBefore = Of("endcredits-route").Count;

        EndCreditsAnnouncer.Apply();
        var second = new ProbeCreditsPage(StandardData());
        foreach (var handler in oldHandlers) handler(second);
        oldTick();
        Need(GameFrameTick.RegisterCount == 1 && GameFrameTick.ActiveCount == 0, "新场登记前旧页面/旧帧回调不得创建任务");
        Need(Of("endcredits-route").Count == routesBefore, "旧回调不得产生新路由");

        OpenCredits(second, enable: false);
        Need(GameFrameTick.RegisterCount == 2 && GameFrameTick.ActiveCount == 1, "新场应只登记一份新任务");
        Need(!Started && Index == 0, "新场应从开场前开始");
        oldTick();
        Need(!Started && Index == 0, "新场开场前旧帧回调不得推进索引");
        FireTick();
        Need(Started, "新场首拍应正常开场");
        oldTick();
        Need(Index == 0, "新场开场后旧帧回调不得偷送首行");
        int routesAfterStart = Of("endcredits-route").Count;
        Need(routesAfterStart == routesBefore, "旧帧回调不得在新场产生路由");
        FireTick(); WaitPassiveIdle();
        Expect("旧安装回调在Stop后永久失效；Stop→Apply后旧页面与旧帧回调均不能登记、推进或偷送新场；新场只开场一次并只送首行一次，无多余Silence。");
        NeedDeliveries("片尾报幕开始", "制作人员", "片尾报幕开始", "制作人员");
        NeedTolkReceives("片尾报幕开始", "片尾报幕开始");
        NeedTolkInterrupts(true, true);
        NeedDirectMarked("制作人员", "制作人员");
        NeedRouteDetails(("EndCredits", "制作人员"), ("EndCredits", "制作人员"));
        NeedModuleEvents("制作人员", "制作人员");
        Need(Of("tolk-silence").Count == 1, "只有旧场Stop应发送Silence，旧回调不得触发额外清理");
        Need(Index == 1 && GameFrameTick.RegisterCount == 2 && GameFrameTick.UnregisterCount == 1,
            "新场索引或任务登记被旧回调干扰");
    }

    static void Case222()
    {
        UseDirect();
        SetDirectHandler(_ => new DirectReply { Result = NvdaDirect.SpeakResult.Marked });
        AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var first = new ProbeCreditsPage(StandardData());
        Input("214补充：同一模块连续进入两个不同片尾页；保存旧帧回调，换页后旧回调不得推进新场，新场只登记与开场一次。");
        OpenCredits(first, enable: false);
        FireTick();
        FireTick(); WaitPassiveIdle();
        Need(Index == 1, "第一场首行后索引应为1");
        var oldTick = CaptureActiveTick();

        var second = new ProbeCreditsPage(StandardData());
        OpenCredits(second, enable: false);
        Need(GameFrameTick.RegisterCount == 2 && GameFrameTick.UnregisterCount == 1 && GameFrameTick.ActiveCount == 1,
            "两个不同片尾页应各自登记任务并注销旧任务，不能复用旧帧回调");
        Need(!Started && Index == 0, "换页后新场应从开场前开始");
        oldTick();
        Need(!Started && Index == 0, "换页后旧帧回调不得启动新场");
        FireTick();
        Need(Started, "换页后新帧任务应正常开场");
        oldTick();
        Need(Index == 0, "新场开场后旧帧回调不得偷送首行");
        FireTick(); WaitPassiveIdle();
        Expect("连续两个不同片尾页使用各自帧身份；旧帧回调在新场前后均无效；新场只开场一次、只送首行一次，上一场正常收尾。");
        NeedDeliveries("片尾报幕开始", "制作人员", "片尾报幕开始", "制作人员");
        NeedTolkReceives("片尾报幕开始", "片尾报幕开始");
        NeedTolkInterrupts(true, true);
        NeedDirectMarked("制作人员", "制作人员");
        NeedRouteDetails(("EndCredits", "制作人员"), ("EndCredits", "制作人员"));
        NeedModuleEvents("制作人员", "制作人员");
        Need(Of("tolk-silence").Count == 1, "上一场换页收尾应只发一次Silence");
        Need(Index == 1 && GameFrameTick.ActiveCount == 1, "新场应继续正常运行");
    }

    static void Case223()
    {
        UseDirect();
        SetDirectHandler(_ => new DirectReply { Result = NvdaDirect.SpeakResult.Marked });
        AttachEndCreditsObservers();
        bool beforeFired = false;
        AttachEndCreditsBefore((text, ticket) =>
        {
            if (beforeFired) return;
            beforeFired = true;
            SpeechRouter.Submit(SpeechSource.GeneralPopup, "前置不同");
            SpeechRouter.Submit(SpeechSource.GeneralPopup, "制作人员");
        });
        WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var page = new ProbeCreditsPage(StandardData());
        Input("215补充：空队列让真实Tick走到发布，旁听先排前文、再排后文，本场行夹在中间；关闭只撤本行凭据，旁听顺序与数量不变。");
        OpenCredits(page, enable: false);
        FireTick();
        PassiveSpeech.SetBannerHold(true);
        FireTick();
        Need(EndCreditsTickets.Count == 1, "真实Tick应发布一次本场凭据");
        var ownTicket = EndCreditsTickets[0];
        Need(PassiveQueue().SequenceEqual(new[] { "前置不同", "制作人员", "制作人员" }),
            "空队列发布后应先有旁听前文与本场行在队列");
        Need(ReferenceEquals(PassiveQueueTickets()[2], ownTicket), "本场行应带着本次发布的凭据排在中间");

        SpeechRouter.Submit(SpeechSource.GeneralPopup, "制作人员");
        SpeechRouter.Submit(SpeechSource.GeneralPopup, "后置不同");
        var beforeStop = new[] { "前置不同", "制作人员", "制作人员", "制作人员", "后置不同" };
        Need(PassiveQueue().SequenceEqual(beforeStop), "关闭前应形成前文/本场行/后文顺序");
        A11yTolk.Suppressed = true;
        EndCreditsAnnouncer.SetEnabled(false);
        var afterStop = new[] { "前置不同", "制作人员", "制作人员", "后置不同" };
        Need(PassiveQueue().SequenceEqual(afterStop),
            "停止后应只移除片尾自己的凭据，前后同文与不同文旁听均保留");
        Need(PassiveQueueTickets().All(t => t == null), "停止后迁移队列不应残留本场凭据");
        EndCreditsAnnouncer.Stop();
        EndCreditsAnnouncer.Stop();
        Need(PassiveQueue().SequenceEqual(afterStop), "重复停止不得再撤旁听消息");
        A11yTolk.Suppressed = false;
        PassiveSpeech.SetBannerHold(false);
        WaitPassiveIdle();
        Expect("真实Tick只发一行，本场凭据在队列中间；关闭时只移除凭据对应项，前后同文与不同文旁听保留并按序送达。");
        NeedDeliveries("片尾报幕开始", "前置不同", "制作人员", "制作人员", "后置不同");
        NeedDirectMarked("前置不同", "制作人员", "制作人员", "后置不同");
        NeedTolkReceives("片尾报幕开始");
        NeedRouteDetails(("EndCredits", "制作人员"));
        NeedModuleEvents("制作人员");
    }

    static void Case224()
    {
        UseDirect();
        var gate = new ManualResetEventSlim(false);
        SetDirectHandler(t =>
        {
            if (t == "制作人员") { Sim.Record("direct-block", text: t, channel: "Direct"); gate.Wait(); }
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
        });
        AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var page = new ProbeCreditsPage(StandardData());
        Input("215补充：本场行已被直连取走并阻塞时Stop；队列里前后同文与不同文旁听一条都不能按同文误删。");
        OpenCredits(page, enable: false);
        FireTick(); FireTick();
        WaitFor(() => Of("direct-enter").Any(e => e.Text == "制作人员"), 3000, "本场行进入直连");
        Need(Index == 1, "本场行已发布后索引应为1");
        SpeechRouter.Submit(SpeechSource.GeneralPopup, "前邻居");
        SpeechRouter.Submit(SpeechSource.GeneralPopup, "制作人员");
        SpeechRouter.Submit(SpeechSource.GeneralPopup, "制作人员");
        SpeechRouter.Submit(SpeechSource.GeneralPopup, "后邻居");
        var queued = new[] { "前邻居", "制作人员", "制作人员", "后邻居" };
        Need(PassiveQueue().SequenceEqual(queued), "正在朗读时其余旁听应保持原顺序");
        EndCreditsAnnouncer.SetEnabled(false);
        Need(PassiveQueue().SequenceEqual(queued), "本场行已取走时Stop不得按同文删除任何旁听消息");
        EndCreditsAnnouncer.Stop(); EndCreditsAnnouncer.Stop();
        Need(PassiveQueue().SequenceEqual(queued), "重复停止不得再删旁听消息");
        gate.Set(); WaitPassiveIdle();
        Expect("正在直连朗读的本场行不被撤回，待播前后邻居保留；停止后只完成正在念的旧行与旁听，旧行不补读。");
        NeedDeliveries("片尾报幕开始", "制作人员", "前邻居", "制作人员", "制作人员", "后邻居");
        NeedDirectMarked("制作人员", "前邻居", "制作人员", "制作人员", "后邻居");
        NeedTolkReceives("片尾报幕开始");
        NeedRouteDetails(("EndCredits", "制作人员"));
    }

    static void Case225()
    {
        UseDirect();
        SetDirectHandler(_ => new DirectReply { Result = NvdaDirect.SpeakResult.Marked });
        AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var page = new ProbeCreditsPage(StandardData());
        Input("215补充：切到无直连备用逐行时不产生可撤回项；随后另一个来源排队同文，Stop后该旁听必须保留。");
        OpenCredits(page, enable: false);
        FireTick();
        Sim.DirectOn = false;
        SetNextDue(Environment.TickCount - 1);
        FireTick();
        NeedTolkReceives("片尾报幕开始", "制作人员");
        NeedTolkInterrupts(true, false);
        Sim.DirectOn = true;
        PassiveSpeech.SetBannerHold(true);
        SpeechRouter.Submit(SpeechSource.GeneralPopup, "制作人员");
        Need(PassiveQueue().SequenceEqual(new[] { "制作人员" }), "备用行后另一个来源的同文应已在队列");
        EndCreditsAnnouncer.SetEnabled(false);
        Need(PassiveQueue().SequenceEqual(new[] { "制作人员" }), "备用逐行没有入队凭据，Stop不得按旧文本删掉同文旁听");
        EndCreditsAnnouncer.Stop(); EndCreditsAnnouncer.Stop();
        Need(PassiveQueue().SequenceEqual(new[] { "制作人员" }), "备用逐行停止两次也不得删旁听消息");
        Expect("无直连备用逐行只走Tolk，不持有可撤回凭据；随后排队的同文旁听在Stop后完整保留。");
        NeedDeliveries("片尾报幕开始", "制作人员");
        NeedRouteDetails();
        NeedModuleEvents();
    }

    static void Case226()
    {
        UseDirect();
        SetDirectHandler(_ => new DirectReply { Result = NvdaDirect.SpeakResult.Marked });
        AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var page = new ProbeCreditsPage(StandardData());
        Input("215补充：设置静音时本场直连行在入队前被挡下；之后排入另一来源同文，Stop不得拿本场旧文本去删它。");
        OpenCredits(page, enable: false);
        FireTick();
        A11yTolk.Suppressed = true;
        FireTick();
        Need(PassiveQueue().Count == 0, "入队前静音的本场行不应进入被动队列");
        Need(EndCreditsTickets.Count == 1, "即使被静音挡下，本场仍发布了本行凭据");
        Need(Of("tolk-suppressed").Any(e => e.Text == "制作人员"), "静音挡下应留原有抑制记录");
        A11yTolk.Suppressed = false;
        PassiveSpeech.SetBannerHold(true);
        SpeechRouter.Submit(SpeechSource.GeneralPopup, "制作人员");
        Need(PassiveQueue().SequenceEqual(new[] { "制作人员" }), "静音解除后旁听同文应正常排队");
        EndCreditsAnnouncer.SetEnabled(false);
        Need(PassiveQueue().SequenceEqual(new[] { "制作人员" }), "本场行从未入队，Stop不得误删旁听同文");
        EndCreditsAnnouncer.Stop(); EndCreditsAnnouncer.Stop();
        Need(PassiveQueue().SequenceEqual(new[] { "制作人员" }), "重复停止不得删除未入队的本场行之外的旁听");
        Expect("入队前静音的本场行没有队列项；Stop只按本场凭据查队列，找不到时不删除另一来源同文。");
        NeedDeliveries("片尾报幕开始");
        NeedTolkReceives("片尾报幕开始");
        NeedRouteDetails(("EndCredits", "制作人员"));
        NeedModuleEvents("制作人员");
    }

    static void Case227()
    {
        UseDirect();
        SetDirectHandler(_ => new DirectReply { Result = NvdaDirect.SpeakResult.Marked });
        AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var data = CatalogData(
            ("LTextMiddle", "- 制作人员 -"),
            ("TxtName", "张三"), ("TxtPosition", "制作"),
            ("TxtName", "张三"), ("TxtPosition", "制作"));
        var page = new ProbeCreditsPage(data);
        Input("215补充：同一场连续两行同文必须各有凭据；先撤再出队、先出队再撤、跨场同文旧凭据均不得多删或误删。");
        OpenCredits(page, enable: false);
        FireTick();
        FireTick(); WaitPassiveIdle();
        FireTick(); WaitPassiveIdle();
        Need(EndCreditsTickets.Count == 2, "同场前两行应各发布一份凭据");
        PassiveSpeech.SetBannerHold(true);
        FireTick();
        Need(PassiveQueue().SequenceEqual(new[] { "制作，张三" }), "第三行同文应停留在队列中");
        Need(EndCreditsTickets.Count == 3, "第三行应再发布一份凭据");
        Need(!ReferenceEquals(EndCreditsTickets[1], EndCreditsTickets[2]),
            "同一场连续两行必须各有独立凭据");
        var ticket1 = EndCreditsTickets[0];
        var ticket3 = EndCreditsTickets[2];
        Need(TryRemoveTicket(ticket3), "先撤回再出队应命中本行凭据");
        Need(PassiveQueue().Count == 0, "先撤回后队列中应删除该行");
        PassiveSpeech.SetBannerHold(false);
        EndCreditsAnnouncer.SetEnabled(false);

        EndCreditsAnnouncer.SetEnabled(true);
        var page2 = new ProbeCreditsPage(data);
        OpenCredits(page2, enable: false);
        FireTick();
        PassiveSpeech.SetBannerHold(true);
        FireTick();
        Need(EndCreditsTickets.Count == 4, "下一场首行应发布新凭据");
        var ticket4 = EndCreditsTickets[3];
        Need(!ReferenceEquals(ticket1, ticket4), "上一场旧凭据不得复用到下一场");
        Need(PassiveQueue().SequenceEqual(new[] { "制作人员" }), "新场首行应仍在队列");
        Need(!TryRemoveTicket(ticket1), "上一场相同文案的旧凭据不得删除新场行");
        Need(PassiveQueue().SequenceEqual(new[] { "制作人员" }), "旧凭据撤回失败后新场行必须保留");
        PassiveSpeech.SetBannerHold(false);
        WaitPassiveIdle();
        Need(!TryRemoveTicket(ticket4), "先出队再撤回不得再删其他项");
        Expect("同场连续同文与跨场同文都使用独立凭据；先撤再出队命中本行，先出队再撤安全落空；旧凭据不能删新场行。");
        NeedDeliveries("片尾报幕开始", "制作人员", "制作，张三", "片尾报幕开始", "制作人员");
        NeedDirectMarked("制作人员", "制作，张三", "制作人员");
        NeedTolkReceives("片尾报幕开始", "片尾报幕开始");
        NeedRouteDetails(
            ("EndCredits", "制作人员"), ("EndCredits", "制作，张三"),
            ("EndCredits", "制作，张三"), ("EndCredits", "制作人员"));
        NeedModuleEvents("制作人员", "制作，张三", "制作，张三", "制作人员");
    }

    static void Case228()
    {
        UseDirect();
        SetDirectHandler(_ => new DirectReply { Result = NvdaDirect.SpeakResult.Marked });
        AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var page = new ProbeCreditsPage(StandardData());
        Input("215补充：片尾开场后尚未发第一行就Stop；队列中的同文旁听必须继续保留并正常送达。");
        OpenCredits(page, enable: false);
        FireTick();
        Need(Started && Index == 0, "应已开场但尚未逐行");
        PassiveSpeech.SetBannerHold(true);
        SpeechRouter.Submit(SpeechSource.GeneralPopup, "制作人员");
        Need(PassiveQueue().SequenceEqual(new[] { "制作人员" }), "待播同文旁听应已排队");
        EndCreditsAnnouncer.SetEnabled(false);
        Need(PassiveQueue().SequenceEqual(new[] { "制作人员" }), "尚未发第一行时Stop不得删除同文旁听");
        EndCreditsAnnouncer.Stop();
        Need(PassiveQueue().SequenceEqual(new[] { "制作人员" }), "重复停止不得再删");
        PassiveSpeech.SetBannerHold(false);
        WaitPassiveIdle();
        Expect("开场后未逐行时没有本行凭据；Stop不按文本删除队列，旁听同文正常送达。");
        NeedDeliveries("片尾报幕开始", "制作人员");
        NeedDirectMarked("制作人员");
        NeedTolkReceives("片尾报幕开始");
        NeedRouteDetails();
        NeedModuleEvents();
    }

    static void Case229()
    {
        UseDirect();
        SetDirectHandler(t => t == "制作人员"
            ? new DirectReply { Result = NvdaDirect.SpeakResult.Failed, ErrorCode = 1717 }
            : new DirectReply { Result = NvdaDirect.SpeakResult.Marked });
        AttachEndCreditsObservers(); WireAll();
        EndCreditsAnnouncer.Apply(); EndCreditsAnnouncer.SetEnabled(true);
        var page = new ProbeCreditsPage(StandardData());
        Input("215补充：本场行排在队首并在直连1717时临时降级；后面同文旁听经Tolk照常补播，Stop不得再按文本误删。");
        OpenCredits(page, enable: false);
        FireTick();
        PassiveSpeech.SetBannerHold(true);
        FireTick();
        Need(PassiveQueue().SequenceEqual(new[] { "制作人员" }), "本场行应先进入队列");
        SpeechRouter.Submit(SpeechSource.GeneralPopup, "制作人员");
        Need(PassiveQueue().SequenceEqual(new[] { "制作人员", "制作人员" }), "后方应再排同文旁听");
        PassiveSpeech.SetBannerHold(false);
        WaitFor(() => Of("tolk-receive").Count >= 3, 3500, "直连1717降级后本场与旁听均经Tolk");
        WaitPassiveIdle();
        Need(PassiveQueue().Count == 0, "降级补念后队列应已清空");
        EndCreditsAnnouncer.SetEnabled(false);
        EndCreditsAnnouncer.Stop(); EndCreditsAnnouncer.Stop();
        Need(PassiveQueue().Count == 0, "降级后Stop不能凭空再删或报错");
        Expect("直连1717时当前本场行与后方同文旁听均经Tolk送达一次；Stop按凭据查不到已清空项时安全落空。");
        NeedDeliveries("片尾报幕开始", "制作人员", "制作人员");
        NeedTolkReceives("片尾报幕开始", "制作人员", "制作人员");
        NeedDirectMarked();
        NeedRouteDetails(("EndCredits", "制作人员"));
        NeedModuleEvents("制作人员");
    }

    static void OpenForReaderSwitch()
    {
        UseDirect();
        AttachEndCreditsObservers();
        WireAll();
        EndCreditsAnnouncer.Apply();
        OpenCredits(new ProbeCreditsPage(StandardData()));
        FireTick();
        NeedTolkReceives("片尾报幕开始");
    }

    static void QueueFirstLine()
    {
        FireTick();
        Need(Index == 1 && EndCreditsTickets.Count == 1 && PassiveQueue().SequenceEqual(new[] { "制作人员" }),
            "第一行应经真实 Tick 发布一次并留在队列中");
        Need(ReferenceEquals(PassiveQueueTickets().Single(), EndCreditsTickets[0]), "第一行凭据不符");
    }

    static void Case230() => CloseAfterReaderSwitch(withBanner: false);
    static void Case231() => CloseAfterReaderSwitch(withBanner: true);

    static void CloseAfterReaderSwitch(bool withBanner)
    {
        Input(withBanner ? "横幅占用主动和被动通道，排队后切换读屏再关闭片尾。" : "暂停被动取队，排队后切换读屏再关闭片尾。");
        Expect("关闭只撤片尾自己的待播行，另一来源同文和末尾标记各送达一次，下一行不抢先提交。");
        OpenForReaderSwitch();
        var gate = Sim.NewGate();
        SetDirectHandler(text =>
        {
            if (text == "已击败Boss" && !gate.Wait(5000)) throw new TimeoutException("未释放横幅回执");
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
        });
        int sent;
        List<string> remaining;
        List<object?> tickets;
        try
        {
            if (withBanner)
            {
                BannerHold.SpeakBanner("已击败Boss");
                WaitFor(() => Of("direct-enter").Any(e => e.Text == "已击败Boss"), 2000, "横幅开口");
            }
            else PassiveSpeech.SetBannerHold(true);

            QueueFirstLine();
            SpeechRouter.Submit(SpeechSource.GeneralPopup, "制作人员");
            SpeechRouter.Submit(SpeechSource.GeneralPopup, "旁听末尾");
            // 只变更读屏识别，已运行的直连工作线程和它的队列仍在。
            Sim.NvdaAvailable = false;
            SetNextDue(Environment.TickCount - 1);
            FireTick();
            sent = Index;
            Snapshot($"关闭前 队列={string.Join("/", PassiveQueue())}，片尾已发={sent}");
            EndCreditsAnnouncer.SetEnabled(false);
            remaining = PassiveQueue();
            tickets = PassiveQueueTickets();
            Snapshot($"关闭后 队列={string.Join("/", remaining)}，片尾凭据={tickets.Count(t => t != null)}");
        }
        finally
        {
            gate.Set();
            if (!withBanner) PassiveSpeech.SetBannerHold(false);
        }

        if (withBanner)
        {
            WaitFor(() => Of("tolk-hold-end").Count == 1, 2500, "横幅正常放行");
            if (Of("tolk-held").Count != 0)
                WaitFor(() => Of("game-executed").Any(e => e.Detail == "EndHold"), 2500, "横幅暂存补播执行");
        }
        WaitPassiveIdle();
        Need(tickets.All(t => t == null), "停止后仍有片尾待播行");
        Need(remaining.SequenceEqual(new[] { "制作人员", "旁听末尾" }), "关闭时应保留其他来源的同文与末尾标记");
        Need(sent == 1 && Of("tolk-held").Count == 0, "第一行未出队时就递交了下一行");
        if (withBanner) NeedDirectMarked("已击败Boss", "制作人员", "旁听末尾");
        else NeedDirectMarked("制作人员", "旁听末尾");
        NeedTolkReceives("片尾报幕开始");
        NeedRouteDetails(("EndCredits", "制作人员"));
    }

    static void Case232()
    {
        Input("第一行排队后切换备用，不关片尾，连续两拍后放行。");
        Expect("等待时播放进度不变，放行后按原顺序续播，不重读也不漏读。");
        OpenForReaderSwitch();
        PassiveSpeech.SetBannerHold(true);
        QueueFirstLine();
        Sim.NvdaAvailable = false;
        int due = SetNextDue(Environment.TickCount - 1);
        FireTick(); FireTick();
        Need(Index == 1 && PassiveQueue().Count == 1, "第一行排队时已跳到下一行");
        Need(SpeechChars == StandardLines[0].Length && LastSent == StandardLines[0] && GetNextDue() == due
            && ReferenceEquals(Field<object>("_lastTicket"), EndCreditsTickets[0]), "等待时不得改变上一行凭据、文字、字数或节拍");
        PassiveSpeech.SetBannerHold(false);
        WaitPassiveIdle();
        FireTick(); FireTick();
        Need(Index == 2, "放行后只应进入第二行");
        SetNextDue(Environment.TickCount - 1);
        FireTick();
        NeedDeliveries(OpeningPlusStandard);
        NeedTolkInterrupts(true, false, false);
        NeedDirectMarked("制作人员");
    }

    static void Case233()
    {
        Input("片尾首行已念完，只有其他来源排队时切换备用。");
        Expect("其他来源的待播消息不阻塞备用逐行，关闭片尾后仍能放行。");
        OpenForReaderSwitch();
        FireTick(); WaitPassiveIdle();
        PassiveSpeech.SetBannerHold(true);
        SpeechRouter.Submit(SpeechSource.GeneralPopup, "旁听末尾");
        Sim.NvdaAvailable = false;
        SetNextDue(Environment.TickCount - 1);
        FireTick();
        Need(Index == 2, "其他来源阻塞了备用逐行");
        EndCreditsAnnouncer.SetEnabled(false);
        PassiveSpeech.SetBannerHold(false);
        WaitPassiveIdle();
        NeedDeliveries("片尾报幕开始", "制作人员", "制作，张三", "旁听末尾");
        NeedDirectMarked("制作人员", "旁听末尾");
        NeedTolkInterrupts(true, false);
    }
}
