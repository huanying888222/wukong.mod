namespace WkAccess.RouteFollowCheck;

public static class ReviewChecks
{
    static StateSnapshot After(ReplayEngine e, int at) =>
        e.Result.Timeline.Single(x => x.Kind == "tick" && x.AtMs == at).After;

    public static void Grace(ReplayEngine e, bool replan)
    {
        int due = replan ? 1 : 0;
        e.CheckEqual("首次偏离已计时", 10200L, After(e, 10200).OffRouteSince);
        e.CheckEqual("寻路总数", 1 + due, e.Result.PathCalls.Count);
        e.CheckEqual("偏离重算次数", due, e.Result.Routes.Count(x => x.Reason == "偏离重规划"));
        e.CheckEqual("偏离播报次数", due, e.Result.Speech.Count(x => x.Text.Contains("偏离路线")));
        e.CheckEqual("偏离计时已清", 0L, After(e, 13800).OffRouteSince);
    }

    public static void Bridge(ReplayEngine e, int mode)
    {
        bool reverse = mode != 1;
        var first = After(e, 10400);
        var next = After(e, 12400);
        e.CheckEqual("切换时方向", reverse, first.NarrowReverse);
        e.CheckEqual("桥中方向", reverse, next.NarrowReverse);
        e.CheckEqual("两拍中线锚点有效", 2, e.Result.NarrowAnchorProbes.Count(x => x.Success));
        e.CheckEqual("切换时锚点", reverse ? 4650 : 5350, e.Result.NarrowAnchorProbes[0].Anchor.X);
        e.CheckEqual("行走后锚点", reverse ? 4150 : 5850, e.Result.NarrowAnchorProbes[1].Anchor.X);
        e.CheckEqual("桥上仍在跟随 B", "B", next.Owner);
        var cues = e.Result.Speech.Where(s => s.TimeMs >= 10400 && s.Text.Contains("往")).Where(s => s.Text.EndsWith("回")).ToList();
        string direction = reverse ? "往右回" : "往左回";
        e.CheckEqual("纠偏方向无误", 0, cues.Count(s => !s.Text.Contains(direction)));
        e.CheckEqual("纠偏时刻", mode is 0 or 2 ? "10400,12600" : "12400", string.Join(",", cues.Select(s => s.TimeMs)));
    }

    public static void Floors(ReplayEngine e, int mode)
    {
        var replans = e.Result.Routes.Where(x => x.Reason == "换层重算" && x.TimeMs >= 11000);
        string due = mode switch { 2 => "", 3 => "11200,11600", _ => "11200" };
        e.CheckEqual("新目标换层重算时刻", due, string.Join(",", replans.Select(x => x.TimeMs)));
        e.CheckEqual("B 独立计数", mode == 2 ? 0 : 1, After(e, 11200).FloorReplanCount);
        e.CheckEqual("B 自己的等待", mode == 2 ? 0 : 12000, After(e, 11200).NextStepAtMs);
        e.CheckEqual("换层首报", due, string.Join(",", e.Result.Speech
            .Where(x => x.Text == "换了一层，重新找路" && x.TimeMs >= 11000).Select(x => x.TimeMs)));
    }

    public static void RealEnd(ReplayEngine e)
    {
        e.CheckEqual("B 到达", 1, e.Result.Events.Count(x => x.Kind == "Arrived"));
        e.CheckEqual("B 真末点", 10250, After(e, 10200).PathLast.X);
        e.CheckEqual("不续航", 0, e.Result.Speech.Count(x => x.Text.Contains("自动续航")));
    }

    public static void Bend(ReplayEngine e)
    {
        e.CheckEqual("正向右转", 1, e.Result.Speech.Count(x => x.TimeMs == 10200 && x.Text.Contains("右转")));
        e.CheckEqual("掉头左转仅一次", "10400", string.Join(",", e.Result.Speech
            .Where(x => x.TimeMs >= 10400 && x.Text.Contains("左转")).Select(x => x.TimeMs)));
    }

    public static void Tail(ReplayEngine e)
    {
        var tail = After(e, 10200);
        e.CheckEqual("桥尾仍在中线", true, tail.NarrowInside);
        e.CheckEqual("同一目标不反向", false, tail.NarrowReverse);
        e.CheckEqual("已到桥尾", true, tail.NarrowFinished);
        e.CheckEqual("交回普通引导", false, e.Result.NarrowAnchorProbes.Single().Success);
    }

    public static void Relay(ReplayEngine e, int mode)
    {
        var now = After(e, 10800);
        var next = After(e, 11000);
        e.CheckEqual("保持导航", true, next.Following);
        e.CheckEqual("保留一个任务", 1, next.SchedulerEntryCount);
        e.CheckEqual("未误报到达", 0, e.Result.Events.Count(x => x.Kind == "Arrived"));
        e.CheckEqual("没有失败或刷新语音", 0, e.Result.Speech.Count(s => s.TimeMs >= 10800 && s.TimeMs <= 11000 &&
            (s.Text.Contains("没有可走路径") || s.Text.Contains("没问到路") || s.Text.Contains("导航路线已刷新"))));
        if (mode >= 4)
        {
            e.CheckEqual("交接时新坐标", 30000, now.Goal.X);
            e.CheckEqual("新发起人", "B", next.Owner);
            e.CheckEqual("接管后目标", 30000, next.Goal.X);
            e.CheckEqual("接管后末点", 30000, next.PathLast.X);
            e.CheckEqual("接管后无旧接力", false, next.RelayActive);
            e.CheckEqual("接管后不接受旧结果", 0, e.Result.Routes.Count(x => x.Reason == "CG恢复自动重询"));
            return;
        }
        bool kept = mode != 3;
        foreach (int at in new[] { 10800, 11000 })
        {
            var s = After(e, at);
            e.CheckEqual($"{at} 接力活动", kept, s.RelayActive);
            e.CheckEqual($"{at} 接力游标", 0, s.RelayIndex);
            e.CheckEqual($"{at} 目标", kept ? 3000 : 10000, s.Goal.X);
            e.CheckEqual($"{at} 路径末点", s.Goal.ToString(), s.PathLast.ToString());
            e.CheckEqual($"{at} 发起人", "A", s.Owner);
        }
        if (mode is 1 or 2)
        {
            var s = After(e, 11200);
            e.CheckEqual("下一段目标", mode == 1 ? 4500 : 3000, s.Goal.X);
            e.CheckEqual("下一段末点", s.Goal.ToString(), s.PathLast.ToString());
            e.CheckEqual("下一段游标", mode == 1 ? 1 : 0, s.RelayIndex);
            e.CheckEqual("只有主动刷新发声", mode == 2 ? 1 : 0,
                e.Result.Speech.Count(x => x.TimeMs == 11200 && x.Text == "导航路线已刷新"));
        }
    }
}
