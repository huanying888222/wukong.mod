namespace WkAccess.NavMenuCheck;

internal static partial class StoryScenarioCatalog
{
    static void AddB(List<ScenarioSpec> list)
    {
        list.Add(B01());
        list.Add(B02());
        list.Add(B03());
        list.Add(B04());
        list.Add(B05());
        list.Add(B06());
        list.Add(B07());
        list.Add(B08());
    }

    static ScenarioSpec B01()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("B01-main-and-side-independent", "B01 主线第10站与支线一第5站分别记忆，互不串站");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter-main", "进入主线", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，1、主线站1，10米");
            StoryCheck.Quiet(r);
        });
        StoryCheck.BrowseDown(b, "main", "主线站", 1, 10, chapter: 1, lineIndex: 0);
        b.Step("main-to-lines", "主线第10站长按上返回", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "返回线路列表，1、主线");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 9);
        });
        b.Step("lines-to-side1", "线路表下移到支线一", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "2、支线一");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 1);
            StoryCheck.StationIs(r, 1, 0, 9);
        });
        b.Step("enter-side1", "进入支线一，默认首站而不是串用主线第10站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线一，共5站，1、支线一站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "支线一首站");
            StoryCheck.LineIs(r, 1, 1);
            StoryCheck.StationIs(r, 1, 1, 0);
            StoryCheck.StationIs(r, 1, 0, 9);
        });
        StoryCheck.BrowseDown(b, "side1", "支线一站", 1, 5, chapter: 1, lineIndex: 1);
        b.Step("side1-to-lines", "支线一第5站返回", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "返回线路列表，2、支线一");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 1, "返回当前支线一");
            StoryCheck.StationIs(r, 1, 0, 9);
            StoryCheck.StationIs(r, 1, 1, 4);
        });
        b.Step("exit", "退出F2", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("reopen", "重开定位上次线路支线一", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，2、支线一");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.InStations, false, "重开在线路表");
            H.Eq(r.StateAfter.Sel, 1, "重开焦点支线一");
            StoryCheck.LineIs(r, 1, 1);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("enter-side1-restored", "进支线一恢复第5站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线一，共5站，5、支线一站5，50米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 4, "支线一恢复第5站");
            StoryCheck.StationIs(r, 1, 0, 9);
            StoryCheck.StationIs(r, 1, 1, 4);
        });
        b.Step("back-to-lines", "返回线路表", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "返回线路列表，2、支线一");
            StoryCheck.Quiet(r);
        });
        b.Step("up-to-main", "上移到主线", () => NavMenu.OnUp(), r =>
        {
            H.Speech(r, "1、主线");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 0);
        });
        b.Step("enter-main-restored", "进主线恢复第10站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，10、主线站10，100米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 9, "主线恢复第10站");
            StoryCheck.StationIs(r, 1, 0, 9);
            StoryCheck.StationIs(r, 1, 1, 4);
            H.Eq(r.StateAfter.StoryLock, "null", "纯浏览恢复不锁定");
        });
        return b.Build();
    }

    static ScenarioSpec B02()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("B02-three-lines-independent", "B02 主线、支线一、支线二三条线路的站点位置分别保存和恢复");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter-main", "进入主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "main", "主线站", 1, 3, chapter: 1, lineIndex: 0);
        b.Step("back-main", "主线返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("down-side1", "线路下移到支线一", () => NavMenu.OnDown(), r => StoryCheck.Quiet(r));
        b.Step("enter-side1", "进入支线一", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "side1", "支线一站", 1, 4, chapter: 1, lineIndex: 1);
        b.Step("back-side1", "支线一返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("down-side2", "线路下移到支线二", () => NavMenu.OnDown(), r => StoryCheck.Quiet(r));
        b.Step("enter-side2", "进入支线二", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "side2", "支线二站", 1, 2, chapter: 1, lineIndex: 2);
        b.Step("back-side2", "支线二返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("exit", "退出F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("reopen-side2", "重开应定位支线二", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，3、支线二");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 2, "重开定位支线二");
        });
        b.Step("enter-side2-restore", "支线二恢复第2站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线二，共3站，2、支线二站2，20米");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 2, 1);
            StoryCheck.StationIs(r, 1, 1, 3);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.Step("back-to-lines", "返回线路表", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("up-to-side1", "上移到支线一", () => NavMenu.OnUp(), r => StoryCheck.Quiet(r));
        b.Step("enter-side1-restore", "支线一恢复第4站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线一，共5站，4、支线一站4，40米");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 1, 3);
        });
        b.Step("back-to-lines2", "返回线路表", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("up-to-main", "上移到主线", () => NavMenu.OnUp(), r => StoryCheck.Quiet(r));
        b.Step("enter-main-restore", "主线恢复第3站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，3、主线站3，30米");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.StationIs(r, 1, 1, 3);
            StoryCheck.StationIs(r, 1, 2, 1);
        });
        return b.Build();
    }

    static ScenarioSpec B03()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("B03-repeated-switch", "B03 反复切换主线与支线一，两个站点位置不互相覆盖");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter-main", "进入主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "main", "主线站", 1, 2, chapter: 1, lineIndex: 0);
        b.Step("back-main1", "主线返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("down-side1", "下移到支线一", () => NavMenu.OnDown(), r => StoryCheck.Quiet(r));
        b.Step("enter-side1", "进入支线一", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "side1", "支线一站", 1, 4, chapter: 1, lineIndex: 1);
        b.Step("back-side1", "支线一返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("up-to-main", "回到主线", () => NavMenu.OnUp(), r => StoryCheck.Quiet(r));
        b.Step("enter-main-restore", "主线恢复第2站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，2、主线站2，20米");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 1);
            StoryCheck.StationIs(r, 1, 1, 3);
        });
        b.Step("back-main2", "再次从主线返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("down-side1-again", "再次到支线一", () => NavMenu.OnDown(), r => StoryCheck.Quiet(r));
        b.Step("enter-side1-restore", "支线一仍恢复第4站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线一，共5站，4、支线一站4，40米");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 1);
            StoryCheck.StationIs(r, 1, 1, 3);
        });
        b.Step("back-side1-again", "返回线路表", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("up-to-main-again", "回主线", () => NavMenu.OnUp(), r => StoryCheck.Quiet(r));
        b.Step("enter-main-again", "主线再次恢复第2站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，2、主线站2，20米");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 1);
            StoryCheck.StationIs(r, 1, 1, 3);
        });
        return b.Build();
    }

    static ScenarioSpec B04()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("B04-different-station-counts", "B04 10/5/3 三种站点数量不同：各线路按自身长度校验并恢复");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter-main", "进入10站主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "main", "主线站", 1, 10, chapter: 1, lineIndex: 0);
        b.Step("back-main", "主线返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("down-side1", "到5站支线一", () => NavMenu.OnDown(), r => StoryCheck.Quiet(r));
        b.Step("enter-side1", "进支线一首站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线一，共5站，1、支线一站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "主线下标9不能串入5站支线");
            H.Eq(r.StateAfter.MenuCount, 5, "支线一共有5站");
        });
        StoryCheck.BrowseDown(b, "side1", "支线一站", 1, 5, chapter: 1, lineIndex: 1);
        b.Step("back-side1", "支线一返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("down-side2", "到3站支线二", () => NavMenu.OnDown(), r => StoryCheck.Quiet(r));
        b.Step("enter-side2", "进支线二首站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线二，共3站，1、支线二站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "未访问支线二从首站开始");
            H.Eq(r.StateAfter.MenuCount, 3, "支线二有3站");
        });
        StoryCheck.BrowseDown(b, "side2", "支线二站", 1, 3, chapter: 1, lineIndex: 2);
        b.Step("back-side2", "支线二返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("up-side1", "上移到支线一", () => NavMenu.OnUp(), r => StoryCheck.Quiet(r));
        b.Step("enter-side1-restore", "支线一恢复第5站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线一，共5站，5、支线一站5，50米");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 9);
            StoryCheck.StationIs(r, 1, 1, 4);
            StoryCheck.StationIs(r, 1, 2, 2);
        });
        b.Step("back-side1-again", "再次返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("up-main", "上移到主线", () => NavMenu.OnUp(), r => StoryCheck.Quiet(r));
        b.Step("enter-main-restore", "主线恢复第10站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，10、主线站10，100米");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 9);
        });
        return b.Build();
    }

    static ScenarioSpec B05()
    {
        H.Player(0, 0, 0);
        var same = StoryFixture.Chapter(1, "同名站章",
            StoryFixture.MakeLine("主线", "同名站", "b5l0", 4),
            StoryFixture.MakeLine("支线一", "同名站", "b5l1", 4));
        StoryFixture.Use(same);
        var b = Case("B05-same-station-names", "B05 不同线路存在同名站点：按章节/线路/下标独立，不依赖显示名称");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter-main", "进入主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "main", "同名站", 1, 3, chapter: 1, lineIndex: 0);
        b.Step("back-main", "主线返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("down-side1", "到支线一", () => NavMenu.OnDown(), r => StoryCheck.Quiet(r));
        b.Step("enter-side1", "进入支线一首站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线一，共4站，1、同名站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "同名站不能串用主线的第3站");
        });
        StoryCheck.BrowseDown(b, "side1", "同名站", 1, 2, chapter: 1, lineIndex: 1);
        b.Step("back-side1", "支线一返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("up-main", "上移到主线", () => NavMenu.OnUp(), r => StoryCheck.Quiet(r));
        b.Step("enter-main-restore", "主线同名站恢复第3站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共4站，3、同名站3，30米");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.StationIs(r, 1, 1, 1);
        });
        b.Step("back-main2", "再次返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("down-side1-again", "再次到支线一", () => NavMenu.OnDown(), r => StoryCheck.Quiet(r));
        b.Step("enter-side1-restore", "支线一同名站恢复第2站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线一，共4站，2、同名站2，20米");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.StationIs(r, 1, 1, 1);
        });
        return b.Build();
    }

    static ScenarioSpec B06()
    {
        H.Player(0, 0, 0);
        var ch = StoryFixture.Chapter(1, "第一章",
            StoryFixture.MakeLine("主线", "主线站", "b6l0", 2),
            StoryFixture.MakeLine("支线一", "支线一站", "b6l1", 2),
            StoryFixture.MakeLine("支线二", "支线二站", "b6l2", 2),
            StoryFixture.MakeLine("支线三", "支线三站", "b6l3", 3));
        StoryFixture.Use(ch);
        var b = Case("B06-browse-side-without-enter", "B06 只浏览支线三但不进入、不确认，退出后重开仍定位支线三");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共4条线路，1、主线");
            StoryCheck.Quiet(r);
        });
        b.Step("down-side1", "到支线一", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "2、支线一");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 1);
        });
        b.Step("down-side2", "到支线二", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "3、支线二");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 2);
        });
        b.Step("down-side3", "到支线三但不确认", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "4、支线三");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 3);
            H.Eq(r.StateAfter.InStations, false, "未进入支线三");
            H.Eq(r.StateAfter.Sel, 3, "焦点停在支线三");
            H.Eq(r.StateAfter.StationMemory.Count, 0, "只浏览线路不得写任何站点记忆");
            StoryCheck.NoStation(r, 1, 3);
        });
        b.Step("exit", "退出", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("reopen", "重开定位支线三", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共4条线路，4、支线三");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Selecting", "重开");
            H.Eq(r.StateAfter.Sel, 3, "恢复支线三");
            H.Eq(r.StateAfter.LineSel, 3, "当前线路支线三");
            H.Eq(r.StateAfter.StationMemory.Count, 0, "仍未写站点记忆");
            StoryCheck.LineIs(r, 1, 3);
        });
        return b.Build();
    }

    static ScenarioSpec B07()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("B07-side-exit-reopen", "B07 进入支线一浏览到第3站后直接退出，重开先回支线一，进入恢复第3站");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("down-side1", "线路到支线一", () => NavMenu.OnDown(), r => StoryCheck.Quiet(r));
        b.Step("enter-side1", "进入支线一", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线一，共5站，1、支线一站1，10米");
            StoryCheck.Quiet(r);
        });
        StoryCheck.BrowseDown(b, "side1", "支线一站", 1, 3, chapter: 1, lineIndex: 1);
        b.Step("back", "不确认返回线路表", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "返回线路列表，2、支线一");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 1, "保持支线一");
        });
        b.Step("exit", "退出F2", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 1);
            StoryCheck.StationIs(r, 1, 1, 2);
        });
        b.Step("reopen", "重开回到支线一", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，2、支线一");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 1, "恢复支线一线路焦点");
        });
        b.Step("reenter", "进入支线一恢复第3站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线一，共5站，3、支线一站3，30米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 2, "恢复第3站");
            StoryCheck.StationIs(r, 1, 1, 2);
        });
        return b.Build();
    }

    static ScenarioSpec B08()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("B08-return-keeps-line-and-station", "B08 从支线一站点表返回线路表保持支线一线位置，且不污染站点记忆");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("down-side1", "到支线一", () => NavMenu.OnDown(), r => StoryCheck.Quiet(r));
        b.Step("enter-side1", "进入支线一", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "side1", "支线一站", 1, 4, chapter: 1, lineIndex: 1);
        b.StepResult<bool>("return-side1", "站点表退格返回线路表", () => NavMenu.OnBackspace(), r =>
        {
            H.Eq(r.ReturnValue, "true", "退格返回值");
            H.Speech(r, "返回线路列表，2、支线一");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Selecting", "在线路表");
            H.Eq(r.StateAfter.InStations, false, "离开站点表");
            H.Eq(r.StateAfter.Sel, 1, "线路焦点支线一");
            H.Eq(r.StateAfter.LineSel, 1, "当前线路仍支线一");
            H.Eq(r.StateAfter.MenuCount, 3, "回到线路数3");
            StoryCheck.LineIs(r, 1, 1);
            StoryCheck.StationIs(r, 1, 1, 3);
            StoryCheck.NoStation(r, 1, 0);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("exit", "退出F2", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 1, 3);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("reopen", "重开定位支线一", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，2、支线一");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 1, "重开焦点支线一");
        });
        b.Step("reenter", "进入支线一恢复第4站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线一，共5站，4、支线一站4，40米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 3, "恢复第4站");
            StoryCheck.StationIs(r, 1, 1, 3);
            StoryCheck.NoStation(r, 1, 0);
        });
        return b.Build();
    }
}
