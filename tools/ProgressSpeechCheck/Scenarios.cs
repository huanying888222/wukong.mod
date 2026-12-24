using System.Diagnostics;
using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    static void NeedProgressPipeline(string[] expected)
    {
        Need(TextsOf("history-call").SequenceEqual(expected),
            $"复查 Add 文本或次数不符：预期 [{string.Join(" | ", expected)}]，实际 [{string.Join(" | ", TextsOf("history-call"))}]");
        if (_mode == RunMode.Migrated)
        {
            Need(TextsOf("progress-event").SequenceEqual(expected),
                $"进度事件文本或次数不符：预期 [{string.Join(" | ", expected)}]，实际 [{string.Join(" | ", TextsOf("progress-event"))}]");
            Need(TextsOf("progress-route").SequenceEqual(expected),
                $"模块处理文本或次数不符：预期 [{string.Join(" | ", expected)}]，实际 [{string.Join(" | ", TextsOf("progress-route"))}]");
        }
    }

    static void NeedDirectDelivery(string[] expected)
    {
        var enters = Of("direct-enter");
        Need(enters.Select(e => e.Text).SequenceEqual(expected),
            $"直连开始文本或次数不符：预期 [{string.Join(" | ", expected)}]，实际 [{string.Join(" | ", enters.Select(e => e.Text))}]");
        var results = Of("direct-result");
        Need(results.Select(e => e.Text).SequenceEqual(expected) && results.All(e => e.Result == "Marked"),
            "直连完成次数应与预期一致且结果为 Marked");
        Need(Of("tolk-receive").Count == 0, "直连正常时不得再走 Tolk 备用通道");
    }

    static void NeedTolkReceives(string[] expected)
    {
        var tolk = Of("tolk-receive");
        Need(tolk.Select(e => e.Text).SequenceEqual(expected),
            $"Tolk 文本或次数不符：预期 [{string.Join(" | ", expected)}]，实际 [{string.Join(" | ", tolk.Select(e => e.Text))}]");
        Need(tolk.All(e => e.Interrupt), "被动播报走 Tolk 时应保持 interrupt=true");
    }

    static void NeedTolkDelivery(string[] expected)
    {
        NeedTolkReceives(expected);
        Need(Of("direct-enter").Count == 0, "本场景不应进入直连");
    }

    static void WaitDelivered(int expectedCount, bool direct, string what)
    {
        WaitOrFail(() => Of("history-call").Count >= expectedCount
                         && (direct ? Of("direct-enter").Count >= expectedCount : Of("tolk-receive").Count >= expectedCount),
            5000, what);
        PumpFor(150);
    }

    static void NeedOrder(params string[] kinds)
    {
        var events = Sim.Snapshot();
        int last = -1;
        foreach (var kind in kinds)
        {
            var first = events.FirstOrDefault(e => e.Kind == kind);
            Need(first != null, $"事件顺序检查缺少 {kind}");
            Need(first!.Seq > last, $"事件顺序不对：{kind} 应在上一个事件之后");
            last = first.Seq;
        }
    }

    static void NeedNoProgressOutput()
    {
        Need(Of("history-call").Count == 0, $"不应产生复查调用，实际 {Of("history-call").Count} 次");
        Need(Of("tolk-receive").Count == 0 && Of("direct-enter").Count == 0, "不应产生任何语音送达");
        if (_mode == RunMode.Migrated)
        {
            Need(Of("progress-event").Count == 0, "不应发布进度事件");
            Need(Of("progress-route").Count == 0, "不应经过模块处理");
        }
    }

    static void Case1()
    {
        UseTolk();
        SetupBasic();
        Expect("1 句：获得经验120，灵光点 +2，等级提升；复查、事件、模块处理、送达各 1 次；使用真实 60ms 一次性定时器");
        Need(ConstValue("ProgressCoalesceMs") == 60, "正式 ProgressCoalesceMs 不是 60");

        Input("P01：等级 10->11、灵光点 3->5、经验 100->220（原因 114），三项逆序输入");
        var sw = Stopwatch.StartNew();
        FireLevel(114, 10, 11);
        FireTalent(114, 3, 5);
        FireXp(114, 100, 220);
        Need(ProgressTimerExists(), "排入进度部位后应存在一次性合并计时器");
        WaitNoPump(() => FThreading.PendingCount > 0, 3000, "60ms 一次性定时器已投递到游戏线程");
        Need(sw.ElapsedMilliseconds >= 20, $"合并回调在 {sw.ElapsedMilliseconds}ms 内就投递，未观察到真实定时器等待");

        WaitDelivered(1, direct: false, "完整打坐一句送达");
        var expected = new[] { "获得经验120，灵光点 +2，等级提升" };
        NeedProgressPipeline(expected);
        NeedTolkDelivery(expected);
        if (_mode == RunMode.Migrated) NeedOrder("history-call", "progress-event", "progress-route", "tolk-receive");
        else NeedOrder("history-call", "tolk-receive");
    }

    static void Case2()
    {
        UseTolk();
        SetupBasic();
        Expect("无论到达顺序，打坐都按经验、灵光点、等级输出：获得经验120，灵光点 +2，等级提升");
        Input("打坐另一种顺序：经验 100->220、灵光点 3->5、等级 10->11（原因 114）");
        FireXp(114, 100, 220);
        FireTalent(114, 3, 5);
        FireLevel(114, 10, 11);
        WaitDelivered(1, direct: false, "另一种顺序打坐送达");
        var expected = new[] { "获得经验120，灵光点 +2，等级提升" };
        NeedProgressPipeline(expected);
        NeedTolkDelivery(expected);
    }

    static void Case3()
    {
        UseTolk();
        SetupBasic();
        Expect("三批分别只交：获得经验120 / 灵光点 +2 / 等级提升；无空段、无额外逗号");
        Input("只加经验：经验 100->220（原因 114）");
        FireXp(114, 100, 220);
        WaitDelivered(1, false, "只加经验");
        Input("只加灵光点：灵光点 3->5（原因 114）");
        FireTalent(114, 3, 5);
        WaitDelivered(2, false, "只加灵光点");
        Input("只升等级：等级 10->11（原因 114）");
        FireLevel(114, 10, 11);
        WaitDelivered(3, false, "只升等级");
        var expected = new[] { "获得经验120", "灵光点 +2", "等级提升" };
        NeedProgressPipeline(expected);
        NeedTolkDelivery(expected);
    }

    static void Case4()
    {
        UseTolk();
        SetupBasic();
        Expect("普通升级只交：等级提升，灵光点 +2；同时附带的普通经验不进入进度路径");
        Input("原因 1：灵光点 3->5、普通经验 100->220、等级 10->11");
        FireTalent(1, 3, 5);
        FireXp(1, 100, 220);
        FireLevel(1, 10, 11);
        WaitDelivered(1, false, "普通升级送达");
        var expected = new[] { "等级提升，灵光点 +2" };
        NeedProgressPipeline(expected);
        NeedTolkDelivery(expected);
    }

    static void Case5()
    {
        UseTolk();
        SetupBasic();
        Expect("原因 105 只交：等级提升；灵光点 105 被正式规则过滤，经验 105 不是 114 也不进进度路径");
        Input("原因 105：等级 10->11、灵光点 3->5、经验 100->220");
        FireLevel(105, 10, 11);
        FireTalent(105, 3, 5);
        FireXp(105, 100, 220);
        WaitDelivered(1, false, "原因 105 送达");
        var expected = new[] { "等级提升" };
        NeedProgressPipeline(expected);
        NeedTolkDelivery(expected);
    }
    static void Case6()
    {
        UseTolk();
        SetupBasic();
        Expect("前后有效对照各1句；206回填、各项不变/下降、未进游戏、失去实例令牌均零提交");
        Input("正向对照 1：经验 100->220（原因 114）");
        FireXp(114, 100, 220);
        WaitDelivered(1, false, "正向对照 1");

        Input("单独普通经验 220->230（原因 1），不得进入进度路径");
        FireXp(1, 220, 230);
        PumpFor(150);
        Need(Of("history-call").Count == 1 && Of("tolk-receive").Count == 1, "单独普通经验不应产生新的进度播报");
        Input("无效批次：三项 206 回填；等级/灵光点/经验不变或下降；未进入游戏；失去实例令牌");
        FireXp(206, 230, 250);
        FireLevel(206, 10, 11);
        FireTalent(206, 3, 5);
        FireLevel(1, 11, 11);
        FireTalent(1, 5, 5);
        FireLevel(114, 11, 10);
        FireTalent(114, 5, 3);
        FireXp(114, 250, 250);
        FireXp(114, 250, 240);
        GameState.IsInGame = false;
        FireLevel(114, 11, 12);
        FireTalent(114, 5, 7);
        FireXp(114, 250, 300);
        GameState.IsInGame = true;
        var slotField = ConstString("SlotInstance");
        AppDomain.CurrentDomain.SetData(slotField, new object());
        FireLevel(114, 11, 12);
        FireTalent(114, 5, 7);
        FireXp(114, 250, 300);

        PumpFor(300);
        Need(Of("history-call").Count == 1, $"无效批次不得新增复查，实际复查调用 {Of("history-call").Count} 次");
        Need(Of("tolk-receive").Count == 1, "无效批次不得产生语音送达");
        if (_mode == RunMode.Migrated)
        {
            Need(Of("progress-event").Count == 1, "无效批次不得发布进度事件");
            Need(Of("progress-route").Count == 1, "无效批次不得经过模块处理");
        }

        // 恢复实例令牌后给第二次正向对照。
        PopupSpeaker.Start();
        FThreading.PumpAll();
        Input("正向对照 2：经验 300->450（原因 114）");
        FireXp(114, 300, 450);
        WaitDelivered(2, false, "正向对照 2");
        PumpFor(150);
        var expected = new[] { "获得经验120", "获得经验150" };
        NeedProgressPipeline(expected);
        NeedTolkDelivery(expected);
    }

    static void Case7()
    {
        UseTolk();
        SetupBasic();
        Expect("同窗口经验 100->110->130 只保留获得经验20；首批交出后再次获得同样20仍提交两次，复查显示去重为1条");
        Input("同一窗口：经验 100->110、再 110->130（原因 114）");
        FireXp(114, 100, 110);
        FireXp(114, 110, 130);
        WaitDelivered(1, false, "首批只保留最后一笔");
        var expected = new[] { "获得经验20" };
        NeedProgressPipeline(expected);
        NeedTolkDelivery(expected);

        Input("首批交出后再获得同样 20：经验 130->150（原因 114）");
        FireXp(114, 130, 150);
        WaitDelivered(2, false, "第二批同样文本");
        PumpFor(150);
        var both = new[] { "获得经验20", "获得经验20" };
        NeedProgressPipeline(both);
        NeedTolkDelivery(both);
        Need(Of("history-add").Count == 1,
            $"复查自身应在 5 秒内对连续相同文本去重，实际保留 {Of("history-add").Count} 条");
    }

    static void Case8()
    {
        UseTolk();
        SetupBasic();
        Expect("P03：获得经验120 | 等级提升，灵光点 +2（旧合并回调未提前执行）");
        Input("打坐经验 100->220（114），未等定时器就收到普通升级 10->11（1）");
        FireXp(114, 100, 220);
        FireLevel(1, 10, 11);
        Need(TextsOf("tolk-receive").SequenceEqual(new[] { "获得经验120" }), "来源切换时旧句应先同步送出");
        Input("灵光点 3->5（1）在同一新窗口到达");
        FireTalent(1, 3, 5);
        WaitDelivered(2, false, "P03 两句送达");
        var expected = new[] { "获得经验120", "等级提升，灵光点 +2" };
        NeedProgressPipeline(expected);
        NeedTolkDelivery(expected);
    }

    static void Case9()
    {
        UseTolk();
        SetupBasic();
        Expect("升级切打坐：先交灵光点 +2，再交整句获得经验120，灵光点 +2，等级提升；不串数字、不残留");
        Input("升级窗口先到：灵光点 3->5（原因 1），未等定时器就收到打坐经验 100->220（114）");
        FireTalent(1, 3, 5);
        FireXp(114, 100, 220);
        Need(TextsOf("tolk-receive").SequenceEqual(new[] { "灵光点 +2" }), "升级切打坐时旧句应先同步送出");
        Input("同一新窗口继续：等级 10->11（114）、灵光点 5->7（114）");
        FireLevel(114, 10, 11);
        FireTalent(114, 5, 7);
        WaitDelivered(2, false, "升级切打坐两句送达");
        var expected = new[] { "灵光点 +2", "获得经验120，灵光点 +2，等级提升" };
        NeedProgressPipeline(expected);
        NeedTolkDelivery(expected);
    }

    static void Case10()
    {
        UseTolk();
        SetupBasic();
        Expect("理想：获得经验120 | 等级提升，灵光点 +2；已知旧问题：获得经验120 | 等级提升 | 灵光点 +2");
        Input("R01：先打坐经验 100->220（114），扣住已投递的旧回调；再普通升级 10->11（1）；执行旧回调后立即给灵光点 3->5（1）");
        FireXp(114, 100, 220);
        WaitNoPump(() => FThreading.PendingCount == 1, 3000, "扣住第一份已投递的游戏线程回调");
        Need(Of("history-call").Count == 0, "旧回调尚未执行时不应已有进度历史");

        var sw = Stopwatch.StartNew();
        FireLevel(1, 10, 11);
        Need(FThreading.PendingCount == 1, "此时游戏线程队列应只有旧回调");
        Need(TextsOf("tolk-receive").SequenceEqual(new[] { "获得经验120" }), "来源切换时经验句应先送出");
        int executedBefore = Of("game-executed").Count;
        Need(FThreading.PumpOne(), "未执行旧回调");
        int oldExecuted = Of("game-executed").Count - executedBefore;
        Need(oldExecuted == 1, "旧回调未真正执行（game-executed 未增加）");
        int earlyHistory = Of("history-call").Count;
        FireTalent(1, 3, 5);
        double ms = sw.Elapsed.TotalMilliseconds;
        Console.WriteLine($"旧任务执行确认：排队后手动放行，game-executed +{oldExecuted}");
        Console.WriteLine($"等级到灵光点间隔 {ms:F2} ms，执行旧回调后历史调用 {earlyHistory} 次");
        Need(ms < 60, "两次变化未落在同一窗口，样本无效，请单独重跑");
        // 旧回调未抢走新批时，这里只有经验一句。不能把已知的拆句当成必经步骤。
        Need(earlyHistory is 1 or 2, $"执行旧回调后历史调用数异常：{earlyHistory}");
        int expectedCount = earlyHistory + 1;
        WaitOrFail(() => Of("history-call").Count >= expectedCount && Of("tolk-receive").Count >= expectedCount,
            5000, "R01 等待灵光点所在的最后一批送出");
        PumpFor(150);
        var ideal = new[] { "获得经验120", "等级提升，灵光点 +2" };
        var known = new[] { "获得经验120", "等级提升", "灵光点 +2" };
        var actual = TextsOf("tolk-receive");
        Need(actual.SequenceEqual(ideal) || actual.SequenceEqual(known),
            $"R01 输出既不是理想两句也不是已知三句：实际 [{string.Join(" | ", actual)}]");
        var expected = earlyHistory == 1 ? ideal : known;
        NeedProgressPipeline(expected);
        NeedTolkDelivery(expected);
        _r01KnownIssue = actual.SequenceEqual(known);
    }
    static void Case11()
    {
        UseTolk();
        SetupBasic(withModule: true, start: true, inGame: true, createPlayer: false);
        Expect("启动时无玩家数据→补齐后页面激活重订；重复激活订阅仍为1，有效奖励只播一次");
        Input("启动后玩家数据暂缺；随后补齐三项属性并调用页面激活重订，再重复激活两次");
        var env = CreatePlayer();
        PopupSpeaker.NotifyPageActivated(EnPageID.MDropMain);
        FThreading.PumpAll();
        Need(env.Lv.SubscriberCount == 1 && env.Tp.SubscriberCount == 1 && env.Xp.SubscriberCount == 1,
            $"页面激活后三项属性应各订阅一次，实际 等级={env.Lv.SubscriberCount} 灵光点={env.Tp.SubscriberCount} 经验={env.Xp.SubscriberCount}");
        PopupSpeaker.NotifyPageActivated(EnPageID.MDropMain);
        PopupSpeaker.NotifyPageActivated(EnPageID.MDropMain);
        FThreading.PumpAll();
        Need(env.Lv.SubscriberCount == 1 && env.Tp.SubscriberCount == 1 && env.Xp.SubscriberCount == 1,
            "重复页面激活不得叠加属性订阅");

        FireXp(114, 100, 220);
        WaitDelivered(1, false, "重订后有效奖励");
        var expected = new[] { "获得经验120" };
        NeedProgressPipeline(expected);
        NeedTolkDelivery(expected);
    }

    static void Case12()
    {
        UseTolk();
        SetupBasic();
        Expect("替换属性对象后：旧对象订阅为0且不再触发；新对象订阅为1，完整打坐只播一次");
        var oldEnv = _env!;
        Input("构造全新的等级/灵光点/经验属性对象并替换 GSG.GamePlayer，再调用页面激活重订");
        var newEnv = CreatePlayer(200, 20, 5);
        PopupSpeaker.NotifyPageActivated(EnPageID.MDropMain);
        FThreading.PumpAll();
        Need(oldEnv.Lv.SubscriberCount == 0 && oldEnv.Tp.SubscriberCount == 0 && oldEnv.Xp.SubscriberCount == 0,
            "旧属性对象应全部退订");
        Need(newEnv.Lv.SubscriberCount == 1 && newEnv.Tp.SubscriberCount == 1 && newEnv.Xp.SubscriberCount == 1,
            "新属性对象应各订阅一次");

        Input("触发旧经验对象 100->220（原因 114），不应有任何进度输出");
        FireProp(oldEnv.Xp, "旧Xp", 114, 100, 220);
        PumpFor(200);
        NeedNoProgressOutput();

        Input("触发新对象完整打坐：等级 20->21、灵光点 5->6、经验 200->230（原因 114）");
        FireLevel(114, 20, 21);
        FireTalent(114, 5, 6);
        FireXp(114, 200, 230);
        WaitDelivered(1, false, "新对象完整打坐");
        var expected = new[] { "获得经验30，灵光点 +1，等级提升" };
        NeedProgressPipeline(expected);
        NeedTolkDelivery(expected);
    }

    static void Case13()
    {
        UseTolk();
        SetupBasic(withModule: false, start: false);
        Expect("执行提取的 ModMain 进度接线两遍：只保留一份模块处理，事件发布、模块处理、送达各1次");
        Input("按提取的 ModMain.Init 片段连续执行进度接线两遍，再启动并触发一次有效奖励");
        WireProgressModule(2);
        PopupSpeaker.Start();
        FThreading.PumpAll();
        int handlerCount = ProgressHandlerSubscriptionCount();
        if (_mode == RunMode.Baseline)
            Console.WriteLine("基线模式：没有本批进度事件与 ModMain 接线，重复接线子项不适用；仍核对旧行为只送达一次。");

        FireXp(114, 100, 220);
        WaitDelivered(1, false, "接线执行两遍后的有效奖励");
        var expected = new[] { "获得经验120" };
        if (_mode == RunMode.Migrated)
            Need(handlerCount == 1,
                $"重复执行接线后模块处理函数应仍只有一份，实际 {handlerCount} 份");
        NeedProgressPipeline(expected);
        NeedTolkDelivery(expected);
    }

    static void Case14()
    {
        if (_mode == RunMode.Baseline)
        {
            Expect("不适用（基线没有 OnProgressAnnounce 事件和本批退订接线）");
            Input("基线模式跳过本项；同一套用例在迁移后被实际执行");
            Console.WriteLine("基线模式：单独退订与事件观察属于本批新接线，本项不适用。");
            return;
        }

        UseTolk();
        SetupBasic(withModule: true, withBystander: true);
        Expect("单独执行进度退订（底层仍运行）后：事件观察者和旁人仍收到1次，模块处理与语音出口0次；重复退订不误删旁人");
        Input("挂上独立观察者与旁人订阅，执行一次提取的 DeInit 进度退订，再重复执行一次；随后触发有效奖励");
        int beforeCount = ProgressHandlerSubscriptionCount();
        UnwireProgressModule();
        UnwireProgressModule();
        int afterCount = ProgressHandlerSubscriptionCount();
        Console.WriteLine($"退订前模块处理函数 {beforeCount} 份，退订后 {afterCount} 份，事件订阅总数 {ProgressEventDelegate()?.GetInvocationList().Length ?? 0}");

        FireXp(114, 100, 220);
        WaitOrFail(() => Of("progress-event").Count == 1 && Of("progress-bystander").Count == 1,
            3000, "退订后事件观察者与旁人仍收到发布");
        PumpFor(200);
        Need(beforeCount == 1 && afterCount == 0,
            $"退订前后模块处理函数应为 1->0，实际 {beforeCount}->{afterCount}");
        Need(ProgressEventDelegate()?.GetInvocationList().Length == 2,
            "退订只应摘掉模块处理函数，独立观察者与旁人订阅必须保留");
        Need(Of("progress-event").Count == 1 && Of("progress-bystander").Count == 1,
            "事件应只发布一次且旁人也应收到一次");
        Need(Of("history-call").Count == 1, "FlushProgress 的复查 Add 应保留一次，退订只影响模块处理与语音");
        Need(Of("progress-route").Count == 0, "模块处理函数已退订，progress-route 必须为零");
        Need(Of("tolk-receive").Count == 0 && Of("direct-enter").Count == 0,
            "模块处理函数已退订，语音出口必须为零");
    }

    static void Case15()
    {
        UseTolk();
        SetupBasic();
        AttachDropListeningAndModule();
        CreateDropPanel();
        SetDropSmall(0, "龙胆", "×1");
        Expect("掉落获得龙胆×1 与进度获得经验120 各 1 次；实际发布顺序与复查一致，不假定 60/80 谁先");
        Input("同一时段触发掉落面板新物品与打坐经验 100->220（114）");
        TriggerDropByWidget();
        FireXp(114, 100, 220);
        WaitOrFail(() => Of("history-call").Count >= 2 && Of("tolk-receive").Count >= 2, 5000, "掉落与进度都完成");
        PumpFor(200);

        Need(Of("drop-publish").Count == 1 && TextsOf("drop-publish")[0] == "获得龙胆×1",
            "掉落事件应只发布一次且文本保持 获得龙胆×1");
        if (_mode == RunMode.Migrated)
            Need(Of("progress-event").Count == 1 && TextsOf("progress-event")[0] == "获得经验120",
                "进度事件应只发布一次且文本为获得经验120");
        var history = TextsOf("history-call");
        Need(history.Length == 2 && history.OrderBy(x => x).SequenceEqual(new[] { "获得经验120", "获得龙胆×1" }.OrderBy(x => x)),
            $"复查调用应为掉落和进度各一次，实际 [{string.Join(" | ", history)}]");
        NeedTolkDelivery(history);
        if (_mode == RunMode.Migrated)
        {
            var published = Sim.Snapshot()
                .Where(e => e.Kind is "drop-publish" or "progress-event")
                .OrderBy(e => e.Seq)
                .Select(e => e.Text)
                .ToArray();
            Need(published.SequenceEqual(history), "发布顺序应与复查顺序一致");
        }

        Need(PendingDropCount() == 0, "掉落待念队列应已清空");
        Need(AnnouncedDropKeys().All(k => !k.Contains("获得经验", StringComparison.Ordinal)),
            "进度文本不得进入掉落防重键");
        Need(Of("drop-route").Count == 1, "掉落事件应只经过一次掉落模块处理");
    }

    static void Case16()
    {
        UseTolk();
        SetupBasic();
        AttachDropListeningAndModule();
        CreateDropPanel();
        SetDropSmall(0, "龙胆", "×1");
        Expect("同种龙胆再次获得仍播；无效控件不误播；进度从未进入掉落防重键");
        Input("掉落龙胆×1 → 全部槽位隐藏清键 → 同槽再次显示龙胆×1 → 控件标为无效并改为人参");
        TriggerDropByWidget();
        WaitOrFail(() => Of("history-call").Count == 1 && Of("tolk-receive").Count == 1, 3000, "首次龙胆播报");
        PumpFor(150);

        SetDropSmall(0, "龙胆", "×1", "HideComplete", false);
        TriggerDropByWidget();
        PumpFor(150);

        SetDropSmall(0, "龙胆", "×1", "Show", true);
        TriggerDropByWidget();
        WaitOrFail(() => Of("history-call").Count == 2 && Of("tolk-receive").Count == 2, 3000, "同种物品再次获得");
        PumpFor(150);
        Need(TextsOf("drop-publish").SequenceEqual(new[] { "获得龙胆×1", "获得龙胆×1" }),
            "两次获得应各发布一次完整文本");
        Need(TextsOf("tolk-receive").SequenceEqual(new[] { "获得龙胆×1", "获得龙胆×1" }),
            "两次获得应各送 Tolk 一次");

        SetDropSmall(0, "人参", "×1", "Show", true, invalid: true);
        TriggerDropByWidget();
        PumpFor(250);
        Need(Of("drop-publish").Count == 2 && Of("history-call").Count == 2 && Of("tolk-receive").Count == 2,
            "无效控件不得被当成有效掉落播报");
        Need(AnnouncedDropKeys().All(k => !k.Contains("获得经验", StringComparison.Ordinal)),
            "进度文本不得进入掉落防重键");
        if (_mode == RunMode.Migrated)
            Need(Of("progress-event").Count == 0 && Of("progress-route").Count == 0,
                "本场景没有进度输入，进度事件与模块处理应为零");
    }
    static void Case17()
    {
        UseTolk();
        SetupBasic();
        SetDirectAvailable();
        Expect("直连可用：整句只直连一次并 Marked，Tolk 零次；复查/事件/模块各1次");
        Input("完整打坐：等级 10->11、灵光点 3->5、经验 100->220（原因 114）");
        FireLevel(114, 10, 11);
        FireTalent(114, 3, 5);
        FireXp(114, 100, 220);
        WaitDelivered(1, true, "直连送达");
        var expected = new[] { "获得经验120，灵光点 +2，等级提升" };
        NeedProgressPipeline(expected);
        NeedDirectDelivery(expected);
    }

    static void Case18()
    {
        UseTolk();
        SetupBasic();
        Expect("直连不可用：只送 Tolk 一次，interrupt=true，不进入直连");
        Input("完整打坐：等级 10->11、灵光点 3->5、经验 100->220（原因 114）");
        FireLevel(114, 10, 11);
        FireTalent(114, 3, 5);
        FireXp(114, 100, 220);
        WaitDelivered(1, false, "Tolk 送达");
        var expected = new[] { "获得经验120，灵光点 +2，等级提升" };
        NeedProgressPipeline(expected);
        NeedTolkDelivery(expected);
    }

    static void Case19()
    {
        UseTolk();
        SetupBasic();
        SetDirectAvailable();
        Expect("1717 失败：当前奖励先转 Tolk，剩余队列合并按原顺序补念；direct-enter 是尝试，Failed 不是成功送达");
        var firstEntered = new ManualResetEventSlim(false);
        var releaseFirst = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == "前一句")
            {
                firstEntered.Set();
                if (!releaseFirst.Wait(15000)) throw new TimeoutException("前一句未放行");
            }
            return new DirectReply();
        };
        Input("先让无关被动句 前一句 占住直连，再提交打坐奖励（获得经验120）并入队 后续甲、后续乙");
        PassiveSpeech.Announce("前一句");
        WaitOrFail(() => firstEntered.IsSet && Of("direct-enter").Any(e => e.Text == "前一句"), 3000, "前一句占住直连");
        FireXp(114, 100, 220);
        WaitQueueContains("获得经验120", "进度奖励已进入被动队列");
        PassiveSpeech.Announce("后续甲");
        PassiveSpeech.Announce("后续乙");
        WaitOrFail(() => PassiveQueue().Count == 3, 3000, "奖励与两条后续消息都在队列中");

        Sim.DirectHandler = text => text == "获得经验120"
            ? new DirectReply { Result = NvdaDirect.SpeakResult.Failed, ErrorCode = 1717 }
            : new DirectReply();
        releaseFirst.Set();
        WaitOrFail(() => Of("direct-result").Any(e => e.Text == "获得经验120" && e.Result == "Failed")
                         && Of("tolk-receive").Count >= 2 && PassiveQueue().Count == 0,
            5000, "1717 回退完成");
        PumpFor(200);

        var expected = new[] { "获得经验120", "后续甲。后续乙" };
        NeedTolkReceives(expected);
        Need(Of("direct-enter").Count == 2,
            $"直连应尝试两条（前一句与失败句），实际 {Of("direct-enter").Count} 次");
        Need(Of("direct-result").Count == 2 && Of("direct-result").Count(e =>
            e.Text == "获得经验120" && e.Result == "Failed" && e.Detail == "1717") == 1,
            "应仅有一次奖励直连失败，返回码 1717");
        NeedProgressPipeline(new[] { "获得经验120" });
    }

    static void Case20()
    {
        UseTolk();
        SetupBasic();
        SetDirectAvailable();
        Expect("玩家主动打断正在直连的奖励不补念；后续消息仍可直连播出");
        var entered = new ManualResetEventSlim(false);
        var release = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == "获得经验120")
            {
                entered.Set();
                if (!release.Wait(15000)) throw new TimeoutException("奖励直连未放行");
                return new DirectReply { Result = NvdaDirect.SpeakResult.NoMark };
            }
            return new DirectReply();
        };
        Input("奖励进入直连后，以 A11yTolk.Speak(interrupt:true) 触发主动打断，再入队 后续消息");
        FireXp(114, 100, 220);
        WaitOrFail(() => entered.IsSet && Of("direct-enter").Any(e => e.Text == "获得经验120"), 3000, "奖励占住直连");
        A11yTolk.Speak("玩家按键打断", interrupt: true);
        PassiveSpeech.Announce("后续消息");
        WaitQueueContains("后续消息", "后续消息入队");
        release.Set();
        WaitOrFail(() => Of("direct-result").Any(e => e.Text == "后续消息") && PassiveQueue().Count == 0,
            5000, "后续消息直连完成");
        PumpFor(200);

        Need(TextsOf("direct-enter").SequenceEqual(new[] { "获得经验120", "后续消息" }),
            "被主动打断的奖励不得重播，后续消息应正常进入直连");
        Need(Of("tolk-receive").Count == 1 && TextsOf("tolk-receive")[0] == "玩家按键打断",
            "Tolk 只应收到主动按键句，不应补念被打断的奖励");
        Need(Of("direct-result").Any(e => e.Text == "获得经验120" && e.Result == "NoMark"),
            "奖励直连结果应为 NoMark");
        NeedProgressPipeline(new[] { "获得经验120" });
    }

    static void Case21()
    {
        UseTolk();
        SetupBasic();
        SetDirectAvailable();
        Expect("BannerHold 占用直连时奖励和无关被动都等待；正常释放后按 横幅、奖励、无关消息 顺序各一次");
        const string banner = "已击败测试横幅";
        var entered = new ManualResetEventSlim(false);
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
        Input("BannerHold 占住直连，提交打坐奖励 获得经验120，再交无关被动消息；释放横幅");
        BannerHold.SpeakBanner(banner);
        Need(entered.Wait(3000), "横幅没有进入直连");
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == banner), 3000, "横幅开始直连");
        FireXp(114, 100, 220);
        WaitOrFail(() => Of("history-call").Count == 1 && PassiveQueue().Contains("获得经验120"), 5000, "奖励进入被动队列");
        PassiveSpeech.Announce("无关被动消息");
        WaitOrFail(() => PassiveQueue().Count == 2, 3000, "无关消息进入被动队列");
        PumpFor(200);
        Need(Of("direct-enter").Count == 1 && Of("tolk-receive").Count == 0,
            "横幅占用期间不得提前播放奖励或无关消息");

        release.Set();
        WaitOrFail(() => Of("direct-result").Count >= 3 && PassiveQueue().Count == 0, 5000, "横幅放行后依次播完");
        PumpFor(200);
        NeedDirectDelivery(new[] { banner, "获得经验120", "无关被动消息" });
        NeedProgressPipeline(new[] { "获得经验120" });
    }

    static void Case22()
    {
        UseTolk();
        SetupBasic();
        SetDirectAvailable();
        Expect("BannerHold 占用期间组合停收模拟：迟到释放不得唤醒已入队的旧进度奖励");
        const string banner = "已击败测试横幅";
        var entered = new ManualResetEventSlim(false);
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
        Input("横幅占住直连，奖励进入被动队列后立即执行组合停收模拟，再释放横幅");
        BannerHold.SpeakBanner(banner);
        Need(entered.Wait(3000), "横幅没有进入直连");
        FireXp(114, 100, 220);
        WaitOrFail(() => Of("history-call").Count == 1 && PassiveQueue().Contains("获得经验120"), 5000, "奖励进入被动队列");
        NeedProgressPipeline(new[] { "获得经验120" });

        UnloadRelated();
        release.Set();
        WaitOrFail(() => Of("direct-result").Any(e => e.Text == banner), 3000, "被中止的横幅直连最终返回");
        PumpFor(250);
        Need(Of("direct-enter").Count == 1 && Of("direct-enter").Single().Text == banner,
            "卸载后旧奖励不得再进入直连");
        Need(Of("tolk-receive").Count == 0, "卸载后旧奖励不得转交 Tolk");
        Need(PassiveQueue().Count == 0, "卸载后旧被动队列应已清空");
    }
    static void Case23()
    {
        UseTolk();
        SetupBasic();
        A11yTolk.Suppressed = true;
        Expect("提交时已静音：复查保留1次，Tolk 留下静音痕迹，无直连/实收；解静音不补念，下一批正常");
        Input("设置菜单静音中提交打坐经验 100->220（114），随后解除静音，再提交 220->250（114）");
        FireXp(114, 100, 220);
        WaitOrFail(() => Of("history-call").Count == 1 && Of("tolk-suppressed").Count == 1,
            3000, "静音时仍留复查与 Tolk 静音痕迹");
        PumpFor(200);
        Need(TextsOf("tolk-suppressed").Length == 1 && TextsOf("tolk-suppressed")[0] == "获得经验120",
            "提交时静音应由 Tolk 路径留下原文痕迹");
        Need(Of("tolk-receive").Count == 0 && Of("direct-enter").Count == 0, "静音时不得实际出声");
        NeedProgressPipeline(new[] { "获得经验120" });

        A11yTolk.Suppressed = false;
        PumpFor(200);
        Need(Of("tolk-receive").Count == 0, "解除静音后不得补念已丢弃的旧句");

        FireXp(114, 220, 250);
        WaitOrFail(() => Of("history-call").Count >= 2 && Of("tolk-receive").Count >= 1, 5000, "解静音后的下一批");
        PumpFor(150);
        var allExpected = new[] { "获得经验120", "获得经验30" };
        NeedProgressPipeline(allExpected);
        NeedTolkDelivery(new[] { "获得经验30" });
    }

    static void Case24()
    {
        UseTolk();
        SetupBasic();
        SetDirectAvailable();
        Expect("已入直连队列后静音：开口前拦下并留 静音闸挡下 痕迹；旧句零直连零 Tolk，解静音不补念，下一批正常");
        const string first = "前一句";
        var entered = new ManualResetEventSlim(false);
        var release = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == first)
            {
                entered.Set();
                if (!release.Wait(15000)) throw new TimeoutException("前一句未放行");
            }
            return new DirectReply();
        };
        Input("前一句占住直连，奖励入被动队列后打开静音并放行前一句，再解除静音并提交新奖励");
        PassiveSpeech.Announce(first);
        WaitOrFail(() => entered.IsSet, 3000, "前一句占住直连");
        FireXp(114, 100, 220);
        WaitQueueContains("获得经验120", "奖励进入被动队列");
        A11yTolk.Suppressed = true;
        release.Set();
        WaitOrFail(() => PassiveQueue().Count == 0
                         && Of("log").Any(e => e.Detail.Contains("静音闸挡下", StringComparison.Ordinal)),
            5000, "放行时在直连开口前被静音闸拦下");
        PumpFor(200);

        Need(Of("log").Any(e => e.Detail.Contains("静音闸挡下", StringComparison.Ordinal)
                                && e.Detail.Contains("获得经验120", StringComparison.Ordinal)),
            "应留下排队后在直连开口前被静音闸拦下的日志痕迹");
        Need(!Of("direct-enter").Any(e => e.Text == "获得经验120"), "已入队旧奖励不得再进入直连");
        Need(Of("tolk-receive").Count == 0, "已入队旧奖励不得转交 Tolk 补念");
        Need(Of("history-call").Count == 1, "入队时复查 Add 应保留");
        NeedProgressPipeline(new[] { "获得经验120" });

        A11yTolk.Suppressed = false;
        PumpFor(200);
        Need(Of("direct-enter").Count == 1 && Of("tolk-receive").Count == 0, "解静音后不得补念旧句");

        FireXp(114, 220, 250);
        WaitOrFail(() => Of("direct-enter").Any(e => e.Text == "获得经验30")
                         && Of("direct-result").Any(e => e.Text == "获得经验30" && e.Result == "Marked"),
            5000, "解静音后新奖励直连");
        PumpFor(150);
        NeedProgressPipeline(new[] { "获得经验120", "获得经验30" });
        Need(Of("tolk-receive").Count == 0, "新奖励应继续走直连");
    }

    static void Case25()
    {
        UseTolk();
        SetupBasic();
        SetDirectAvailable();
        Expect("无横幅：进度句占住直连，三个菜单焦点立即进入主动通道且参数保持 interrupt=true、bypassSuppress=true、不绕过横幅；第三项时进度仍阻塞");
        const string rewardText = "获得经验120";
        var entered = new ManualResetEventSlim(false);
        var release = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == rewardText)
            {
                entered.Set();
                if (!release.Wait(15000)) throw new TimeoutException("进度句未放行");
            }
            return new DirectReply();
        };
        Input("进度句占住直连后模拟设置菜单连续三个焦点：画质、声音、操作；未执行真实 F3 按键");
        FireXp(114, 100, 220);
        WaitOrFail(() => entered.IsSet && Of("direct-enter").Count == 1, 3000, "进度句占住直连");
        A11yTolk.Suppressed = true;
        var options = new[] { "画质", "声音", "操作" };
        Sim.Record("note", channel: "Input", detail: "菜单焦点为模拟 SettingsMenu.Speak 参数，没有按真实 F3");
        foreach (var option in options)
        {
            Sim.Record("menu-focus", text: option, channel: "SettingsMenu",
                detail: "模拟 SettingsMenu.Speak(interrupt=true, bypassSuppress=true)，无真实 F3");
            A11yTolk.Speak(option, interrupt: true, bypassSuppress: true);
        }
        var tolk = Of("tolk-receive");
        Need(tolk.Count == 3 && tolk.Select(e => e.Text).SequenceEqual(options),
            "三个菜单焦点应按原顺序进入主动通道");
        Need(tolk.All(e => e.Interrupt && e.BypassSuppress && !e.BypassBannerHold),
            "菜单焦点应保持 interrupt=true、bypassSuppress=true，且不额外绕过横幅");
        Need(!Of("direct-result").Any(e => e.Text == rewardText),
            "第三项到达主动通道时，进度句仍应受控阻塞");

        release.Set();
        WaitOrFail(() => Of("direct-result").Any(e => e.Text == rewardText) && PassiveQueue().Count == 0,
            5000, "进度句随后正常完成");
        PumpFor(150);
        Need(Of("direct-enter").Count == 1 && TextsOf("direct-enter")[0] == rewardText,
            "进度句只应直连一次，不因按键反馈补播");
        Need(Of("tolk-receive").Count == 3, "进度句完成后不得再补发菜单文字");
        NeedProgressPipeline(new[] { rewardText });
    }

    static void Case26()
    {
        UseTolk();
        SetupBasic();
        Expect("计时器尚未到期时组合停收：不产生复查、事件、直连或 Tolk；观察窗口大于 60ms 并已证明计时器存在");
        Input("提交打坐经验 100->220（114），确认合并计时器存在后立即组合停收，再等待 300ms");
        FireXp(114, 100, 220);
        Need(ProgressTimerExists() && FThreading.PendingCount == 0, "停收前应有合并计时器且回调尚未投递");
        UnloadRelated();
        PumpFor(300);
        NeedNoProgressOutput();
        Need(Of("log").Count(e => e.Detail.Contains("[Meditation]", StringComparison.Ordinal)) == 0,
            "未到期的合并回调和日志都不应再执行");
    }

    static void Case27()
    {
        UseTolk();
        SetupBasic();
        Expect("已投递到游戏线程但未执行时组合停收：放出迟回调后零复查、零事件、零送达");
        Input("提交打坐经验 100->220（114），等待 60ms 定时器把回调投递到游戏线程但不执行，立即组合停收后再 PumpAll");
        FireXp(114, 100, 220);
        WaitNoPump(() => FThreading.PendingCount > 0, 3000, "60ms 回调已投递到游戏线程");
        Need(Of("history-call").Count == 0, "回调未执行前不应有复查");
        UnloadRelated();
        FThreading.PumpAll();
        PumpFor(200);
        NeedNoProgressOutput();
    }

    static void Case28()
    {
        UseTolk();
        SetupBasic();
        SetDirectAvailable();
        Expect("奖励已在被动队列时组合停收：释放前一句后旧奖励不直连、不转 Tolk");
        const string first = "前一句";
        var entered = new ManualResetEventSlim(false);
        var release = Sim.NewGate();
        Sim.DirectHandler = text =>
        {
            if (text == first)
            {
                entered.Set();
                if (!release.Wait(15000)) throw new TimeoutException("前一句未放行");
            }
            return new DirectReply();
        };
        Input("前一句占住直连，奖励确认进入被动队列后组合停收，再释放前一句");
        PassiveSpeech.Announce(first);
        WaitOrFail(() => entered.IsSet, 3000, "前一句占住直连");
        FireXp(114, 100, 220);
        WaitQueueContains("获得经验120", "奖励确认进入被动队列");
        UnloadRelated();
        release.Set();
        WaitOrFail(() => Of("direct-result").Any(e => e.Text == first), 3000, "被中止的前一句返回");
        PumpFor(250);
        Need(Of("direct-enter").Count == 1 && TextsOf("direct-enter")[0] == first,
            "卸载后旧奖励不得再直连");
        Need(Of("tolk-receive").Count == 0, "卸载后旧奖励不得转交 Tolk");
        Need(PassiveQueue().Count == 0, "卸载后旧被动队列应为空");
        NeedProgressPipeline(new[] { "获得经验120" });
    }

    static void Case29()
    {
        UseTolk();
        SetupBasic();
        SetDirectAvailable();
        Expect("1717 回退已投递但未执行时组合停收：放出迟回调后旧奖励零 Tolk 送达");
        Sim.DirectHandler = text => text == "获得经验120"
            ? new DirectReply { Result = NvdaDirect.SpeakResult.Failed, ErrorCode = 1717 }
            : new DirectReply();
        Input("奖励直连返回 1717，确认回退 Tolk 任务已投递到游戏线程后组合停收，再执行迟到回调");
        FireXp(114, 100, 220);
        WaitNoPump(() => FThreading.PendingCount > 0, 3000, "合并回调已投递");
        Need(FThreading.PumpOne(), "应只执行合并回调，保留随后投递的回退任务");
        WaitNoPump(() => Of("direct-result").Any(e => e.Text == "获得经验120" && e.Result == "Failed" && e.Detail == "1717")
                         && FThreading.PendingCount > 0,
            5000, "1717 回退任务已投递到游戏线程");
        Need(Of("tolk-receive").Count == 0, "回退任务未执行前不得已经出声");
        UnloadRelated();
        FThreading.PumpAll();
        PumpFor(200);
        Need(Of("tolk-receive").Count == 0, "卸载后已投递的 Tolk 回退任务不得出声");
        Need(Of("direct-enter").Count == 1 && TextsOf("direct-enter")[0] == "获得经验120",
            "直连尝试只应发生一次");
        NeedProgressPipeline(new[] { "获得经验120" });
    }

    static void Case30()
    {
        UseTolk();
        SetupBasic();
        Expect("本场景在独立新进程中运行：重新初始化后仍可正常播报一次");
        Input("新进程新会话：完整打坐 等级 10->11、灵光点 3->5、经验 100->220（原因 114）");
        FireLevel(114, 10, 11);
        FireTalent(114, 3, 5);
        FireXp(114, 100, 220);
        WaitDelivered(1, false, "新进程正常播报");
        var expected = new[] { "获得经验120，灵光点 +2，等级提升" };
        NeedProgressPipeline(expected);
        NeedTolkDelivery(expected);
        Console.WriteLine("本场景由父进程另起独立子进程运行，静态队列、计时器和读屏替身均为全新状态。");
    }
}
