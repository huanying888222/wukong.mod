namespace WkAccess.RouteFollowCheck
{
    public static partial class E_Inputs
    {
        public static void RegisterSecondBatch(List<CaseDefinition> list)
        {
            void Add(string id, string title, string note, Func<FixtureSet> fixture,
                Action<ReplayEngine> run, Action<ReplayEngine> check)
                => list.Add(new CaseDefinition
                {
                    Id = id,
                    Group = "E2",
                    Title = title,
                    Kind = CaseKind.Normal,
                    UsesOfficialData = false,
                    InputNote = note,
                    BuildFixture = fixture,
                    Run = run,
                    Check = check,
                });

            Add("E2.7", "A 重询后由匹配的 StopIfOwner 停止，再启动 B", "A 请求重询后按 A 的发起人停止，再全新启动 B；旧重询不得进入 B。",
                () => ScenarioHelpers.Empty("空路线、空窄桥"), E27_Run, SecondBatchChecks.E27_Check);
            Add("E2.8", "同一发起人运行中直接切 B，旧重询不落到 B", "A 请求重询后不停止，直接用同一发起人切换 B；只算 B 的切换目标。",
                () => ScenarioHelpers.Empty("空路线、空窄桥"), E28_Run, SecondBatchChecks.E28_Check);
            Add("E2.9", "切 B 后玩家再重询，错误发起人的 StopIfOwner 不得吞掉", "先 A 请求切 B，再由 B 主动重询；错误 owner 停止后，B 的请求仍须消费并反馈。",
                () => ScenarioHelpers.Empty("空路线、空窄桥"), E29_Run, SecondBatchChecks.E29_Check);
            Add("E2.10", "B 主动重询时角色暂缺，恢复后仍消费", "B 请求重询后角色为空一拍，恢复后的有效拍必须消费 B 的请求。",
                () => ScenarioHelpers.Empty("空路线、空窄桥"), E210_Run, SecondBatchChecks.E210_Check);
            Add("E2.11", "快速 A 请求后切 B 再切 C，只接纳 C", "A 尚未消费的请求、B 的中间切换都不能落到最终 C。",
                () => ScenarioHelpers.Empty("空路线、空窄桥"), E211_Run, SecondBatchChecks.E211_Check);
            Add("E2.12", "旧内置末端只记日志后切 B，高差提示仍出现", "A 的内置末端闸门只记日志并占用提示位；B 的高差闸门仍应独立提示。",
                () => BuiltInRouteFixture(), E212_Run, SecondBatchChecks.E212_Check);
            Add("E2.13", "切 B 后 B 在下方 799 厘米正常到达", "A 已提示 800 厘米高差；B 与玩家平面重合、低 799 厘米，应直接到达。",
                () => ScenarioHelpers.Empty("空路线、空窄桥"), e => RunSwitchVertical(e, 1, true), SecondBatchChecks.E213_Check);
            Add("E2.14", "切 B 后 B 在上方 800 厘米独立提示", "A 已提示高差；B 在玩家上方 800 厘米，应提示目标在上方。",
                () => ScenarioHelpers.Empty("空路线、空窄桥"), e => RunSwitchVertical(e, 1600, false), SecondBatchChecks.E214_Check);
            Add("E2.15", "切 B 后 B 在上方 801 厘米独立提示", "A 已提示高差；B 在玩家上方 801 厘米，仍应提示且不到达。",
                () => ScenarioHelpers.Empty("空路线、空窄桥"), e => RunSwitchVertical(e, 1601, false), SecondBatchChecks.E215_Check);
            Add("E2.16", "同位置直接启动 B，不走旧末端也不多说续航", "B 直接启动，寻路末点就是 B；与 E2.4 先 A 后 B 对照。",
                () => ScenarioHelpers.Empty("空路线、空窄桥"), E216_Run, SecondBatchChecks.E216_Check);
            Add("E2.17", "切 B 后 B 命中自己的内置路线，用自己的末点", "A、B 各有内置路线；切换后到达闸门必须盯 B 的末点 130 米。",
                () => TwoBuiltInRoutesFixture(), E217_Run, SecondBatchChecks.E217_Check);
            Add("E2.18", "换层重算 800ms 等待中切 B", "A 换层重算后等待；切 B 的首拍应正常处理，检查旧换层计数、时间和高度已重置。",
                () => ScenarioHelpers.Empty("空路线、空窄桥"), E218_Run, SecondBatchChecks.E218_Check);
            Add("E2.19", "等待中切 B 后先遇剧情再遇角色为空", "B 首拍仍在剧情，下一拍角色为空，恢复后才允许向 B 寻路。",
                () => ScenarioHelpers.Empty("空路线、空窄桥"), E219_Run, SecondBatchChecks.E219_Check);

            foreach (int delta in new[] { 1999, 2000, 2001 })
            {
                int captured = delta;
                string id = delta switch { 1999 => "E2.20", 2000 => "E2.21", _ => "E2.22" };
                Add(id, $"窄桥切目标后 {delta} 毫秒：同侧节流边界", "A、B 目标坐标不同但同桥同侧同向；切 B 后只在允许的拍判断纠偏。",
                    () => NarrowBridgeFixture(), e => RunNarrowSwitchAt(e, captured),
                    e => SecondBatchChecks.CheckNarrowSwitchAt(e, captured));
            }

            Add("E2.23", "连续经过两座桥：出桥复位、桥外不补播、正常到达", "合成两座普通桥；离开第一座后进入第二座，出桥后连续多拍在桥外。",
                () => TwoNarrowBridgeFixture(), E223_Run, SecondBatchChecks.E223_Check);
            Add("E2.24", "反向过桥的横向纠偏与方向", "从 100 米向 0 米反向过合成桥，在桥中向右（坐标 +Y）偏 101 厘米。",
                () => NarrowBridgeFixture(), E224_Run, SecondBatchChecks.E224_Check);
        }

        static FixtureSet TwoBuiltInRoutesFixture() => new()
        {
            PathsJson = FixtureJson.Routes(
                new RouteSpec(MapBys, V(0, 0, 0), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0))
                {
                    Note = "旧 A 内置路线",
                },
                new RouteSpec(MapBys, V(11000, 0, 0), V(13000, 0, 0), V(11000, 0, 0), V(13000, 0, 0))
                {
                    Note = "B 自己的内置路线",
                }),
            NarrowJson = FixtureJson.Narrow(),
            Description = "两条合成内置路线",
        };

        static FixtureSet TwoNarrowBridgeFixture() => new()
        {
            PathsJson = FixtureJson.Routes(),
            NarrowJson = FixtureJson.Narrow(
                new NarrowSpec(MapBys, "桥一", false, V(0, 0, 0), V(10000, 0, 0)),
                new NarrowSpec(MapBys, "桥二", false, V(20000, 0, 0), V(30000, 0, 0))),
            Description = "两座合成普通窄桥",
        };

        static void E27_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A", V(0, 0, 0), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0));
            e.ExpectPath("B", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("A", V(10000, 0, 0), a);
            e.Tick();
            e.RequestRepath();
            e.StopIfOwner(a);
            e.StartFollowTo("B", V(20000, 0, 0), b);
            e.SetTime(10200);
            e.Tick();
            e.Stop();
        }

        static void E28_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A", V(0, 0, 0), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0));
            e.ExpectPath("B", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("A", V(10000, 0, 0), a);
            e.Tick();
            e.RequestRepath();
            e.StartFollowTo("B", V(20000, 0, 0), a);
            e.SetTime(10200);
            e.Tick();
            e.Stop();
        }

        static void E29_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            var c = e.NewOwner("C", "C");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A", V(0, 0, 0), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0));
            e.ExpectPath("B 切换", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.ExpectPath("B 重询", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("A", V(10000, 0, 0), a);
            e.Tick();
            e.RequestRepath();
            e.StartFollowTo("B", V(20000, 0, 0), b);
            e.SetTime(10200);
            e.Tick();
            e.SetTime(10400);
            e.RequestRepath();
            e.StopIfOwner(c);
            e.SetTime(10600);
            e.Tick();
            e.Stop();
        }

        static void E210_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A", V(0, 0, 0), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0));
            e.ExpectPath("B 切换", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.ExpectPath("B 重询", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("A", V(10000, 0, 0), a);
            e.Tick();
            e.StartFollowTo("B", V(20000, 0, 0), b);
            e.SetTime(10200);
            e.Tick();
            e.SetTime(10400);
            e.RequestRepath();
            e.SetPawnMissing(true, false);
            e.Tick();
            e.SetTime(10600);
            e.SetPawnMissing(false, false);
            e.Tick();
            e.Stop();
        }

        static void E211_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            var c = e.NewOwner("C", "C");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A", V(0, 0, 0), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0));
            e.ExpectPath("C", V(0, 0, 0), V(25000, 0, 0), V(0, 0, 0), V(25000, 0, 0));
            e.StartFollowTo("A", V(10000, 0, 0), a);
            e.Tick();
            e.RequestRepath();
            e.StartFollowTo("B", V(15000, 0, 0), b);
            e.StartFollowTo("C", V(25000, 0, 0), c);
            e.SetTime(10200);
            e.Tick();
            e.Stop();
        }

        static void E212_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.StartFollowTo("A 内置", V(10250, 0, 0), a);
            e.Tick();
            e.SetPlayer(10500, 0, 0);
            e.SetTime(10200);
            e.Tick();
            e.Observe("A 末端只记日志");
            e.ExpectPath("B 高差", V(10500, 0, 0), V(10500, 0, 800),
                V(10500, 0, 0), V(20000, 0, 800));
            e.StartFollowTo("B 高差", V(10500, 0, 800), b);
            e.SetTime(10400);
            e.Tick();
            e.Stop();
        }

        static void RunSwitchVertical(ReplayEngine e, float bGoalZ, bool arrive)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(9999, 0, 800);
            e.ExpectPath("A 高差", V(9999, 0, 800), V(10000, 0, 0),
                V(0, 0, 0), V(9000, 0, 800), V(20000, 0, 800));
            e.StartFollowTo("A 高差", V(10000, 0, 0), a);
            e.Tick();
            e.SetTime(10200);
            e.ExpectPath("B 高差", V(9999, 0, 800), V(9999, 0, bGoalZ),
                V(9999, 0, 800), V(20000, 0, bGoalZ));
            e.StartFollowTo("B 高差", V(9999, 0, bGoalZ), b);
            e.Tick();
            e.Stop();
        }

        static void E216_Run(ReplayEngine e)
        {
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(10500, 0, 0);
            e.ExpectPath("B", V(10500, 0, 0), V(10250, 0, 0),
                V(10500, 0, 0), V(10250, 0, 0));
            e.StartFollowTo("B", V(10250, 0, 0), b);
            e.SetTime(10200);
            e.Tick();
            e.Stop();
        }

        static void E217_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.StartFollowTo("A 内置", V(10000, 0, 0), a);
            e.Tick();
            e.SetPlayer(10500, 0, 0);
            e.SetTime(10200);
            e.StartFollowTo("B 内置", V(13000, 0, 0), b);
            e.Tick();
            e.Stop();
        }

        static void E218_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A 初始", V(0, 0, 0), V(20000, 0, 0),
                V(0, 0, 1000), V(20000, 0, 1000));
            e.ExpectPath("A 换层", V(0, 0, 0), V(20000, 0, 0),
                V(0, 0, 1000), V(20000, 0, 1000));
            e.StartFollowTo("A", V(20000, 0, 0), a);
            e.SetTime(10200);
            e.Tick();
            e.Observe("换层后等待");
            e.StartFollowTo("B", V(30000, 0, 0), b);
            e.Observe("切 B 后等待已清");
            e.SetTime(10400);
            e.ExpectPath("B 切换", V(0, 0, 0), V(30000, 0, 0),
                V(0, 0, 0), V(30000, 0, 0));
            e.Tick();
            e.Stop();
        }

        static void E219_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A 初始", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("A", V(20000, 0, 0), a);
            e.Tick();
            e.SetPlayer(5000, 1801, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetTime(13800);
            e.ExpectPath("A 偏离重算", V(5000, 1801, 0), V(20000, 0, 0),
                V(5000, 1801, 0), V(20000, 0, 0));
            e.Tick();
            e.StartFollowTo("B", V(30000, 0, 0), b);
            e.SetCg(true);
            e.SetTime(14000);
            e.Tick();
            e.SetCg(false);
            e.SetPawnMissing(true, false);
            e.SetTime(14200);
            e.Tick();
            e.SetPawnMissing(false, false);
            e.SetTime(14400);
            e.ExpectPath("B 恢复后", V(5000, 1801, 0), V(30000, 0, 0),
                V(5000, 1801, 0), V(30000, 0, 0));
            e.Tick();
            e.Stop();
        }

        static void RunNarrowSwitchAt(ReplayEngine e, int delta)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("A", V(20000, 0, 0), a);
            e.Tick();
            e.SetPlayer(5000, 101, 0);
            e.SetTime(10200);
            e.Tick();
            e.ExpectPath("B", V(5000, 101, 0), V(18000, 0, 0),
                V(5000, 101, 0), V(18000, 0, 0));
            e.StartFollowTo("B", V(18000, 0, 0), b);
            e.SetTime(10200 + delta);
            e.Tick();
            e.Stop();
        }

        static void E223_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A", V(0, 0, 0), V(40000, 0, 0), V(0, 0, 0), V(40000, 0, 0));
            e.StartFollowTo("测试点", V(40000, 0, 0), a);
            e.Tick();
            e.SetPlayer(5000, 101, 0);
            e.SetTime(10200); e.Tick();
            e.SetPlayer(15000, 0, 0);
            e.SetTime(10400); e.Tick();
            e.SetPlayer(20000, 0, 0);
            e.SetTime(10600); e.Tick();
            e.SetPlayer(25000, 101, 0);
            e.SetTime(10800); e.Tick();
            e.SetPlayer(32000, 0, 0);
            e.SetTime(11000); e.Tick();
            e.SetTime(11200); e.Tick();
            e.SetPlayer(35000, 0, 0);
            e.SetTime(11400); e.Tick();
            e.SetPlayer(40000, 0, 0);
            e.SetTime(11600); e.Tick();
            e.Stop();
        }

        static void E224_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(10000, 0, 0);
            e.ExpectPath("A", V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0), V(0, 0, 0));
            e.StartFollowTo("测试点", V(0, 0, 0), a);
            e.Tick();
            e.SetPlayer(5000, 101, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(0, 0, 0);
            e.SetTime(10400);
            e.Tick();
            e.Stop();
        }
    }

    public static partial class B_Inputs
    {
        public static void RegisterSecondBatch(List<CaseDefinition> list)
        {
            void Add(string id, string group, string title, string note,
                Action<ReplayEngine> run, Action<ReplayEngine> check)
                => list.Add(new CaseDefinition
                {
                    Id = id,
                    Group = group,
                    Title = title,
                    Kind = CaseKind.Normal,
                    UsesOfficialData = false,
                    InputNote = note,
                    BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                    Run = run,
                    Check = check,
                });

            foreach (int at in new[] { 15799, 15800, 15801 })
            {
                int captured = at;
                string id = at switch { 15799 => "B2.6", 15800 => "B2.7", _ => "B2.8" };
                Add(id, "B2", $"偏离重算后同目标等待：{at} 毫秒送拍", "保留 2000ms 等待；只在到期后执行下一拍。",
                    e => RunOffRouteWait(e, captured), e => SecondBatchChecks.CheckOffRouteWait(e, captured));
            }
            foreach (int at in new[] { 10999, 11000, 11001 })
            {
                int captured = at;
                string id = at switch { 10999 => "B3.12", 11000 => "B3.13", _ => "B3.14" };
                Add(id, "B3", $"换层重算后同目标 800ms 等待：{at} 毫秒送拍", "保留 800ms 等待；只在到期后执行下一拍。",
                    e => RunFloorWait(e, captured), e => SecondBatchChecks.CheckFloorWait(e, captured));
            }
        }

        static void RunOffRouteWait(ReplayEngine e, int at)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("初始", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.ExpectPath("偏离重规划", V(5000, 1801, 0), V(20000, 0, 0),
                V(5000, 1801, 0), V(20000, 0, 0));
            e.StartFollowTo("测试点", V(20000, 0, 0), a);
            e.Tick();
            e.SetPlayer(5000, 1801, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetTime(13800);
            e.Tick();
            e.SetTime(at);
            e.Tick();
            e.Stop();
        }

        static void RunFloorWait(ReplayEngine e, int at)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(5000, 0, 500);
            e.ExpectPath("初始", V(5000, 0, 500), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0));
            e.ExpectPath("换层重算", V(5000, 0, 500), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0));
            e.StartFollowTo("测试点", V(10000, 0, 0), a);
            e.SetTime(10200);
            e.Tick();
            e.SetTime(at);
            e.Tick();
            e.Stop();
        }
    }
}
