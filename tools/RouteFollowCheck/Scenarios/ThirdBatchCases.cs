namespace WkAccess.RouteFollowCheck
{
    public static partial class D_Inputs
    {
        public static void RegisterThirdBatch(List<CaseDefinition> list)
        {
            void Add(string id, string title, string note, Func<FixtureSet> fixture,
                Action<ReplayEngine> run, Action<ReplayEngine> check)
                => list.Add(new CaseDefinition
                {
                    Id = id,
                    Group = id.StartsWith("D2", StringComparison.Ordinal) ? "D2" : "D3",
                    Title = title,
                    Kind = CaseKind.Normal,
                    UsesOfficialData = false,
                    InputNote = note,
                    BuildFixture = fixture,
                    Run = run,
                    Check = check,
                });

            Add("D2.8", "合成静默折线桥：转折与离开均不叙述", "静默中线带 90 度转折；走到提前量、到点和桥外，锚点仍可用。",
                () => SilentBendFixture(), D28_Run, ThirdBatchChecks.D28_Check);
            Add("D2.9", "静默桥明显偏左、偏右仍按原规则安全纠偏", "静默桥中先右偏 101 厘米、再左偏 101 厘米，最后回中；声呐锚点仍工作。",
                () => SilentStraightFixture(), D29_Run, ThirdBatchChecks.D29_Check);
            Add("D2.10", "静默桥→普通桥→静默桥：进出声与桥外补播", "三座合成桥；普通桥必须保留进出播报，静默桥不叙述，出桥后连续多拍在外。",
                () => ThreeNarrowBridgeFixture(), D210_Run, ThirdBatchChecks.D210_Check);
            Add("D3.8", "静默恢复失败且读方向异常：短句也不播", "剧情恢复自动重询失败，同时模拟读方向抛异常。",
                () => ScenarioHelpers.Empty("空路线、空窄桥"), D38_Run, ThirdBatchChecks.D38_Check);
            Add("D3.9", "静默恢复失败后玩家主动重询：主动反馈保留", "先静默失败，再在下一有效拍由玩家主动重询失败。",
                () => ScenarioHelpers.Empty("空路线、空窄桥"), D39_Run, ThirdBatchChecks.D39_Check);
            Add("D3.10", "玩家主动重询失败且读方向异常：保留短句", "主路返回空、读方向异常，主动失败仍须有原有短句。",
                () => ScenarioHelpers.Empty("空路线、空窄桥"), D310_Run, ThirdBatchChecks.D310_Check);
            Add("D3.11", "剧情恢复的静默重询走到接力链失败出口", "接力链已启用，剧情恢复失败时走完接力分支；核对静默与状态保持。",
                () => A_Inputs.RelayFixture(false), D311_Run, ThirdBatchChecks.D311_Check);
        }

        static FixtureSet SilentBendFixture() => new()
        {
            PathsJson = FixtureJson.Routes(),
            NarrowJson = FixtureJson.Narrow(
                new NarrowSpec(MapBys, "", true, V(0, 0, 0), V(10000, 0, 0), V(10000, 10000, 0))),
            Description = "合成静默折线桥",
        };

        static FixtureSet SilentStraightFixture() => new()
        {
            PathsJson = FixtureJson.Routes(),
            NarrowJson = FixtureJson.Narrow(
                new NarrowSpec(MapBys, "", true, V(0, 0, 0), V(10000, 0, 0))),
            Description = "合成静默直线桥",
        };

        static FixtureSet ThreeNarrowBridgeFixture() => new()
        {
            PathsJson = FixtureJson.Routes(),
            NarrowJson = FixtureJson.Narrow(
                new NarrowSpec(MapBys, "静一", true, V(0, 0, 0), V(10000, 0, 0)),
                new NarrowSpec(MapBys, "普二", false, V(20000, 0, 0), V(30000, 0, 0)),
                new NarrowSpec(MapBys, "静三", true, V(40000, 0, 0), V(50000, 0, 0))),
            Description = "静默、普通、静默三座合成桥",
        };

        static void D28_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("静默折线桥", V(0, 0, 0), V(10000, 20000, 0),
                V(0, 0, 0), V(10000, 0, 0), V(10000, 10000, 0), V(10000, 20000, 0));
            e.StartFollowTo("测试点", V(10000, 20000, 0), a);
            e.Tick();
            e.SetPlayer(9500, 0, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(9900, 0, 0);
            e.SetTime(10400);
            e.Tick();
            e.ProbeNarrowAnchor("静默转折");
            e.SetPlayer(10000, 12000, 0);
            e.SetTime(10600);
            e.Tick();
            e.Stop();
        }

        static void D29_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("静默直线桥", V(0, 0, 0), V(20000, 0, 0),
                V(0, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("测试点", V(20000, 0, 0), a);
            e.Tick();
            e.SetPlayer(5000, 101, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(5000, -101, 0);
            e.SetTime(10400);
            e.Tick();
            e.ProbeNarrowAnchor("静默偏左");
            e.SetPlayer(5000, 0, 0);
            e.SetTime(10600);
            e.Tick();
            e.Stop();
        }

        static void D210_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("三桥路径", V(0, 0, 0), V(60000, 0, 0),
                V(0, 0, 0), V(60000, 0, 0));
            e.StartFollowTo("测试点", V(60000, 0, 0), a);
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
            e.SetPlayer(40000, 0, 0);
            e.SetTime(11200); e.Tick();
            e.SetPlayer(45000, 101, 0);
            e.SetTime(11400); e.Tick();
            e.SetPlayer(52000, 0, 0);
            e.SetTime(11600); e.Tick();
            e.SetTime(11800); e.Tick();
            e.SetPlayer(55000, 0, 0);
            e.SetTime(12000); e.Tick();
            e.SetPlayer(60000, 0, 0);
            e.SetTime(12200); e.Tick();
            e.Stop();
        }

        static void D38_Run(ReplayEngine e)
        {
            StartCg(e);
            EnterCg(e);
            EndCg(e, 10800, 3000);
            e.ExpectNullPath("恢复重询失败但读方向异常", V(3000, 0, 0), V(5000, 0, 0));
            e.FailNextAzimuth = true;
            e.Tick();
        }

        static void D39_Run(ReplayEngine e)
        {
            StartCg(e);
            EnterCg(e);
            EndCg(e, 10800, 3000);
            e.ExpectNullPath("静默恢复失败", V(3000, 0, 0), V(5000, 0, 0));
            e.Tick();
            e.SetTime(11000);
            e.RequestRepath();
            e.ExpectNullPath("玩家主动失败", V(3000, 0, 0), V(5000, 0, 0));
            e.Tick();
        }

        static void D310_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("初始", V(0, 0, 0), V(2000, 0, 0), V(0, 0, 0), V(2000, 0, 0));
            e.StartFollowTo("测试点", V(2000, 0, 0), a);
            e.Tick();
            e.SetTime(10200);
            e.RequestRepath();
            e.ExpectNullPath("主动重询失败且读方向异常", V(0, 0, 0), V(2000, 0, 0));
            e.FailNextAzimuth = true;
            e.Tick();
            e.Stop();
        }

        static void D311_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("初始接力", V(0, 0, 0), V(3000, 0, 0),
                V(0, 0, 0), V(3000, 0, 0));
            e.StartFollowTo("测试点", V(10000, 0, 0), a);
            e.Tick();
            EnterCg(e);
            EndCg(e, 10800, 0);
            var goals = new[]
            {
                3000f, 6000f, 8000f, 2250f, 1500f,
                3000f, 2500f, 2000f, 1500f,
                2500f, 2000f, 1500f,
            };
            foreach (float gx in goals)
                e.ExpectNullPath("剧情恢复接力失败", V(0, 0, 0), V(gx, 0, 0));
            e.Tick();
            e.Observe("接力静默失败后");
            e.Stop();
        }
    }

    public static partial class B_Inputs
    {
        public static void RegisterThirdBatch(List<CaseDefinition> list)
        {
            void Add(string id, string title, string note,
                Action<ReplayEngine> run, Action<ReplayEngine> check)
                => list.Add(new CaseDefinition
                {
                    Id = id,
                    Group = "B1",
                    Title = title,
                    Kind = CaseKind.Normal,
                    UsesOfficialData = false,
                    InputNote = note,
                    BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                    Run = run,
                    Check = check,
                });

            Add("B1.9", "偏离期间前进 899.75 厘米仍重算", "直线 200 米，起点 50 米，终点 58.9975 米，横向 1801 厘米。",
                B19_Run, ThirdBatchChecks.B19_Check);
            Add("B1.10", "偏离期间前进 900.25 厘米得到宽限", "直线 200 米，起点 50 米，终点 59.0025 米，横向 1801 厘米。",
                B110_Run, ThirdBatchChecks.B110_Check);
            Add("B1.11", "斜向 3:4:5 直线前进恰好 900 厘米", "路径 0→(6000,8000)，按独立 3:4:5 几何构造横向 1801 厘米的两点。",
                B111_Run, ThirdBatchChecks.B111_Check);
            Add("B1.12", "反向直线前进恰好 900 厘米", "路径 200 米→0 米，反向从 150 米走到 141 米，横向 1801 厘米。",
                B112_Run, ThirdBatchChecks.B112_Check);
            Add("B1.13", "纵向直线前进恰好 900 厘米", "路径 0→200 米，沿 Y 从 50 米走到 59 米，X 偏 1801 厘米。",
                B113_Run, ThirdBatchChecks.B113_Check);
            Add("B1.14", "长线段前进恰好 900 厘米", "路径 0→500 米，从 100 米走到 109 米，横向 1801 厘米。",
                B114_Run, ThirdBatchChecks.B114_Check);
            Add("B1.15", "短线段前进恰好 900 厘米", "路径 0→40 米，从 10 米走到 19 米，横向 1801 厘米。",
                B115_Run, ThirdBatchChecks.B115_Check);
            Add("B1.16", "较大地图坐标前进恰好 900 厘米", "路径 X+Y=10 万附近，从 105000 走到 105900，横向 1801 厘米。",
                B116_Run, ThirdBatchChecks.B116_Check);
            Add("B1.17", "跨折点前进恰好 900 厘米", "路径 0→(5000,0)→(5000,8000)，在折点两侧各取 900 厘米。",
                B117_Run, ThirdBatchChecks.B117_Check);
            Add("B1.18", "偏离期间后退 900 厘米仍重算", "从路径 50 米后退到 41 米，横向 1801 厘米。",
                B118_Run, ThirdBatchChecks.B118_Check);
            Add("B1.19", "偏离确认窗口 3501 毫秒开始重算", "首次偏离后不推进中间拍，直接到 3501 毫秒。",
                B119_Run, ThirdBatchChecks.B119_Check);
            Add("B1.20", "宽限后重新计时，17500 毫秒后再确认", "13800 毫秒得到宽限，14000 重新开始计时，17500 确认重算。",
                B120_Run, ThirdBatchChecks.B120_Check);
        }

        static void StartPathCase(ReplayEngine e, FVector target, params FVector[] points)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(points[0].X, points[0].Y, points[0].Z);
            e.ExpectPath("初始", points[0], target, new List<FVector>(points));
            e.StartFollowTo("测试点", target, a);
            e.Tick();
        }

        static void B19_Run(ReplayEngine e)
        {
            StartPathCase(e, V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.SetPlayer(5000, 1801, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(5899.75f, 1801, 0);
            e.SetTime(13800);
            e.ExpectPath("899.75 重算", V(5899.75f, 1801, 0), V(20000, 0, 0),
                V(5899.75f, 1801, 0), V(20000, 0, 0));
            e.Tick();
            e.Stop();
        }

        static void B110_Run(ReplayEngine e)
        {
            StartPathCase(e, V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.SetPlayer(5000, 1801, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(5900.25f, 1801, 0);
            e.SetTime(13800);
            e.Tick();
            e.Stop();
        }

        static void B111_Run(ReplayEngine e)
        {
            StartPathCase(e, V(30000, 0, 0), V(0, 0, 0), V(6000, 8000, 0));
            e.SetPlayer(1559.2f, 5080.6f, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(2099.2f, 5800.6f, 0);
            e.SetTime(13800);
            e.Tick();
            e.Stop();
        }

        static void B112_Run(ReplayEngine e)
        {
            StartPathCase(e, V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0));
            e.SetPlayer(15000, 1801, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(14100, 1801, 0);
            e.SetTime(13800);
            e.Tick();
            e.Stop();
        }

        static void B113_Run(ReplayEngine e)
        {
            StartPathCase(e, V(0, 25000, 0), V(0, 0, 0), V(0, 20000, 0));
            e.SetPlayer(1801, 5000, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(1801, 5900, 0);
            e.SetTime(13800);
            e.Tick();
            e.Stop();
        }

        static void B114_Run(ReplayEngine e)
        {
            StartPathCase(e, V(60000, 0, 0), V(0, 0, 0), V(50000, 0, 0));
            e.SetPlayer(10000, 1801, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(10900, 1801, 0);
            e.SetTime(13800);
            e.Tick();
            e.Stop();
        }

        static void B115_Run(ReplayEngine e)
        {
            StartPathCase(e, V(20000, 0, 0), V(0, 0, 0), V(4000, 0, 0));
            e.SetPlayer(1000, 1801, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(1900, 1801, 0);
            e.SetTime(13800);
            e.Tick();
            e.Stop();
        }

        static void B116_Run(ReplayEngine e)
        {
            StartPathCase(e, V(130000, 100000, 0), V(100000, 100000, 0), V(120000, 100000, 0));
            e.SetPlayer(105000, 101801, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(105900, 101801, 0);
            e.SetTime(13800);
            e.Tick();
            e.Stop();
        }

        static void B117_Run(ReplayEngine e)
        {
            StartPathCase(e, V(20000, 0, 0), V(0, 0, 0), V(5000, 0, 0), V(5000, 8000, 0));
            e.SetPlayer(4500, -1801, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(6801, 400, 0);
            e.SetTime(13800);
            e.Tick();
            e.Stop();
        }

        static void B118_Run(ReplayEngine e)
        {
            StartPathCase(e, V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.SetPlayer(5000, 1801, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(4100, 1801, 0);
            e.SetTime(13800);
            e.ExpectPath("后退 900 重算", V(4100, 1801, 0), V(20000, 0, 0),
                V(4100, 1801, 0), V(20000, 0, 0));
            e.Tick();
            e.Stop();
        }

        static void B119_Run(ReplayEngine e)
        {
            StartPathCase(e, V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.SetPlayer(5000, 1801, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetTime(13701);
            e.ExpectPath("3501 重算", V(5000, 1801, 0), V(20000, 0, 0),
                V(5000, 1801, 0), V(20000, 0, 0));
            e.Tick();
            e.Stop();
        }

        static void B120_Run(ReplayEngine e)
        {
            StartPathCase(e, V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.SetPlayer(5000, 1801, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(5900, 1801, 0);
            e.SetTime(13800);
            e.Tick();
            e.SetTime(14000);
            e.Tick();
            e.SetTime(17500);
            e.ExpectPath("宽限后重新计时", V(5900, 1801, 0), V(20000, 0, 0),
                V(5900, 1801, 0), V(20000, 0, 0));
            e.Tick();
            e.Stop();
        }
    }
}
