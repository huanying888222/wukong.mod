namespace WkAccess.RouteFollowCheck
{
    public static class D_Checks
    {
        static TimelineRecord? Tick(CaseResult r, long ms)
            => r.Timeline.LastOrDefault(t => t.Kind == "tick" && t.AtMs == ms);

        static void CheckAnchorDirection(ReplayEngine engine, int lineIndex, bool reverse)
        {
            var line = NarrowData.Load(engine.DataRoot)[lineIndex];
            var mid = line.Points[line.Points.Count / 2];
            var probe = engine.Result.NarrowAnchorProbes.FirstOrDefault();
            engine.CheckEqual("真实中线锚点可用", true, probe?.Success);
            engine.CheckEqual("锚点在中线范围内", true, probe?.Inside);
            float dx = line.Points[line.Points.Count - 1].X - line.Points[0].X;
            float dy = line.Points[line.Points.Count - 1].Y - line.Points[0].Y;
            if (reverse) { dx = -dx; dy = -dy; }
            float ax = probe?.Anchor.X - mid.X ?? 0f;
            float ay = probe?.Anchor.Y - mid.Y ?? 0f;
            bool correct = ax * dx + ay * dy > 0;
            engine.CheckEqual(reverse ? "反向锚点朝另一头" : "正向锚点朝前", true, correct);
        }

        static void CheckRealBridge(ReplayEngine engine, int lineIndex, bool reverse, string entry, string exit)
        {
            var r = engine.Result;
            engine.CheckEqual("进桥原文", 1, r.Speech.Count(s => s.Text == entry));
            engine.CheckEqual("出桥原文", 1, r.Speech.Count(s => s.Text == exit));
            engine.CheckEqual("进桥拍不播普通进度", 0,
                r.Speech.Count(s => s.TimeMs == 10000 && s.Text.StartsWith("剩余", StringComparison.Ordinal)));
            engine.CheckEqual("桥中不播普通进度/纠偏", 0, Tick(r, 10200)?.Speech.Count);
            engine.CheckEqual("桥中 NarrowInside", true, Tick(r, 10200)?.After.NarrowInside);
            engine.CheckEqual("桥外 NarrowInside", false, Tick(r, 10400)?.After.NarrowInside);
            CheckAnchorDirection(engine, lineIndex, reverse);
        }

        public static void D11_Check(ReplayEngine engine) => CheckRealBridge(engine, 0, false, "上桥了，跟滴答走中线", "过桥了");
        public static void D12_Check(ReplayEngine engine) => CheckRealBridge(engine, 0, true, "上桥了，跟滴答走中线", "过桥了");

        static void CheckBridgeWalk(ReplayEngine engine, int lineIndex, bool reverse, string entry, string exit)
        {
            var r = engine.Result;
            engine.CheckEqual("进桥原文", 1, r.Speech.Count(s => s.Text == entry));
            engine.CheckEqual("出桥原文", 1, r.Speech.Count(s => s.Text == exit));
            var probe = r.NarrowAnchorProbes.FirstOrDefault();
            var midTick = probe != null ? Tick(r, probe.TimeMs) : null;
            var exitTick = r.Timeline.LastOrDefault(t => t.Kind == "tick" && t.Speech.Contains(exit));
            engine.CheckEqual("桥中 NarrowInside", true, midTick?.After.NarrowInside);
            engine.CheckEqual("桥外 NarrowInside", false, exitTick?.After.NarrowInside);
            engine.CheckEqual("桥中不播剩余进度", 0,
                r.Timeline.Where(t => t.After.NarrowInside)
                    .SelectMany(t => t.Speech)
                    .Count(s => s.StartsWith("剩余", StringComparison.Ordinal)));
            CheckAnchorDirection(engine, lineIndex, reverse);
        }

        public static void D13_Check(ReplayEngine engine) => CheckBridgeWalk(engine, 1, false, "上楼梯了，跟滴答走中线", "过了楼梯");
        public static void D14_Check(ReplayEngine engine) => CheckBridgeWalk(engine, 2, true, "下楼梯了，跟滴答走中线", "过了楼梯");

        public static void D15_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("静默桥不报上桥", 0,
                r.Speech.Count(s => s.Text.StartsWith("上桥", StringComparison.Ordinal) ||
                                     s.Text.StartsWith("过了", StringComparison.Ordinal)));
            var probe = r.NarrowAnchorProbes.FirstOrDefault();
            engine.CheckEqual("静默桥仍锚定", true,
                probe != null && Tick(r, probe.TimeMs)?.After.NarrowInside == true);
            engine.CheckEqual("静默状态为真", true,
                probe != null && Tick(r, probe.TimeMs)?.After.NarrowSilent == true);
            engine.CheckEqual("静默桥锚点可用", true, probe?.Success);
        }

        public static void D16_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var stops = r.Timeline.Where(t => t.Kind == "api" && t.Label == "Stop").ToList();
            engine.CheckEqual("低目标没有入桥", false, stops.FirstOrDefault()?.After.NarrowInside);
            engine.CheckEqual("高目标入桥", true, Tick(r, 10200)?.After.NarrowInside);
            engine.CheckEqual("只有高目标播上桥", 1,
                r.Speech.Count(s => s.Text.StartsWith("上测试桥", StringComparison.Ordinal)));
        }

        public static void D17_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("进入合成折线桥", "上桥了，跟滴答走中线", string.Join(" ｜ ", Tick(r, 10000)?.Speech ?? new List<string>()));
            engine.CheckEqual("提前 8 米报桥面右转", "前方5米，桥面右转", string.Join(" ｜ ", Tick(r, 10200)?.Speech ?? new List<string>()));
            engine.CheckEqual("到点报右转", "右转", string.Join(" ｜ ", Tick(r, 10400)?.Speech ?? new List<string>()));
        }

        public static void D21_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("横向 100 厘米不报", 0,
                r.Speech.Count(s => s.Text.Contains("偏右", StringComparison.Ordinal) && s.TimeMs == 10200));
            engine.CheckEqual("横向 101 厘米报", "偏右1.0米，往左回", string.Join(" ｜ ", Tick(r, 10400)?.Speech ?? new List<string>()));
        }

        public static void D22_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("首次纠偏一次", 1, r.Speech.Count(s => s.Text == "偏右1.0米，往左回"));
            engine.CheckEqual("2000ms 整不复报", 0, Tick(r, 12200)?.Speech.Count);
        }

        public static void D23_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("2001ms 按两次纠偏", 2, r.Speech.Count(s => s.Text == "偏右1.0米，往左回"));
            engine.CheckEqual("2001ms 的复报时间", 12201L,
                r.Speech.LastOrDefault(s => s.Text == "偏右1.0米，往左回")?.TimeMs);
        }

        public static void D24_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("右侧纠偏", "偏右1.0米，往左回", string.Join(" ｜ ", Tick(r, 10200)?.Speech ?? new List<string>()));
            engine.CheckEqual("反侧立即纠偏", "偏左1.0米，往右回", string.Join(" ｜ ", Tick(r, 10400)?.Speech ?? new List<string>()));
        }

        public static void D25_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("回中不播报", 0, Tick(r, 10400)?.Speech.Count);
            engine.CheckEqual("回中后右偏再报", "偏右1.0米，往左回", string.Join(" ｜ ", Tick(r, 10600)?.Speech ?? new List<string>()));
            engine.CheckEqual("右侧纠偏共两次", 2,
                r.Speech.Count(s => s.Text == "偏右1.0米，往左回"));
        }

        public static void D26_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("楼梯不报横向纠偏", 0,
                r.Speech.Count(s => s.Text.Contains("偏左", StringComparison.Ordinal) ||
                                     s.Text.Contains("偏右", StringComparison.Ordinal)));
            engine.CheckEqual("楼梯上桥播报", 1,
                r.Speech.Count(s => s.Text == "上楼梯了，跟滴答走中线"));
        }

        public static void D27_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("静默桥不报上桥", 0,
                r.Speech.Count(s => s.Text.StartsWith("上桥", StringComparison.Ordinal)));
            engine.CheckEqual("静默桥不报过桥", 0,
                r.Speech.Count(s => s.Text.StartsWith("过了", StringComparison.Ordinal)));
            engine.CheckEqual("静默桥仍横向纠偏", true,
                r.Speech.Any(s => s.Text.StartsWith("偏右2.0米", StringComparison.Ordinal)));
            var exitTick = r.Timeline.FirstOrDefault(t => t.Kind == "tick" && t.AtMs > 10000 &&
                                                         t.After.NarrowInside == false);
            engine.CheckTrue("离开拍存在", exitTick != null, "没有找到离开窄桥的拍");
            engine.CheckEqual("离开那一拍仍无过桥句", false,
                exitTick?.Speech.Any(s => s.Contains("过了", StringComparison.Ordinal)));
            engine.CheckEqual("离开后已出中线", false, exitTick?.After.NarrowInside);
            engine.CheckEqual("离开后静默属性随中线清除", false, exitTick?.After.NarrowSilent);
        }

        static bool NoAutoStop(CaseResult r) => r.Events.All(e => e.Kind != "AutoStopped");

        static void CheckCgPauseClean(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("剧情中第一拍不寻路", 0, r.PathCalls.Count(p => p.TimeMs == 10200));
            engine.CheckEqual("剧情中第二拍不寻路", 0, r.PathCalls.Count(p => p.TimeMs == 10400));
            engine.CheckEqual("剧情中第三拍不寻路", 0, r.PathCalls.Count(p => p.TimeMs == 10600));
            engine.CheckEqual("剧情中无跟随语音", 0,
                r.Speech.Count(s => s.TimeMs >= 10200 && s.TimeMs <= 10600));
            engine.CheckEqual("剧情中不更新信标", 0,
                r.BeaconCalls.Count(b => b.Method == "Update" && b.TimeMs >= 10200 && b.TimeMs <= 10600));
            var suspend = r.BeaconCalls.FirstOrDefault(b => b.Method == "SuspendRoute" && b.TimeMs == 10200);
            var reset = r.BeaconCalls.LastOrDefault(b => b.Method == "ResetRoute" && b.TimeMs == 10800);
            var path = r.PathCalls.LastOrDefault(p => p.TimeMs == 10800);
            engine.CheckEqual("剧情挂起在恢复之前", true, suspend != null && reset != null && suspend.Order < reset.Order);
            engine.CheckEqual("先恢复再重新询路", true, reset != null && path != null && reset.Order < path.Order);
        }

        public static void D31_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            CheckCgPauseClean(engine);
            engine.CheckEqual("9999 不按剧情推进结束", true, NoAutoStop(r));
            engine.CheckEqual("9999 仍跟随", true, Tick(r, 10800)?.After.Following);
            engine.CheckEqual("9999 走静默重询", 1,
                r.Routes.Count(x => x.Reason == "CG恢复自动重询"));
            engine.CheckEqual("静默重询不念刷新", 0,
                r.Speech.Count(s => s.Text == "导航路线已刷新" || s.Text == "没问到路"));
            engine.CheckEqual("剧情自动重询不冒充玩家按键", 0,
                r.AutoPathCalls.Count(a => a.Method == "OnPlayerRequestedRepath"));
        }

        public static void D32_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("10000 不按剧情推进结束", true, NoAutoStop(r));
            engine.CheckEqual("10000 仍跟随", true, Tick(r, 10800)?.After.Following);
            engine.CheckEqual("10000 静默重询", 1,
                r.Routes.Count(x => x.Reason == "CG恢复自动重询"));
        }

        public static void D33_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var ev = r.Events.FirstOrDefault(e => e.Kind == "AutoStopped");
            engine.CheckEqual("10001 触发剧情推进", 1, r.Events.Count(e => e.Kind == "AutoStopped"));
            engine.CheckEqual("剧情推进事件参数", "剧情推进", ev?.Argument);
            engine.CheckEqual("剧情推进事件内 owner A", "A", ev?.InsideState.Owner);
            engine.CheckEqual("剧情推进后收尾", false, ev?.AfterTimelineState.Following);
            engine.CheckEqual("剧情推进后清 owner", "(null)", ev?.AfterTimelineState.Owner);
            engine.CheckEqual("剧情推进后无任务", 0, ev?.AfterTimelineState.SchedulerEntryCount);
            engine.CheckEqual("剧情推进不播报", 0,
                r.Speech.Count(s => s.TimeMs >= 10200));
        }

        public static void D34_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("无先前距离不结束", true, NoAutoStop(r));
            engine.CheckEqual("无先前距离仍静默重询", 1,
                r.Routes.Count(x => x.Reason == "CG恢复自动重询"));
            engine.CheckEqual("仍跟随", true, Tick(r, 10200)?.After.Following);
        }

        public static void D35_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("横向远但更近不结束", true, NoAutoStop(r));
            engine.CheckEqual("仍静默重询", 1, r.Routes.Count(x => x.Reason == "CG恢复自动重询"));
            engine.CheckEqual("仍跟随", true, Tick(r, 10800)?.After.Following);
        }

        public static void D36_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("被送到目标后仍到达", 1, r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("到达播报", 1, r.Speech.Count(s => s.Text == "已到达测试点"));
            engine.CheckEqual("没有剧情推进", true, NoAutoStop(r));
            engine.CheckEqual("最终停止", false, r.FinalState.Following);
        }

        public static void D37_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("静默失败不念没有可走路径", 0,
                r.Speech.Count(s => s.Text.Contains("没有可走路径", StringComparison.Ordinal)));
            engine.CheckEqual("静默失败不念刷新", 0,
                r.Speech.Count(s => s.Text == "导航路线已刷新"));
            engine.CheckEqual("静默失败不念没问到路", 0,
                r.Speech.Count(s => s.Text == "没问到路"));
            engine.CheckEqual("静默失败仍跟随", true, Tick(r, 10800)?.After.Following);
            engine.CheckEqual("失败后目标不变", "测试点", Tick(r, 10800)?.After.TargetName);
            engine.CheckEqual("失败后旧路线末点不变", "(5000,0,0)",
                Tick(r, 10800)?.After.PathLast.ToString());
            engine.CheckEqual("失败后发起人不变", "A", Tick(r, 10800)?.After.Owner);
            engine.CheckEqual("失败后任务保持一个", 1, Tick(r, 10800)?.After.SchedulerEntryCount);
            engine.CheckEqual("失败后信标重置过", true,
                r.BeaconCalls.Any(b => b.Method == "ResetRoute" && b.TimeMs == 10800));
            engine.CheckEqual("失败后下一有效拍仍跟随", true, Tick(r, 11000)?.After.Following);
            engine.CheckEqual("失败后下一有效拍目标不变", "测试点", Tick(r, 11000)?.After.TargetName);
            engine.CheckEqual("失败后下一有效拍仍用旧路线", "(5000,0,0)",
                Tick(r, 11000)?.After.PathLast.ToString());
            engine.CheckEqual("失败后下一有效拍无新寻路", 2, r.PathCalls.Count);
        }
    }
}
