namespace WkAccess.RouteFollowCheck
{
    public static class SecondBatchChecks
    {
        static TimelineRecord? Tick(CaseResult r, long ms)
            => r.Timeline.LastOrDefault(t => t.Kind == "tick" && t.AtMs == ms);

        static TimelineRecord? Observe(CaseResult r, string label)
            => r.Timeline.LastOrDefault(t => t.Kind == "api" && t.Label == "Observe" && t.Args == label);

        static void CheckSwitchCore(ReplayEngine engine, int expectedPaths, string expectedOwner)
        {
            var r = engine.Result;
            engine.CheckEqual("寻路次数", expectedPaths, r.PathCalls.Count);
            engine.CheckEqual("没有旧重询刷新播报", 0,
                r.Speech.Count(s => s.Text == "导航路线已刷新"));
            engine.CheckEqual("切换目标确实生效", "B", Tick(r, 10200)?.After.TargetName);
            engine.CheckEqual("当前发起人", expectedOwner, Tick(r, 10200)?.After.Owner);
            engine.CheckEqual("跟随仍在继续", true, Tick(r, 10200)?.After.Following);
            engine.CheckEqual("没有遗留待消费重询", false, Tick(r, 10200)?.After.NeedRepath);
        }

        public static void E27_Check(ReplayEngine engine)
        {
            CheckSwitchCore(engine, 2, "B");
            var stop = engine.Result.Timeline.FirstOrDefault(
                t => t.Kind == "api" && t.Label == "StopIfOwner");
            engine.CheckEqual("匹配的 StopIfOwner 当时停住", false, stop?.After.Following);
            engine.CheckEqual("B 最后一条路线来自全新起步", "发起导航",
                engine.Result.Routes.LastOrDefault()?.Reason);
        }

        public static void E28_Check(ReplayEngine engine)
        {
            CheckSwitchCore(engine, 2, "A");
            engine.CheckEqual("同一发起人也只走切换", "切换目标",
                engine.Result.Routes.LastOrDefault()?.Reason);
        }

        public static void E29_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("共三次寻路", 3, r.PathCalls.Count);
            engine.CheckEqual("B 切换寻路", "B 切换", r.PathCalls.ElementAtOrDefault(1)?.Label);
            engine.CheckEqual("B 自己的重询寻路", "B 重询", r.PathCalls.LastOrDefault()?.Label);
            engine.CheckEqual("10200 不提前刷新", 0,
                r.Speech.Count(s => s.TimeMs == 10200 && s.Text == "导航路线已刷新"));
            engine.CheckEqual("10600 才刷新一次", 1,
                r.Speech.Count(s => s.TimeMs == 10600 && s.Text == "导航路线已刷新"));
            engine.CheckEqual("错误 owner 没有吞请求", true,
                r.Timeline.FirstOrDefault(t => t.Kind == "api" && t.Label == "StopIfOwner")?.After.Following);
            engine.CheckEqual("B 当前目标", "B", Tick(r, 10600)?.After.TargetName);
            engine.CheckEqual("B 当前发起人", "B", Tick(r, 10600)?.After.Owner);
            engine.CheckEqual("两次玩家主动通知", 2,
                r.AutoPathCalls.Count(a => a.Method == "OnPlayerRequestedRepath"));
        }

