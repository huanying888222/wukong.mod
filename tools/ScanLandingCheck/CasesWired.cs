#if WIRED
using UnrealEngine.Engine;
using UnrealEngine.Runtime;

namespace WkAccess.ScanLandingCheck;

public static partial class Program
{
    static void DefineWiredCases()
    {
        void Add(string id, string title, Func<CheckContext,Task> body, bool wi = true)
            => Cases.Add(new CaseDef { Id = id, Title = title, Body = body, WiredOnly = wi });
        Add("T01", "无锁定键盘直传不发、不移动、不预载", T01);
        Add("T02", "键盘：普通怪物扫描新算法成功", c => NewSuccess(c, ScanLockOrigin.Enemy, false));
        Add("T03", "键盘：建筑扫描新算法成功", c => NewSuccess(c, ScanLockOrigin.Building, false));
        Add("T04", "键盘：交互物扫描新算法成功", c => NewSuccess(c, ScanLockOrigin.Interact, false));
        Add("T05", "手柄：普通怪物扫描新算法成功", c => NewSuccess(c, ScanLockOrigin.Enemy, true));
        Add("T06", "手柄：建筑扫描新算法成功", c => NewSuccess(c, ScanLockOrigin.Building, true));
        Add("T07", "手柄：交互物扫描新算法成功", c => NewSuccess(c, ScanLockOrigin.Interact, true));
        Add("T08", "键盘：独角仙取珠点交互2888走原流程", c => ExceptionFlow(c, ScanLockOrigin.Interact, false, 25, 2888));
        Add("T09", "手柄：独角仙取珠点交互2888走原流程", c => ExceptionFlow(c, ScanLockOrigin.Interact, true, 25, 2888));
        Add("T10", "键盘：蟋蟀怪物扫描9809走原流程", c => ExceptionFlow(c, ScanLockOrigin.Enemy, false, 98, 9809));
        Add("T11", "手柄：蟋蟀怪物扫描9809走原流程", c => ExceptionFlow(c, ScanLockOrigin.Enemy, true, 98, 9809));
        Add("T12", "键盘：蟋蟀交互物扫描9809走原流程", c => ExceptionFlow(c, ScanLockOrigin.Interact, false, 98, 9809));
        Add("T13", "手柄：蟋蟀交互物扫描9809走原流程", c => ExceptionFlow(c, ScanLockOrigin.Interact, true, 98, 9809));
        Add("T14", "键盘：蟋蟀怪物强锁9809走原流程", c => ExceptionFlow(c, ScanLockOrigin.Enemy, false, 98, 9809, force: true));
        Add("T15", "键盘：强锁普通怪物也进入新算法", c => NewSuccess(c, ScanLockOrigin.Enemy, false, force: true, name: "强锁普通怪"));
        Add("T16", "反例：98号图同名邻近普通怪009不例外", c => NewSuccess(c, ScanLockOrigin.Enemy, false, mapId: 98, uid: 999, name: "蟋蟀击杀点"));
        Add("T17", "反例：同号9809不同地图不例外", c => NewSuccess(c, ScanLockOrigin.Enemy, false, mapId: 10, uid: 9809, name: "蟋蟀击杀点"));
        Add("T18", "反例：地图25怪物来源2888不例外", c => NewSuccess(c, ScanLockOrigin.Enemy, false, mapId: 25, uid: 2888, name: "独角仙"));
        Add("T19", "反例：仅落地后出现9809不能补认例外", T19);
        Add("T20", "同一交互槽：概览换主动扫描后按新来源走新算法", T20);
        Add("T21", "同一交互槽：主动扫描换概览后按概览走原流程", T21);
        Add("T22", "锁定后继续浏览别的目标不改变传送对象", T22);
        Add("T23", "手柄确认前换锁：旧确认取消、不移向新目标", T23);
        Add("T24", "确认前同槽实体被自愈换壳：拒绝", T24);
        Add("T25", "确认前世界变化：拒绝", T25);
        Add("T26", "确认前角色变化：拒绝", T26);
        Add("T27", "确认前地图变化：拒绝", T27);
        Add("T28", "手柄确认取消：不移动、保留锁和导航", T28);
        Add("T29", "新落点无站立位置：明确失败、不自动旧兜底", T29);
        Add("T30", "首选环被障碍占据：改选下一合法朝向并成功", T30);
        Add("T31", "移动后未到预期：只回原位一次，不向目标补传", T31);
        Add("T32", "到达延时后滑落：不报成功、不清导航锁", T32);
        Add("T33", "预载等待中目标移动：移动前复核拒绝且不移动", T33);
        Add("T34", "目标位移超20cm：只重算落点一次并成功", T34);
        Add("T35", "重算后目标又移动：拒绝，不再追算或移动", T35);
        Add("T36", "对象概览普通传送保留原算法成功", c => OverviewFlow(c, false));
        Add("T37", "F2章节站点确认保留原传送流程", T37);
        Add("T38", "F2锁定剧情站键盘直传仍走原站点流程", T38);
        Add("T39", "反例：25号交互同名不同号999不例外", c => NewSuccess(c, ScanLockOrigin.Interact, false, mapId: 25, uid: 999, name: "独角仙"));
        Add("T40", "反例：98号建筑来源9809不例外", c => NewSuccess(c, ScanLockOrigin.Building, false, mapId: 98, uid: 9809, name: "蟋蟀击杀点"));
        Add("T41", "反例：同号9809在25号图不例外", c => NewSuccess(c, ScanLockOrigin.Interact, false, mapId: 25, uid: 9809, name: "蟋蟀击杀点"));
        Add("T42", "反例：25号图交互2888同号但缺号读取不例外", c => NewSuccess(c, ScanLockOrigin.Interact, false, mapId: 25, uid: null, name: "独角仙", forceInteractData: true));
        Add("T44", "装锁时世界缺失不能绕回旧流程", c => MissingIdentity(c, true));
        Add("T45", "装锁时角色缺失不能绕回旧流程", c => MissingIdentity(c, false));
        Add("T43", "例外在无地面新落点环境下仍直接走原流程", c => ExceptionFlow(c, ScanLockOrigin.Interact, false, 25, 2888, noGround: true));
    }

