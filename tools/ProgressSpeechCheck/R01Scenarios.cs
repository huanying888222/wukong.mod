using System.Diagnostics;
using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

// R01 专项：进度奖励计时任务的凭证与生命周期场景（31 至 36）。
// 仅通过正式属性回调 FireXp/FireLevel/FireTalent 驱动 PopupSpeaker；
// FThreading.TakeOnlyForR01 只取出真实已投递的游戏线程委托，测试决定何时放行。
public static partial class Program
{
    static object? ProgressTimerIdentity()
        => typeof(PopupSpeaker).GetField("_progressFlushTimer", StaticAny)?.GetValue(null);

    static bool SkipR01Baseline()
    {
        if (_mode != RunMode.Baseline) return false;
        Expect("不适用（R01 专项计时凭证要求已接入第三批统一入口的 migrated 源码）");
        Input("基线模式跳过本项；同一用例在 migrated 下实际执行");
        Console.WriteLine("基线模式：R01 专项计时凭证用例不适用。");
        return true;
    }

    static void PrintOldTaskDelta(string label, int h0, int e0, int r0, int t0, int d0, int g0)
    {
        Console.WriteLine($"{label}：history={Of("history-call").Count - h0}，"
                          + $"event={Of("progress-event").Count - e0}，"
                          + $"route={Of("progress-route").Count - r0}，"
                          + $"tolk={Of("tolk-receive").Count - t0}，"
                          + $"direct={Of("direct-enter").Count - d0}，"
                          + $"game-executed={Of("game-executed").Count - g0}");
    }

    static int[] OldTaskCounts()
        => new[]
        {
            Of("history-call").Count,
            Of("progress-event").Count,
            Of("progress-route").Count,
            Of("tolk-receive").Count,
            Of("direct-enter").Count,
            Of("game-executed").Count,
        };

    static void Case31()
    {
        if (SkipR01Baseline()) return;
        UseTolk();
        SetupBasic();
        Expect("反方向：等级提升 | 获得经验30，灵光点 +2");
        Input("普通等级 10->11（原因 1），扣住已投递的旧任务");
        FireLevel(1, 10, 11);
        WaitNoPump(() => FThreading.PendingCount == 1, 3000, "旧计时器已投递到游戏线程");
        NeedNoProgressOutput();
        var old = FThreading.TakeOnlyForR01();
        Input("已扣住旧升级任务；打坐经验 100->130（114）切来源，随后打坐灵光点 3->5（114）");
        var sw = Stopwatch.StartNew();
        FireXp(114, 100, 130);
        var prefix = new[] { "等级提升" };
        var wanted = prefix.Append("获得经验30，灵光点 +2").ToArray();
        Expect(string.Join(" | ", wanted));
        NeedProgressPipeline(prefix);
        NeedTolkDelivery(prefix);
        int before = Of("history-call").Count;
        int executedBefore = Of("game-executed").Count;
        old();
        int oldExecuted = Of("game-executed").Count - executedBefore;
        int early = Of("history-call").Count - before;
        FireTalent(114, 3, 5);
        double ms = sw.Elapsed.TotalMilliseconds;
        Console.WriteLine($"旧任务执行确认：game-executed +{oldExecuted}");
        Console.WriteLine($"两次新变化间隔 {ms:F2} ms，旧任务额外交出了 {early} 句");
        Need(ms < 60, "样本无效，两次新变化间隔应小于60毫秒");
        WaitDelivered(wanted.Length, false, "末批正常送达");
        Need(oldExecuted == 1, "旧任务必须真正执行一次（game-executed 未增加）");
        Need(early == 0, "旧任务提前交出了后来的奖励");
        NeedProgressPipeline(wanted);
        NeedTolkDelivery(wanted);
    }

    static void Case32()
    {
        if (SkipR01Baseline()) return;
        UseTolk();
        SetupBasic();
        Expect("打坐、升级、再打坐：获得经验120 | 等级提升 | 获得经验30，灵光点 +2");
        Input("先打坐经验 100->220（114），扣住最早任务");
        FireXp(114, 100, 220);
        WaitNoPump(() => FThreading.PendingCount == 1, 3000, "最早一份旧任务已投递到游戏线程");
        NeedNoProgressOutput();
        var old = FThreading.TakeOnlyForR01();
        Input("普通等级 10->11（1）切来源交出经验120，第二次打坐经验 100->130（114）切回打坐");
        FireLevel(1, 10, 11);
        var sw = Stopwatch.StartNew();
        FireXp(114, 100, 130);
        var prefix = new[] { "获得经验120", "等级提升" };
        var wanted = prefix.Append("获得经验30，灵光点 +2").ToArray();
        Expect(string.Join(" | ", wanted));
        NeedProgressPipeline(prefix);
        NeedTolkDelivery(prefix);
        int before = Of("history-call").Count;
        int executedBefore = Of("game-executed").Count;
        old();
        int oldExecuted = Of("game-executed").Count - executedBefore;
        int early = Of("history-call").Count - before;
        FireTalent(114, 3, 5);
        double ms = sw.Elapsed.TotalMilliseconds;
        Console.WriteLine($"旧任务执行确认：game-executed +{oldExecuted}");
        Console.WriteLine($"两次新变化间隔 {ms:F2} ms，旧任务额外交出了 {early} 句");
        Need(ms < 60, "样本无效，两次新变化间隔应小于60毫秒");
        WaitDelivered(wanted.Length, false, "末批正常送达");
        Need(oldExecuted == 1, "旧任务必须真正执行一次（game-executed 未增加）");
        Need(early == 0, "旧任务提前交出了后来的奖励");
        NeedProgressPipeline(wanted);
        NeedTolkDelivery(wanted);
    }

