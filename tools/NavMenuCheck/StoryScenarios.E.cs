namespace WkAccess.NavMenuCheck;

internal static partial class StoryScenarioCatalog
{
    static void AddE(List<ScenarioSpec> list)
    {
        list.Add(E01());
        list.Add(E02());
        list.Add(E03());
        list.Add(E04());
        list.Add(E05());
        list.Add(E06());
        list.Add(E07());
        list.Add(E08());
        list.Add(E09());
        list.Add(E10());
    }

    static ScenarioSpec E01()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("E01-browse-never-locks", "E01 仅浏览线路和站点、退出及恢复全程：不自动锁定任何槽");
        b.Step("open", "打开F2仅浏览线路", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，1、主线");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.StoryLock, "null", "打开不锁");
            H.Eq(r.StateAfter.LastLock, "null", "无最近锁");
        });
        b.Step("down-side1", "线路下移到支线一", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "2、支线一");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.StoryLock, "null", "移线路不锁");
            StoryCheck.LineIs(r, 1, 1);
        });
        b.Step("enter-side1", "进入支线一站点表", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线一，共5站，1、支线一站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.StoryLock, "null", "进线路不锁");
        });
        StoryCheck.BrowseDown(b, "side1", "支线一站", 1, 3, chapter: 1, lineIndex: 1);
        b.Step("back", "返回线路表", () => NavMenu.OnUpLongPress(), r =>
        {
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.StoryLock, "null", "返回不锁");
            H.Eq(r.StateAfter.LastLock, "null", "仍无最近锁");
            H.Eq(r.StateAfter.LandmarkLock, "null", "建筑槽不受影响");
            H.Eq(r.StateAfter.EnemyLock, "null", "怪物槽不受影响");
            H.Eq(r.StateAfter.InteractLock, "null", "交互槽不受影响");
        });
        b.Step("exit", "退出F2", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.StoryLock, "null", "退出仍无锁");
        });
        b.Step("reopen", "重开F2", () => NavMenu.OnUpLongPress(), r =>
        {
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.StoryLock, "null", "重开不锁");
            H.Eq(r.StateAfter.Mode, "Selecting", "仍在线路表");
        });
        b.Step("restore-enter", "进入支线一恢复第3站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线一，共5站，3、支线一站3，30米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 2, "恢复第3站");
            H.Eq(r.StateAfter.StoryLock, "null", "恢复不锁");
            H.Eq(r.StateAfter.LastLock, "null", "恢复不改最近锁");
            H.Eq(r.StateAfter.LandmarkLock, "null", "恢复不影响建筑槽");
            H.Eq(r.StateAfter.EnemyLock, "null", "恢复不影响怪物槽");
            H.Eq(r.StateAfter.InteractLock, "null", "恢复不影响交互槽");
        });
        return b.Build();
    }

    static ScenarioSpec E02()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("E02-restore-never-navigates", "E02 恢复站点焦点不得自动确认/锁定/寻路/启动导航");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter", "进入主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "seed", "主线站", 1, 3, chapter: 1, lineIndex: 0);
        b.Step("leave", "退出F2", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "返回线路列表，1、主线", "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.Step("restore", "重开并进入主线恢复焦点", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第一章，共3条线路，1、主线",
                "进入主线，共10站，3、主线站3，30米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Selecting", "恢复后仍在菜单");
            H.Eq(r.StateAfter.InStations, true, "在站点表");
            H.Eq(r.StateAfter.Sel, 2, "恢复第3站");
            H.Eq(r.StateAfter.StoryLock, "null", "没有自动挂剧情锁");
            H.Eq(r.StateAfter.LastLock, "null", "没有最近锁");
            H.Eq(r.NewRouteCalls.Count, 0, "没有 StartFollowTo/StopIfOwner 等导航调用");
            H.Eq(r.NewTeleportCalls.Count, 0, "没有传送调用");
        });
        return b.Build();
    }

    static ScenarioSpec E03()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("E03-restore-never-teleports", "E03 恢复站点焦点不得自动发起/确认传送，不进入 TeleportConfirm");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter", "进入主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "seed", "主线站", 1, 2, chapter: 1, lineIndex: 0);
        b.Step("leave", "退出F2", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "返回线路列表，1、主线", "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 1);
        });
        b.Step("restore", "重开并进入主线恢复第2站", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第一章，共3条线路，1、主线",
                "进入主线，共10站，2、主线站2，20米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Selecting", "没有进入传送确认态");
            H.Eq(r.StateAfter.Sel, 1, "保持第2站焦点");
            H.Eq(r.StateAfter.TeleportPending, "null", "无待传送锁定目标");
            H.Eq(r.StateAfter.TeleportChoice, false, "传送选项仍默认未启动");
            H.Eq(r.NewTeleportCalls.Count, 0, "无 TeleportHelper 边界调用");
            H.Eq(r.NewRouteCalls.Count, 0, "无寻路/导航调用");
            H.Eq(r.StateAfter.StoryLock, "null", "无自动锁定");
        });
        return b.Build();
    }

    static ScenarioSpec E04()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("E04-cancel-teleport-preserves", "E04 从剧情站点发起传送确认后分别用 A取消/长按上/退格取消：均回原站点焦点和原层级，无额外动作");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter", "进入主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "seed", "主线站", 1, 3, chapter: 1, lineIndex: 0);
        b.Step("request-1", "第3站发起传送询问", () => NavMenu.OnTeleportRequest(), r =>
        {
            H.Speech(r, "是否传送至主线站3？十字键左右选确认或取消，按A键确定");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "TeleportConfirm", "进入确认态");
            H.Eq(r.StateAfter.Sel, 2, "焦点保持第3站");
            H.Eq(r.StateAfter.InStations, true, "保持站点层");
            H.Eq(r.StateAfter.TeleportPending, "null", "剧情来源无锁定目标");
            H.Eq(r.StateAfter.TeleportChoice, true, "默认确认项");
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.Step("choice-cancel", "左右选取消", () => NavMenu.OnTeleportChoiceSet(false), r =>
        {
            H.Speech(r, "取消");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.TeleportChoice, false, "选项取消");
            H.Eq(r.StateAfter.Mode, "TeleportConfirm", "仍确认态");
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("confirm-cancel", "按A取消", () => NavMenu.OnTeleportConfirm(), r =>
        {
            H.Speech(r, "已取消");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Selecting", "回剧情站点表");
            H.Eq(r.StateAfter.InStations, true, "保持站点层");
            H.Eq(r.StateAfter.Sel, 2, "保持第3站");
            H.Eq(r.StateAfter.LineSel, 0, "保持主线");
            H.Eq(r.StateAfter.MenuCount, 10, "站点总数保持");
            H.Eq(r.StateAfter.TeleportChoice, true, "选项复位");
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("request-2", "再次询问后用长按上取消", () => NavMenu.OnTeleportRequest(), r =>
        {
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "TeleportConfirm", "再次确认态");
        });
        b.Step("long-up-cancel", "传送确认态长按上", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "已取消传送");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Selecting", "回站点表");
            H.Eq(r.StateAfter.InStations, true, "站点层保留");
            H.Eq(r.StateAfter.Sel, 2, "第3站焦点保留");
            H.Eq(r.StateAfter.LineSel, 0, "主线保留");
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("request-3", "第三次询问后用退格取消", () => NavMenu.OnTeleportRequest(), r =>
        {
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "TeleportConfirm", "第三次确认态");
        });
        b.StepResult<bool>("backspace-cancel", "传送确认态退格", () =>
        {
            TestClock.Set(15000);
            return NavMenu.OnBackspace();
        }, r =>
        {
            H.Eq(r.ReturnValue, "true", "退格由菜单消费");
            H.Speech(r, "已取消传送");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Selecting", "回站点表");
            H.Eq(r.StateAfter.InStations, true, "站点层保留");
            H.Eq(r.StateAfter.Sel, 2, "第3站焦点保留");
            H.Eq(r.StateAfter.LineSel, 0, "主线保留");
            H.Eq(r.StateAfter.MenuCount, 10, "站点项数保留");
            H.Eq(r.StateAfter.TeleportChoice, true, "选项复位");
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.MemoryUnchanged(r);
            H.Eq(r.StateAfter.StoryLock, "null", "取消不锁定");
        });
        b.Step("exit", "离开F2", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "返回线路列表，1、主线", "退出导航");
            StoryCheck.Quiet(r);
        });
        b.Step("reopen-enter", "重开进主线仍恢复第3站", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第一章，共3条线路，1、主线",
                "进入主线，共10站，3、主线站3，30米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 2, "取消未污染浏览记忆");
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        return b.Build();
    }

    static ScenarioSpec E05()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("E05-existing-other-lock-preserved", "E05 已有建筑锁及导航时浏览F2：目标/锁槽/导航不改，原有解锁仍可用");
        b.Step("lock-existing-landmark", "先正常锁定旧土地庙（建筑槽+导航）", () =>
        {
            H.ScanBuilding("旧土地庙", 3000, 0, 0);
            NavMenu.OnLeftLongPress();
            H.LabelLastStart("landmarkE05");
        }, r =>
        {
            H.Speech(r, "已锁定，旧土地庙");
            H.Eq(r.StateAfter.LandmarkLock, "landmarkE05", "建筑槽已锁");
            H.Eq(r.StateAfter.StoryLock, "null", "剧情槽空");
            H.Check(RouteFollower.IsFollowingForTest, "原导航运行");
            H.Eq(NavTestState.Label(RouteFollower.OwnerForTest), "landmarkE05", "原发起人");
        });
        b.Step("open-browse", "打开F2仅浏览", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，1、主线");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.LandmarkLock, "landmarkE05", "打开不改原锁");
            H.Eq(r.StateAfter.StoryLock, "null", "打开不锁剧情槽");
            H.Check(RouteFollower.IsFollowingForTest, "原导航保持");
            H.Eq(NavTestState.Label(RouteFollower.OwnerForTest), "landmarkE05", "原发起人不变");
        });
        b.Step("down-side1", "只移动F2线路到支线一", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "2、支线一");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.LandmarkLock, "landmarkE05", "浏览不改建筑锁");
            H.Eq(r.StateAfter.StoryLock, "null", "浏览不锁剧情");
            H.Check(RouteFollower.IsFollowingForTest, "导航未停");
            H.Eq(NavTestState.Label(RouteFollower.OwnerForTest), "landmarkE05", "发起人不变");
            H.Eq(r.NewTeleportCalls.Count, 0, "未传送");
        });
        b.Step("enter-side1", "进入支线一", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线一，共5站，1、支线一站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.LandmarkLock, "landmarkE05", "进线路不改建筑锁");
            H.Eq(r.StateAfter.StoryLock, "null", "进线路不锁剧情");
            H.Check(RouteFollower.IsFollowingForTest, "原导航仍运行");
            H.Eq(NavTestState.Label(RouteFollower.OwnerForTest), "landmarkE05", "发起人不变");
        });
        b.Step("down-station", "只在站点表下移", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "2、支线一站2，20米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.LandmarkLock, "landmarkE05", "站点浏览不改建筑锁");
            H.Eq(r.StateAfter.StoryLock, "null", "站点浏览不锁剧情");
            H.Check(RouteFollower.IsFollowingForTest, "原导航不被取消");
            H.Eq(NavTestState.Label(RouteFollower.OwnerForTest), "landmarkE05", "发起人不变");
        });
        b.Step("exit-f2", "只退出F2", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "返回线路列表，2、支线一", "退出导航");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.LandmarkLock, "landmarkE05", "退出F2不解其它锁");
            H.Eq(r.StateAfter.StoryLock, "null", "仍无剧情锁");
            H.Check(RouteFollower.IsFollowingForTest, "原导航保持");
            H.Eq(NavTestState.Label(RouteFollower.OwnerForTest), "landmarkE05", "发起人不变");
            StoryCheck.LineIs(r, 1, 1);
            StoryCheck.StationIs(r, 1, 1, 1);
        });
        b.Step("original-unlock", "原有长按左解锁键仍按原逻辑解锁", () => NavMenu.OnLeftLongPress(), r =>
        {
            H.Speech(r, "已解锁");
            H.Eq(r.StateAfter.LandmarkLock, "null", "原锁已解");
            H.Eq(r.StateAfter.StoryLock, "null", "未误锁剧情");
            H.Check(!RouteFollower.IsFollowingForTest, "原导航被原解锁逻辑停止");
            var stop = H.StopCalls(r).Single();
            H.Eq(stop.Owner, "landmarkE05", "停止原发起人");
            H.Eq(stop.Matched, true, "实际命中并停止");
            StoryCheck.LineIs(r, 1, 1);
            StoryCheck.StationIs(r, 1, 1, 1);
            StoryCheck.MemoryUnchanged(r);
        });
        return b.Build();
    }

    static ScenarioSpec E06()
    {
        H.Player(0, 0, 0);
        var ch1 = StoryFixture.Standard(1, "第一章");
        var station5 = ch1.Lines[0].Route[4];
        StoryFixture.Use(ch1);
        var b = Case("E06-f3-settings-no-pollution", "E06 F3设置菜单打开/其剧情站点锁定不得污染F2历史，关闭F3后F2仍恢复原第3站");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter", "进入主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "seed", "主线站", 1, 3, chapter: 1, lineIndex: 0);
        b.Step("leave-f2", "退出F2", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "返回线路列表，1、主线", "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 0);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.Step("f3-open-blocks-f2", "F3菜单开着时长按上不应打开F2", () =>
        {
            NavTestState.SettingsOpen = true;
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.NoSpeech(r);
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Idle", "F2未打开");
            StoryCheck.MemoryUnchanged(r);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.StepResult<bool>("f3-lock-station5", "F3设置路径直接锁定并导航到主线第5站", () =>
        {
            bool ok = NavMenu.TryLockStation(station5);
            if (ok) H.LabelLastStart("storyE06");
            return ok;
        }, r =>
        {
            H.Eq(r.ReturnValue, "true", "F3剧情站点导航启动");
            H.ContainsSpeech(r, "已锁定，主线站5");
            H.Eq(r.StateAfter.StoryLock, "storyE06", "F3导航使用同一剧情锁槽");
            H.Eq(r.StateAfter.Mode, "Idle", "F3路径不打开F2菜单");
            StoryCheck.MemoryUnchanged(r);
            StoryCheck.LineIs(r, 1, 0);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.Step("close-f3-and-unlock", "关闭F3，原有长按上解锁该剧情导航", () =>
        {
            NavTestState.SettingsOpen = false;
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "已解锁");
            H.Eq(r.StateAfter.StoryLock, "null", "原解锁行为保留");
            StoryCheck.MemoryUnchanged(r);
            H.Eq(r.StateAfter.Mode, "Idle", "空闲后才可开F2");
        });
        b.Step("reopen-f2-enter", "重开F2进主线仍恢复第3站而非F3锁的第5站", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第一章，共3条线路，1、主线",
                "进入主线，共10站，3、主线站3，30米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 2, "仍为第3站");
            StoryCheck.StationIs(r, 1, 0, 2);
            H.Eq(r.StateAfter.StoryLock, "null", "恢复不锁");
        });
        return b.Build();
    }

    static ScenarioSpec E07()
    {
        H.Player(0, 0, 0);
        var ch1 = StoryFixture.Standard(1, "第一章");
        var station5 = ch1.Lines[0].Route[4];
        StoryFixture.Use(ch1);
        var b = Case("E07-external-lock-no-pollution", "E07 外部直接调用 TryLockStation 锁定站点5：不得被当作F2浏览位置，F2历史仍为第3站");
        b.Step("seed-f2", "F2浏览主线到第3站并退出", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
            NavMenu.OnDown();
            NavMenu.OnDown();
            NavMenu.OnUpLongPress();
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Eq(r.StateAfter.Mode, "Idle", "菜单已退出");
            StoryCheck.LineIs(r, 1, 0);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.StepResult<bool>("external-lock-station5", "外部直接锁定主线第5站（不是F2确认）", () =>
        {
            bool ok = NavMenu.TryLockStation(station5);
            if (ok) H.LabelLastStart("externalE07");
            return ok;
        }, r =>
        {
            H.Eq(r.ReturnValue, "true", "外部锁定确实发生");
            H.Eq(r.StateAfter.StoryLock, "externalE07", "外部锁定使用剧情锁槽");
            H.ContainsSpeech(r, "已锁定，主线站5");
            StoryCheck.MemoryUnchanged(r);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.Step("original-unlock", "原有长按上解锁外部目标", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "已解锁");
            H.Eq(r.StateAfter.StoryLock, "null", "外部目标已解锁");
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("reopen-enter", "重开F2进主线仍恢复第3站", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第一章，共3条线路，1、主线",
                "进入主线，共10站，3、主线站3，30米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 2, "恢复原第3站");
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        return b.Build();
    }

    static ScenarioSpec E08()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("E08-open-blocked-no-pollution", "E08 菜单被场景闸门拦截：不改变任何历史，不写默认或错误位置");
        b.Step("open", "正常打开", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter", "进主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "seed", "主线站", 1, 3, chapter: 1, lineIndex: 0);
        b.Step("leave", "退出", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "返回线路列表，1、主线", "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.Step("blocked-open", "MenuGate 不允许时尝试打开", () =>
        {
            NavTestState.MenuGateAllowed = false;
            NavTestState.MenuGateWhy = "战斗主界面不在前台（专项模拟）";
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.NoSpeech(r);
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Idle", "未打开菜单");
            StoryCheck.MemoryUnchanged(r);
            StoryCheck.LineIs(r, 1, 0);
            StoryCheck.StationIs(r, 1, 0, 2);
            H.Check(r.NewGenericCalls.Any(c => c.Kind == "MenuGate.CanOpenInBattle"), "确实被场景闸门判定拦截");
        });
        b.Step("unblock-reopen-enter", "恢复后打开进主线仍第3站", () =>
        {
            NavTestState.MenuGateAllowed = true;
            NavTestState.MenuGateWhy = "ok";
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第一章，共3条线路，1、主线",
                "进入主线，共10站，3、主线站3，30米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 2, "恢复第3站");
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        return b.Build();
    }

    static ScenarioSpec E09()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        object? navOwner = null;
        var b = Case("E09-active-navigation-unchanged", "E09 原导航由交互锁运行时浏览F2：同一发起人/锁槽/运行状态全程不变，不启动第二趟");
        b.StepResult<bool>("start-existing-navigation", "先正常锁定并导航交互物", () =>
        {
            bool ok = NavMenu.TryLockInteractPoint("原交互目标", 4000, 0, 0, null);
            if (ok)
            {
                H.LabelLastStart("interactE09");
                navOwner = RouteFollower.OwnerForTest;
            }
            return ok;
        }, r =>
        {
            H.Eq(r.ReturnValue, "true", "原交互锁定启动");
            H.Eq(r.StateAfter.InteractLock, "interactE09", "交互锁槽");
            H.Check(RouteFollower.IsFollowingForTest, "原导航运行");
            H.Check(navOwner != null && ReferenceEquals(navOwner, RouteFollower.OwnerForTest), "捕获原发起人");
        });
        Action<StepRecord> intact = r =>
        {
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.InteractLock, "interactE09", "交互锁槽保持不变");
            H.Eq(r.StateAfter.StoryLock, "null", "没有新增剧情锁");
            H.Eq(r.StateAfter.LandmarkLock, "null", "没有新增建筑锁");
            H.Eq(r.StateAfter.EnemyLock, "null", "没有新增怪物锁");
            H.Check(RouteFollower.IsFollowingForTest, "原导航仍运行");
            H.Check(navOwner != null && ReferenceEquals(navOwner, RouteFollower.OwnerForTest), "CurrentOwner 仍为同一个对象");
            H.Eq(NavTestState.Label(RouteFollower.OwnerForTest), "interactE09", "稳定标签仍为原发起人");
        };
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), intact);
        b.Step("down-line", "F2线路下移", () => NavMenu.OnDown(), intact);
        b.Step("enter-line", "F2进入支线一", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线一，共5站，1、支线一站1，10米");
            intact(r);
        });
        b.Step("down-station", "F2站点下移", () => NavMenu.OnDown(), intact);
        b.Step("up-station", "F2站点上移", () => NavMenu.OnUp(), intact);
        b.Step("exit", "退出F2", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "返回线路列表，2、支线一", "退出导航");
            intact(r);
            StoryCheck.LineIs(r, 1, 1);
            StoryCheck.StationIs(r, 1, 1, 0);
        });
        b.Step("reopen-restore", "重开F2恢复支线一", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，2、支线一");
            intact(r);
        });
        b.Step("exit-after-restore", "退出重开的F2，回到空闲", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            intact(r);
        });
        b.Step("original-unlock", "原有交互键解锁仍正常", () => NavMenu.OnInteractLongPress(), r =>
        {
            H.Speech(r, "已解锁");
            H.Eq(r.StateAfter.InteractLock, "null", "原交互槽清空");
            H.Check(!RouteFollower.IsFollowingForTest, "导航停止");
            var stop = H.StopCalls(r).Single();
            H.Eq(stop.Owner, "interactE09", "停止原对象");
            H.Eq(stop.Matched, true, "实际命中");
            StoryCheck.LineIs(r, 1, 1);
        });
        return b.Build();
    }

    static ScenarioSpec E10()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("E10-backspace-and-longpress-consistent", "E10 站点表退格与长按上返回：线路焦点、记忆、播报一致；退格防抖仍由原逻辑处理");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter", "进主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "seed", "主线站", 1, 3, chapter: 1, lineIndex: 0);
        b.StepResult<bool>("backspace-return", "首次退格返回线路表", () =>
        {
            TestClock.Set(16000);
            return NavMenu.OnBackspace();
        }, r =>
        {
            H.Eq(r.ReturnValue, "true", "退格消费");
            H.Speech(r, "返回线路列表，1、主线");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Selecting", "线路表");
            H.Eq(r.StateAfter.InStations, false, "离开站点表");
            H.Eq(r.StateAfter.Sel, 0, "线路焦点0");
            H.Eq(r.StateAfter.LineSel, 0, "当前线路0");
            H.Eq(r.StateAfter.MenuCount, 3, "线路项数3");
            H.Eq(r.StateAfter.LastBackAt, 16000, "退格时刻由原防抖字段记录");
            StoryCheck.LineIs(r, 1, 0);
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("reenter", "进主线恢复第3站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，3、主线站3，30米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 2, "恢复第3站");
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.Step("longpress-return", "站点表长按上返回", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "返回线路列表，1、主线");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Selecting", "线路表");
            H.Eq(r.StateAfter.InStations, false, "离开站点表");
            H.Eq(r.StateAfter.Sel, 0, "线路焦点0");
            H.Eq(r.StateAfter.LineSel, 0, "当前线路0");
            H.Eq(r.StateAfter.MenuCount, 3, "线路项数3");
            StoryCheck.LineIs(r, 1, 0);
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("reenter-agree", "再次进主线仍恢复第3站，与退格路径一致", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，3、主线站3，30米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 2, "两种返回路径恢复结果一致");
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.Step("exit", "退出", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "返回线路列表，1、主线", "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.MemoryUnchanged(r);
        });
        return b.Build();
    }
}
