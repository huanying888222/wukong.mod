namespace WkAccess.RouteFollowCheck
{
    public static class ThirdBatchChecks
    {
        static TimelineRecord? Tick(CaseResult r, long ms)
            => r.Timeline.LastOrDefault(t => t.Kind == "tick" && t.AtMs == ms);

        static TimelineRecord? Observe(CaseResult r, string label)
            => r.Timeline.LastOrDefault(t => t.Kind == "api" && t.Label == "Observe" && t.Args == label);

        static int SpeechCount(CaseResult r, string text)
            => r.Speech.Count(s => s.Text == text);

        public static void D28_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var probe = r.NarrowAnchorProbes.FirstOrDefault();
            engine.CheckEqual("静默折线桥无进出叙述", 0,
                r.Speech.Count(s => s.Text.StartsWith("上桥", StringComparison.Ordinal) ||
                                     s.Text.StartsWith("过了", StringComparison.Ordinal) ||
                                     s.Text.StartsWith("过桥", StringComparison.Ordinal)));
            engine.CheckEqual("静默折线桥无转折叙述", 0,
                r.Speech.Count(s => s.Text.Contains("桥面右转", StringComparison.Ordinal) ||
                                     s.Text == "右转"));
            engine.CheckEqual("转折点仍在桥内", true, Tick(r, 10400)?.After.NarrowInside);
            engine.CheckEqual("静默属性为真", true, Tick(r, 10400)?.After.NarrowSilent);
            engine.CheckEqual("静默桥锚点仍可用", true, probe?.Success);
            engine.CheckEqual("离开后已在桥外", false, Tick(r, 10600)?.After.NarrowInside);
            engine.CheckEqual("离开后不补念过桥", 0,
                r.Speech.Count(s => s.Text.Contains("过了", StringComparison.Ordinal) ||
                                     s.Text.Contains("过桥", StringComparison.Ordinal)));
        }

        public static void D29_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var probe = r.NarrowAnchorProbes.FirstOrDefault();
            engine.CheckEqual("静默桥不报进出", 0,
                r.Speech.Count(s => s.Text.StartsWith("上桥", StringComparison.Ordinal) ||
                                     s.Text.StartsWith("过了", StringComparison.Ordinal)));
            engine.CheckEqual("右侧纠偏一次", 1, SpeechCount(r, "偏右1.0米，往左回"));
            engine.CheckEqual("左侧纠偏一次", 1, SpeechCount(r, "偏左1.0米，往右回"));
            engine.CheckEqual("回中不额外纠偏", 0, Tick(r, 10600)?.Speech.Count);
            engine.CheckEqual("静默桥锚点仍可用", true, probe?.Success);
            engine.CheckEqual("静默属性仍为真", true, Tick(r, 10400)?.After.NarrowSilent);
            engine.CheckEqual("偏左时记录负偏量", -101f, Tick(r, 10400)?.After.NarrowOffsetCm);
        }

        public static void D210_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("普通桥进入播报", 1, SpeechCount(r, "上普二了，跟滴答走中线"));
            engine.CheckEqual("普通桥离开播报", 1, SpeechCount(r, "过了普二"));
            engine.CheckEqual("静默桥一不报进入", 0,
                r.Speech.Count(s => s.Text.StartsWith("上静一", StringComparison.Ordinal)));
            engine.CheckEqual("静默桥一不报离开", 0,
                r.Speech.Count(s => s.Text.StartsWith("过了静一", StringComparison.Ordinal)));
            engine.CheckEqual("静默桥三不报进入", 0,
                r.Speech.Count(s => s.Text.StartsWith("上静三", StringComparison.Ordinal)));
            engine.CheckEqual("静默桥三不报离开", 0,
                r.Speech.Count(s => s.Text.StartsWith("过了静三", StringComparison.Ordinal)));
            engine.CheckEqual("三次安全纠偏保留", 3, SpeechCount(r, "偏右1.0米，往左回"));
            engine.CheckEqual("普通桥目标类型", "普二", Tick(r, 10600)?.After.NarrowLabel);
            engine.CheckEqual("第三座是静默桥", "静三", Tick(r, 11200)?.After.NarrowLabel);
            engine.CheckEqual("普通桥已离开", false, Tick(r, 10400)?.After.NarrowInside);
            engine.CheckEqual("静默桥三已离开", false, Tick(r, 11600)?.After.NarrowInside);
            engine.CheckEqual("桥外第一拍无桥播报", 0,
                Tick(r, 11800)?.Speech.Count(s => s.StartsWith("上", StringComparison.Ordinal) ||
                                                   s.StartsWith("过了", StringComparison.Ordinal)) ?? 0);
            engine.CheckEqual("桥外第二拍无桥播报", 0,
                Tick(r, 12000)?.Speech.Count(s => s.StartsWith("上", StringComparison.Ordinal) ||
                                                   s.StartsWith("过了", StringComparison.Ordinal)) ?? 0);
            engine.CheckEqual("普通桥离开只念一次", 1, SpeechCount(r, "过了普二"));
            engine.CheckEqual("最终正常到达", 1, r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("到达后任务结束", false, r.FinalState.Following);
        }

        public static void D38_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("读方向失败时仍静默", 0,
                r.Speech.Count(s => s.Text.Contains("没有可走路径", StringComparison.Ordinal)));
            engine.CheckEqual("不播没问到路", 0, SpeechCount(r, "没问到路"));
            engine.CheckEqual("仍保持旧路线", "(5000,0,0)", Tick(r, 10800)?.After.PathLast.ToString());
            engine.CheckEqual("仍跟随", true, Tick(r, 10800)?.After.Following);
            engine.CheckEqual("目标不变", "测试点", Tick(r, 10800)?.After.TargetName);
            engine.CheckEqual("发起人不变", "A", Tick(r, 10800)?.After.Owner);
        }

        public static void D39_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("静默失败当拍无失败句", 0,
                r.Speech.Count(s => s.TimeMs == 10800 && s.Text.Contains("没有可走路径", StringComparison.Ordinal)));
            engine.CheckEqual("主动失败仍念没问到路", 1, SpeechCount(r, "没问到路"));
            engine.CheckEqual("主动失败仍念没有可走路径", 1,
                r.Speech.Count(s => s.Text.Contains("没有可走路径", StringComparison.Ordinal)));
            engine.CheckEqual("主动失败不误说刷新", 0, SpeechCount(r, "导航路线已刷新"));
            engine.CheckEqual("三次寻路", 3, r.PathCalls.Count);
            engine.CheckEqual("主动请求通知一次", 1,
                r.AutoPathCalls.Count(a => a.Method == "OnPlayerRequestedRepath"));
            engine.CheckEqual("主动失败后仍跟随", true, Tick(r, 11000)?.After.Following);
            engine.CheckEqual("主动失败后旧路线不变", "(5000,0,0)", Tick(r, 11000)?.After.PathLast.ToString());
        }

        public static void D310_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("主动失败仍念没问到路", 1, SpeechCount(r, "没问到路"));
            engine.CheckEqual("主动失败保留短句", 1, SpeechCount(r, "到测试点没有可走路径"));
            engine.CheckEqual("短句不冒充方向失败文本", 0,
                r.Speech.Count(s => s.Text.Contains("目标大致", StringComparison.Ordinal)));
            engine.CheckEqual("主动失败不误说刷新", 0, SpeechCount(r, "导航路线已刷新"));
            engine.CheckEqual("两次寻路", 2, r.PathCalls.Count);
            engine.CheckEqual("失败后仍跟随", true, Tick(r, 10200)?.After.Following);
        }

        public static void D311_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var obs = Observe(r, "接力静默失败后");
            engine.CheckEqual("接力失败保持安静", 0,
                r.Speech.Count(s => s.Text.Contains("没有可走路径", StringComparison.Ordinal)));
            engine.CheckEqual("接力失败不再说没问到路", 0, SpeechCount(r, "没问到路"));
            engine.CheckEqual("接力失败仍跟随", true, Tick(r, 10800)?.After.Following);
            engine.CheckEqual("接力失败目标不变", "测试点", Tick(r, 10800)?.After.TargetName);
            engine.CheckEqual("接力失败旧路线末点不变", "(3000,0,0)",
                Tick(r, 10800)?.After.PathLast.ToString());
            engine.CheckEqual("接力失败发起人不变", "A", Tick(r, 10800)?.After.Owner);
            engine.CheckEqual("接力失败任务仍在", 1, Tick(r, 10800)?.After.SchedulerEntryCount);
            engine.CheckEqual("接力链仍标记为活动", true, obs?.After.RelayActive);
            engine.CheckEqual("没有切到逐段落脚点", false, obs?.After.InterimMode);
            engine.CheckEqual("共一次初始加十二次失败查询", 13, r.PathCalls.Count);
            engine.CheckEqual("只记录初始路线", 1, r.Routes.Count);
        }

        static void CheckNoReplan(ReplayEngine engine, string name, double expectedStart)
        {
            var r = engine.Result;
            engine.CheckEqual(name + "不新增路线", 1, r.Routes.Count);
            engine.CheckEqual(name + "不新增寻路", 1, r.PathCalls.Count);
            engine.CheckEqual(name + "无偏离播报", 0,
                r.Speech.Count(s => s.Text.Contains("偏离", StringComparison.Ordinal)));
            engine.CheckEqual(name + "偏离计时清零", 0L, Tick(r, 13800)?.After.OffRouteSince);
            engine.CheckEqual(name + "偏离计数清零", 0, Tick(r, 13800)?.After.OffRouteCount);
            engine.CheckEqual(name + "下一拍等待清零", 0L, Tick(r, 13800)?.After.NextStepAtMs);
            engine.CheckTrue(name + "起始进度精度",
                Math.Abs((Tick(r, 13800)?.After.OffRouteStartProgress ?? double.NaN) - expectedStart) < 0.01,
                "期望约 " + expectedStart.ToString("F6", CultureInfo.InvariantCulture) + "，实测 " +
                (Tick(r, 13800)?.After.OffRouteStartProgress ?? double.NaN).ToString("F9", CultureInfo.InvariantCulture));
        }

        public static void B19_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("899.75 仍重算", 1,
                r.Routes.Count(x => x.Reason == "偏离重规划" && x.TimeMs == 13800));
            engine.CheckEqual("899.75 重算提示", 1, SpeechCount(r, "已偏离路线，正在重新规划"));
            engine.CheckEqual("899.75 共两次寻路", 2, r.PathCalls.Count);
        }

        public static void B110_Check(ReplayEngine engine) => CheckNoReplan(engine, "900.25", 5000d);

        public static void B111_Check(ReplayEngine engine) => CheckNoReplan(engine, "斜向 900", 5000d);

        public static void B112_Check(ReplayEngine engine) => CheckNoReplan(engine, "反向 900", 5000d);

        public static void B113_Check(ReplayEngine engine) => CheckNoReplan(engine, "纵向 900", 5000d);

        public static void B114_Check(ReplayEngine engine) => CheckNoReplan(engine, "长线 900", 10000d);

        public static void B115_Check(ReplayEngine engine) => CheckNoReplan(engine, "短线 900", 1000d);

        public static void B116_Check(ReplayEngine engine) => CheckNoReplan(engine, "大坐标 900", 5000d);

        public static void B117_Check(ReplayEngine engine) => CheckNoReplan(engine, "跨折点 900", 4500d);

        public static void B118_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("后退 900 仍重算", 1,
                r.Routes.Count(x => x.Reason == "偏离重规划" && x.TimeMs == 13800));
            engine.CheckEqual("后退 900 重算提示", 1, SpeechCount(r, "已偏离路线，正在重新规划"));
            engine.CheckEqual("后退 900 共两次寻路", 2, r.PathCalls.Count);
        }

        public static void B119_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("3501 开始重算", 1,
                r.Routes.Count(x => x.Reason == "偏离重规划" && x.TimeMs == 13701));
            engine.CheckEqual("3501 只寻路两次", 2, r.PathCalls.Count);
            engine.CheckEqual("3501 后等待", 15701L, Tick(r, 13701)?.After.NextStepAtMs);
        }

        public static void B120_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("13800 得到宽限不重算", 0,
                r.Routes.Count(x => x.Reason == "偏离重规划" && x.TimeMs == 13800));
            engine.CheckEqual("13800 偏离计时清零", 0L, Tick(r, 13800)?.After.OffRouteSince);
            engine.CheckEqual("14000 重新计时", 14000L, Tick(r, 14000)?.After.OffRouteSince);
            engine.CheckEqual("14000 计数仍为零", 0, Tick(r, 14000)?.After.OffRouteCount);
            engine.CheckEqual("17500 重新确认重算", 1,
                r.Routes.Count(x => x.Reason == "偏离重规划" && x.TimeMs == 17500));
            engine.CheckEqual("17500 共两次寻路", 2, r.PathCalls.Count);
        }
    }
}