    static void Case33()
    {
        if (SkipR01Baseline()) return;
        UseTolk();
        SetupBasic();
        Expect("同一来源续期：最终只有 获得经验120，灵光点 +2，等级提升");
        Input("打坐经验 100->220（114），扣住已投递旧任务");
        FireXp(114, 100, 220);
        WaitNoPump(() => FThreading.PendingCount == 1, 3000, "旧经验定时任务已投递到游戏线程");
        NeedNoProgressOutput();
        var timer1 = ProgressTimerIdentity();
        Need(timer1 != null, "扣住旧任务时应有原来的进度计时器");
        var old = FThreading.TakeOnlyForR01();
        Input("同一来源打坐灵光点 3->5（114）重新安排计时，执行旧任务后再给打坐等级 10->11（114）");
        var sw = Stopwatch.StartNew();
        FireTalent(114, 3, 5);
        var timer2 = ProgressTimerIdentity();
        Need(timer2 != null && !ReferenceEquals(timer1, timer2), "同一来源续期也必须替换并重新安排计时器");
        var wanted = new[] { "获得经验120，灵光点 +2，等级提升" };
        Expect(string.Join(" | ", wanted));
        NeedProgressPipeline(Array.Empty<string>());
        NeedTolkDelivery(Array.Empty<string>());
        int before = Of("history-call").Count;
        int executedBefore = Of("game-executed").Count;
        old();
        int oldExecuted = Of("game-executed").Count - executedBefore;
        int early = Of("history-call").Count - before;
        FireLevel(114, 10, 11);
        var timer3 = ProgressTimerIdentity();
        Need(timer3 != null && !ReferenceEquals(timer2, timer3), "第二次有效变化也必须再次重新安排计时器");
        double ms = sw.Elapsed.TotalMilliseconds;
        Console.WriteLine($"旧任务执行确认：game-executed +{oldExecuted}");
        Console.WriteLine($"两次新变化间隔 {ms:F2} ms，旧任务额外交出了 {early} 句");
        Need(ms < 60, "样本无效，两次新变化间隔应小于60毫秒");
        WaitDelivered(wanted.Length, false, "同来源续期整句送达");
        Need(oldExecuted == 1, "旧任务必须真正执行一次（game-executed 未增加）");
        Need(early == 0, "旧任务提前交出了后来的奖励");
        NeedProgressPipeline(wanted);
        NeedTolkDelivery(wanted);
    }

    static void Case34()
    {
        if (SkipR01Baseline()) return;
        UseTolk();
        SetupBasic();
        Expect("同一进程停止再启动：只送 等级提升，灵光点 +2");
        Input("打坐经验 100->220（114），扣住旧任务");
        FireXp(114, 100, 220);
        WaitNoPump(() => FThreading.PendingCount == 1, 3000, "旧任务已投递到游戏线程");
        NeedNoProgressOutput();
        var old = FThreading.TakeOnlyForR01();
        Input("只对 PopupSpeaker 执行 Stop、Start 并 PumpAll 执行新初始化；普通等级 10->11（1）后放行旧任务，再给灵光点 3->5（1）");
        PopupSpeaker.Stop();
        PopupSpeaker.Start();
        FThreading.PumpAll();
        NeedNoProgressOutput();
        var sw = Stopwatch.StartNew();
        FireLevel(1, 10, 11);
        var wanted = new[] { "等级提升，灵光点 +2" };
        Expect(string.Join(" | ", wanted));
        NeedProgressPipeline(Array.Empty<string>());
        NeedTolkDelivery(Array.Empty<string>());
        int before = Of("history-call").Count;
        int executedBefore = Of("game-executed").Count;
        old();
        int oldExecuted = Of("game-executed").Count - executedBefore;
        int early = Of("history-call").Count - before;
        FireTalent(1, 3, 5);
        double ms = sw.Elapsed.TotalMilliseconds;
        Console.WriteLine($"旧任务执行确认：game-executed +{oldExecuted}");
        Console.WriteLine($"两次新变化间隔 {ms:F2} ms，旧任务额外交出了 {early} 句");
        Need(ms < 60, "样本无效，两次新变化间隔应小于60毫秒");
        WaitDelivered(wanted.Length, false, "重启后的新批次送达");
        Need(oldExecuted == 1, "旧任务必须真正执行一次（game-executed 未增加）");
        Need(early == 0, "旧任务提前交出了后来的奖励");
        NeedProgressPipeline(wanted);
        NeedTolkDelivery(wanted);
    }

