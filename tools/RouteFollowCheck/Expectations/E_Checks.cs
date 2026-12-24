namespace WkAccess.RouteFollowCheck
{
    public static class E_Checks
    {
        static TimelineRecord? Tick(CaseResult r, long ms)
            => r.Timeline.LastOrDefault(t => t.Kind == "tick" && t.AtMs == ms);

        static TimelineRecord? Observe(CaseResult r, string label)
            => r.Timeline.LastOrDefault(t => t.Kind == "api" && t.Label == "Observe" && t.Args == label);

        static int RegisterCount(CaseResult r)
            => r.SchedulerRecords.Count(x => x.Kind == "register");

        static int TaskUnregisterCount(CaseResult r)
            => r.SchedulerRecords.Count(x => x.Kind == "unregister" && !string.IsNullOrEmpty(x.EntryId));

        public static void E11_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("三次目标三次寻路", 3, r.PathCalls.Count);
            engine.CheckEqual("始终只登记一个任务", 1, r.SchedulerRecords.Count(x => x.Kind == "register"));
            var obs = Observe(r, "切 C 后");
            engine.CheckEqual("当前目标 C", "C", obs?.After.TargetName);
            engine.CheckEqual("当前 owner C", "C", obs?.After.Owner);
            engine.CheckEqual("当前任务一个", 1, obs?.After.SchedulerEntryCount);
            engine.CheckEqual("切换不换会话", "session#1", obs?.After.Session);
        }

        public static void E12_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var calls = r.Timeline.Where(t => t.Kind == "api" && t.Label == "StopIfOwner").ToList();
            engine.CheckEqual("四次 StopIfOwner", 4, calls.Count);
            engine.CheckEqual("null 不停", true, calls.ElementAtOrDefault(0)?.After.Following);
            engine.CheckEqual("不同对象不停", true, calls.ElementAtOrDefault(1)?.After.Following);
            engine.CheckEqual("同名不同引用不停", true, calls.ElementAtOrDefault(2)?.After.Following);
            engine.CheckEqual("正确 owner 停止", false, calls.ElementAtOrDefault(3)?.After.Following);
            engine.CheckEqual("最后 owner 清空", "(null)", calls.ElementAtOrDefault(3)?.After.Owner);
            engine.CheckEqual("最后任务注销", 0, calls.ElementAtOrDefault(3)?.After.SchedulerEntryCount);
        }

        public static void E13_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var stops = r.Timeline.Where(t => t.Kind == "api" && t.Label == "Stop").ToList();
            engine.CheckEqual("Stop 调用两遍", 2, stops.Count);
            engine.CheckEqual("第一遍后停止", false, stops.ElementAtOrDefault(0)?.After.Following);
            engine.CheckEqual("第二遍后仍停止", false, stops.ElementAtOrDefault(1)?.After.Following);
            engine.CheckEqual("停止后重新登记任务", 2, r.SchedulerRecords.Count(x => x.Kind == "register"));
            engine.CheckEqual("B 正常到达", 1, r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("B 到达参数", "B", r.Events.FirstOrDefault(e => e.Kind == "Arrived")?.Argument);
            engine.CheckEqual("最终收尾", false, r.FinalState.Following);
        }

        public static void E21_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("干净 B 只有一次寻路", 1, r.PathCalls.Count);
            engine.CheckEqual("干净 B 没有刷新提示", 0, r.Speech.Count(s => s.Text == "导航路线已刷新"));
            engine.CheckEqual("第二拍没有新选路", 1, r.Routes.Count);
        }

        public static void E22_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("A 与 B 各一次寻路", 2, r.PathCalls.Count);
            engine.CheckEqual("B 不再多出迟到重询", 0,
                r.PathCalls.Count(p => p.Label == "B 迟到重询"));
            engine.CheckEqual("没有旧请求刷新播报", 0,
                r.Speech.Count(s => s.Text == "导航路线已刷新"));
            engine.CheckEqual("切换拍处理 B", true,
                Tick(r, 10200)?.After.TargetName == "B");
            engine.CheckEqual("B 会话仍继续", true, Tick(r, 10200)?.After.Following);
            engine.CheckEqual("没有遗留待消费重询", false, Tick(r, 10200)?.After.NeedRepath);
            engine.CheckEqual("B 是全新起步路线", "发起导航", r.Routes.LastOrDefault()?.Reason);
        }

        public static void E23_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("切换前 A 提示过", 1,
                r.Speech.Count(s => s.Text.Contains("还没到A 高差", StringComparison.Ordinal)));
            engine.CheckEqual("切换后 B 独立提示一次", 1,
                r.Speech.Count(s => s.Text == "还没到B 下方，目标在你下方，继续朝信标走"));
            engine.CheckEqual("B 提示发生在切换拍", 1,
                r.Speech.Count(s => s.TimeMs == 10200 && s.Text.Contains("还没到B 下方", StringComparison.Ordinal)));
            engine.CheckEqual("B 未误报到达", 0, r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("切换确实生效", "B 下方", Tick(r, 10200)?.After.TargetName);
        }

        public static void E24_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("切 B 后正常到达", 1, r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("到达的是 B", "B 目标", r.Events.FirstOrDefault(e => e.Kind == "Arrived")?.Argument);
            engine.CheckEqual("旧内置末端闸门已清", false, Tick(r, 10200)?.After.CacheRouteNarrow);
            engine.CheckEqual("旧末端点已清", "(0,0,0)", Tick(r, 10200)?.After.CacheEndPoint.ToString());
            engine.CheckEqual("切到 B 目标", "B 目标", Tick(r, 10200)?.After.TargetName);
            engine.CheckEqual("B 到达后收尾", false, Tick(r, 10200)?.After.Following);
            engine.CheckEqual("没有多余自动续航", 0,
                r.Speech.Count(s => s.Text == "自动续航"));
        }

        public static void E25_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("前后只纠正一次", 1,
                r.Speech.Count(s => s.Text.StartsWith("偏右1.0米", StringComparison.Ordinal)));
            engine.CheckEqual("切换后 200ms 不重复", 0, Tick(r, 10400)?.Speech.Count);
            engine.CheckEqual("侧别状态保持右", 1, Tick(r, 10400)?.After.NarrowWarnSide);
            engine.CheckEqual("记录首次纠偏时刻", 10200L, Tick(r, 10400)?.After.NarrowWarnTick);
            engine.CheckEqual("切到 B", "B", Tick(r, 10400)?.After.TargetName);
        }

        public static void E26_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("A 偏离重算在 13800", 1, r.Routes.Count(x => x.Reason == "偏离重规划" && x.TimeMs == 13800));
            engine.CheckEqual("14000 处理 B", 1,
                r.Routes.Count(x => x.Reason == "切换目标" && x.TimeMs == 14000));
            engine.CheckEqual("14000 后等待已清", 0L, Tick(r, 14000)?.After.NextStepAtMs);
            engine.CheckEqual("15800 不补算第二次", 0, r.Routes.Count(x => x.TimeMs == 15800));
            engine.CheckEqual("总共三次寻路", 3, r.PathCalls.Count);
            engine.CheckEqual("最终目标 B", "B", Tick(r, 15800)?.After.TargetName);
        }

        public static void E31_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("停后帧没有执行任务", 0, Tick(r, 10200)?.FiredEntries.Count ?? 0);
            engine.CheckEqual("停后帧没有新语音", 0, Tick(r, 10200)?.Speech.Count ?? 0);
            engine.CheckEqual("停后无任务", 0, r.FinalState.SchedulerEntryCount);
            engine.CheckEqual("停后只寻路一次", 1, r.PathCalls.Count);
        }

        public static void E32_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("强行旧委托让 B 到达", 1, r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("命中对象是 B", "B", r.Events.FirstOrDefault(e => e.Kind == "Arrived")?.Argument);
            engine.CheckEqual("B 已被收尾", false, r.FinalState.Following);
            engine.CheckEqual("寻路 A 与 B 各一次", 2, r.PathCalls.Count);
            engine.CheckEqual("目标仍是 B", "B", r.FinalState.TargetName);
        }

        public static void E33_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var ev = r.Events.FirstOrDefault(e => e.Kind == "Arrived");
            engine.CheckEqual("A 到达事件", 1, r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("事件内是 A", "A", ev?.InsideState.TargetName);
            engine.CheckEqual("处理程序返回时目标已是 B", "B", ev?.AfterHandlerState.TargetName);
            engine.CheckEqual("处理程序返回时 owner B", "B", ev?.AfterHandlerState.Owner);
            var obs = Observe(r, "事件后");
            engine.CheckEqual("A 收尾没有误停 B", true, obs?.After.Following);
            engine.CheckEqual("B 仍跟随", "B", obs?.After.TargetName);
        }

        public static void E34_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var queued = Observe(r, "排队后");
            var stopped = Observe(r, "停止后");
            var flushed = Observe(r, "冲刷后");
            var start = r.Timeline.Single(t => t.Label == "StartFollowTo");
            var dispatch = r.Timeline.Single(t => t.Label == "GameThread");
            engine.CheckTrue("停止与回调都在起步返回前，停止在先",
                stopped != null && start.NestedContextIds.Contains(stopped.Id)
                && start.NestedContextIds.Contains(dispatch.Id) && stopped.Seq < dispatch.Seq
                && dispatch.Seq < flushed?.Seq, "投递顺序错误");
            engine.CheckEqual("排队后 Following=true 但无任务", true, queued?.After.Following);
            engine.CheckEqual("排队后任务数", 0, queued?.After.SchedulerEntryCount);
            engine.CheckEqual("排队后会话身份已建立", true, !string.IsNullOrEmpty(queued?.After.Session));
            engine.CheckEqual("排队后发起人", "A", queued?.After.Owner);
            engine.CheckEqual("停止后 Following", false, stopped?.After.Following);
            engine.CheckEqual("停止后 owner 清空", "(null)", stopped?.After.Owner);
            engine.CheckEqual("停止后 session 清空", "", stopped?.After.Session);
            engine.CheckEqual("冲刷后任务数", 0, flushed?.After.SchedulerEntryCount);
            engine.CheckEqual("冲刷后 IsFollowing 仍 false", false, flushed?.After.Following);
            engine.CheckEqual("冲刷后 session 仍为空", "", flushed?.After.Session);
            engine.CheckEqual("冲刷后路径未算", 0, r.PathCalls.Count);
            engine.CheckEqual("冲刷后未登记任务", 0, RegisterCount(r));
            engine.CheckEqual("冲刷后未播起步", 0, r.Speech.Count);
            engine.CheckEqual("冲刷后无任务被调度", 0,
                r.SchedulerRecords.Count(x => x.Kind == "fire"));
            engine.CheckEqual("最终不跟随", false, r.FinalState.Following);
        }

        public static void E35_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var queued = Observe(r, "排队后");
            var stopped = Observe(r, "按 owner 停止后");
            var flushed = Observe(r, "冲刷后");
            var start = r.Timeline.Single(t => t.Label == "StartFollowTo");
            engine.CheckEqual("排队后会话已建立", true, !string.IsNullOrEmpty(queued?.After.Session));
            engine.CheckEqual("排队后 Following", true, queued?.After.Following);
            engine.CheckEqual("排队后任务为零", 0, queued?.After.SchedulerEntryCount);
            engine.CheckEqual("匹配 owner 后停止", false, stopped?.After.Following);
            engine.CheckEqual("匹配 owner 后清空", "(null)", stopped?.After.Owner);
            engine.CheckEqual("匹配 owner 后会话清空", "", stopped?.After.Session);
            engine.CheckTrue("匹配 StopIfOwner 在回调前执行", stopped != null && start.NestedContextIds.Contains(stopped.Id),
                "StopIfOwner 不在起步等待期间");
            engine.CheckEqual("冲刷后仍停止", false, flushed?.After.Following);
            engine.CheckEqual("冲刷后无任务", 0, flushed?.After.SchedulerEntryCount);
            engine.CheckEqual("冲刷后无路径", 0, r.PathCalls.Count);
            engine.CheckEqual("冲刷后无播报", 0, r.Speech.Count);
            engine.CheckEqual("没有登记任务", 0, RegisterCount(r));
            engine.CheckEqual("最终无任务", 0, r.FinalState.SchedulerEntryCount);
        }

        public static void E36_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var queued = Observe(r, "排队后");
            var unmatched = Observe(r, "不匹配后");
            var flushed = Observe(r, "冲刷后");
            var tick = Tick(r, 10200);
            engine.CheckEqual("排队后 Following", true, queued?.After.Following);
            engine.CheckEqual("不匹配后仍跟随", true, unmatched?.After.Following);
            engine.CheckEqual("不匹配后 owner 仍 A", "A", unmatched?.After.Owner);
            engine.CheckEqual("冲刷后任务恰好一个", 1, flushed?.After.SchedulerEntryCount);
            engine.CheckEqual("冲刷后 Running", "A", flushed?.After.TargetName);
            engine.CheckEqual("冲刷后 owner A", "A", flushed?.After.Owner);
            engine.CheckEqual("冲刷后会话保持", true, !string.IsNullOrEmpty(flushed?.After.Session));
            engine.CheckEqual("寻路恰好一次", 1, r.PathCalls.Count);
            engine.CheckEqual("起步寻路标签", "不匹配后 A 正常起步", r.PathCalls.FirstOrDefault()?.Label);
            engine.CheckEqual("起步语音一次", 1, r.Speech.Count(s => s.Text == "前往A，全长200米"));
            engine.CheckEqual("第二拍不重算", 1, r.PathCalls.Count);
            engine.CheckEqual("第二拍仍跟随", true, tick?.After.Following);
            engine.CheckEqual("登记任务一次", 1, RegisterCount(r));
            engine.CheckEqual("最终任务已注销", 1, TaskUnregisterCount(r));
            engine.CheckEqual("最终不跟随", false, r.FinalState.Following);
        }

        public static void E37_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var queued = Observe(r, "排队后");
            var stopped = Observe(r, "连续停止后");
            var flushed = Observe(r, "旧 A 放行后");
            var tick = Tick(r, 10200);
            engine.CheckEqual("排队后会话已建立", true, !string.IsNullOrEmpty(queued?.After.Session));
            engine.CheckEqual("连续停止后不跟随", false, stopped?.After.Following);
            engine.CheckEqual("连续停止后 owner 清空", "(null)", stopped?.After.Owner);
            engine.CheckEqual("连续停止后会话清空", "", stopped?.After.Session);
            engine.CheckEqual("旧 A 放行后不跟随", false, flushed?.After.Following);
            engine.CheckEqual("旧 A 放行后无任务", 0, flushed?.After.SchedulerEntryCount);
            engine.CheckEqual("旧 A 放行后无路径", 0, r.PathCalls.Count(p => p.TimeMs == 10000));
            engine.CheckEqual("B 寻路恰好一次", 1, r.PathCalls.Count);
            engine.CheckEqual("B 寻路标签", "B 正常起步", r.PathCalls.FirstOrDefault()?.Label);
            engine.CheckEqual("B 起步语音", 1, r.Speech.Count(s => s.Text == "前往B，全长300米"));
            engine.CheckEqual("旧 A 没有起步语音", 0,
                r.Speech.Count(s => s.Text.StartsWith("前往A", StringComparison.Ordinal)));
            engine.CheckEqual("B 第二拍仍跟随", true, tick?.After.Following);
            engine.CheckEqual("B 任务", "B", tick?.After.TargetName);
            engine.CheckEqual("登记任务一次", 1, RegisterCount(r));
            engine.CheckEqual("最终任务已注销", 1, TaskUnregisterCount(r));
        }

        public static void E38_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var queued = Observe(r, "排队后");
            var bStarted = Observe(r, "B 已启动");
            var flushed = Observe(r, "旧 A 放行后");
            var tick = Tick(r, 10200);
            engine.CheckEqual("排队后 Following", true, queued?.After.Following);
            engine.CheckTrue("B 先于旧 A 启动", bStarted != null && flushed != null && bStarted.Seq < flushed.Seq,
                "B 启动观察不在旧 A 放行之前");
            engine.CheckEqual("B 启动后目标 B", "B", bStarted?.After.TargetName);
            engine.CheckEqual("B 启动后 owner B", "B", bStarted?.After.Owner);
            engine.CheckEqual("B 启动后会话已建立", true, !string.IsNullOrEmpty(bStarted?.After.Session));
            engine.CheckEqual("B 启动后任务一个", 1, bStarted?.After.SchedulerEntryCount);
            engine.CheckEqual("旧 A 放行后仍为 B", "B", flushed?.After.TargetName);
            engine.CheckEqual("旧 A 放行后 owner B", "B", flushed?.After.Owner);
            engine.CheckEqual("旧 A 放行后任务不变", 1, flushed?.After.SchedulerEntryCount);
            engine.CheckEqual("旧 A 放行后会话不变", bStarted?.After.Session, flushed?.After.Session);
            engine.CheckEqual("寻路只有 B 一次", 1, r.PathCalls.Count);
            engine.CheckEqual("B 寻路标签", "B 在旧 A 之前启动", r.PathCalls.FirstOrDefault()?.Label);
            engine.CheckEqual("旧 A 未播报", 0,
                r.Speech.Count(s => s.Text.StartsWith("前往A", StringComparison.Ordinal)));
            engine.CheckEqual("B 起步语音", 1, r.Speech.Count(s => s.Text == "前往B，全长200米"));
            engine.CheckEqual("第二拍仍为 B", "B", tick?.After.TargetName);
            engine.CheckEqual("登记任务一次", 1, RegisterCount(r));
            engine.CheckEqual("旧 A 未注销 B 的任务", 0, TaskUnregisterCount(r));
            engine.CheckEqual("最终仍为 B", "B", r.FinalState.TargetName);
            engine.CheckEqual("最终任务一个", 1, r.FinalState.SchedulerEntryCount);
        }

        public static void E39_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var queued = Observe(r, "排队后");
            var switched = Observe(r, "直接切到 B 后");
            var flushed = Observe(r, "旧 A 冲刷后");
            var afterTick = Observe(r, "再驱动一拍后");
            engine.CheckEqual("排队后会话已建立", true, !string.IsNullOrEmpty(queued?.After.Session));
            engine.CheckEqual("切到 B 后会话未换", queued?.After.Session, switched?.After.Session);
            engine.CheckEqual("切到 B 后目标 B", "B", switched?.After.TargetName);
            engine.CheckEqual("切到 B 后 owner B", "B", switched?.After.Owner);
            engine.CheckEqual("切到 B 后尚未登记任务", 0, switched?.After.SchedulerEntryCount);
            engine.CheckEqual("旧 A 冲刷后任务一个", 1, flushed?.After.SchedulerEntryCount);
            engine.CheckEqual("旧 A 冲刷后目标 B", "B", flushed?.After.TargetName);
            engine.CheckEqual("旧 A 冲刷后 owner B", "B", flushed?.After.Owner);
            engine.CheckEqual("旧 A 冲刷后会话不变", queued?.After.Session, flushed?.After.Session);
            engine.CheckEqual("切目标只寻路一次", 1, r.PathCalls.Count);
            engine.CheckEqual("切目标寻路标签", "切到 B 后只算一次", r.PathCalls.FirstOrDefault()?.Label);
            engine.CheckEqual("切目标后第二拍不重算", 1, r.PathCalls.Count);
            engine.CheckEqual("再驱动一拍仍目标 B", "B", afterTick?.After.TargetName);
            engine.CheckEqual("再驱动一拍任务仍一个", 1, afterTick?.After.SchedulerEntryCount);
            engine.CheckEqual("B 起步只播一次", 1, r.Speech.Count(s => s.Text == "前往B，全长200米"));
            engine.CheckEqual("旧 A 没有播报", 0,
                r.Speech.Count(s => s.Text.StartsWith("前往A", StringComparison.Ordinal)));
            engine.CheckEqual("登记任务一次", 1, RegisterCount(r));
            engine.CheckEqual("旧 A 未注销任务", 0, TaskUnregisterCount(r));
            engine.CheckEqual("最终仍在 B", "B", r.FinalState.TargetName);
        }

        public static void E310_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var queued = Observe(r, "排队后");
            var stopped = Observe(r, "停止后");
            var flushed = Observe(r, "旧 A 先放行");
            var tick = Tick(r, 10200);
            engine.CheckEqual("排队后会话已建立", true, !string.IsNullOrEmpty(queued?.After.Session));
            engine.CheckEqual("停止后不跟随", false, stopped?.After.Following);
            engine.CheckEqual("先放行旧 A 后仍不跟随", false, flushed?.After.Following);
            engine.CheckEqual("先放行旧 A 后无任务", 0, flushed?.After.SchedulerEntryCount);
            engine.CheckEqual("旧 A 没有寻路", 0, r.PathCalls.Count(p => p.TimeMs == 10000));
            engine.CheckEqual("旧 A 没有播报", 0,
                r.Speech.Count(s => s.Text.StartsWith("前往A", StringComparison.Ordinal)));
            engine.CheckEqual("随后启动 B 恰好一次", 1, r.PathCalls.Count);
            engine.CheckEqual("B 寻路标签", "B 随后启动", r.PathCalls.FirstOrDefault()?.Label);
            engine.CheckEqual("B 起步语音", 1, r.Speech.Count(s => s.Text == "前往B，全长300米"));
            engine.CheckEqual("B 第二拍仍跟随", true, tick?.After.Following);
            engine.CheckEqual("B 目标", "B", tick?.After.TargetName);
            engine.CheckEqual("B 任务一个", 1, tick?.After.SchedulerEntryCount);
            engine.CheckEqual("登记任务一次", 1, RegisterCount(r));
            engine.CheckEqual("最终任务一个", 1, r.FinalState.SchedulerEntryCount);
        }

        public static void E41_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var ev = r.Events.FirstOrDefault(e => e.Kind == "Arrived");
            engine.CheckEqual("事件内 owner", "A", ev?.InsideState.Owner);
            engine.CheckEqual("监听器返回 owner", "A", ev?.AfterHandlerState.Owner);
            engine.CheckEqual("整拍结束 owner 空", "(null)", ev?.AfterTimelineState.Owner);
            engine.CheckEqual("最终不跟随", false, r.FinalState.Following);
        }

        public static void E42_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var ev = r.Events.FirstOrDefault(e => e.Kind == "AutoStopped");
            engine.CheckEqual("AutoStopped 参数", "剧情推进", ev?.Argument);
            engine.CheckEqual("AutoStopped 内 owner", "A", ev?.InsideState.Owner);
            engine.CheckEqual("监听器返回 owner", "A", ev?.AfterHandlerState.Owner);
            engine.CheckEqual("整拍结束 owner 空", "(null)", ev?.AfterTimelineState.Owner);
            engine.CheckEqual("最终不跟随", false, r.FinalState.Following);
        }

        public static void E43_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var ev = r.Events.FirstOrDefault(e => e.Kind == "Arrived");
            engine.CheckEqual("事件内 owner A", "A", ev?.InsideState.Owner);
            engine.CheckEqual("StopIfOwner 后监听器返回 owner 空", "(null)", ev?.AfterHandlerState.Owner);
            engine.CheckEqual("整拍结束不跟随", false, ev?.AfterTimelineState.Following);
            engine.CheckEqual("任务已注销", 0, r.FinalState.SchedulerEntryCount);
        }

        public static void E44_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var ev = r.Events.FirstOrDefault(e => e.Kind == "Arrived");
            engine.CheckEqual("事件内 owner A", "A", ev?.InsideState.Owner);
            engine.CheckEqual("监听器返回时目标 B", "B", ev?.AfterHandlerState.TargetName);
            engine.CheckEqual("监听器返回时 owner B", "B", ev?.AfterHandlerState.Owner);
            engine.CheckEqual("A 收尾后 Following", false, ev?.AfterTimelineState.Following);
            engine.CheckEqual("A 收尾后 owner 空", "(null)", ev?.AfterTimelineState.Owner);
            engine.CheckEqual("A 收尾后目标仍 B", "B", ev?.AfterTimelineState.TargetName);
        }
    }
}
