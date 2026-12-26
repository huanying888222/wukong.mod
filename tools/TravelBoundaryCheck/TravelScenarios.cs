using System.Reflection;
using System.Threading;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.A11yMod;
using WkAccess.BM.Battle;
using WkAccess.BM.Navigation;

namespace WkAccess.TravelBoundaryCheck;

public static partial class TravelScenarios
{
    public static readonly IReadOnlyList<ScenarioSpec> All = new[]
    {
        new ScenarioSpec { Id = "T01", Title = "起步排队即停止：真实 StartFollowTo 尚未执行就被 StopIfOwner 作废", Run = T01 },
        new ScenarioSpec { Id = "T02", Title = "缺角色与真实原点：真实 FollowMain 读取角色与坐标", Run = T02 },
        new ScenarioSpec { Id = "T03", Title = "起步失败后重新选点：只清本次起步，新导航可继续", Run = T03 },
        new ScenarioSpec { Id = "T04", Title = "旧到达通知迟到：旧锁迟到回调不能清除新目标", Run = T04 },
        new ScenarioSpec { Id = "T05", Title = "同名目标换锁：按对象身份而不是名称交接", Run = T05 },
        new ScenarioSpec { Id = "T06", Title = "传送失败与无法确认：保留导航和锁定", Run = T06 },
        new ScenarioSpec { Id = "T07", Title = "传送途中重开菜单并换目标：旧清理不关新菜单", Run = T07 },
        new ScenarioSpec { Id = "T08", Title = "旧传送在新传送之后返回：旧结果不能清掉新导航", Run = T08 },
        new ScenarioSpec { Id = "T13", Title = "声呐锚点：消失、2999/3000/3001ms 与重新出现", Run = T13 },
        new ScenarioSpec { Id = "T14", Title = "手动转动镜头：暂停与真实路线重询恢复", Run = T14 },
        new ScenarioSpec { Id = "T15", Title = "战斗、原生锁定、强制锁敌与 Tab 重询", Run = T15 },
        new ScenarioSpec { Id = "T16", Title = "关闭与重新开启自动转视角：旧路线与声呐开关", Run = T16 },
        new ScenarioSpec { Id = "T21", Title = "T21 脱战恢复：外层按 Armed 调用 Step 的真实条件", Run = T21 },
        new ScenarioSpec { Id = "D01", Title = "内置路线读取：真实 BundledPathReader 读取正式路线库", Run = D01 },
        new ScenarioSpec { Id = "T17", Title = "重复开关页面通知顺序", Run = T17 },
        new ScenarioSpec { Id = "T18", Title = "关闭并重启后旧场景检查作废", Run = T18 },
        new ScenarioSpec { Id = "T22", Title = "脱战时原生锁仍在", Run = T22 },
        new ScenarioSpec { Id = "T23", Title = "脱战首拍方向键接管", Run = T23 },
        new ScenarioSpec { Id = "T24", Title = "战斗暂停中锁怪失败", Run = T24 },
        new ScenarioSpec { Id = "T25", Title = "战斗中手动接管后脱战", Run = T25 },
        new ScenarioSpec { Id = "T26", Title = "运行中换目标撤销旧声呐", Run = T26 },
        new ScenarioSpec { Id = "T27", Title = "菜单失焦不触发恢复", Run = T27 },
        new ScenarioSpec { Id = "T28", Title = "锁怪待命中再次装锁失败", Run = T28 },
        new ScenarioSpec { Id = "T29", Title = "同一导航两次战斗与恢复", Run = T29 },
        new ScenarioSpec { Id = "T30", Title = "交互切站点跨槽换目标", Run = T30 },
        new ScenarioSpec { Id = "T31", Title = "失焦时方向键不算接管", Run = T31 },
        new ScenarioSpec { Id = "T32", Title = "装锁失败保留暂停播报资格", Run = T32 },
        new ScenarioSpec { Id = "T33", Title = "被拒绝的回中不算手动接管", Run = T33 },
        new ScenarioSpec { Id = "T34", Title = "旧预载晚于新传送完成", Run = T34 },
        new ScenarioSpec { Id = "T35", Title = "真实接管后续航与锁怪待命", Run = T35 },
        new ScenarioSpec { Id = "T36", Title = "F3 打开时锁定点传送不能抢菜单", Run = T36 },
    };

