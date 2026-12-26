namespace WkAccess.NavMenuCheck;

internal static partial class StoryScenarioCatalog
{
    static void AddA(List<ScenarioSpec> list)
    {
        list.Add(A01());
        list.Add(A02());
        list.Add(A03());
        list.Add(A04());
        list.Add(A05());
        list.Add(A06());
        list.Add(A07());
        list.Add(A08());
        list.Add(A09());
        list.Add(A10());
    }

    static ScenarioSpec A01()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("A01-first-open", "A01 第一次打开F2：沿用原默认主线首项和原播报");
        b.Step("open-first", "首次长按上打开F2", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，1、主线");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Selecting", "打开后的模式");
            H.Eq(r.StateAfter.InStations, false, "默认在线路表");
            H.Eq(r.StateAfter.Sel, 0, "默认线路下标");
            H.Eq(r.StateAfter.LineSel, 0, "当前线路默认下标");
            H.Eq(r.StateAfter.MenuCount, 3, "默认线路项数");
            StoryCheck.LineIs(r, 1, 0);
            StoryCheck.NoStation(r, 1, 0);
            H.Eq(r.StateAfter.StoryLock, "null", "仅打开不得锁定");
        });
        return b.Build();
    }

    static ScenarioSpec A02()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("A02-line-browse-exit", "A02 只浏览线路：移动到支线二后不确认直接退出，重开仍恢复");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，1、主线");
            StoryCheck.Quiet(r);
        });
        b.Step("down-side1", "线路表下移到支线一", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "2、支线一");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 1);
            H.Eq(r.StateAfter.Sel, 1, "线路焦点支线一");
        });
        b.Step("down-side2", "线路表继续下移到支线二，不按确认", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "3、支线二");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 2);
            H.Eq(r.StateAfter.Mode, "Selecting", "仍在线路表");
            H.Eq(r.StateAfter.InStations, false, "未进入任何线路");
            StoryCheck.NoStation(r, 1, 2);
        });
        b.Step("exit-long-up", "线路表长按上退出", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Idle", "退出模式");
            StoryCheck.LineIs(r, 1, 2);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("reopen", "再次打开F2", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，3、支线二");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Selecting", "重开模式");
            H.Eq(r.StateAfter.InStations, false, "重开在线路表");
            H.Eq(r.StateAfter.Sel, 2, "焦点回到支线二");
            H.Eq(r.StateAfter.LineSel, 2, "当前线路为支线二");
            StoryCheck.LineIs(r, 1, 2);
            StoryCheck.MemoryUnchanged(r);
        });
        return b.Build();
    }

    static ScenarioSpec A03()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("A03-station-browse-exit", "A03 主线只浏览到第10站，不确认、不锁定、不导航，退出重开恢复第10站");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，1、主线");
            StoryCheck.Quiet(r);
        });
        b.Step("enter-main", "进入主线", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，1、主线站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.InStations, true, "在主线站点表");
            StoryCheck.StationIs(r, 1, 0, 0);
            H.Eq(r.StateAfter.StoryLock, "null", "进入线路不锁定");
        });
        StoryCheck.BrowseDown(b, "main", "主线站", 1, 10, chapter: 1, lineIndex: 0);
        b.Step("back-to-lines", "第10站长按上返回线路表，不确认", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "返回线路列表，1、主线");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.InStations, false, "返回线路表");
            H.Eq(r.StateAfter.Sel, 0, "线路焦点主线");
            StoryCheck.StationIs(r, 1, 0, 9);
            StoryCheck.MemoryUnchanged(r);
            H.Eq(r.StateAfter.StoryLock, "null", "返回不自动锁定");
        });
        b.Step("exit-long-up", "线路表长按上退出", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Idle", "退出");
            StoryCheck.StationIs(r, 1, 0, 9);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("reopen", "重开F2", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，1、主线");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 0);
            StoryCheck.StationIs(r, 1, 0, 9);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("reenter-main", "重进主线恢复第10站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，10、主线站10，100米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 9, "恢复站点下标9");
            H.Eq(r.StateAfter.InStations, true, "在主线站点表");
            H.Eq(r.StateAfter.MenuCount, 10, "共10站");
            H.Eq(r.StateAfter.StoryLock, "null", "恢复不锁定");
            StoryCheck.StationIs(r, 1, 0, 9);
            StoryCheck.MemoryUnchanged(r);
        });
        return b.Build();
    }

    static ScenarioSpec A04()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("A04-return-and-reenter", "A04 返回线路列表后重新进入同一线路，仍恢复刚才第3站");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter-main", "进入主线", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，1、主线站1，10米");
            StoryCheck.Quiet(r);
        });
        StoryCheck.BrowseDown(b, "main", "主线站", 1, 3, chapter: 1, lineIndex: 0);
        b.StepResult<bool>("back-to-lines", "退格从站点表回到线路表", () => NavMenu.OnBackspace(), r =>
        {
            H.Eq(r.ReturnValue, "true", "退格由菜单消费");
            H.Speech(r, "返回线路列表，1、主线");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Selecting", "仍选线路");
            H.Eq(r.StateAfter.InStations, false, "回线路表");
            H.Eq(r.StateAfter.Sel, 0, "主线焦点");
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("reenter-main", "不退出菜单直接再进主线", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，3、主线站3，30米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 2, "恢复站点3");
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.MemoryUnchanged(r);
        });
        return b.Build();
    }

    static ScenarioSpec A05()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("A05-repeat-open-close", "A05 多次打开关闭：每次线路移动都在关闭后保留");
        b.Step("open-1", "第一次打开", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("down-side1", "到支线一", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "2、支线一");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 1);
        });
        b.Step("exit-1", "退出第一次", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("open-2", "第二次打开恢复支线一", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，2、支线一");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 1, "第二次打开焦点");
        });
        b.Step("down-side2", "到支线二", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "3、支线二");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 2);
        });
        b.Step("exit-2", "退出第二次", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("open-3", "第三次打开恢复支线二", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，3、支线二");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 2, "第三次打开焦点");
            StoryCheck.LineIs(r, 1, 2);
        });
        b.Step("exit-3", "第三次退出仍保留", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 2);
            StoryCheck.MemoryUnchanged(r);
        });
        return b.Build();
    }

    static ScenarioSpec A06()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("A06-upward-browse-restore", "A06 主线内向上浏览到第4站后退出，重开进入恢复第4站");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter-main", "进入主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "main", "主线站", 1, 5, chapter: 1, lineIndex: 0);
        b.Step("up-to-4", "向上浏览到第4站", () => NavMenu.OnUp(), r =>
        {
            H.Speech(r, "4、主线站4，40米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 3, "上移到站点下标3");
            StoryCheck.StationIs(r, 1, 0, 3);
        });
        b.Step("exit-stations", "长按上返回线路表", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "返回线路列表，1、主线");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 3);
        });
        b.Step("exit-menu", "长按上退出", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 3);
        });
        b.Step("reopen-enter", "重开进入主线恢复第4站", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第一章，共3条线路，1、主线",
                "进入主线，共10站，4、主线站4，40米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 3, "恢复上移后的站点下标");
            StoryCheck.StationIs(r, 1, 0, 3);
        });
        return b.Build();
    }

    static ScenarioSpec A07()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("A07-downward-browse-restore", "A07 主线内向下浏览到第5站退出，重开进入恢复第5站");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter-main", "进入主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "main", "主线站", 1, 5, chapter: 1, lineIndex: 0);
        b.Step("exit-stations", "长按上返回线路表", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "返回线路列表，1、主线");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "线路焦点主线");
            StoryCheck.StationIs(r, 1, 0, 4);
        });
        b.Step("exit-menu", "退出F2", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("reopen-enter", "重开并进入主线", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第一章，共3条线路，1、主线",
                "进入主线，共10站，5、主线站5，50米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 4, "恢复向下浏览的第5站");
            StoryCheck.StationIs(r, 1, 0, 4);
        });
        return b.Build();
    }

    static ScenarioSpec A08()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("A08-up-wrap", "A08 首项向上循环到末项：线路表与站点表两层都立即记忆");
        b.Step("open", "打开F2停在主线首项", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("line-up-wrap", "线路表首项向上到支线二", () => NavMenu.OnUp(), r =>
        {
            H.Speech(r, "3、支线二");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 2, "线路回绕到2");
            StoryCheck.LineIs(r, 1, 2);
            StoryCheck.NoStation(r, 1, 2);
        });
        b.Step("exit-after-line-wrap", "线路表退出", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("reopen", "重开恢复支线二", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，3、支线二");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 2, "重开线路末项");
        });
        b.Step("enter-side2", "进入支线二首站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线二，共3站，1、支线二站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.InStations, true, "站点表");
            StoryCheck.StationIs(r, 1, 2, 0);
        });
        b.Step("station-up-wrap", "站点表首站向上回绕到第3站", () => NavMenu.OnUp(), r =>
        {
            H.Speech(r, "3、支线二站3，30米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 2, "站点回绕到末项");
            StoryCheck.StationIs(r, 1, 2, 2);
        });
        b.Step("exit-stations", "长按上回线路表", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "返回线路列表，3、支线二");
            StoryCheck.Quiet(r);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("exit-menu", "长按上退出", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("reopen-enter", "重开进入支线二恢复末站", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第一章，共3条线路，3、支线二",
                "进入支线二，共3站，3、支线二站3，30米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 2, "恢复回绕后的站点末项");
            StoryCheck.StationIs(r, 1, 2, 2);
        });
        return b.Build();
    }

    static ScenarioSpec A09()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("A09-down-wrap", "A09 末项向下循环到首项：线路表与站点表两层都立即记忆");
        b.Step("open", "打开F2首项", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("line-down-2", "下移到支线一", () => NavMenu.OnDown(), r => StoryCheck.Quiet(r));
        b.Step("line-down-last", "下移到支线二末项", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "3、支线二");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 2);
        });
        b.Step("line-down-wrap", "末项向下回绕到主线首项", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "1、主线");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "线路回绕到首项");
            StoryCheck.LineIs(r, 1, 0);
        });
        b.Step("exit-line", "退出", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("reopen-enter", "重开进入主线首站", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第一章，共3条线路，1、主线",
                "进入主线，共10站，1、主线站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "线路首项恢复");
        });
        b.Step("station-up-to-last", "先用向上回绕到末站作准备", () => NavMenu.OnUp(), r =>
        {
            H.Speech(r, "10、主线站10，100米");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 9);
        });
        b.Step("station-down-wrap", "末站向下回绕到首站", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "1、主线站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "站点回绕到首项");
            StoryCheck.StationIs(r, 1, 0, 0);
        });
        b.Step("exit-stations", "返回线路表", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "返回线路列表，1、主线");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 0);
        });
        b.Step("exit-menu", "退出", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("reopen-reenter", "重开进入主线恢复回绕后的首站", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第一章，共3条线路，1、主线",
                "进入主线，共10站，1、主线站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "不会恢复回绕前末站");
            StoryCheck.StationIs(r, 1, 0, 0);
        });
        return b.Build();
    }

    static ScenarioSpec A10()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("A10-confirm-after-browse", "A10 浏览到第3站后经退出重开恢复，再主动确认仍按原算法正常锁定导航");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter-main", "进入主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "main", "主线站", 1, 3, chapter: 1, lineIndex: 0);
        b.Step("exit-stations", "返回线路表", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "返回线路列表，1、主线");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.Step("exit-menu", "退出", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.Step("reopen", "重开停在主线", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，1、主线");
            StoryCheck.Quiet(r);
        });
        b.Step("reenter-main", "进入主线恢复第3站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，3、主线站3，30米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 2, "恢复第3站");
        });
        b.Step("confirm-station", "玩家主动确认第3站", () =>
        {
            NavMenu.OnConfirm();
            H.LabelLastStart("storyA10");
        }, r =>
        {
            H.Speech(r, "已锁定，主线站3，前方，30米");
            H.Eq(r.StateAfter.Mode, "Idle", "确认后关闭菜单");
            H.Eq(r.StateAfter.StoryLock, "storyA10", "挂入剧情锁槽");
            H.Eq(r.StateAfter.LastLock, "storyA10", "最近锁");
            H.Eq(r.StateAfter.InStations, false, "菜单态清理");
            StoryCheck.StationIs(r, 1, 0, 2);
            var start = H.LastStart(r);
            H.Eq(start.Name, "主线站3", "主动确认的原导航目标");
            H.Eq(start.Owner, "storyA10", "原导航发起人");
            H.Eq(r.NewTeleportCalls.Count, 0, "A 确认只锁定导航，不传送");
            H.Eq(r.NewRouteCalls.Count(c => c.Kind == "StartFollowTo"), 1, "恰好启动一次导航");
        });
        return b.Build();
    }
}
