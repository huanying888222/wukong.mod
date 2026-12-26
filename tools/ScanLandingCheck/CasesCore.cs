using UnrealEngine.Engine;
using UnrealEngine.Runtime;

namespace WkAccess.ScanLandingCheck;

public static partial class Program
{
    static void DefineCoreCases()
    {
        Cases.Add(new CaseDef { Id = "K01", Title = "身份例外矩阵只认地图+来源+交互编号", Body = K01 });
        Cases.Add(new CaseDef { Id = "K02", Title = "建筑扫描落点：近侧环形站立空间", Body = K02 });
        Cases.Add(new CaseDef { Id = "K03", Title = "怪物扫描落点：角色体积间距与精确朝向", Body = K03 });
        Cases.Add(new CaseDef { Id = "K04", Title = "交互物扫描落点：锚点、距离与正面锥", Body = K04 });
        Cases.Add(new CaseDef { Id = "K05", Title = "站立核验拒绝无地面落点", Body = K05 });
        Cases.Add(new CaseDef { Id = "K06", Title = "身份在装锁时固化，不被后来的交互状态改写", Body = K06 });
        Cases.Add(new CaseDef { Id = "K07", Title = "真实新执行段：一次移动、精确到达、清锁清导航", WiredOnly = false, Body = K07 });
        Cases.Add(new CaseDef { Id = "K08", Title = "真实预检：无可站立点拒绝且不调用旧兜底", Body = K08 });
    }

    static async Task K01(CheckContext c)
    {
        var tests = new (int map, ScanLockOrigin origin, int? uid, bool expect, string expectWord)[]
        {
            (25, ScanLockOrigin.Interact, 2888, true, "独角仙"),
            (98, ScanLockOrigin.Enemy, 9809, true, "蟋蟀"),
            (98, ScanLockOrigin.Interact, 9809, true, "蟋蟀"),
            (25, ScanLockOrigin.Enemy, 2888, false, ""),
            (25, ScanLockOrigin.Building, 2888, false, ""),
            (10, ScanLockOrigin.Interact, 2888, false, ""),
            (98, ScanLockOrigin.Enemy, 999, false, ""),
            (98, ScanLockOrigin.Building, 9809, false, ""),
            (98, ScanLockOrigin.Interact, 2888, false, ""),
            (25, ScanLockOrigin.Interact, null, false, ""),
            (98, ScanLockOrigin.Interact, 0, false, ""),
        };
        int pass = 0;
        foreach (var t in tests)
        {
            TestState.BeginScenario();
            WkAccess.ScanLandingCheck.GameStateTest.Set($"test://map{t.map}", t.map, t.map);
            var a = NewTarget(false, new FVector(0, 0, 90));
            if (t.uid.HasValue) WithInteract(a, t.uid.Value);
            var token = ScanLockIdentity.Capture(t.origin, "同名目标", a);
            bool got = token.IsVerifiedBackException(out var label);
            c.Check($"map{t.map}/{t.origin}/{t.uid?.ToString() ?? "无号"} 判定", got == t.expect);
            if (got) c.Check($"map{t.map}/{t.origin} 例外标签", label.Contains(t.expectWord));
            if (got == t.expect) pass++;
        }
        c.Eq("例外矩阵全数符合", pass, tests.Length);
    }

    static async Task K02(CheckContext c)
    {
        TestState.BeginScenario();
        var target = NewTarget(false, new FVector(0, 0, 90));
        bool found = ScanTeleportLanding.TryFind(TestState.Pawn!, target, ScanLockOrigin.Building, target.GetActorLocation(),
            out var stand, out var facing);
        c.Check("建筑找到站立点", found);
        c.Near("建筑近侧候选 X", stand.X, 100, 4);
        c.Near("建筑候选 Y 在正向来向", stand.Y, 0, 2);
        c.Near("建筑站立高度含胶囊余量", stand.Z, 95, 3);
        c.Check("朝向点有限", ScanLandingGeometry.Finite(facing));
        await Task.CompletedTask;
    }

    static async Task K03(CheckContext c)
    {
        TestState.BeginScenario();
        var target = NewTarget(true, new FVector(0, 0, 90));
        bool found = ScanTeleportLanding.TryFind(TestState.Pawn!, target, ScanLockOrigin.Enemy, target.GetActorLocation(),
            out var stand, out var facing);
        c.Check("怪物找到站立点", found);
        c.Near("怪物最小环 X", stand.X, 200, 5);
        double dx = stand.X - target.GetActorLocation().X, dy = stand.Y - target.GetActorLocation().Y;
        c.Check("怪物体积安全间距", Math.Sqrt(dx * dx + dy * dy) >= 34 + 40 + 25 - 0.5, $"dist={Math.Sqrt(dx * dx + dy * dy):F1}");
        c.Check("怪物朝向点是目标身体", Math.Abs(facing.X) < 0.1 && Math.Abs(facing.Y) < 0.1);
        await Task.CompletedTask;
    }

