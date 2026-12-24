using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static string ExpectedSimple(string fps = "60", string stamp = "")
    {
        var head = "性能测试结果";
        if (stamp.Length > 0) head += "，" + stamp;
        return head + "，平均帧率 " + fps + " 帧/秒。";
    }

    static void FillSimple(BenchModel model, string fps = "60", string stamp = "")
    {
        SetText(model, "TxtTitle_AFR", "平均帧率");
        SetText(model, "Txt_FPSAbs", fps);
        SetText(model, "TxtUnit_5", "帧/秒");
        if (stamp.Length > 0) SetText(model, "Txt_timeStamp", stamp);
    }

    static void FillPlaceholder(BenchModel model, string stamp = "2024/08/20 08:20")
    {
        SetText(model, "TxtTitle_AFR", "Text Block");
        SetText(model, "Txt_FPSAbs", "24");
        SetText(model, "Txt_timeStamp", stamp);
        SetText(model, "TxtUnit_5", "帧/秒");
    }

    static BenchModel Prepare(bool direct = false)
    {
        var model = NewBenchPage();
        AttachToPage(model);
        if (direct) UseDirect(); else UseTolk();
        return model;
    }

    static int LogCount(string marker)
        => Of("log").Count(e => e.Detail.Contains(marker, StringComparison.Ordinal));

    static void NeedTexts(string kind, params string[] expected)
    {
        var actual = TextsOf(kind);
        Need(actual.SequenceEqual(expected),
             $"{kind} 文本或次数不符：预期 [{string.Join(" | ", expected)}]，实际 [{string.Join(" | ", actual)}]");
    }

    static void NeedOneTolkResult(string expected)
    {
        Need(Of("bench-event").Count == 1, $"OnAnnounce 应只发布一次，实际 {Of("bench-event").Count} 次");
        Need(Of("bench-route").Count == 1, $"模块处理函数应只经过一次，实际 {Of("bench-route").Count} 次");
        NeedTexts("bench-event", expected);
        NeedTexts("bench-route", expected);
        NeedTexts("tolk-receive", expected);
        Need(Of("tolk-receive").All(e => e.Interrupt), "Tolk 整段应允许打断");
        Need(Of("direct-enter").Count == 0, "Tolk 场景不得进入直连");
    }

    static void NeedOneDirectResult(string expected)
    {
        Need(Of("bench-event").Count == 1, $"OnAnnounce 应只发布一次，实际 {Of("bench-event").Count} 次");
        Need(Of("bench-route").Count == 1, $"模块处理函数应只经过一次，实际 {Of("bench-route").Count} 次");
        NeedTexts("bench-event", expected);
        NeedTexts("bench-route", expected);
        NeedTexts("direct-enter", expected);
        Need(Of("direct-result").Count == 1 && Of("direct-result")[0].Result == "Marked",
             "直连应完成一次并返回 Marked");
        Need(Of("tolk-receive").Count == 0, "直连正常时不得重复走 Tolk");
    }

    // ── 第 1 组：占位、晚填和超时 ─────────────────────────────────────────

    static void Case1()
    {
        Input("场景1：先激活设计占位页（标题 Text Block、平均 24、设计时间戳），控制 _startTick/_lastTryTick 模拟 500/300/1000ms；不设置 _read");
        Need(ConstValue("SettleMs") == 500, "正式 SettleMs 不是 500");
        Need(ConstValue("RetryMs") == 300, "正式 RetryMs 不是 300");
        Need(ConstValue("GiveUpMs") == 20000, "正式 GiveUpMs 不是 20000");

        var m = Prepare();
        FillPlaceholder(m);
        ActivateBench();
        PollAt(600, 100);
        Need(Of("bench-event").Count == 0, "300ms 节流内不应探测");
        PollAt(600, 400);
        Need(Of("bench-event").Count == 0, "占位值不得提交");

        FillSimple(m, "60", "2026/12/21 13:00");
        PollAt(600, 100);
        Need(Of("bench-event").Count == 0, "填入真数据后，300ms 内不得提前补读");
        PollAt(600, 301);
        NeedOneTolkResult(ExpectedSimple("60", "2026/12/21 13:00"));
        ActivateBench();
        PollAt(600, 5000);
        Need(Of("bench-event").Count == 1, "重复激活和 Poll 不得重播");

        CloseBench();
        var m2 = NewBenchPage();
        _page = m2;
        FillPlaceholder(m2);
        Input("场景1第二页：占位页激活后模拟超过 20 秒，仍反复 Poll；随后填入真数据");
        ActivateBench();
        int before = Of("bench-event").Count;
        PollAt(ConstValue("GiveUpMs") + 500, 1100);
        PollAt(ConstValue("GiveUpMs") + 1000, 1100);
        PollAt(ConstValue("GiveUpMs") + 1500, 1100);
        Need(Of("bench-event").Count == before, "超过 20 秒仍是占位值时不得提交");
        Need(LogCount("20 秒仍是占位") == 1, "20 秒警告每次监听应最多一次");

        FillSimple(m2, "60", "2026/12/21 13:00");
        PollAt(22000, 500);
        Need(Of("bench-event").Count == before, "满 20 秒后应降到 1000ms 间隔，500ms 内不得探测");
        PollAt(22000, 1001);
        Need(Of("bench-event").Count == 2, "两页有效结果应各在 OnAnnounce 发布一次");
        Need(Of("bench-route").Count == 2, "两页有效结果应各经过一次模块接线");
        Need(Of("tolk-receive").Count == 2, "两页有效结果应各送达 Tolk 一次");
        NeedTexts("tolk-receive",
                  ExpectedSimple("60", "2026/12/21 13:00"),
                  ExpectedSimple("60", "2026/12/21 13:00"));
        ActivateBench();
        PollAt(22000, 5000);
        Need(Of("bench-event").Count == 2, "有效页读过后重复激活/Poll 不得重播");
    }

    static void Case2()
    {
        Input("场景2：标题 TxtTitle_AFR 为空，平均值 60；先 Poll 不得读，再填真实标题");
        var m = Prepare();
        SetText(m, "TxtTitle_AFR", "");
        SetText(m, "Txt_FPSAbs", "60");
        SetText(m, "TxtUnit_5", "帧/秒");
        SetText(m, "Txt_timeStamp", "2026/12/21 13:01");
        ActivateBench();
        PollAt(600, 5000);
        Need(Of("bench-event").Count == 0, "空标题不得提交");
        SetText(m, "TxtTitle_AFR", "平均帧率");
        PollAt(600, 5000);
        NeedOneTolkResult(ExpectedSimple("60", "2026/12/21 13:01"));
    }

    static void Case3()
    {
        Input("场景3：平均帧率 Txt_FPSAbs 为空，标题真实；先 Poll 不得读，再填 60");
        var m = Prepare();
        SetText(m, "TxtTitle_AFR", "平均帧率");
        SetText(m, "Txt_FPSAbs", "");
        SetText(m, "TxtUnit_5", "帧/秒");
        SetText(m, "Txt_timeStamp", "2026/12/21 13:02");
        ActivateBench();
        PollAt(600, 5000);
        Need(Of("bench-event").Count == 0, "空平均帧率不得提交");
        SetText(m, "Txt_FPSAbs", "60");
        PollAt(600, 5000);
        NeedOneTolkResult(ExpectedSimple("60", "2026/12/21 13:02"));
    }

    static void Case4()
    {
        Input("场景4：真实标题配真实 24 帧，不能用 24 或占位时间戳误拦；验证进页 500ms 等待");
        var m = Prepare();
        FillSimple(m, "24", "2024/08/20 08:20");
        ActivateBench();
        BenchMarkPage.Poll();
        Need(Of("bench-event").Count == 0, "进页后立即 Poll 不得读");
        PollAt(450, 5000);
        Need(Of("bench-event").Count == 0, "进页满 500ms 前不得探测");
        PollAt(600, 5000);
        NeedOneTolkResult(ExpectedSimple("24", "2024/08/20 08:20"));
        ActivateBench();
        PollAt(600, 5000);
        PollAt(1000, 5000);
        Need(Of("bench-event").Count == 1, "重复激活或反复 Poll 不得重播 24 帧结果");
    }

    // ── 第 2 组：整段文字 ─────────────────────────────────────────────────

    static void Case5()
    {
        Input("场景5：最小样例，仅标题=平均帧率、值=60、单位=帧/秒，其余字段留空");
        var m = Prepare();
        FillSimple(m);
        ActivateBench();
        PollAt(600, 5000);
        NeedOneTolkResult("性能测试结果，平均帧率 60 帧/秒。");
    }

    static void Case6()
    {
        Input("场景6：完整样例；画质行 0/15 与系统行 0/6 有效，中间有空行和 Text Block 占位行；CPU/GPU 标题为 Text Block");
        var m = Prepare();
        SetText(m, "TxtTitle_Results", "性能测试结果");
        SetText(m, "Txt_timeStamp", "2026/12/21 13:10");
        SetText(m, "TxtTitle_AFR", "平均帧率");
        SetText(m, "Txt_FPSAbs", "60");
        SetText(m, "TxtUnit_5", "帧/秒");
        SetText(m, "TxtTitle_MaxFR", "最高帧率");
        SetText(m, "Txt_FPSMax", "75");
        SetText(m, "TxtUnit", "帧/秒");
        SetText(m, "TxtTitle_MinFR", "最低帧率");
        SetText(m, "Txt_FPSMin", "45");
        SetText(m, "TxtUnit_1", "帧/秒");
        SetText(m, "TxtTitle_95", "95% 帧率高于");
        SetText(m, "Txt_FPS95", "58");
        SetText(m, "TxtUnit_2", "帧/秒");
        SetText(m, "TxtTitle_ACL", "Text Block");
        SetText(m, "Txt_CPUAbs", "35");
        SetText(m, "TxtUnit_3", "%");
        SetText(m, "TxtTitle_AGL", "Text Block");
        SetText(m, "Txt_GPUAbs", "80");
        SetText(m, "TxtUnit_4", "%");
        SetText(m, "TxtTitle_VRAM", "显存占用");
        SetText(m, "Txt_VideoMem", "6.5");
        SetText(m, "TxtUnit_6", "GB");
        SetText(m, "Txt_GPULowTips", "显卡占用偏低，可提高画质");

        SetInfoRow(m, "BI_BenchMarkGraphicInfo_", 0, "画质档位", "高");
        SetInfoRow(m, "BI_BenchMarkGraphicInfo_", 1, "Text Block", "超高");
        SetInfoRow(m, "BI_BenchMarkGraphicInfo_", 2, "", "");
        SetInfoRow(m, "BI_BenchMarkGraphicInfo_", 15, "帧生成", "关闭");
        SetInfoRow(m, "BI_BenchMarkSystemInfo_", 0, "处理器", "测试 CPU");
        SetInfoRow(m, "BI_BenchMarkSystemInfo_", 1, "Text Block", "忽略");
        SetInfoRow(m, "BI_BenchMarkSystemInfo_", 2, "", "");
        SetInfoRow(m, "BI_BenchMarkSystemInfo_", 6, "系统版本", "Windows 11");

        const string expected =
            "性能测试结果，2026/12/21 13:10，平均帧率 60 帧/秒，最高帧率 75 帧/秒，最低帧率 45 帧/秒，"
            + "95% 帧率高于 58 帧/秒，CPU 占用 35 %，GPU 占用 80 %，显存占用 6.5 GB，显卡占用偏低，可提高画质。"
            + "画质信息。画质档位 高，帧生成 关闭。系统信息。处理器 测试 CPU，系统版本 Windows 11。";

        ActivateBench();
        PollAt(600, 5000);
        NeedOneTolkResult(expected);
    }

    // ── 第 3 组：生命周期 ─────────────────────────────────────────────────

    static void Case7()
    {
        Input("场景7：占位页未填好就关页；之后写成有效内容但已不在栈顶；随后进入新的有效页");
        var m = Prepare();
        FillPlaceholder(m);
        ActivateBench();
        PollAt(600, 5000);
        Need(Of("bench-event").Count == 0, "占位页未填好不得提交");
        CloseBench();
        FillSimple(m, "61");
        BenchMarkPage.Poll();
        Need(Of("bench-event").Count == 0, "旧页已关闭，之后不得迟报");

        var m2 = NewBenchPage();
        _page = m2;
        FillSimple(m2, "61");
        ActivateBench();
        PollAt(600, 5000);
        NeedOneTolkResult(ExpectedSimple("61"));
    }

    static void Case8()
    {
        Input("场景8：占位页未填好就切到别的页面，栈顶同步换页；旧页随后写成有效内容。另放一个 PageID=74、类名不含 BenchMark 的页面");
        var m = Prepare();
        FillPlaceholder(m);
        ActivateBench();
        PollAt(600, 5000);
        Need(Of("bench-event").Count == 0, "占位页未填好不得提交");
        GSG.UIMgr!.Show(new UIOtherPage((int)EnPageID.Settings));
        BenchMarkPage.NotifyPageActivated((EnPageID)1);
        FillSimple(m, "62", "2026/12/21 13:08");
        PollAt(600, 5000);
        Need(Of("bench-event").Count == 0, "切到别的页面后不得迟报旧性能测试结果");
        // 错页也有可读的结果，避免因根控件为空而误判页面识别正确。
        GSG.UIMgr!.Show(new UIOtherPage((int)EnPageID.BenchMark) { RootUserWidget = m.Root });
        BenchMarkPage.NotifyPageActivated(EnPageID.BenchMark);
        PollAt(600, 5000);
        PollAt(1200, 600);
        Need(Of("bench-event").Count == 0, "只有 PageID=74 但类名不含 BenchMark 时不得读取");
        GSG.UIMgr.Show(m.Page);
        ActivateBench();
        PollAt(600, 5000);
        NeedOneTolkResult(ExpectedSimple("62", "2026/12/21 13:08"));
    }

    static void Case9()
    {
        Input("场景9：有效页读过后重复 Poll；明确关页再进入同页，同值结果应可再读一次");
        var m = Prepare();
        FillSimple(m);
        ActivateBench();
        PollAt(600, 5000);
        NeedOneTolkResult(ExpectedSimple());
        PollAt(800, 5000);
        Need(Of("bench-event").Count == 1, "读过后同页重复 Poll 不得重读");

        CloseBench();
        GSG.UIMgr!.Show(m.Page);
        ActivateBench();
        PollAt(600, 5000);
        Need(Of("bench-event").Count == 2, "明确关页重入后同值结果应可再读一次");
        Need(Of("bench-route").Count == 2, "重入应再经过一次模块接线");
        NeedTexts("tolk-receive", ExpectedSimple(), ExpectedSimple());
    }

    static void Case10()
    {
        Input("场景10：没有激活通知，有效性能测试页已在栈顶，靠 Poll 启动并在下一拍补读");
        var m = Prepare();
        FillSimple(m);
        PollAt(600, 5000);
        Need(Of("bench-event").Count == 0, "首次 Poll 只负责启动监听，尚未满 500ms 不读");
        PollAt(600, 5000);
        NeedOneTolkResult(ExpectedSimple());
    }

    static void Case11()
    {
        Input("场景11：有效页激活后根控件先缺失、再无效，恢复后正常读");
        var m = Prepare();
        FillSimple(m);
        ActivateBench();
        m.Page.RootUserWidget = null;
        PollAt(600, 5000);
        Need(Of("bench-event").Count == 0, "根控件缺失不得提交");
        m.Page.RootUserWidget = m.Root;
        m.Root.Invalid = true;
        PollAt(600, 5000);
        Need(Of("bench-event").Count == 0, "根控件失效不得提交");
        m.Root.Invalid = false;
        PollAt(600, 5000);
        NeedOneTolkResult(ExpectedSimple());
    }

    static void Case12()
    {
        Input("场景12：直连通道先被一条无关消息占用，结果在被动队列等待；普通关页后释放前一条，结果仍应送达");
        var m = Prepare(true);
        FillSimple(m);
        var gate = Sim.NewGate();
        const string blocker = "前置占用";
        Sim.DirectHandler = text =>
        {
            if (text == blocker) gate.Wait();
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
        };
        PassiveSpeech.Announce(blocker);
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == blocker), 3000, "前置消息进入直连");
        ActivateBench();
        PollAt(600, 5000);
        WaitQueueContains(ExpectedSimple());
        RecordQueue("关页前");
        CloseBench();
        RecordQueue("关页后");
        gate.Set();
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == ExpectedSimple()), 3000, "普通关页后结果仍送达直连");
        PumpFor(100);
        Need(Of("bench-event").Count == 1, "结果应只发布一次");
        NeedTexts("direct-enter", blocker, ExpectedSimple());
        Need(Of("tolk-receive").Count == 0, "直连正常时不得走 Tolk");
    }

    // ── 第 4 组：读屏兼容 ─────────────────────────────────────────────────

    static void Case13()
    {
        Input("场景13：NVDA 直连可用，有效页结果提交后只直连一次");
        var m = Prepare(true);
        FillSimple(m);
        ActivateBench();
        PollAt(600, 5000);
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == ExpectedSimple()), 3000, "结果进入直连");
        PumpFor(100);
        NeedOneDirectResult(ExpectedSimple());
    }

    static void Case14()
    {
        Input("场景14：NVDA 直连不可用，有效页结果只交给 Tolk 一次");
        var m = Prepare();
        FillSimple(m);
        ActivateBench();
        PollAt(600, 5000);
        NeedOneTolkResult(ExpectedSimple());
    }

    static void Case15()
    {
        Input("场景15：直连通道被前置消息占用时排队结果和两条无关消息；结果开口返回 1717");
        var m = Prepare(true);
        FillSimple(m);
        var expected = ExpectedSimple();
        var gate = Sim.NewGate();
        const string blocker = "前置占用";
        Sim.DirectHandler = text =>
        {
            if (text == blocker)
            {
                gate.Wait();
                return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
            }
            if (text.StartsWith("性能测试结果", StringComparison.Ordinal))
                return new DirectReply
                {
                    Result = NvdaDirect.SpeakResult.Failed,
                    ErrorCode = 1717,
                    Attempts = 1,
                };
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
        };

        PassiveSpeech.Announce(blocker);
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == blocker), 3000, "前置消息进入直连");
        ActivateBench();
        PollAt(600, 5000);
        WaitQueueContains(expected);
        PassiveSpeech.Announce("后续被动一");
        PassiveSpeech.Announce("后续被动二");
        WaitOrFail(() =>
        {
            var q = PassiveQueue();
            return q.Contains(expected) && q.Contains("后续被动一") && q.Contains("后续被动二");
        }, 3000, "结果和后续被动消息均已排队");
        RecordQueue("1717 回退前");
        gate.Set();
        WaitOrFail(() => Of("tolk-receive").Count == 2 && Of("direct-result").Count == 2,
                   3000, "1717 当前句与剩余队列分别回退 Tolk");
        PumpFor(100);
        Need(Of("bench-event").Count == 1, "结果应只发布一次");
        Need(Of("bench-route").Count == 1, "模块处理函数应只经过一次");
        NeedTexts("direct-enter", blocker, expected);
        NeedTexts("tolk-receive", expected, "后续被动一。后续被动二");
        Need(Of("tolk-receive").All(e => e.Interrupt), "回退 Tolk 的两段均应允许打断");
        Need(Of("tolk-receive").All(e => !e.Suppressed && !e.Held), "回退消息不得被静音或横幅拦住");
    }

    static void Case16()
    {
        Input("场景16：结果已在直连念，模拟玩家主动打断；当前结果不补读，下一条仍正常");
        var m = Prepare(true);
        FillSimple(m);
        var expected = ExpectedSimple();
        var gate = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text.StartsWith("性能测试结果", StringComparison.Ordinal))
            {
                gate.Wait();
                return new DirectReply { Result = NvdaDirect.SpeakResult.NoMark };
            }
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
        };

        ActivateBench();
        PollAt(600, 5000);
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == expected), 3000, "结果进入直连");
        FocusLikeSettingsMenu("模拟菜单焦点");
        Need(Of("direct-result").Count == 0, "被打断的结果尚未结束");
        gate.Set();
        WaitOrFail(() => Of("direct-result").Count == 1, 3000, "被主动打断的结果结束");
        PumpFor(150);
        NeedTexts("tolk-receive", "模拟菜单焦点");
        Need(Of("bench-event").Count == 1, "结果事件应只发布一次");
        Need(Of("bench-route").Count == 1, "模块处理函数应只经过一次");

        PassiveSpeech.Announce("下一条被动");
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == "下一条被动"), 3000, "下一条被动正常进入直连");
        PumpFor(100);
        NeedTexts("direct-enter", expected, "下一条被动");
    }

    // ── 第 5 组：击败横幅 ─────────────────────────────────────────────────

    static void Case17()
    {
        Input("场景17：真实 BannerHold 占用直连通道；提交结果与一条无关被动消息；横幅未放行前都不得开口");
        var m = Prepare(true);
        FillSimple(m);
        var expected = ExpectedSimple();
        const string banner = "已击败测试首领";
        var gate = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == banner) gate.Wait();
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
        };

        BannerHold.SpeakBanner(banner);
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == banner), 3000, "横幅直连开始开口");
        ActivateBench();
        PollAt(600, 5000);
        WaitQueueContains(expected);
        PassiveSpeech.Announce("无关被动");
        WaitOrFail(() => PassiveQueue().Contains("无关被动"), 3000, "无关被动进入队列");
        RecordQueue("横幅占用时");
        PumpFor(150);
        Need(Of("direct-enter").Count == 1, "横幅未放行时结果和无关被动都不得进入直连");
        gate.Set();
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == "无关被动"), 3000, "横幅放行后队列开始出声");
        PumpFor(100);
        Need(Of("bench-event").Count == 1, "结果应只发布一次");
        Need(Of("bench-route").Count == 1, "模块处理函数应只经过一次");
        NeedTexts("direct-enter", banner, expected, "无关被动");
        Need(Of("tolk-receive").Count == 0, "直连横幅放行后不得重复走 Tolk");
    }

    static void Case18()
    {
        Input("场景18：真实 BannerHold 占用时排队结果和无关被动，随后按正式模块顺序卸载，再释放横幅回调");
        var m = Prepare(true);
        FillSimple(m);
        var expected = ExpectedSimple();
        const string banner = "已击败测试首领";
        var gate = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == banner) gate.Wait();
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
        };

        BannerHold.SpeakBanner(banner);
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == banner), 3000, "横幅直连开始开口");
        ActivateBench();
        PollAt(600, 5000);
        WaitQueueContains(expected);
        PassiveSpeech.Announce("无关被动");
        WaitOrFail(() => PassiveQueue().Contains("无关被动"), 3000, "无关被动进入队列");
        RecordQueue("卸载前");
        UnloadLikeCurrent();
        RecordQueue("卸载后");
        Need(PassiveQueue().Count == 0, "卸载后旧被动队列应已清空");
        gate.Set();
        PumpFor(200);
        Need(Of("bench-event").Count == 1, "卸载前结果事件应已发布");
        NeedTexts("direct-enter", banner);
        Need(!TextsOf("direct-enter").Contains(expected), "被旧结果不得被放行到直连");
        Need(!TextsOf("direct-enter").Contains("无关被动"), "旧无关被动不得被放行到直连");
        Need(Of("tolk-receive").Count == 0, "卸载后旧结果不得改走 Tolk");
    }

    // ── 第 6 组：设置静音 ─────────────────────────────────────────────────

    static void Case19()
    {
        Input("场景19：提交前已经静音；OnAnnounce 仍发布，但被动入口被静音拦住；随后解除并进入新一轮");
        var m = Prepare(true);
        FillSimple(m);
        var expected = ExpectedSimple();
        A11yTolk.Suppressed = true;
        ActivateBench();
        PollAt(600, 5000);
        Need(Of("bench-event").Count == 1, "即使静音，OnAnnounce 也应发布一次");
        NeedTexts("bench-event", expected);
        Need(Of("tolk-suppressed").Count == 1, "静音时被动入口应交给 Tolk 留痕并被拒绝");
        NeedTexts("tolk-suppressed", expected);
        Need(Of("tolk-suppressed")[0].Interrupt, "静音拦截调用应保持原打断参数");
        Need(Of("direct-enter").Count == 0, "静音时不得进入直连");
        Need(PassiveQueue().Count == 0, "静音时不应留在被动队列");

        A11yTolk.Suppressed = false;
        PollAt(600, 5000);
        Need(Of("bench-event").Count == 1, "同一页解除静音后不得补读");
        CloseBench();
        var m2 = NewBenchPage();
        _page = m2;
        FillSimple(m2, "61");
        ActivateBench();
        PollAt(600, 5000);
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == ExpectedSimple("61")), 3000, "新一轮有效结果进入直连");
        PumpFor(100);
        Need(Of("bench-event").Count == 2, "新一轮应产生新事件");
        NeedTexts("direct-enter", ExpectedSimple("61"));
    }

    static void Case20()
    {
        Input("场景20：结果已在直连队列等待；升级为静音后在真实 BannerHold 正常放行；开口前应被拦下");
        var m = Prepare(true);
        FillSimple(m);
        var expected = ExpectedSimple();
        const string banner = "已击败测试首领";
        var gate = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == banner) gate.Wait();
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
        };

        BannerHold.SpeakBanner(banner);
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == banner), 3000, "横幅直连开始开口");
        ActivateBench();
        PollAt(600, 5000);
        WaitQueueContains(expected);
        RecordQueue("结果等待放行");
        A11yTolk.Suppressed = true;
        gate.Set();
        WaitOrFail(() => LogCount("静音闸挡下") == 1 && PassiveQueue().Count == 0,
                   3000, "横幅正常放行后，结果在直连开口前被静音拦下");
        WaitOrFail(() => Of("tolk-hold-end").Count >= 1, 3000, "横幅走正常放行而不是卸载路径");
        Need(Of("bench-event").Count == 1, "结果事件应已发布");
        Need(!TextsOf("direct-enter").Contains(expected), "静音结果不得进入直连");
        Need(Of("tolk-suppressed").Count == 0, "已入直连队列后静音应由被动入口直接丢弃，不应改交 Tolk");
        Need(Of("tolk-receive").Count == 0, "静音期间放行不得让结果出声");

        A11yTolk.Suppressed = false;
        PollAt(600, 5000);
        Need(Of("bench-event").Count == 1, "同一页解除静音后不得补读");
        CloseBench();
        var m2 = NewBenchPage();
        _page = m2;
        FillSimple(m2, "62");
        ActivateBench();
        PollAt(600, 5000);
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == ExpectedSimple("62")), 3000, "新一轮有效结果进入直连");
        PumpFor(100);
        Need(Of("bench-event").Count == 2, "新一轮应产生新事件");
        NeedTexts("direct-enter", banner, ExpectedSimple("62"));
        Need(Of("tolk-receive").Count == 0, "新一轮直连正常时不得走 Tolk");
    }

    // ── 第 7 组：快速按键 ─────────────────────────────────────────────────

    static void Case21()
    {
        Input("场景21：无横幅；结果在直连念，连续模拟三个菜单焦点输出；主动循环参数取 SettingsMenu.Speak 的 interrupt=true、bypassSuppress=true");
        var m = Prepare(true);
        FillSimple(m);
        var expected = ExpectedSimple();
        var gate = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text.StartsWith("性能测试结果", StringComparison.Ordinal)) gate.Wait();
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
        };

        ActivateBench();
        PollAt(600, 5000);
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == expected), 3000, "结果在直连占用");
        var focus = new[] { "画质", "声音", "操作" };
        for (int i = 0; i < focus.Length; i++)
        {
            FocusLikeSettingsMenu(focus[i]);
            var tolk = Of("tolk-receive");
            Need(tolk.Count == i + 1, $"第 {i + 1} 个菜单焦点应立即进入主动通道");
            Need(tolk[i].Text == focus[i], "主动通道文本顺序不符");
            Need(tolk[i].Interrupt, "菜单焦点应保留 interrupt=true");
            Need(tolk[i].BypassSuppress, "菜单焦点应保留 bypassSuppress=true");
            Need(!tolk[i].BypassBannerHold, "菜单焦点不得额外绕过横幅");
            Need(Of("direct-result").Count == 0, "第三项到达时被动结果仍应受控阻塞在直连里");
        }
        Need(Of("bench-event").Count == 1, "结果事件应只发布一次");
        Need(Of("bench-route").Count == 1, "模块处理函数应只经过一次");
        gate.Set();
        WaitOrFail(() => Of("direct-result").Count == 1, 3000, "释放后被动结果只完成一次");
        PumpFor(100);
        NeedTexts("direct-enter", expected);
        Need(Of("tolk-held").Count == 0, "无横幅时不得把主动焦点压进 Tolk 的横幅暂存");
    }

    // ── 第 8 组：重复接线与卸载 ───────────────────────────────────────────

    static void Case22()
    {
        Input("场景22：同一块接线连续执行两遍；旁边保留一个观察订阅；退订模块处理函数后旧事件迟到");
        var m = NewBenchPage(show: false);
        AttachToPage(m, wire: false);
        WireLikeModMain(2);
        GSG.UIMgr!.Show(m.Page);
        UseTolk();
        FillSimple(m);
        int handlers = _mode == RunMode.Baseline ? 2 : 1;
        Need(SubscriptionCount() == handlers + 1,
             $"订阅数应为观察者 1 + 模块处理函数 {handlers}，实际 {SubscriptionCount()}");
        ActivateBench();
        PollAt(600, 5000);
        var expected = ExpectedSimple();
        Need(Of("bench-event").Count == 1, "一次有效页面只应发布一份结果");
        NeedTexts("bench-event", expected);
        Need(Of("bench-route").Count == handlers,
             $"模式 {_mode} 的模块处理函数应执行 {handlers} 次，实际 {Of("bench-route").Count} 次");
        NeedTexts("tolk-receive", Enumerable.Repeat(expected, handlers).ToArray());

        if (_mode == RunMode.Migrated)
        {
            UnwireModule();
            Need(SubscriptionCount() == 1, "退订模块处理函数时不得误删旁边观察订阅");
            CloseBench();
            var m2 = NewBenchPage();
            _page = m2;
            FillSimple(m2, "61");
            ActivateBench();
            PollAt(600, 5000);
            Need(SubscriptionCount() == 1, "迟到事件触发时观察订阅仍应在");
            Need(Of("bench-event").Count == 2, "退订后迟到事件仍会发布到观察订阅");
            NeedTexts("bench-event", expected, ExpectedSimple("61"));
            Need(Of("bench-route").Count == 1, "退订后模块处理函数不得再被调用");
            Need(Of("tolk-receive").Count == 1, "退订后旧内容不得继续播报");
        }
    }

    static void Case23()
    {
        Input("场景23：结果在被动队列等待时调用 PassiveSpeech.BeginStop，再释放前面的直连占用");
        var m = Prepare(true);
        FillSimple(m);
        var expected = ExpectedSimple();
        var gate = Sim.NewGate();
        const string blocker = "前置占用";
        Sim.DirectHandler = text =>
        {
            if (text == blocker) gate.Wait();
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked };
        };
        PassiveSpeech.Announce(blocker);
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == blocker), 3000, "前置消息进入直连");
        ActivateBench();
        PollAt(600, 5000);
        WaitQueueContains(expected);
        RecordQueue("BeginStop 前");
        PassiveSpeech.BeginStop();
        RecordQueue("BeginStop 后");
        Need(PassiveQueue().Count == 0, "BeginStop 应清空旧被动队列");
        gate.Set();
        PumpFor(150);
        Need(Of("bench-event").Count == 1, "BeginStop 前结果事件应已发布");
        NeedTexts("direct-enter", blocker);
        Need(!TextsOf("direct-enter").Contains(expected), "BeginStop 后旧结果不得进入直连");
        Need(Of("tolk-receive").Count == 0, "BeginStop 后旧结果不得改走 Tolk");
    }

    static void Case24()
    {
        Input("场景24：直连结果返回 1717，已经向游戏线程投递 Tolk 回调但尚未执行；随后按模块顺序停止，再执行回调");
        var m = Prepare(true);
        FillSimple(m);
        var expected = ExpectedSimple();
        Sim.DirectHandler = text => text.StartsWith("性能测试结果", StringComparison.Ordinal)
            ? new DirectReply { Result = NvdaDirect.SpeakResult.Failed, ErrorCode = 1717, Attempts = 1 }
            : new DirectReply { Result = NvdaDirect.SpeakResult.Marked };

        ActivateBench();
        PollAt(600, 5000);
        WaitNoPump(() => Of("game-queued").Count >= 1, 3000, "直连失败后已投递 Tolk 回调");
        Need(Of("tolk-receive").Count == 0, "停止前不得执行已投递的 Tolk 回调");
        UnloadLikeCurrent();
        Need(FThreading.PendingCount >= 1, "停止后仍应保留已投递的回调，以验证其停止保护");
        FThreading.PumpAll();
        PumpFor(100);
        Need(Of("bench-event").Count == 1, "停止前结果事件应已发布");
        NeedTexts("direct-enter", expected);
        Need(Of("tolk-receive").Count == 0, "停止后执行旧 Tolk 回调不得出声");
    }

    static void Case25()
    {
        Input("场景25：独立新进程新会话重新初始化，有效性能测试页仍能正常播报");
        var m = Prepare();
        FillSimple(m);
        ActivateBench();
        PollAt(600, 5000);
        NeedOneTolkResult(ExpectedSimple());
    }
}
