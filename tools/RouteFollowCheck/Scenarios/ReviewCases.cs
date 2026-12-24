namespace WkAccess.RouteFollowCheck;

public static partial class E_Inputs
{
    public static void RegisterReview(List<CaseDefinition> list)
    {
        void Add(string id, string title, string note, Func<FixtureSet> fixture,
            Action<ReplayEngine> run, Action<ReplayEngine> check) => list.Add(new CaseDefinition
        {
            Id = id, Group = id.Split('.')[0], Title = title, Kind = CaseKind.Normal,
            InputNote = note, BuildFixture = fixture, Run = run, Check = check,
        });

        foreach (var v in new (int id, int length, int start, float end, bool replan)[]
        {
            (21, 20000, 1400, 2300, false), (22, 14000, 1000, 1900, false),
            (23, 20000, 1400, 2299.75f, true), (24, 20000, 1400, 2300.25f, false),
            (25, 20000, 5000, 5900, false), (26, 20000, 1400, MathF.BitDecrement(2300), true),
            (27, 20000, 1400, MathF.BitIncrement(2300), false), (28, 20000, 1400, 2300, false)
        })
        {
            Add($"B1.{v.id}", $"偏离宽限 {v.start}→{v.end:R} 厘米，段长 {v.length}",
                v.id == 28 ? "前缀为斜段，后段恰好前进 900 厘米" : "横向 1801 厘米，10200 开始，13800 确认",
                () => ScenarioHelpers.Empty("合成直线与折线"),
                e => RunGrace(e, v.length, v.start, v.end, v.replan, v.id == 28),
                e => ReviewChecks.Grace(e, v.replan));
        }
        string[] bridge = { "桥中掉头", "桥中切同向目标", "解锁后反向重启", "直接反向起步" };
        for (int i = 0; i < bridge.Length; i++)
        {
            int mode = i;
            Add($"E2.{25 + mode}", bridge[i], "桥中偏 101 厘米，核对方向、两次锚点、纠偏与节流",
                NarrowBridgeFixture, e => RunBridge(e, mode), e => ReviewChecks.Bridge(e, mode));
        }
        string[] floors = { "A 换层后 B 再换层", "仅 B 换层", "B 保持同层", "A、B、C 连续换层" };
        for (int i = 0; i < floors.Length; i++)
        {
            int mode = i;
            Add($"E2.{29 + mode}", floors[i], "B 在 11000 建立同层路线，11200 验证自己的换层",
                () => ScenarioHelpers.Empty("合成分层路线"), e => RunFloors(e, mode), e => ReviewChecks.Floors(e, mode));
        }
        Add("E2.33", "切 B 后返回真实末点", "旧末点 100 米，B 目标和真实路径末点 102.5 米，玩家 105 米",
            BuiltInRouteFixture, RunRealEnd, ReviewChecks.RealEnd);
        Add("E2.34", "弯桥中途掉头", "靠近同一个拐角，之前报右转，换向后报左转",
            () => new FixtureSet
            {
                PathsJson = FixtureJson.Routes(), Description = "直角桥",
                NarrowJson = FixtureJson.Narrow(new NarrowSpec(MapBys, "", false, X(0), X(5000), V(5000, 5000, 0)))
            }, RunBend, ReviewChecks.Bend);
        Add("E2.35", "同目标走到桥尾", "超过目标投影但未到目标，方向不翻转，交回普通引导",
            NarrowBridgeFixture, RunTail, ReviewChecks.Tail);

        string[] relay = { "保留原段", "走近原接力点", "失败后主动重询", "成功转终点",
            "末段失败时切 B", "末段成功时切 B", "末段返回时停 A 重启 B" };
        for (int i = 0; i < relay.Length; i++)
        {
            int mode = i;
            Add($"D3.{12 + mode}", "剧情恢复接力：" + relay[i], "两段被吸附到脚边，末段返回前后核对归属与路径",
                ReviewRelay, e => RunRelayReview(e, mode), e => ReviewChecks.Relay(e, mode));
        }
    }

    static FVector X(float x) => V(x, 0, 0);
    static void At(ReplayEngine e, int time)
    {
        e.SetTime(time);
        e.Tick();
    }

    static void RunGrace(ReplayEngine e, int length, int start, float end, bool replan, bool prefix)
    {
        e.SetMap(MapBys);
        var goal = X(length);
        if (prefix)
        {
            e.SetPlayer(-1550, -1000, 0);
            e.ExpectPath("斜段起步", e.PlayerPosition, goal, e.PlayerPosition, X(0), goal);
        }
        else
        {
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("直线起步", X(0), goal, X(0), goal);
        }
        e.StartFollowTo("测试", goal, e.NewOwner("A"));
        e.Tick();
        e.SetPlayer(start, 1801, 0);
        At(e, 10200);
        e.SetPlayer(end, 1801, 0);
        if (replan) e.ExpectPath("偏离重规划", e.PlayerPosition, goal, e.PlayerPosition, goal);
        At(e, 13800);
        e.Stop();
    }

    static void Direct(ReplayEngine e, string name, FVector goal)
    {
        e.ExpectPath(name, e.PlayerPosition, goal, e.PlayerPosition, goal);
        e.StartFollowTo(name, goal, e.NewOwner(name, name));
    }

