namespace WkAccess.RouteFollowCheck
{
    public static partial class A_Checks
    {
        // 正式库 287 条。红孩儿到夜叉王起终点相同，须跳过，另由 A2.5 核实。
        const int ExpectedLoadedRoutes = 287 - 1;

        static TimelineRecord? Tick(CaseResult r, long ms)
            => r.Timeline.LastOrDefault(x => x.Kind == "tick" && x.AtMs == ms);

        static int RegisterCount(CaseResult r)
            => r.SchedulerRecords.Count(x => x.Kind == "register");

        static void CheckStartupFailureCleanup(ReplayEngine engine, CaseResult r, string label)
        {
            engine.CheckEqual($"{label}：CurrentOwner 清空", "(null)", r.FinalState.Owner);
            engine.CheckEqual($"{label}：会话清空", "", r.FinalState.Session);
            engine.CheckEqual($"{label}：任务引用清空", "", r.FinalState.TickEntry);
            engine.CheckEqual($"{label}：调度任务为零", 0, r.FinalState.SchedulerEntryCount);
            engine.CheckEqual($"{label}：备用点清空", false, r.FinalState.HasBackupGoal);
            engine.CheckEqual($"{label}：停止标志未被全局置位", false, r.FinalState.StopFlag);
            engine.CheckEqual($"{label}：未全局挂起信标", false,
                r.BeaconCalls.Any(b => b.Method == "SuspendRoute"));
            engine.CheckEqual($"{label}：未走全局收尾", false,
                r.AutoPathCalls.Any(a => a.Method == "OnRouteStopped"));
        }

        public static void A11_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            void EQ(string name, object? expected, object? actual, string context = "")
                => engine.CheckEqual(name, expected, actual, context);

            var register = r.SchedulerRecords.FirstOrDefault(x => x.Kind == "register");
            var arrival = r.Events.FirstOrDefault(x => x.Kind == "Arrived");
            var tick10199 = r.Timeline.FirstOrDefault(x => x.Kind == "tick" && x.AtMs == 10199);
            var tick10200 = r.Timeline.FirstOrDefault(x => x.Kind == "tick" && x.AtMs == 10200);
            var tick10400 = r.Timeline.FirstOrDefault(x => x.Kind == "tick" && x.AtMs == 10400);
            var tick10000 = r.Timeline.FirstOrDefault(x => x.Kind == "tick" && x.AtMs == 10000);
            var afterTicks = r.Timeline.Where(x => x.Kind == "tick" && x.AtMs >= 10600).ToList();

            EQ("起步只说一次", 1, r.Speech.Count(s => s.Text == "前往测试点，全长100米"));
            EQ("起步 interrupt", false, r.Speech.FirstOrDefault(s => s.Text == "前往测试点，全长100米")?.Interrupt);
            EQ("注册 200ms 任务", 200, register?.IntervalMs);
            EQ("任务名", "[路线跟随] 每 200ms 一拍", register?.Name);
            EQ("首次 10000 立即执行", true, tick10000?.FiredEntries.Count > 0);
            EQ("10199 不执行", 0, tick10199?.FiredEntries.Count ?? 0);
            EQ("10199 无语音", 0, tick10199?.Speech.Count ?? 0);
            EQ("10200 半程语音", "前，50米", string.Join(" ｜ ", tick10200?.Speech ?? new List<string>()));
            EQ("半程 interrupt", true, r.Speech.FirstOrDefault(s => s.Text == "前，50米")?.Interrupt);
            EQ("半程不追加剩余50米", 0, r.Speech.Count(s => s.Text.StartsWith("剩余50米", StringComparison.Ordinal)));
            EQ("到达只说一次", 1, r.Speech.Count(s => s.Text == "已到达测试点"));
            EQ("到达 interrupt", false, r.Speech.FirstOrDefault(s => s.Text == "已到达测试点")?.Interrupt);
            EQ("Arrived 一次", 1, r.Events.Count(e => e.Kind == "Arrived"));
            EQ("Arrived 参数 A", "测试点", arrival?.Argument);
            EQ("事件内 owner 为 A", "A", arrival?.InsideState.Owner);
            EQ("事件内仍 Following", true, arrival?.InsideState.Following);
            EQ("事件内任务仍在", "task#1", arrival?.InsideState.TickEntry);
            EQ("到达整拍后 Following=false", false, arrival?.AfterTimelineState.Following);
            EQ("到达整拍后 owner 为空", "(null)", arrival?.AfterTimelineState.Owner);
            EQ("到达整拍后任务注销", "", arrival?.AfterTimelineState.TickEntry);
            EQ("到达整拍后调度无任务", 0, arrival?.AfterTimelineState.SchedulerEntryCount);
            EQ("最终 IsFollowing", false, r.FinalState.Following);
            EQ("最终 CurrentOwner", "(null)", r.FinalState.Owner);
            EQ("最终任务数", 0, r.FinalState.SchedulerEntryCount);
            EQ("到达后两拍无语音", 0, afterTicks.Sum(t => t.Speech.Count));
            EQ("到达后两拍无执行任务", 0, afterTicks.Sum(t => t.FiredEntries.Count));
            EQ("寻路正好一次", 1, r.PathCalls.Count);
            EQ("寻路约定匹配", true, r.PathCalls.FirstOrDefault()?.Matched);
            EQ("返回三点", 3, r.PathCalls.FirstOrDefault()?.ReturnedPoints.Count);
            EQ("选路原因", "发起导航", r.Routes.FirstOrDefault()?.Reason);
            EQ("选路模式", "NavMesh", r.Routes.FirstOrDefault()?.Mode);
            EQ("选路三点", 3, r.Routes.FirstOrDefault()?.Path.Count);
            EQ("最后有 SuspendRoute", true,
                r.BeaconCalls.LastOrDefault()?.Method == "SuspendRoute");
            EQ("无 AutoStopped", 0, r.Events.Count(e => e.Kind == "AutoStopped"));
        }