    static void SetMap(int mapId) => GameStateTest.Set($"test://map{mapId}", mapId, mapId);

    static bool LockActive(ScanLockOrigin origin, AActor actor, string name)
    {
        var p = actor.GetActorLocation();
        var t = new ScanTarget { Name = name, Actor = actor, Position = p };
        switch (origin)
        {
            case ScanLockOrigin.Enemy: EnvironmentScanner.LastSpokenEnemy = t; return NavMenu.TestLockEnemy();
            case ScanLockOrigin.Building: EnvironmentScanner.LastSpokenBuilding = t; return NavMenu.TestLockBuilding();
            default: EnvironmentScanner.LastSpokenInteract = t; return NavMenu.TestLockInteract();
        }
    }

    static NavMenu.NavPoint? LockOf(ScanLockOrigin origin)
        => origin == ScanLockOrigin.Enemy ? NavMenu.TestEnemyLock
            : origin == ScanLockOrigin.Building ? NavMenu.TestLandmarkLock : NavMenu.TestInteractLock;

    static void RequestGamepad(ScanLockOrigin origin)
    {
        if (origin == ScanLockOrigin.Enemy) NavMenu.OnEnemyTeleportRequest();
        else if (origin == ScanLockOrigin.Building) NavMenu.OnLandmarkTeleportRequest();
        else NavMenu.OnInteractTeleportRequest();
    }

    static async Task NewSuccess(CheckContext c, ScanLockOrigin origin, bool gamepad, int mapId = 10,
        int? uid = null, string name = "普通目标", bool force = false, bool forceInteractData = false)
    {
        TestState.BeginScenario();
        SetMap(mapId);
        var target = NewTarget(origin == ScanLockOrigin.Enemy, new FVector(0, 0, 90));
        if (origin == ScanLockOrigin.Interact || uid.HasValue || forceInteractData)
            WithInteract(target, uid ?? 999, range: 200, angle: 120, activable: 500);
        bool locked;
        if (force)
        {
            EnvironmentScanner.LastSpokenEnemy = new ScanTarget { Name = name, Actor = target, Position = target.GetActorLocation() };
            locked = NavMenu.ForceLockEnemy(false);
        }
        else locked = LockActive(origin, target, name);
        c.Check("主动扫描装锁成功", locked);
        var pending = LockOf(origin);
        c.Check("锁槽已有对应对象", pending != null);
        if (pending == null) return;
        c.Check("锁来源在装锁时记录", pending.ScanOrigin != null && pending.ScanOrigin.Origin == origin);
        c.Check("装锁已启动旧导航", ReferenceEquals(RouteFollowerTest.ActiveOwner, pending));

        int start = TestState.Speeches().Count;
        if (gamepad)
        {
            RequestGamepad(origin);
            c.Eq("手柄询问进入确认框", NavMenu.CurrentMode, NavMenu.Mode.TeleportConfirm);
            NavMenu.OnTeleportConfirm();
        }
        else NavMenu.OnCurrentLockTeleportRequest();
        var speech = await AwaitTerminal(start);
        string sp = string.Join(" | ", speech);
        c.Check("到达反馈只报到达", speech.Any(s => s.Contains("已到达" + name)), sp);
        c.Check("没有失败播报", !speech.Any(s => s.Contains("失败") || s.Contains("已取消")), sp);
        bool preloaded = origin != ScanLockOrigin.Enemy || uid.HasValue || forceInteractData;
        c.Eq("预载调用次数沿用原判据", TestState.PreloadArm, preloaded ? 1 : 0);
        c.Eq("成功释放预载", TestState.PreloadRelease, preloaded ? 1 : 0);
        var moves = TestState.Moves();
        c.Eq("新算法只移动一次", moves.Count, 1);
        if (moves.Count > 0)
        {
            var m = moves[0].Target;
            bool hasInteraction = origin != ScanLockOrigin.Enemy && (uid.HasValue || forceInteractData || origin == ScanLockOrigin.Interact);
            float expectX = origin == ScanLockOrigin.Enemy ? 200f : hasInteraction ? 90f : 100f;
            c.Near("落点 X 在协作版第一合法环", m.X, expectX, 6);
            c.Near("落点 Y 沿来向/正前", m.Y, 0, 4);
            c.Near("落点 Z 含胶囊站立余量", m.Z, 95, 3);
            c.Check("移动使用合并变换的强制更新参数", moves[0].ForceUpdate);
            double finalDx = TestState.Pawn!.GetActorLocation().X - m.X, finalDy = TestState.Pawn.GetActorLocation().Y - m.Y;
            c.Check("角色最终在实际落点30cm内", Math.Sqrt(finalDx * finalDx + finalDy * finalDy) <= 30);
        }
        var logs = TestState.Logs();
        c.Check("日志出现真实扫描直传执行", HasLog("[扫描直传] 操作#"));
        c.Check("新算法未调用旧TeleportHelper开始入口", !logs.Any(l => l.Text.StartsWith("[传送] 操作#") && l.Text.Contains("开始")));
        c.Check("普通目标未误判为背部例外", !HasLog("转我方原流程"));
        c.Check("到达后转向规划朝向点", TestState.Facings().Count > 0 && Math.Abs(Math.Abs(TestState.Facings()[^1]) - 180) <= 1.5, $"faces={string.Join(",", TestState.Facings())}");
        c.Eq("成功清理原锁槽", LockOf(origin), null);
        c.Check("成功清理原导航归属", RouteFollowerTest.ActiveOwner == null);
        c.Eq("成功退出确认态", NavMenu.CurrentMode, NavMenu.Mode.Idle);
        c.Obs($"name={name}; map={mapId}; moves={string.Join(",", MoveTriples())}; preload={TestState.PreloadArm}/{TestState.PreloadRelease}; speech={string.Join(" | ", TestState.Speeches().Select(s => s.Text))}");
    }

