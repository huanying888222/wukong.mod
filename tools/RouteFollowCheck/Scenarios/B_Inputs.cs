namespace WkAccess.RouteFollowCheck
{
    public static partial class B_Inputs
    {
        const string MapBys = "/Game/00Main/Maps/BYS/BYS_persistentlevel";
        static FVector V(float x, float y, float z) => new(x, y, z);

        public static void Register(List<CaseDefinition> list)
        {
            list.Add(new CaseDefinition
            {
                Id = "B1.1",
                Group = "B1",
                Title = "偏离 1799/1800 厘米都不开始计时",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "沿 200 米直线的横向偏量依次 17.99/18.00 米；远未到终点。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B11_Run,
                Check = B_Checks.B11_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B1.2",
                Group = "B1",
                Title = "偏离 1801 厘米：3400 不重算，3600 重算",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "正常 200ms 拍推进，从首次偏离时刻起测 3400/3600 毫秒。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B12_Run,
                Check = B_Checks.B12_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B1.3",
                Group = "B1",
                Title = "延迟帧到 3499 毫秒仍不重算",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "偏离后不推进中间拍，直接到首次偏离后 3499 毫秒的延迟帧。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B13_Run,
                Check = B_Checks.B13_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B1.4",
                Group = "B1",
                Title = "延迟帧到 3500 毫秒开始重算",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "独立起跑，偏离后直接到 3500 毫秒的延迟帧。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B14_Run,
                Check = B_Checks.B14_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B1.5",
                Group = "B1",
                Title = "偏离期间前进 899 厘米仍算偏离",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "首次偏离在路径 50 米，确认时前进到 58.99 米，横向 18.01 米。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B15_Run,
                Check = B_Checks.B15_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B1.6",
                Group = "B1",
                Title = "偏离期间恰好前进 900 厘米得到宽限",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "首次偏离在路径 50 米，确认时前进到 59.00 米，横向 18.01 米。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B16_Run,
                Check = B_Checks.B16_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B1.8",
                Group = "B1",
                Title = "偏离期间前进 901 厘米按赶路清零",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "首次偏离在路径 50 米，确认时前进到 59.01 米，横向 18.01 米。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B18_Run,
                Check = B_Checks.B18_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B1.7",
                Group = "B1",
                Title = "确认前回到路线清零",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "偏离后在 3400 毫秒时回到线上，下一拍不应重算。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B17_Run,
                Check = B_Checks.B17_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B2.1",
                Group = "B2",
                Title = "偏离后接回原内置折线",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "合成内置直线 0→200 米；偏到 20 米外，脚本给接回腿。",
                BuildFixture = () => BuiltInStraightFixture(),
                Run = B21_Run,
                Check = B_Checks.B21_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B2.2",
                Group = "B2",
                Title = "偏离后普通 NavMesh 重规划",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "同层偏离后无内置路线，脚本给 NavMesh 重规划。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B22_Run,
                Check = B_Checks.B22_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B2.3",
                Group = "B2",
                Title = "确认偏离后重规划失败停止",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "偏离确认后主路返回空，应停止跟随。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B23_Run,
                Check = B_Checks.B23_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B2.4",
                Group = "B2",
                Title = "连续三次确认偏离：前两次重算，第三次停止",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "每次重算后移到新路外 18 米以上，等待 3.5 秒再确认。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B24_Run,
                Check = B_Checks.B24_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B2.5",
                Group = "B2",
                Title = "偏离重算后中间正常一拍清零",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "一次偏离重算后回到重算路线，拍一次正常拍，计数应清零。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B25_Run,
                Check = B_Checks.B25_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B3.1",
                Group = "B3",
                Title = "同层投影优先：同 XY 上下两段只认本层",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "路径含下层 0 米和上层 10 米两段，玩家在下层 5 米处。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B31_Run,
                Check = B_Checks.B31_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B3.2",
                Group = "B3",
                Title = "没有同层路段且高差 500 厘米触发换层重算",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "路线全在 z=0，玩家 z=500；首拍 _lastTickZ 为 NaN，不靠单拍跳变。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B32_Run,
                Check = B_Checks.B32_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B3.3",
                Group = "B3",
                Title = "没有同层路段但高差 499 厘米不重算",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "路线全在 z=0，玩家 z=499。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B33_Run,
                Check = B_Checks.B33_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B3.4",
                Group = "B3",
                Title = "单拍 Z 跳 500 厘米触发换层重算",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "路径有上层 z=500 段，所以不是同层落空；玩家一拍内从 z=0 到 z=500。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B34_Run,
                Check = B_Checks.B34_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B3.5",
                Group = "B3",
                Title = "单拍 Z 跳 499 厘米不触发",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "玩家一拍内从 z=0 到 z=499。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B35_Run,
                Check = B_Checks.B35_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B3.6",
                Group = "B3",
                Title = "换层重算：3000ms 冷却、最多三次、800ms 等待",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "持续同层落空；第一次成功后等待、冷却；第二次、第三次；第四次被次数上限挡住。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B36_Run,
                Check = B_Checks.B36_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B3.7",
                Group = "B3",
                Title = "换层重算失败保留原路线",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "同层落空触发重算，主路返回空且目标在 30 米内，不触发逐段接力。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B37_Run,
                Check = B_Checks.B37_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B3.8",
                Group = "B3",
                Title = "换层与偏离同时满足时先处理换层",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "玩家同时离路线 20 米且 z 高差 500；首拍应走换层分支。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B38_Run,
                Check = B_Checks.B38_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B3.9",
                Group = "B3",
                Title = "回到正常同层后换层计数清零",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "一次换层重算后把玩家放回差 2 米的同层，拍一次后计数应复位。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B39_Run,
                Check = B_Checks.B39_Check,
            });
            foreach (int height in new[] { 300, 301 })
            {
                list.Add(new CaseDefinition
                {
                    Id = height == 300 ? "B3.10" : "B3.11",
                    Group = "B3",
                    Title = $"同层范围边界 {height} 厘米与近处另一层竞争",
                    InputNote = "远段横向 20 米，近段在正上方 450 厘米。玩家高度不变。",
                    BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                    Run = e => RunFloorCompetition(e, height),
                    Check = e => B_Checks.CheckFloorCompetition(e, height == 300),
                });
            }
            list.Add(new CaseDefinition
            {
                Id = "B4.1",
                Group = "B4",
                Title = "未导航时手动重询只说未在导航中",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "尚未 StartFollowTo，直接 RequestRepath。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B41_Run,
                Check = B_Checks.B41_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B4.2",
                Group = "B4",
                Title = "导航中主动重询成功刷新路线",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "200 米直路上 RequestRepath，脚本给同一路径。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B42_Run,
                Check = B_Checks.B42_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B4.3",
                Group = "B4",
                Title = "导航中主动重询失败保留原路线",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "20 米直路重询返回空，目标距离小于 30 米，不走逐段接力。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B43_Run,
                Check = B_Checks.B43_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B4.4",
                Group = "B4",
                Title = "换目标后重算成功",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "A 目标导航中切到 B 目标，下一拍重新寻路。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B44_Run,
                Check = B_Checks.B44_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B4.5",
                Group = "B4",
                Title = "换目标后重算失败停止",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "A 导航中切到 25 米外 B 目标，主路返回空且不走逐段接力。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B45_Run,
                Check = B_Checks.B45_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B4.6",
                Group = "B4",
                Title = "节点播报同拍退让进度句",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "30 米路径，10 米处有节点；跨点时本应出现 150 米进度档。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B46_Run,
                Check = B_Checks.B46_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B4.7",
                Group = "B4",
                Title = "相邻节点不足 1000 厘米不播",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "节点在 100 米和 109.99 米，间隔 999 厘米；两次跨越相隔 1.8 秒。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B47_Run,
                Check = B_Checks.B47_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B4.8",
                Group = "B4",
                Title = "节点播报 1200ms 节流边界",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "节点间隔 10 米；第一个后 1000ms 的节点被节流，1200ms 的节点允许。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B48_Run,
                Check = B_Checks.B48_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B4.9",
                Group = "B4",
                Title = "50 米进度句使用 3000ms 内信标方向",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "锚点年龄恰好 3000ms，锚点在玩家右侧。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B49_Run,
                Check = B_Checks.B49_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "B4.10",
                Group = "B4",
                Title = "50 米进度句信标超过 3000ms 退回路线方向",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "锚点年龄 3001ms，锚点虽然在右侧但不采用。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = B410_Run,
                Check = B_Checks.B410_Check,
            });
            RegisterSecondBatch(list);
            RegisterThirdBatch(list);
            RegisterLanding(list);
        }

        static FixtureSet BuiltInStraightFixture() => new()
        {
            PathsJson = FixtureJson.Routes(
                new RouteSpec(MapBys, V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0))
                {
                    Note = "合成内置直线",
                }),
            NarrowJson = FixtureJson.Narrow(),
            Description = "合成内置直线 0→200 米",
        };

        static void StartAndOff(ReplayEngine e, float x = 5000, float y = 1801)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("初始", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("测试点", V(20000, 0, 0), a);
            e.Tick();
            e.SetPlayer(x, y, 0);
            e.SetTime(10200);
            e.Tick();
        }

        static void B11_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("初始", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("测试点", V(20000, 0, 0), a);
            e.Tick();
            e.SetPlayer(5000, 1799, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(5000, 1800, 0);
            e.SetTime(10400);
            e.Tick();
            e.Stop();
        }

        static void B12_Run(ReplayEngine e)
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
            for (long t = 10400; t <= 13800; t += 200)
            {
                e.SetTime(t);
                e.Tick();
            }
            e.Stop();
        }

        static void B13_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("初始", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("测试点", V(20000, 0, 0), a);
            e.Tick();
            e.SetPlayer(5000, 1801, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetTime(13699);
            e.Tick();
            e.Stop();
        }

        static void B14_Run(ReplayEngine e)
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
            e.SetTime(13700);
            e.Tick();
            e.Stop();
        }

        static void B15_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("初始", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.ExpectPath("偏离重规划", V(5899, 1801, 0), V(20000, 0, 0),
                V(5899, 1801, 0), V(20000, 0, 0));
            e.StartFollowTo("测试点", V(20000, 0, 0), a);
            e.Tick();
            e.SetPlayer(5000, 1801, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(5899, 1801, 0);
            e.SetTime(13800);
            e.Tick();
            e.Stop();
        }

        static void B16_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("初始", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("测试点", V(20000, 0, 0), a);
            e.Tick();
            e.SetPlayer(5000, 1801, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(5900, 1801, 0);
            e.SetTime(13800);
            e.Tick();
            e.Stop();
        }

        static void B18_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("初始", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("测试点", V(20000, 0, 0), a);
            e.Tick();
            e.SetPlayer(5000, 1801, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(5901, 1801, 0);
            e.SetTime(13800);
            e.Tick();
            e.Stop();
        }

        static void B17_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("初始", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("测试点", V(20000, 0, 0), a);
            e.Tick();
            e.SetPlayer(5000, 1801, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(5000, 0, 0);
            e.SetTime(13600);
            e.Tick();
            e.Stop();
        }

        static void B21_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.StartFollowTo("测试点", V(20000, 0, 0), a);
            e.Tick();
            e.SetPlayer(5000, 2000, 0);
            e.SetTime(10200);
            e.Tick();
            e.ExpectPath("接回腿", V(5000, 2000, 0), V(5000, 0, 0),
                V(5000, 2000, 0), V(5000, 0, 0));
            e.SetTime(13800);
            e.Tick();
            e.Stop();
        }

        static void B22_Run(ReplayEngine e)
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
            e.Stop();
        }

        static void B23_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("初始", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.ExpectNullPath("偏离重规划失败", V(5000, 1801, 0), V(20000, 0, 0));
            e.ExpectNullPath("落脚点候选 75%", V(5000, 1801, 0), V(16250, 450.25f, 0));
            e.ExpectNullPath("落脚点候选 50%", V(5000, 1801, 0), V(12500, 900.5f, 0));
            e.ExpectNullPath("落脚点候选 35%", V(5000, 1801, 0), V(10250, 1170.65f, 0));
            e.ExpectNullPath("落脚点候选 25%", V(5000, 1801, 0), V(8750, 1350.75f, 0));
            e.ExpectNullPath("落脚点候选 15%", V(5000, 1801, 0), V(7250, 1530.85f, 0));
            e.ExpectNullPath("落脚点候选 15 米", V(5000, 1801, 0), V(6489.304f, 1622.184f, 0));
            e.StartFollowTo("测试点", V(20000, 0, 0), a);
            e.Tick();
            e.SetPlayer(5000, 1801, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetTime(13800);
            e.Tick();
        }

        static void B24_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("初始", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.ExpectPath("重规划1", V(5000, 1801, 0), V(20000, 0, 0),
                V(5000, 1801, 0), V(20000, 0, 0));
            e.ExpectPath("重规划2", V(10000, 5000, 0), V(20000, 0, 0),
                V(10000, 5000, 0), V(20000, 0, 0));
            e.StartFollowTo("测试点", V(20000, 0, 0), a);
            e.Tick();
            e.SetPlayer(5000, 1801, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetTime(13800);
            e.Tick();
            e.SetPlayer(10000, 5000, 0);
            e.SetTime(15800);
            e.Tick();
            e.SetTime(19300);
            e.Tick();
            e.SetPlayer(15000, 8000, 0);
            e.SetTime(21300);
            e.Tick();
            e.SetTime(24800);
            e.Tick();
        }

        static void B25_Run(ReplayEngine e)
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
            e.SetPlayer(5000, 1801, 0);
            e.SetTime(15800);
            e.Tick();
            e.Stop();
        }

        static void B31_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("同 XY 两层", V(0, 0, 0), V(20000, 0, 1000),
                V(0, 0, 0), V(10000, 0, 0), V(10000, 0, 1000), V(20000, 0, 1000));
            e.StartFollowTo("测试点", V(20000, 0, 1000), a);
            e.Tick();
            e.SetPlayer(5000, 0, 0);
            e.SetTime(10200);
            e.Tick();
            e.Stop();
        }

        static void RunFloorCompetition(ReplayEngine e, int z)
        {
            e.SetMap(MapBys);
            e.SetPlayer(5000, 0, 0);
            e.ExpectPath("上下层竞争", V(5000, 0, 0), V(20000, 0, 450),
                V(0, 2000, z), V(10000, 2000, z), V(10000, 0, 450), V(0, 0, 450), V(20000, 0, 450));
            e.StartFollowTo("测试点", V(20000, 0, 450), e.NewOwner("A", "A"));
            e.Tick();
            e.Stop();
        }

        static void StartAtZ(ReplayEngine e, float z, float goalX)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(5000, 0, z);
            e.ExpectPath("底层路线", V(5000, 0, z), V(goalX, 0, 0), V(0, 0, 0), V(goalX, 0, 0));
            e.StartFollowTo("测试点", V(goalX, 0, 0), a);
            e.Tick();
            e.Stop();
        }

        static void B32_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(5000, 0, 500);
            e.ExpectPath("初始", V(5000, 0, 500), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0));
            e.ExpectPath("换层重算", V(5000, 0, 500), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0));
            e.StartFollowTo("测试点", V(10000, 0, 0), a);
            e.Tick();
            e.Stop();
        }

        static void B33_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(5000, 0, 499);
            e.ExpectPath("初始", V(5000, 0, 499), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0));
            e.StartFollowTo("测试点", V(10000, 0, 0), a);
            e.Tick();
            e.Stop();
        }

        static void B34_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(5000, 0, 0);
            e.ExpectPath("含上下层", V(5000, 0, 0), V(20000, 0, 500),
                V(0, 0, 0), V(10000, 0, 0), V(10000, 0, 500), V(20000, 0, 500));
            e.ExpectPath("跳层重算", V(5000, 0, 500), V(20000, 0, 500),
                V(5000, 0, 500), V(20000, 0, 500));
            e.StartFollowTo("测试点", V(20000, 0, 500), a);
            e.Tick();
            e.SetPlayer(5000, 0, 500);
            e.SetTime(10200);
            e.Tick();
            e.Stop();
        }

        static void B35_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(5000, 0, 0);
            e.ExpectPath("初始", V(5000, 0, 0), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0));
            e.StartFollowTo("测试点", V(10000, 0, 0), a);
            e.Tick();
            e.SetPlayer(5000, 0, 499);
            e.SetTime(10200);
            e.Tick();
            e.Stop();
        }

        static void B36_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(5000, 0, 500);
            e.ExpectPath("初始", V(5000, 0, 500), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0));
            e.ExpectPath("第一次换层", V(5000, 0, 500), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0));
            e.ExpectPath("第二次换层", V(5000, 0, 500), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0));
            e.ExpectPath("第三次换层", V(5000, 0, 500), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0));
            e.StartFollowTo("测试点", V(10000, 0, 0), a);
            e.Tick();
            e.SetTime(10600);
            e.Tick();
            e.SetTime(10800);
            e.Tick();
            e.SetTime(13000);
            e.Tick();
            e.SetTime(13600);
            e.Tick();
            e.SetTime(16000);
            e.Tick();
            e.SetTime(16800);
            e.Tick();
            e.SetTime(19000);
            e.Tick();
            e.Stop();
        }

        static void B37_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(5000, 0, 500);
            e.ExpectPath("初始", V(5000, 0, 500), V(7000, 0, 0), V(0, 0, 0), V(7000, 0, 0));
            e.ExpectNullPath("换层重算失败", V(5000, 0, 500), V(7000, 0, 0));
            e.StartFollowTo("测试点", V(7000, 0, 0), a);
            e.Tick();
            e.Stop();
        }

        static void B38_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(5000, 2000, 500);
            e.ExpectPath("初始", V(5000, 2000, 500), V(7000, 0, 0), V(0, 0, 0), V(7000, 0, 0));
            e.ExpectNullPath("换层重算先处理", V(5000, 2000, 500), V(7000, 0, 0));
            e.StartFollowTo("测试点", V(7000, 0, 0), a);
            e.Tick();
            e.Stop();
        }

        static void B39_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(5000, 0, 500);
            e.ExpectPath("初始", V(5000, 0, 500), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0));
            e.ExpectPath("换层重算", V(5000, 0, 500), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0));
            e.StartFollowTo("测试点", V(10000, 0, 0), a);
            e.Tick();
            e.SetPlayer(5000, 0, 200);
            e.SetTime(10800);
            e.Tick();
            e.Stop();
        }

        static void B41_Run(ReplayEngine e)
        {
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.RequestRepath();
        }

        static void B42_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("初始", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.ExpectPath("主动重询", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("测试点", V(20000, 0, 0), a);
            e.Tick();
            e.RequestRepath();
            e.SetTime(10200);
            e.Tick();
            e.Stop();
        }

        static void B43_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("初始", V(0, 0, 0), V(2000, 0, 0), V(0, 0, 0), V(2000, 0, 0));
            e.ExpectNullPath("主动重询失败", V(0, 0, 0), V(2000, 0, 0));
            e.StartFollowTo("测试点", V(2000, 0, 0), a);
            e.Tick();
            e.RequestRepath();
            e.SetTime(10200);
            e.Tick();
            e.Stop();
        }

        static void B44_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A", V(0, 0, 0), V(10000, 0, 0), V(0, 0, 0), V(5000, 0, 0), V(10000, 0, 0));
            e.ExpectPath("换 B", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(10000, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("A", V(10000, 0, 0), a);
            e.Tick();
            e.SetTime(10200);
            e.StartFollowTo("B", V(20000, 0, 0), b);
            e.Tick();
            e.Observe("切换后");
            e.Stop();
        }

        static void B45_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A", V(0, 0, 0), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0));
            e.ExpectNullPath("换 B 失败", V(0, 0, 0), V(2500, 0, 0));
            e.StartFollowTo("A", V(10000, 0, 0), a);
            e.Tick();
            e.SetTime(10200);
            e.StartFollowTo("B", V(2500, 0, 0), b);
            e.Tick();
        }

        static void B46_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("节点路径", V(0, 0, 0), V(30000, 0, 0), V(0, 0, 0), V(10000, 0, 0), V(30000, 0, 0));
            e.StartFollowTo("测试点", V(30000, 0, 0), a);
            e.Tick();
            e.SetPlayer(11000, 0, 0);
            e.SetTime(10200);
            e.Tick();
            e.Stop();
        }

        static void B47_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("密节点", V(0, 0, 0), V(30000, 0, 0),
                V(0, 0, 0), V(10000, 0, 0), V(10999, 0, 0), V(30000, 0, 0));
            e.StartFollowTo("测试点", V(30000, 0, 0), a);
            e.Tick();
            e.SetPlayer(10500, 0, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(11000, 0, 0);
            e.SetTime(12000);
            e.Tick();
            e.Stop();
        }

        static void B48_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("节流路径", V(0, 0, 0), V(15000, 0, 0),
                V(0, 0, 0), V(10000, 0, 0), V(11000, 0, 0), V(12000, 0, 0), V(15000, 0, 0));
            e.StartFollowTo("测试点", V(15000, 0, 0), a);
            e.Tick();
            e.SetPlayer(10500, 0, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(11050, 0, 0);
            e.SetTime(11200);
            e.Tick();
            e.SetPlayer(12050, 0, 0);
            e.SetTime(11400);
            e.Tick();
            e.Stop();
        }

        static void B49_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(6000, 0, 0);
            e.ExpectPath("进度锚点", V(6000, 0, 0), V(30000, 0, 0),
                V(0, 0, 0), V(5000, 0, 0), V(30000, 0, 0));
            e.StartFollowTo("测试点", V(30000, 0, 0), a);
            e.SetTime(10000);
            e.SetAnchor(V(6000, 10000, 0), 3000);
            e.Tick();
            e.Stop();
        }

        static void B410_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(6000, 0, 0);
            e.ExpectPath("进度过期锚点", V(6000, 0, 0), V(30000, 0, 0),
                V(0, 0, 0), V(5000, 0, 0), V(30000, 0, 0));
            e.StartFollowTo("测试点", V(30000, 0, 0), a);
            e.SetTime(10000);
            e.SetAnchor(V(6000, 10000, 0), 3001);
            e.Tick();
            e.Stop();
        }
    }
}
