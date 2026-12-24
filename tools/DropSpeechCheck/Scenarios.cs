using System.Reflection;
using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    // ── 第 1 组：普通掉落和重复通知 ──
    static void Case1()
    {
        CreateDropPanel();
        StartAll();
        Need(ConstValue("DropCoalesceMs") == 80, "掉落合并计时参数应为 80ms");
        Need(ConstValue("DropHoldGuardMs") == 20_000, "掉落 20 秒保险参数应为 20000ms");

        // 空面板：三路敲门都不应该产出播报。
        TriggerByWidget();
        PumpFor(150);
        Need(HistoryCallCount() == 0 && Of("tolk-receive").Count == 0, "空面板不应提交或播报");

        SetSmall(0, "龙胆", "×2");
        TriggerByWidget();
        TriggerByWidget();
        TriggerByWidget();
        WaitOrFail(() => HistoryCallCount() == 1, 3000, "同一份奖励提交一次");
        WaitOrFail(() => Of("tolk-receive").Count == 1, 3000, "同一份奖励播报一次");
        PumpFor(250);
        CheckSubmittedOnce();
        Need(Of("tolk-receive").Single().Text == "获得龙胆×2", "文本或数量格式不符");
        Need(!Of("tolk-receive").Single().Text.Contains("××", StringComparison.Ordinal), "数量出现重复乘号");
        Need(PendingDropCount() == 0, "提交后待念队列应已清空");
    }

    // ── 第 2 组：连续获得多件 ──
    static void Case2()
    {
        CreateDropPanel();
        StartAll();
        SetSmall(0, "龙胆", "×1");
        SetSmall(1, "人参", "×2");
        SetMiddle("灵蕴", 300);
        SetSpirit("精魄", 2);
        TriggerByProp();
        WaitOrFail(() => HistoryCallCount() == 1, 3000, "面板数据属性变化触发提交");
        WaitOrFail(() => Of("tolk-receive").Count == 1, 3000, "整批一起交给读屏");
        PumpFor(250);

        const string expected = "获得龙胆×1。获得人参×2。获得灵蕴×300。获得精魄×2";
        CheckSubmittedOnce();
        Need(Of("tolk-receive").Single().Text == expected, "整批内容、顺序、分隔符或数量不符");
        Need(PendingDropCount() == 0, "同批不能留待念片段");
    }

    static void Case3()
    {
        CreateDropPanel();
        StartAll();
        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        WaitOrFail(() => HistoryCallCount() == 1 && Of("tolk-receive").Count == 1, 3000, "前一批提交并播报");

        SetSmall(0, "人参", "×1");
        TriggerByWindow();
        WaitOrFail(() => HistoryCallCount() == 2 && Of("tolk-receive").Count == 2, 4000, "页面激活窗口触发下一批");
        PumpFor(250);
        var tolk = Of("tolk-receive");
        Need(tolk[0].Text == "获得龙胆×1", "前一批内容不符");
        Need(tolk[1].Text == "获得人参×1", "下一批被吞掉或被拆散");
        Need(HistoryCallCount() == 2, "下一批应只提交一次");
        if (_mode == RunMode.Migrated) Need(DropPublishCount() == 2, "两批应各自发布一次");
    }

    static void Case4()
    {
        CreateDropPanel();
        StartAll();
        SetSmall(0, "龙胆", "×2");
        TriggerByWidget();
        GSG.UIMgr!.Close(_panel!);
        PopupSpeaker.NotifyPageClosed(EnPageID.MDropMain);
        WaitOrFail(() => HistoryCallCount() == 1, 3000, "面板提前消失后补交");
        PumpFor(250);
        CheckSubmittedOnce();
        Need(Of("tolk-receive").Count == 1 && Of("tolk-receive").Single().Text == "获得龙胆×2",
            "面板提前消失后应整批只交一次");
    }

    // ── 第 3 组：同种物品再得 ──
    static void Case5()
    {
        CreateDropPanel();
        StartAll();
        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        WaitOrFail(() => HistoryCallCount() == 1, 3000, "第一次龙胆提交");

        HideSmall(0);
        SetSmall(1, "人参", "×1");
        TriggerByWidget();
        WaitOrFail(() => HistoryCallCount() == 2, 3000, "其他槽仍活动时提交下一批");

        // 槽 0 的旧键应已因“槽 0 隐藏且其他槽仍活动”被清掉；此时复用槽 0 仍应能再报。
        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        WaitOrFail(() => HistoryCallCount() == 3, 3000, "复用原槽再次获得龙胆");
        PumpFor(200);
        var tolk = Of("tolk-receive");
        Need(tolk.Count == 3, "应有三次播报");
        Need(tolk[0].Text == "获得龙胆×1" && tolk[1].Text == "获得人参×1" && tolk[2].Text == "获得龙胆×1",
            "同种物品再得的顺序或内容不符");
        Need(AnnouncedKeysSnapshot().Contains("s0|获得龙胆×1", StringComparison.Ordinal), "第三次仍应正常记下新槽位键");
    }

    static void Case6()
    {
        CreateDropPanel();
        StartAll();
        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        WaitOrFail(() => HistoryCallCount() == 1, 3000, "第一次龙胆提交");

        const string text = "获得龙胆×1";
        void CheckBatchCount(int count)
        {
            var expected = Enumerable.Repeat(text, count);
            Need(Of("history-call").Select(e => e.Text).SequenceEqual(expected),
                $"预期复查 Add {count} 次，实际 {HistoryCallCount()} 次，且每次都应为{text}");
            if (_mode == RunMode.Migrated)
                Need(Of("drop-publish").Select(e => e.Text).SequenceEqual(expected),
                    $"预期掉落事件 {count} 次，实际 {DropPublishCount()} 次，且文本应保持原样");
            var received = Of("tolk-receive");
            Need(received.Select(e => e.Text).SequenceEqual(expected) && received.All(e => e.Interrupt),
                $"预期 Tolk 收到 {count} 次完整的{text}，实际 {received.Count} 次，均应允许打断");
            Need(Of("direct-enter").Count == 0, "备用通道场景不应再走直连");
        }
        CheckBatchCount(1);
        // 仅通过面板状态和正式入口触发，不能在测试中清理防重键。
        HideSmall(0);
        HideSmall(1);
        TriggerByWidget();
        PumpFor(200);
        Sim.Record("drop-keys", channel: "Panel", detail: "全空后=" + AnnouncedKeysSnapshot());
        CheckBatchCount(1);

        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        TriggerByWidget();   // 同一份新奖励再次通知也只能念一次
        PumpFor(500);
        Sim.Record("drop-keys", channel: "Panel", detail: "复用后=" + AnnouncedKeysSnapshot());
        CheckBatchCount(2);
    }

    // ── 第 4 组：页面挡住 ──
    static void Case7()
    {
        CreateDropPanel();
        AddBannerPage();
        StartAll();
        SetSmall(0, "龙胆", "×2");
        TriggerByWidget();
        PumpFor(300);
        Need(PendingDropCount() == 1, "教学横幅在屏时应仍留在页面层待念队列");
        Need(HistoryCallCount() == 0, "教学横幅在屏时整批尚未提交");
        Need(PendingDropCount() == 1, "待念内容不能丢失");

        RemoveBannerPage();
        PopupSpeaker.NotifyPageClosed(EnPageID.GuideNormal);
        WaitOrFail(() => HistoryCallCount() == 1, 3000, "横幅消失后补交");
        PumpFor(250);
        CheckSubmittedOnce();
        Need(Of("tolk-receive").Count == 1 && Of("tolk-receive").Single().Text == "获得龙胆×2",
            "横幅关闭后应整批只交一次");
    }

    static void Case8()
    {
        CreateDropPanel();
        AddBannerPage();
        StartAll();
        SetSmall(0, "龙胆", "×2");
        TriggerByWidget();
        Need(DropTimerExists("_dropGuardTimer"), "入队时应创建 20 秒一次性保险计时器");
        Need(DropTimerExists("_dropCoalesceTimer"), "入队时应创建 80ms 合并计时器");
        Need(ConstValue("DropHoldGuardMs") == 20_000, "20 秒保险参数不符");
        Need(ConstValue("DropCoalesceMs") == 80, "80ms 合并参数不符");

        WaitOrFail(() => HistoryCallCount() == 1
                         && Of("log").Any(e => e.Detail.Contains("掉落攒稿压了", StringComparison.Ordinal)
                                              && e.Detail.Contains("先念", StringComparison.Ordinal)),
            22_000, "20 秒保险到点提交并留警告");
        Need(GSG.UIMgr!.GetAllShowingPage()!.Any(p => p.PageID == (int)EnPageID.GuideNormal),
            "保险到点时教学横幅仍在屏上");
        WaitOrFail(() => Of("tolk-receive").Count == 1, 3000, "保险到点整批播报");

        RemoveBannerPage();
        PopupSpeaker.NotifyPageClosed(EnPageID.GuideNormal);
        PumpFor(300);
        Need(HistoryCallCount() == 1, "随后关闭页面不得重复提交");
        if (_mode == RunMode.Migrated) Need(DropPublishCount() == 1, "随后关闭页面不得重复发布");
        Need(Of("tolk-receive").Count == 1, "随后关闭页面不得重复播报");
    }

    // ── 第 5 组：击败横幅 ──
    static void Case9()
    {
        CreateDropPanel();
        StartAll();
        MakeDirectAvailable();

        const string banner = "已击败测试横幅";
        var entered = Sim.NewGate();
        var release = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == banner)
            {
                entered.Set();
                if (!release.Wait(30000)) throw new TimeoutException("横幅直连未放行");
            }
            return new DirectReply();
        };

        BannerHold.SpeakBanner(banner);
        Need(entered.Wait(3000), "横幅没有进入直连");
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == banner), 3000, "横幅开始直连");

        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        WaitOrFail(() => HistoryCallCount() == 1 && PassiveQueueCount() == 1, 3000, "掉落已提交并进入被动队列");
        PassiveSpeech.Announce("无关被动消息");
        WaitOrFail(() => PassiveQueueCount() == 2, 3000, "无关消息进入被动队列");
        Need(PendingDropCount() == 0, "掉落应已离开页面层");

        PumpFor(200);
        Need(Of("direct-enter").Count == 1, "横幅占用期间不得提前播放掉落或无关消息");
        Need(Of("tolk-receive").Count == 0, "横幅占用期间不得转交 Tolk");

        release.Set();
        WaitOrFail(() => Of("direct-result").Count == 3 && PassiveQueueCount() == 0, 4000, "横幅正常放行后依次播完");
        var enters = Of("direct-enter");
        Need(enters.Count == 3, "正常放行后应共直连三条");
        Need(enters[0].Text == banner && enters[1].Text == "获得龙胆×1" && enters[2].Text == "无关被动消息",
            "放行顺序应为横幅、掉落、无关被动消息");
        CheckSubmittedOnce();
    }

    static void Case10()
    {
        CreateDropPanel();
        AddBannerPage();
        StartAll();
        MakeDirectAvailable();

        // 故意让横幅自估很长，保证它的 15 秒护栏不会抢在页面层的 20 秒保险之前放行，
        // 这样 20 秒保险触发时下层 BannerHold 一定仍占着。
        var banner = "已击败" + new string('测', 140);
        var entered = Sim.NewGate();
        var release = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == banner)
            {
                entered.Set();
                if (!release.Wait(30000)) throw new TimeoutException("横幅直连未放行");
            }
            return new DirectReply();
        };
        BannerHold.SpeakBanner(banner);
        Need(entered.Wait(3000), "横幅没有进入直连");
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == banner), 3000, "横幅开始直连");

        SetSmall(0, "龙胆", "×2");
        TriggerByWidget();
        WaitOrFail(() => PendingDropCount() == 1, 3000, "掉落留在页面层");
        Need(HistoryCallCount() == 0, "页面层等待时尚未提交");

        WaitOrFail(() => HistoryCallCount() == 1 && Of("tolk-receive").Count == 0, 22_000,
            "20 秒保险提交但下层仍占用");
        Need(Of("direct-enter").Count == 1, "下层 BannerHold 仍占用时不得提前出声");
        Need(PassiveQueueCount() == 1, "保险提交后应压在被动队列，而不是抢在横幅前");

        UnloadAll();
        release.Set();
        WaitOrFail(() => Of("direct-result").Any(e => e.Text == banner), 3000, "被中止的横幅直连最终返回");
        PumpFor(250);
        Need(Of("direct-enter").Count == 1, "卸载取代放行后掉落不得直连");
        Need(Of("tolk-receive").Count == 0, "卸载取代放行后掉落不得转交 Tolk");
        Need(PassiveQueueCount() == 0, "卸载后旧被动队列应已清空");
    }

    // ── 第 6 组：设置静音 ──
    static void Case11()
    {
        CreateDropPanel();
        StartAll();
        A11yTolk.Suppressed = true;
        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        WaitOrFail(() => HistoryCallCount() == 1, 3000, "静音时仍记录整批提交");
        WaitOrFail(() => Of("tolk-suppressed").Count == 1, 3000, "静音闸挡下并留痕");
        Need(Of("direct-enter").Count == 0 && Of("tolk-receive").Count == 0, "静音时不得出声");

        A11yTolk.Suppressed = false;
        PumpFor(250);
        Need(Of("direct-enter").Count == 0 && Of("tolk-receive").Count == 0, "关菜单后不得补念已丢弃的旧句");

        SetSmall(1, "人参", "×1");
        TriggerByWidget();
        WaitOrFail(() => Of("tolk-receive").Count == 1, 3000, "解静音后新消息仍能播");
        Need(HistoryCallCount() == 2, "新消息应单独记录");
        Need(Of("tolk-receive").Single().Text == "获得人参×1", "新消息内容不符");
    }

    static void Case12()
    {
        CreateDropPanel();
        StartAll();
        MakeDirectAvailable();

        const string banner = "已击败测试横幅";
        var entered = Sim.NewGate();
        var release = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == banner)
            {
                entered.Set();
                if (!release.Wait(8000)) throw new TimeoutException("横幅直连未放行");
            }
            return new DirectReply();
        };
        BannerHold.SpeakBanner(banner);
        Need(entered.Wait(3000), "横幅没有进入直连");

        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        WaitOrFail(() => HistoryCallCount() == 1 && PassiveQueueCount() == 1, 3000, "掉落进入被动队列");
        A11yTolk.Suppressed = true;
        release.Set();
        WaitOrFail(() => Of("direct-result").Any(e => e.Text == banner) && PassiveQueueCount() == 0, 3000,
            "横幅放行后被动队列被取出");
        PumpFor(250);
        Need(Of("direct-enter").Count == 1, "已入队掉落在开口前被静音，不得直连");
        Need(!Of("direct-enter").Any(e => e.Text == "获得龙胆×1"), "旧掉落不得出声");
        Need(Of("tolk-receive").Count == 0, "已入队旧掉落不得转交 Tolk 补念");

        A11yTolk.Suppressed = false;
        PumpFor(250);
        Need(Of("direct-enter").Count == 1 && Of("tolk-receive").Count == 0, "关菜单后不得补念已丢弃的旧句");
        PassiveSpeech.Announce("静音后的新消息");
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == "静音后的新消息"), 3000, "解静音后新消息仍能播");
    }

    static void Case13()
    {
        CreateDropPanel();
        AddBannerPage();
        StartAll();
        A11yTolk.Suppressed = true;
        SetSmall(0, "龙胆", "×2");
        TriggerByWidget();
        PumpFor(300);
        Need(HistoryCallCount() == 0 && DropPublishCount() == 0, "页面层等待时尚未提交，不应发事件");
        Need(PendingDropCount() == 1, "页面层等待内容应仍在");

        A11yTolk.Suppressed = false;
        PumpFor(300);
        Need(HistoryCallCount() == 0 && DropPublishCount() == 0, "横幅仍在时不能因解静音而提交");

        RemoveBannerPage();
        PopupSpeaker.NotifyPageClosed(EnPageID.GuideNormal);
        WaitOrFail(() => HistoryCallCount() == 1, 3000, "关页后才提交");
        PumpFor(200);
        CheckSubmittedOnce();
        Need(Of("tolk-receive").Count == 1, "关页后整批播报一次");
    }

    // ── 第 7 组：快速按键与主动打断 ──
    static void Case14()
    {
        CreateDropPanel();
        StartAll();
        MakeDirectAvailable();
        const string dropText = "获得龙胆×1";
        var entered = Sim.NewGate();
        var release = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == dropText)
            {
                entered.Set();
                if (!release.Wait(8000)) throw new TimeoutException("被动句未放行");
            }
            return new DirectReply();
        };
        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        WaitOrFail(() => HistoryCallCount() == 1 && Of("direct-enter").Any(e => e.Text == dropText),
            3000, "被动掉落已占麦");

        A11yTolk.Suppressed = true;   // 模拟 F3 设置菜单打开
        var options = new[] { "设置项：音频", "设置项：音量", "设置项：主音量" };
        foreach (var option in options)
        {
            Sim.Record("key", text: option, channel: "Input");
            // 与 SettingsMenu.Speak 当前源码相同的三个实参；本工具不执行真实设置菜单输入逻辑。
            A11yTolk.Speak(option, interrupt: true, bypassSuppress: true);
        }
        var receives = Of("tolk-receive");
        Need(!Of("direct-result").Any(e => e.Text == dropText), "末项交付前被动句已结束，未覆盖占用时的按键反馈");
        Need(receives.Count == 3, "三个菜单选项都应立即进入主动通道");
        Need(receives.Select(e => e.Text).SequenceEqual(options), "菜单焦点顺序应保持不变");
        Need(Of("direct-enter").Count == 1, "末项不得等待被动队列清空");

        release.Set();
        WaitOrFail(() => Of("direct-result").Any(e => e.Text == dropText) && PassiveQueueCount() == 0,
            3000, "被动句随后正常完成");
        Need(Of("tolk-receive").Count == 3, "被动句完成后不得补发菜单文字");
    }

    static void Case15()
    {
        CreateDropPanel();
        StartAll();
        MakeDirectAvailable();
        const string dropText = "获得龙胆×1";
        const string keyText = "玩家按键打断";
        var entered = Sim.NewGate();
        var release = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == dropText)
            {
                entered.Set();
                if (!release.Wait(8000)) throw new TimeoutException("被动句未放行");
                return new DirectReply { Result = NvdaDirect.SpeakResult.NoMark };
            }
            return new DirectReply();
        };
        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        WaitOrFail(() => HistoryCallCount() == 1 && Of("direct-enter").Any(e => e.Text == dropText),
            3000, "掉落已占麦");

        A11yTolk.Speak(keyText, interrupt: true);
        PassiveSpeech.Announce("后续消息");
        WaitOrFail(() => PassiveQueueCount() == 1, 3000, "后续消息已排队");
        release.Set();
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == "后续消息"), 3000, "后续消息继续播报");
        WaitOrFail(() => Of("direct-result").Count == 2 && PassiveQueueCount() == 0, 3000, "两条直连都完成");
        PumpFor(250);

        Need(Of("direct-enter").Count(e => e.Text == dropText) == 1, "被玩家打断的掉落不得重播");
        Need(Of("tolk-receive").Count == 1 && Of("tolk-receive").Single().Text == keyText,
            "玩家按键应立即出声，掉落不得转 Tolk 补播");
        Need(HistoryCallCount() == 1, "被动掉落只记一次复查");
    }

    // ── 第 8 组：读屏兼容 ──
    static void Case16()
    {
        CreateDropPanel();
        StartAll();
        MakeDirectAvailable();
        SetSmall(0, "龙胆", "×1");
        SetSmall(1, "人参", "×2");
        TriggerByWidget();
        WaitOrFail(() => Of("direct-result").Count == 1, 3000, "直连完成");
        PumpFor(200);
        CheckSubmittedOnce();
        Need(Of("direct-enter").Count == 1, "整批应只直连一次");
        Need(Of("direct-enter").Single().Text == "获得龙胆×1。获得人参×2", "直连文本不符");
        Need(Of("tolk-receive").Count == 0, "直连正常时不得重复走 Tolk");
    }

    static void Case17()
    {
        CreateDropPanel();
        StartAll();
        SetSmall(0, "龙胆", "×2");
        TriggerByWidget();
        WaitOrFail(() => Of("tolk-receive").Count == 1, 3000, "回退 Tolk 播报");
        PumpFor(200);
        CheckSubmittedOnce();
        Need(Of("direct-enter").Count == 0, "直连不可用时不应调用直连");
        Need(Of("tolk-receive").Single().Text == "获得龙胆×2", "Tolk 文本不符或重复");
    }

    static void Case18()
    {
        CreateDropPanel();
        StartAll();
        MakeDirectAvailable();
        const string dropText = "获得龙胆×1。获得人参×2";
        var entered = Sim.NewGate();
        var release = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == dropText)
            {
                entered.Set();
                if (!release.Wait(8000)) throw new TimeoutException("失败句未放行");
                return new DirectReply { Result = NvdaDirect.SpeakResult.Failed, ErrorCode = 1717 };
            }
            return new DirectReply();
        };
        SetSmall(0, "龙胆", "×1");
        SetSmall(1, "人参", "×2");
        TriggerByWidget();
        WaitOrFail(() => HistoryCallCount() == 1 && Of("direct-enter").Any(e => e.Text == dropText),
            3000, "直连已开始");

        PassiveSpeech.Announce("后续一");
        PassiveSpeech.Announce("后续二");
        WaitOrFail(() => PassiveQueueCount() == 2, 3000, "后续两条已排队");
        release.Set();
        WaitOrFail(() => Of("tolk-receive").Count == 2, 3000, "失败句和剩余队列回退 Tolk");
        PumpFor(250);

        var tolk = Of("tolk-receive");
        Need(tolk[0].Text == dropText, "失败句应保持整句");
        Need(tolk[1].Text == "后续一。后续二", "剩余队列应按原顺序合并");
        Need(tolk.Count(e => e.Text == dropText) == 1, "失败句不得重复");
        Need(tolk.Count(e => e.Text == "后续一。后续二") == 1, "剩余合并不得重复");
        Need(Of("direct-enter").Count == 1, "失败后剩余队列不得再走直连");
        Need(HistoryCallCount() == 1, "掉落复查记录仍只一次");
    }

    // ── 第 9 组：接线和卸载 ──
    static void Case19()
    {
        CreateDropPanel();
        StartAll();
        WireLikeModMain();   // 在 StartAll 的首次接线后再接一次
        var ev = typeof(PopupSpeaker).GetEvent("OnDropAnnounce", BindingFlags.Public | BindingFlags.Static);
        if (ev != null)
        {
            var field = typeof(PopupSpeaker).GetField("OnDropAnnounce", BindingFlags.NonPublic | BindingFlags.Static);
            var handler = field?.GetValue(null) as Delegate;
            Need(handler?.GetInvocationList().Length == 1, "重复初始化后同一处理函数应只订阅一次");
        }
        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        WaitOrFail(() => HistoryCallCount() == 1 && Of("tolk-receive").Count == 1, 3000, "重复接线后只播一次");
        PumpFor(200);
        CheckSubmittedOnce();
    }

    static void Case20()
    {
        CreateDropPanel();
        StartAll();
        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        WaitNoPump(() => FThreading.PendingCount > 0, 3000, "80ms 合并回调已投递到游戏线程");
        Need(HistoryCallCount() == 0, "合并回调尚未执行时不应已经提交");

        UnloadAll();
        FThreading.PumpAll();
        PumpFor(200);
        Need(HistoryCallCount() == 0, "卸载后合并回调不得再提交");
        if (_mode == RunMode.Migrated) Need(DropPublishCount() == 0, "卸载后不得发布掉落事件");
        Need(Of("direct-enter").Count == 0 && Of("tolk-receive").Count == 0, "卸载后旧内容不得出声");
    }

    static void Case21()
    {
        CreateDropPanel();
        StartAll();
        MakeDirectAvailable();
        const string banner = "已击败测试横幅";
        var entered = Sim.NewGate();
        var release = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == banner)
            {
                entered.Set();
                if (!release.Wait(8000)) throw new TimeoutException("横幅直连未放行");
            }
            return new DirectReply();
        };
        BannerHold.SpeakBanner(banner);
        Need(entered.Wait(3000), "横幅没有进入直连");

        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        WaitOrFail(() => HistoryCallCount() == 1 && PassiveQueueCount() == 1, 3000, "掉落已进入被动队列");
        UnloadAll();
        release.Set();
        WaitOrFail(() => Of("direct-result").Any(e => e.Text == banner), 3000, "横幅直连最终返回");
        FThreading.PumpAll();
        PumpFor(250);
        Need(Of("direct-enter").Count == 1, "卸载后旧掉落不得直连");
        Need(Of("tolk-receive").Count == 0, "卸载后旧掉落不得转交 Tolk");
        Need(PassiveQueueCount() == 0, "卸载后被动队列应清空");
    }

    static void Case22()
    {
        CreateDropPanel();
        StartAll();
        MakeDirectAvailable();
        const string dropText = "获得龙胆×1";
        var entered = Sim.NewGate();
        var release = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == dropText)
            {
                entered.Set();
                if (!release.Wait(8000)) throw new TimeoutException("1717 失败句未放行");
                return new DirectReply { Result = NvdaDirect.SpeakResult.Failed, ErrorCode = 1717 };
            }
            return new DirectReply();
        };
        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        WaitOrFail(() => HistoryCallCount() == 1 && Of("direct-enter").Any(e => e.Text == dropText),
            3000, "1717 失败句进入直连");
        release.Set();
        WaitNoPump(() => FThreading.PendingCount > 0, 3000, "1717 备用回调已投递到游戏线程");
        Need(HistoryCallCount() == 1, "提交仍应留下复查记录");

        UnloadAll();
        FThreading.PumpAll();
        PumpFor(250);
        Need(Of("tolk-receive").Count == 0, "卸载后已投递 Tolk 备用回调不得出声");
        Need(Of("direct-enter").Count == 1, "直连失败只应尝试一次");
    }

    static void Case23()
    {
        // 本场景由父进程另起独立进程运行，静态队列、计时器和读屏替身都是新的。
        CreateDropPanel();
        StartAll();
        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        WaitOrFail(() => Of("tolk-receive").Count == 1, 3000, "新进程新会话正常播报");
        PumpFor(200);
        CheckSubmittedOnce();
        Need(Of("tolk-receive").Single().Text == "获得龙胆×1", "新会话文本不符");
    }

    // ── 第 10 组：同种物品再次获得漏报专项整改 ──
    static void Case24()
    {
        CreateDropPanel();
        StartAll();
        const string text = "获得龙胆×1";
        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        WaitDelivered(1, false, "第一次 HideComplete 前获得龙胆");

        HideSmall(0, "HideComplete");
        TriggerByWidget();
        PumpFor(250);
        Need(HistoryCallCount() == 1, "确认退场但尚未重新获得时不得新增提交");

        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        TriggerByWidget();
        WaitDelivered(2, false, "HideComplete 后复用原槽再次获得龙胆");
        CheckBatches(new[] { text, text }, false);
        Need(AnnouncedKeysSnapshot().Contains("s0|获得龙胆×1", StringComparison.Ordinal),
            "复用后应重新记下槽位键");
    }

    static void Case25()
    {
        CreateDropPanel();
        StartAll();
        const string text = "获得龙胆×1";
        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        WaitDelivered(1, false, "第一次 Min 前获得龙胆");

        HideSmall(0, "Min");
        TriggerByWidget();
        PumpFor(250);
        Need(HistoryCallCount() == 1, "确认 Min 退场后不得新增提交");

        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        WaitDelivered(2, false, "Min 后复用原槽再次获得龙胆");
        CheckBatches(new[] { text, text }, false);
    }

    static void Case26()
    {
        CreateDropPanel();
        StartAll();
        const string text = "获得龙胆×1";
        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        TriggerByWidget();
        TriggerByWidget();
        WaitDelivered(1, false, "同一份龙胆多次通知只提交一次");
        CheckBatches(new[] { text }, false);

        HideSmall(0);
        TriggerByWidget();
        TriggerByWidget();
        TriggerByWidget();
        PumpFor(250);
        CheckBatches(new[] { text }, false);

        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        TriggerByWidget();
        TriggerByWidget();
        WaitDelivered(2, false, "连续空通知后再次获得龙胆仍能播报");
        CheckBatches(new[] { text, text }, false);
    }

    static void Case27()
    {
        CreateDropPanel();
        StartAll();
        const string first = "获得龙胆×1。获得人参×1";
        const string dragon = "获得龙胆×1";
        const string ginseng = "获得人参×1";
        SetSmall(0, "龙胆", "×1");
        SetSmall(1, "人参", "×1");
        TriggerByWidget();
        WaitDelivered(1, false, "两槽首次获得");

        // 只有槽 0 明确退场，槽 1 仍活动。不能把槽 1 的防重记录一起清掉。
        HideSmall(0);
        TriggerByWidget();
        PumpFor(250);
        CheckBatches(new[] { first }, false);

        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        WaitDelivered(2, false, "其他槽仍活动时复用槽 0");
        CheckBatches(new[] { first, dragon }, false);

        HideSmall(1);
        TriggerByWidget();
        PumpFor(250);
        SetSmall(1, "人参", "×1");
        TriggerByWidget();
        WaitDelivered(3, false, "槽 1 明确退场后复用");
        CheckBatches(new[] { first, dragon, ginseng }, false);
    }

    static void Case28()
    {
        CreateDropPanel();
        StartAll();
        const string text = "获得灵蕴×300";
        SetMiddle("灵蕴", 300);
        TriggerByWidget();
        WaitDelivered(1, false, "第一次灵蕴获得");

        SetMiddleState("Min");
        TriggerByWidget();
        PumpFor(250);
        SetMiddle("灵蕴", 300);
        TriggerByWidget();
        WaitDelivered(2, false, "中件 Min 后再次获得灵蕴");
        CheckBatches(new[] { text, text }, false);

        SetMiddleState("HideComplete");
        TriggerByWidget();
        PumpFor(250);
        SetMiddle("灵蕴", 300);
        TriggerByWidget();
        WaitDelivered(3, false, "中件 HideComplete 后再次获得灵蕴");
        CheckBatches(new[] { text, text, text }, false);
    }

    static void Case29()
    {
        CreateDropPanel();
        StartAll();
        const string text = "获得精魄×2";
        SetSpirit("精魄", 2);
        TriggerByWidget();
        WaitDelivered(1, false, "第一次精魄获得");

        SetSpiritId(0);
        TriggerByWidget();
        PumpFor(250);
        Need(HistoryCallCount() == 1, "精魄 ID 明确复位 0 但尚未重新获得时不得提交");

        SetSpirit("精魄", 2);
        TriggerByWidget();
        WaitDelivered(2, false, "CurItemID 复位 0 后再次获得精魄");
        CheckBatches(new[] { text, text }, false);
    }

    static void Case30()
    {
        CreateDropPanel();
        StartAll();
        const string dragon = "获得龙胆×1";
        const string ginseng = "获得人参×1";
        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        WaitDelivered(1, false, "第一次龙胆获得");

        // Show → 空字符串 → Show：没有明确退场证据，旧键必须保留，恢复后不能重播。
        SetSmallState(0, "", false);
        TriggerByWidget();
        PumpFor(250);
        CheckBatches(new[] { dragon }, false);
        SetSmallState(0, "Show", true);
        TriggerByWidget();
        PumpFor(300);
        CheckBatches(new[] { dragon }, false);

        // 另一个槽仍活动时，空状态同样不能把槽 0 的旧键清掉。
        SetSmallState(0, "", false);
        SetSmall(1, "人参", "×1");
        TriggerByWidget();
        WaitDelivered(2, false, "槽 1 活动时提交人参");
        CheckBatches(new[] { dragon, ginseng }, false);

        HideSmall(1);
        SetSmallState(0, "Show", true);
        TriggerByWidget();
        PumpFor(300);
        CheckBatches(new[] { dragon, ginseng }, false);
        Need(AnnouncedKeysSnapshot().Contains("s0|获得龙胆×1", StringComparison.Ordinal),
            "小件暂时读空恢复后，原槽防重键应仍在");
    }

    static void Case31()
    {
        CreateDropPanel();
        StartAll();
        const string spirit = "获得灵蕴×300";
        const string ginseng = "获得人参×1";
        SetMiddle("灵蕴", 300);
        TriggerByWidget();
        WaitDelivered(1, false, "第一次灵蕴获得");

        // 对象暂时缺失也不是“明确退场”，不能因此清键；恢复后同份灵蕴不能重播。
        _panel!.DropMiddleItem = null;
        TriggerByWidget();
        PumpFor(250);
        CheckBatches(new[] { spirit }, false);
        SetMiddle("灵蕴", 300);
        TriggerByWidget();
        PumpFor(300);
        CheckBatches(new[] { spirit }, false);

        SetMiddleState(null);
        TriggerByWidget();
        PumpFor(250);
        CheckBatches(new[] { spirit }, false);
        SetMiddleState("Show");
        TriggerByWidget();
        PumpFor(300);
        CheckBatches(new[] { spirit }, false);

        SetMiddleState(null);
        SetSmall(0, "人参", "×1");
        TriggerByWidget();
        WaitDelivered(2, false, "槽 0 活动时提交人参");
        CheckBatches(new[] { spirit, ginseng }, false);

        HideSmall(0);
        SetMiddleState("Show");
        TriggerByWidget();
        PumpFor(300);
        CheckBatches(new[] { spirit, ginseng }, false);
        Need(AnnouncedKeysSnapshot().Contains("mid|获得灵蕴×300", StringComparison.Ordinal),
            "中件暂时读空恢复后，原防重键应仍在");
    }

    static void Case32()
    {
        CreateDropPanel();
        StartAll();
        const string spirit = "获得精魄×2";
        const string ginseng = "获得人参×1";
        SetSpirit("精魄", 2);
        TriggerByWidget();
        WaitDelivered(1, false, "第一次精魄获得");

        // CurItemID 读取失败不能等同于明确读到 0；先让另一个槽活动，强制走到活动抓取路径。
        SetSpiritUnreadable();
        SetSmall(0, "人参", "×1");
        TriggerByWidget();
        WaitDelivered(2, false, "精魄读取失败期间提交人参");
        CheckBatches(new[] { spirit, ginseng }, false);

        HideSmall(0);
        SetSpirit("精魄", 2);
        TriggerByWidget();
        PumpFor(300);
        CheckBatches(new[] { spirit, ginseng }, false);
        Need(AnnouncedKeysSnapshot().Contains("spirit|获得精魄×2", StringComparison.Ordinal),
            "精魄 ID 读取失败恢复后，原防重键应仍在");

        // 明确读到 CurItemID==0，才允许清键并接受同一 ID 的下一份精魄。
        SetSpiritId(0);
        TriggerByWidget();
        PumpFor(250);
        SetSpirit("精魄", 2);
        TriggerByWidget();
        WaitDelivered(3, false, "CurItemID 明确读到 0 后再次获得精魄");
        CheckBatches(new[] { spirit, ginseng, spirit }, false);
    }

    static void Case33()
    {
        CreateDropPanel();
        StartAll();
        const string dragon = "获得龙胆×1";
        const string ginseng = "获得人参×1";

        // 列表中间有空元素时，后续槽位仍必须按真实下标编号。
        ClearSmallSlot(0);
        SetSmall(1, "龙胆", "×1");
        TriggerByWidget();
        WaitDelivered(1, false, "空槽位后的槽 1 首次获得");
        CheckBatches(new[] { dragon }, false);
        var keys = AnnouncedKeysSnapshot();
        Need(keys.Contains("s1|获得龙胆×1", StringComparison.Ordinal), "槽 1 应按真实下标记为 s1");
        Need(!keys.Contains("s0|获得龙胆×1", StringComparison.Ordinal), "空槽位不能让槽 1 错记为 s0");

        HideSmall(1);
        TriggerByWidget();
        PumpFor(250);
        SetSmall(1, "龙胆", "×1");
        TriggerByWidget();
        WaitDelivered(2, false, "空槽位存在时复用槽 1");
        CheckBatches(new[] { dragon, dragon }, false);

        ClearSmallSlot(1);
        ReplaceSmallSlot(0, "人参", "×1", "Show", true);
        TriggerByWidget();
        WaitDelivered(3, false, "槽 1 置空后槽 0 获得人参");
        CheckBatches(new[] { dragon, dragon, ginseng }, false);

        // 无效控件不能被当成明确退场，不能盲目清掉它的旧键。
        SetSmallInvalid(0, true);
        TriggerByWidget();
        PumpFor(250);
        CheckBatches(new[] { dragon, dragon, ginseng }, false);
        SetSmallInvalid(0, false);
        TriggerByWidget();
        PumpFor(300);
        CheckBatches(new[] { dragon, dragon, ginseng }, false);
        Need(AnnouncedKeysSnapshot().Contains("s0|获得人参×1", StringComparison.Ordinal),
            "无效控件恢复后，原防重键应仍在");

        // 页面暂时不在显示列表且实例缓存为空：读取路径应安全返回，不能盲目清键。
        DetachDropPage();
        TriggerByWidget();
        PumpFor(250);
        CheckBatches(new[] { dragon, dragon, ginseng }, false);
        Need(AnnouncedKeysSnapshot().Contains("s0|获得人参×1", StringComparison.Ordinal),
            "页面暂时缺失时不得清掉旧防重键");
        ReattachDropPage();
        TriggerByWidget();
        PumpFor(300);
        CheckBatches(new[] { dragon, dragon, ginseng }, false);
    }

    static void Case34()
    {
        CreateDropPanel();
        AddBannerPage();
        StartAll();
        const string one = "获得龙胆×1";
        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        PumpFor(300);
        Need(PendingDropCount() == 1, "横幅挡住时第一份应留在页面层");
        Need(HistoryCallCount() == 0, "横幅挡住时尚未提交");
        if (_mode == RunMode.Migrated) Need(DropPublishCount() == 0, "横幅挡住时不得发布");

        // 两份奖励之间明确全空：第一份仍在待念队列，第二份不能被误判为重复。
        HideSmall(0);
        TriggerByWidget();
        PumpFor(250);
        Need(PendingDropCount() == 1, "确认全空不能清掉第一份待念内容");
        Need(HistoryCallCount() == 0, "横幅仍在时不得提交");
        if (_mode == RunMode.Migrated) Need(DropPublishCount() == 0, "横幅仍在时不得发布");

        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        TriggerByWidget();
        PumpFor(250);
        Need(PendingDropCount() == 2, "第二份相同奖励必须进入待念队列");
        Need(HistoryCallCount() == 0, "横幅仍在时不得提前提交第二份");
        if (_mode == RunMode.Migrated) Need(DropPublishCount() == 0, "横幅仍在时不得提前发布第二份");

        RemoveBannerPage();
        PopupSpeaker.NotifyPageClosed(EnPageID.GuideNormal);
        WaitDelivered(1, false, "横幅关闭后整批交付两份相同奖励");
        CheckBatches(new[] { one + "。" + one }, false);
        Need(PendingDropCount() == 0, "整批交付后页面层待念队列应清空");
    }

    static void Case35()
    {
        CreateDropPanel();
        StartAll();
        MakeDirectAvailable();
        const string text = "获得龙胆×1";
        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        WaitDelivered(1, true, "直连第一次获得龙胆");

        HideSmall(0);
        TriggerByWidget();
        PumpFor(250);
        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        TriggerByWidget();
        WaitDelivered(2, true, "直连第二次获得龙胆");
        CheckBatches(new[] { text, text }, true);
    }

    static void Case36()
    {
        CreateDropPanel();
        StartAll();
        const string text = "获得龙胆×1";
        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        WaitDelivered(1, false, "Tolk 第一次获得龙胆");

        HideSmall(0);
        TriggerByWidget();
        PumpFor(250);
        SetSmall(0, "龙胆", "×1");
        TriggerByWidget();
        TriggerByWidget();
        WaitDelivered(2, false, "Tolk 第二次获得龙胆");
        CheckBatches(new[] { text, text }, false);
    }

    // 同一份奖励只在第一次有有效内容。中间让控件失效，模拟留在托管对象里的旧字段。
    // 走数据属性变化和部件写完两个入口，绝不直接操作防重集合。
    static void CheckInvalidRewardWidget(bool spirit, bool otherActive, bool staleAmount)
    {
        CreateDropPanel();
        StartAll();
        bool direct = otherActive;
        if (direct) MakeDirectAvailable();
        string text = spirit ? "获得精魄×2" : "获得灵蕴×300";
        void ShowValid()
        {
            if (spirit) SetSpirit("精魄", 2);
            else SetMiddle("灵蕴", 300);
            TriggerByWidget();
        }

        ShowValid();
        WaitDelivered(1, direct, "首次有效奖励");
        CheckBatches(new[] { text }, direct);

        if (spirit)
        {
            var item = (DropSpiritWidget)_panel!.SpiritItem!;
            item.Invalid = true;
            if (staleAmount) item.AllIncreaseNum = 77;
            else item.CurItemID = 0;
            Sim.Record("panel-input", channel: "Panel",
                detail: $"精魄失效 ID={item.CurItemID} 数量={item.AllIncreaseNum}");
        }
        else
        {
            var item = (DropMiddleWidget)_panel!.DropMiddleItem!;
            item.Invalid = true;
            if (staleAmount) item.CurItemData.num_ = 999;
            else item.ShowState = "HideComplete";
            Sim.Record("panel-input", channel: "Panel",
                detail: $"中件失效 状态={item.ShowState} 数量={item.CurItemData.num_}");
        }
        if (otherActive) SetSmall(1, "人参", "×1");
        TriggerByProp();
        if (otherActive) WaitDelivered(2, direct, "人参应正常直连");
        else PumpFor(300);
        Sim.Record("drop-keys", channel: "Panel", detail: "失效期间=" + AnnouncedKeysSnapshot());
        string[] expected = otherActive ? new[] { text, "获得人参×1" } : new[] { text };
        CheckBatches(expected, direct);

        ShowValid();
        TriggerByWidget();
        PumpFor(300);
        CheckBatches(expected, direct);

        // 同样的结束状态来自有效控件时，下一份必须播出。防止通过彻底禁止清键来过关。
        if (spirit) SetSpiritId(0);
        else SetMiddleState("HideComplete");
        TriggerByProp();
        PumpFor(150);
        CheckBatches(expected, direct);
        ShowValid();
        WaitDelivered(expected.Length + 1, direct, "有效控件确认退场后的新奖励");
        CheckBatches(expected.Append(text).ToArray(), direct);
    }
}