    static async Task ExceptionFlow(CheckContext c, ScanLockOrigin origin, bool gamepad, int mapId, int uid,
        bool force = false, bool noGround = false)
    {
        TestState.BeginScenario();
        SetMap(mapId);
        var target = NewTarget(origin == ScanLockOrigin.Enemy, new FVector(0, 0, 90));
        WithInteract(target, uid, range: 200, angle: 120, activable: 500);
        bool locked;
        if (force)
        {
            EnvironmentScanner.LastSpokenEnemy = new ScanTarget { Name = "蟋蟀击杀点", Actor = target, Position = target.GetActorLocation() };
            locked = NavMenu.ForceLockEnemy(false);
        }
        else locked = LockActive(origin, target, "背部例外目标");
        c.Check("例外目标也真实装锁并记来源", locked && LockOf(origin)?.ScanOrigin != null);
        if (noGround) TestState.GroundAt = (x, y) => null;
        int start = TestState.Speeches().Count;
        if (gamepad)
        {
            RequestGamepad(origin);
            c.Eq("手柄询问进入确认框", NavMenu.CurrentMode, NavMenu.Mode.TeleportConfirm);
            NavMenu.OnTeleportConfirm();
        }
        else NavMenu.OnCurrentLockTeleportRequest();
        var speech = await AwaitTerminal(start);
        c.Check("原流程完成并报到达", speech.Any(s => s.Contains("已到达")), string.Join(" | ", speech));
        c.Check("命中对应背部例外并转原流程", HasLog("转我方原流程") && HasLog(mapId == 25 ? "地图25/交互物2888" : "地图98/怪物或交互物9809"));
        c.Check("例外先于新落点：没有进入新执行段", !HasLog("[扫描直传] 操作#"));
        c.Check("例外确实进入旧TeleportHelper", TestState.Logs().Any(l => l.Text.StartsWith("[传送] 操作#") && l.Text.Contains("开始")));
        c.Eq("例外保留原预载", TestState.PreloadArm, 1);
        c.Eq("例外成功释放原预载", TestState.PreloadRelease, 1);
        c.Check("原流程发生移动", TestState.Moves().Count >= 1);
        c.Eq("例外成功后清原锁槽", LockOf(origin), null);
        c.Check("例外成功后清原导航", RouteFollowerTest.ActiveOwner == null);
        c.Obs($"origin={origin}; force={force}; map={mapId}; uid={uid}; noGround={noGround}; moves={string.Join(",", MoveTriples())}; speech={string.Join(" | ", TestState.Speeches().Select(s => s.Text))}");
    }

    static async Task T01(CheckContext c)
    {
        TestState.BeginScenario();
        // 浏览指针有内容 ≠ 已锁定：只扫描、尚未装槽。
        var browsed = NewTarget(false, new FVector(0, 0, 90)); WithInteract(browsed, 999);
        EnvironmentScanner.LastSpokenInteract = new ScanTarget { Name = "仅浏览未锁", Actor = browsed, Position = browsed.GetActorLocation() };
        int start = TestState.Speeches().Count;
        NavMenu.OnCurrentLockTeleportRequest();
        await Task.Delay(80);
        c.Check("无锁有明确提醒", JoinedSpeeches(start).Contains("没有锁定的目标"), JoinedSpeeches(start));
        c.Eq("无锁不移动", TestState.Moves().Count, 0);
        c.Eq("无锁不调用预载", TestState.PreloadArm, 0);
        c.Check("无锁不进入新执行段", !HasLog("[扫描直传] 操作#"));
        NavMenu.OnEnemyTeleportRequest(); NavMenu.OnInteractTeleportRequest(); NavMenu.OnLandmarkTeleportRequest();
        c.Eq("无锁手柄询问不进入确认", NavMenu.CurrentMode, NavMenu.Mode.Idle);
        await Task.CompletedTask;
    }

