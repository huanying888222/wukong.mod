namespace WkAccess.RouteFollowCheck;

internal static partial class StartupRecoveryCases
{
    static void CheckStart(ReplayEngine e, Change change)
    {
        var r = e.Result;
        var s = r.FinalState;
        var afterA = r.Timeline.Single(t => t.Label == "Observe" && t.Args == "A 返回后").After;
        bool stopped = change is Change.Stop or Change.Unlock;
        if (change == Change.Throw)
        {
            e.CheckEqual("只注入一次投递异常", 1, r.Exceptions.Count);
            e.CheckEqual("投递异常类型", "InjectedDispatchException", r.Exceptions.FirstOrDefault()?.Type);
            e.CheckEqual("投递异常消息", "回放注入起步投递失败", r.Exceptions.FirstOrDefault()?.Message);
            e.CheckEqual("正式代码记录投递失败", 1, r.Logs.Count(l =>
                l.Message.Contains("起步投递异常") && l.Message.Contains("回放注入起步投递失败")));
        }
        if (stopped || change is Change.Later or Change.Throw)
        {
            e.CheckEqual("停止或投递异常后无发起人", "(null)", afterA.Owner);
            e.CheckEqual("旧结果未写入路径", 0, afterA.PathCount);
            e.CheckEqual("无遗留会话", "", afterA.Session);
            e.CheckEqual("无遗留任务", 0, afterA.SchedulerEntryCount);
            e.CheckEqual("起步确实停止", false, afterA.Following);
        }
        e.CheckEqual("有效起步播报次数", stopped ? 0 : 1, r.Speech.Count);
        e.CheckEqual("只接纳有效路线", stopped ? 0 : 1, r.Routes.Count);
        e.CheckEqual("登记次数", stopped ? 0 : 1, e.RegisteredEntries.Count);
        e.CheckEqual("任务数", stopped ? 0 : 1, s.SchedulerEntryCount);
        e.CheckEqual("无错误收尾", 0, r.Events.Count);
        if (stopped) return;
        string target = change == Change.WrongOwner ? "A" : change == Change.Triple ? "C" : "B";
        int x = target == "A" ? 2000 : target == "C" ? 9000 : 7000;
        e.CheckEqual("最终发起人", change == Change.SameOwner ? "A" : target, s.Owner);
        e.CheckEqual("最新目标名", target, s.TargetName);
        e.CheckEqual("最新目标坐标", x, s.Goal.X);
        e.CheckEqual("最新路线末点", x, s.PathLast.X);
        e.CheckEqual("最新路线全长", x, s.TotalCm);
        e.CheckEqual("仍跟随新目标", true, s.Following);
        e.CheckEqual("新起步内容", $"前往{target}，全长{x / 100}米", r.Speech.FirstOrDefault()?.Text);
        e.CheckEqual("重算采用最新目标", target, r.Routes.LastOrDefault()?.TargetName);
        var anchor = r.BeaconCalls.LastOrDefault(c => c.Method == "Update");
        e.CheckEqual("信标目标", x, anchor?.Data["goal"] is Vec3 goal ? goal.X : -1f);
        if (change == Change.Backup)
            e.CheckEqual("保留 B 备用点", 7500, s.BackupGoal.X);
    }

    static void CheckRelayStop(ReplayEngine e)
    {
        ScenarioHelpers.ExpectSpeechSequence(e, "仅保留停止前已发出的接力提示", "沿内置接力点行走");
        e.CheckEqual("取消的接力不能登记", 0, e.RegisteredEntries.Count);
        e.CheckEqual("取消的接力不能写回", 0, e.Result.FinalState.PathCount);
        e.CheckEqual("取消后不再切落脚点", 10000, e.Result.FinalState.Goal.X);
        e.CheckEqual("取消后不提交路线", 0, e.Result.Routes.Count);
    }

    static void CheckHeading(ReplayEngine e, string pawn)
    {
        var r = e.Result;
        e.CheckEqual("没有位置不报方向", pawn is "正常" or "原点" ? 1 : 0, r.Speech.Count(s => s.TimeMs == 10200));
        e.CheckEqual("恢复后只报一次正确朝向", "后，距离约50米",
            string.Join("|", r.Speech.Where(s => s.TimeMs == 10400).Select(s => s.Text)));
        e.CheckEqual("保留导航", true, r.FinalState.Following);
    }

    static void CheckStory(ReplayEngine e, int increase, string mode)
    {
        var r = e.Result;
        bool moved = increase > 10000 && mode is not ("无前距" or "换目标");
        bool running = !moved && mode is not ("到达" or "停止");
        long restored = mode == "连续" ? 10800 : 10600;
        if (mode != "直接")
        {
            var missing = r.Timeline.First(t => t.AtMs == 10400 && t.Kind == "tick");
            e.CheckEqual("缺角色时保留暂停", true, missing.After.CgPaused);
            e.CheckEqual("缺角色时不重启信标", 0, r.BeaconCalls.Count(c => c.Method == "ResetRoute" && c.TimeMs == 10400));
            e.CheckEqual("缺角色时不算路", 0, r.PathCalls.Count(c => c.TimeMs >= 10400 && c.TimeMs < restored));
        }
        var ev = r.Events.FirstOrDefault(x => x.Kind == "AutoStopped");
        e.CheckEqual("剧情推进次数", moved ? 1 : 0, r.Events.Count(x => x.Kind == "AutoStopped"));
        if (moved)
        {
            e.CheckEqual("事件内仍有发起人", "A", ev?.InsideState.Owner);
            e.CheckEqual("剧情推进原因", "剧情推进", ev?.Argument);
            e.CheckEqual("远处恢复不播报", 0, r.Speech.Count(s => s.TimeMs >= 10200));
        }
        e.CheckEqual("真正到达次数", mode == "到达" ? 1 : 0, r.Events.Count(x => x.Kind == "Arrived"));
        e.CheckEqual("恢复后的任务数", running ? 1 : 0, r.FinalState.SchedulerEntryCount);
        e.CheckEqual("恢复后的归属", running ? mode == "换目标" ? "B" : "A" : "(null)", r.FinalState.Owner);
        e.CheckEqual("恢复后的寻路次数", moved || mode == "停止" ? 1 : 2, r.PathCalls.Count);
        e.CheckEqual("主动请求只播一次刷新", mode == "主动" ? 1 : 0, r.Speech.Count(s => s.Text == "导航路线已刷新"));
    }
}
