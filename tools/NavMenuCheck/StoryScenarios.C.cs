namespace WkAccess.NavMenuCheck;

internal static partial class StoryScenarioCatalog
{
    static void AddC(List<ScenarioSpec> list)
    {
        list.Add(C01());
        list.Add(C02());
        list.Add(C03());
        list.Add(C04());
        list.Add(C05());
        list.Add(C06());
        list.Add(C07());
        list.Add(C08());
    }

    static ScenarioSpec C01()
    {
        H.Player(0, 0, 0);
        var ch1 = StoryFixture.Standard(1, "第一章");
        var ch2 = StoryFixture.Standard(2, "第二章");
        StoryFixture.Use(ch1);
        var b = Case("C01-ch1-to-ch2", "C01 第一章切到第二章：第二章首次打开用默认，第一章记忆保留且不串章");
        b.Step("open-ch1", "第一章打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("down-side1", "第一章到支线一", () => NavMenu.OnDown(), r => StoryCheck.Quiet(r));
        b.Step("down-side2", "第一章到支线二", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "3、支线二");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 2);
        });
        b.Step("enter-side2", "第一章进入支线二", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "c1-side2", "支线二站", 1, 3, chapter: 1, lineIndex: 2);
        b.Step("back-ch1", "第一章返回线路表", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("exit-ch1", "退出第一章菜单", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
        });
        b.Step("switch-ch2-open", "切到第二章并打开F2", () =>
        {
            StoryFixture.Use(ch2);
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "剧情菜单，第二章，共3条线路，1、主线");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.ChapterId, 2, "实际菜单章节为第二章");
            H.Eq(r.StateAfter.Sel, 0, "第二章无历史时默认主线首项");
            StoryCheck.LineIs(r, 2, 0);
            StoryCheck.NoStation(r, 2, 0);
            StoryCheck.LineIs(r, 1, 2);
            StoryCheck.StationIs(r, 1, 2, 2);
        });
        b.Step("enter-ch2-main", "第二章进入主线默认首站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，1、主线站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.ChapterId, 2, "仍为第二章");
            StoryCheck.StationIs(r, 2, 0, 0);
            StoryCheck.StationIs(r, 1, 2, 2);
            StoryCheck.LineIs(r, 1, 2);
        });
        return b.Build();
    }

    static ScenarioSpec C02()
    {
        H.Player(0, 0, 0);
        var ch1 = StoryFixture.Standard(1, "第一章");
        var ch2 = StoryFixture.Standard(2, "第二章");
        StoryFixture.Use(ch1);
        var b = Case("C02-return-to-ch1", "C02 第二章浏览后返回第一章：第一章恢复原第3站，第二章第4站记录仍保留");
        b.Step("open-ch1", "第一章打开", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter-ch1-main", "第一章进主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "c1-main", "主线站", 1, 3, chapter: 1, lineIndex: 0);
        b.Step("back-ch1", "第一章返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("exit-ch1", "退出第一章", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("switch-ch2-open", "切第二章打开", () =>
        {
            StoryFixture.Use(ch2);
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "剧情菜单，第二章，共3条线路，1、主线");
            StoryCheck.Quiet(r);
        });
        b.Step("enter-ch2-main", "第二章进主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "c2-main", "主线站", 1, 4, chapter: 2, lineIndex: 0);
        b.Step("back-ch2", "第二章返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("exit-ch2", "退出第二章", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("switch-ch1-open", "切回第一章打开", () =>
        {
            StoryFixture.Use(ch1);
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，1、主线");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.ChapterId, 1, "菜单实际章节第一章");
            StoryCheck.LineIs(r, 1, 0);
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.StationIs(r, 2, 0, 3);
        });
        b.Step("enter-ch1-restored", "第一章进入主线恢复第3站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，3、主线站3，30米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.ChapterId, 1, "验证第一章");
            H.Eq(r.StateAfter.Sel, 2, "第一章恢复第3站");
            StoryCheck.StationIs(r, 2, 0, 3);
        });
        b.Step("back-ch1-again", "第一章返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("exit-ch1-again", "退出第一章", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("switch-ch2-again", "再次切回第二章", () =>
        {
            StoryFixture.Use(ch2);
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第二章，共3条线路，1、主线",
                "进入主线，共10站，4、主线站4，40米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.ChapterId, 2, "验证第二章");
            H.Eq(r.StateAfter.Sel, 3, "第二章仍保留第4站");
            StoryCheck.StationIs(r, 2, 0, 3);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        return b.Build();
    }

    static ScenarioSpec C03()
    {
        H.Player(0, 0, 0);
        var ch1 = StoryFixture.Standard(1, "第一章", main: 10);
        var ch2 = StoryFixture.Standard(2, "第二章", main: 20);
        var ch3 = StoryFixture.Standard(3, "第三章", main: 30);
        StoryFixture.Use(ch1);
        var b = Case("C03-three-chapters-10-20-30", "C03 三章主线分别浏览到第10/20/30站，切回后各自恢复且记录仍保留");
        b.Step("open-ch1", "第一章打开", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter-ch1", "第一章进主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "ch1-main", "主线站", 1, 10, chapter: 1, lineIndex: 0);
        b.Step("back-ch1", "第一章返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("exit-ch1", "退出第一章", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("switch-open-ch2", "切第二章并打开", () =>
        {
            StoryFixture.Use(ch2);
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "剧情菜单，第二章，共3条线路，1、主线");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 9);
            StoryCheck.NoStation(r, 2, 0);
        });
        b.Step("enter-ch2", "第二章进20站主线", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共20站，1、主线站1，10米");
            StoryCheck.Quiet(r);
        });
        StoryCheck.BrowseDown(b, "ch2-main", "主线站", 1, 20, chapter: 2, lineIndex: 0);
        b.Step("back-ch2", "第二章返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("exit-ch2", "退出第二章", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("switch-open-ch3", "切第三章并打开", () =>
        {
            StoryFixture.Use(ch3);
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "剧情菜单，第三章，共3条线路，1、主线");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 9);
            StoryCheck.StationIs(r, 2, 0, 19);
            StoryCheck.NoStation(r, 3, 0);
        });
        b.Step("enter-ch3", "第三章进30站主线", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共30站，1、主线站1，10米");
            StoryCheck.Quiet(r);
        });
        StoryCheck.BrowseDown(b, "ch3-main", "主线站", 1, 30, chapter: 3, lineIndex: 0);
        b.Step("back-ch3", "第三章返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("exit-ch3", "退出第三章", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("return-ch1-enter", "回第一章打开并进主线恢复第10站", () =>
        {
            StoryFixture.Use(ch1);
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第一章，共3条线路，1、主线",
                "进入主线，共10站，10、主线站10，100米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.ChapterId, 1, "第一章");
            H.Eq(r.StateAfter.Sel, 9, "第一章恢复第10站");
            StoryCheck.StationIs(r, 1, 0, 9);
            StoryCheck.StationIs(r, 2, 0, 19);
            StoryCheck.StationIs(r, 3, 0, 29);
        });
        b.Step("exit-ch1-check", "退出后核对三章记录仍在", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "返回线路列表，1、主线", "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 9);
            StoryCheck.StationIs(r, 2, 0, 19);
            StoryCheck.StationIs(r, 3, 0, 29);
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("return-ch2-verify", "回第二章验证第20站仍保留", () =>
        {
            StoryFixture.Use(ch2);
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第二章，共3条线路，1、主线",
                "进入主线，共20站，20、主线站20，200米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 19, "第二章恢复第20站");
            H.Eq(r.StateAfter.ChapterId, 2, "第二章菜单身份");
        });
        b.Step("leave-ch2", "离开第二章", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnUpLongPress();
        }, r => { H.Speech(r, "返回线路列表，1、主线", "退出导航"); StoryCheck.Quiet(r); });
        b.Step("return-ch3-verify", "回第三章验证第30站仍保留", () =>
        {
            StoryFixture.Use(ch3);
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第三章，共3条线路，1、主线",
                "进入主线，共30站，30、主线站30，300米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 29, "第三章恢复第30站");
            H.Eq(r.StateAfter.ChapterId, 3, "第三章菜单身份");
        });
        return b.Build();
    }

    static ScenarioSpec C04()
    {
        H.Player(0, 0, 0);
        var ch1 = StoryFixture.Chapter(1, "第一章",
            StoryFixture.MakeLine("甲章起始线", "甲站", "c4a0", 2),
            StoryFixture.MakeLine("甲章目标线", "甲站", "c4a1", 4));
        var ch2 = StoryFixture.Chapter(2, "第二章",
            StoryFixture.MakeLine("乙章起始线", "乙站", "c4b0", 2),
            StoryFixture.MakeLine("乙章目标线", "乙站", "c4b1", 4));
        StoryFixture.Use(ch1);
        var b = Case("C04-same-line-index-different-chapter", "C04 两章线路显示名不同但序号同为2：线路与站点记忆按章节和序号独立");
        b.Step("open-ch1", "第一章打开", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("ch1-down-line2", "第一章到第2条线路", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "2、甲章目标线");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 1);
        });
        b.Step("ch1-enter-line2", "第一章进入第2条线路", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "c4a", "甲站", 1, 2, chapter: 1, lineIndex: 1);
        b.Step("ch1-back", "第一章返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("ch1-exit", "退出第一章", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("switch-ch2-open", "切第二章打开", () =>
        {
            StoryFixture.Use(ch2);
            NavMenu.OnUpLongPress();
            NavMenu.OnDown();
        }, r =>
        {
            H.Speech(r, "剧情菜单，第二章，共2条线路，1、乙章起始线", "2、乙章目标线");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 2, 1);
            StoryCheck.NoStation(r, 2, 1);
            StoryCheck.StationIs(r, 1, 1, 1);
        });
        b.Step("ch2-enter-line2", "第二章进入同序号第2条线路", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入乙章目标线，共4站，1、乙站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "第二章同序号线路仍默认首站");
            StoryCheck.StationIs(r, 1, 1, 1);
        });
        StoryCheck.BrowseDown(b, "c4b", "乙站", 1, 4, chapter: 2, lineIndex: 1);
        b.Step("ch2-back", "第二章返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("ch2-exit", "退出第二章", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("return-ch1-enter", "回第一章进入同序号线路恢复第2站", () =>
        {
            StoryFixture.Use(ch1);
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第一章，共2条线路，2、甲章目标线",
                "进入甲章目标线，共4站，2、甲站2，20米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.ChapterId, 1, "第一章菜单");
            H.Eq(r.StateAfter.Sel, 1, "第一章第2条线路恢复第2站");
            StoryCheck.StationIs(r, 1, 1, 1);
            StoryCheck.StationIs(r, 2, 1, 3);
        });
        return b.Build();
    }

    static ScenarioSpec C05()
    {
        H.Player(0, 0, 0);
        var ch1 = StoryFixture.Standard(1, "第一章");
        var ch2 = StoryFixture.Standard(2, "第二章");
        StoryFixture.Use(ch1);
        var b = Case("C05-same-line-names-different-chapter", "C05 两章都有同名主线/支线一：按本章身份独立保存同名线路中的站点");
        b.Step("open-ch1", "第一章打开", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("ch1-down-side1", "第一章到支线一", () => NavMenu.OnDown(), r => StoryCheck.Quiet(r));
        b.Step("ch1-enter-side1", "第一章进支线一", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "c5a", "支线一站", 1, 2, chapter: 1, lineIndex: 1);
        b.Step("ch1-back", "第一章返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("ch1-exit", "退出第一章", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("ch2-open-down-enter", "第二章打开并进同名支线一", () =>
        {
            StoryFixture.Use(ch2);
            NavMenu.OnUpLongPress();
            NavMenu.OnDown();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第二章，共3条线路，1、主线",
                "2、支线一",
                "进入支线一，共5站，1、支线一站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.ChapterId, 2, "第二章");
            H.Eq(r.StateAfter.Sel, 0, "第二章同名支线默认首站");
            StoryCheck.StationIs(r, 1, 1, 1);
            StoryCheck.StationIs(r, 2, 1, 0);
        });
        StoryCheck.BrowseDown(b, "c5b", "支线一站", 1, 4, chapter: 2, lineIndex: 1);
        b.Step("ch2-back", "第二章返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("ch2-exit", "退出第二章", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("return-ch1-enter", "回第一章同名支线一恢复第2站", () =>
        {
            StoryFixture.Use(ch1);
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第一章，共3条线路，2、支线一",
                "进入支线一，共5站，2、支线一站2，20米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.ChapterId, 1, "第一章");
            H.Eq(r.StateAfter.Sel, 1, "第一章同名支线恢复第2站");
            StoryCheck.StationIs(r, 1, 1, 1);
            StoryCheck.StationIs(r, 2, 1, 3);
        });
        return b.Build();
    }

    static ScenarioSpec C06()
    {
        H.Player(0, 0, 0);
        var ch1 = StoryFixture.Standard(1, "第一章");
        StoryFixture.Use(ch1);
        var b = Case("C06-chapter-unknown", "C06 章节暂时无法识别：原错误反馈保持，所有章节的记忆不被污染或清空");
        b.Step("open", "第一章打开", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter-main", "进主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "c6-main", "主线站", 1, 3, chapter: 1, lineIndex: 0);
        b.Step("exit", "退出", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "返回线路列表，1、主线", "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.Step("unknown-open", "章节来源暂时未知时尝试打开", () =>
        {
            NavTestState.CurrentChapter = 0;
            NavTestState.Chapter = null;
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "不知道现在在第几章，无法推荐剧情站点");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Idle", "保持空闲");
            StoryCheck.MemoryUnchanged(r);
            StoryCheck.LineIs(r, 1, 0);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.Step("restore-open-enter", "识别恢复后重开进主线仍恢复第3站", () =>
        {
            StoryFixture.Use(ch1);
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第一章，共3条线路，1、主线",
                "进入主线，共10站，3、主线站3，30米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 2, "原记录保留");
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        return b.Build();
    }

    static ScenarioSpec C07()
    {
        H.Player(0, 0, 0);
        var ch1 = StoryFixture.Standard(1, "第一章");
        var ch2 = StoryFixture.Standard(2, "第二章");
        StoryFixture.Use(ch1);
        var b = Case("C07-old-menu-during-chapter-change", "C07 菜单打开期间切图：旧菜单后续浏览只记入打开时第一章，不写入新第二章");
        b.Step("open-ch1", "第一章打开", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter-main", "进第一章主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "c7-ch1-main", "主线站", 1, 2, chapter: 1, lineIndex: 0);
        b.Step("switch-map-keep-menu", "模拟换图期间当前章节变成第二章、旧菜单仍在", () =>
        {
            StoryFixture.Use(ch2);
        }, r =>
        {
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Selecting", "旧菜单仍开");
            H.Eq(r.StateAfter.ChapterId, 1, "菜单仍保存第一章身份");
            H.Eq(r.StateAfter.InStations, true, "仍第一章主线站点表");
            StoryCheck.StationIs(r, 1, 0, 1);
            StoryCheck.NoStation(r, 2, 0);
        });
        b.Step("old-menu-down", "旧菜单继续下移到第一章第3站", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "3、主线站3，30米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.ChapterId, 1, "仍第一章菜单");
            StoryCheck.LineIs(r, 1, 0);
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.NoStation(r, 2, 0);
            StoryCheck.LineIsAbsent(r, 2);
        });
        b.Step("close-old-menu", "关闭旧第一章菜单", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "返回线路列表，1、主线", "退出导航");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Idle", "旧菜单关闭");
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.LineIsAbsent(r, 2);
        });
        b.Step("open-ch2", "当前第二章打开菜单", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第二章，共3条线路，1、主线");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.ChapterId, 2, "新菜单第二章");
            H.Eq(r.StateAfter.Sel, 0, "第二章默认主线");
            StoryCheck.LineIs(r, 2, 0);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.Step("enter-ch2-main", "第二章进主线默认首站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，1、主线站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "第二章首站");
            StoryCheck.StationIs(r, 2, 0, 0);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.Step("exit-ch2", "退出第二章", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "返回线路列表，1、主线", "退出导航");
            StoryCheck.Quiet(r);
        });
        b.Step("return-ch1-verify", "回第一章验证旧菜单记下的第3站仍正确", () =>
        {
            StoryFixture.Use(ch1);
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第一章，共3条线路，1、主线",
                "进入主线，共10站，3、主线站3，30米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.ChapterId, 1, "第一章");
            H.Eq(r.StateAfter.Sel, 2, "第一章恢复第3站");
            StoryCheck.StationIs(r, 2, 0, 0);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        return b.Build();
    }

    static ScenarioSpec C08()
    {
        H.Player(0, 0, 0);
        var ch = StoryFixture.Standard(1, "第一章");
        StoryFixture.Use(ch);
        var b = Case("C08-history-out-of-new-data", "C08 历史位置超出新的章节数据范围：线路和站点均安全回落首项并归一化");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter-main", "进主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "seed-main", "主线站", 1, 10, chapter: 1, lineIndex: 0);
        b.Step("back-main", "主线返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("down-side1", "到支线一", () => NavMenu.OnDown(), r => StoryCheck.Quiet(r));
        b.Step("down-side2", "到支线二", () => NavMenu.OnDown(), r => StoryCheck.Quiet(r));
        b.Step("enter-side2", "进支线二", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "seed-side2", "支线二站", 1, 3, chapter: 1, lineIndex: 2);
        b.Step("back-side2", "支线二返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("exit", "退出F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("replace-with-shorter-chapter-data", "同一章的新数据只剩1条线路、2个主线站", () =>
        {
            ch.Lines.RemoveAt(2);
            ch.Lines.RemoveAt(1);
            ch.Lines[0].Route.RemoveRange(2, ch.Lines[0].Route.Count - 2);
        }, r =>
        {
            H.Eq(ch.Lines.Count, 1, "只剩一条线路");
            H.Eq(ch.Lines[0].Route.Count, 2, "主线缩短为两站");
            StoryCheck.LineIs(r, 1, 2);
            StoryCheck.StationIs(r, 1, 0, 9);
        });
        b.Step("reopen-fallback-line", "重开时旧线路下标2越界回退首条", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共1条线路，1、主线");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "线路回退0");
            H.Eq(r.StateAfter.LineSel, 0, "当前线路0");
            H.Eq(r.StateAfter.MenuCount, 1, "一条线路");
            StoryCheck.LineIs(r, 1, 0);
        });
        b.Step("enter-fallback-station", "进主线时旧站点下标9越界回退首站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共2站，1、主线站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "站点回退0");
            H.Eq(r.StateAfter.MenuCount, 2, "两站");
            StoryCheck.StationIs(r, 1, 0, 0);
            H.Eq(r.StateAfter.StoryLock, "null", "越界恢复不锁定");
        });
        return b.Build();
    }
}
