namespace WkAccess.NavMenuCheck;

internal static partial class StoryScenarioCatalog
{
    /// <summary>
    /// 同一进程连续回放：第一章主线第3站、支线一第2站均不确认退出，重开依次恢复；
    /// 再去第二章浏览线路和站点，回第一章仍保留原记录。每一步都核对无导航/锁定/传送副作用。
    /// </summary>
    static ScenarioSpec Replay()
    {
        H.Player(0, 0, 0);
        var ch1 = StoryFixture.Standard(1, "第一章");
        var ch2 = StoryFixture.Standard(2, "第二章");
        StoryFixture.Use(ch1);
        var b = Case("R01-continuous-playback", "R01 同一进程连续回放：主线第3站/支线一第2站→退出恢复→第二章浏览→回第一章仍正确");

        b.Step("01-open-ch1", "1 打开第一章F2", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，1、主线");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.ChapterId, 1, "实际章节第一章");
            H.Eq(r.StateAfter.Mode, "Selecting", "菜单Selecting");
            H.Eq(r.StateAfter.InStations, false, "线路层");
            H.Eq(r.StateAfter.Sel, 0, "线路焦点主线");
            StoryCheck.LineIs(r, 1, 0);
            StoryCheck.NoStation(r, 1, 0);
            H.Eq(r.StateAfter.StoryLock, "null", "无锁定");
            H.Eq(r.NewRouteCalls.Count, 0, "无导航调用");
            H.Eq(r.NewTeleportCalls.Count, 0, "无传送调用");
        });
        b.Step("02-enter-main", "2 进入主线", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，1、主线站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.InStations, true, "站点层");
            H.Eq(r.StateAfter.LineSel, 0, "当前主线");
            H.Eq(r.StateAfter.Sel, 0, "首站");
            StoryCheck.LineIs(r, 1, 0);
            StoryCheck.StationIs(r, 1, 0, 0);
        });
        StoryCheck.BrowseDownStep(b, "03-down-main-2", "3 主线向下浏览到第2站", "主线站", 2, 1, 0, 1);
        StoryCheck.BrowseDownStep(b, "04-down-main-3", "3 主线向下浏览到第3站", "主线站", 3, 1, 0, 2);
        b.Step("05-return-lines-no-confirm", "4 不确认第3站，直接长按上返回线路表", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "返回线路列表，1、主线");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Selecting", "仍选择态");
            H.Eq(r.StateAfter.InStations, false, "回线路层");
            H.Eq(r.StateAfter.Sel, 0, "主线焦点");
            StoryCheck.LineIs(r, 1, 0);
            StoryCheck.StationIs(r, 1, 0, 2);
            H.Eq(r.StateAfter.StoryLock, "null", "无自动锁定");
        });
        b.Step("06-down-side1", "5 线路表下移到支线一", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "2、支线一");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.InStations, false, "仍在线路层");
            H.Eq(r.StateAfter.Sel, 1, "线路焦点支线一");
            StoryCheck.LineIs(r, 1, 1);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.Step("07-enter-side1", "5 进入支线一", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线一，共5站，1、支线一站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.InStations, true, "站点层");
            H.Eq(r.StateAfter.LineSel, 1, "当前支线一");
            H.Eq(r.StateAfter.Sel, 0, "支线一首站");
            StoryCheck.LineIs(r, 1, 1);
            StoryCheck.StationIs(r, 1, 1, 0);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.Step("08-down-side1-2", "6 支线一向下浏览到第2站（不确认）", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "2、支线一站2，20米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.InStations, true, "仍站点层");
            H.Eq(r.StateAfter.LineSel, 1, "仍支线一");
            H.Eq(r.StateAfter.Sel, 1, "第2站");
            StoryCheck.StationIs(r, 1, 1, 1);
            H.Eq(r.StateAfter.StoryLock, "null", "无自动锁定");
        });
        b.Step("09-return-lines", "7 不确认第2站，直接长按上返回线路表", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "返回线路列表，2、支线一");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.InStations, false, "线路层");
            H.Eq(r.StateAfter.Sel, 1, "线路焦点支线一");
            H.Eq(r.StateAfter.LineSel, 1, "当前线路仍支线一");
            StoryCheck.LineIs(r, 1, 1);
            StoryCheck.StationIs(r, 1, 1, 1);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.Step("10-exit", "7 直接退出F2", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Idle", "退出到空闲");
            StoryCheck.MemoryUnchanged(r);
            StoryCheck.LineIs(r, 1, 1);
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.StationIs(r, 1, 1, 1);
        });
        b.Step("11-reopen-f2", "8 重新打开F2", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，2、支线一");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Selecting", "重开Selecting");
            H.Eq(r.StateAfter.InStations, false, "线路层");
            H.Eq(r.StateAfter.Sel, 1, "9 焦点为支线一");
            H.Eq(r.StateAfter.LineSel, 1, "当前支线一");
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("12-enter-side1-restore", "10 进入支线一", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线一，共5站，2、支线一站2，20米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.InStations, true, "站点层");
            H.Eq(r.StateAfter.LineSel, 1, "支线一");
            H.Eq(r.StateAfter.Sel, 1, "11 焦点为第2站");
            StoryCheck.StationIs(r, 1, 1, 1);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("13-return-lines", "12 返回线路列表", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "返回线路列表，2、支线一");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 1, "支线一焦点");
            StoryCheck.StationIs(r, 1, 1, 1);
        });
        b.Step("14-up-main", "13 线路表上移回主线", () => NavMenu.OnUp(), r =>
        {
            H.Speech(r, "1、主线");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "主线焦点");
            StoryCheck.LineIs(r, 1, 0);
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.StationIs(r, 1, 1, 1);
        });
        b.Step("15-enter-main-restore", "13 进入主线", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，3、主线站3，30米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.InStations, true, "站点层");
            H.Eq(r.StateAfter.LineSel, 0, "主线");
            H.Eq(r.StateAfter.Sel, 2, "14 焦点为第3站");
            H.Eq(r.StateAfter.StoryLock, "null", "无自动锁定");
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("16-return-lines", "15 为切换章节退出，先返回线路表", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "返回线路列表，1、主线");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.InStations, false, "线路层");
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("17-exit-ch1", "15 退出第一章菜单", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Idle", "Idle");
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("18-switch-ch2-open", "15 切换到第二章并打开F2", () =>
        {
            StoryFixture.Use(ch2);
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "剧情菜单，第二章，共3条线路，1、主线");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.ChapterId, 2, "当前第二章");
            H.Eq(r.StateAfter.Mode, "Selecting", "菜单Selecting");
            H.Eq(r.StateAfter.InStations, false, "线路层");
            H.Eq(r.StateAfter.Sel, 0, "第二章默认主线");
            StoryCheck.LineIs(r, 2, 0);
            StoryCheck.NoStation(r, 2, 0);
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.StationIs(r, 1, 1, 1);
        });
        b.Step("19-ch2-down-side1", "16 第二章线路表下移到支线一", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "2、支线一");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 1, "第二章支线一焦点");
            StoryCheck.LineIs(r, 2, 1);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.Step("20-ch2-enter-side1", "16 第二章进入支线一", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线一，共5站，1、支线一站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.ChapterId, 2, "第二章");
            H.Eq(r.StateAfter.InStations, true, "站点层");
            H.Eq(r.StateAfter.LineSel, 1, "支线一");
            H.Eq(r.StateAfter.Sel, 0, "第二章首站");
            StoryCheck.StationIs(r, 2, 1, 0);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.Step("21-ch2-down-station2", "16 第二章支线一下移到第2站（不确认）", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "2、支线一站2，20米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 1, "第二章第2站");
            StoryCheck.StationIs(r, 2, 1, 1);
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.StationIs(r, 1, 1, 1);
            H.Eq(r.StateAfter.StoryLock, "null", "仍无锁");
        });
        b.Step("22-ch2-return-lines", "17 第二章返回线路表", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "返回线路列表，2、支线一");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.InStations, false, "线路层");
            StoryCheck.StationIs(r, 2, 1, 1);
        });
        b.Step("23-ch2-exit", "17 退出第二章菜单", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Idle", "Idle");
            StoryCheck.StationIs(r, 2, 1, 1);
        });
        b.Step("24-return-ch1-open", "17 返回第一章并打开F2", () =>
        {
            StoryFixture.Use(ch1);
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，1、主线");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.ChapterId, 1, "回到第一章");
            H.Eq(r.StateAfter.InStations, false, "线路层");
            H.Eq(r.StateAfter.Sel, 0, "第一章主线焦点");
            StoryCheck.LineIs(r, 1, 0);
            StoryCheck.LineIs(r, 2, 1);
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.StationIs(r, 1, 1, 1);
            StoryCheck.StationIs(r, 2, 1, 1);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("25-verify-ch1-main-station3", "18 第一章进入主线，验证仍恢复第3站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，3、主线站3，30米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.ChapterId, 1, "第一章");
            H.Eq(r.StateAfter.InStations, true, "站点层");
            H.Eq(r.StateAfter.LineSel, 0, "主线");
            H.Eq(r.StateAfter.Sel, 2, "仍为第3站");
            H.Eq(r.StateAfter.StoryLock, "null", "纯浏览无锁定");
            StoryCheck.LineIs(r, 1, 0);
            StoryCheck.LineIs(r, 2, 1);
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.StationIs(r, 1, 1, 1);
            StoryCheck.StationIs(r, 2, 1, 1);
            StoryCheck.MemoryUnchanged(r);
        });
        return b.Build();
    }
}
