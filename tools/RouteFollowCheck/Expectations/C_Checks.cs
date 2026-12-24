namespace WkAccess.RouteFollowCheck
{
    public static class C_Checks
    {
        static TimelineRecord? Tick(CaseResult r, long ms)
            => r.Timeline.LastOrDefault(t => t.Kind == "tick" && t.AtMs == ms);

        static void CheckArrived(ReplayEngine engine, bool expected, string name)
        {
            var r = engine.Result;
            engine.CheckEqual(name + " Arrived 次数", expected ? 1 : 0,
                r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual(name + " 到达播报次数", expected ? 1 : 0,
                r.Speech.Count(s => s.Text == "已到达测试点"));
        }

        public static void C11_Check(ReplayEngine engine)
        {
            CheckArrived(engine, true, "平面 299");
            engine.CheckEqual("平面 299 后收尾", false, Tick(engine.Result, 10200)?.After.Following);
        }

        public static void C12_Check(ReplayEngine engine)
        {
            CheckArrived(engine, false, "平面 300");
            engine.CheckEqual("平面 300 仍跟随", true, Tick(engine.Result, 10200)?.After.Following);
        }

        public static void C13_Check(ReplayEngine engine)
        {
            CheckArrived(engine, false, "平面 301");
            engine.CheckEqual("平面 301 仍跟随", true, Tick(engine.Result, 10200)?.After.Following);
        }

        static void CheckVerticalArrival(ReplayEngine engine, string name)
        {
            CheckArrived(engine, true, name);
        }

        public static void C14_Check(ReplayEngine engine) => CheckVerticalArrival(engine, "上方 799");
        public static void C17_Check(ReplayEngine engine) => CheckVerticalArrival(engine, "下方 799");

        static void CheckVerticalGate(ReplayEngine engine, string direction, int expectedCount)
        {
            var r = engine.Result;
            string text = $"还没到测试点，{direction}，继续朝信标走";
            engine.CheckEqual("高差闸门播报", expectedCount, r.Speech.Count(s => s.Text == text));
            engine.CheckEqual("高差闸门不报到达", 0, r.Speech.Count(s => s.Text.StartsWith("已到达", StringComparison.Ordinal)));
            engine.CheckEqual("高差闸门不产生事件", 0, r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("高差闸门 interrupt", false,
                r.Speech.FirstOrDefault(s => s.Text == text)?.Interrupt);
        }

        public static void C15_Check(ReplayEngine engine)
        {
            CheckVerticalGate(engine, "目标在你下方", 1);
            engine.CheckEqual("高差拦截提示只一次", true, Tick(engine.Result, 10000)?.After.CacheGateSpoke);
        }

        public static void C16_Check(ReplayEngine engine)
        {
            CheckVerticalGate(engine, "目标在你下方", 1);
        }

        public static void C18_Check(ReplayEngine engine)
        {
            CheckVerticalGate(engine, "目标在你上方", 1);
            engine.CheckEqual("负向高差拦截提示只一次", true, Tick(engine.Result, 10000)?.After.CacheGateSpoke);
        }

        public static void C19_Check(ReplayEngine engine)
        {
            CheckVerticalGate(engine, "目标在你上方", 1);
        }

        public static void C110_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("5 米覆盖：第一次到达", 1,
                r.Events.Count(e => e.Kind == "Arrived" && e.TimeMs == 10000));
            engine.CheckEqual("第二次未传覆盖：300 厘米不报到达", 0,
                r.Speech.Count(s => s.Text == "已到达测试点" && s.TimeMs == 10400));
            engine.CheckEqual("第二次 300 厘米仍跟随", true, Tick(r, 10400)?.After.Following);
            engine.CheckEqual("第二次 299 厘米到达", 1,
                r.Speech.Count(s => s.Text == "已到达测试点" && s.TimeMs == 10600));
            engine.CheckEqual("一共两次到达事件", 2, r.Events.Count(e => e.Kind == "Arrived"));
        }

        public static void C111_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("5 米覆盖：500 厘米不报到达", 0,
                r.Speech.Count(s => s.Text == "已到达测试点" && s.TimeMs == 10000));
            engine.CheckEqual("5 米覆盖：500 厘米仍跟随", true, Tick(r, 10000)?.After.Following);
            engine.CheckEqual("5 米覆盖：499 厘米报到达", 1,
                r.Speech.Count(s => s.Text == "已到达测试点" && s.TimeMs == 10200));
        }

        public static void C21_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("目标平面 200 不到", 0, r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("只拦住不念还没到", 0,
                r.Speech.Count(s => s.Text.StartsWith("还没到", StringComparison.Ordinal)));
            engine.CheckEqual("留下末端闸门日志", true,
                r.Logs.Any(l => l.Message.Contains("内置折线末端闸门", StringComparison.Ordinal)));
            engine.CheckEqual("拦下后仍跟随", true, Tick(r, 10200)?.After.Following);
        }

        public static void C22_Check(ReplayEngine engine)
        {
            engine.CheckEqual("目标平面 199 兜底到达", 1, engine.Result.Events.Count(e => e.Kind == "Arrived"));
        }

        public static void C23_Check(ReplayEngine engine)
        {
            engine.CheckEqual("末点高 399 通过", 1, engine.Result.Events.Count(e => e.Kind == "Arrived"));
        }

        public static void C24_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("末点高 400 拦下", 0, r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("不念还没到", 0,
                r.Speech.Count(s => s.Text.StartsWith("还没到", StringComparison.Ordinal)));
            engine.CheckEqual("末端闸门有日志", true,
                r.Logs.Any(l => l.Message.Contains("内置折线末端闸门", StringComparison.Ordinal)));
            engine.CheckEqual("末端拦下后走进截断续航", 1,
                r.Speech.Count(s => s.Text == "自动续航"));
            engine.CheckEqual("同目标续航仍用原折线末点", "(10000,0,400)",
                Tick(r, 10200)?.After.CacheEndPoint.ToString());
            engine.CheckEqual("同目标续航仍保留末端闸门", true, Tick(r, 10200)?.After.CacheRouteNarrow);
        }

        public static void C25_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("末点与目标恰好 300 不启用额外检查", 1,
                r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("普通半径仍能到达", 1,
                r.Speech.Count(s => s.Text == "已到达测试点"));
        }

        public static void CheckEndDistance(ReplayEngine engine, int distance)
        {
            var r = engine.Result;
            var tick = Tick(r, 10200);
            engine.CheckEqual("实际启用内置路线", true, tick?.Before.CacheRouteNarrow);
            engine.CheckEqual("玩家离末点", (float)distance, tick?.Before.CacheEndPoint.X - tick?.Before.PlayerX);
            CheckArrived(engine, distance == 299, "末点平面门限");
            engine.CheckEqual("末端等号只记日志", distance == 300,
                r.Logs.Any(l => l.Message.Contains("内置折线末端闸门", StringComparison.Ordinal)));
            engine.CheckEqual("无多余高差提示", 0, r.Speech.Count(s => s.Text.StartsWith("还没到", StringComparison.Ordinal)));
        }

        public static void C31_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("最近点是末点但不续航", 0, r.Speech.Count(s => s.Text == "自动续航"));
            engine.CheckEqual("不报路线尽头", 0,
                r.Speech.Count(s => s.Text.StartsWith("已到路线尽头", StringComparison.Ordinal)));
            engine.CheckEqual("没有误报到达", 0, r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("仍然跟随", true, Tick(r, 10200)?.After.Following);
        }

        public static void C32_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("到末点 300 内续航", 1, r.Speech.Count(s => s.Text == "自动续航"));
            engine.CheckEqual("续航选路原因", "截断续航", r.Routes.LastOrDefault()?.Reason);
            engine.CheckEqual("续航不报到达", 0, r.Events.Count(e => e.Kind == "Arrived"));
            engine.CheckEqual("续航后仍跟随", true, Tick(r, 10200)?.After.Following);
        }

        public static void C33_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("缩短 500 仍算无进展", 1, Tick(r, 10200)?.After.EndReplanCount);
            engine.CheckEqual("续航选路", "截断续航", r.Routes.LastOrDefault()?.Reason);
            engine.CheckEqual("新终点", "(20500,0,0)", r.Routes.LastOrDefault()?.Path.LastOrDefault()?.ToString());
        }

        public static void C34_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("缩短超过 500 算进展", 0, Tick(r, 10200)?.After.EndReplanCount);
            engine.CheckEqual("新终点", "(20501,0,0)", r.Routes.LastOrDefault()?.Path.LastOrDefault()?.ToString());
        }

        public static void C35_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("三次无进展续航", 3, r.Speech.Count(s => s.Text == "自动续航"));
            engine.CheckEqual("路线尽头只报一次", 1,
                r.Speech.Count(s => s.Text.StartsWith("已到路线尽头", StringComparison.Ordinal)));
            engine.CheckEqual("路线尽头后仍跟随", true, Tick(r, 10800)?.After.Following);
            engine.CheckEqual("路线尽头后不再重复", 1,
                r.Speech.Count(s => s.Text.StartsWith("已到路线尽头", StringComparison.Ordinal)));
            engine.CheckEqual("尽头提示后一拍无新语音", 0, Tick(r, 11000)?.Speech.Count);
        }

        public static void C36_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("续航失败播报", 1, r.Speech.Count(s => s.Text == "自动续航"));
            engine.CheckEqual("续航失败停止", false, r.FinalState.Following);
            engine.CheckEqual("续航失败注销任务", 0, r.FinalState.SchedulerEntryCount);
            engine.CheckEqual("续航只尝试一次", 2, r.PathCalls.Count);
        }

        public static void C37_Check(ReplayEngine engine)
        {
            engine.CheckEqual("平面 300 等号触发续航", 1,
                engine.Result.Speech.Count(s => s.Text == "自动续航"));
        }

        public static void C38_Check(ReplayEngine engine)
        {
            engine.CheckEqual("高差 800 等号触发续航", 1,
                engine.Result.Speech.Count(s => s.Text == "自动续航"));
        }

        public static void C39_Check(ReplayEngine engine)
        {
            var r = engine.Result;
            engine.CheckEqual("高差 801 不算尽头", 0, r.Speech.Count(s => s.Text == "自动续航"));
            engine.CheckEqual("高差 801 走换层分支", true,
                r.Speech.Any(s => s.Text == "换了一层，重新找路"));
            engine.CheckEqual("高差 801 仍跟随", true, Tick(r, 10200)?.After.Following);
        }
    }
}
