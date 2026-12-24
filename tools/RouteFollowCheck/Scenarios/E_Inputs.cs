namespace WkAccess.RouteFollowCheck
{
    public static partial class E_Inputs
    {
        const string MapBys = "/Game/00Main/Maps/BYS/BYS_persistentlevel";
        static FVector V(float x, float y, float z) => new(x, y, z);

        public static void Register(List<CaseDefinition> list)
        {
            list.Add(new CaseDefinition
            {
                Id = "E1.1",
                Group = "E1",
                Title = "A 导航中切 B 再切 C：任务数、目标、owner",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "同进程连续切换三次目标，每次下一拍重算；检查只保留一个任务。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = E11_Run,
                Check = E_Checks.E11_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E1.2",
                Group = "E1",
                Title = "StopIfOwner：null、不同对象、同名不同引用、正确 owner",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "四种 owner 依次调用；前三种不得停止，第四种停止。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = E12_Run,
                Check = E_Checks.E12_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E1.3",
                Group = "E1",
                Title = "Stop 两遍、停止重启、正常到达收尾",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "A 启动后 Stop 两次，再启动 B 并走到终点。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = E13_Run,
                Check = E_Checks.E13_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E2.1",
                Group = "E2",
                Title = "干净启动 B 的前两拍",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "作为 E2.2 的对照：一次起步寻路，第二拍不再重询。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = E21_Run,
                Check = E_Checks.E21_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E2.2",
                Group = "E2",
                Title = "A 重询未执行即停止，再启动 B（旧请求不带入）",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "A 发起后立即 RequestRepath、Stop，再启 B；对照 E2.1。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = E22_Run,
                Check = E_Checks.E22_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E2.3",
                Group = "E2",
                Title = "A 已触发高差提示后切 B，B 独立提示一次",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "A 先触发一次纵向闸门，再在 B 目标同样高差 8 米、平面重合时切换。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = E23_Run,
                Check = E_Checks.E23_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E2.4",
                Group = "E2",
                Title = "A 走内置路线时切 B，B 不再受旧末端闸门影响",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "A 为合成内置路线 0→100 米；B 目标 102.5 米，玩家 105 米。",
                BuildFixture = () => BuiltInRouteFixture(),
                Run = E24_Run,
                Check = E_Checks.E24_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E2.5",
                Group = "E2",
                Title = "A 在窄桥上已纠偏，切 B 后保持同侧短时防重复（规则确认）",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "A 在合成窄桥右侧 1.01 米纠正后，切到同桥 B 目标，仍在同侧。",
                BuildFixture = () => NarrowBridgeFixture(),
                Run = E25_Run,
                Check = E_Checks.E25_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E2.6",
                Group = "E2",
                Title = "A 重算 2 秒等待中切 B，B 首拍立即处理",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "A 偏离重算成功后处于 2 秒静默，立即切 B；在 14000 与 15800 各拍一次。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = E26_Run,
                Check = E_Checks.E26_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E3.1",
                Group = "E3",
                Title = "正常 unregister 后再送帧，旧任务不再调度",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "A 启动后 Stop，再送 200ms 帧；检查无执行、无播报、无寻路。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = E31_Run,
                Check = E_Checks.E31_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E3.2",
                Group = "E3",
                Title = "强行调用已保存旧委托的压力实验",
                Kind = CaseKind.Pressure,
                UsesOfficialData = false,
                InputNote = "保存 A 的旧 Entry；Stop A、启 B 后直接调用旧 Callback，检查实际处理对象。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = E32_Run,
                Check = E_Checks.E32_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E3.3",
                Group = "E3",
                Title = "Arrived 回调内 Stop A 并启动 B",
                Kind = CaseKind.Pressure,
                UsesOfficialData = false,
                InputNote = "到达 A 的监听器内先 Stop 再 Start B；A 返回后旧 FinishFollow 不得误停 B。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = E33_Run,
                Check = E_Checks.E33_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E3.4",
                Group = "E3",
                Title = "起步外层投递未执行就停止",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "A 等待 FollowMain 时插入 Stop，再执行回调并让起步调用返回。只模拟交错顺序。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = E34_Run,
                Check = E_Checks.E34_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E3.5",
                Group = "E3",
                Title = "起步等待期间匹配的 StopIfOwner 使其失效",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "A 等待 FollowMain 时以正确 owner 调 StopIfOwner，再放行旧 A；不得寻路、播报或登记任务。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = E35_Run,
                Check = E_Checks.E35_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E3.6",
                Group = "E3",
                Title = "起步等待期间不匹配的 StopIfOwner 不阻止 A",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "A 等待 FollowMain 时以 B 的 owner 调 StopIfOwner；A 仍须正常寻路、播报并登记恰好一个任务。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = E36_Run,
                Check = E_Checks.E36_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E3.7",
                Group = "E3",
                Title = "起步等待期间连续停止两次再启动 B",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "A 等待 FollowMain 时连续 Stop 两次，放行旧 A，再启动 B；旧 A 不得复活，B 只登记一个任务。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = E37_Run,
                Check = E_Checks.E37_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E3.8",
                Group = "E3",
                Title = "停 A 启 B 后再放行旧 A：旧 A 不得影响 B",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "A 等待 FollowMain 时 Stop A 并启动 B，B 先执行；随后放行旧 A 回调。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = E38_Run,
                Check = E_Checks.E38_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E3.9",
                Group = "E3",
                Title = "起步等待期间直接切换到 B：只算一次",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "A 等待 FollowMain 时直接 StartFollowTo B；旧 A 回调应按 B 的目标只重算一次，第二拍不得再算。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = E39_Run,
                Check = E_Checks.E39_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E3.10",
                Group = "E3",
                Title = "先放行已停止的旧 A，再启动 B",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "A 等待 FollowMain 时 Stop，先放行旧 A 并确认失效，再启动 B。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = E310_Run,
                Check = E_Checks.E310_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E4.1",
                Group = "E4",
                Title = "Arrived 监听器内读 CurrentOwner，返回后再读",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "正常到达，事件内 owner=A，监听器返回后 owner=A，整拍结束清空。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = E41_Run,
                Check = E_Checks.E41_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E4.2",
                Group = "E4",
                Title = "AutoStopped 监听器内读 CurrentOwner，返回后再读",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "CG 剧情推进触发 AutoStopped；事件内 owner=A，监听器返回后 A，整拍结束为空。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = E42_Run,
                Check = E_Checks.E42_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E4.3",
                Group = "E4",
                Title = "Arrived 监听器内调用 StopIfOwner",
                Kind = CaseKind.Pressure,
                UsesOfficialData = false,
                InputNote = "到达监听器内按 owner 停止；这是人为压力实验，不是 NavMenu 的到达动作。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = E43_Run,
                Check = E_Checks.E43_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "E4.4",
                Group = "E4",
                Title = "Arrived 监听器内切换新目标",
                Kind = CaseKind.Pressure,
                UsesOfficialData = false,
                InputNote = "到达监听器内启动 B；StartFollowTo 按“切换目标”处理，随后 A 的 FinishFollow 收尾。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = E44_Run,
                Check = E_Checks.E44_Check,
            });
            RegisterSecondBatch(list);
        }

        static FixtureSet BuiltInRouteFixture() => new()
        {
            PathsJson = FixtureJson.Routes(
                new RouteSpec(MapBys, V(0, 0, 0), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0))
                {
                    Note = "合成内置路线",
                }),
            NarrowJson = FixtureJson.Narrow(),
            Description = "合成内置路线 0→100 米",
        };

        static FixtureSet NarrowBridgeFixture() => new()
        {
            PathsJson = FixtureJson.Routes(),
            NarrowJson = FixtureJson.Narrow(
                new NarrowSpec(MapBys, "", false, V(0, 0, 0), V(10000, 0, 0))),
            Description = "合成窄桥直线",
        };

        static void E11_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            var c = e.NewOwner("C", "C");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A", V(0, 0, 0), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0));
            e.ExpectPath("B", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.ExpectPath("C", V(0, 0, 0), V(30000, 0, 0), V(0, 0, 0), V(30000, 0, 0));
            e.StartFollowTo("A", V(10000, 0, 0), a);
            e.Tick();
            e.SetTime(10200);
            e.StartFollowTo("B", V(20000, 0, 0), b);
            e.Tick();
            e.SetTime(10400);
            e.StartFollowTo("C", V(30000, 0, 0), c);
            e.Tick();
            e.Observe("切 C 后");
            e.Stop();
        }

        static void E12_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            var aCopy = e.NewOwner("A", "A#同名不同引用");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A", V(0, 0, 0), V(2000, 0, 0), V(0, 0, 0), V(2000, 0, 0));
            e.StartFollowTo("A", V(2000, 0, 0), a);
            e.StopIfOwner(null);
            e.StopIfOwner(b);
            e.StopIfOwner(aCopy);
            e.StopIfOwner(a);
        }

        static void E13_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A", V(0, 0, 0), V(2000, 0, 0), V(0, 0, 0), V(2000, 0, 0));
            e.ExpectPath("B", V(0, 0, 0), V(2000, 0, 0), V(0, 0, 0), V(2000, 0, 0));
            e.StartFollowTo("A", V(2000, 0, 0), a);
            e.Stop();
            e.Stop();
            e.SetTime(10200);
            e.StartFollowTo("B", V(2000, 0, 0), b);
            e.Tick();
            e.SetPlayer(1999, 0, 0);
            e.SetTime(10400);
            e.Tick();
        }

        static void E21_Run(ReplayEngine e)
        {
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("B", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("B", V(20000, 0, 0), b);
            e.Tick();
            e.SetTime(10200);
            e.Tick();
            e.Stop();
        }

        static void E22_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A", V(0, 0, 0), V(10000, 0, 0), V(0, 0, 0), V(10000, 0, 0));
            e.ExpectPath("B 起步", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("A", V(10000, 0, 0), a);
            e.Tick();
            e.RequestRepath();
            e.Stop();
            e.StartFollowTo("B", V(20000, 0, 0), b);
            e.SetTime(10200);
            e.Tick();
            e.Stop();
        }

        static void E23_Run(ReplayEngine e)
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
            e.ExpectPath("切 B", V(9999, 0, 800), V(9999, 0, 0),
                V(9999, 0, 800), V(20000, 0, 0));
            e.StartFollowTo("B 下方", V(9999, 0, 0), b);
            e.Tick();
            e.Stop();
        }

        static void E24_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.StartFollowTo("A 内置", V(10000, 0, 0), a);
            e.Tick();
            e.SetPlayer(10500, 0, 0);
            e.SetTime(10200);
            e.ExpectPath("切 B 后 NavMesh", V(10500, 0, 0), V(10250, 0, 0),
                V(10500, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("B 目标", V(10250, 0, 0), b);
            e.Tick();
            e.Stop();
        }

        static void E25_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A 路径", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("A", V(20000, 0, 0), a);
            e.Tick();
            e.SetPlayer(5000, 101, 0);
            e.SetTime(10200);
            e.Tick();
            e.ExpectPath("B 路径", V(5000, 101, 0), V(20000, 0, 0),
                V(5000, 101, 0), V(20000, 0, 0));
            e.StartFollowTo("B", V(20000, 0, 0), b);
            e.SetTime(10400);
            e.Tick();
            e.Stop();
        }

        static void E26_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A 初始", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.ExpectPath("A 偏离重算", V(5000, 1801, 0), V(20000, 0, 0),
                V(5000, 1801, 0), V(20000, 0, 0));
            e.ExpectPath("B 切换", V(5000, 1801, 0), V(30000, 0, 0),
                V(5000, 1801, 0), V(30000, 0, 0));
            e.StartFollowTo("A", V(20000, 0, 0), a);
            e.Tick();
            e.SetPlayer(5000, 1801, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetTime(13800);
            e.Tick();
            e.StartFollowTo("B", V(30000, 0, 0), b);
            e.SetTime(14000);
            e.Tick();
            e.SetTime(15800);
            e.Tick();
            e.Stop();
        }

        static void E31_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A", V(0, 0, 0), V(2000, 0, 0), V(0, 0, 0), V(2000, 0, 0));
            e.StartFollowTo("A", V(2000, 0, 0), a);
            e.Tick();
            e.Stop();
            e.SetTime(10200);
            e.Tick();
        }

        static void E32_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A", V(0, 0, 0), V(1000, 0, 0), V(0, 0, 0), V(1000, 0, 0));
            e.ExpectPath("B", V(0, 0, 0), V(2000, 0, 0), V(0, 0, 0), V(2000, 0, 0));
            e.StartFollowTo("A", V(1000, 0, 0), a);
            e.Tick();
            var old = e.RegisteredEntries.Last();
            e.Stop();
            e.SetTime(10200);
            e.StartFollowTo("B", V(2000, 0, 0), b);
            e.SetPlayer(1999, 0, 0);
            e.RunDirect("强行调用旧委托", () => old.Callback());
        }

        static void E33_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A", V(0, 0, 0), V(1000, 0, 0), V(0, 0, 0), V(1000, 0, 0));
            e.ExpectPath("B", V(900, 0, 0), V(2000, 0, 0), V(900, 0, 0), V(2000, 0, 0));
            e.StartFollowTo("A", V(1000, 0, 0), a);
            e.Tick();
            e.SetPlayer(900, 0, 0);
            e.SetTime(10200);
            e.ArrivedAction = eng =>
            {
                eng.Stop();
                eng.StartFollowTo("B", V(2000, 0, 0), b);
            };
            e.Tick();
            e.Observe("事件后");
            e.Stop();
        }

        static void E34_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.InterleaveNextDispatch(() =>
            {
                e.Observe("排队后");
                e.Stop();
                e.Observe("停止后");
            });
            e.StartFollowTo("A", V(2000, 0, 0), a);
            e.Observe("冲刷后");
            e.Stop();
        }

        static void E35_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.InterleaveNextDispatch(() =>
            {
                e.Observe("排队后");
                e.StopIfOwner(a);
                e.Observe("按 owner 停止后");
            });
            e.StartFollowTo("A", V(2000, 0, 0), a);
            e.Observe("冲刷后");
        }

        static void E36_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("不匹配后 A 正常起步", V(0, 0, 0), V(20000, 0, 0),
                V(0, 0, 0), V(20000, 0, 0));
            e.InterleaveNextDispatch(() =>
            {
                e.Observe("排队后");
                e.StopIfOwner(b);
                e.Observe("不匹配后");
            });
            e.StartFollowTo("A", V(20000, 0, 0), a);
            e.Observe("冲刷后");
            e.SetTime(10200);
            e.Tick();
            e.Stop();
        }

        static void E37_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.InterleaveNextDispatch(() =>
            {
                e.Observe("排队后");
                e.Stop();
                e.Stop();
                e.Observe("连续停止后");
            });
            e.StartFollowTo("A", V(2000, 0, 0), a);
            e.Observe("旧 A 放行后");
            e.SetTime(10200);
            e.ExpectPath("B 正常起步", V(0, 0, 0), V(30000, 0, 0),
                V(0, 0, 0), V(30000, 0, 0));
            e.StartFollowTo("B", V(30000, 0, 0), b);
            e.Tick();
            e.Stop();
        }

        static void E38_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("B 在旧 A 之前启动", V(0, 0, 0), V(20000, 0, 0),
                V(0, 0, 0), V(20000, 0, 0));
            e.InterleaveNextDispatch(() =>
            {
                e.Observe("排队后");
                e.Stop();
                e.StartFollowTo("B", V(20000, 0, 0), b);
                e.Observe("B 已启动");
            });
            e.StartFollowTo("A", V(10000, 0, 0), a);
            e.Observe("旧 A 放行后");
            e.SetTime(10200);
            e.Tick();
        }

        static void E39_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("切到 B 后只算一次", V(0, 0, 0), V(20000, 0, 0),
                V(0, 0, 0), V(20000, 0, 0));
            e.InterleaveNextDispatch(() =>
            {
                e.Observe("排队后");
                e.StartFollowTo("B", V(20000, 0, 0), b);
                e.Observe("直接切到 B 后");
            });
            e.StartFollowTo("A", V(10000, 0, 0), a);
            e.Observe("旧 A 冲刷后");
            e.SetTime(10200);
            e.Tick();
            e.Observe("再驱动一拍后");
        }

        static void E310_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.InterleaveNextDispatch(() =>
            {
                e.Observe("排队后");
                e.Stop();
                e.Observe("停止后");
            });
            e.StartFollowTo("A", V(10000, 0, 0), a);
            e.Observe("旧 A 先放行");
            e.SetTime(10200);
            e.ExpectPath("B 随后启动", V(0, 0, 0), V(30000, 0, 0),
                V(0, 0, 0), V(30000, 0, 0));
            e.StartFollowTo("B", V(30000, 0, 0), b);
            e.Tick();
        }

        static void E41_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("到达", V(0, 0, 0), V(1000, 0, 0), V(0, 0, 0), V(1000, 0, 0));
            e.StartFollowTo("A", V(1000, 0, 0), a);
            e.Tick();
            e.SetPlayer(900, 0, 0);
            e.SetTime(10200);
            e.Tick();
            e.Stop();
        }

        static void E42_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A", V(0, 0, 0), V(5000, 0, 0), V(0, 0, 0), V(5000, 0, 0));
            e.StartFollowTo("A", V(5000, 0, 0), a);
            e.Tick();
            e.SetCg(true);
            e.SetTime(10200);
            e.Tick();
            e.SetCg(false);
            e.SetPlayer(-10001, 0, 0);
            e.SetTime(10400);
            e.Tick();
        }

        static void E43_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A", V(0, 0, 0), V(1000, 0, 0), V(0, 0, 0), V(1000, 0, 0));
            e.StartFollowTo("A", V(1000, 0, 0), a);
            e.Tick();
            e.SetPlayer(900, 0, 0);
            e.SetTime(10200);
            e.ArrivedAction = eng => eng.StopIfOwner(a);
            e.Tick();
            e.Stop();
        }

        static void E44_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            var b = e.NewOwner("B", "B");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("A", V(0, 0, 0), V(1000, 0, 0), V(0, 0, 0), V(1000, 0, 0));
            e.StartFollowTo("A", V(1000, 0, 0), a);
            e.Tick();
            e.SetPlayer(900, 0, 0);
            e.SetTime(10200);
            e.ArrivedAction = eng => eng.StartFollowTo("B", V(2000, 0, 0), b);
            e.Tick();
            e.Stop();
        }
    }
}