        public static void A12_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("没有角色只说未找到目标", 1,
                r.Speech.Count(s => s.Text == "未找到目标"));
            engine.CheckEqual("未找到目标 interrupt", true,
                r.Speech.FirstOrDefault(s => s.Text == "未找到目标")?.Interrupt);
            engine.CheckEqual("没有注册任务", 0, r.SchedulerRecords.Count(x => x.Kind == "register"));
            engine.CheckEqual("最终不是跟随", false, r.FinalState.Following);
            engine.CheckEqual("没有任务", "", r.FinalState.TickEntry);
            engine.CheckEqual("没有 session", "", r.FinalState.Session);
            engine.CheckEqual("没有发起寻路", 0, r.PathCalls.Count);
            engine.CheckEqual("没有任务被调度", 0, r.SchedulerRecords.Count(x => x.Kind == "fire"));
            CheckStartupFailureCleanup(engine, r, "A1.2");
        }

        public static void A13_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("销毁角色只说未找到目标", 1,
                r.Speech.Count(s => s.Text == "未找到目标"));
            engine.CheckEqual("销毁角色不注册任务", 0, r.SchedulerRecords.Count(x => x.Kind == "register"));
            engine.CheckEqual("销毁角色不寻路", 0, r.PathCalls.Count);
            engine.CheckEqual("最终不跟随", false, r.FinalState.Following);
            engine.CheckEqual("最终角色状态记录为 destroyed", "destroyed", r.FinalState.PawnState);
            CheckStartupFailureCleanup(engine, r, "A1.3");
        }

        public static void A14_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("主备共两次寻路", 2, r.PathCalls.Count);
            engine.CheckEqual("第一次是主路", "主路", r.PathCalls.ElementAtOrDefault(0)?.Label);
            engine.CheckEqual("第二次是备用", "备用", r.PathCalls.ElementAtOrDefault(1)?.Label);
            engine.CheckEqual("备用的终点", "(1500,0,0)", r.PathCalls.ElementAtOrDefault(1)?.Goal.ToString());
            engine.CheckEqual("两次都返回 Null", "Null,Null",
                string.Join(",", r.PathCalls.Select(p => p.ActualKind)));
            engine.CheckEqual("备用点只用一次并清掉", false, r.FinalState.HasBackupGoal);
            engine.CheckEqual("播报没有可走路径", 1,
                r.Speech.Count(s => s.Text == "到测试点没有可走路径，目标大致在前方20米"));
            engine.CheckEqual("无任务注册", 0, r.SchedulerRecords.Count(x => x.Kind == "register"));
            engine.CheckEqual("不是跟随", false, r.FinalState.Following);
            CheckStartupFailureCleanup(engine, r, "A1.4");
        }

        public static void A15_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("异常被外层记录一次", 1, r.Exceptions.Count);
            engine.CheckEqual("异常来自主路脚本", "FindPathToLocation[脚本异常]", r.Exceptions.FirstOrDefault()?.Source);
            engine.CheckEqual("异常类型", "InvalidOperationException", r.Exceptions.FirstOrDefault()?.Type);
            engine.CheckEqual("异常是约定的", true, r.Exceptions.FirstOrDefault()?.Expected);
            engine.CheckEqual("主备共两次寻路", 2, r.PathCalls.Count);
            engine.CheckEqual("主路约定 Throw", "Throw", r.PathCalls.FirstOrDefault()?.ExpectedKind);
            engine.CheckEqual("异常没有让工具失败", false, r.ToolErrors.Count > 0);
            engine.CheckEqual("最终不是跟随", false, r.FinalState.Following);
            engine.CheckEqual("没有注册任务", 0, r.SchedulerRecords.Count(x => x.Kind == "register"));
            CheckStartupFailureCleanup(engine, r, "A1.5");
        }

        public static void A16_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("主路返回空列表", "EmptyList", r.PathCalls.ElementAtOrDefault(0)?.ActualKind);
            engine.CheckEqual("备用返回单点", "SinglePoint", r.PathCalls.ElementAtOrDefault(1)?.ActualKind);
            engine.CheckEqual("备用单点只含一点", 1, r.PathCalls.ElementAtOrDefault(1)?.ReturnedPoints.Count);
            engine.CheckEqual("最终没有跟随", false, r.FinalState.Following);
            engine.CheckEqual("没有任务注册", 0, r.SchedulerRecords.Count(x => x.Kind == "register"));
            engine.CheckEqual("仍然播报没有可走路径", 1,
                r.Speech.Count(s => s.Text.StartsWith("到测试点没有可走路径", StringComparison.Ordinal)));
            CheckStartupFailureCleanup(engine, r, "A1.6");
        }

        public static void A17_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var before = Tick(r, 10000);
            var missing = Tick(r, 10200);
            engine.CheckEqual("角色为空前没有到达", 0, r.Events.Count(e => e.Kind == "Arrived" && e.TimeMs < 10200));
            engine.CheckEqual("角色为空拍角色读数", "null", missing?.After.PawnState);
            engine.CheckEqual("角色为空拍仍跟随", true, missing?.After.Following);
            engine.CheckEqual("角色为空拍发起人不变", "A", missing?.After.Owner);
            engine.CheckEqual("角色为空拍会话不变", before?.After.Session, missing?.After.Session);
            engine.CheckEqual("角色为空拍任务不变", before?.After.TickEntry, missing?.After.TickEntry);
            engine.CheckEqual("角色为空拍路线不变", before?.After.PathSignature, missing?.After.PathSignature);
            engine.CheckEqual("角色为空拍调度任务仍在", before?.After.SchedulerEntryCount,
                missing?.After.SchedulerEntryCount);
            engine.CheckEqual("角色为空拍无播报", 0, missing?.Speech.Count ?? 0);
            engine.CheckEqual("角色为空拍无到达事件", 0,
                r.Events.Count(e => e.Kind == "Arrived" && e.TimeMs == 10200));
            engine.CheckEqual("角色为空拍无自动停止", 0, r.Events.Count(e => e.Kind == "AutoStopped"));
            engine.CheckEqual("角色为空拍不更新信标位置", false,
                r.BeaconCalls.Any(b => b.TimeMs == 10200 && b.Method == "Update"));
            engine.CheckEqual("角色为空拍不检查附近标记", false,
                r.RouteMarksCalls.Any(c => c.TimeMs == 10200));
            engine.CheckEqual("没有额外寻路", 1, r.PathCalls.Count);
            engine.CheckEqual("未累计偏离", 0, missing?.After.OffRouteCount);
            engine.CheckEqual("未累计换层重算", 0, missing?.After.FloorReplanCount);
            engine.CheckEqual("最终仍跟随", true, r.FinalState.Following);
            engine.CheckEqual("最终 CurrentOwner", "A", r.FinalState.Owner);
        }

        public static void A18_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("起步失败后 Following", false, r.FinalState.Following);
            engine.CheckEqual("起步失败后任务为零", 0, r.FinalState.SchedulerEntryCount);
            engine.CheckEqual("未找到目标的播报", 1, r.Speech.Count(s => s.Text == "未找到目标"));
            engine.CheckEqual("起步失败不寻路", 0, r.PathCalls.Count);
            engine.CheckEqual("起步失败不注册任务", 0, RegisterCount(r));
            CheckStartupFailureCleanup(engine, r, "A1.8");
        }

        public static void A19_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var before = Tick(r, 10000);
            var missing = Tick(r, 10200);
            engine.CheckEqual("销毁前没有到达", 0, r.Events.Count(e => e.Kind == "Arrived" && e.TimeMs < 10200));
            engine.CheckEqual("已销毁拍角色读数", "destroyed", missing?.After.PawnState);
            engine.CheckEqual("已销毁拍仍跟随", true, missing?.After.Following);
            engine.CheckEqual("已销毁拍发起人不变", "A", missing?.After.Owner);
            engine.CheckEqual("已销毁拍会话不变", before?.After.Session, missing?.After.Session);
            engine.CheckEqual("已销毁拍任务不变", before?.After.TickEntry, missing?.After.TickEntry);
            engine.CheckEqual("已销毁拍路线不变", before?.After.PathSignature, missing?.After.PathSignature);
            engine.CheckEqual("已销毁拍无播报", 0, missing?.Speech.Count ?? 0);
            engine.CheckEqual("已销毁拍无到达事件", 0,
                r.Events.Count(e => e.Kind == "Arrived" && e.TimeMs == 10200));
            engine.CheckEqual("已销毁拍无自动停止", 0, r.Events.Count(e => e.Kind == "AutoStopped"));
            engine.CheckEqual("已销毁拍不更新信标位置", false,
                r.BeaconCalls.Any(b => b.TimeMs == 10200 && b.Method == "Update"));
            engine.CheckEqual("已销毁拍不检查附近标记", false,
                r.RouteMarksCalls.Any(c => c.TimeMs == 10200));
            engine.CheckEqual("没有额外寻路", 1, r.PathCalls.Count);
            engine.CheckEqual("最终仍跟随", true, r.FinalState.Following);
            engine.CheckEqual("最终 CurrentOwner", "A", r.FinalState.Owner);
        }

        public static void A110_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var atOrigin = Tick(r, 10000);
            var arrival = r.Events.FirstOrDefault(e => e.Kind == "Arrived");
            engine.CheckEqual("原点拍角色有效", "alive", atOrigin?.After.PawnState);
            engine.CheckEqual("原点拍已记录高度", 0.0, atOrigin?.After.LastTickZ);
            engine.CheckEqual("原点拍仍跟随", true, atOrigin?.After.Following);
            engine.CheckEqual("原点拍发起人", "A", atOrigin?.After.Owner);
            engine.CheckEqual("原点拍任务已登记", "task#1", atOrigin?.After.TickEntry);
            engine.CheckEqual("原点拍更新了信标位置", true,
                r.BeaconCalls.Any(b => b.TimeMs == 10000 && b.Method == "Update"));
            engine.CheckEqual("原点拍检查了附近标记", true,
                r.RouteMarksCalls.Any(c => c.TimeMs == 10000
                    && c.Player.X == 0f && c.Player.Y == 0f && c.Player.Z == 0f));
            engine.CheckEqual("原点拍尚未到达", 0,
                r.Events.Count(e => e.Kind == "Arrived" && e.TimeMs == 10000));
            engine.CheckEqual("到达恰好一次", 1, r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("到达时间", 10200L, arrival?.TimeMs);
            engine.CheckEqual("到达事件内角色有效", "alive", arrival?.InsideState.PawnState);
            engine.CheckEqual("到达事件内发起人", "A", arrival?.InsideState.Owner);
            engine.CheckEqual("到达后不跟随", false, r.FinalState.Following);
            engine.CheckEqual("到达后任务注销", 0, r.FinalState.SchedulerEntryCount);
            engine.CheckEqual("起点播报", 1, r.Speech.Count(s => s.Text == "前往测试点，全长10米"));
            engine.CheckEqual("寻路恰好一次", 1, r.PathCalls.Count);
        }

        public static void A111_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var before = Tick(r, 10000);
            var missing1 = Tick(r, 10200);
            var missing2 = Tick(r, 10400);
            var restored = Tick(r, 10600);
            engine.CheckEqual("两拍缺失均无到达", 0,
                r.Events.Count(e => e.Kind == "Arrived" && e.TimeMs <= 10400));
            engine.CheckEqual("第一拍为空", "null", missing1?.After.PawnState);
            engine.CheckEqual("第二拍为空", "null", missing2?.After.PawnState);
            engine.CheckEqual("第一拍不播报", 0, missing1?.Speech.Count ?? 0);
            engine.CheckEqual("第二拍不播报", 0, missing2?.Speech.Count ?? 0);
            engine.CheckEqual("第一拍仍跟随", true, missing1?.After.Following);
            engine.CheckEqual("第二拍仍跟随", true, missing2?.After.Following);
            engine.CheckEqual("第一拍任务仍在", true, missing1?.After.SchedulerEntryCount == 1);
            engine.CheckEqual("第二拍任务仍在", true, missing2?.After.SchedulerEntryCount == 1);
            engine.CheckEqual("恢复拍角色有效", "alive", restored?.After.PawnState);
            engine.CheckEqual("恢复拍仍跟随", true, restored?.After.Following);
            engine.CheckEqual("恢复拍会话未换", before?.After.Session, restored?.After.Session);
            engine.CheckEqual("恢复拍继续处理位置", true,
                r.RouteMarksCalls.Any(c => c.TimeMs == 10600));
            engine.CheckEqual("恢复拍没有到达", 0,
                r.Events.Count(e => e.Kind == "Arrived" && e.TimeMs == 10600));
            engine.CheckEqual("恢复拍无播报", 0, restored?.Speech.Count ?? 0);
            engine.CheckEqual("没有额外寻路", 1, r.PathCalls.Count);
            engine.CheckEqual("最终仍跟随", true, r.FinalState.Following);
        }

        public static void A112_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var missing = Tick(r, 10200);
            var stop = r.Timeline.Single(t => t.Label == "Stop");
            var afterStop = Tick(r, 10400);
            engine.CheckEqual("缺失拍仍跟随", true, missing?.After.Following);
            engine.CheckEqual("Stop 后不跟随", false, stop.After.Following);
            engine.CheckEqual("Stop 后发起人清空", "(null)", stop.After.Owner);
            engine.CheckEqual("Stop 后会话清空", "", stop.After.Session);
            engine.CheckEqual("Stop 后任务注销", 0, stop.After.SchedulerEntryCount);
            engine.CheckEqual("Stop 挂起本次路线信标", true,
                r.BeaconCalls.Any(b => b.Method == "SuspendRoute" && b.TimeMs == 10300));
            engine.CheckEqual("停后一拍无执行任务", 0, afterStop?.FiredEntries.Count ?? 0);
            engine.CheckEqual("停后一拍无播报", 0, afterStop?.Speech.Count ?? 0);
            engine.CheckEqual("角色为空期间无到达", 0, r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("寻路仍只有起步一次", 1, r.PathCalls.Count);
            engine.CheckEqual("最终不跟随", false, r.FinalState.Following);
        }

        public static void A113_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var requested = r.Timeline.Single(t => t.Label == "RequestRepath");
            var waiting = Tick(r, 10400);
            var restored = Tick(r, 10600);
            var repathRoute = r.Routes.LastOrDefault();
            engine.CheckEqual("请求重询旗子置位", true, requested.After.NeedRepath);
            engine.CheckEqual("缺失拍不消费重询", true, waiting?.After.NeedRepath);
            engine.CheckEqual("缺失拍仍不静默", false, waiting?.After.RepathSilent);
            engine.CheckEqual("缺失拍无播报", 0, waiting?.Speech.Count ?? 0);
            engine.CheckEqual("恢复前没有新增寻路", 0, r.PathCalls.Count(p => p.TimeMs >= 10300 && p.TimeMs < 10600));
            engine.CheckEqual("恢复后完成重询", 2, r.PathCalls.Count);
            engine.CheckEqual("重询起点为恢复位置", "(3000,0,0)", repathRoute?.Origin.ToString());
            engine.CheckEqual("重询终点", "(100,0,0)", repathRoute?.Goal.ToString());
            engine.CheckEqual("重询原因", "玩家主动重询", repathRoute?.Reason);
            engine.CheckEqual("重询在恢复拍执行", 10600L, repathRoute?.TimeMs);
            engine.CheckEqual("恢复拍不再待重询", false, restored?.After.NeedRepath);
            engine.CheckEqual("刷新播报一次", 1, r.Speech.Count(s => s.Text == "导航路线已刷新"));
            engine.CheckEqual("到达未提前", 0, r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("最终仍在跟随", true, r.FinalState.Following);
        }

        public static void A114_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var cgTick = Tick(r, 10200);
            var cgEndMissing = Tick(r, 10400);
            var restored = Tick(r, 10600);
            engine.CheckEqual("CG 拍已挂起", true, cgTick?.After.CgPaused);
            engine.CheckEqual("CG 结束拍角色仍为空", "null", cgEndMissing?.After.PawnState);
            engine.CheckEqual("缺角色时保留剧情距离", cgTick?.After.CgStartDistCm, cgEndMissing?.After.CgStartDistCm);
            engine.CheckEqual("缺角色时等待剧情恢复判断", true, cgEndMissing?.After.CgPaused);
            engine.CheckEqual("缺角色时不提前请求刷新", false, cgEndMissing?.After.NeedRepath);
            engine.CheckEqual("恢复有效角色后才退出暂停", false, restored?.After.CgPaused);
            engine.CheckEqual("CG 结束拍仍跟随", true, cgEndMissing?.After.Following);
            engine.CheckEqual("CG 结束拍发起人不变", "A", cgEndMissing?.After.Owner);
            engine.CheckEqual("CG 结束拍无播报", 0, cgEndMissing?.Speech.Count ?? 0);
            engine.CheckEqual("CG 结束拍不寻路", 0, r.PathCalls.Count(p => p.TimeMs == 10400));
            engine.CheckEqual("CG 结束拍未自动停止", 0, r.Events.Count(e => e.Kind == "AutoStopped"));
            engine.CheckEqual("恢复后静默重询一次", 2, r.PathCalls.Count);
            engine.CheckEqual("恢复后重询原因", "CG恢复自动重询", r.Routes.LastOrDefault()?.Reason);
            engine.CheckEqual("恢复后不再待重询", false, restored?.After.NeedRepath);
            engine.CheckEqual("静默恢复不刷新播报", 0, r.Speech.Count(s => s.Text == "导航路线已刷新"));
            engine.CheckEqual("静默恢复无无路径播报", 0,
                r.Speech.Count(s => s.Text.StartsWith("到测试点没有可走路径", StringComparison.Ordinal)));
            engine.CheckEqual("最终仍在跟随", true, r.FinalState.Following);
        }

        public static void A115_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var arrival = r.Events.FirstOrDefault(e => e.Kind == "Arrived");
            engine.CheckEqual("缺失和恢复期间都没有到达", 0,
                r.Events.Count(e => e.Kind == "Arrived" && e.TimeMs < 10800));
            engine.CheckEqual("到达恰好一次", 1, r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("到达时间", 10800L, arrival?.TimeMs);
            engine.CheckEqual("到达事件内角色有效", "alive", arrival?.InsideState.PawnState);
            engine.CheckEqual("到达事件内发起人", "A", arrival?.InsideState.Owner);
            engine.CheckEqual("到达语音一次", 1, r.Speech.Count(s => s.Text == "已到达测试点"));
            engine.CheckEqual("到达后不跟随", false, r.FinalState.Following);
            engine.CheckEqual("到达后任务注销", 0, r.FinalState.SchedulerEntryCount);
            engine.CheckEqual("到达后 CurrentOwner 清空", "(null)", r.FinalState.Owner);
            engine.CheckEqual("最后两拍无额外播报", 0,
                r.Timeline.Where(t => t.Kind == "tick" && t.AtMs >= 11000).Sum(t => t.Speech.Count));
            engine.CheckEqual("没有额外寻路", 1, r.PathCalls.Count);
        }

        public static void A116_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var starts = r.Timeline.Where(t => t.Label == "StartFollowTo").ToList();
            var aAfter = starts.ElementAtOrDefault(0)?.After;
            var bAfter = starts.ElementAtOrDefault(1)?.After;
            var failed = r.Timeline.LastOrDefault(t => t.Label == "Observe" && t.Args == "A 失败后");
            engine.CheckEqual("A 失败后不跟随", false, failed?.After.Following);
            engine.CheckEqual("A 失败后发起人清空", "(null)", failed?.After.Owner);
            engine.CheckEqual("A 失败后会话清空", "", failed?.After.Session);
            engine.CheckEqual("A 失败后没有任务", 0, failed?.After.SchedulerEntryCount);
            engine.CheckEqual("A 没有发起寻路", 0, r.PathCalls.Count(p => p.Goal.X == 2000));
            engine.CheckEqual("B 正常启动并登记", 1, bAfter?.SchedulerEntryCount);
            engine.CheckEqual("B 发起人", "B", bAfter?.Owner);
            engine.CheckEqual("B 目标", "B", bAfter?.TargetName);
            engine.CheckEqual("B 会话已建立", true, !string.IsNullOrEmpty(bAfter?.Session));
            engine.CheckEqual("真实寻路只有 B 一次", 1, r.PathCalls.Count);
            engine.CheckEqual("B 寻路约定", "B 正常起步", r.PathCalls.FirstOrDefault()?.Label);
            engine.CheckEqual("B 路线目标", "B", r.Routes.FirstOrDefault()?.TargetName);
            engine.CheckEqual("失败提示保留", 1, r.Speech.Count(s => s.Text == "未找到目标"));
            engine.CheckEqual("B 起步播报", 1, r.Speech.Count(s => s.Text == "前往B，全长50米"));
            engine.CheckEqual("起步失败后停顿的一拍无播报", 0,
                Tick(r, 10200)?.Speech.Count(s => s != "前往B，全长50米") ?? 0);
            engine.CheckEqual("最终停止", false, r.FinalState.Following);
        }

        public static void A117_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var exception = r.Exceptions.FirstOrDefault();
            engine.CheckEqual("注入异常恰好一次", 1, r.Exceptions.Count);
            engine.CheckEqual("异常来自朗读边界", "A11yTolk.Speak[脚本异常]", exception?.Source);
            engine.CheckEqual("异常类型", "InjectedSpeechException", exception?.Type);
            engine.CheckEqual("异常为约定注入", true, exception?.Expected);
            engine.CheckEqual("异常后不跟随", false, r.FinalState.Following);
            engine.CheckEqual("异常后无任务", 0, r.FinalState.SchedulerEntryCount);
            engine.CheckEqual("异常后无注册", 0, RegisterCount(r));
            engine.CheckEqual("异常后无播报", 0, r.Speech.Count);
            engine.CheckEqual("已执行一次寻路", 1, r.PathCalls.Count);
            engine.CheckEqual("异常被外层记录", 1,
                r.Logs.Count(l => l.Level == "ERROR" && l.Message.Contains("起步异常", StringComparison.Ordinal)));
            engine.CheckEqual("后续拍无执行任务", 0, Tick(r, 10200)?.FiredEntries.Count ?? 0);
            CheckStartupFailureCleanup(engine, r, "A1.17");
        }

        static string PathText(IEnumerable<Vec3> points)
            => string.Join(" ", points.Select(p => p.ToString()));

        static string PathText(IEnumerable<FVector> points)
            => string.Join(" ", points.Select(p => new Vec3(p.X, p.Y, p.Z).ToString()));

        static void CheckBuiltRoute(ReplayEngine engine, string fragment, bool reverse)
        {
            var route = RouteLibrary.FindByNote(RouteLibrary.Snapshot(), fragment);
            var r = engine.Result;
            var expected = reverse
                ? route.Points.AsEnumerable().Reverse().ToList()
                : route.Points;
            engine.CheckEqual("正式库加载总数", ExpectedLoadedRoutes, r.FinalState.LoadedRouteCount);
            engine.CheckEqual("走内置分支", "内置", r.Routes.FirstOrDefault()?.Mode);
            engine.CheckEqual("选路原因", "发起导航", r.Routes.FirstOrDefault()?.Reason);
            engine.CheckEqual("选中点序与预期一致", PathText(expected),
                PathText(r.Routes.FirstOrDefault()?.Path ?? new List<Vec3>()));
            engine.CheckEqual("走内置时不调用 NavMesh", 0, r.PathCalls.Count);
            engine.CheckEqual("到达事件一次", 1, r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("白名单目标名", "测试点", r.Events.FirstOrDefault(e => e.Kind == "Arrived")?.Argument);
            engine.CheckEqual("到达后不跟随", false, r.FinalState.Following);
            engine.CheckEqual("到达后任务为零", 0, r.FinalState.SchedulerEntryCount);
        }

        public static void A21_Check(ReplayEngine engine)
            => CheckBuiltRoute(engine, "褐铁战车 → 灰烬林-春秋寨", false);

        public static void A22_Check(ReplayEngine engine)
            => CheckBuiltRoute(engine, "褐铁战车 → 灰烬林-春秋寨", true);

        public static void A23_Check(ReplayEngine engine)
            => CheckBuiltRoute(engine, "兰喜村-朱家大院 → 盘丝洞落点", false);

        public static void A24_Check(ReplayEngine engine)
        {
            var route = RouteLibrary.FindByNote(RouteLibrary.Snapshot(), "兰喜村-朱家大院 → 盘丝洞落点");
            var r = engine.Result;
            var originalReversed = PathText(route.Points.AsEnumerable().Reverse());
            engine.CheckTrue("没有反用原单向线", r.Routes.All(x => PathText(x.Path) != originalReversed),
                "出现了原单向线反向点序");
            engine.CheckEqual("合法回程走 NavMesh", "NavMesh", r.Routes.FirstOrDefault()?.Mode);
            engine.CheckEqual("合法回程点序", PathText(new[] { route.To, route.From }),
                PathText(r.Routes.FirstOrDefault()?.Path ?? new List<Vec3>()));
            engine.CheckEqual("合法回程一次寻路", 1, r.PathCalls.Count);
            engine.CheckEqual("回程寻路被约定匹配", true, r.PathCalls.FirstOrDefault()?.Matched);
            engine.CheckEqual("回程到达一次", 1, r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("回程最终不跟随", false, r.FinalState.Following);
            engine.CheckEqual("正式库加载总数", ExpectedLoadedRoutes, r.FinalState.LoadedRouteCount);
        }

        public static void A25_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var routes = RouteLibrary.Snapshot();
            engine.CheckEqual("正式库加载总数", ExpectedLoadedRoutes, routes.Count);
            engine.CheckTrue("同坐标路线未进入内存库",
                routes.All(x => !x.Note.Contains("红孩儿（从陨砖坑可导航到此） → 夜叉王", StringComparison.Ordinal)),
                "读取器把同坐标路线装入了库");
            engine.CheckEqual("只尝试一次 NavMesh", 1, r.PathCalls.Count);
            engine.CheckEqual("该次寻路返回空", "Null", r.PathCalls.FirstOrDefault()?.ActualKind);
            engine.CheckEqual("没有选内置路线", 0, r.Routes.Count);
            engine.CheckEqual("没有沿内置路线播报", 0,
                r.Speech.Count(s => s.Text.Contains("沿内置路线", StringComparison.Ordinal)));
            engine.CheckEqual("没有报到达", 0,
                r.Speech.Count(s => s.Text.StartsWith("已到达", StringComparison.Ordinal)));
            engine.CheckEqual("最终不跟随", false, r.FinalState.Following);
            CheckStartupFailureCleanup(engine, r, "A2.5");
        }

        public static void A31_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("1000 厘米等号命中内置路线", "内置", r.Routes.FirstOrDefault()?.Mode);
            engine.CheckEqual("命中后不调用 NavMesh", 0, r.PathCalls.Count);
            engine.CheckEqual("选中官方合成路线", PathText(new[] { new Vec3(0, 0, 0), new Vec3(2000, 0, 0) }),
                PathText(r.Routes.FirstOrDefault()?.Path ?? new List<Vec3>()));
        }

        public static void A32_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("1001 厘米不命中内置路线", "NavMesh", r.Routes.FirstOrDefault()?.Mode);
            engine.CheckEqual("回退寻路一次", 1, r.PathCalls.Count);
            engine.CheckEqual("回退起点", "(1001,0,0)", r.PathCalls.FirstOrDefault()?.Start.ToString());
        }

        public static void A33_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("高差 500 厘米等号命中", "内置", r.Routes.FirstOrDefault()?.Mode);
            engine.CheckEqual("命中后不调用 NavMesh", 0, r.PathCalls.Count);
        }

        public static void A34_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("高差 501 厘米不命中", "NavMesh", r.Routes.FirstOrDefault()?.Mode);
            engine.CheckEqual("回退寻路一次", 1, r.PathCalls.Count);
            engine.CheckEqual("回退起点 Z", 501f, r.PathCalls.FirstOrDefault()?.Start.Z);
        }

        public static void A35_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("选贴合度更高的长线", 2, r.Routes.FirstOrDefault()?.Path.Count);
            engine.CheckEqual("竞争路线选第一段起点 0", "(0,0,0)",
                r.Routes.FirstOrDefault()?.Path.FirstOrDefault()?.ToString());
            engine.CheckEqual("竞争时不调用 NavMesh", 0, r.PathCalls.Count);
        }

        public static void A36_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("选当前层路线", "内置", r.Routes.FirstOrDefault()?.Mode);
            engine.CheckEqual("点列 Z 全为 0", true,
                r.Routes.FirstOrDefault()?.Path.All(p => Math.Abs(p.Z) < 0.01f) == true);
        }

        public static void A37_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("只选 BYS 当前地图路线", 3, r.Routes.FirstOrDefault()?.Path.Count);
            engine.CheckEqual("BYS 路线的中间点", "(1000,0,0)",
                r.Routes.FirstOrDefault()?.Path.ElementAtOrDefault(1)?.ToString());
            engine.CheckEqual("地图过滤时不调用 NavMesh", 0, r.PathCalls.Count);
        }

        public static void A38_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("三次目标三次寻路", 3, r.PathCalls.Count);
            engine.CheckEqual("选路原因按顺序", "发起导航,切换目标,切换目标",
                string.Join(",", r.Routes.Select(x => x.Reason)));
            engine.CheckEqual("任务只登记一次", 1, r.SchedulerRecords.Count(x => x.Kind == "register"));
            engine.CheckEqual("切换时没有新任务", 1, r.SchedulerRecords.Count(x => x.Kind == "register"));
            var switched = r.Timeline.LastOrDefault(x => x.Kind == "api" && x.Args == "切换C后");
            engine.CheckEqual("切换后目标 C", "C", switched?.After.TargetName);
            engine.CheckEqual("切换后 owner C", "C", switched?.After.Owner);
            engine.CheckEqual("切换后仍只一个任务", 1, switched?.After.SchedulerEntryCount);
            engine.CheckEqual("切换后仍同一个任务", "task#1", switched?.After.TickEntry);
        }

        public static void A39_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("规划器接管", "规划", r.Routes.FirstOrDefault()?.Mode);
            engine.CheckEqual("跨两段一次换乘", 1, r.FinalState.PlanTransfers);
            engine.CheckEqual("规划路径不调用 NavMesh", 0, r.PathCalls.Count);
            engine.CheckEqual("规划拼线点序", "(1000,0,0) (10000,0,0) (20000,0,0)",
                PathText(r.Routes.FirstOrDefault()?.Path ?? new List<Vec3>()));
            engine.CheckTrue("起步句带换乘次数",
                r.Speech.Any(s => s.Text.Contains("换乘1次", StringComparison.Ordinal)),
                "没有换乘次数播报");
        }

        public static void A310_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("第六章不规划", "NavMesh", r.Routes.FirstOrDefault()?.Mode);
            engine.CheckEqual("第六章走一次 NavMesh", 1, r.PathCalls.Count);
            engine.CheckEqual("第六章无换乘", 0, r.FinalState.PlanTransfers);
            engine.CheckEqual("第六章无换乘播报", 0,
                r.Speech.Count(s => s.Text.Contains("换乘", StringComparison.Ordinal)));
            engine.CheckEqual("第六章回溯路线", PathText(new[] { new Vec3(1000, 0, 0), new Vec3(10000, 0, 0), new Vec3(20000, 0, 0) }),
                PathText(r.Routes.FirstOrDefault()?.Path ?? new List<Vec3>()));
        }

        public static void A41_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("主路、备用、重询各一次", "主路,备用,重询主路",
                string.Join(",", r.PathCalls.Select(x => x.Label)));
            engine.CheckEqual("备用成功播报", 1, r.Speech.Count(s => s.Text == "主目标不可达，改用备用位置"));
            engine.CheckEqual("备用起点消息", true,
                r.Speech.Any(s => s.Text.Contains("前往测试点，全长15米", StringComparison.Ordinal)));
            var start = ScenarioHelpers.Api(r, "StartFollowTo");
            engine.CheckEqual("备用点启动后已清掉", false, start?.After.HasBackupGoal);
            engine.CheckEqual("重询失败仍保留原路线", true,
                r.Timeline.LastOrDefault(t => t.Kind == "tick" && t.AtMs == 10200)?.After.Following);
            engine.CheckEqual("重询失败提示", 1, r.Speech.Count(s => s.Text == "没问到路"));
            engine.CheckEqual("重询失败还在用备用路", "(1500,0,0)",
                r.Timeline.LastOrDefault(t => t.Kind == "tick" && t.AtMs == 10200)?.After.PathLast.ToString());
            engine.CheckEqual("备用只消费一次", 1, r.PathCalls.Count(x => x.Label == "备用"));
            engine.CheckEqual("最终停止", false, r.FinalState.Following);
        }

        public static void A42_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("临时落脚点共四次寻路", 4, r.PathCalls.Count);
            engine.CheckEqual("落脚点后重新问路", "落脚点后路通", r.PathCalls.LastOrDefault()?.Label);
            engine.CheckEqual("落脚点后路通被采纳", "NavMesh", r.Routes.LastOrDefault()?.Mode);
            engine.CheckEqual("路通原因", "接力到达", r.Routes.LastOrDefault()?.Reason);
            engine.CheckEqual("路通播报", 1, r.Speech.Count(s => s.Text == "路通了，继续前往测试点"));
            engine.CheckEqual("起步落脚点播报", 1,
                r.Speech.Count(s => s.Text == "先走到落脚点，30米"));
            engine.CheckEqual("未报最终到达", 0,
                r.Speech.Count(s => s.Text.StartsWith("已到达", StringComparison.Ordinal)));
            var tick = ScenarioHelpers.TickAt(r, 10200);
            engine.CheckEqual("落脚点后仍跟随", true, tick?.After.Following);
            engine.CheckEqual("落脚点后退出临时模式", false, tick?.After.InterimMode);
        }

        public static void A43_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("临时落脚点共四次寻路", 4, r.PathCalls.Count);
            engine.CheckEqual("落脚点后再问失败", "落脚点后仍无路", r.PathCalls.LastOrDefault()?.Label);
            engine.CheckEqual("落脚点后再问返回空", "Null", r.PathCalls.LastOrDefault()?.ActualKind);
            engine.CheckEqual("没有路通播报", 0, r.Speech.Count(s => s.Text.StartsWith("路通了", StringComparison.Ordinal)));
            engine.CheckEqual("没有最终到达", 0,
                r.Speech.Count(s => s.Text.StartsWith("已到达", StringComparison.Ordinal)));
            engine.CheckEqual("再问失败后停止", false, r.FinalState.Following);
            engine.CheckEqual("没有留下任务", 0, r.FinalState.SchedulerEntryCount);
        }

        public static void A44_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("接力正向四段寻路", 4, r.PathCalls.Count);
            engine.CheckEqual("接力点三段落点", "接力点,接力点,接力点,NavMesh",
                string.Join(",", r.Routes.Select(x => x.Mode)));
            engine.CheckEqual("只播一次接力开始", 1,
                r.Speech.Count(s => s.Text == "沿内置接力点行走"));
            engine.CheckEqual("接力途中不报到达", 0,
                r.Speech.Count(s => s.Text.StartsWith("已到达", StringComparison.Ordinal) && s.TimeMs < 10800));
            engine.CheckEqual("到真目标才到达", 1,
                r.Speech.Count(s => s.Text == "已到达测试点"));
            engine.CheckEqual("接力正向到达时注销", false, r.FinalState.Following);
        }

        public static void A45_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("接力反向四段寻路", 4, r.PathCalls.Count);
            engine.CheckEqual("反向第一段点序", "(10000,0,0) (8000,0,0)",
                PathText(r.Routes.FirstOrDefault()?.Path ?? new List<Vec3>()));
            engine.CheckEqual("反向最后回真目标", "NavMesh", r.Routes.LastOrDefault()?.Mode);
            engine.CheckEqual("反向接力开始", 1,
                r.Speech.Count(s => s.Text == "沿内置接力点行走"));
            engine.CheckEqual("反向到达", 1, r.Speech.Count(s => s.Text == "已到达测试点"));
            engine.CheckEqual("反向最终停止", false, r.FinalState.Following);
        }

        public static void A46_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("单向反向不启用接力", 0,
                r.Speech.Count(s => s.Text == "沿内置接力点行走"));
            engine.CheckEqual("单向反向走合法回程", "NavMesh", r.Routes.FirstOrDefault()?.Mode);
            engine.CheckEqual("单向反向寻路一次", 1, r.PathCalls.Count);
            engine.CheckEqual("单向反向最终点", "(0,0,0)",
                r.Routes.FirstOrDefault()?.Path.LastOrDefault()?.ToString());
        }

        public static void A47_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("跳过脚下点只问下一段", 1, r.PathCalls.Count);
            engine.CheckEqual("跳过 30 米直接问 60 米", "(6000,0,0)",
                r.PathCalls.FirstOrDefault()?.Goal.ToString());
            engine.CheckEqual("下一段选路", "接力点", r.Routes.FirstOrDefault()?.Mode);
            engine.CheckEqual("当前接力下标为 1", 1, r.FinalState.RelayIndex);
        }

        public static void A48_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var routes = RouteLibrary.Snapshot();
            engine.CheckEqual("正式库折线总数", ExpectedLoadedRoutes, routes.Count);
            engine.CheckEqual("正式库单向折线总数", 30, routes.Count(x => x.OneWay));
            engine.CheckEqual("正式库接力链 0", 0, routes.Sum(x => x.Relays.Count));
            engine.CheckEqual("本子例没有用正式数据走接力", 0, r.Routes.Count);
        }
    }
}