    static async Task T19(CheckContext c)
    {
        TestState.BeginScenario(); SetMap(98);
        var target = NewTarget(false, new FVector(0, 0, 90));
        var data = WithInteract(target, 0, 200, 120, 500);
        c.Check("装锁时确实还没有9809", LockActive(ScanLockOrigin.Interact, target, "落地后才有号的交互物"));
        c.Check("装锁快照未读得9809", NavMenu.TestInteractLock!.ScanOrigin!.InteractiveUnitId == 0);
        TestState.MoveHandler = (actor, pos, index) =>
        {
            actor.ApplyLocation(pos);
            if (index == 1) data.InteractiveUnitID = 9809;
        };
        int start = TestState.Speeches().Count;
        NavMenu.OnCurrentLockTeleportRequest();
        var speech = await AwaitTerminal(start);
        c.Check("新算法确实开始执行", HasLog("[扫描直传] 操作#"));
        c.Check("没有拿落地后的9809认作原流程例外", !HasLog("转我方原流程"));
        c.Check("没有进入旧TeleportHelper", !TestState.Logs().Any(l => l.Text.StartsWith("[传送] 操作#") && l.Text.Contains("开始")));
        c.Check("落地后身份变化不能确认成功", speech.Any(s => s.Contains("目标交互身份已经变化")), string.Join(" | ", speech));
        c.Check("未误报到达", !speech.Any(s => s.Contains("已到达")));
        c.Check("不冒充成功，不清锁", NavMenu.TestInteractLock != null);
        c.Eq("新旧路径只发生新段那一次落点移动", TestState.Moves().Count, 1);
        c.Obs("uid at lock=0; uid after move=9809; speech=" + string.Join(" | ", speech));
    }

    static async Task T20(CheckContext c)
    {
        TestState.BeginScenario(); SetMap(10);
        var oldActor = NewTarget(false, new FVector(0, 0, 90)); WithInteract(oldActor, 111);
        c.Check("概览先锁交互槽", NavMenu.TryLockInteractPoint("概览旧目标", 0, 0, 90, oldActor));
        c.Check("概览锁不带主动扫描身份", NavMenu.TestInteractLock!.ScanOrigin == null);
        var active = NewTarget(false, new FVector(0, 0, 90)); WithInteract(active, 999);
        c.Check("主动扫描替换同一交互槽", LockActive(ScanLockOrigin.Interact, active, "主动新目标"));
        c.Check("替换后来源是本次主动扫描", NavMenu.TestInteractLock!.ScanOrigin?.Origin == ScanLockOrigin.Interact && ReferenceEquals(NavMenu.TestInteractLock.ScanOrigin.Actor, active));
        int start = TestState.Speeches().Count;
        NavMenu.OnCurrentLockTeleportRequest();
        var speech = await AwaitTerminal(start);
        c.Check("替换后的本次来源走新算法并到达", speech.Any(s => s.Contains("已到达主动新目标")) && HasLog("[扫描直传] 操作#"), string.Join(" | ", speech));
        c.Eq("概览旧目标没有被当成本次目标移动", TestState.Moves().Count, 1);
        c.Check("新算法成功清的是当前主动锁", NavMenu.TestInteractLock == null);
        c.Obs("moves=" + string.Join(",", MoveTriples()));
    }

    static async Task T21(CheckContext c)
    {
        TestState.BeginScenario(); SetMap(10);
        var active = NewTarget(false, new FVector(0, 0, 90)); WithInteract(active, 999);
        c.Check("主动扫描先锁", LockActive(ScanLockOrigin.Interact, active, "主动旧目标"));
        c.Check("主动锁有身份", NavMenu.TestInteractLock!.ScanOrigin?.Origin == ScanLockOrigin.Interact);
        var overview = NewTarget(false, new FVector(0, 0, 90)); WithInteract(overview, 999);
        c.Check("概览替换同一交互槽", NavMenu.TryLockInteractPoint("概览新目标", 0, 0, 90, overview));
        c.Check("替换后旧主动来源没有留在新概览锁上", NavMenu.TestInteractLock!.ScanOrigin == null);
        int start = TestState.Speeches().Count;
        NavMenu.OnCurrentLockTeleportRequest();
        var speech = await AwaitTerminal(start);
        c.Check("概览新目标走原算法到达", speech.Any(s => s.Contains("已到达概览新目标")), string.Join(" | ", speech));
        c.Check("新算法未串入概览", !HasLog("[扫描直传] 操作#"));
        c.Check("旧TeleportHelper接受本次概览", TestState.Logs().Any(l => l.Text.StartsWith("[传送] 操作#") && l.Text.Contains("开始")));
        c.Eq("概览成功清当前锁", NavMenu.TestInteractLock, null);
        c.Obs("moves=" + string.Join(",", MoveTriples()));
    }

    static async Task T22(CheckContext c)
    {
        TestState.BeginScenario(); SetMap(10);
        var a = NewTarget(false, new FVector(0, 0, 90)); WithInteract(a, 999);
        c.Check("锁定交互A", LockActive(ScanLockOrigin.Interact, a, "锁定交互A"));
        var pending = NavMenu.TestInteractLock!;
        var b = NewTarget(false, new FVector(1500, 0, 90)); WithInteract(b, 999);
        EnvironmentScanner.LastSpokenInteract = new ScanTarget { Name = "后来浏览的B", Actor = b, Position = b.GetActorLocation() };
        int start = TestState.Speeches().Count;
        NavMenu.OnCurrentLockTeleportRequest();
        var speech = await AwaitTerminal(start);
        c.Check("仍向已锁A传送并报A", speech.Any(s => s.Contains("已到达锁定交互A")), string.Join(" | ", speech));
        var moves = TestState.Moves();
        c.Eq("只移动一次", moves.Count, 1);
        if (moves.Count > 0)
        {
            c.Check("落点在已锁A附近，不在后来浏览B附近", Math.Abs(moves[0].Target.X - 90) < 10 && Math.Abs(moves[0].Target.X - 1590) > 1000, $"target={moves[0].Target}");
        }
        c.Check("实际目标快照仍是A", ReferenceEquals(pending.Actor, a));
        c.Obs("browseB=(1500,0,90); move=" + string.Join(",", MoveTriples()));
    }