    public static ScenarioSpec? Find(string id)
        => All.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.Ordinal));

    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    static void Note(ScenarioResult result, string text) => result.Steps.Add(text);

    static FVector V(float x, float y, float z) => new(x, y, z);

    static StoryData.StoryStation Station(string name, float x, float y, float z)
    {
        var st = new StoryData.StoryStation { Name = name, Pos = V(x, y, z) };
        NavTestState.AddResolve(st, new StoryData.StationResolve
        {
            Pos = V(x, y, z),
            Actor = null,
            CoordsFallback = false,
        });
        return st;
    }

    static void Chapter(params StoryData.StoryStation[] stations)
    {
        var ch = new StoryData.StoryChapter
        {
            ChapterId = 1,
            Name = "联动测试章",
            Lines = new List<StoryData.StoryLine>
            {
                new() { Name = "主线", Route = stations.ToList() },
            },
        };
        NavTestState.Chapter = ch;
        NavTestState.CurrentChapter = 1;
    }

    static void Player(float x, float y, float z)
    {
        if (NavTestState.Pawn != null)
        {
            NavTestState.Pawn.Position = V(x, y, z);
            return;
        }
        NavTestState.SetPawn(V(x, y, z));
    }

    static void Tick(int ms = 200)
    {
        TestClock.Advance(ms);
        GameFrameTick.RunDue();
    }

    static void RunRouteUntilDue()
    {
        for (int i = 0; i < 4; i++)
        {
            TestClock.Advance(200);
            if (GameFrameTick.RunDue() > 0) return;
        }
        throw new InvalidOperationException("正式 RouteFollower 未在四个 200ms 拍内执行");
    }

    static object? PrivateStatic(string name)
    {
        var field = typeof(NavMenu).GetField(name, BindingFlags.NonPublic | BindingFlags.Static);
        return field?.GetValue(null);
    }

    static void StartStation(ScenarioResult result, StoryData.StoryStation st, string label)
    {
        Check(NavMenu.TryLockStation(st), $"{label} 未解析或未开始");
        RunRouteUntilDue();
        Check(RouteFollower.IsFollowing, $"{label} 起步后 IsFollowing 为假");
        Note(result, $"{label}: owner={(RouteFollower.CurrentOwner is NavMenu.NavPoint p ? p.Name : "null")} following={RouteFollower.IsFollowing} pathRequests={TravelTestState.PathRequestCount}");
    }

    static void WaitForLog(string contains, int minCount, int timeoutMs, string what)
    {
        var until = System.Environment.TickCount64 + timeoutMs;
        while (System.Environment.TickCount64 < until)
        {
            lock (NavTestState.Sync)
            {
                if (NavTestState.Logs.Count(l => l.Text.Contains(contains, StringComparison.Ordinal)) >= minCount) return;
            }
            Thread.Sleep(40);
        }
        string tail;
        lock (NavTestState.Sync)
            tail = string.Join(" | ", NavTestState.Logs.TakeLast(8).Select(l => l.Text));
        throw new InvalidOperationException($"{what}：等待日志“{contains}”达到 {minCount} 条超时；最近：{tail}");
    }

    static void WaitOutcome(string outcome, int timeoutMs)
    {
        WaitForLog("结果=" + outcome, 1, timeoutMs, "传送结果");
        WaitCompletion();
    }

    // 结果日志早于播报和清理。等待同一临界区退出后再采集，杜绝线程调度引发的假阳性。
    static void WaitCompletion()
    {
        var gate = typeof(TeleportHelper).GetField("_gate",BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null)!;
        if (!Monitor.TryEnter(gate,5000)) throw new TimeoutException("等待传送收尾超时");
        Monitor.Exit(gate);
    }

    static bool SpeechSeen(string contains)
    {
        lock (NavTestState.Sync)
            return NavTestState.Speeches.Any(s => s.Text.Contains(contains, StringComparison.Ordinal));
    }

    static void SetupFollowing(ScenarioResult result, string name = "Path", float x = 0, float y = 1000)
    {
        Player(0, 0, 0);
        Check(NavMenu.TryLockInteractPoint(name, x, y, 0, null), "交互目标未开始导航");
        RunRouteUntilDue();
        Check(RouteFollower.IsFollowing, "交互目标起步后未在跟随");
        Note(result, $"{name}: 真实 RouteFollower 已登记（pathRequests={TravelTestState.PathRequestCount}）");
    }

    static APlayerController SetupAuto(ScenarioResult result)
    {
        SetupFollowing(result);
        AutoPath.ResetRuntime();
        AutoPath.SetEnabledFromConfig(true);
        Check(AutoPath.SetEnabled(true), "自动转视角未开启");
        BeaconClock.Anchor(V(0, 1000, 0), 0);
        var pc = new APlayerController();
        pc.SetControlRotation(new FRotator(0, 0, 0));
        return pc;
    }

    static bool PumpAuto(APlayerController pc)
    {
        if (!AutoPath.Armed) return false;
        return AutoPath.Step(pc, NavTestState.Pawn!);
    }

    static int PrimeAuto(APlayerController pc, FVector anchor, long ageMs)
    {
        AutoPath.ResetRuntime();
        pc.SetControlRotation(new FRotator(0, 0, 0));
        pc.YawInputs.Clear();
        BeaconClock.Anchor(anchor, ageMs);
        int before = pc.YawInputs.Count;
        Thread.Sleep(20);
        PumpAuto(pc);
        Thread.Sleep(20);
        PumpAuto(pc);
        return pc.YawInputs.Count - before;
    }

    static void T01(ScenarioResult result)
    {
        Chapter(Station("A", 0, 1000, 0));
        Player(0, 0, 0);
        NavTestState.FThreadingQueueMode = true;
        Check(NavMenu.TryLockStation(NavTestState.Chapter!.Lines[0].Route[0]), "起步未装入锁");
        Note(result, $"排队后: owner={(RouteFollower.CurrentOwner == null ? "null" : "set")} following={RouteFollower.IsFollowing} pathRequests={TravelTestState.PathRequestCount}");
        Check(RouteFollower.IsFollowing, "排队中的新起步应已建立运行标记");
        Check(TravelTestState.PathRequestCount == 0, "FollowMain 尚未放行却已经寻路");
        object? owner = RouteFollower.CurrentOwner;
        Check(owner != null, "起步没有发起人");
        RouteFollower.StopIfOwner(owner);
        FThreading.FlushQueued();
        Check(!RouteFollower.IsFollowing, "StopIfOwner 后排队回调又把运行标记打开");
        Check(RouteFollower.CurrentOwner == null, "旧发起人未清");
        Check(TravelTestState.PathRequestCount == 0, "已作废的起步回调仍然寻路");
        Check(GameFrameTick.ActiveCount == 0, "已作废的起步仍然登记了每拍任务");
        Note(result, $"停止并放行后: following={RouteFollower.IsFollowing} pathRequests={TravelTestState.PathRequestCount} tickEntries={GameFrameTick.ActiveCount}");
    }

    static void T02(ScenarioResult result)
    {
        NavTestState.Pawn = null;
        Check(NavMenu.TryLockInteractPoint("缺角色", 0, 1000, 0, null), "缺角色入口未执行");
        Note(result, $"缺角色: following={RouteFollower.IsFollowing} owner={(RouteFollower.CurrentOwner == null ? "null" : "set")}");
        Check(!RouteFollower.IsFollowing, "角色缺失仍留下运行标记");
        Check(RouteFollower.CurrentOwner == null, "角色缺失仍留下发起人");

        Player(0, 0, 0);
        Check(NavMenu.TryLockInteractPoint("原点", 0, 1000, 0, null), "原点入口未执行");
        RunRouteUntilDue();
        Note(result, $"原点: following={RouteFollower.IsFollowing} owner={(RouteFollower.CurrentOwner == null ? "null" : "set")} pathRequests={TravelTestState.PathRequestCount}");
        Check(RouteFollower.IsFollowing, "有效角色站在原点被当成缺失");
        Check(RouteFollower.CurrentOwner != null, "有效原点没有发起人");
        Check(TravelTestState.PathRequestCount > 0, "有效原点没有执行正式寻路");
    }

    static void T03(ScenarioResult result)
    {
        Player(0, 0, 0);
        TravelTestState.FailNextPathCount = 1;
        Check(NavMenu.TryLockInteractPoint("失败点", 0, 1000, 0, null), "失败点入口未执行");
        Note(result, $"寻路失败后: following={RouteFollower.IsFollowing} owner={(RouteFollower.CurrentOwner == null ? "null" : "set")} tickEntries={GameFrameTick.ActiveCount}");
        Check(!RouteFollower.IsFollowing, "寻路失败后运行标记未清");
        Check(RouteFollower.CurrentOwner == null, "寻路失败后发起人未清");
        Check(GameFrameTick.ActiveCount == 0, "寻路失败后每拍任务未摘");

        TravelTestState.FailNextPathCount = 0;
        Check(NavMenu.TryLockInteractPoint("重新选点", 0, 1200, 0, null), "重新选点未执行");
        RunRouteUntilDue();
        Note(result, $"重新选点后: following={RouteFollower.IsFollowing} owner={(RouteFollower.CurrentOwner == null ? "null" : "set")}");
        Check(RouteFollower.IsFollowing, "失败后重新选点不能开始");
        Check(RouteFollower.CurrentOwner != null, "重新选点没有发起人");
    }

    static void T04(ScenarioResult result)
    {
        var a = Station("旧目标", 0, 1000, 0);
        var b = Station("新目标", 0, 1400, 0);
        Chapter(a, b);
        Player(0, 0, 0);
        StartStation(result, a, "A");

        int before = NavTestState.GameThreadCallCount;
        // 本拍第一次游戏线程调用（取角色）仍立即执行；第二次（NavMenu.QueueFollowEnd）排到新目标启动之后。
        FThreading.QueueFromCall = before + 1;
        Player(0, 1000, 0);
        Tick();
        FThreading.QueueFromCall = 0;
        int queued = FThreading.QueueCount;
        Note(result, $"旧到达后: queuedCallbacks={queued} following={RouteFollower.IsFollowing} storyLock={(PrivateStatic("_storyLock") == null ? "null" : "set")}");
        Check(queued > 0, "旧到达通知未进入迟到队列");

        StartStation(result, b, "B");
        object? bLock = PrivateStatic("_storyLock");
        Check(bLock != null, "B 的剧情锁未装上");
        FThreading.FlushQueued();
        Note(result, $"迟到回调放行后: following={RouteFollower.IsFollowing} ownerSameB={ReferenceEquals(RouteFollower.CurrentOwner, bLock)} storyLockSameB={ReferenceEquals(PrivateStatic("_storyLock"), bLock)}");
        Check(ReferenceEquals(PrivateStatic("_storyLock"), bLock), "旧到达回调清掉了新目标锁");
        Check(ReferenceEquals(RouteFollower.CurrentOwner, bLock), "旧到达回调清掉了新导航");
        Check(RouteFollower.IsFollowing, "旧到达回调停止了新导航");
    }

    static void T05(ScenarioResult result)
    {
        var a = Station("同名目标", 0, 1000, 0);
        var b = Station("同名目标", 0, 1400, 0);
        Chapter(a, b);
        Player(0, 0, 0);
        StartStation(result, a, "A");
        object? aLock = PrivateStatic("_storyLock");
        Check(aLock != null, "A 锁未装上");

        StartStation(result, b, "B");
        object? bLock = PrivateStatic("_storyLock");
        Note(result, $"换锁后: aAndBSameRef={ReferenceEquals(aLock, bLock)} ownerSameB={ReferenceEquals(RouteFollower.CurrentOwner, bLock)} following={RouteFollower.IsFollowing}");
        Check(bLock != null && !ReferenceEquals(aLock, bLock), "同名换锁复用了旧对象身份");
        Check(ReferenceEquals(RouteFollower.CurrentOwner, bLock), "新导航的 owner 不是 B 的对象");
        Check(RouteFollower.IsFollowing, "同名换锁后新导航没有运行");

        RouteFollower.StopIfOwner(aLock);
        Note(result, $"用旧 A 引用 StopIfOwner 后: following={RouteFollower.IsFollowing} ownerSameB={ReferenceEquals(RouteFollower.CurrentOwner, bLock)}");
        Check(RouteFollower.IsFollowing, "旧 A 身份误停了 B 导航");
        Check(ReferenceEquals(RouteFollower.CurrentOwner, bLock), "旧 A 身份改掉了 B 的 owner");
    }

    static void T06(ScenarioResult result)
    {
        // 目标 20m，2m 落点偏移后应落在 18m 外；移动接口不执行时仍离实际落点 18m，明确失败。
        var a = Station("传送失败点", 0, 2000, 0);
        Chapter(a);
        Player(0, 0, 0);
        StartStation(result, a, "A");
        object? owner = RouteFollower.CurrentOwner;
        NavTestState.PreloadEnabled = true;
        NavTestState.TeleportMoveEnabled = false;
        Check(NavMenu.TryTeleportStation(a), "传送失败用例未发起");
        WaitOutcome("Failed", 15000);
        Note(result, $"失败后: following={RouteFollower.IsFollowing} ownerSame={ReferenceEquals(RouteFollower.CurrentOwner, owner)} cleanup={NavTestState.ConfirmedCleanupCount} storyLock={(PrivateStatic("_storyLock") == null ? "null" : "set")}");
        Check(RouteFollower.IsFollowing, "传送失败误停导航");
        Check(ReferenceEquals(RouteFollower.CurrentOwner, owner), "传送失败误改 owner");
        Check(NavTestState.ConfirmedCleanupCount == 0, "传送失败执行了到达清理");

        NavTestState.TeleportMoveEnabled = true;
        int unconfirmedBefore = LogCount("结果=Unconfirmed");
        Check(NavMenu.TryTeleportStation(a), "无法确认用例未发起");
        NavTestState.Pawn = null;
        WaitForLog("结果=Unconfirmed", unconfirmedBefore + 1, 15000, "无法确认");
        WaitCompletion();
        Note(result, $"无法确认后: following={RouteFollower.IsFollowing} ownerSame={ReferenceEquals(RouteFollower.CurrentOwner, owner)} cleanup={NavTestState.ConfirmedCleanupCount} storyLock={(PrivateStatic("_storyLock") == null ? "null" : "set")}");
        Check(RouteFollower.IsFollowing, "无法确认误停导航");
        Check(ReferenceEquals(RouteFollower.CurrentOwner, owner), "无法确认误改 owner");
        Check(NavTestState.ConfirmedCleanupCount == 0, "无法确认执行了到达清理");
        Check(PrivateStatic("_storyLock") != null, "无法确认清掉了剧情锁");
        Check(NavTestState.ForceReannounceCount == 0, "未确认仍请求交互补报");
    }

    static int LogCount(string contains)
    {
        lock (NavTestState.Sync)
            return NavTestState.Logs.Count(l => l.Text.Contains(contains, StringComparison.Ordinal));
    }

    static void T36(ScenarioResult result)
    {
        Player(0, 0, 0);
        Check(NavMenu.TryLockInteractPoint("交互", 0, 1200, 0, null), "导航未发起");
        RunRouteUntilDue();
        object? owner = RouteFollower.CurrentOwner;
        Check(owner != null && RouteFollower.IsFollowing, "未取得交互导航");
        NavTestState.SettingsOpen = true;
        NavMenu.OnInteractTeleportRequest();
        Check(NavMenu.CurrentMode == NavMenu.Mode.Idle && PrivateStatic("_teleportPending") == null,
            "设置菜单中又弹出锁定点传送确认");
        NavTestState.SettingsOpen = false;
        NavMenu.OnInteractTeleportRequest();
        Check(NavMenu.CurrentMode == NavMenu.Mode.TeleportConfirm && PrivateStatic("_teleportPending") != null,
            "关闭设置后不能正常询问传送");
        NavMenu.HandOffToSettings();
        Check(NavMenu.CurrentMode == NavMenu.Mode.Idle && PrivateStatic("_teleportPending") == null,
            "让位后未清除待确认传送");
        Check(ReferenceEquals(owner, RouteFollower.CurrentOwner) && RouteFollower.IsFollowing
            && ReferenceEquals(owner, PrivateStatic("_interactLock")), "菜单交接误停交互导航");
        result.Steps.Add("F3 拒绝锁点询问，关闭后允许询问，交接保留原导航与交互锁");
    }

    static void T07(ScenarioResult result)
    {
        var teleportStation = Station("菜单传送站", 0, 1000, 0);
        Chapter(teleportStation);
        Player(0, 0, 0);
        Check(NavMenu.TryLockInteractPoint("旧交互", 0, 1200, 0, null), "旧导航未发起");
        RunRouteUntilDue();
        Check(RouteFollower.IsFollowing, "旧导航未运行");
        object? oldOwner = RouteFollower.CurrentOwner;
        NavTestState.PreloadEnabled = true;
        NavTestState.TeleportMoveEnabled = true;
        // 从剧情菜单发起传送：此路径不锁站，传送期间可以再次打开剧情菜单。
        NavMenu.OnUpLongPress();
        Check(NavMenu.CurrentMode == NavMenu.Mode.Selecting, "传送前未能打开菜单");
        NavMenu.OnConfirm();
        NavMenu.OnTeleportRequest();
        Check(NavMenu.CurrentMode == NavMenu.Mode.TeleportConfirm, "菜单未进入传送确认");
        NavMenu.OnTeleportConfirm();
        Check(NavMenu.CurrentMode == NavMenu.Mode.Idle, "确认后菜单应回到空闲");
        Check(PrivateStatic("_storyLock") == null, "菜单传送不应锁站");

        NavMenu.OnUpLongPress();
        Check(NavMenu.CurrentMode == NavMenu.Mode.Selecting, "传送途中未能重开剧情菜单");
        Check(NavMenu.TryLockInteractPoint("新交互", 0, 2200, 0, null), "传送途中换目标未发起");
        RunRouteUntilDue();
        object? newOwner = RouteFollower.CurrentOwner;
        Check(newOwner != null && !ReferenceEquals(oldOwner, newOwner), "传送途中没有切到新目标");
        Check(RouteFollower.IsFollowing, "新目标导航未运行");
        Check(NavMenu.CurrentMode == NavMenu.Mode.Selecting, "换目标时不应关闭菜单");

        WaitOutcome("ConfirmedArrived", 15000);
        Note(result, $"A 到达后: mode={NavMenu.CurrentMode} following={RouteFollower.IsFollowing} ownerSameNew={ReferenceEquals(RouteFollower.CurrentOwner, newOwner)} storyLock={(PrivateStatic("_storyLock") == null ? "null" : "set")} cleanup={NavTestState.ConfirmedCleanupCount}");
        Check(NavMenu.CurrentMode == NavMenu.Mode.Selecting, "旧传送清理关掉了后来重开的菜单");
        Check(ReferenceEquals(RouteFollower.CurrentOwner, newOwner), "旧传送清理改掉了新导航");
        Check(RouteFollower.IsFollowing, "旧传送清理停止了新导航");
        Check(PrivateStatic("_storyLock") == null, "菜单传送的旧清理误装了剧情锁");
    }

    static void T08(ScenarioResult result)
    {
        var a = Station("传送A", 0, 1000, 0);
        var b = Station("传送B", 0, 1400, 0);
        Chapter(a, b);
        Player(0, 0, 0);
        StartStation(result, a, "A");
        NavTestState.PreloadEnabled = true;
        NavTestState.TeleportMoveEnabled = true;
        Check(NavMenu.TryTeleportStation(a), "传送 A 未发起");
        StartStation(result, b, "B");
        Check(NavMenu.TryTeleportStation(b), "传送 B 未发起");

        long until = System.Environment.TickCount64 + 1800;
        while (System.Environment.TickCount64 < until && LogCount("结果=Superseded") == 0) Thread.Sleep(40);
        Note(result, $"旧 A 返回后: Superseded={LogCount("结果=Superseded")} following={RouteFollower.IsFollowing} confirmed={LogCount("结果=ConfirmedArrived")}");
        Check(LogCount("结果=Superseded") >= 1, "旧传送未被新操作取代");
        Check(RouteFollower.IsFollowing, "旧传送取代时清掉了 B 导航");
        Check(LogCount("结果=ConfirmedArrived") == 0, "B 尚未到达就被旧结果处理");

        WaitOutcome("ConfirmedArrived", 15000);
        Note(result, $"B 到达后: confirmed={LogCount("结果=ConfirmedArrived")} cleanup={NavTestState.ConfirmedCleanupCount} following={RouteFollower.IsFollowing} storyLock={(PrivateStatic("_storyLock") == null ? "null" : "set")}");
        Check(LogCount("结果=ConfirmedArrived") == 1, "B 到达结果数量不符");
        Check(NavTestState.ConfirmedCleanupCount == 1, "B 成功应只执行一次清理");
        Check(!RouteFollower.IsFollowing, "B 成功清理后导航仍在");
        Check(PrivateStatic("_storyLock") == null, "B 成功清理后锁仍在");
        CheckOrder(result);
    }

    static void T13(ScenarioResult result)
    {
        var pc = SetupAuto(result);
        NavigationBeacon.ResetRoute();
        Check(!AutoPath.Armed, "无信标锚点时 Armed 应为假");
        Note(result, "无锚点：Armed=false");

        int inputs = PrimeAuto(pc, V(0, 1000, 0), 0);
        Check(AutoPath.Armed, "新鲜锚点时 Armed 应为真");
        Check(inputs > 0, "新鲜锚点未驱动真实 AddYawInput");
        Note(result, $"新鲜锚点：Armed=true，新增镜头输入={inputs}");

        PrimeAuto(pc, V(0, -1000, 0), 0);
        Check(pc.YawInputs.Count > 0 && pc.YawInputs[^1] < 0, "锚点换边后镜头方向未跟随更新");
        Note(result, $"锚点换边：最后一次输入={pc.YawInputs[^1]:F3}");

        foreach (long age in new long[] { 2999, 3000, 3001 })
        {
            AutoPath.ResetRuntime();
            pc.SetControlRotation(new FRotator(0, 0, 0));
            BeaconClock.Anchor(V(0, 1000, 0), age);
            bool armed = AutoPath.Armed;
            int before = pc.YawInputs.Count;
            Thread.Sleep(20);
            bool handled = PumpAuto(pc);
            Thread.Sleep(20);
            handled |= PumpAuto(pc);
            int added = pc.YawInputs.Count - before;
            Note(result, $"锚点年龄 {age}ms：Armed={armed} StepHandled={handled} 新增输入={added}");
            if (age <= 3000)
            {
                Check(armed, $"{age}ms 应仍在有效期内");
                Check(handled, $"{age}ms 未获得 Step 调用");
            }
            else
            {
                Check(!armed, "3001ms 已过期却仍允许 Step");
                Check(!handled && added == 0, "过期锚点仍被写入镜头");
            }
        }

        Thread.Sleep(20);
        int reappeared = PrimeAuto(pc, V(0, 1000, 0), 0);
        Check(AutoPath.Armed && reappeared > 0, "锚点重新出现后未恢复跟随");
        Note(result, $"锚点重新出现：Armed={AutoPath.Armed} 新增输入={reappeared}");
    }

    static void T14(ScenarioResult result)
    {
        var pc = SetupAuto(result);
        int first = PrimeAuto(pc, V(0, 1000, 0), 0);
        Check(first > 0, "初始未接管");
        AutoPath.NotePlayerTurnedCamera("方向键");
        Check(!AutoPath.Armed, "玩家手动接管后 Armed 仍为真");
        int before = pc.YawInputs.Count;
        Thread.Sleep(20);
        bool called = PumpAuto(pc);
        Note(result, $"手动接管：Armed=false StepCalled={called} 新增输入={pc.YawInputs.Count - before}");
        Check(!called && pc.YawInputs.Count == before, "手动接管后仍写镜头");

        RouteFollower.RequestRepath();
        RunRouteUntilDue();
        Check(AutoPath.Armed, "真实路线重询后未解除手动接管");
        Note(result, $"路线重询后：Armed={AutoPath.Armed}");
        Thread.Sleep(20);
        int after = PrimeAuto(pc, V(0, 1000, 0), 0);
        Check(after > 0, "恢复后未重新写镜头");
        Note(result, $"恢复后：新增输入={after}");
    }

    static void T15(ScenarioResult result)
    {
        var pc = SetupAuto(result);
        Check(PrimeAuto(pc, V(0, 1000, 0), 0) > 0, "初始未接管");

        CombatGate.IsActive = true;
        bool combatCalled = PumpAuto(pc);
        Check(combatCalled && !AutoPath.Armed, "进战斗后未暂停");
        Check(SpeechSeen("转视角暂停"), "进战斗未播报暂停");
        Note(result, $"进战斗：StepCalled={combatCalled} Armed={AutoPath.Armed} 播报=转视角暂停");

        Player(0, 0, 0);
        CombatGate.IsActive = false;
        Check(NavMenu.TryLockInteractPoint("战斗后换点", 0, 1400, 0, null), "换点失败");
        RunRouteUntilDue();
        Note(result, $"脱战并换点重算后：Armed={AutoPath.Armed}");
        Check(AutoPath.Armed, "换点重算没有恢复自动转视角");
        PrimeAuto(pc, V(0, 1400, 0), 0);

        NavTestState.NativeLockActor = new FakeActor { DisplayName = "原生锁", Position = V(0, 1400, 0) };
        bool nativeCalled = PumpAuto(pc);
        Check(nativeCalled && !AutoPath.Armed, "原生锁定后未暂停");
        Note(result, $"原生锁定：StepCalled={nativeCalled} Armed={AutoPath.Armed}");
        NavTestState.NativeLockActor = null;
        Check(!AutoPath.Armed, "原生解锁后不应自行恢复");
        RouteFollower.RequestRepath();
        RunRouteUntilDue();
        Check(AutoPath.Armed, "原生解锁后显式路线重算未恢复");

        AutoPath.NoteMonsterForcedLock();
        Check(!AutoPath.Armed, "强制锁敌落闸后 Armed 仍为真");
        AutoPath.OnRouteRecomputed("普通重算");
        Check(!AutoPath.Armed, "普通重算抢在 Tab 前解除了锁怪待命");
        Note(result, $"强制锁敌：普通重算后 Armed={AutoPath.Armed}");
        RouteFollower.RequestRepath();
        Check(AutoPath.Armed, "Tab 重询未解除锁怪待命");
        Note(result, $"Tab 重询：Armed={AutoPath.Armed}");
    }

    static void T16(ScenarioResult result)
    {
        var pc = SetupAuto(result);
        Check(PrimeAuto(pc, V(0, 1000, 0), 0) > 0, "初始未接管");
        AutoPath.SetEnabled(false);
        Check(!AutoPath.Enabled && !AutoPath.Armed, "关闭开关后仍 Armed");
        RouteFollower.Stop();
        Note(result, $"关闭并停止旧路线：Enabled={AutoPath.Enabled} following={RouteFollower.IsFollowing}");
        Check(!AutoPath.Enabled, "旧路线停止误开了自动转视角");

        AutoPath.SetEnabled(true);
        Check(AutoPath.Enabled && !AutoPath.Armed, "无导航时重新开启不应 Armed");
        Player(0, 0, 0);
        Check(NavMenu.TryLockInteractPoint("重开路线", 0, 1000, 0, null), "重开路线失败");
        RunRouteUntilDue();
        Check(AutoPath.Armed, "重新开启后新路线未 Armed");
        Note(result, $"重新开启并新导航：Enabled={AutoPath.Enabled} Armed={AutoPath.Armed}");

        NavigationBeacon.SetEnabled(false);
        Check(!AutoPath.Enabled, "声呐关闭未连带关闭自动转视角");
        NavigationBeacon.SetEnabled(true);
        Check(!AutoPath.Enabled, "声呐恢复不应自行恢复自动转视角");
        Check(AutoPath.SetEnabled(true), "声呐恢复后手动开启失败");
        Check(AutoPath.Enabled, "手动开启未生效");
        BeaconClock.Anchor(V(0, 1000, 0), 0);
        Note(result, $"声呐关闭/恢复后：Enabled={AutoPath.Enabled} Armed={AutoPath.Armed}");
    }

    static void T21(ScenarioResult result)
    {
        var pc = SetupAuto(result);
        Check(PrimeAuto(pc, V(0, 1000, 0), 0) > 0, "初始未接管");
        Check(AutoPath.Armed, "T21 初始 Armed 应为真");

        CombatGate.IsActive = true;
        bool entered = PumpAuto(pc);
        Check(entered && !AutoPath.Armed, "T21 进战斗未暂停");
        int inputs = pc.YawInputs.Count;
        Thread.Sleep(20);
        bool during = PumpAuto(pc);
        Note(result, $"进战斗：StepCalled={entered} Armed={AutoPath.Armed} 战斗中StepCalled={during} 新增输入={pc.YawInputs.Count - inputs}");
        Check(!during && pc.YawInputs.Count == inputs, "战斗中仍写镜头");

        CombatGate.IsActive = false;
        int calls = 0;
        bool handled = false;
        for (int i = 0; i < 3; i++)
        {
            Thread.Sleep(20);
            bool armed = AutoPath.Armed;
            bool accepted = armed && AutoPath.Step(pc, NavTestState.Pawn!);
            calls += armed ? 1 : 0;
            handled |= accepted;
            Note(result, $"脱战后第{i + 1}拍：Armed={armed} StepCalled={armed} StepHandled={accepted}");
            Check(i != 0 || accepted, "脱战后外层首拍未恢复");
            if (handled) break;
        }
        Check(handled && calls > 0, "脱战后外层没有获得 Step 调用，自动转视角无法恢复");
        Check(AutoPath.Armed, "脱战恢复判断执行后 Armed 仍为假");
        Check(SpeechSeen("转视角恢复"), "脱战恢复未播报恢复");
        Note(result, $"T21 结论：脱战后第 {calls} 拍获得 Step 调用，Armed={AutoPath.Armed}");
    }

    static void D01(ScenarioResult result)
    {
        Common.ModDir = Program.FindRepoRoot();
        BuildInfo.ModName = "csharp/WkAccess";
        const int expectedRaw = 287;
        const int expectedLoaded = expectedRaw - 1; // 红孩儿 → 夜叉王的起终点坐标相同。
        var file = Path.Combine(Common.ModDir, BuildInfo.ModName, "bundled-paths.json");
        using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
        int raw = json.RootElement.GetArrayLength();
        Check(raw == expectedRaw, $"正式路线库应有 {expectedRaw} 条原始记录，实际 {raw}");

        RouteFollower.LoadBundledPaths();
        var first = RouteFollower.BundledPaths.ToArray();
        Note(result, $"原始库 {raw} 条，真实 BundledPathReader 载入 {first.Length} 条，跳过 {raw - first.Length} 条");
        Check(first.Length == expectedLoaded, $"正式路线库应载入 {expectedLoaded} 条，实际 {first.Length}");

        RouteFollower.LoadBundledPaths();
        var second = RouteFollower.BundledPaths;
        Check(second.Count == expectedLoaded, $"重复加载后应有 {expectedLoaded} 条，实际 {second.Count}");
        Check(first.SequenceEqual(second), "重复加载不应替换路线对象或改变顺序");
        Note(result, $"重复 LoadBundledPaths 后仍为 {second.Count} 条，路线对象和顺序均未变");
    }
}
