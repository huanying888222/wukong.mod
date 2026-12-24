namespace WkAccess.RouteFollowCheck
{
    public static partial class D_Inputs
    {
        const string MapBys = "/Game/00Main/Maps/BYS/BYS_persistentlevel";
        static FVector V(float x, float y, float z) => new(x, y, z);
        static FVector V(Vec3 p) => new(p.X, p.Y, p.Z);

        public static void Register(List<CaseDefinition> list)
        {
            list.Add(new CaseDefinition
            {
                Id = "D1.1",
                Group = "D1",
                Title = "蛛丝桥真实中线正向：进桥、让位、锚点、出桥",
                Kind = CaseKind.Normal,
                UsesOfficialData = true,
                InputNote = "正式窄桥四线中的蛛丝桥，正向沿中点走到桥外；目标在桥外 100 米。",
                BuildFixture = () => ScenarioHelpers.Official("当前正式路线与窄桥文件逐字节副本"),
                Run = e => RunRealBridge(e, 0, false, true, true, true),
                Check = D_Checks.D11_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "D1.2",
                Group = "D1",
                Title = "蛛丝桥真实中线反向：点序与锚点反向",
                Kind = CaseKind.Normal,
                UsesOfficialData = true,
                InputNote = "蛛丝桥反向，目标在桥外另一端 100 米。",
                BuildFixture = () => ScenarioHelpers.Official("当前正式路线与窄桥文件逐字节副本"),
                Run = e => RunRealBridge(e, 0, true, true, true, true),
                Check = D_Checks.D12_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "D1.3",
                Group = "D1",
                Title = "真实楼梯一中线：正向进入、锚点、出桥",
                Kind = CaseKind.Normal,
                UsesOfficialData = true,
                InputNote = "正式库第一条楼梯中线；楼梯不报横向纠偏。",
                BuildFixture = () => ScenarioHelpers.Official("当前正式路线与窄桥文件逐字节副本"),
                Run = e => RunBridgeWalk(e, 1, false, true, true),
                Check = D_Checks.D13_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "D1.4",
                Group = "D1",
                Title = "真实楼梯二中线：反向进入、锚点、出桥",
                Kind = CaseKind.Normal,
                UsesOfficialData = true,
                InputNote = "正式库第二条楼梯中线，反向进入应念下楼梯。",
                BuildFixture = () => ScenarioHelpers.Official("当前正式路线与窄桥文件逐字节副本"),
                Run = e => RunBridgeWalk(e, 2, true, true, true),
                Check = D_Checks.D14_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "D1.5",
                Group = "D1",
                Title = "静默独木桥：进入不出声但锚点仍工作",
                Kind = CaseKind.Normal,
                UsesOfficialData = true,
                InputNote = "正式库独木桥中线，静默模式；只走到中段，离开留 D2.7。",
                BuildFixture = () => ScenarioHelpers.Official("当前正式路线与窄桥文件逐字节副本"),
                Run = e => RunBridgeWalk(e, 3, false, true, false),
                Check = D_Checks.D15_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "D1.6",
                Group = "D1",
                Title = "activeGoalAboveZ 门槛：目标低不入桥、高则入桥",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "合成直线，门槛 10 米；目标先 z=5 米、后 z=15 米。",
                BuildFixture = () => ActiveGoalFixture(),
                Run = D16_Run,
                Check = D_Checks.D16_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "D1.7",
                Group = "D1",
                Title = "合成折线中线：提前 8 米和到点转折提醒",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "合成 90 度右转中线，玩家从 0 走到转弯前 5 米、1 米。",
                BuildFixture = () => BendFixture(),
                Run = D17_Run,
                Check = D_Checks.D17_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "D2.1",
                Group = "D2",
                Title = "窄桥纠偏：横向 100 厘米不报、101 厘米报",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "合成直线，先偏移 1.00 米，再 1.01 米，同向。",
                BuildFixture = () => NarrowStraightFixture(),
                Run = D21_Run,
                Check = D_Checks.D21_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "D2.2",
                Group = "D2",
                Title = "同侧纠偏 2000 毫秒整不复报",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "首次纠偏后精确 2000ms 再拍。",
                BuildFixture = () => NarrowStraightFixture(),
                Run = D22_Run,
                Check = D_Checks.D22_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "D2.3",
                Group = "D2",
                Title = "同侧纠偏超过 2000 毫秒复报",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "首次纠偏后 2001ms 再拍。",
                BuildFixture = () => NarrowStraightFixture(),
                Run = D23_Run,
                Check = D_Checks.D23_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "D2.4",
                Group = "D2",
                Title = "反侧偏移立即纠偏",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "先右 1.01 米，再左 1.01 米。",
                BuildFixture = () => NarrowStraightFixture(),
                Run = D24_Run,
                Check = D_Checks.D24_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "D2.5",
                Group = "D2",
                Title = "回中后再偏出重新纠偏",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "右偏、回中、再右偏。",
                BuildFixture = () => NarrowStraightFixture(),
                Run = D25_Run,
                Check = D_Checks.D25_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "D2.6",
                Group = "D2",
                Title = "真实楼梯偏移 2 米不报横向纠偏",
                Kind = CaseKind.Normal,
                UsesOfficialData = true,
                InputNote = "正式库楼梯一中线，中段向右偏 2 米。",
                BuildFixture = () => ScenarioHelpers.Official("当前正式路线与窄桥文件逐字节副本"),
                Run = D26_Run,
                Check = D_Checks.D26_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "D2.7",
                Group = "D2",
                Title = "静默独木桥离开那一拍保持安静",
                Kind = CaseKind.Normal,
                UsesOfficialData = true,
                InputNote = "正式独木桥中线；进入静默，中段仍应纠偏，离开不再念「过了独木桥」。",
                BuildFixture = () => ScenarioHelpers.Official("当前正式路线与窄桥文件逐字节副本"),
                Run = D27_Run,
                Check = D_Checks.D27_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "D3.1",
                Group = "D3",
                Title = "剧情暂停多拍，距离增加 9999 厘米不强制结束",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "剧情前距目标 50 米，剧情后 149.99 米；剧情中三拍无跟随动作。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = D31_Run,
                Check = D_Checks.D31_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "D3.2",
                Group = "D3",
                Title = "剧情后距离增加恰好 10000 厘米不强制结束",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "剧情前 50 米，剧情后 150 米整。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = D32_Run,
                Check = D_Checks.D32_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "D3.3",
                Group = "D3",
                Title = "剧情后距离增加 10001 厘米触发剧情推进收尾",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "剧情前 50 米，剧情后 150.01 米。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = D33_Run,
                Check = D_Checks.D33_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "D3.4",
                Group = "D3",
                Title = "没有先前距离时剧情结束不按剧情推进收尾",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "起步后立即进剧情，未记下剧情前距离，再移到 200 米外。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = D34_Run,
                Check = D_Checks.D34_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "D3.5",
                Group = "D3",
                Title = "横向挪动很远但离目标更近，不按剧情推进收尾",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "从 (0,0,0) 挪到 (3000,4000,0)，横向很远但目标距离缩短。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = D35_Run,
                Check = D_Checks.D35_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "D3.6",
                Group = "D3",
                Title = "剧情直接把玩家送到目标，恢复后正常报到达",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "剧情中玩家被送到目标 (5000,0,0)，静默重询后仍应到达。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = D36_Run,
                Check = D_Checks.D36_Check,
            });
            list.Add(new CaseDefinition
            {
                Id = "D3.7",
                Group = "D3",
                Title = "剧情恢复后的静默重询失败保持安静",
                Kind = CaseKind.Normal,
                UsesOfficialData = false,
                InputNote = "剧情结束静默重询，主路返回空；目标距离 20 米，不走逐段接力。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = D37_Run,
                Check = D_Checks.D37_Check,
            });
            RegisterThirdBatch(list);
        }

        static (FVector start, FVector end, FVector mid, FVector target, FVector exit) BridgeGeometry(
            NarrowLineInfo line, bool reverse, float extensionCm = 10000f, float exitCm = 6000f)
        {
            var pts = line.Points.Select(V).ToList();
            FVector first = pts[0], last = pts[pts.Count - 1];
            float dx = last.X - first.X, dy = last.Y - first.Y;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            dx /= len;
            dy /= len;
            if (reverse) { dx = -dx; dy = -dy; }
            FVector start = reverse ? last : first;
            FVector end = reverse ? first : last;
            FVector target = new(end.X + dx * extensionCm, end.Y + dy * extensionCm, end.Z);
            FVector exit = new(end.X + dx * exitCm, end.Y + dy * exitCm, end.Z);
            FVector mid = pts[pts.Count / 2];
            return (start, end, mid, target, exit);
        }

        static List<FVector> BridgePath(NarrowLineInfo line, bool reverse, FVector target)
        {
            var pts = line.Points.Select(V).ToList();
            if (reverse) pts.Reverse();
            pts.Add(target);
            return pts;
        }

        static void RunRealBridge(ReplayEngine e, int lineIndex, bool reverse, bool probeAnchor,
            bool exitBridge, bool expectProgressSuppressed)
        {
            var line = NarrowData.Load(e.DataRoot)[lineIndex];
            var geo = BridgeGeometry(line, reverse);
            var owner = e.NewOwner("A", "A");
            e.SetMap(line.Map);
            e.SetPlayer(geo.start.X, geo.start.Y, geo.start.Z);
            var path = BridgePath(line, reverse, geo.target);
            e.ExpectPath("窄桥路径", geo.start, geo.target, path);
            e.StartFollowTo("测试点", geo.target, owner);
            e.Tick();
            e.SetPlayer(geo.mid.X, geo.mid.Y, geo.mid.Z);
            e.SetTime(10200);
            e.Tick();
            if (probeAnchor) e.ProbeNarrowAnchor("中段");
            if (exitBridge)
            {
                e.SetPlayer(geo.exit.X, geo.exit.Y, geo.exit.Z);
                e.SetTime(10400);
                e.Tick();
            }
            e.Stop();
        }

        static FVector Lerp(FVector a, FVector b, float t)
            => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);

        static void WalkOrdered(ReplayEngine e, List<FVector> ordered, int from, int to, ref long time)
        {
            for (int i = from + 1; i <= to; i++)
            {
                FVector a = ordered[i - 1], b = ordered[i];
                int n = Math.Max(1, (int)Math.Ceiling(Math.Abs(b.Z - a.Z) / 300.0));
                for (int s = 1; s <= n; s++)
                {
                    FVector p = Lerp(a, b, (float)s / n);
                    e.SetPlayer(p.X, p.Y, p.Z);
                    time += 200;
                    e.SetTime(time);
                    e.Tick();
                }
            }
        }

        static void RunBridgeWalk(ReplayEngine e, int lineIndex, bool reverse, bool probeAnchor, bool exitBridge)
        {
            var line = NarrowData.Load(e.DataRoot)[lineIndex];
            var geo = BridgeGeometry(line, reverse);
            var owner = e.NewOwner("A", "A");
            e.SetMap(line.Map);
            e.SetPlayer(geo.start.X, geo.start.Y, geo.start.Z);
            e.ExpectPath("窄桥路径", geo.start, geo.target, BridgePath(line, reverse, geo.target));
            e.StartFollowTo("测试点", geo.target, owner);
            e.Tick();
            var ordered = line.Points.Select(V).ToList();
            if (reverse) ordered.Reverse();
            int midIndex = reverse ? ordered.Count - 1 - line.Points.Count / 2 : line.Points.Count / 2;
            long time = 10000;
            WalkOrdered(e, ordered, 0, midIndex, ref time);
            if (probeAnchor) e.ProbeNarrowAnchor("中段");
            if (exitBridge)
            {
                WalkOrdered(e, ordered, midIndex, ordered.Count - 1, ref time);
                e.SetPlayer(geo.exit.X, geo.exit.Y, geo.exit.Z);
                time += 200;
                e.SetTime(time);
                e.Tick();
            }
            e.Stop();
        }

        static FixtureSet ActiveGoalFixture() => new()
        {
            PathsJson = FixtureJson.Routes(),
            NarrowJson = FixtureJson.Narrow(
                new NarrowSpec(MapBys, "测试桥", false, V(0, 0, 0), V(10000, 0, 0))
                {
                    GoalAboveZ = 1000f,
                }),
            Description = "合成 activeGoalAboveZ 中线",
        };

        static FixtureSet BendFixture() => new()
        {
            PathsJson = FixtureJson.Routes(),
            NarrowJson = FixtureJson.Narrow(
                new NarrowSpec(MapBys, "", false, V(0, 0, 0), V(10000, 0, 0), V(10000, 10000, 0))),
            Description = "合成 90 度折线中线",
        };

        static FixtureSet NarrowStraightFixture() => new()
        {
            PathsJson = FixtureJson.Routes(),
            NarrowJson = FixtureJson.Narrow(
                new NarrowSpec(MapBys, "", false, V(0, 0, 0), V(10000, 0, 0))),
            Description = "合成直线中线",
        };

        static void D16_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("低目标", V(0, 0, 0), V(20000, 0, 500), V(0, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("低目标", V(20000, 0, 500), a);
            e.Tick();
            e.Stop();
            e.SetTime(10200);
            e.ExpectPath("高目标", V(0, 0, 0), V(20000, 0, 1500), V(0, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("高目标", V(20000, 0, 1500), a);
            e.Tick();
            e.Stop();
        }

        static void D17_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("折线中线", V(0, 0, 0), V(10000, 20000, 0),
                V(0, 0, 0), V(10000, 0, 0), V(10000, 10000, 0), V(10000, 20000, 0));
            e.StartFollowTo("测试点", V(10000, 20000, 0), a);
            e.Tick();
            e.SetPlayer(9500, 0, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(9900, 0, 0);
            e.SetTime(10400);
            e.Tick();
            e.Stop();
        }

        static void StartStraightBridge(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("直线中线", V(0, 0, 0), V(20000, 0, 0), V(0, 0, 0), V(20000, 0, 0));
            e.StartFollowTo("测试点", V(20000, 0, 0), a);
            e.Tick();
        }

        static void D21_Run(ReplayEngine e)
        {
            StartStraightBridge(e);
            e.SetPlayer(5000, 100, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(5000, 101, 0);
            e.SetTime(10400);
            e.Tick();
            e.Stop();
        }

        static void D22_Run(ReplayEngine e)
        {
            StartStraightBridge(e);
            e.SetPlayer(5000, 101, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(5000, 101, 0);
            e.SetTime(12200);
            e.Tick();
            e.Stop();
        }

        static void D23_Run(ReplayEngine e)
        {
            StartStraightBridge(e);
            e.SetPlayer(5000, 101, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(5000, 101, 0);
            e.SetTime(12201);
            e.Tick();
            e.Stop();
        }

        static void D24_Run(ReplayEngine e)
        {
            StartStraightBridge(e);
            e.SetPlayer(5000, 101, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(5000, -101, 0);
            e.SetTime(10400);
            e.Tick();
            e.Stop();
        }

        static void D25_Run(ReplayEngine e)
        {
            StartStraightBridge(e);
            e.SetPlayer(5000, 101, 0);
            e.SetTime(10200);
            e.Tick();
            e.SetPlayer(5000, 0, 0);
            e.SetTime(10400);
            e.Tick();
            e.SetPlayer(5000, 101, 0);
            e.SetTime(10600);
            e.Tick();
            e.Stop();
        }

        static void D26_Run(ReplayEngine e)
        {
            var line = NarrowData.Load(e.DataRoot)[1];
            var geo = BridgeGeometry(line, false);
            var owner = e.NewOwner("A", "A");
            e.SetMap(line.Map);
            e.SetPlayer(geo.mid.X, geo.mid.Y, geo.mid.Z);
            e.ExpectPath("楼梯路径", geo.mid, geo.target, BridgePath(line, false, geo.target));
            e.StartFollowTo("测试点", geo.target, owner);
            e.Tick();
            var p = line.Points[line.Points.Count / 2];
            var next = line.Points[Math.Min(line.Points.Count / 2 + 1, line.Points.Count - 1)];
            float dx = next.X - p.X, dy = next.Y - p.Y;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            dx /= len; dy /= len;
            e.SetPlayer(p.X - dy * 200f, p.Y + dx * 200f, p.Z);
            e.SetTime(10200);
            e.Tick();
            e.Stop();
        }

        static void D27_Run(ReplayEngine e)
        {
            var line = NarrowData.Load(e.DataRoot)[3];
            var geo = BridgeGeometry(line, false);
            var owner = e.NewOwner("A", "A");
            e.SetMap(line.Map);
            e.SetPlayer(geo.start.X, geo.start.Y, geo.start.Z);
            e.ExpectPath("独木桥路径", geo.start, geo.target, BridgePath(line, false, geo.target));
            e.StartFollowTo("测试点", geo.target, owner);
            e.Tick();
            var ordered = line.Points.Select(V).ToList();
            int midIndex = line.Points.Count / 2;
            long time = 10000;
            WalkOrdered(e, ordered, 0, midIndex, ref time);
            var p = line.Points[midIndex];
            var next = line.Points[Math.Min(midIndex + 1, line.Points.Count - 1)];
            float dx = next.X - p.X, dy = next.Y - p.Y;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            dx /= len; dy /= len;
            e.SetPlayer(p.X - dy * 200f, p.Y + dx * 200f, p.Z);
            time += 200;
            e.SetTime(time);
            e.Tick();
            e.SetPlayer(geo.exit.X, geo.exit.Y, geo.exit.Z);
            time += 200;
            e.SetTime(time);
            e.Tick();
            e.Stop();
        }

        static void StartCg(ReplayEngine e, float targetX = 5000f)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("起步", V(0, 0, 0), V(targetX, 0, 0), V(0, 0, 0), V(targetX, 0, 0));
            e.StartFollowTo("测试点", V(targetX, 0, 0), a);
            e.Tick();
        }

        static void EnterCg(ReplayEngine e, bool multipleTicks = true)
        {
            e.SetCg(true);
            e.SetTime(10200);
            e.Tick();
            if (multipleTicks)
            {
                e.SetTime(10400);
                e.Tick();
                e.SetTime(10600);
                e.Tick();
            }
        }

        static void EndCg(ReplayEngine e, long timeMs, float playerX, float playerY = 0f)
        {
            e.SetCg(false);
            e.SetTime(timeMs);
            e.SetPlayer(playerX, playerY, 0);
        }

        static void D31_Run(ReplayEngine e)
        {
            StartCg(e);
            EnterCg(e);
            EndCg(e, 10800, -9999);
            e.ExpectPath("剧情结束重询", V(-9999, 0, 0), V(5000, 0, 0), V(-9999, 0, 0), V(5000, 0, 0));
            e.Tick();
            e.Stop();
        }

        static void D32_Run(ReplayEngine e)
        {
            StartCg(e);
            EnterCg(e);
            EndCg(e, 10800, -10000);
            e.ExpectPath("剧情结束重询", V(-10000, 0, 0), V(5000, 0, 0), V(-10000, 0, 0), V(5000, 0, 0));
            e.Tick();
            e.Stop();
        }

        static void D33_Run(ReplayEngine e)
        {
            StartCg(e);
            EnterCg(e);
            EndCg(e, 10800, -10001);
            e.Tick();
        }

        static void D34_Run(ReplayEngine e)
        {
            var a = e.NewOwner("A", "A");
            e.SetMap(MapBys);
            e.SetPlayer(0, 0, 0);
            e.ExpectPath("起步", V(0, 0, 0), V(5000, 0, 0), V(0, 0, 0), V(5000, 0, 0));
            e.StartFollowTo("测试点", V(5000, 0, 0), a);
            e.SetCg(true);
            e.SetTime(10000);
            e.Tick();
            EndCg(e, 10200, -20000);
            e.ExpectPath("无先前距离重询", V(-20000, 0, 0), V(5000, 0, 0),
                V(-20000, 0, 0), V(5000, 0, 0));
            e.Tick();
            e.Stop();
        }

        static void D35_Run(ReplayEngine e)
        {
            StartCg(e);
            EnterCg(e);
            EndCg(e, 10800, 3000, 4000);
            e.ExpectPath("横向远但更近", V(3000, 4000, 0), V(5000, 0, 0),
                V(3000, 4000, 0), V(5000, 0, 0));
            e.Tick();
            e.Stop();
        }

        static void D36_Run(ReplayEngine e)
        {
            StartCg(e);
            EnterCg(e);
            EndCg(e, 10800, 5000);
            e.ExpectPath("已送到目标重询", V(5000, 0, 0), V(5000, 0, 0),
                V(5000, 0, 0), V(5000, 0, 0));
            e.Tick();
            e.Stop();
        }

        static void D37_Run(ReplayEngine e)
        {
            StartCg(e);
            EnterCg(e);
            EndCg(e, 10800, 3000);
            e.ExpectNullPath("恢复重询失败", V(3000, 0, 0), V(5000, 0, 0));
            e.Tick();
            e.Observe("静默失败后");
            e.SetTime(11000);
            e.Tick();
        }
    }
}
