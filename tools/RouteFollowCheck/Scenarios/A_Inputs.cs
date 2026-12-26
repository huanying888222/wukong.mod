using WkAccess.BM.Navigation;

namespace WkAccess.RouteFollowCheck
{
    public static partial class A_Inputs
    {
        static FVector V(float x, float y, float z) => new(x, y, z);

        public static FixtureSet EmptyFixture(string description) => new()
        {
            PathsJson = FixtureJson.Routes(),
            NarrowJson = FixtureJson.Narrow(),
            Description = description,
        };

        public static void Register(List<CaseDefinition> list)
        {
            list.Add(new CaseDefinition
            {
                Id = "A1.1",
                Group = "A1",
                Title = "第二节直路：起步、半程、到达与注销",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "空路线、空中线；BYS 地图；虚拟时钟从 10000 开始；主动提供三点 NavMesh 合成路径。",
                BuildFixture = () => EmptyFixture("空路线数组、空窄桥数组"),
                Run = A11_Run,
                Check = A_Checks.A11_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A1.2",
                Group = "A1",
                Title = "起步没有角色：不注册任务、不寻路",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "空路线、空中线；BYS；WkUtils 返回 null。",
                BuildFixture = () => EmptyFixture("空路线、空窄桥"),
                Run = A12_Run,
                Check = A_Checks.A12_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A1.3",
                Group = "A1",
                Title = "起步角色已销毁：与没有角色同样处理",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "空路线、空中线；BYS；角色对象存在但 IsDestroyed=true。",
                BuildFixture = () => EmptyFixture("空路线、空窄桥"),
                Run = A13_Run,
                Check = A_Checks.A13_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A1.4",
                Group = "A1",
                Title = "主路返回空、备用也失败：记录备用一次性",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "空路线；目标 20 米、备用 15 米；两次寻路均返回 null。",
                BuildFixture = () => EmptyFixture("空路线、空窄桥"),
                Run = A14_Run,
                Check = A_Checks.A14_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A1.5",
                Group = "A1",
                Title = "主路抛异常、备用也失败：异常必须记到外层",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "空路线；主路脚本抛 InvalidOperationException，备用返回 null。",
                BuildFixture = () => EmptyFixture("空路线、空窄桥"),
                Run = A15_Run,
                Check = A_Checks.A15_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A1.6",
                Group = "A1",
                Title = "空列表和单点路径都按失败处理",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "主路返回空列表，备用只返回一个点。",
                BuildFixture = () => EmptyFixture("空路线、空窄桥"),
                Run = A16_Run,
                Check = A_Checks.A16_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A1.7",
                Group = "A1",
                Title = "跟随中角色为空：本拍不拿默认坐标导航",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "起点 50 米、目标 (100,0,0)、三点路径；第一拍后角色返回 null，再推一拍。",
                BuildFixture = () => EmptyFixture("空路线、空窄桥"),
                Run = A17_Run,
                Check = A_Checks.A17_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A1.8",
                Group = "A1",
                Title = "起步失败后清理本次发起人",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "空路线；没有角色；StartFollowTo(owner=A) 后无任务且未开始跟随。",
                BuildFixture = () => EmptyFixture("空路线、空窄桥"),
                Run = A18_Run,
                Check = A_Checks.A18_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A1.9",
                Group = "A1",
                Title = "跟随中角色已销毁：本拍不推进位置判断",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "起点 50 米、目标 (100,0,0)、三点路径；第一拍后角色对象 IsDestroyed=true，再推一拍。",
                BuildFixture = () => EmptyFixture("空路线、空窄桥"),
                Run = A19_Run,
                Check = A_Checks.A19_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A1.10",
                Group = "A1",
                Title = "有效角色真实位于原点仍正常处理",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "角色在 (0,0,0)，目标 10 米；再走到目标 2.5 米内。检查原点坐标不是“无效位置”。",
                BuildFixture = () => EmptyFixture("空路线、空窄桥"),
                Run = A110_Run,
                Check = A_Checks.A110_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A1.11",
                Group = "A1",
                Title = "角色连续消失两拍后恢复",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "起点 50 米、目标 1 米；连续两拍空角色，再恢复在原处继续跟随。",
                BuildFixture = () => EmptyFixture("空路线、空窄桥"),
                Run = A111_Run,
                Check = A_Checks.A111_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A1.12",
                Group = "A1",
                Title = "角色消失期间主动停止",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "角色为空的一拍之后调用 Stop；检查停止、任务注销和后续不再运行。",
                BuildFixture = () => EmptyFixture("空路线、空窄桥"),
                Run = A112_Run,
                Check = A_Checks.A112_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A1.13",
                Group = "A1",
                Title = "角色消失期间手动重询保留到恢复",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "空角色期间 RequestRepath；检查旗子不被消费，恢复后才按真实位置重询。",
                BuildFixture = () => EmptyFixture("空路线、空窄桥"),
                Run = A113_Run,
                Check = A_Checks.A113_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A1.14",
                Group = "A1",
                Title = "剧情结束当拍角色仍未出现",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "进入 CG 后退出 CG，但角色暂时为空；保留剧情前距离，角色恢复后才决定是否静默重询。",
                BuildFixture = () => EmptyFixture("空路线、空窄桥"),
                Run = A114_Run,
                Check = A_Checks.A114_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A1.15",
                Group = "A1",
                Title = "角色恢复后真正到达只触发一次",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "两拍空角色后恢复，再走到目标 1 米内；只允许最后到达一次。",
                BuildFixture = () => EmptyFixture("空路线、空窄桥"),
                Run = A115_Run,
                Check = A_Checks.A115_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A1.16",
                Group = "A1",
                Title = "起步失败清理后可以正常启动 B",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "A 无角色起步失败并清理发起人；恢复角色后重新启动 B 并正常登记任务。",
                BuildFixture = () => EmptyFixture("空路线、空窄桥"),
                Run = A116_Run,
                Check = A_Checks.A116_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A1.17",
                Group = "A1",
                Title = "起步播报抛异常时清理本次发起人",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "寻路成功后模拟读屏边界抛异常；检查只清本次起步，不注册任务。",
                BuildFixture = () => EmptyFixture("空路线、空窄桥"),
                Run = A117_Run,
                Check = A_Checks.A117_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A2.1",
                Group = "A2",
                Title = "正式库褐铁战车到春秋寨正向内置折线",
                Kind = CaseKind.Normal,
                UsesOfficialData = true,
                InputNote = "正式路线逐字节副本；按名称定位褐铁战车 → 灰烬林-春秋寨，起点、途中点、终点。",
                BuildFixture = () => ScenarioHelpers.Official("当前正式路线与窄桥文件逐字节副本"),
                Run = A21_Run,
                Check = A_Checks.A21_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A2.2",
                Group = "A2",
                Title = "正式库褐铁战车路线反向点序",
                Kind = CaseKind.Normal,
                UsesOfficialData = true,
                InputNote = "同一条正式路线反向发起：从春秋寨到褐铁战车。",
                BuildFixture = () => ScenarioHelpers.Official("当前正式路线与窄桥文件逐字节副本"),
                Run = A22_Run,
                Check = A_Checks.A22_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A2.3",
                Group = "A2",
                Title = "正式库单向路线正向",
                Kind = CaseKind.Normal,
                UsesOfficialData = true,
                InputNote = "正式库最短单向路线：兰喜村-朱家大院 → 盘丝洞落点，按名称定位。",
                BuildFixture = () => ScenarioHelpers.Official("当前正式路线与窄桥文件逐字节副本"),
                Run = A23_Run,
                Check = A_Checks.A23_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A2.4",
                Group = "A2",
                Title = "正式库单向路线反向不反用原线",
                Kind = CaseKind.Normal,
                UsesOfficialData = true,
                InputNote = "从单向路线终点返回起点；允许其他合法回程或 NavMesh，不得反用本条单向线。",
                BuildFixture = () => ScenarioHelpers.Official("当前正式路线与窄桥文件逐字节副本"),
                Run = A24_Run,
                Check = A_Checks.A24_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A2.5",
                Group = "A2",
                Title = "红孩儿到夜叉王不进入内置折线",
                Kind = CaseKind.Normal,
                UsesOfficialData = true,
                InputNote = "正式库同坐标路线仍被读取器跳过；不提供 NavMesh 路径。",
                BuildFixture = () => ScenarioHelpers.Official("当前正式路线与窄桥文件逐字节副本"),
                Run = A25_Run,
                Check = A_Checks.A25_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A3.1",
                Group = "A3",
                Title = "短线端点门限：离线 1000 厘米仍命中",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "2000 厘米路线，门限 min(5000,max(1000,0.45×2000))=1000；玩家离线 1000。",
                BuildFixture = () => ShortGateFixture(),
                Run = A31_Run,
                Check = A_Checks.A31_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A3.2",
                Group = "A3",
                Title = "短线端点门限：离线 1001 厘米不命中",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "同条 2000 厘米路线，玩家离线 1001；提供 NavMesh 回退路径。",
                BuildFixture = () => ShortGateFixture(),
                Run = A32_Run,
                Check = A_Checks.A32_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A3.3",
                Group = "A3",
                Title = "端点高度差：500 厘米整仍命中",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "玩家 Z 与路线端点差恰好 500 厘米。",
                BuildFixture = () => ShortGateFixture(),
                Run = A33_Run,
                Check = A_Checks.A33_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A3.4",
                Group = "A3",
                Title = "端点高度差：501 厘米不命中",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "玩家 Z 与路线端点差 501 厘米；提供 NavMesh 回退路径。",
                BuildFixture = () => ShortGateFixture(),
                Run = A34_Run,
                Check = A_Checks.A34_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A3.5",
                Group = "A3",
                Title = "相邻竞争路线按端点贴合度选路",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "两条同起点终点的合成路线，短线程更长但端点不贴玩家；应选贴合的正路。",
                BuildFixture = () => CompetitionFixture(),
                Run = A35_Run,
                Check = A_Checks.A35_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A3.6",
                Group = "A3",
                Title = "同 XY 不同 Z：只选当前层路线",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "两条同 XY、Z 差 10 米的路线；玩家在下层。",
                BuildFixture = () => SameXyDifferentZFixture(),
                Run = A36_Run,
                Check = A_Checks.A36_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A3.7",
                Group = "A3",
                Title = "相同坐标不同地图：只认当前地图",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "PSD 路线在前、BYS 路线在后，两端坐标和长度相同；当前地图 BYS。",
                BuildFixture = () => SameCoordDifferentMapFixture(),
                Run = A37_Run,
                Check = A_Checks.A37_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A3.8",
                Group = "A3",
                Title = "连续换目标不新开任务",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "同进程 A→B→C 三次目标，每次切换后由下一拍重新寻路。",
                BuildFixture = () => EmptyFixture("空路线、空窄桥"),
                Run = A38_Run,
                Check = A_Checks.A38_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A3.9",
                Group = "A3",
                Title = "路线网规划器：第五章跨两段换乘",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "HYS 地图两条合成路线在相邻站点换乘；玩家站在第一条线中途。",
                BuildFixture = () => PlannerFixture("/Game/00Main/Maps/HYS01/HYS_PersistentLevel"),
                Run = A39_Run,
                Check = A_Checks.A39_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A3.10",
                Group = "A3",
                Title = "路线网规划器：第六章不接管",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "相同几何改用 BYS 第六章地图；不得出现换乘规划，应走 NavMesh。",
                BuildFixture = () => PlannerFixture("/Game/00Main/Maps/BYS/BYS_persistentlevel"),
                Run = A310_Run,
                Check = A_Checks.A310_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A4.1",
                Group = "A4",
                Title = "主路失败、备用成功且只消费一次",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "目标 20 米、备用 15 米；主路空、备用成功；随后主动重询时备用不得再用。",
                BuildFixture = () => EmptyFixture("空路线、空窄桥"),
                Run = A41_Run,
                Check = A_Checks.A41_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A4.2",
                Group = "A4",
                Title = "临时落脚点到达后路通",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "目标 40 米，主路失败，逐段接力在 30 米处成功；到 29 米后再问通路成功。",
                BuildFixture = () => EmptyFixture("空路线、空窄桥"),
                Run = A42_Run,
                Check = A_Checks.A42_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A4.3",
                Group = "A4",
                Title = "临时落脚点到达后仍无路",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "与 A4.2 前段相同；到达 30 米落脚点后再问 40 米目标仍失败。",
                BuildFixture = () => EmptyFixture("空路线、空窄桥"),
                Run = A43_Run,
                Check = A_Checks.A43_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A4.4",
                Group = "A4",
                Title = "合成接力点链正向走到真目标",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "接力点 30/60/80 米，目标 100 米；每段 15 米到达半径，逐段换路。",
                BuildFixture = () => RelayFixture(false),
                Run = A44_Run,
                Check = A_Checks.A44_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A4.5",
                Group = "A4",
                Title = "合成接力点链反向点序",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "同一条接力链从 100 米走回 0 米，接力点顺序应反转。",
                BuildFixture = () => RelayFixture(false),
                Run = A45_Run,
                Check = A_Checks.A45_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A4.6",
                Group = "A4",
                Title = "单向接力链反向不得反用",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "同一接力链标 oneway；从终点反向发起，提供合法 NavMesh 回程。",
                BuildFixture = () => RelayFixture(true),
                Run = A46_Run,
                Check = A_Checks.A46_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A4.7",
                Group = "A4",
                Title = "接力链跳过脚下近点",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "玩家在 16 米处，首个接力点 30 米在 15 米内，应从下一个接力点开始。",
                BuildFixture = () => RelayFixture(false),
                Run = A47_Run,
                Check = A_Checks.A47_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "A4.8",
                Group = "A4",
                Title = "正式库折线条数、单向数量及无接力链",
                Kind = CaseKind.Normal,
                UsesOfficialData = true,
                InputNote = "只读取正式库核对：当前正式数据不能用来声称走过接力链。",
                BuildFixture = () => ScenarioHelpers.Official("当前正式路线与窄桥文件逐字节副本"),
                Run = A48_Run,
                Check = A_Checks.A48_Check,
            });
        }