    static void RunBridge(ReplayEngine e, int mode)
    {
        e.SetMap(MapBys);
        e.SetPlayer(0, 0, 0);
        if (mode != 3)
        {
            var a = e.NewOwner("A", "A");
            e.ExpectPath("A", X(0), X(10000), X(0), X(10000));
            e.StartFollowTo("A", X(10000), a);
            e.Tick();
            e.SetPlayer(5000, 101, 0);
            At(e, 10200);
            if (mode == 2) e.StopIfOwner(a);
        }
        else e.SetPlayer(5000, 101, 0);
        e.SetTime(10400);
        Direct(e, "B", X(mode == 1 ? 9500 : 0));
        e.Tick();
        e.ProbeNarrowAnchor("切换");
        e.SetPlayer(mode == 1 ? 5500 : 4500, 101, 0);
        At(e, 12400);
        e.ProbeNarrowAnchor("再走五米");
        At(e, 12600);
        e.Stop();
    }

    static void RunFloors(ReplayEngine e, int mode)
    {
        e.SetMap(MapBys);
        e.SetPlayer(0, 0, 0);
        if (mode != 1)
        {
            for (int i = 0; i < 2; i++)
                e.ExpectPath("A", X(0), X(20000), V(0, 0, 1000), V(20000, 0, 1000));
            e.StartFollowTo("A", X(20000), e.NewOwner("A"));
            At(e, 10200);
        }
        e.SetTime(11000);
        Direct(e, "B", X(30000));
        e.Tick();
        if (mode != 2)
        {
            e.SetPlayer(0, 0, 600);
            e.ExpectPath("B 换层", e.PlayerPosition, X(30000), e.PlayerPosition, X(30000));
        }
        At(e, 11200);
        if (mode == 3)
        {
            e.SetTime(11400);
            Direct(e, "C", X(40000));
            e.Tick();
            e.SetPlayer(0, 0, 1200);
            e.ExpectPath("C 换层", e.PlayerPosition, X(40000), e.PlayerPosition, X(40000));
            At(e, 11600);
        }
        At(e, 13000);
        At(e, 13200);
        e.Stop();
    }

    static void RunRealEnd(ReplayEngine e)
    {
        e.SetMap(MapBys);
        e.SetPlayer(0, 0, 0);
        e.StartFollowTo("A", X(10000), e.NewOwner("A"));
        e.Tick();
        e.SetPlayer(10500, 0, 0);
        e.SetTime(10200);
        Direct(e, "B", X(10250));
        e.Tick();
        e.Stop();
    }

    static void RunBend(ReplayEngine e)
    {
        e.SetMap(MapBys);
        e.SetPlayer(4000, 0, 0);
        Direct(e, "A", V(5000, 5000, 0));
        e.Tick();
        e.SetPlayer(4500, 0, 0);
        At(e, 10200);
        e.SetPlayer(5000, 500, 0);
        e.SetTime(10400);
        Direct(e, "B", X(0));
        e.Tick();
        At(e, 10600);
        e.Stop();
    }

    static void RunTail(ReplayEngine e)
    {
        e.SetMap(MapBys);
        e.SetPlayer(0, 0, 0);
        Direct(e, "A", V(9500, 600, 0));
        e.Tick();
        e.SetPlayer(9950, 0, 0);
        At(e, 10200);
        e.ProbeNarrowAnchor("桥尾");
        e.Stop();
    }

    static FixtureSet ReviewRelay() => new()
    {
        PathsJson = FixtureJson.Routes(new RouteSpec(MapBys, X(0), X(10000))
            { Note = "双接力", Relays = { X(3000), X(4500) } }),
        NarrowJson = FixtureJson.Narrow(), Description = "双接力点"
    };

    static void RunRelayReview(ReplayEngine e, int mode)
    {
        e.SetMap(MapBys);
        e.SetPlayer(0, 0, 0);
        e.ExpectPath("接力起步", X(0), X(3000), X(0), X(3000));
        e.StartFollowTo("A", X(10000), e.NewOwner("A", "A"));
        e.Tick();
        e.SetCg(true);
        At(e, 10200);
        At(e, 10400);
        At(e, 10600);
        e.SetCg(false);
        e.SetTime(10800);
        e.ExpectPath("近落点一", X(0), X(3000), X(0), X(1000));
        e.ExpectPath("近落点二", X(0), X(4500), X(0), X(1200));
        if (mode is 3 or 5 or 6) e.ExpectPath("末段成功", X(0), X(10000), X(0), X(10000));
        else e.ExpectNullPath("末段失败", X(0), X(10000));
        if (mode >= 4)
        {
            // 两次近落点返回后，在第三次查询返回前交接。
            e.BeforePathReturn = () => e.BeforePathReturn = () => e.BeforePathReturn = () =>
            {
                if (mode == 6) e.Stop();
                Direct(e, "B", X(30000));
            };
        }
        e.Tick();
        At(e, 11000);
        if (mode == 1)
        {
            e.SetPlayer(2000, 0, 0);
            e.ExpectPath("接力第二段", X(2000), X(4500), X(2000), X(4500));
            At(e, 11200);
        }
        if (mode == 2)
        {
            e.RequestRepath();
            e.ExpectPath("重新问第一段", X(0), X(3000), X(0), X(3000));
            At(e, 11200);
        }
        e.Stop();
    }
}
