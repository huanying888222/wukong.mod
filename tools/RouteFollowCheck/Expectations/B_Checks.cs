namespace WkAccess.RouteFollowCheck
{
    public static class B_Checks
    {
        static bool HasSpeech(CaseResult r, string text)
            => r.Speech.Any(s => s.Text == text);

        static TimelineRecord? Tick(CaseResult r, long ms)
            => r.Timeline.LastOrDefault(t => t.Kind == "tick" && t.AtMs == ms);

        public static void B11_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("初始寻路一次", 1, r.PathCalls.Count);
            engine.CheckEqual("没有偏离重规划", 1, r.Routes.Count);
            engine.CheckEqual("没有偏离播报", 0,
                r.Speech.Count(s => s.Text.Contains("偏离", StringComparison.Ordinal)));
            engine.CheckEqual("1800 之后仍无偏离起点", 0L, Tick(r, 10400)?.After.OffRouteSince);
            engine.CheckEqual("偏离计数为零", 0, Tick(r, 10400)?.After.OffRouteCount);
        }

        public static void B12_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("3400 前没有偏离重算记录", 0,
                r.Routes.Count(x => x.Reason == "偏离重规划" && x.TimeMs < 13800));
            engine.CheckEqual("3400 拍仍有偏离起点", 10200L, Tick(r, 13600)?.After.OffRouteSince);
            engine.CheckEqual("3400 拍偏离计数仍为零", 0, Tick(r, 13600)?.After.OffRouteCount);
            engine.CheckEqual("3600 拍重算", "偏离重规划", r.Routes.LastOrDefault()?.Reason);
            engine.CheckEqual("3600 拍重算模式", "NavMesh", r.Routes.LastOrDefault()?.Mode);
            engine.CheckEqual("偏离提示只说一次", 1, r.Speech.Count(s => s.Text == "已偏离路线，正在重新规划"));
            engine.CheckEqual("重算后偏离计数 1", 1, Tick(r, 13800)?.After.OffRouteCount);
            engine.CheckEqual("重算后 2000ms 静默", 15800L, Tick(r, 13800)?.After.NextStepAtMs);
            engine.CheckEqual("寻路两次", 2, r.PathCalls.Count);
        }

        public static void B13_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("3499 未重算", 1, r.Routes.Count);
            engine.CheckEqual("3499 仍保留偏离起点", 10200L, Tick(r, 13699)?.After.OffRouteSince);
            engine.CheckEqual("3499 未出现偏离播报", 0,
                r.Speech.Count(s => s.Text.Contains("偏离", StringComparison.Ordinal)));
            engine.CheckEqual("3499 未额外寻路", 1, r.PathCalls.Count);
        }

        public static void B14_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("3500 开始重算", "偏离重规划", r.Routes.LastOrDefault()?.Reason);
            engine.CheckEqual("3500 重算时间", 13700L, r.Routes.LastOrDefault()?.TimeMs);
            engine.CheckEqual("3500 只寻路两次", 2, r.PathCalls.Count);
            engine.CheckEqual("3500 后 2000ms 等待", 15700L, Tick(r, 13700)?.After.NextStepAtMs);
        }

        public static void B15_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("前进 899 仍重算", "偏离重规划", r.Routes.LastOrDefault()?.Reason);
            engine.CheckEqual("前进 899 重算时机", 13800L, r.Routes.LastOrDefault()?.TimeMs);
            engine.CheckEqual("偏离提示", 1, r.Speech.Count(s => s.Text == "已偏离路线，正在重新规划"));
        }

        public static void B16_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("前进 900 不重算", 1, r.Routes.Count);
            engine.CheckEqual("900 没有新增寻路", 1, r.PathCalls.Count);
            engine.CheckEqual("900 没有偏离播报", 0,
                r.Speech.Count(s => s.Text.Contains("偏离", StringComparison.Ordinal)));
            engine.CheckEqual("900 偏离计时清零", 0L, Tick(r, 13800)?.After.OffRouteSince);
            engine.CheckEqual("900 偏离计数清零", 0, Tick(r, 13800)?.After.OffRouteCount);
            engine.CheckEqual("900 不设置等待", 0L, Tick(r, 13800)?.After.NextStepAtMs);
            engine.CheckEqual("900 起始进度用双精度保存", 5000d,
                Tick(r, 13800)?.After.OffRouteStartProgress);
        }

        public static void B18_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("前进 901 不重算", 1, r.Routes.Count);
            engine.CheckEqual("前进 901 清零", 0L, Tick(r, 13800)?.After.OffRouteSince);
            engine.CheckEqual("前进 901 计数清零", 0, Tick(r, 13800)?.After.OffRouteCount);
            engine.CheckEqual("前进 901 未额外寻路", 1, r.PathCalls.Count);
        }

        public static void B17_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("回线后不重算", 1, r.Routes.Count);
            engine.CheckEqual("回线后偏离状态清零", 0L, Tick(r, 13600)?.After.OffRouteSince);
            engine.CheckEqual("回线后播放无偏离句", 0,
                r.Speech.Count(s => s.Text.Contains("偏离", StringComparison.Ordinal)));
        }

        public static void B21_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("接回原内置折线不另问主路", 1, r.PathCalls.Count);
            engine.CheckEqual("接回腿起点终点", "(5000,2000,0) (5000,0,0)",
                r.PathCalls.FirstOrDefault()?.Start + " " + r.PathCalls.FirstOrDefault()?.Goal);
            engine.CheckEqual("选路原因", "偏离回到内置路线", r.Routes.LastOrDefault()?.Reason);
            engine.CheckEqual("选路模式保持内置", "内置", r.Routes.LastOrDefault()?.Mode);
            engine.CheckEqual("接回提示", 1,
                r.Speech.Count(s => s.Text == "已偏离路线，带你回到路线上最近的点，在前方20米"));
            engine.CheckEqual("不再叠正在重新规划", 0,
                r.Speech.Count(s => s.Text == "已偏离路线，正在重新规划"));
            engine.CheckEqual("接回路径三点", 3, r.Routes.LastOrDefault()?.Path.Count);
            engine.CheckEqual("重算后 2000ms 等待", 15800L, Tick(r, 13800)?.After.NextStepAtMs);
            engine.CheckEqual("同目标接回仍用原折线末点", "(20000,0,0)",
                Tick(r, 13800)?.After.CacheEndPoint.ToString());
            engine.CheckEqual("同目标接回仍保留末端闸门", true, Tick(r, 13800)?.After.CacheRouteNarrow);
        }

        public static void B22_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("NavMesh 重规划", "偏离重规划", r.Routes.LastOrDefault()?.Reason);
            engine.CheckEqual("NavMesh 模式", "NavMesh", r.Routes.LastOrDefault()?.Mode);
            engine.CheckEqual("普通偏离提示", 1, r.Speech.Count(s => s.Text == "已偏离路线，正在重新规划"));
            engine.CheckEqual("重算后 2000ms 等待", 15800L, Tick(r, 13800)?.After.NextStepAtMs);
            engine.CheckEqual("只比初始多一次寻路", 2, r.PathCalls.Count);
        }

        public static void B23_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("偏离提示仍在", 1, r.Speech.Count(s => s.Text == "已偏离路线，正在重新规划"));
            engine.CheckEqual("重算失败后停止", false, r.FinalState.Following);
            engine.CheckEqual("重算失败后任务注销", 0, r.FinalState.SchedulerEntryCount);
            engine.CheckEqual("重算失败仍只一条选路", 1, r.Routes.Count);
            engine.CheckEqual("重算失败包含主路与六个落脚点候选尝试", 8, r.PathCalls.Count);
        }

        public static void B24_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("三次确认：前两次重算", 3, r.Routes.Count);
            engine.CheckEqual("重算原因顺序", "发起导航,偏离重规划,偏离重规划",
                string.Join(",", r.Routes.Select(x => x.Reason)));
            engine.CheckEqual("第三次确认停止播报", 1,
                r.Speech.Count(s => s.Text == "当前位置离路线太远，无法导航，请返回道路上再试"));
            engine.CheckEqual("第三次确认后停止", false, r.FinalState.Following);
            engine.CheckEqual("第三次确认后无任务", 0, r.FinalState.SchedulerEntryCount);
            engine.CheckEqual("第二次确认后计数 2", 2, Tick(r, 19300)?.After.OffRouteCount);
            engine.CheckEqual("第三次确认时没有第三次重算", 3, r.PathCalls.Count);
        }

        public static void B25_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("一次重算", 2, r.Routes.Count);
            engine.CheckEqual("正常一拍拍后计数清零", 0, Tick(r, 15800)?.After.OffRouteCount);
            engine.CheckEqual("正常一拍后仍在跟随", true, Tick(r, 15800)?.After.Following);
            engine.CheckEqual("正常一拍没有新增寻路", 2, r.PathCalls.Count);
        }

        public static void B31_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("同层优先不换层", 0, r.Speech.Count(s => s.Text.StartsWith("换了一层", StringComparison.Ordinal)));
            engine.CheckEqual("同层优先无重算", 1, r.Routes.Count);
            engine.CheckEqual("同层优先只寻路一次", 1, r.PathCalls.Count);
            engine.CheckEqual("换层计数 0", 0, r.FinalState.FloorReplanCount);
        }

        public static void CheckFloorCompetition(ReplayEngine engine, bool inBand)
        {
            var r = engine.Result;
            var tick = Tick(r, 10000);
            engine.CheckEqual("竞争首拍确实执行", 1, tick?.FiredEntries.Count);
            engine.CheckEqual("远段在同层带宽内才开始偏离计时", inBand ? 10000L : 0L, tick?.After.OffRouteSince);
            engine.CheckEqual("同层投影进度", inBand ? 5000f : 0f, tick?.After.OffRouteStartProgress);
            engine.CheckEqual("无额外换层寻路", 1, r.PathCalls.Count);
        }

        public static void B32_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("高差 500 触发换层", 1,
                r.Speech.Count(s => s.Text == "换了一层，重新找路"));
            engine.CheckEqual("换层重算原因", "换层重算", r.Routes.LastOrDefault()?.Reason);
            engine.CheckEqual("换层重算模式", "NavMesh", r.Routes.LastOrDefault()?.Mode);
            engine.CheckEqual("是投影落空不是 Z 跳", true,
                r.Logs.Any(l => l.Message.Contains("折线上没有同层路段", StringComparison.Ordinal)));
            engine.CheckEqual("重算后 800ms 等待", 10800L, Tick(r, 10000)?.After.NextStepAtMs);
            engine.CheckEqual("重算后计数 1", 1, Tick(r, 10000)?.After.FloorReplanCount);
        }

        public static void B33_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("高差 499 不换层", 0,
                r.Speech.Count(s => s.Text.StartsWith("换了一层", StringComparison.Ordinal)));
            engine.CheckEqual("高差 499 不重算", 1, r.Routes.Count);
            engine.CheckEqual("高差 499 不再寻路", 1, r.PathCalls.Count);
        }

        public static void B34_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("单拍 Z 跳 500 触发", 1,
                r.Speech.Count(s => s.Text == "换了一层，重新找路"));
            engine.CheckEqual("是 Z 跳不是同层落空", true,
                r.Logs.Any(l => l.Message.Contains("人 z 单拍跳", StringComparison.Ordinal)));
            engine.CheckEqual("Z 跳重算原因", "换层重算", r.Routes.LastOrDefault()?.Reason);
        }

        public static void B35_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("单拍 Z 跳 499 不触发", 0,
                r.Speech.Count(s => s.Text.StartsWith("换了一层", StringComparison.Ordinal)));
            engine.CheckEqual("单拍 Z 跳 499 不重算", 1, r.Routes.Count);
        }

        public static void B36_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("换层重算最多三次", 3,
                r.Routes.Count(x => x.Reason == "换层重算"));
            engine.CheckEqual("换层提示只说一次", 1,
                r.Speech.Count(s => s.Text == "换了一层，重新找路"));
            engine.CheckEqual("800ms 等待内不新增重算", 2, r.Routes.Count(x => x.TimeMs <= 10600));
            engine.CheckEqual("冷却内不新增重算", 2, r.Routes.Count(x => x.TimeMs < 13000));
            engine.CheckEqual("冷却到点第二次", 3, r.Routes.Count(x => x.TimeMs <= 13000));
            engine.CheckEqual("第三次到点", 4, r.Routes.Count(x => x.TimeMs <= 16000));
            engine.CheckEqual("上限挡第四次", 4, r.Routes.Count);
            engine.CheckEqual("最终换层计数 3", 3, r.FinalState.FloorReplanCount);
            engine.CheckEqual("每次重算都成功寻路", 4, r.PathCalls.Count);
        }

        public static void B37_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("换层失败不停止", true, Tick(r, 10000)?.After.Following);
            engine.CheckEqual("换层失败保留旧路线", "(7000,0,0)", Tick(r, 10000)?.After.PathLast.ToString());
            engine.CheckEqual("换层失败保留两点路径", 2, Tick(r, 10000)?.After.PathCount);
            engine.CheckEqual("换层失败有日志", true,
                r.Logs.Any(l => l.Message.Contains("换层重算失败", StringComparison.Ordinal)));
            engine.CheckEqual("换层提示仍在", 1,
                r.Speech.Count(s => s.Text == "换了一层，重新找路"));
        }

        public static void B38_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("同时满足先走换层", 1,
                r.Speech.Count(s => s.Text == "换了一层，重新找路"));
            engine.CheckEqual("同时满足不走偏离播报", 0,
                r.Speech.Count(s => s.Text.Contains("已偏离路线", StringComparison.Ordinal)));
            engine.CheckEqual("同时满足留下换层日志", true,
                r.Logs.Any(l => l.Message.Contains("换层重算", StringComparison.Ordinal)));
            engine.CheckEqual("同时满足只一条换层重算", 2, r.PathCalls.Count);
        }

        public static void B39_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("一次换层重算", 2, r.Routes.Count);
            engine.CheckEqual("回到同层后换层计数清零", 0, Tick(r, 10800)?.After.FloorReplanCount);
            engine.CheckEqual("清零后仍跟随", true, Tick(r, 10800)?.After.Following);
            engine.CheckEqual("清零后未新增寻路", 2, r.PathCalls.Count);
        }

        public static void B41_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("未导航重询播报", 1, r.Speech.Count(s => s.Text == "未在导航中"));
            engine.CheckEqual("未导航重询 interrupt", true,
                r.Speech.FirstOrDefault(s => s.Text == "未在导航中")?.Interrupt);
            engine.CheckEqual("未导航不寻路", 0, r.PathCalls.Count);
            engine.CheckEqual("未导航不登记任务", 0, r.SchedulerRecords.Count(x => x.Kind == "register"));
            engine.CheckEqual("未导航不选路", 0, r.Routes.Count);
            engine.CheckEqual("未导航不通知自动转视角", 0,
                r.AutoPathCalls.Count(a => a.Method == "OnPlayerRequestedRepath"));
        }

        public static void B42_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("重询再寻路一次", 2, r.PathCalls.Count);
            engine.CheckEqual("重询选路原因", "玩家主动重询", r.Routes.LastOrDefault()?.Reason);
            engine.CheckEqual("刷新播报", 1, r.Speech.Count(s => s.Text == "导航路线已刷新"));
            engine.CheckEqual("刷新播报 interrupt", true,
                r.Speech.FirstOrDefault(s => s.Text == "导航路线已刷新")?.Interrupt);
            engine.CheckEqual("重询后仍跟随", true, Tick(r, 10200)?.After.Following);
            engine.CheckEqual("重询后任务未换", "task#1", Tick(r, 10200)?.After.TickEntry);
            engine.CheckEqual("主动重询通知自动转视角一次", 1,
                r.AutoPathCalls.Count(a => a.Method == "OnPlayerRequestedRepath"));
        }

        public static void B43_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("重询失败提示", 1, r.Speech.Count(s => s.Text == "没问到路"));
            engine.CheckEqual("重询失败播报 interrupt", true,
                r.Speech.FirstOrDefault(s => s.Text == "没问到路")?.Interrupt);
            engine.CheckEqual("主动失败仍报没有可走路径", 1,
                r.Speech.Count(s => s.Text.Contains("没有可走路径", StringComparison.Ordinal)));
            engine.CheckEqual("重询失败仍跟随", true, Tick(r, 10200)?.After.Following);
            engine.CheckEqual("重询失败旧路径还在", "(2000,0,0)", Tick(r, 10200)?.After.PathLast.ToString());
            engine.CheckEqual("重询失败任务还在", "task#1", Tick(r, 10200)?.After.TickEntry);
            engine.CheckEqual("只多一次寻路", 2, r.PathCalls.Count);
        }

        public static void B44_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("切换目标重算原因", "切换目标", r.Routes.LastOrDefault()?.Reason);
            engine.CheckEqual("切换目标新终点", "(20000,0,0)",
                r.Routes.LastOrDefault()?.Path.LastOrDefault()?.ToString());
            engine.CheckEqual("切换目标不换任务", 1, r.SchedulerRecords.Count(x => x.Kind == "register"));
            var obs = r.Timeline.LastOrDefault(t => t.Args == "切换后");
            engine.CheckEqual("切换后目标 B", "B", obs?.After.TargetName);
            engine.CheckEqual("切换后 owner B", "B", obs?.After.Owner);
            engine.CheckEqual("切换后仍是 task#1", "task#1", obs?.After.TickEntry);
        }

        public static void B45_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("切目标失败停止", false, r.FinalState.Following);
            engine.CheckEqual("切目标失败清 owner", "(null)", r.FinalState.Owner);
            engine.CheckEqual("切目标失败无任务", 0, r.FinalState.SchedulerEntryCount);
            engine.CheckEqual("切目标失败没有刷新提示", 0,
                r.Speech.Count(s => s.Text == "导航路线已刷新"));
            engine.CheckEqual("切目标失败没有只报没问到路", 0,
                r.Speech.Count(s => s.Text == "没问到路"));
            engine.CheckEqual("切目标失败由无路径收尾", true,
                r.Speech.Any(s => s.Text.StartsWith("到B没有可走路径", StringComparison.Ordinal)) ||
                r.Speech.Any(s => s.Text.StartsWith("到测试点没有可走路径", StringComparison.Ordinal)));
        }

        public static void B46_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("节点播报", "前，200米", string.Join(" ｜ ", Tick(r, 10200)?.Speech ?? new List<string>()));
            engine.CheckEqual("节点播报 interrupt", true,
                r.Speech.FirstOrDefault(s => s.Text == "前，200米")?.Interrupt);
            engine.CheckEqual("同拍没有剩余150米", 0,
                r.Speech.Count(s => s.Text.StartsWith("剩余150米", StringComparison.Ordinal)));
        }

        public static void B47_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("第一个节点播报", 1, Tick(r, 10200)?.Speech.Count);
            engine.CheckEqual("不足 1000 厘米的节点不播", 0, Tick(r, 12000)?.Speech.Count);
        }

        public static void B48_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("1000ms 节点被节流", 0, Tick(r, 11200)?.Speech.Count);
            engine.CheckEqual("1200ms 节点允许", "前，30米", string.Join(" ｜ ", Tick(r, 11400)?.Speech ?? new List<string>()));
            engine.CheckEqual("首个节点正常播报", "前，50米", string.Join(" ｜ ", Tick(r, 10200)?.Speech ?? new List<string>()));
        }

        public static void B49_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("锚点 3000ms 内用声呐方向", "剩余250米，右方",
                string.Join(" ｜ ", Tick(r, 10000)?.Speech ?? new List<string>()));
            engine.CheckEqual("进度句 interrupt", true,
                r.Speech.FirstOrDefault(s => s.Text == "剩余250米，右方")?.Interrupt);
            engine.CheckEqual("信标锚点调用发生", true,
                r.BeaconCalls.Any(b => b.Method == "TryGetAnchor"));
        }

        public static void B410_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("锚点 3001ms 退回路线方向", "剩余250米，前方",
                string.Join(" ｜ ", Tick(r, 10000)?.Speech ?? new List<string>()));
            engine.CheckEqual("过期锚点未被采用", 0,
                r.Speech.Count(s => s.Text == "剩余250米，右方"));
            engine.CheckEqual("进度句 interrupt", true,
                r.Speech.FirstOrDefault(s => s.Text == "剩余250米，前方")?.Interrupt);
        }
    }
}