    static async Task T23(CheckContext c)
    {
        TestState.BeginScenario(); SetMap(10);
        var a = NewTarget(true, new FVector(0, 0, 90));
        c.Check("锁定A", LockActive(ScanLockOrigin.Enemy, a, "旧确认A"));
        NavMenu.OnEnemyTeleportRequest();
        c.Eq("进入确认", NavMenu.CurrentMode, NavMenu.Mode.TeleportConfirm);
        var b = NewTarget(true, new FVector(0, 0, 90));
        EnvironmentScanner.LastSpokenEnemy = new ScanTarget { Name = "新目标B", Actor = b, Position = b.GetActorLocation() };
        c.Check("确认前换锁到B", NavMenu.TestLockEnemy());
        var lockB = NavMenu.TestEnemyLock!;
        int start = TestState.Speeches().Count;
        NavMenu.OnTeleportConfirm();
        var speech = await AwaitTerminal(start, 3000);
        c.Check("旧确认明确作废", speech.Any(s => s.Contains("锁定目标已变化，传送已取消")), string.Join(" | ", speech));
        c.Eq("旧确认未移动", TestState.Moves().Count, 0);
        c.Eq("旧确认未预载", TestState.PreloadArm, 0);
        c.Check("新锁B不被旧确认清理", ReferenceEquals(NavMenu.TestEnemyLock, lockB));
        c.Check("新锁B的原导航不被旧确认误停", ReferenceEquals(RouteFollowerTest.ActiveOwner, lockB));
        c.Eq("回空闲态", NavMenu.CurrentMode, NavMenu.Mode.Idle);
    }

    static async Task T24(CheckContext c)
    {
        TestState.BeginScenario(); SetMap(10);
        var a = NewTarget(true, new FVector(0, 0, 90));
        LockActive(ScanLockOrigin.Enemy, a, "自愈前目标");
        NavMenu.OnEnemyTeleportRequest();
        var pending = NavMenu.TestEnemyLock!;
        pending.Actor = NewTarget(true, new FVector(0, 0, 90));
        int start = TestState.Speeches().Count;
        NavMenu.OnTeleportConfirm();
        var speech = await AwaitTerminal(start, 3000);
        c.Check("同锁槽换实体被拒", speech.Any(s => s.Contains("锁定实体已经变化")), string.Join(" | ", speech));
        c.Eq("未移动", TestState.Moves().Count, 0);
        c.Check("原锁对象与导航未被误清", ReferenceEquals(NavMenu.TestEnemyLock, pending) && ReferenceEquals(RouteFollowerTest.ActiveOwner, pending));
    }

    static async Task MissingIdentity(CheckContext c, bool missingWorld)
    {
        TestState.BeginScenario(); SetMap(10);
        var a = NewTarget(true, new FVector(0, 0, 90));
        var world = TestState.World;
        var pawn = TestState.Pawn;
        if (missingWorld) TestState.World = null; else TestState.Pawn = null;
        LockActive(ScanLockOrigin.Enemy, a, "初始化未完成");
        TestState.World = world;
        TestState.Pawn = pawn;
        c.Check("仍为实体扫描锁", NavMenu.TestEnemyLock?.ScanOrigin != null);
        NavMenu.OnEnemyTeleportRequest();
        int start = TestState.Speeches().Count;
        NavMenu.OnTeleportConfirm();
        var speech = await AwaitTerminal(start, 3000);
        c.Check("必须要求重新锁定", speech.Any(line => line.Contains("重新锁定")), string.Join(" | ", speech));
        c.Eq("不预载", TestState.PreloadArm, 0);
        c.Eq("不移动", TestState.Moves().Count, 0);
    }

    static async Task T25(CheckContext c)
    {
        TestState.BeginScenario(); SetMap(10);
        var a = NewTarget(true, new FVector(0, 0, 90)); LockActive(ScanLockOrigin.Enemy, a, "换世界前目标");
        NavMenu.OnEnemyTeleportRequest();
        TestState.World = new UWorld();
        int start = TestState.Speeches().Count; NavMenu.OnTeleportConfirm(); var speech = await AwaitTerminal(start, 3000);
        c.Check("换世界拒绝", speech.Any(s => s.Contains("世界已经变化")), string.Join(" | ", speech));
        c.Eq("换世界不移动", TestState.Moves().Count, 0);
    }

    static async Task T26(CheckContext c)
    {
        TestState.BeginScenario(); SetMap(10);
        var a = NewTarget(true, new FVector(0, 0, 90)); LockActive(ScanLockOrigin.Enemy, a, "换角色前目标");
        NavMenu.OnEnemyTeleportRequest();
        TestState.Pawn = new FakePawn { BaseLocation = new FVector(520, 0, 90) };
        int start = TestState.Speeches().Count; NavMenu.OnTeleportConfirm(); var speech = await AwaitTerminal(start, 3000);
        c.Check("换角色拒绝", speech.Any(s => s.Contains("当前角色已经变化")), string.Join(" | ", speech));
        c.Eq("换角色不移动", TestState.Moves().Count, 0);
    }