    static async Task K04(CheckContext c)
    {
        TestState.BeginScenario();
        var target = NewTarget(false, new FVector(0, 0, 90));
        WithInteract(target, 999, range: 200, angle: 120, activable: 500);
        bool found = ScanTeleportLanding.TryFind(TestState.Pawn!, target, ScanLockOrigin.Interact, target.GetActorLocation(),
            out var stand, out var facing);
        c.Check("交互物找到站立点", found);
        c.Near("交互第一环半径按0.45×R", stand.X, 90, 4);
        c.Check("交互点朝向锚点在正前", facing.X == 0 && facing.Y == 0);
        double d3 = ScanLandingGeometry.Distance(stand.X - facing.X, stand.Y - facing.Y, stand.Z - facing.Z);
        c.Check("交互距离不超过配置200", d3 <= 200.0, $"3D={d3:F2}");
        await Task.CompletedTask;
    }

    static async Task K05(CheckContext c)
    {
        TestState.BeginScenario();
        c.Check("完整地面可站", ScanTeleportLanding.ClearStanding(TestState.Pawn!, TestState.Pawn!.GetActorLocation()));
        TestState.GroundAt = (x, y) => null;
        c.Check("无地面不可站", !ScanTeleportLanding.ClearStanding(TestState.Pawn!, TestState.Pawn!.GetActorLocation()));
        await Task.CompletedTask;
    }

    static async Task K06(CheckContext c)
    {
        TestState.BeginScenario();
        GameStateTest.Set("test://map98", 98, 98);
        var a = NewTarget(false, new FVector(0, 0, 90));
        var d = WithInteract(a, 9809);
        var token = ScanLockIdentity.Capture(ScanLockOrigin.Interact, "先有号的实体", a);
        c.Check("装锁时读到真有号", token.HasInteractiveUnitId && token.InteractiveUnitId == 9809);
        c.Check("装锁时可按三要素识别", token.IsVerifiedBackException(out _));
        d.InteractiveUnitID = 2888;
        c.Check("旧身份快照未被改写", token.InteractiveUnitId == 9809 && token.MapId == 98);
        await Task.CompletedTask;
    }

    static async Task K07(CheckContext c)
    {
        TestState.BeginScenario();
        var target = NewTarget(true, new FVector(0, 0, 90));
        EnvironmentScanner.LastSpokenEnemy = new ScanTarget { Name = "普通小妖", Actor = target, Position = target.GetActorLocation() };
        c.Check("真实装槽方法装上怪物锁", NavMenu.TestLockEnemy());
        var pending = NavMenu.TestEnemyLock!;
        int before = TestState.Speeches().Count;
        var r = ScanTeleport.TryStart(pending, true, 0, 0, 90, false);
        c.Eq("直接进入新执行段", r, ScanTeleportDisposition.NewFlowStarted);
        var sp = await AwaitTerminal(before);
        c.Check("输出到达", sp.Any(s => s.Contains("已到达普通小妖")), JoinedSpeeches(before));
        c.Eq("只移动一次", TestState.Moves().Count, 1);
        c.Eq("成功后原怪物槽清空", NavMenu.TestEnemyLock, null);
        c.Check("成功后旧导航归属清空", RouteFollowerTest.ActiveOwner == null);
        c.Check("未走旧开始入口", !TestState.Logs().Any(l => l.Text.StartsWith("[传送] 操作#") && l.Text.Contains("开始")));
        c.Obs($"moves={string.Join(",", MoveTriples())}; speech={JoinedSpeeches()}");
    }

    static async Task K08(CheckContext c)
    {
        TestState.BeginScenario();
        var target = NewTarget(true, new FVector(0, 0, 90));
        EnvironmentScanner.LastSpokenEnemy = new ScanTarget { Name = "无地面小妖", Actor = target, Position = target.GetActorLocation() };
        NavMenu.TestLockEnemy();
        var pending = NavMenu.TestEnemyLock!;
        RouteFollowerTest.ActiveOwner = pending;
        TestState.GroundAt = (x, y) => null;
        int before = TestState.Speeches().Count;
        var r = ScanTeleport.TryStart(pending, true, 0, 0, 90, false);
        c.Eq("落点失败直接拒绝", r, ScanTeleportDisposition.Rejected);
        c.Check("落点失败有准确播报", JoinedSpeeches(before).Contains("目标附近没有可站立的位置。"), JoinedSpeeches(before));
        c.Eq("拒绝前未移动", TestState.Moves().Count, 0);
        c.Eq("未调用预载", TestState.PreloadArm, 0);
        c.Check("未调用旧TeleportHelper开始入口", !TestState.Logs().Any(l => l.Text.StartsWith("[传送] 操作#") && l.Text.Contains("开始")));
        c.Check("失败保留原锁", ReferenceEquals(NavMenu.TestEnemyLock, pending));
        c.Check("失败保留原导航", ReferenceEquals(RouteFollowerTest.ActiveOwner, pending));
        await Task.CompletedTask;
    }
}