        public static void E210_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("共三次寻路", 3, r.PathCalls.Count);
            engine.CheckEqual("缺角色拍保留请求", true, Tick(r, 10400)?.After.NeedRepath);
            engine.CheckEqual("缺角色拍不寻路", 0,
                r.PathCalls.Count(p => p.TimeMs == 10400));
            engine.CheckEqual("恢复后消费请求", 1,
                r.Routes.Count(x => x.Reason == "玩家主动重询" && x.TimeMs == 10600));
            engine.CheckEqual("恢复后刷新一次", 1,
                r.Speech.Count(s => s.TimeMs == 10600 && s.Text == "导航路线已刷新"));
            engine.CheckEqual("恢复后仍是 B", "B", Tick(r, 10600)?.After.TargetName);
            engine.CheckEqual("恢复后发起人 B", "B", Tick(r, 10600)?.After.Owner);
            engine.CheckEqual("恢复后继续跟随", true, Tick(r, 10600)?.After.Following);
        }

        public static void E211_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("只接纳 A 与最终 C", 2, r.PathCalls.Count);
            engine.CheckEqual("没有 B 的中间寻路", 0,
                r.PathCalls.Count(p => p.Goal.X == 15000f));
            engine.CheckEqual("最终 C 目标", "C", Tick(r, 10200)?.After.TargetName);
            engine.CheckEqual("最终发起人 C", "C", Tick(r, 10200)?.After.Owner);
            engine.CheckEqual("没有旧请求刷新", 0,
                r.Speech.Count(s => s.Text == "导航路线已刷新"));
        }

        public static void E212_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var observed = Observe(r, "A 末端只记日志");
            engine.CheckEqual("A 只记日志时的提示位", true, observed?.After.CacheGateSpoke);
            engine.CheckEqual("A 的内置末端状态", true, observed?.After.CacheRouteNarrow);
            engine.CheckEqual("A 没有高差提示", 0,
                r.Speech.Count(s => s.Text.StartsWith("还没到A 内置", StringComparison.Ordinal)));
            engine.CheckEqual("B 独立高差提示一次", 1,
                r.Speech.Count(s => s.Text == "还没到B 高差，目标在你上方，继续朝信标走"));
            engine.CheckEqual("切 B 后旧内置末点已清", false, Tick(r, 10400)?.After.CacheRouteNarrow);
            engine.CheckEqual("B 目标", "B 高差", Tick(r, 10400)?.After.TargetName);
            engine.CheckEqual("B 未误报到达", 0, r.Events.Count(e => e.Kind == "Arrived"));
        }

        static void CheckVerticalSwitch(ReplayEngine engine, int expectedArrivals, int expectedPrompt,
            string prompt, bool checkArrivalOwner)
        {
            var r = engine.Result;
            engine.CheckEqual("A 的高差提示保留", 1,
                r.Speech.Count(s => s.Text.StartsWith("还没到A 高差", StringComparison.Ordinal)));
            engine.CheckEqual("B 的高差提示次数", expectedPrompt,
                r.Speech.Count(s => s.Text == prompt));
            engine.CheckEqual("到达事件次数", expectedArrivals,
                r.Events.Count(e => e.Kind == "Arrived"));
            if (checkArrivalOwner)
            {
                var ev = r.Events.FirstOrDefault(e => e.Kind == "Arrived");
                engine.CheckEqual("到达事件参数", "B 高差", ev?.Argument);
                engine.CheckEqual("到达回调时发起人 B", "B", ev?.InsideState.Owner);
                engine.CheckEqual("到达后任务释放", 0, r.FinalState.SchedulerEntryCount);
                engine.CheckEqual("到达后发起人释放", "(null)", r.FinalState.Owner);
            }
        }

        public static void E213_Check(ReplayEngine engine)
        {
            CheckVerticalSwitch(engine, 1, 0,
                "还没到B 高差，目标在你下方，继续朝信标走", true);
        }

        public static void E214_Check(ReplayEngine engine)
        {
            CheckVerticalSwitch(engine, 0, 1,
                "还没到B 高差，目标在你上方，继续朝信标走", false);
        }

        public static void E215_Check(ReplayEngine engine)
        {
            CheckVerticalSwitch(engine, 0, 1,
                "还没到B 高差，目标在你上方，继续朝信标走", false);
            engine.CheckEqual("B 808 未误报到达", 0,
                engine.Result.Events.Count(e => e.Kind == "Arrived"));
        }

        public static void E216_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("B 只寻路一次", 1, r.PathCalls.Count);
            engine.CheckEqual("B 到达一次", 1, r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("B 到达参数", "B", r.Events.FirstOrDefault(e => e.Kind == "Arrived")?.Argument);
            engine.CheckEqual("到达回调时发起人", "B",
                r.Events.FirstOrDefault(e => e.Kind == "Arrived")?.InsideState.Owner);
            engine.CheckEqual("没有自动续航", 0, r.Speech.Count(s => s.Text == "自动续航"));
            engine.CheckEqual("到达后收尾", false, r.FinalState.Following);
            engine.CheckEqual("任务释放", 0, r.FinalState.SchedulerEntryCount);
            engine.CheckEqual("发起人释放", "(null)", r.FinalState.Owner);
            engine.CheckEqual("信标挂起", true,
                r.BeaconCalls.Any(b => b.Method == "SuspendRoute"));
        }

        public static void E217_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("切 B 不额外问 NavMesh", 0, r.PathCalls.Count);
            engine.CheckEqual("B 命中自己的内置路线", "内置", r.Routes.LastOrDefault()?.Mode);
            engine.CheckEqual("切 B 的路线末点", "(13000,0,0)",
                Tick(r, 10200)?.After.PathLast.ToString());
            engine.CheckEqual("B 的末端闸门", true, Tick(r, 10200)?.After.CacheRouteNarrow);
            engine.CheckEqual("B 的末点记录", "(13000,0,0)",
                Tick(r, 10200)?.After.CacheEndPoint.ToString());
            engine.CheckEqual("B 未提前到达", 0, r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("没有自动续航", 0, r.Speech.Count(s => s.Text == "自动续航"));
        }

        public static void E218_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            var afterFloor = Observe(r, "换层后等待");
            var afterSwitch = Observe(r, "切 B 后等待已清");
            engine.CheckEqual("换层后等待 11000", 11000L, afterFloor?.After.NextStepAtMs);
            engine.CheckEqual("换层计数已记 1", 1, afterFloor?.After.FloorReplanCount);
            engine.CheckEqual("切 B 后等待清零", 0L, afterSwitch?.After.NextStepAtMs);
            engine.CheckEqual("切 B 后换层计数清零", 0, afterSwitch?.After.FloorReplanCount);
            engine.CheckEqual("切 B 后换层时刻清零", 0L, afterSwitch?.After.FloorReplanTick);
            engine.CheckEqual("切 B 后无上拍高度", float.NaN, afterSwitch?.After.LastTickZ);
            engine.CheckEqual("10400 处理 B", 1,
                r.Routes.Count(x => x.Reason == "切换目标" && x.TimeMs == 10400));
            engine.CheckEqual("三次寻路", 3, r.PathCalls.Count);
            engine.CheckEqual("B 目标生效", "B", Tick(r, 10400)?.After.TargetName);
        }

        public static void E219_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("三次寻路", 3, r.PathCalls.Count);
            engine.CheckEqual("剧情中不向 B 寻路", 0, r.PathCalls.Count(p => p.TimeMs == 14000));
            engine.CheckEqual("无角色不向 B 寻路", 0, r.PathCalls.Count(p => p.TimeMs == 14200));
            engine.CheckEqual("恢复后才向 B 寻路", 1, r.PathCalls.Count(p => p.TimeMs == 14400));
            engine.CheckEqual("恢复后目标 B", "B", Tick(r, 14400)?.After.TargetName);
            engine.CheckEqual("恢复后继续跟随", true, Tick(r, 14400)?.After.Following);
        }

        public static void CheckNarrowSwitchAt(ReplayEngine engine, int delta)
        {
            var r = engine.Result;
            long warnedAt = 10200 + delta;
            bool shouldWarn = delta > 2000;
            engine.CheckEqual("A、B 各一次寻路", 2, r.PathCalls.Count);
            engine.CheckEqual("A 目标", 20000f, r.Routes.FirstOrDefault()?.Goal.X);
            engine.CheckEqual("B 目标不同", 18000f, r.Routes.LastOrDefault()?.Goal.X);
            engine.CheckEqual("仍在中线内", true, Tick(r, warnedAt)?.After.NarrowInside);
            engine.CheckEqual("桥方向未变", false, Tick(r, warnedAt)?.After.NarrowReverse);
            engine.CheckEqual("中线偏量记录", 101f, Tick(r, warnedAt)?.After.NarrowOffsetCm);
            engine.CheckEqual("沿线路程记录", 5000f, Tick(r, warnedAt)?.After.NarrowAlongCm);
            engine.CheckEqual("纠偏次数", shouldWarn ? 2 : 1,
                r.Speech.Count(s => s.Text == "偏右1.0米，往左回"));
            engine.CheckEqual("最终纠偏时刻", shouldWarn ? warnedAt : 10200L,
                Tick(r, warnedAt)?.After.NarrowWarnTick);
            engine.CheckEqual("切 B 后仍跟随", true, Tick(r, warnedAt)?.After.Following);
        }

        static int CountBridgeSpeech(CaseResult r, string text)
            => r.Speech.Count(s => s.Text == text);

        public static void E223_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("桥上桥一提示", 1, CountBridgeSpeech(r, "上桥一了，跟滴答走中线"));
            engine.CheckEqual("桥一过桥提示", 1, CountBridgeSpeech(r, "过了桥一"));
            engine.CheckEqual("桥上桥二提示", 1, CountBridgeSpeech(r, "上桥二了，跟滴答走中线"));
            engine.CheckEqual("桥二过桥提示", 1, CountBridgeSpeech(r, "过了桥二"));
            engine.CheckEqual("两座桥各纠偏一次", 2,
                r.Speech.Count(s => s.Text == "偏右1.0米，往左回"));
            engine.CheckEqual("第一座已离开", false, Tick(r, 10400)?.After.NarrowInside);
            engine.CheckEqual("第二座已进入", true, Tick(r, 10600)?.After.NarrowInside);
            engine.CheckEqual("确实是第二座", "桥二", Tick(r, 10600)?.After.NarrowLabel);
            engine.CheckEqual("第二座已离开", false, Tick(r, 11000)?.After.NarrowInside);
            engine.CheckEqual("桥外第一拍无补播", 0,
                new[] { "上桥", "过了" }.Sum(t => Tick(r, 11200)?.Speech.Count(s => s.StartsWith(t, StringComparison.Ordinal)) ?? 0));
            engine.CheckEqual("桥外第二拍无补播", 0,
                new[] { "上桥", "过了" }.Sum(t => Tick(r, 11400)?.Speech.Count(s => s.StartsWith(t, StringComparison.Ordinal)) ?? 0));
            engine.CheckEqual("最后正常到达", 1, r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("最终任务结束", false, r.FinalState.Following);
        }

        public static void E224_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            // 无标签窄桥沿用旧措辞：反向进入仍念「上桥了」，方向由 NarrowReverse 核对。
            engine.CheckEqual("反向进桥提示", 1, CountBridgeSpeech(r, "上桥了，跟滴答走中线"));
            engine.CheckEqual("反向横向纠偏", 1, CountBridgeSpeech(r, "偏左1.0米，往右回"));
            engine.CheckEqual("反向侧别记录", true, Tick(r, 10200)?.After.NarrowReverse);
            engine.CheckEqual("反向偏量符号", -101f, Tick(r, 10200)?.After.NarrowOffsetCm);
            engine.CheckEqual("反向正常到达", 1, r.Events.Count(e => e.Kind == "Arrived"));
        }

        public static void CheckOffRouteWait(ReplayEngine engine, int at)
        {
            var r = engine.Result;
            engine.CheckEqual("两次寻路", 2, r.PathCalls.Count);
            engine.CheckEqual("两条路线", 2, r.Routes.Count);
            engine.CheckEqual("偏离重算仍只在 13800", 1,
                r.Routes.Count(x => x.TimeMs == 13800 && x.Reason == "偏离重规划"));
            engine.CheckEqual("送往拍不新增寻路", 2, r.PathCalls.Count);
            engine.CheckEqual("等待边界", at == 15799 ? 15800L : 0L,
                Tick(r, at)?.After.NextStepAtMs);
            engine.CheckEqual("目标未变", "测试点", Tick(r, at)?.After.TargetName);
        }

        public static void CheckFloorWait(ReplayEngine engine, int at)
        {
            var r = engine.Result;
            engine.CheckEqual("两次寻路", 2, r.PathCalls.Count);
            engine.CheckEqual("两条路线", 2, r.Routes.Count);
            engine.CheckEqual("换层重算仍在 10200", 1,
                r.Routes.Count(x => x.TimeMs == 10200 && x.Reason == "换层重算"));
            engine.CheckEqual("等待边界", at == 10999 ? 11000L : 0L,
                Tick(r, at)?.After.NextStepAtMs);
            engine.CheckEqual("换层计数保留", 1, Tick(r, at)?.After.FloorReplanCount);
            engine.CheckEqual("没有新增寻路", 2, r.PathCalls.Count);
        }
    }
}