    static async Task T27(CheckContext c)
    {
        TestState.BeginScenario(); SetMap(10);
        var a = NewTarget(true, new FVector(0, 0, 90)); LockActive(ScanLockOrigin.Enemy, a, "换图前目标");
        NavMenu.OnEnemyTeleportRequest();
        GameState.CurrentMapName = "test://map25"; GameState.CurrentLevelId = 25;
        int start = TestState.Speeches().Count; NavMenu.OnTeleportConfirm(); var speech = await AwaitTerminal(start, 3000);
        c.Check("换图拒绝", speech.Any(s => s.Contains("地图已经变化")), string.Join(" | ", speech));
        c.Eq("换图不移动", TestState.Moves().Count, 0);
    }

    static async Task T28(CheckContext c)
    {
        TestState.BeginScenario(); SetMap(10);
        var a = NewTarget(true, new FVector(0, 0, 90)); LockActive(ScanLockOrigin.Enemy, a, "取消目标");
        var pending = NavMenu.TestEnemyLock!;
        NavMenu.OnEnemyTeleportRequest(); c.Eq("进入确认", NavMenu.CurrentMode, NavMenu.Mode.TeleportConfirm);
        NavMenu.OnTeleportChoiceSet(false);
        int start = TestState.Speeches().Count;
        NavMenu.OnTeleportConfirm(); var speech = await AwaitTerminal(start, 3000);
        c.Check("确认取消给出已取消", speech.Any(s => s.Contains("已取消")), string.Join(" | ", speech));
        c.Eq("取消不移动", TestState.Moves().Count, 0);
        c.Eq("取消不预载", TestState.PreloadArm, 0);
        c.Check("取消保留原锁", ReferenceEquals(NavMenu.TestEnemyLock, pending));
        c.Check("取消保留原导航", ReferenceEquals(RouteFollowerTest.ActiveOwner, pending));
        c.Eq("取消回空闲", NavMenu.CurrentMode, NavMenu.Mode.Idle);
    }

    static async Task T29(CheckContext c)
    {
        TestState.BeginScenario(); SetMap(10);
        var a = NewTarget(true, new FVector(0, 0, 90)); LockActive(ScanLockOrigin.Enemy, a, "无站立点目标");
        var pending = NavMenu.TestEnemyLock!;
        TestState.GroundAt = (x, y) => null;
        int start = TestState.Speeches().Count;
        NavMenu.OnCurrentLockTeleportRequest(); var speech = await AwaitTerminal(start);
        c.Check("明确报找不到可站立位置", speech.Any(s => s.Contains("目标附近没有可站立的位置。")), string.Join(" | ", speech));
        c.Eq("不移动", TestState.Moves().Count, 0);
        c.Eq("不调用预载", TestState.PreloadArm, 0);
        c.Check("没有旧算法兜底开始", !TestState.Logs().Any(l => l.Text.StartsWith("[传送] 操作#") && l.Text.Contains("开始")));
        c.Check("失败保留锁与导航", ReferenceEquals(NavMenu.TestEnemyLock, pending) && ReferenceEquals(RouteFollowerTest.ActiveOwner, pending));
    }

    static async Task T30(CheckContext c)
    {
        TestState.BeginScenario(); SetMap(10);
        var a = NewTarget(true, new FVector(0, 0, 90)); LockActive(ScanLockOrigin.Enemy, a, "绕障目标");
        TestState.Obstacles.Add((200, 0, 60));
        int start = TestState.Speeches().Count; NavMenu.OnCurrentLockTeleportRequest(); var speech = await AwaitTerminal(start);
        c.Check("绕开被堵首候选后成功到达", speech.Any(s => s.Contains("已到达绕障目标")), string.Join(" | ", speech));
        var moves = TestState.Moves(); c.Eq("成功仍只移动一次", moves.Count, 1);
        if (moves.Count > 0)
        {
            c.Check("没用被占的200,0候选", Math.Abs(moves[0].Target.X - 200) > 10 || Math.Abs(moves[0].Target.Y) > 10, $"target={moves[0].Target}");
            c.Check("改选30度环合法候选", Math.Abs(moves[0].Target.X - 173.2f) < 6 && Math.Abs(moves[0].Target.Y - 100f) < 6, $"target={moves[0].Target}");
        }
        c.Check("成功后清锁", NavMenu.TestEnemyLock == null);
    }