        static void A11_Run(ReplayEngine e)
        {
            var ownerA = e.NewOwner("A", "A");
            e.SetMap("/Game/00Main/Maps/BYS/BYS_persistentlevel");
            e.SetPlayer(0, 0, 0);
            e.SetYaw(0);
            e.SetPawnMissing(false, false);
            e.SetTime(10000);
            e.ExpectPath("直路", new FVector(0, 0, 0), new FVector(10000, 0, 0),
                new FVector(0, 0, 0), new FVector(5000, 0, 0), new FVector(10000, 0, 0));
            e.StartFollowTo("测试点", new FVector(10000, 0, 0), ownerA);
            e.Tick();
            e.SetTime(10199);
            e.Tick();
            e.SetPlayer(5000, 0, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(9701, 0, 0);
            e.SetTime(10400);
            e.Tick();
            e.SetTime(10600);
            e.Tick();
            e.SetTime(10800);
            e.Tick();
        }

        static void A12_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap("/Game/00Main/Maps/BYS/BYS_persistentlevel");
            e.SetPlayer(0, 0, 0);
            e.SetPawnMissing(true, false);
            e.StartFollowTo("测试点", new FVector(2000, 0, 0), a);
        }

        static void A13_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap("/Game/00Main/Maps/BYS/BYS_persistentlevel");
            e.SetPlayer(0, 0, 0);
            e.SetPawnMissing(false, true);
            e.StartFollowTo("测试点", new FVector(2000, 0, 0), a);
        }

