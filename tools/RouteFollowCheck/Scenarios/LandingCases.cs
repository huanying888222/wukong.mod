namespace WkAccess.RouteFollowCheck;

public static partial class B_Inputs
{
    static void RegisterLanding(List<CaseDefinition> list)
    {
        void Add(int number, string title, Action<ReplayEngine> run, long replanAt = 0, bool manual = false)
        {
            list.Add(new CaseDefinition
            {
                Id = $"B3.{number}", Group = "B3", Title = title, Kind = CaseKind.Normal,
                InputNote = "由回放角色独立给出 JumpMoving、IsFalling、IsMovingOnGround，检查寻路、语音和空中信标。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = e =>
                {
                    e.SetMap(MapBys);
                    e.SetPlayer(5000, 0, 0);
                    var goal = V(20000, 0, 0);
                    e.ExpectPath("初始", V(5000, 0, 0), goal, V(0, 0, 0), goal);
                    e.StartFollowTo("落地测试", goal, e.NewOwner("A", "A"));
                    e.Tick();
                    run(e);
                    e.Stop();
                },
                Check = e =>
                {
                    var r = e.Result;
                    e.CheckEqual("空中信标仍更新", true, r.BeaconCalls.Any(b => b.Method == "Update" && b.TimeMs == 10200));
                    e.CheckEqual("换层重算次数", replanAt == 0 ? 0 : 1, r.Routes.Count(x => x.Reason == "换层重算"));
                    e.CheckEqual("重算时刻", replanAt, r.Routes.FirstOrDefault(x => x.Reason == "换层重算")?.TimeMs ?? 0L);
                    e.CheckEqual("换层提示", replanAt == 0 ? 0 : 1, r.Speech.Count(x => x.Text == "换了一层，重新找路"));
                    e.CheckEqual("主动重询", manual ? 1 : 0, r.Routes.Count(x => x.Reason == "玩家主动重询"));
                    e.CheckEqual("总寻路次数", replanAt != 0 || manual ? 2 : 1, r.PathCalls.Count);
                }
            });
        }

        Add(15, "起跳标记先于下落，跳高六米后落回原地", e =>
        {
            Sample(e, 10200, 600, jump: true);
            Sample(e, 10400, 520, falling: true);
            Sample(e, 10600, 0);
            Sample(e, 11200, 0);
        });
        Add(16, "直接跌落，落地不足半秒不能重算，满半秒重算", e =>
        {
            Sample(e, 10200, -600, falling: true);
            Sample(e, 10400, -1100);
            Sample(e, 10699, -1100);
            ExpectReplan(e, -1100);
            Sample(e, 10900, -1100);
        }, 10900);
        Add(17, "再次起跳打断上次落地计时", e =>
        {
            Sample(e, 10200, 600, jump: true);
            Sample(e, 10400, 550);
            Sample(e, 10800, 800, jump: true);
            Sample(e, 11000, 550);
            Sample(e, 11200, 550);
            ExpectReplan(e, 550);
            Sample(e, 11500, 550);
        }, 11500);
        Add(18, "离地期间主动重询仍执行", e =>
        {
            Sample(e, 10200, 600, falling: true);
            ExpectReplan(e, 600);
            e.RequestRepath();
            Sample(e, 10400, 600, falling: true);
        }, manual: true);
        Add(19, "短暂失去地面状态不能计为落地", e =>
        {
            Sample(e, 10200, 600, falling: true);
            Sample(e, 10400, 600);
            Sample(e, 10600, 600, unknown: true);
            Sample(e, 10800, 600);
            Sample(e, 11000, 600);
            ExpectReplan(e, 600);
            Sample(e, 11300, 600);
        }, 11300);
        Add(20, "长时间离地且横向偏移超过十八米，回到原路不补算", e =>
        {
            Sample(e, 10200, 800, falling: true, y: 2200);
            Sample(e, 14000, 600, falling: true, y: 2200);
            Sample(e, 14200, 0);
            Sample(e, 14800, 0);
        });
        Add(21, "角色暂时消失，恢复后重新确认落地", e =>
        {
            Sample(e, 10200, 600, falling: true);
            Sample(e, 10400, 600);
            e.SetPawnMissing(true, false);
            Sample(e, 10600, 600);
            e.SetPawnMissing(false, false);
            Sample(e, 11000, 600);
            ExpectReplan(e, 600);
            Sample(e, 11500, 600);
        }, 11500);
        Add(22, "移动组件长期不可读时不永久禁用换层", e =>
        {
            Sample(e, 10200, 600, falling: true);
            e.PawnObject.CharacterMovement.IsDestroyed = true;
            Sample(e, 10400, 600);
            ExpectReplan(e, 600);
            Sample(e, 11200, 600);
        }, 11200);
    }

    static void Sample(ReplayEngine e, int ms, float z, bool jump = false, bool falling = false,
        bool unknown = false, float y = 0)
    {
        e.PawnObject.Jumping = jump;
        e.PawnObject.CharacterMovement.Falling = falling;
        e.PawnObject.CharacterMovement.OnGround = !falling && !unknown;
        e.SetTime(ms);
        e.SetPlayer(5000, y, z);
        e.Tick();
    }

    static void ExpectReplan(ReplayEngine e, float z)
    {
        var start = V(5000, 0, z);
        var goal = V(20000, 0, 0);
        e.ExpectPath("再次寻路", start, goal, start, goal);
    }
}
