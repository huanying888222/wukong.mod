namespace WkAccess.RouteFollowCheck
{
    public static partial class C_Inputs
    {
        const string MapBys = "/Game/00Main/Maps/BYS/BYS_persistentlevel";
        static FVector V(float x, float y, float z) => new(x, y, z);

        public static void Register(List<CaseDefinition> list)
        {
            for (int i = 1; i <= 3; i++)
            {
                string id = "C1." + i;
                string title = i switch
                {
                    1 => "普通到达：平面 299 厘米到达",
                    2 => "普通到达：平面 300 厘米不到达",
                    _ => "普通到达：平面 301 厘米不到达",
                };
                list.Add(new CaseDefinition
                {
                    Id = id,
                    Group = "C1",
                    Title = title,
                    Kind = CaseKind.Normal,
                    UsesOfficialData = false,
                    InputNote = $"目标 100 米；路径终点在 200 米，避免路线尽头干扰；玩家平面距离 {298 + i} 厘米。",
                    BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                    Run = i switch { 1 => C11_Run, 2 => C12_Run, _ => C13_Run },
                    Check = i switch { 1 => C_Checks.C11_Check, 2 => C_Checks.C12_Check, _ => C_Checks.C13_Check },
                });
            }
            AddVertical(list, "C1.4", "普通到达：高差 799 厘米到达", 799, true, C_Checks.C14_Check, C14_Run);
            AddVertical(list, "C1.5", "普通到达：高差 800 厘米拦下并提示一次", 800, true, C_Checks.C15_Check, C15_Run);
            AddVertical(list, "C1.6", "普通到达：高差 801 厘米拦下", 801, true, C_Checks.C16_Check, C16_Run);
            AddVertical(list, "C1.7", "普通到达：反向高差 799 厘米到达", 799, false, C_Checks.C17_Check, C17_Run);
            AddVertical(list, "C1.8", "普通到达：反向高差 800 厘米拦下并提示", 800, false, C_Checks.C18_Check, C18_Run);
            AddVertical(list, "C1.9", "普通到达：反向高差 801 厘米拦下", 801, false, C_Checks.C19_Check, C19_Run);
            list.Add(new CaseDefinition
            {
                Id = "C1.10",
                Group = "C1",
                Title = "剧情站 arriveRadiusM=5：499 厘米到达，之后恢复普通 300 厘米",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "第一次传 arriveRadiusM=5，第二次不传；第二次先在 300 厘米处检查再到 299 厘米。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = C110_Run,
                Check = C_Checks.C110_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "C1.11",
                Group = "C1",
                Title = "剧情站 arriveRadiusM=5：500 厘米不到，499 到达",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "只测试 5 米覆盖的等号边界。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = C111_Run,
                Check = C_Checks.C111_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "C2.1",
                Group = "C2",
                Title = "内置折线末端闸门：目标平面 200 厘米不到",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "合成内置折线末端 10200，目标 10000，玩家 9800；目标平面 200、末点差 400。",
                BuildFixture = () => CacheRouteFixture(10200, 0),
                Run = C21_Run,
                Check = C_Checks.C21_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "C2.2",
                Group = "C2",
                Title = "内置折线末端高度 400：目标平面 199 兜底通过",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "末点高 400、目标平面 199，目标平面兜底通过。",
                BuildFixture = () => CacheRouteFixture(10200, 400),
                Run = C22_Run,
                Check = C_Checks.C22_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "C2.3",
                Group = "C2",
                Title = "内置折线末端高度 399 通过",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "末点高 399、目标平面 299。",
                BuildFixture = () => CacheRouteFixture(10000, 399),
                Run = C23_Run,
                Check = C_Checks.C23_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "C2.4",
                Group = "C2",
                Title = "内置折线末端高度 400 拦下，只记日志不念还没到",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "末点高 400、目标平面 299；拦截后会走到截断续航，续航路径另给。",
                BuildFixture = () => CacheRouteFixture(10000, 400),
                Run = C24_Run,
                Check = C_Checks.C24_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "C2.5",
                Group = "C2",
                Title = "末点与目标平面恰好 300 不启用额外检查",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "末点 10300、目标 10000、末点高 400、玩家 10250。",
                BuildFixture = () => CacheRouteFixture(10300, 400),
                Run = C25_Run,
                Check = C_Checks.C25_Check,
            });
            foreach (int distance in new[] { 299, 300 })
            {
                list.Add(new CaseDefinition
                {
                    Id = distance == 299 ? "C2.6" : "C2.7",
                    Group = "C2",
                    Title = $"玩家距内置末点恰好 {distance} 厘米",
                    InputNote = "玩家 9750，目标 10000，离目标 250 厘米，不触发 200 厘米兜底。",
                    BuildFixture = () => CacheRouteFixture(9750 + distance, 0),
                    Run = e =>
                    {
                        StartCache(e, 9750);
                        if (distance == 300)
                            e.ExpectPath("末点等号拦截后续航", V(9750, 0, 0), V(10000, 0, 0),
                                V(9750, 0, 0), V(10000, 0, 0));
                        e.Tick();
                        e.Stop();
                    },
                    Check = e => C_Checks.CheckEndDistance(e, distance),
                });
            }
            list.Add(new CaseDefinition
            {
                Id = "C3.1",
                Group = "C3",
                Title = "最近点是末点但人还远，不触发续航",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "路径 0/10/200 米，玩家 190 米；最近点是 200 米但人还差 10 米。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = C31_Run,
                Check = C_Checks.C31_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "C3.2",
                Group = "C3",
                Title = "真正走到截断末点 300 厘米内触发续航",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "路径终点 200 米，玩家 198 米，目标 300 米。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = C32_Run,
                Check = C_Checks.C32_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "C3.3",
                Group = "C3",
                Title = "续航新终点离目标缩短恰好 500 厘米算无进展",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "旧终点距目标 100 米，新终点距目标 95 米（缩短 5 米）。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = C33_Run,
                Check = C_Checks.C33_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "C3.4",
                Group = "C3",
                Title = "续航新终点缩短超过 500 厘米算有进展",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "旧终点距目标 100 米，新终点距目标 94.99 米。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = C34_Run,
                Check = C_Checks.C34_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "C3.5",
                Group = "C3",
                Title = "连续三次无进展后报路线尽头且继续跟随",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "到末点后连续三次续航终点不变，第四次只报路线尽头，之后不再重复。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = C35_Run,
                Check = C_Checks.C35_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "C3.6",
                Group = "C3",
                Title = "续航寻路失败则收尾",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "到末点后主路返回空，目标 22 米内不走逐段接力。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = C36_Run,
                Check = C_Checks.C36_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "C3.7",
                Group = "C3",
                Title = "路线尽头平面恰好 300 厘米触发",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "路径终点 200 米，玩家 197 米，目标 300 米。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = C37_Run,
                Check = C_Checks.C37_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "C3.8",
                Group = "C3",
                Title = "路线尽头高差恰好 800 厘米触发",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "路径终点 200 米，玩家 197 米且高 800 厘米。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = C38_Run,
                Check = C_Checks.C38_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "C3.9",
                Group = "C3",
                Title = "路线尽头高差 801 厘米不触发",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "路径终点 200 米，玩家 197 米且高 801 厘米；单独给换层重算路径。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = C39_Run,
                Check = C_Checks.C39_Check,
            });
        }

        static void AddVertical(List<CaseDefinition> list, string id, string title, float dz, bool positive,
            Action<ReplayEngine> check, Action<ReplayEngine> run)
        {
            list.Add(new CaseDefinition
            {
                Id = id,
                Group = "C1",
                Title = title,
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = $"目标 100 米、高差 {dz} 厘米、玩家在{(positive ? "上" : "下")}方；路径终点在 200 米。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = run,
                Check = check,
            });
        }

        static void PlanarRun(ReplayEngine e, float playerX)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("平面边界", V(0, 0, 0), V(10000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("测试点", V(10000, 0, 0), a);
            e.Tick();
            e.SetPlayer(playerX, 0, 0);
            e.SetTime(10200);
            e.Tick();
            e.Stop();
        }

        static void C11_Run(ReplayEngine e) => PlanarRun(e, 9701);
        static void C12_Run(ReplayEngine e) => PlanarRun(e, 9700);
        static void C13_Run(ReplayEngine e) => PlanarRun(e, 9699);

        static void VerticalRun(ReplayEngine e, float z, bool positive, bool gate)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(9999, 0, z);
            if (gate)
            {
                e.ExpectPath("分层路径", V(9999, 0, z), V(10000, 0, 0),
                    V(0, 0, 0), V(9000, 0, z), V(20000, 0, z));
            }
            else
            {
                e.ExpectPath("平面路径", V(9999, 0, z), V(10000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            }
            e.StartFollowTo("测试点", V(10000, 0, 0), a);
            e.Tick();
            if (gate)
            {
                e.SetTime(10200);
                e.Tick();
            }
            e.Stop();
        }

        static void C14_Run(ReplayEngine e) => VerticalRun(e, 799, true, false);
        static void C15_Run(ReplayEngine e) => VerticalRun(e, 800, true, true);
        static void C16_Run(ReplayEngine e) => VerticalRun(e, 801, true, true);
        static void C17_Run(ReplayEngine e) => VerticalRun(e, -799, false, false);
        static void C18_Run(ReplayEngine e) => VerticalRun(e, -800, false, true);
        static void C19_Run(ReplayEngine e) => VerticalRun(e, -801, false, true);

        static void C110_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(9501, 0, 0);
            e.ExpectPath("剧情站 499", V(9501, 0, 0), V(10000, 0, 0), V(9501, 0, 0), V(10000, 0, 0));
            e.StartFollowTo("测试点", V(10000, 0, 0), a, null, 5f);
            e.Tick();
            e.SetTime(10200);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("普通目标", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(30000, 0, 0));
            e.StartFollowTo("测试点", V(20000, 0, 0), a);
            e.Tick();
            e.SetPlayer(19700, 0, 0);
            e.SetTime(10400);
            e.Tick();
            e.SetPlayer(19701, 0, 0);
            e.SetTime(10600);
            e.Tick();
            e.Stop();
        }

        static void C111_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(9500, 0, 0);
            e.ExpectPath("剧情站边界", V(9500, 0, 0), V(10000, 0, 0), V(9500, 0, 0), V(10000, 0, 0));
            e.StartFollowTo("测试点", V(10000, 0, 0), a, null, 5f);
            e.Tick();
            e.SetPlayer(9501, 0, 0);
            e.SetTime(10200);
            e.Tick();
            e.Stop();
        }

        static FixtureSet CacheRouteFixture(float endX, float endZ) => new()
        {
            PathsJson = FixtureJson.Routes(
                new RouteSpec(MapBys, V(0, 0, 0), V(10000, 0, 0), V(0, 0, 0), V(endX, 0, endZ))
                {
                    Note = "合成内置末端检查",
                }),
            NarrowJson = FixtureJson.Narrow(),
            Description = "合成内置折线，末点与目标平面差固定",
        };

        static void StartCache(ReplayEngine e, float playerX, float playerZ = 0)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.StartFollowTo("测试点", V(10000, 0, 0), a);
            e.Tick();
            e.SetPlayer(playerX, 0, playerZ);
            e.SetTime(10200);
        }

        static void C21_Run(ReplayEngine e)
        {
            StartCache(e, 9800);
            e.Tick();
            e.Stop();
        }

        static void C22_Run(ReplayEngine e)
        {
            StartCache(e, 9801);
            e.Tick();
            e.Stop();
        }

        static void C23_Run(ReplayEngine e)
        {
            StartCache(e, 9701);
            e.Tick();
            e.Stop();
        }

        static void C24_Run(ReplayEngine e)
        {
            StartCache(e, 9701);
            e.ExpectPath("末端拦截后续航", V(9701, 0, 0), V(10000, 0, 0), V(9701, 0, 0), V(10000, 0, 0));
            e.Tick();
            e.Stop();
        }

        static void C25_Run(ReplayEngine e)
        {
            StartCache(e, 10250);
            e.Tick();
            e.Stop();
        }

        static void StartTruncated(ReplayEngine e, float targetX, float playerX, float playerZ = 0)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("截断路径", V(0, 0, 0), V(targetX, 0, 0),
                V(0, 0, 0), V(1000, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("测试点", V(targetX, 0, 0), a);
            e.Tick();
            e.SetPlayer(playerX, 0, playerZ);
            e.SetTime(10200);
        }

        static void C31_Run(ReplayEngine e)
        {
            StartTruncated(e, 30000, 19000);
            e.Tick();
            e.Stop();
        }

        static void C32_Run(ReplayEngine e)
        {
            StartTruncated(e, 30000, 19800);
            e.ExpectPath("到末点后续航", V(19800, 0, 0), V(30000, 0, 0),
                V(19800, 0, 0), V(30000, 0, 0));
            e.Tick();
            e.Stop();
        }

        static void C33_Run(ReplayEngine e)
        {
            StartTruncated(e, 30000, 19800);
            e.ExpectPath("缩短恰好 5 米", V(19800, 0, 0), V(30000, 0, 0),
                V(19800, 0, 0), V(20500, 0, 0));
            e.Tick();
            e.Stop();
        }

        static void C34_Run(ReplayEngine e)
        {
            StartTruncated(e, 30000, 19800);
            e.ExpectPath("缩短超过 5 米", V(19800, 0, 0), V(30000, 0, 0),
                V(19800, 0, 0), V(20501, 0, 0));
            e.Tick();
            e.Stop();
        }

        static void C35_Run(ReplayEngine e)
        {
            StartTruncated(e, 30000, 19800);
            e.ExpectPath("无进展 1", V(19800, 0, 0), V(30000, 0, 0),
                V(19800, 0, 0), V(20000, 0, 0));
            e.ExpectPath("无进展 2", V(19800, 0, 0), V(30000, 0, 0),
                V(19800, 0, 0), V(20000, 0, 0));
            e.ExpectPath("无进展 3", V(19800, 0, 0), V(30000, 0, 0),
                V(19800, 0, 0), V(20000, 0, 0));
            e.Tick();
            e.SetTime(10400);
            e.Tick();
            e.SetTime(10600);
            e.Tick();
            e.SetTime(10800);
            e.Tick();
            e.SetTime(11000);
            e.Tick();
            e.Stop();
        }

        static void C36_Run(ReplayEngine e)
        {
            StartTruncated(e, 22000, 19800);
            e.ExpectNullPath("续航失败", V(19800, 0, 0), V(22000, 0, 0));
            e.Tick();
        }

        static void C37_Run(ReplayEngine e)
        {
            StartTruncated(e, 30000, 19700);
            e.ExpectPath("平面 300 等号", V(19700, 0, 0), V(30000, 0, 0),
                V(19700, 0, 0), V(30000, 0, 0));
            e.Tick();
            e.Stop();
        }

        static void C38_Run(ReplayEngine e)
        {
            StartTruncated(e, 30000, 19700, 800);
            e.ExpectPath("高差 800 等号", V(19700, 0, 800), V(30000, 0, 0),
                V(19700, 0, 800), V(30000, 0, 0));
            e.Tick();
            e.Stop();
        }

        static void C39_Run(ReplayEngine e)
        {
            StartTruncated(e, 30000, 19700, 801);
            e.ExpectPath("高差 801 后换层", V(19700, 0, 801), V(30000, 0, 0),
                V(19700, 0, 801), V(30000, 0, 0));
            e.Tick();
            e.Stop();
        }
    }
}