        static void A14_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap("/Game/00Main/Maps/BYS/BYS_persistentlevel");
            e.SetPlayer(0, 0, 0);
            e.ExpectNullPath("主路", new FVector(0, 0, 0), new FVector(2000, 0, 0));
            e.ExpectNullPath("备用", new FVector(0, 0, 0), new FVector(1500, 0, 0));
            e.StartFollowTo("测试点", new FVector(2000, 0, 0), a, new FVector(1500, 0, 0));
        }

        static void A15_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap("/Game/00Main/Maps/BYS/BYS_persistentlevel");
            e.SetPlayer(0, 0, 0);
            e.ExpectThrowPath("主路异常", new FVector(0, 0, 0), new FVector(2000, 0, 0), "注入主路异常");
            e.ExpectNullPath("备用", new FVector(0, 0, 0), new FVector(1500, 0, 0));
            e.StartFollowTo("测试点", new FVector(2000, 0, 0), a, new FVector(1500, 0, 0));
        }

        static void A16_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap("/Game/00Main/Maps/BYS/BYS_persistentlevel");
            e.SetPlayer(0, 0, 0);
            e.ExpectEmptyPath("主路空列表", new FVector(0, 0, 0), new FVector(2000, 0, 0));
            e.ExpectSinglePointPath("备用单点", new FVector(0, 0, 0), new FVector(1500, 0, 0),
                new FVector(1500, 0, 0));
            e.StartFollowTo("测试点", new FVector(2000, 0, 0), a, new FVector(1500, 0, 0));
        }

        static void A17_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap("/Game/00Main/Maps/BYS/BYS_persistentlevel");
            e.SetPlayer(5000, 0, 0);
            e.ExpectPath("到原点附近", new FVector(5000, 0, 0), new FVector(100, 0, 0),
                new FVector(5000, 0, 0), new FVector(3000, 0, 0), new FVector(100, 0, 0));
            e.StartFollowTo("测试点", new FVector(100, 0, 0), a);
            e.Tick();
            e.SetPawnMissing(true, false);
            e.SetTime(10200);
            e.Tick();
        }

        static void A19_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(5000, 0, 0);
            e.ExpectPath("到原点附近", V(5000, 0, 0), V(100, 0, 0),
                V(5000, 0, 0), V(3000, 0, 0), V(100, 0, 0));
            e.StartFollowTo("测试点", V(100, 0, 0), a);
            e.Tick();
            e.SetPawnMissing(false, true);
            e.SetTime(10200);
            e.Tick();
        }

        static void A110_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("原点起步", V(0, 0, 0), V(1000, 0, 0), V(0, 0, 0), V(1000, 0, 0));
            e.StartFollowTo("测试点", V(1000, 0, 0), a);
            e.Tick();
            e.SetPlayer(750, 0, 0);
            e.SetTime(10200);
            e.Tick();
        }

        static void A111_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(5000, 0, 0);
            e.ExpectPath("恢复后继续", V(5000, 0, 0), V(100, 0, 0),
                V(5000, 0, 0), V(3000, 0, 0), V(100, 0, 0));
            e.StartFollowTo("测试点", V(100, 0, 0), a);
            e.Tick();
            e.SetPawnMissing(true, false);
            e.SetTime(10200);
            e.Tick();
            e.SetTime(10400);
            e.Tick();
            e.SetPawnMissing(false, false);
            e.SetTime(10600);
            e.Tick();
        }

        static void A112_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(5000, 0, 0);
            e.ExpectPath("缺失后停止", V(5000, 0, 0), V(100, 0, 0),
                V(5000, 0, 0), V(3000, 0, 0), V(100, 0, 0));
            e.StartFollowTo("测试点", V(100, 0, 0), a);
            e.Tick();
            e.SetPawnMissing(true, false);
            e.SetTime(10200);
            e.Tick();
            e.SetTime(10300);
            e.Stop();
            e.SetTime(10400);
            e.Tick();
        }

        static void A113_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(5000, 0, 0);
            e.ExpectPath("A 初始", V(5000, 0, 0), V(100, 0, 0),
                V(5000, 0, 0), V(3000, 0, 0), V(100, 0, 0));
            e.ExpectPath("恢复后重询", V(3000, 0, 0), V(100, 0, 0),
                V(3000, 0, 0), V(1000, 0, 0), V(100, 0, 0));
            e.StartFollowTo("测试点", V(100, 0, 0), a);
            e.Tick();
            e.SetPawnMissing(true, false);
            e.SetTime(10200);
            e.Tick();
            e.SetTime(10300);
            e.RequestRepath();
            e.SetTime(10400);
            e.Tick();
            e.SetPawnMissing(false, false);
            e.SetPlayer(3000, 0, 0);
            e.SetTime(10600);
            e.Tick();
        }

        static void A114_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(5000, 0, 0);
            e.ExpectPath("CG 前初始", V(5000, 0, 0), V(10000, 0, 0),
                V(5000, 0, 0), V(10000, 0, 0));
            e.ExpectPath("CG 结束静默重询", V(5000, 0, 0), V(10000, 0, 0),
                V(5000, 0, 0), V(10000, 0, 0));
            e.StartFollowTo("测试点", V(10000, 0, 0), a);
            e.Tick();
            e.SetCg(true);
            e.SetTime(10200);
            e.Tick();
            e.SetCg(false);
            e.SetPawnMissing(true, false);
            e.SetTime(10400);
            e.Tick();
            e.SetPawnMissing(false, false);
            e.SetTime(10600);
            e.Tick();
        }

        static void A115_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(5000, 0, 0);
            e.ExpectPath("恢复后到达", V(5000, 0, 0), V(100, 0, 0),
                V(5000, 0, 0), V(3000, 0, 0), V(100, 0, 0));
            e.StartFollowTo("测试点", V(100, 0, 0), a);
            e.Tick();
            e.SetPawnMissing(true, false);
            e.SetTime(10200);
            e.Tick();
            e.SetTime(10400);
            e.Tick();
            e.SetPawnMissing(false, false);
            e.SetTime(10600);
            e.Tick();
            e.SetPlayer(50, 0, 0);
            e.SetTime(10800);
            e.Tick();
            e.SetTime(11000);
            e.Tick();
        }

        static void A117_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("起步后朗读异常", V(0, 0, 0), V(2000, 0, 0),
                V(0, 0, 0), V(2000, 0, 0));
            e.ThrowOnSpeechText = "前往测试点，全长20米";
            e.StartFollowTo("测试点", V(2000, 0, 0), a);
            e.Observe("异常后");
            e.SetTime(10200);
            e.Tick();
        }

        static void A18_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap("/Game/00Main/Maps/BYS/BYS_persistentlevel");
            e.SetPlayer(0, 0, 0);
            e.SetPawnMissing(true, false);
            e.StartFollowTo("测试点", new FVector(2000, 0, 0), a);
        }

        static void A116_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.SetPawnMissing(true, false);
            e.StartFollowTo("失败目标", V(2000, 0, 0), a);
            e.Observe("A 失败后");
            e.SetPawnMissing(false, false);
            e.ExpectPath("B 正常起步", V(0, 0, 0), V(5000, 0, 0),
                V(0, 0, 0), V(5000, 0, 0));
            e.SetTime(10200);
            e.StartFollowTo("B", V(5000, 0, 0), b);
            e.Tick();
            e.Stop();
        }

        const string Route248 = "褐铁战车 → 灰烬林-春秋寨";
        const string RouteOneWay = "兰喜村-朱家大院 → 盘丝洞落点";

        static RouteInfo FindRoute(string fragment)
            => RouteLibrary.FindByNote(RouteLibrary.Snapshot(), fragment);

        static FVector Lerp(FVector a, FVector b, float t)
            => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);

        static void RunBuiltRoute(ReplayEngine e, RouteInfo route, bool reverse)
        {
            var owner = e.NewOwner("A", "A");
            e.SetMap(route.Map);
            FVector from = reverse ? ScenarioHelpers.V(route.To) : ScenarioHelpers.V(route.From);
            FVector to = reverse ? ScenarioHelpers.V(route.From) : ScenarioHelpers.V(route.To);
            e.SetPlayer(from.X, from.Y, from.Z);
            e.StartFollowTo("测试点", to, owner);
            e.Tick();
            FVector a = reverse ? ScenarioHelpers.V(route.Points[route.Points.Count - 1]) : ScenarioHelpers.V(route.Points[0]);
            FVector b = reverse ? ScenarioHelpers.V(route.Points[0]) : ScenarioHelpers.V(route.Points[route.Points.Count - 1]);
            FVector mid = Lerp(a, b, 0.6f);
            e.SetPlayer(mid.X, mid.Y, mid.Z);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(to.X, to.Y, to.Z);
            e.SetTime(10400);
            e.Tick();
        }

        static void A21_Run(ReplayEngine e) => RunBuiltRoute(e, FindRoute(Route248), false);
        static void A22_Run(ReplayEngine e) => RunBuiltRoute(e, FindRoute(Route248), true);
        static void A23_Run(ReplayEngine e) => RunBuiltRoute(e, FindRoute(RouteOneWay), false);

        static void A24_Run(ReplayEngine e)
        {
            var route = FindRoute(RouteOneWay);
            var owner = e.NewOwner("A", "A");
            var from = ScenarioHelpers.V(route.To);
            var to = ScenarioHelpers.V(route.From);
            e.SetMap(route.Map);
            e.SetPlayer(from.X, from.Y, from.Z);
            e.ExpectPath("合法回程", from, to, from, to);
            e.StartFollowTo("测试点", to, owner);
            e.Tick();
            e.SetTime(10200);
            e.SetPlayer(to.X, to.Y, to.Z);
            e.Tick();
        }

        static void A25_Run(ReplayEngine e)
        {
            var owner = e.NewOwner("A", "A");
            e.SetMap("/Game/00Main/Maps/HYS01/HYS_PersistentLevel");
            e.SetPlayer(-27929, 95112, 39614);
            e.ExpectNullPath("同坐标无路由", new FVector(-27929, 95112, 39614), new FVector(-27929, 95112, 39614));
            e.StartFollowTo("红孩儿", new FVector(-27929, 95112, 39614), owner);
        }

        static FixtureSet RoutesFixture(string description, params RouteSpec[] routes) => new()
        {
            PathsJson = FixtureJson.Routes(routes),
            NarrowJson = FixtureJson.Narrow(),
            Description = description,
        };

        const string MapBys = "/Game/00Main/Maps/BYS/BYS_persistentlevel";
        const string MapHys = "/Game/00Main/Maps/HYS01/HYS_PersistentLevel";
        const string MapPsd = "/Game/00Main/Maps/PSD01/PSD_PersistentLevel";

        static FixtureSet ShortGateFixture() => RoutesFixture(
            "长度 2000 厘米的合成短路线",
            new RouteSpec(MapBys, V(0, 0, 0), V(2000, 0, 0), V(0, 0, 0), V(2000, 0, 0)));

        static FixtureSet CompetitionFixture() => RoutesFixture(
            "两条竞争路线",
            new RouteSpec(MapBys, V(0, 0, 0), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0))
            {
                Note = "正路，端点贴合",
            },
            new RouteSpec(MapBys, V(1000, 0, 0), V(10000, 0, 0), V(1000, 0, 0), V(10000, 0, 0))
            {
                Note = "线程，起点偏 10 米",
            });

        static FixtureSet SameXyDifferentZFixture() => RoutesFixture(
            "同 XY 不同 Z",
            new RouteSpec(MapBys, V(0, 0, 0), V(2000, 0, 0), V(0, 0, 0), V(2000, 0, 0))
            {
                Note = "下层",
            },
            new RouteSpec(MapBys, V(0, 0, 1000), V(2000, 0, 1000), V(0, 0, 1000), V(2000, 0, 1000))
            {
                Note = "上层",
            });

        static FixtureSet SameCoordDifferentMapFixture() => RoutesFixture(
            "同坐标不同地图",
            new RouteSpec(MapPsd, V(0, 0, 0), V(2000, 0, 0), V(0, 0, 0), V(2000, 0, 0))
            {
                Note = "错地图",
            },
            new RouteSpec(MapBys, V(0, 0, 0), V(2000, 0, 0), V(0, 0, 0), V(1000, 0, 0), V(2000, 0, 0))
            {
                Note = "当前地图",
            });

        static FixtureSet PlannerFixture(string map) => RoutesFixture(
            $"规划器合成路线 {map}",
            new RouteSpec(map, V(0, 0, 0), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0))
            {
                Note = "第一段",
            },
            new RouteSpec(map, V(10020, 0, 0), V(20000, 0, 0), V(10020, 0, 0), V(20000, 0, 0))
            {
                Note = "第二段",
            });

        internal static FixtureSet RelayFixture(bool oneWay) => RoutesFixture(
            "合成接力点链",
            new RouteSpec(MapBys, V(0, 0, 0), V(10000, 0, 0))
            {
                Note = "接力链",
                Relays = { V(3000, 0, 0), V(6000, 0, 0), V(8000, 0, 0) },
                OneWay = oneWay,
            });

        static void A31_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(1000, 0, 0);
            e.StartFollowTo("测试点", V(2000, 0, 0), a);
            e.Observe("命中后");
            e.Stop();
        }

        static void A32_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(1001, 0, 0);
            e.ExpectPath("超门限后 NavMesh", V(1001, 0, 0), V(2000, 0, 0), V(1001, 0, 0), V(2000, 0, 0));
            e.StartFollowTo("测试点", V(2000, 0, 0), a);
            e.Stop();
        }

        static void A33_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 500);
            e.StartFollowTo("测试点", V(2000, 0, 0), a);
            e.Stop();
        }

        static void A34_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 501);
            e.ExpectPath("超高差后 NavMesh", V(0, 0, 501), V(2000, 0, 0), V(0, 0, 501), V(2000, 0, 0));
            e.StartFollowTo("测试点", V(2000, 0, 0), a);
            e.Stop();
        }

        static void A35_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.StartFollowTo("测试点", V(10000, 0, 0), a);
            e.Stop();
        }

        static void A36_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.StartFollowTo("下层目标", V(2000, 0, 0), a);
            e.Stop();
        }

        static void A37_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.StartFollowTo("测试点", V(2000, 0, 0), a);
            e.Stop();
        }

        static void A38_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            var c = e.NewOwner("C", "C");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("到 A", V(0, 0, 0), V(10000, 0, 0), V(0, 0, 0), V(5000, 0, 0), V(10000, 0, 0));
            e.ExpectPath("换 B", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(10000, 0, 0), V(20000, 0, 0));
            e.ExpectPath("换 C", V(0, 0, 0), V(30000, 0, 0), V(0, 0, 0), V(15000, 0, 0), V(30000, 0, 0));
            e.StartFollowTo("A", V(10000, 0, 0), a);
            e.Tick();
            e.SetTime(10200);
            e.StartFollowTo("B", V(20000, 0, 0), b);
            e.Tick();
            e.SetTime(10400);
            e.StartFollowTo("C", V(30000, 0, 0), c);
            e.Tick();
            e.Observe("切换C后");
            e.Stop();
        }

        static void A39_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapHys);
            e.SetPlayer(1000, 0, 0);
            e.StartFollowTo("测试点", V(20000, 0, 0), a);
            e.Observe("规划后");
            e.Stop();
        }

        static void A310_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(1000, 0, 0);
            e.ExpectPath("第六章 NavMesh", V(1000, 0, 0), V(20000, 0, 0),
                V(1000, 0, 0), V(10000, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("测试点", V(20000, 0, 0), a);
            e.Stop();
        }

        static void A41_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectNullPath("主路", V(0, 0, 0), V(2000, 0, 0));
            e.ExpectPath("备用", V(0, 0, 0), V(1500, 0, 0), V(0, 0, 0), V(1500, 0, 0));
            e.StartFollowTo("测试点", V(2000, 0, 0), a, V(1500, 0, 0));
            e.RequestRepath();
            e.SetTime(10200);
            e.ExpectNullPath("重询主路", V(0, 0, 0), V(1500, 0, 0));
            e.Tick();
            e.Stop();
        }

        static void SetInterimStart(ReplayEngine e, OwnerToken owner)
        {
            e.ExpectNullPath("主路", V(0, 0, 0), V(4000, 0, 0));
            e.ExpectPath("落脚点 30 米", V(0, 0, 0), V(3000, 0, 0), V(0, 0, 0), V(3000, 0, 0));
            e.ExpectNullPath("细化 35 米", V(0, 0, 0), V(3500, 0, 0));
            e.StartFollowTo("测试点", V(4000, 0, 0), owner);
            e.Tick();
        }

        static void A42_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            SetInterimStart(e, a);
            e.SetPlayer(2900, 0, 0);
            e.SetTime(10200);
            e.ExpectPath("落脚点后路通", V(2900, 0, 0), V(4000, 0, 0),
                V(2900, 0, 0), V(4000, 0, 0));
            e.Tick();
            e.Stop();
        }

        static void A43_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            SetInterimStart(e, a);
            e.SetPlayer(2900, 0, 0);
            e.SetTime(10200);
            e.ExpectNullPath("落脚点后仍无路", V(2900, 0, 0), V(4000, 0, 0));
            e.Tick();
        }

        static void A44_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("接力第1段", V(0, 0, 0), V(3000, 0, 0), V(0, 0, 0), V(3000, 0, 0));
            e.ExpectPath("接力第2段", V(1600, 0, 0), V(6000, 0, 0), V(1600, 0, 0), V(6000, 0, 0));
            e.ExpectPath("接力第3段", V(4600, 0, 0), V(8000, 0, 0), V(4600, 0, 0), V(8000, 0, 0));
            e.ExpectPath("回真目标", V(6600, 0, 0), V(10000, 0, 0), V(6600, 0, 0), V(10000, 0, 0));
            e.StartFollowTo("测试点", V(10000, 0, 0), a);
            e.Tick();
            e.SetPlayer(1600, 0, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(4600, 0, 0);
            e.SetTime(10400);
            e.Tick();
            e.SetPlayer(6600, 0, 0);
            e.SetTime(10600);
            e.Tick();
            e.SetPlayer(9900, 0, 0);
            e.SetTime(10800);
            e.Tick();
        }

        static void A45_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(10000, 0, 0);
            e.ExpectPath("反向第1段", V(10000, 0, 0), V(8000, 0, 0), V(10000, 0, 0), V(8000, 0, 0));
            e.ExpectPath("反向第2段", V(8400, 0, 0), V(6000, 0, 0), V(8400, 0, 0), V(6000, 0, 0));
            e.ExpectPath("反向第3段", V(5400, 0, 0), V(3000, 0, 0), V(5400, 0, 0), V(3000, 0, 0));
            e.ExpectPath("反向回真目标", V(2400, 0, 0), V(0, 0, 0), V(2400, 0, 0), V(0, 0, 0));
            e.StartFollowTo("测试点", V(0, 0, 0), a);
            e.Tick();
            e.SetPlayer(8400, 0, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(5400, 0, 0);
            e.SetTime(10400);
            e.Tick();
            e.SetPlayer(2400, 0, 0);
            e.SetTime(10600);
            e.Tick();
            e.SetPlayer(100, 0, 0);
            e.SetTime(10800);
            e.Tick();
        }

        static void A46_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(10000, 0, 0);
            e.ExpectPath("单向反向合法回程", V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0), V(0, 0, 0));
            e.StartFollowTo("测试点", V(0, 0, 0), a);
            e.Stop();
        }

        static void A47_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(1600, 0, 0);
            e.ExpectPath("跳过 30 米点", V(1600, 0, 0), V(6000, 0, 0), V(1600, 0, 0), V(6000, 0, 0));
            e.StartFollowTo("测试点", V(10000, 0, 0), a);
            e.Stop();
        }

        static void A48_Run(ReplayEngine e)
        {
            e.Observe("核对正式库接力链");
        }
    }
}