    static async Task T31(CheckContext c)
    {
        TestState.BeginScenario(); SetMap(10);
        var a = NewTarget(true, new FVector(0, 0, 90)); LockActive(ScanLockOrigin.Enemy, a, "移动失败目标");
        var pending = NavMenu.TestEnemyLock!; var before = TestState.Pawn!.GetActorLocation();
        TestState.MoveHandler = (actor, pos, index) =>
        {
            if (index == 1) actor.ApplyLocation(new FVector(pos.X + 50, pos.Y, pos.Z));
            else actor.ApplyLocation(pos);
        };
        int start = TestState.Speeches().Count; NavMenu.OnCurrentLockTeleportRequest(); var speech = await AwaitTerminal(start);
        c.Check("报失败并说明导航保留", speech.Any(s => s.Contains("传送失败，导航保留")), string.Join(" | ", speech));
        var moves = TestState.Moves();
        c.Eq("只允许主动移动一次加回原位一次", moves.Count, 2);
        if (moves.Count == 2)
        {
            c.Check("第二下是回原位而非向目标重踢", Math.Abs(moves[1].Target.X - before.X) < 0.1 && Math.Abs(moves[1].Target.Z - before.Z) < 0.1, $"second={moves[1].Target}");
            c.Check("向目标只尝试过一次", Math.Abs(moves[0].Target.X - moves[1].Target.X) > 200);
        }
        c.Check("最终角色已回原位", Math.Abs(TestState.Pawn!.GetActorLocation().X - before.X) < 0.1);
        c.Check("失败不清锁导航", ReferenceEquals(NavMenu.TestEnemyLock, pending) && ReferenceEquals(RouteFollowerTest.ActiveOwner, pending));
        c.Check("失败没有到达播报", !speech.Any(s => s.Contains("已到达")));
    }

    static async Task T32(CheckContext c)
    {
        TestState.BeginScenario(); SetMap(10);
        var a = NewTarget(true, new FVector(0, 0, 90)); LockActive(ScanLockOrigin.Enemy, a, "延时滑落目标");
        var pending = NavMenu.TestEnemyLock!;
        TestState.MoveHandler = (actor, pos, index) =>
        {
            actor.ApplyLocation(pos);
            if (index == 1 && actor is FakePawn fp)
            {
                fp.DriftWhenTick = Environment.TickCount64 + 120;
                fp.DriftOffset = new FVector(0, 0, -50);
            }
        };
        int start = TestState.Speeches().Count; NavMenu.OnCurrentLockTeleportRequest(); var speech = await AwaitTerminal(start);
        c.Check("延时后位置不合格只报失败", speech.Any(s => s.Contains("传送失败，导航保留")), string.Join(" | ", speech));
        c.Check("绝不报到达", !speech.Any(s => s.Contains("已到达")));
        c.Eq("只主动移动一次，未补传", TestState.Moves().Count, 1);
        c.Check("失败保留锁和导航", ReferenceEquals(NavMenu.TestEnemyLock, pending) && ReferenceEquals(RouteFollowerTest.ActiveOwner, pending));
        c.Check("最终仍在滑落后的位置", TestState.Pawn!.GetActorLocation().Z < 60);
    }

    static async Task T33(CheckContext c)
    {
        TestState.BeginScenario(); SetMap(10);
        var a = NewTarget(false, new FVector(0, 0, 90)); LockActive(ScanLockOrigin.Building, a, "预载等待目标");
        var pending = NavMenu.TestLandmarkLock!;
        int start = TestState.Speeches().Count;
        NavMenu.OnCurrentLockTeleportRequest();
        a.BaseLocation = new FVector(100, 0, 90);
        var speech = await AwaitTerminal(start);
        c.Check("等待后、移动前复核目标已移则拒绝", speech.Any(s => s.Contains("目标位置已变化，请重试。")), string.Join(" | ", speech));
        c.Eq("等待期间移动后不落点", TestState.Moves().Count, 0);
        c.Eq("已发出的原预载调用了一次", TestState.PreloadArm, 1);
        c.Eq("取消时释放预载", TestState.PreloadRelease, 1);
        c.Check("取消不清锁导航", ReferenceEquals(NavMenu.TestLandmarkLock, pending) && ReferenceEquals(RouteFollowerTest.ActiveOwner, pending));
    }

    static async Task T34(CheckContext c)
    {
        TestState.BeginScenario(); SetMap(10);
        // 读序：装锁取名#1、请求取实时坐标#2、TryStart首次判点#3、重读#4触发一次重算、此后#5..#7为50附近。
        var a = new ScriptedActor(new FVector(0, 0, 90), new FVector(0, 0, 90), new FVector(0, 0, 90), new FVector(0, 0, 90), new FVector(0, 50, 90));
        c.Check("装锁成功", LockActive(ScanLockOrigin.Building, a, "小步移动目标"));
        int start = TestState.Speeches().Count; NavMenu.OnCurrentLockTeleportRequest(); var speech = await AwaitTerminal(start);
        c.Check("移动超20cm时重算一次并到达", speech.Any(s => s.Contains("已到达小步移动目标")), string.Join(" | ", speech));
        c.Check("日志确认只重算一次", TestState.Logs().Count(l => l.Text.Contains("只重算落点一次")) == 1);
        c.Eq("成功移动一次", TestState.Moves().Count, 1);
        if (TestState.Moves().Count == 1)
        {
            var m = TestState.Moves()[0].Target;
            c.Check("重算后落点围绕新位置(0,50)", Math.Abs(m.X - 100) < 8 && Math.Abs(m.Y - 40) < 8, $"target={m}");
        }
        c.Obs("moves=" + string.Join(",", MoveTriples()) + "; reads=" + a.Reads + "; recomputeLogs=" + TestState.Logs().Count(l => l.Text.Contains("只重算落点一次")) + "; logs=" + string.Join(" || ", TestState.Logs().Where(l => l.Text.Contains("[扫描直传]")).Select(l => l.Text)));
    }

