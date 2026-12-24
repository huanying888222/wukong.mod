using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    sealed class CaseDef
    {
        public int Id { get; init; }
        public string Title { get; init; } = "";
    }

    sealed class CaseRun
    {
        public CaseDef Def { get; init; } = new();
        public bool Passed { get; set; }
        public int ExitCode { get; set; }
        public string StdOut { get; set; } = "";
        public string StdErr { get; set; } = "";
        public string CommandError { get; set; } = "";
        public long ElapsedMs { get; set; }
    }

    static readonly CaseDef[] Cases =
    {
        new() { Id = 1, Title = "页面激活时已有完整内容" },
        new() { Id = 2, Title = "页面激活时内容为空（含占位文本），稍后正文更新" },
        new() { Id = 3, Title = "相同内容连续更新只播一次" },
        new() { Id = 4, Title = "页面关闭后再次打开相同内容可以重新播" },
        new() { Id = 5, Title = "设置静音开启时行为与改动前一致" },
        new() { Id = 6, Title = "击败横幅占用时行为与改动前一致" },
        new() { Id = 7, Title = "NVDA 直连可用时进入被动通道排队" },
        new() { Id = 8, Title = "NVDA 直连不可用时回退到 Tolk" },
        new() { Id = 9, Title = "热重载或停止后旧事件不会继续播报" },
        new() { Id = 10, Title = "横幅放行时菜单已静音：旧引导不得出声，关菜单后也不补念" },
        new() { Id = 11, Title = "横幅正常结束时引导与无关被动消息仍各播一次" },
        new() { Id = 12, Title = "卸载时停止横幅后间隔 80ms：旧引导不得出声" },
        new() { Id = 13, Title = "1717 回退任务已投递，停止返回后不得执行" },
        new() { Id = 14, Title = "1717 正常回退补播一次" },
        new() { Id = 15, Title = "游戏线程投递失败时正常走同步备用分支" },
        new() { Id = 16, Title = "停止后游戏线程投递失败的备用分支不得出声" },
        new() { Id = 17, Title = "玩家主动打断不补播，剩余队列继续按序" },
        new() { Id = 18, Title = "横幅已通过放行检查，卸载中才恢复放行" },
        new() { Id = 19, Title = "工作线程已检查存活，卸载释放看门狗时才恢复" },
        new() { Id = 20, Title = "横幅暂停后正常放行，按原顺序播报" },
        new() { Id = 21, Title = "工作线程暂停后正常放行，按原顺序播报" },
        new() { Id = 22, Title = "单独停止被动通道，释放看门狗时恢复工作线程" },
        new() { Id = 23, Title = "引导已经取出，直连前卸载" },
        new() { Id = 24, Title = "直连探测迟到，停止后不得再创建看门狗" },
        new() { Id = 25, Title = "已投递的空闲通知在卸载后失效" },
    };

    static Action<string>? _guideHandler;

    sealed class CaseFailure : Exception
    {
        public CaseFailure(string message) : base(message) { }
    }

    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        if (args.Length >= 2 && args[0] == "--case" && int.TryParse(args[1], out int caseId))
            return RunCase(caseId);
        return RunAll();
    }

    // ───────────────────────── 子进程：单个场景 ─────────────────────────

    static int RunCase(int caseId)
    {
        var def = Cases.FirstOrDefault(c => c.Id == caseId);
        if (def == null)
        {
            Console.Error.WriteLine("未知场景：" + caseId);
            return 4;
        }

        Console.WriteLine($"场景 {def.Id}：{def.Title}");
        try
        {
            Sim.ResetAll();
            FThreading.ResetForTest();
            A11yTolk.ResetForTest();
            GSG.UIMgr = new UIManager();
            _guideHandler = null;

            // 与 ModMain.Init 相同的“先摘再订”写法，连续调用两次，验证重复接线不会重复播报。
            WireLikeModMain();
            WireLikeModMain();

            switch (caseId)
            {
                case 1: Case1(); break;
                case 2: Case2(); break;
                case 3: Case3(); break;
                case 4: Case4(); break;
                case 5: Case5(); break;
                case 6: Case6(); break;
                case 7: Case7(); break;
                case 8: Case8(); break;
                case 9: Case9(); break;
                case 10: Case10(); break;
                case 11: Case11(); break;
                case 12: Case12(); break;
                case 13: Case13(); break;
                case 14: Case14(); break;
                case 15: Case15(); break;
                case 16: Case16(); break;
                case 17: Case17(); break;
                case 18: Overlap(pauseBanner: true); break;
                case 19: Overlap(pauseBanner: false); break;
                case 20: Overlap(pauseBanner: true, normal: true); break;
                case 21: Overlap(pauseBanner: false, normal: true); break;
                case 22: Overlap(pauseBanner: false, standalone: true); break;
                case 23: StopBeforeDirect(); break;
                case 24: StopDuringProbe(); break;
                case 25: StopBeforeIdle(); break;
                default: throw new CaseFailure("没有为场景配置执行脚本。");
            }

            Need(Of("error").Count == 0, "替身或回调报告了错误");
            PrintEventsAndCounts();
            Console.WriteLine("结果：通过");
            return 0;
        }
        catch (CaseFailure e)
        {
            Console.WriteLine("结果：失败 - " + e.Message);
            PrintEventsAndCounts();
            return 3;
        }
        catch (Exception e)
        {
            Console.WriteLine("结果：失败 - " + e.GetType().Name + ": " + e.Message);
            PrintEventsAndCounts();
            return 3;
        }
        finally
        {
            // 先放行可能阻塞直连的测试信号，再拆除订阅并停止被动通道。
            try { FThreading.ThrowOnRunOnGameThread = false; } catch { }
            try { Sim.ReleaseAllGates(); } catch { }
            try { BannerHold.Stop(); } catch { }
            try { UnwireLikeModMain(); } catch { }
            try { PassiveSpeech.Stop(); } catch { }
            try { FThreading.PumpAll(); } catch { }
        }
    }

    static void WireLikeModMain()
    {
        WkAccess.A11yMod.Features.Page.PageGuidePopboxPresenter.Connect();
        GuidePopboxSpeaker.Start();
        var handler = _guideHandler
            ??= text => SpeechRouter.Submit(SpeechSource.GuidePopbox, text);
        GuidePopboxSpeaker.OnAnnounce -= handler;
        GuidePopboxSpeaker.OnAnnounce += handler;
    }

    static void UnwireLikeModMain()
    {
        UnsubscribeGuideOnly();
        GuidePopboxSpeaker.Stop();
    }

    static void UnsubscribeGuideOnly()
    {
        var handler = _guideHandler;
        if (handler != null) GuidePopboxSpeaker.OnAnnounce -= handler;
        _guideHandler = null;
    }

    static UIGuidePopbox ShowPage(string? title, string? guide, string? input)
    {
        var page = new UIGuidePopbox(title, guide, input);
        GSG.UIMgr = new UIManager();
        GSG.UIMgr.Show(page);
        return page;
    }

    static void Activate() => GuidePopboxSpeaker.NotifyPageActivated(EnPageID.GuidePopbox);
    static void ClosePage() => GuidePopboxSpeaker.NotifyPageClosed(EnPageID.GuidePopbox);
    static void UpdatePage(UIGuidePopbox page) => GuidePopboxSpeaker.NotifyPageContentUpdated(page);

    static void Need(bool condition, string message)
    {
        if (!condition) throw new CaseFailure(message);
    }

    static List<Ev> Of(string kind) => Sim.Snapshot().Where(e => e.Kind == kind).ToList();

    static void WaitOrFail(Func<bool> condition, int timeoutMs, string what)
    {
        if (!Sim.WaitFor(condition, timeoutMs))
            throw new CaseFailure($"等待超时（{timeoutMs}ms）：{what}");
    }

    // 用于“任务已经投递、但测试还不能执行它”的场景：不能像 WaitFor 那样顺手 PumpAll。
    static void WaitNoPump(Func<bool> condition, int timeoutMs, string what)
    {
        if (!SpinWait.SpinUntil(condition, timeoutMs))
            throw new CaseFailure($"等待超时（{timeoutMs}ms）：{what}");
    }

    static void PrintEventsAndCounts()
    {
        var events = Sim.Snapshot();
        Console.WriteLine("  关键事件（按顺序）：");
        foreach (var e in events)
        {
            if (e.Kind == "log") continue;
            var sb = new StringBuilder();
            sb.Append("    ").Append(e.Seq).Append(": ").Append(e.Kind);
            if (e.Text.Length > 0) sb.Append(" | text=").Append(e.Text);
            if (e.Channel.Length > 0) sb.Append(" | channel=").Append(e.Channel);
            if (e.Result.Length > 0) sb.Append(" | result=").Append(e.Result);
            if (e.Interrupt) sb.Append(" | interrupt=true");
            if (e.Suppressed) sb.Append(" | suppressed=true");
            if (e.Held) sb.Append(" | held=true");
            if (e.Detail.Length > 0) sb.Append(" | detail=").Append(e.Detail);
            Console.WriteLine(sb.ToString());
        }

        Console.WriteLine("  次数统计："
            + $"tolk-receive={Of("tolk-receive").Count}，"
            + $"tolk-suppressed={Of("tolk-suppressed").Count}，"
            + $"tolk-held={Of("tolk-held").Count}，"
            + $"direct-enter={Of("direct-enter").Count}，"
            + $"direct-result={Of("direct-result").Count}，"
            + $"history-add={Of("history-add").Count}");
    }

    static void Case1()
    {
        const string expected = "引导标题。引导正文。按 E 键继续";
        ShowPage("引导标题", "引导正文", "按 E 键继续");
        Activate();
        WaitOrFail(() => Of("tolk-receive").Count == 1, 3000, "引导文本交给备用通道");
        Thread.Sleep(120);

        var receives = Of("tolk-receive");
        Need(receives.Count == 1, $"应只播报 1 次，实际 {receives.Count} 次");
        Need(receives[0].Text == expected, $"文本不符，实际：{receives[0].Text}");
        Need(receives[0].Channel == "Tolk", $"通道不符，实际：{receives[0].Channel}");
        Need(!receives[0].Suppressed, "不应被静音");
        Need(Of("direct-enter").Count == 0, "直连不可用时不应进入直连");
        Need(Of("history-add").Count == 1, "复查记录应保留 1 次");
    }

    static void Case2()
    {
        const string expected = "标题甲。正文乙";
        var page = ShowPage(null, null, null);
        Activate();
        Thread.Sleep(100);
        Need(Of("tolk-receive").Count == 0, "空内容不应播报");

        page.TxtTitle = "标题";
        page.TxtGuide = "引导文本本本本";
        UpdatePage(page);
        Thread.Sleep(100);
        Need(Of("tolk-receive").Count == 0, "设计器占位文本不应播报");

        page.TxtTitle = "标题甲";
        page.TxtGuide = "正文乙";
        UpdatePage(page);
        WaitOrFail(() => Of("tolk-receive").Count == 1, 3000, "正文写入后播报");
        Need(Of("tolk-receive")[0].Text == expected, $"文本不符，实际：{Of("tolk-receive")[0].Text}");
    }

    static void Case3()
    {
        const string expected = "标题丙。正文丁";
        var page = ShowPage("标题丙", "正文丁", null);
        Activate();
        WaitOrFail(() => Of("tolk-receive").Count == 1, 3000, "首次播报");
        UpdatePage(page);
        UpdatePage(page);
        Thread.Sleep(120);
        Need(Of("tolk-receive").Count == 1, $"相同内容不应重复，实际 {Of("tolk-receive").Count} 次");
        Need(Of("tolk-receive")[0].Text == expected, "首播文本不符");
    }

    static void Case4()
    {
        const string expected = "标题戊。正文己";
        ShowPage("标题戊", "正文己", null);
        Activate();
        WaitOrFail(() => Of("tolk-receive").Count == 1, 3000, "首次打开播报");
        ClosePage();
        Activate();
        WaitOrFail(() => Of("tolk-receive").Count == 2, 3000, "关闭后重新打开");
        Thread.Sleep(100);

        var receives = Of("tolk-receive");
        Need(receives.Count == 2, $"应重新播报 1 次（共 2 次），实际 {receives.Count} 次");
        Need(receives[0].Text == expected && receives[1].Text == expected, "两次文本应完全相同");
    }

    static void Case5()
    {
        A11yTolk.Suppressed = true;
        ShowPage("静音标题", "静音正文", null);
        Activate();
        WaitOrFail(() => Of("tolk-suppressed").Count == 1, 3000, "静音闸留痕");
        Thread.Sleep(120);

        Need(Of("tolk-receive").Count == 0, "静音时不应出声");
        Need(Of("direct-enter").Count == 0, "静音时不应进入直连");
        Need(Of("tolk-suppressed").Count == 1, "静音闸应记录 1 次被挡");
        Need(Of("tolk-suppressed")[0].Suppressed, "静音事件应标记 suppressed");
        Need(Of("tolk-suppressed")[0].Text == "静音标题。静音正文", "静音留痕文本不符");
        Need(Of("history-add").Count == 1, "静音时复查记录仍应保留原有行为");
    }

    static void StartDirectProbe()
    {
        Sim.NvdaAvailable = true;
        PassiveSpeech.EnsureDirectProbe();
        WaitOrFail(
            () => Sim.Snapshot().Any(e => e.Kind == "probe-result" && e.Result == "on"),
            5000, "NVDA 直连探测成功");
    }

    // 只确认“出现过”会漏掉同一句在直连路径被重复提交的回归。
    static void CheckDirectSequence(params string[] expected)
    {
        var events = Sim.Snapshot().Where(e => e.Kind is "direct-enter" or "direct-result").ToList();
        Need(events.Count == expected.Length * 2,
            $"直连应每句只开始和完成一次，预期 {expected.Length * 2} 个事件，实际 {events.Count} 个");
        for (int i = 0; i < expected.Length; i++)
        {
            var start = events[2 * i];
            var end = events[2 * i + 1];
            Need(start.Kind == "direct-enter" && start.Text == expected[i]
                && end.Kind == "direct-result" && end.Text == expected[i] && end.Result == "Marked",
                $"直连第 {i + 1} 句应按顺序开始并完成：{expected[i]}");
        }
    }

    static void Case6()
    {
        const string expected = "横幅占用期间引导";
        StartDirectProbe();
        A11yTolk.BeginHold();
        PassiveSpeech.SetBannerHold(true);
        ShowPage("横幅占用期间引导", null, null);
        Activate();
        WaitOrFail(() => PassiveSpeech.IsSpeaking, 2000, "引导进入被动队列");
        Thread.Sleep(150);

        Need(Of("direct-enter").Count == 0, "横幅占用时不应进入直连");
        Need(Of("tolk-receive").Count == 0, "横幅占用时不应走 Tolk 出声");
        Need(Of("direct-enter").All(e => e.Text != expected), "横幅尚未放行时引导不应被取出");
        Sim.Record("test-marker", detail: "横幅占用中，尚未放行（预期无输出）", held: true);

        PassiveSpeech.SetBannerHold(false);
        A11yTolk.EndHold("场景6放行");
        Sim.Record("test-marker", detail: "横幅已放行");
        WaitOrFail(() => Sim.Snapshot().Any(e => e.Kind == "direct-result" && e.Text == expected),
            5000, "横幅放行后直连播报");
        WaitOrFail(() => !PassiveSpeech.IsSpeaking, 3000, "被动通道空闲");
        Need(Of("tolk-receive").Count == 0, "横幅放行后应走直连而不是 Tolk");
        CheckDirectSequence(expected);
    }

    static void Case7()
    {
        const string occupant = "占用中的被动句";
        const string guide = "排队后的引导正文";
        var gate = Sim.NewGate();
        StartDirectProbe();
        Sim.DirectHandler = text =>
        {
            if (text == occupant && !gate.Wait(5000)) throw new TimeoutException("场景7 占用句放行超时");
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked, Attempts = 1 };
        };

        PassiveSpeech.Announce(occupant);
        WaitOrFail(() => Sim.Snapshot().Any(e => e.Kind == "direct-enter" && e.Text == occupant),
            5000, "占用句进入直连");

        ShowPage(guide, null, null);
        Activate();
        Thread.Sleep(150);
        Need(Of("direct-enter").All(e => e.Text != guide), "占用句未念完前引导不应插到前面");
        Need(Of("tolk-receive").Count == 0, "直连可用时引导不应改走 Tolk");
        Need(PassiveSpeech.IsSpeaking, "引导应留在被动队列中");
        Need(Of("direct-enter").Count == 1, "释放前只应有一条直连在途");

        gate.Set();
        WaitOrFail(() => Sim.Snapshot().Any(e => e.Kind == "direct-enter" && e.Text == guide),
            5000, "占用句念完后引导进入直连");
        WaitOrFail(() => Sim.Snapshot().Any(e => e.Kind == "direct-result" && e.Text == guide),
            5000, "引导直连完成");
        WaitOrFail(() => !PassiveSpeech.IsSpeaking, 3000, "被动通道空闲");

        CheckDirectSequence(occupant, guide);
        Need(Of("tolk-receive").Count == 0, "直连可用时不应出现 Tolk 输出");
    }

    static void Case8()
    {
        Sim.NvdaAvailable = false;
        Sim.DirectOn = false;
        ShowPage("备用标题", "备用正文", null);
        Activate();
        WaitOrFail(() => Of("tolk-receive").Count == 1, 3000, "回退 Tolk");
        Thread.Sleep(100);
        Need(Of("tolk-receive").Count == 1, $"Tolk 应收到 1 次，实际 {Of("tolk-receive").Count} 次");
        Need(Of("tolk-receive")[0].Text == "备用标题。备用正文", "备用通道文本不符");
        Need(Of("tolk-receive")[0].Channel == "Tolk", "备用通道记录错误");
        Need(Of("direct-enter").Count == 0, "没有直连时不应进入直连");
    }

    static void Case9()
    {
        const string oldText = "旧会话引导";
        const string newText = "卸载后的引导";
        ShowPage(oldText, null, null);
        Activate();
        WaitOrFail(() => Of("tolk-receive").Count == 1, 3000, "旧会话播报");

        UnwireLikeModMain();
        var page = (UIGuidePopbox)GSG.UIMgr!.GetStackTopUIPage()!;
        page.TxtTitle = newText;
        Sim.Record("test-marker", detail: "停止后重新打开弹窗（预期无输出）");
        ClosePage();
        Activate();
        Thread.Sleep(150);
        Need(Of("tolk-receive").Count == 1, "停止后旧事件不应继续播报");
        Need(Of("tolk-receive").All(e => e.Text != newText), "停止后不应出现新文本输出");

        // 重新初始化的新会话仍能订阅并播报一次，避免把“停止”做成永久哑巴。
        Sim.Record("test-marker", detail: "重新初始化新会话（预期播报一次）");
        WireLikeModMain();
        ClosePage();
        Activate();
        WaitOrFail(() => Of("tolk-receive").Count == 2, 3000, "重新初始化后的新会话播报");
        Need(Of("tolk-receive")[1].Text == newText, "重新初始化后的文本不符");
    }

    static void Case10()
    {
        const string guide = "横幅放行时已静音的旧引导";
        const string menu = "菜单焦点";
        const string later = "关菜单后的无关被动消息";
        var gate = Sim.NewGate();
        StartDirectProbe();
        Sim.DirectHandler = text =>
        {
            if (text == "横幅" && !gate.Wait(5000)) throw new TimeoutException("场景10 横幅放行超时");
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked, Attempts = 1 };
        };

        BannerHold.SpeakBanner("横幅");
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == "横幅"), 3000, "横幅进入直连");
        ShowPage(guide, null, null);
        Activate();
        WaitOrFail(() => PassiveSpeech.IsSpeaking, 2000, "引导进入被动队列");
        Need(Of("direct-enter").All(e => e.Text != guide), "横幅结束前引导不应进入直连");
        Need(Of("tolk-receive").Count == 0, "横幅结束前不应出现 Tolk 输出");

        ClosePage();
        A11yTolk.Suppressed = true;
        Sim.Record("test-marker", detail: "打开设置静音并提交可绕过静音的菜单焦点，随后让横幅结束");
        A11yTolk.Speak(menu, interrupt: true, bypassSuppress: true);
        gate.Set();
        WaitOrFail(() => Of("tolk-receive").Any(e => e.Text == menu), 5000, "横幅放行后菜单焦点正常");
        WaitOrFail(() => !PassiveSpeech.IsSpeaking, 3000, "被动通道排空");
        Thread.Sleep(120);

        Need(Of("direct-enter").All(e => e.Text != guide), "静音期间旧引导不应进入直连");
        Need(Of("tolk-receive").All(e => e.Text != guide), "静音期间旧引导不应送 Tolk");
        Need(Of("tolk-receive").Count(e => e.Text == menu) == 1, "菜单焦点应正常一次");
        Need(Of("history-add").Any(e => e.Text == guide), "复查记录应保留旧引导");

        Sim.Record("test-marker", detail: "关闭设置静音，再投递一条无关被动消息");
        A11yTolk.Suppressed = false;
        PassiveSpeech.Announce(later);
        WaitOrFail(() => Of("direct-result").Any(e => e.Text == later), 5000, "关菜单后的无关消息正常播报");
        Thread.Sleep(120);
        Need(Of("direct-enter").All(e => e.Text != guide), "关菜单后不应补念旧引导");
        Need(Of("tolk-receive").All(e => e.Text != guide), "关菜单后旧引导不得改走 Tolk");
    }

    static void Case11()
    {
        const string guide = "横幅正常放行后的引导";
        const string unrelated = "无关的被动消息";
        var gate = Sim.NewGate();
        StartDirectProbe();
        Sim.DirectHandler = text =>
        {
            if (text == "横幅" && !gate.Wait(5000)) throw new TimeoutException("场景11 横幅放行超时");
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked, Attempts = 1 };
        };

        BannerHold.SpeakBanner("横幅");
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == "横幅"), 3000, "横幅进入直连");
        ShowPage(guide, null, null);
        Activate();
        PassiveSpeech.Announce(unrelated);
        WaitOrFail(() => PassiveSpeech.IsSpeaking, 2000, "引导和无关消息进入被动队列");
        Need(Of("direct-enter").All(e => e.Text != guide && e.Text != unrelated),
            "横幅结束前不应取出引导或无关消息");

        gate.Set();
        WaitOrFail(() => Of("direct-result").Any(e => e.Text == guide), 5000, "引导直连完成");
        WaitOrFail(() => Of("direct-result").Any(e => e.Text == unrelated), 5000, "无关消息直连完成");
        WaitOrFail(() => !PassiveSpeech.IsSpeaking, 3000, "被动通道空闲");
        Thread.Sleep(100);

        Need(Of("direct-enter").Count(e => e.Text == guide) == 1, "引导应直连播报一次");
        Need(Of("direct-enter").Count(e => e.Text == unrelated) == 1, "无关被动消息应直连播报一次");
        Need(Of("direct-result").Count(e => e.Text == guide && e.Result == "Marked") == 1, "引导应完成一次");
        Need(Of("direct-result").Count(e => e.Text == unrelated && e.Result == "Marked") == 1, "无关消息应完成一次");
        Need(Of("tolk-receive").Count == 0, "直连可用时不应改走 Tolk");
        var direct = Of("direct-enter");
        Need(direct.FindIndex(e => e.Text == guide) < direct.FindIndex(e => e.Text == unrelated),
            "引导与无关消息应保持入队顺序");
    }

    static void Case12()
    {
        const string guide = "卸载窗口内仍等待的引导";
        var gate = Sim.NewGate();
        StartDirectProbe();
        Sim.DirectHandler = text =>
        {
            if (text == "横幅" && !gate.Wait(5000)) throw new TimeoutException("场景12 横幅放行超时");
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked, Attempts = 1 };
        };

        BannerHold.SpeakBanner("横幅");
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == "横幅"), 3000, "横幅进入直连");
        ShowPage(guide, null, null);
        Activate();
        WaitOrFail(() => PassiveSpeech.IsSpeaking, 2000, "引导进入被动队列");
        Need(Of("direct-enter").All(e => e.Text != guide), "横幅结束前引导不应进入直连");
        ClosePage();

        Sim.Record("test-marker",
            detail: "单独检查 BannerHold.Stop，不借助提前停收保护，保留 80ms 观察窗口");
        UnsubscribeGuideOnly();
        BannerHold.Stop();
        Thread.Sleep(80);
        gate.Set();
        GuidePopboxSpeaker.Stop();
        PassiveSpeech.Stop();
        Sim.Record("test-marker", detail: "停止已返回");
        Thread.Sleep(150);

        Need(Of("direct-enter").All(e => e.Text != guide), "卸载窗口内旧引导不应进入直连");
        Need(Of("tolk-receive").All(e => e.Text != guide), "卸载窗口内旧引导不应送 Tolk");
    }

    static void Case13()
    {
        const string guide = "停止后不得补播的引导";
        StartDirectProbe();
        Sim.DirectHandler = _ => new DirectReply
        {
            Result = NvdaDirect.SpeakResult.Failed,
            ErrorCode = 1717,
            Attempts = 1,
        };
        ShowPage(guide, null, null);
        Activate();
        WaitNoPump(() => FThreading.PendingCount > 0 && !PassiveSpeech.IsSpeaking, 5000,
            "1717 回退任务已投递且主线程空闲");
        Need(Of("tolk-receive").Count == 0, "回退任务执行前不应出声");

        UnwireLikeModMain();
        PassiveSpeech.Stop();
        Sim.Record("test-marker", detail: "停止已返回，准备执行此前投递的游戏线程任务");
        FThreading.PumpAll();
        Thread.Sleep(120);

        Need(Of("tolk-receive").All(e => e.Text != guide), "停止后旧回退任务不得再交给 Tolk");
    }

    static void Case14()
    {
        const string guide = "1717 正常回退引导";
        StartDirectProbe();
        Sim.DirectHandler = _ => new DirectReply
        {
            Result = NvdaDirect.SpeakResult.Failed,
            ErrorCode = 1717,
            Attempts = 1,
        };
        ShowPage(guide, null, null);
        Activate();
        WaitNoPump(() => FThreading.PendingCount > 0 && !PassiveSpeech.IsSpeaking, 5000,
            "1717 回退任务已投递");
        FThreading.PumpAll();
        WaitOrFail(() => Of("tolk-receive").Count(e => e.Text == guide) == 1, 5000, "正常回退补播");
        Thread.Sleep(120);

        Need(Of("tolk-receive").Count(e => e.Text == guide) == 1, "正常回退应只补播一次");
        Need(Of("direct-enter").Count(e => e.Text == guide) == 1, "直连应只尝试一次");
        Need(Of("direct-result").Count(e => e.Text == guide && e.Result == "Failed") == 1,
            "直连应只失败一次");
    }

    static void Case15()
    {
        const string guide = "游戏线程投递失败时的正常备用引导";
        StartDirectProbe();
        Sim.DirectHandler = _ => new DirectReply
        {
            Result = NvdaDirect.SpeakResult.Failed,
            ErrorCode = 1717,
            Attempts = 1,
        };
        FThreading.ThrowOnRunOnGameThread = true;
        ShowPage(guide, null, null);
        Activate();
        WaitOrFail(() => Of("tolk-receive").Count(e => e.Text == guide) == 1, 5000,
            "游戏线程投递失败时走同步备用分支");
        Thread.Sleep(100);

        Need(Of("game-queue-failed").Count >= 1, "应触发游戏线程投递失败分支");
        Need(Of("tolk-receive").Count(e => e.Text == guide) == 1, "正常备用分支应只播一次");
        Need(Of("direct-enter").Count(e => e.Text == guide) == 1, "直连应只尝试一次");
    }

    static void Case16()
    {
        const string guide = "停止后游戏线程投递失败分支的旧引导";
        var pause = new Pause();
        StartDirectProbe();
        Sim.DirectHandler = _ => new DirectReply { Result = NvdaDirect.SpeakResult.Failed, ErrorCode = 1717, Attempts = 1 };
        FThreading.BeforeDispatch = () => pause.Enter("直连已失败，已经进入游戏线程投递");
        ShowPage(guide, null, null);
        Activate();
        pause.Wait();
        Need(Of("direct-result").Any(e => e.Text == guide && e.Result == "Failed"), "直连返回失败");
        UnwireLikeModMain();
        PassiveSpeech.Stop();
        Sim.Record("test-marker", detail: "停止已返回，恢复投递并制造失败");
        FThreading.ThrowOnRunOnGameThread = true;
        pause.Resume();
        Need(Sim.Worker?.Join(3000) == true, "完成同步备用分支后旧线程应退出");
        Need(Of("game-queue-failed").Count == 1, "触发游戏线程投递失败分支一次");

        Need(Of("tolk-receive").All(e => e.Text != guide), "停止后的同步备用分支不得交出旧引导");
    }

    static void Case17()
    {
        const string interrupted = "被打断的被动句";
        const string remaining = "打断后剩余被动句";
        var gate = Sim.NewGate();
        StartDirectProbe();
        Sim.DirectHandler = text =>
        {
            if (text == interrupted)
            {
                if (!gate.Wait(5000)) throw new TimeoutException("场景17 当前句放行超时");
                return new DirectReply
                {
                    Result = NvdaDirect.SpeakResult.Failed,
                    ErrorCode = 1717,
                    Attempts = 1,
                };
            }
            return new DirectReply { Result = NvdaDirect.SpeakResult.Marked, Attempts = 1 };
        };

        PassiveSpeech.Announce(interrupted);
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == interrupted), 3000, "当前句进入直连");
        PassiveSpeech.Announce(remaining);
        A11yTolk.Speak("玩家按键", interrupt: true);
        gate.Set();
        WaitOrFail(() => Of("direct-result").Any(e => e.Text == remaining), 5000, "剩余队列继续直连");
        WaitOrFail(() => !PassiveSpeech.IsSpeaking, 3000, "被动通道空闲");
        Thread.Sleep(100);

        Need(Of("tolk-receive").All(e => e.Text != interrupted), "玩家主动打断后不得再补播当前句");
        Need(Of("tolk-receive").Count(e => e.Text == "玩家按键") == 1, "玩家按键播报应正常一次");
        Need(Of("direct-enter").Count(e => e.Text == interrupted) == 1, "当前句应只尝试一次");
        Need(Of("direct-enter").Count(e => e.Text == remaining) == 1, "剩余句应只尝试一次");
        var direct = Of("direct-enter");
        Need(direct.FindIndex(e => e.Text == interrupted) < direct.FindIndex(e => e.Text == remaining),
            "剩余队列应保持顺序");
    }

    // ───────────────────────── 父进程：调度与报告 ─────────────────────────

    static int RunAll()
    {
        string? root = FindRepoRoot();
        if (root == null)
        {
            Console.Error.WriteLine("无法定位仓库根目录或 tools\\GuideSpeechCheck\\GuideSpeechCheck.csproj。");
            return 4;
        }

        var sources = new[]
        {
            @"csharp\WkAccess\A11y\PassiveSpeech.cs",
            @"csharp\WkAccess\A11y\BannerHold.cs",
            @"csharp\WkAccess\A11y\SpeechRouter.cs",
            @"csharp\WkAccess\BM\UI\GuidePopboxSpeaker.cs",
        };
        foreach (string rel in sources)
            if (!File.Exists(Path.Combine(root, rel)))
            {
                Console.Error.WriteLine("缺少正式源码：" + rel);
                return 4;
            }

        var guard = CheckWiring(root);
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        string suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
        string reportDir = Path.Combine(root, "tools", "GuideSpeechCheck", "reports", stamp + "-" + suffix);
        Directory.CreateDirectory(reportDir);

        var runs = new List<CaseRun>();
        foreach (var def in Cases)
        {
            var run = RunChildCase(root, def, reportDir);
            runs.Add(run);
            Console.WriteLine($"场景 {def.Id}（{def.Title}）：{(run.Passed ? "通过" : "失败")}"
                              + (run.CommandError.Length > 0 ? " - " + run.CommandError : ""));
        }

        bool allPassed = runs.All(r => r.Passed) && guard.Ok;
        int exitCode = runs.Any(r => r.ExitCode == 4 || r.CommandError.Length > 0) ? 4
            : allPassed ? 0 : 3;

        var sb = new StringBuilder();
        sb.AppendLine("引导弹窗统一播报试点离线检查报告");
        sb.AppendLine("检查时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine("仓库根目录：" + root);
        sb.AppendLine($"总结果：{(exitCode == 0 ? "通过" : exitCode == 3 ? "发现失败场景或接线回归" : "工具无法完成验证")}（退出码 {exitCode}）");
        sb.AppendLine($"场景：{runs.Count(r => r.Passed)}/{runs.Count} 通过；附加接线源码检查：{(guard.Ok ? "通过" : "失败")}");
        sb.AppendLine();
        sb.AppendLine("测试对象（真实源码，未复制逻辑）：");
        foreach (string rel in sources)
            sb.AppendLine($"  {rel}  SHA256={Sha256(Path.Combine(root, rel))}");
        sb.AppendLine();
        sb.AppendLine("附加接线源码检查：");
        foreach (string line in guard.Lines) sb.AppendLine("  " + line);
        sb.AppendLine();
        sb.AppendLine("场景结果：");
        foreach (var run in runs)
        {
            sb.AppendLine($"  [{run.ExitCode}] 场景 {run.Def.Id}：{run.Def.Title}（{run.ElapsedMs}ms）");
            if (run.CommandError.Length > 0) sb.AppendLine("    子进程错误：" + run.CommandError);
            foreach (string line in (run.StdOut + Environment.NewLine + run.StdErr)
                         .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                sb.AppendLine("    " + line);
            sb.AppendLine();
        }
        sb.AppendLine("每个场景在独立子进程中运行，使用真实 GuidePopboxSpeaker.cs、SpeechRouter.cs、PassiveSpeech.cs、BannerHold.cs；");
        sb.AppendLine("NVDA 直连、Tolk、游戏页面、SpeechHistory 和游戏线程队列使用替身。计时器包装真实 Timer，记录创建和释放。");
        sb.AppendLine("每个场景启动时连续调用两次与 ModMain 相同的“先摘再订”接线函数，验证不会重复订阅。");
        sb.AppendLine();
        sb.AppendLine("未验证（需实机）：真实 NVDA 桥与哨子回执、保益/争渡/JSR 等读屏、真实游戏页面字段时序、");
        sb.AppendLine("真实游戏线程与热重载多程序集交接、完整 ModMain.Init/DeInit 和实机听感。");
        sb.AppendLine("本工具不启动游戏、不部署模组、不修改正式源码。");

        string reportPath = Path.Combine(reportDir, "引导弹窗播报检查报告.txt");
        File.WriteAllText(reportPath, sb.ToString(), new UTF8Encoding(true));

        Console.WriteLine();
        Console.WriteLine($"总结果：{(exitCode == 0 ? $"{runs.Count(r => r.Passed)}/{runs.Count} 通过" : exitCode == 3 ? "存在失败" : "工具未能完成验证")}；附加接线检查：{(guard.Ok ? "通过" : "失败")}");
        Console.WriteLine("报告：" + reportPath);
        return exitCode;
    }

    sealed class GuardResult
    {
        public bool Ok { get; init; }
        public List<string> Lines { get; init; } = new();
    }

    static GuardResult CheckWiring(string root)
    {
        string guidePath = Path.Combine(root, @"csharp\WkAccess\BM\UI\GuidePopboxSpeaker.cs");
        string bannerPath = Path.Combine(root, @"csharp\WkAccess\A11y\BannerHold.cs");
        string modPath = Path.Combine(root, @"csharp\WkAccess\ModMain.cs");
        string routerPath = Path.Combine(root, @"csharp\WkAccess\A11y\SpeechRouter.cs");
        var lines = new List<string>();
        bool ok = true;

        int directTolk = File.ReadAllLines(guidePath).Count(l => l.Contains("A11yTolk.Speak"));
        bool guideOk = directTolk == 0;
        ok &= guideOk;
        lines.Add($"GuidePopboxSpeaker.cs 直接 A11yTolk.Speak：{directTolk} 处（要求 0）");

        // 即使有提前停收保护，单独调用 BannerHold.Stop 也不能主动放行。
        var bannerLines = File.ReadAllLines(bannerPath)
            .Select(l => l.Split("//", 2)[0].Trim()).ToList();
        int bannerStop = bannerLines.FindIndex(l => l == "public static void Stop()");
        int bannerNext = bannerStop >= 0
            ? bannerLines.FindIndex(bannerStop + 1,
                l => l.StartsWith("static ", StringComparison.Ordinal)
                     || l.StartsWith("public static ", StringComparison.Ordinal))
            : -1;
        bool stopReleasesPassive = bannerStop >= 0 && bannerNext > bannerStop
            && bannerLines.Skip(bannerStop).Take(bannerNext - bannerStop)
                .Any(l => l.Contains("PassiveSpeech.SetBannerHold(false)"));
        int releaseCalls = bannerLines.Count(l => l.Contains("PassiveSpeech.SetBannerHold(false)"));
        bool bannerOk = bannerStop >= 0 && bannerNext > bannerStop && !stopReleasesPassive && releaseCalls >= 1;
        ok &= bannerOk;
        lines.Add($"BannerHold.Stop 不释放被动闸：{!stopReleasesPassive}；正常放行仍调用 SetBannerHold(false)：{releaseCalls} 处（要求至少 1）；整体通过 {bannerOk}");

        // 两处退订各有用途。卸载时的 -= 不能替代重复初始化前的 -=。
        var modLines = File.ReadAllLines(modPath)
            .Select(l => l.Split("//", 2)[0].Trim()).ToList();
        int init = modLines.IndexOf("public void Init()");
        int deinit = modLines.IndexOf("public void DeInit()");
        int start = modLines.FindIndex(l => l.Contains("GuidePopboxSpeaker.Start()"));
        int submit = modLines.FindIndex(l => l.Contains("SpeechRouter.Submit(SpeechSource.GuidePopbox"));
        int add = modLines.FindIndex(l => l.Contains("GuidePopboxSpeaker.OnAnnounce +="));
        int firstRemove = modLines.FindIndex(l => l.Contains("GuidePopboxSpeaker.OnAnnounce -="));
        int lastRemove = modLines.FindLastIndex(l => l.Contains("GuidePopboxSpeaker.OnAnnounce -="));
        int stop = modLines.FindIndex(l => l.Contains("GuidePopboxSpeaker.Stop()"));
        int connect = modLines.FindIndex(l => l.Contains("PageGuidePopboxPresenter.Connect()"));
        int install = modLines.FindIndex(l => l.Contains("PageComposition.Install()"));
        bool initOk = init >= 0 && init < install && install < connect && connect < start && start < add && init < submit && submit < add
            && init < firstRemove && firstRemove < add && add < deinit;
        int CountCalls(string token) => modLines.Sum(l => l.Split(token).Length - 1);
        int early = modLines.IndexOf("PassiveSpeech.BeginStop();");
        int banner = modLines.IndexOf("BannerHold.Stop();");
        int finish = modLines.IndexOf("PassiveSpeech.Stop();");
        bool deinitOk = deinit >= 0 && deinit < early && early < lastRemove
            && modLines.Skip(deinit + 1).Take(early - deinit - 1).All(l => l == "" || l == "{")
            && lastRemove < banner && banner < stop && stop < finish
            && CountCalls("PassiveSpeech.BeginStop()") == 1 && CountCalls("PassiveSpeech.Stop()") == 1
            && CountCalls("BannerHold.Stop()") == 1;
        lines.Add($"卸载顺序（行号）：先停收 {early + 1}，退订 {lastRemove + 1}，停横幅 {banner + 1}，停引导 {stop + 1}，清理被动通道 {finish + 1}，通过 {deinitOk}");
        bool modOk = initOk && deinitOk && CountCalls("GuidePopboxSpeaker.OnAnnounce +=") == 1
            && CountCalls("GuidePopboxSpeaker.OnAnnounce -=") == 2
            && CountCalls("GuidePopboxSpeaker.Start()") == 1 && CountCalls("GuidePopboxSpeaker.Stop()") == 1
            && CountCalls("SpeechRouter.Submit(SpeechSource.GuidePopbox") == 1;
        ok &= modOk;
        lines.Add($"ModMain.cs 接线：初始化先摘再订 {initOk}，卸载退订后停止 {deinitOk}，"
            + $"订阅 {CountCalls("GuidePopboxSpeaker.OnAnnounce +=")} 处，退订 {CountCalls("GuidePopboxSpeaker.OnAnnounce -=")} 处，整体通过 {modOk}");

        var routerCode = File.ReadAllLines(routerPath)
            .Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal));
        int directNvda = routerCode.Count(l => l.Contains("NvdaDirect."));
        int routerDirectTolk = routerCode.Count(l => l.Contains("A11yTolk.Speak"));
        int passiveCall = routerCode.Count(l => l.Contains("PassiveSpeech.Announce("));
        bool routerOk = directNvda == 0 && routerDirectTolk == 0 && passiveCall >= 1;
        ok &= routerOk;
        lines.Add($"SpeechRouter.cs 直接 NvdaDirect 调用：{directNvda} 处（要求 0）；直接 A11yTolk.Speak：{routerDirectTolk} 处（要求 0）；PassiveSpeech.Announce 调用：{passiveCall} 处（要求至少 1）");

        return new GuardResult { Ok = ok, Lines = lines };
    }

    static CaseRun RunChildCase(string root, CaseDef def, string reportDir)
    {
        var run = new CaseRun { Def = def };
        string dotnet = GetDotnetPath();
        string dll = typeof(Program).Assembly.Location;
        var psi = new ProcessStartInfo
        {
            FileName = dotnet,
            WorkingDirectory = root,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add(dll);
        psi.ArgumentList.Add("--case");
        psi.ArgumentList.Add(def.Id.ToString());

        var sw = Stopwatch.StartNew();
        try
        {
            using var p = Process.Start(psi);
            if (p == null)
            {
                run.ExitCode = 4;
                run.CommandError = "无法启动子进程";
                return run;
            }
            var outTask = p.StandardOutput.ReadToEndAsync();
            var errTask = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(30000))
            {
                try { p.Kill(entireProcessTree: true); } catch { }
                run.ExitCode = 4;
                run.CommandError = "子进程超时 30000ms 并已终止";
            }
            else
            {
                p.WaitForExit();
                run.ExitCode = p.ExitCode;
            }
            run.StdOut = outTask.GetAwaiter().GetResult();
            run.StdErr = errTask.GetAwaiter().GetResult();
        }
        catch (Exception e)
        {
            run.ExitCode = 4;
            run.CommandError = e.GetType().Name + ": " + e.Message;
        }
        run.ElapsedMs = sw.ElapsedMilliseconds;
        run.Passed = run.ExitCode == 0;

        try
        {
            File.WriteAllText(
                Path.Combine(reportDir, $"case-{def.Id}.txt"),
                run.StdOut + (run.StdErr.Length == 0 ? "" : Environment.NewLine + "标准错误：" + Environment.NewLine + run.StdErr),
                new UTF8Encoding(false));
        }
        catch { }
        return run;
    }

    static string? FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, @"tools\GuideSpeechCheck\GuideSpeechCheck.csproj")))
                return dir.FullName;
            dir = dir.Parent;
        }
        return null;
    }

    static string GetDotnetPath()
    {
        string? process = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(process)
            && Path.GetFileNameWithoutExtension(process).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            return process;
        return "dotnet";
    }

    static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(stream));
    }
}