    static void Case35()
    {
        if (SkipR01Baseline()) return;
        UseTolk();
        SetupBasic();
        Expect("失去实例所有权：已投递旧任务零复查、零事件、零模块处理、零送达；停止再启动后新打坐经验30只送一次");
        Input("打坐经验 100->220（114），扣住已投递旧任务");
        FireXp(114, 100, 220);
        WaitNoPump(() => FThreading.PendingCount == 1, 3000, "旧任务已投递到游戏线程");
        NeedNoProgressOutput();
        var old = FThreading.TakeOnlyForR01();
        Input("保持 _running 不变，将 SlotInstance 换成其他对象，再执行旧任务");
        var slotField = ConstString("SlotInstance");
        int[] c0 = OldTaskCounts();
        AppDomain.CurrentDomain.SetData(slotField, new object());
        old();
        PumpFor(150);
        PrintOldTaskDelta("失去所有权后旧任务新增", c0[0], c0[1], c0[2], c0[3], c0[4], c0[5]);
        Need(Of("game-executed").Count - c0[5] == 1, "失去所有权后的旧任务也必须真正执行一次，才能证明回调被拦截");
        NeedNoProgressOutput();

        Input("PopupSpeaker.Stop、Start 恢复所有权并 PumpAll 执行新初始化，再给打坐经验 100->130（114）");
        PopupSpeaker.Stop();
        PopupSpeaker.Start();
        FThreading.PumpAll();
        NeedNoProgressOutput();
        FireXp(114, 100, 130);
        WaitDelivered(1, false, "重新启动后经验30正常送达");
        var wanted = new[] { "获得经验30" };
        NeedProgressPipeline(wanted);
        NeedTolkDelivery(wanted);
    }

    static void Case36()
    {
        if (SkipR01Baseline()) return;
        UseTolk();
        SetupBasic();
        Expect("连续扣住两份旧任务逐个释放：都不得产出，也不得撤销最新任务；最新整句按期送达");
        Input("打坐经验 100->220（114），扣住第一份旧任务");
        FireXp(114, 100, 220);
        WaitNoPump(() => FThreading.PendingCount == 1, 3000, "第一份旧任务已投递");
        NeedNoProgressOutput();
        var old1 = FThreading.TakeOnlyForR01();

        Input("普通等级 10->11（1）同步交出经验120，再扣住第二份旧任务");
        FireLevel(1, 10, 11);
        Need(TextsOf("tolk-receive").SequenceEqual(new[] { "获得经验120" }), "来源切换时经验句应先同步交出");
        WaitNoPump(() => FThreading.PendingCount == 1, 3000, "第二份旧任务已投递");
        var old2 = FThreading.TakeOnlyForR01();

        Input("第二次打坐经验 100->130（114）同步交出等级提升，紧接打坐灵光点 3->5（114）排在最新任务");
        var sw = Stopwatch.StartNew();
        FireXp(114, 100, 130);
        FireTalent(114, 3, 5);
        double ms = sw.Elapsed.TotalMilliseconds;
        var prefix = new[] { "获得经验120", "等级提升" };
        var wanted = prefix.Append("获得经验30，灵光点 +2").ToArray();
        Expect(string.Join(" | ", wanted));
        NeedProgressPipeline(prefix);
        NeedTolkDelivery(prefix);
        int[] c0 = OldTaskCounts();
        old1();
        int firstEarly = Of("history-call").Count - c0[0];
        old2();
        int oldExecuted = Of("game-executed").Count - c0[5];
        int early = Of("history-call").Count - c0[0];
        Console.WriteLine($"旧任务执行确认：连续释放两份，game-executed +{oldExecuted}");
        Console.WriteLine($"两次新变化间隔 {ms:F2} ms，旧任务额外交出了 {early} 句（释放第一份后 {firstEarly} 句）");
        Need(ms < 60, "样本无效，两次新变化间隔应小于60毫秒");
        Need(oldExecuted == 2, "两份旧任务都必须真正执行一次（game-executed 未增加两次）");
        PrintOldTaskDelta("连续释放两份旧任务新增", c0[0], c0[1], c0[2], c0[3], c0[4], c0[5]);
        Need(firstEarly == 0, "释放第一份旧任务后不应产出任何新句");
        Need(early == 0 && Of("progress-event").Count == c0[1] && Of("progress-route").Count == c0[2]
             && Of("tolk-receive").Count == c0[3] && Of("direct-enter").Count == c0[4],
            "旧任务提前交出了后来的奖励，或产生了事件/模块处理/语音");
        WaitDelivered(wanted.Length, false, "最新任务整句送达");
        NeedProgressPipeline(wanted);
        NeedTolkDelivery(wanted);
    }
}
