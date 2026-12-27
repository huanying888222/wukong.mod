namespace WkAccess.RouteFollowCheck;

internal static class CaveCases
{
    const string Map = "/Game/00Main/Maps/BYS/BYS_persistentlevel";
    static readonly FVector Cave = new(-79623, 156809, 10497);
    static readonly FVector Staff = new(-69970, 180097, 9766);

    internal static void Register(List<CaseDefinition> list)
    {
        void Add(int id, string title, FVector start, FVector goal, int next, bool reverse = false, string map = Map)
        {
            bool built = next >= 0;
            list.Add(new CaseDefinition
            {
                Id = "F1." + id, Group = "F1", Title = title, Kind = CaseKind.Normal,
                UsesOfficialData = true, InputNote = title,
                BuildFixture = () => ScenarioHelpers.Official("正式水帘洞实录"),
                Run = e =>
                {
                    e.SetMap(map);
                    e.SetPlayer(start.X, start.Y, start.Z);
                    if (!built) e.ExpectPath("正常问路", start, goal, start, goal);
                    e.StartFollowTo(reverse ? "水帘洞洞内" : "如意金箍棒", goal, e.NewOwner("A", "A"));
                    e.Tick();
                    if (id == 9)
                    {
                        e.RequestRepath();
                        e.SetTime(10200);
                        e.Tick();
                    }
                },
                Check = e =>
                {
                    var route = RouteLibrary.FindByNote(RouteLibrary.Snapshot(), "水帘洞洞内 ↔ 如意金箍棒");
                    var path = e.Result.Routes.FirstOrDefault();
                    e.CheckEqual("正式库保留双向实录", false, route.OneWay);
                    e.CheckEqual("寻路分支", built ? "内置" : "NavMesh", path?.Mode);
                    e.CheckEqual("问路次数", built ? 0 : 1, e.Result.PathCalls.Count);
                    if (!built || path == null) return;
                    e.CheckEqual("目的地", new Vec3(goal.X, goal.Y, goal.Z).ToString(), path.Path.LastOrDefault()?.ToString());
                    var tail = reverse ? route.Points.Take(next + 1).Reverse() : route.Points.Skip(next);
                    e.CheckEqual("只沿前方实录走，无回头或跳点", string.Join("|", tail), string.Join("|", path.Path.Skip(1)));
                    if (id == 9)
                    {
                        e.CheckEqual("重询仍走实录", "内置", e.Result.Routes.ElementAtOrDefault(1)?.Mode);
                        e.CheckEqual("重询保留终点", Staff.X, e.Result.Routes.Last().Path.Last().X);
                    }
                },
            });
        }
        Add(1, "日志到站原地选金箍棒", new(-79717,156543,10406), Staff, 1);
        Add(2, "上坡后高出入口五米仍在实录上", new(-78300,158086.9f,11017.6f), Staff, 3);
        Add(3, "两录制点之间上坡，不折回入口", new(-77258.9f,158455.05f,11339.05f), Staff, 4);
        Add(4, "反向从坡上回洞内", new(-76289.6f,158626.6f,11635.5f), Cave, 3, true);
        Add(5, "同平面错层", new(-76289.6f,158626.6f,12635.5f), Staff, -1);
        Add(6, "邻近的其他目标", new(-76289.6f,158626.6f,11635.5f), new(-69970,180597,9766), -1);
        Add(7, "目标相同但偏出实录", new(-76289.6f,157626.6f,11635.5f), Staff, -1);
        Add(8, "换图不能套用水帘洞", new(-76289.6f,158626.6f,11635.5f), Staff, -1, false, "/Game/00Main/Maps/HFS01/HFS01_persistentlevel");
        Add(9, "实录中段首次起步再双击重询", new(-77998.2f,169024.1f,12171.6f), Staff, 21);
        Add(10, "从金箍棒原站正常反走全程", Staff, Cave, 44, true);
    }
}