    static async Task T35(CheckContext c)
    {
        TestState.BeginScenario(); SetMap(10);
        // 读序：#1装锁、#2请求、#3首次判点(0)、#4重读30触发一次重算、#5最新60触发拒绝。
        var a = new ScriptedActor(new FVector(0, 0, 90), new FVector(0, 0, 90), new FVector(0, 0, 90), new FVector(0, 0, 90), new FVector(0, 30, 90), new FVector(0, 60, 90));
        c.Check("装锁成功", LockActive(ScanLockOrigin.Building, a, "持续移动目标"));
        var pending = NavMenu.TestLandmarkLock!;
        int start = TestState.Speeches().Count; NavMenu.OnCurrentLockTeleportRequest(); var speech = await AwaitTerminal(start);
        c.Check("重算一次后再次超20cm则拒绝", speech.Any(s => s.Contains("目标位置已变化，请重试。")), string.Join(" | ", speech));
        c.Eq("最终拒绝不移动", TestState.Moves().Count, 0);
        c.Eq("不调用预载", TestState.PreloadArm, 0);
        c.Check("拒绝保留锁导航", ReferenceEquals(NavMenu.TestLandmarkLock, pending) && ReferenceEquals(RouteFollowerTest.ActiveOwner, pending));
        c.Check("有限重算日志最多一次", TestState.Logs().Count(l => l.Text.Contains("只重算落点一次")) <= 1);
        c.Obs("moves=" + string.Join(",", MoveTriples()) + "; reads=" + a.Reads + "; recomputeLogs=" + TestState.Logs().Count(l => l.Text.Contains("只重算落点一次")) + "; logs=" + string.Join(" || ", TestState.Logs().Where(l => l.Text.Contains("[扫描直传]")).Select(l => l.Text)));
    }

    static async Task OverviewFlow(CheckContext c, bool gamepad)
    {
        TestState.BeginScenario(); SetMap(10);
        var actor = NewTarget(false, new FVector(0, 0, 90)); WithInteract(actor, 999);
        c.Check("真实概览入口锁交互槽", NavMenu.TryLockInteractPoint("概览宝箱", 0, 0, 90, actor));
        c.Check("概览锁无主动扫描身份", NavMenu.TestInteractLock?.ScanOrigin == null);
        int start = TestState.Speeches().Count;
        if (gamepad)
        {
            NavMenu.OnInteractTeleportRequest(); c.Eq("概览手柄询问进确认", NavMenu.CurrentMode, NavMenu.Mode.TeleportConfirm);
            NavMenu.OnTeleportConfirm();
        }
        else NavMenu.OnCurrentLockTeleportRequest();
        var speech = await AwaitTerminal(start);
        c.Check("概览传送成功", speech.Any(s => s.Contains("已到达概览宝箱")), string.Join(" | ", speech));
        c.Check("概览走我方旧TeleportHelper", TestState.Logs().Any(l => l.Text.StartsWith("[传送] 操作#") && l.Text.Contains("开始")));
        c.Check("概览绝不进入扫描新算法", !HasLog("[扫描直传] 操作#"));
        c.Eq("概览照旧调用预载", TestState.PreloadArm, 1);
        c.Eq("概览成功清锁", NavMenu.TestInteractLock, null);
        c.Check("概览成功清导航", RouteFollowerTest.ActiveOwner == null);
    }

    static async Task T37(CheckContext c)
    {
        TestState.BeginScenario(); SetMap(10);
        var st = new StoryData.StoryStation { Name = "F2测试剧情站", Pos = new FVector(0, 0, 90) };
        StoryData.NextResolve = new StoryData.StationResolve { Pos = new FVector(0, 0, 90), Actor = null };
        NavMenu.TestPrepareStoryMenu(st);
        int start = TestState.Speeches().Count;
        NavMenu.OnTeleportRequest(); c.Eq("F2请求进入原确认框", NavMenu.CurrentMode, NavMenu.Mode.TeleportConfirm);
        NavMenu.OnTeleportConfirm(); var speech = await AwaitTerminal(start);
        c.Check("F2确认后按原流程到达", speech.Any(s => s.Contains("已到达F2测试剧情站")), string.Join(" | ", speech));
        c.Check("F2走旧TeleportHelper", TestState.Logs().Any(l => l.Text.StartsWith("[传送] 操作#") && l.Text.Contains("开始")));
        c.Check("F2绝不进入扫描新算法", !HasLog("[扫描直传] 操作#"));
        c.Eq("F2照旧预载", TestState.PreloadArm, 1);
        c.Eq("F2完成回空闲", NavMenu.CurrentMode, NavMenu.Mode.Idle);
    }

    static async Task T38(CheckContext c)
    {
        TestState.BeginScenario(); SetMap(10);
        var st = new StoryData.StoryStation { Name = "F2已锁站点", Pos = new FVector(0, 0, 90) };
        StoryData.NextResolve = new StoryData.StationResolve { Pos = new FVector(0, 0, 90), Actor = null };
        NavMenu.TestInstallStory(st); RouteFollowerTest.ActiveOwner = NavMenu.TestStoryLock;
        int start = TestState.Speeches().Count; NavMenu.OnCurrentLockTeleportRequest(); var speech = await AwaitTerminal(start);
        c.Check("已锁剧情站键盘仍走原站点解析并到达", speech.Any(s => s.Contains("已到达F2已锁站点")), string.Join(" | ", speech));
        c.Check("剧情锁不进入扫描新算法", !HasLog("[扫描直传] 操作#") && TestState.Logs().Any(l => l.Text.StartsWith("[传送] 操作#") && l.Text.Contains("开始")));
        c.Eq("剧情锁成功清理", NavMenu.TestStoryLock, null);
    }
}
#endif
