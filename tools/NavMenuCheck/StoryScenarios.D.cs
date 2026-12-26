namespace WkAccess.NavMenuCheck;

internal static partial class StoryScenarioCatalog
{
    static void AddD(List<ScenarioSpec> list)
    {
        list.Add(D01());
        list.Add(D02());
        list.Add(D03());
        list.Add(D04());
        list.Add(D05());
        list.Add(D06());
        list.Add(D07());
        list.Add(D08());
        list.Add(D09());
        list.Add(D10());
    }

    static ScenarioSpec D01()
    {
        H.Player(0, 0, 0);
        var ch = StoryFixture.Chapter(1, "第一章",
            StoryFixture.MakeLine("主线", "主线站", "d1l0", 2),
            H.Line("空线路"),
            StoryFixture.MakeLine("支线", "支线站", "d1l2", 2));
        StoryFixture.Use(ch);
        var b = Case("D01-empty-line", "D01 空线路：提示保持，仍停原线路，不写站点记忆，后续移动/重开/其它线路不受污染");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，1、主线");
            StoryCheck.Quiet(r);
        });
        b.Step("down-empty", "线路移到空线路", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "2、空线路");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 1, "空线路下标1");
            StoryCheck.LineIs(r, 1, 1);
        });
        b.Step("enter-empty", "尝试进入空线路", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "该线路没有站点");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Selecting", "仍在菜单");
            H.Eq(r.StateAfter.InStations, false, "不进站点表");
            H.Eq(r.StateAfter.Sel, 1, "仍停在原空线路");
            H.Eq(r.StateAfter.LineSel, 1, "当前线路仍是原空线路");
            H.Eq(r.StateAfter.MenuCount, 3, "恢复线路总数");
            StoryCheck.LineIs(r, 1, 1);
            StoryCheck.NoStation(r, 1, 1);
            H.Eq(r.StateAfter.StoryLock, "null", "不锁定");
        });
        b.Step("after-empty-down", "空线路后向下到支线", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "3、支线");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 2, "移动正常");
            StoryCheck.LineIs(r, 1, 2);
            StoryCheck.NoStation(r, 1, 1);
        });
        b.Step("back-to-empty", "向上回空线路", () => NavMenu.OnUp(), r =>
        {
            H.Speech(r, "2、空线路");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 1, "回原空线路");
            StoryCheck.LineIs(r, 1, 1);
        });
        b.Step("exit", "退出F2", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 1);
            StoryCheck.NoStation(r, 1, 1);
        });
        b.Step("reopen", "重开仍定位空线路", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，2、空线路");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 1, "重开空线路焦点");
            StoryCheck.LineIs(r, 1, 1);
            StoryCheck.NoStation(r, 1, 1);
        });
        b.Step("up-main", "上移到主线", () => NavMenu.OnUp(), r =>
        {
            H.Speech(r, "1、主线");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 0);
        });
        b.Step("enter-main", "进入主线仍默认首站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共2站，1、主线站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "主线首站");
            StoryCheck.NoStation(r, 1, 1);
            StoryCheck.StationIs(r, 1, 0, 0);
        });
        return b.Build();
    }

    static ScenarioSpec D02()
    {
        H.Player(0, 0, 0);
        var ch = StoryFixture.Chapter(1, "空章");
        StoryFixture.Use(ch);
        var b = Case("D02-empty-chapter-and-empty-only-line", "D02 章节没有线路时失败保持；唯一线路为空时进站失败但不崩、不写站点");
        b.Step("open-no-lines", "空章节打开F2", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情数据加载失败");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Idle", "空章节不进入菜单");
            H.Eq(r.StateAfter.LineMemory.Count, 0, "不写线路记忆");
            H.Eq(r.StateAfter.StationMemory.Count, 0, "不写站点记忆");
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("install-empty-only-line", "换成只有一条空线路的章节数据", () =>
        {
            ch.Lines.Add(H.Line("唯一空线路"));
        }, r =>
        {
            H.Eq(ch.Lines.Count, 1, "已有一条空线路");
            StoryCheck.MemoryUnchanged(r);
        });
        b.Step("open-only-empty-line", "打开只有空线路的章", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，空章，共1条线路，1、唯一空线路");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Selecting", "线路表可开");
            H.Eq(r.StateAfter.Sel, 0, "唯一空线路首项");
            StoryCheck.LineIs(r, 1, 0);
            StoryCheck.NoStation(r, 1, 0);
        });
        b.Step("enter-only-empty", "尝试进入唯一空线路", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "该线路没有站点");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Selecting", "保持菜单");
            H.Eq(r.StateAfter.InStations, false, "不进入站点表");
            H.Eq(r.StateAfter.Sel, 0, "仍在线路首项");
            H.Eq(r.StateAfter.LineSel, 0, "仍为原线路");
            H.Eq(r.StateAfter.MenuCount, 1, "线路项数1");
            StoryCheck.NoStation(r, 1, 0);
            H.Eq(r.StateAfter.StoryLock, "null", "不锁定");
        });
        b.Step("exit", "退出", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.MemoryUnchanged(r);
        });
        return b.Build();
    }

    static ScenarioSpec D03()
    {
        H.Player(0, 0, 0);
        var ch = StoryFixture.Chapter(1, "单线章",
            StoryFixture.MakeLine("唯一线路", "唯一线站", "d3l0", 3));
        StoryFixture.Use(ch);
        var b = Case("D03-single-line", "D03 只有一条线路：上下移动仍合法记录首项，进入站点表恢复正常");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，单线章，共1条线路，1、唯一线路");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 0);
        });
        b.Step("down-same", "单线路下移仍首项", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "1、唯一线路");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "单线路下移后0");
            StoryCheck.LineIs(r, 1, 0);
        });
        b.Step("up-same", "单线路上移仍首项", () => NavMenu.OnUp(), r =>
        {
            H.Speech(r, "1、唯一线路");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "单线路上移后0");
            StoryCheck.LineIs(r, 1, 0);
        });
        b.Step("enter", "进入唯一线路", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入唯一线路，共3站，1、唯一线站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "站点首项");
            StoryCheck.StationIs(r, 1, 0, 0);
        });
        b.Step("station-down", "站点下移到第2站", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "2、唯一线站2，20米");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 1);
        });
        b.Step("station-up", "站点上移回第1站", () => NavMenu.OnUp(), r =>
        {
            H.Speech(r, "1、唯一线站1，10米");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 0);
        });
        b.Step("back", "返回唯一线路列表", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "返回线路列表，1、唯一线路");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "唯一线路焦点");
        });
        b.Step("reenter", "再次进入唯一线路仍恢复第1站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入唯一线路，共3站，1、唯一线站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "恢复第1站");
            StoryCheck.StationIs(r, 1, 0, 0);
        });
        return b.Build();
    }

    static ScenarioSpec D04()
    {
        H.Player(0, 0, 0);
        var only = H.Station("唯一站", "d4s0", pos: new FVector(1000, 0, 0));
        H.Resolve(only, 1000, 0, 0);
        StoryFixture.Use(StoryFixture.Chapter(1, "单站章", H.Line("唯一线路", only)));
        var b = Case("D04-single-station", "D04 只有一个站点：上下移动 modulo 1 安全，重开/重进恢复唯一站");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter", "进入唯一线路", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入唯一线路，共1站，1、唯一站，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "唯一站下标0");
            H.Eq(r.StateAfter.MenuCount, 1, "共1站");
            StoryCheck.StationIs(r, 1, 0, 0);
        });
        b.Step("down-same", "唯一站下移仍0", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "1、唯一站，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "下移仍0");
            StoryCheck.StationIs(r, 1, 0, 0);
        });
        b.Step("up-same", "唯一站上移仍0", () => NavMenu.OnUp(), r =>
        {
            H.Speech(r, "1、唯一站，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "上移仍0");
            StoryCheck.StationIs(r, 1, 0, 0);
        });
        b.Step("back", "返回线路表", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "返回线路列表，1、唯一线路");
            StoryCheck.Quiet(r);
        });
        b.Step("exit", "退出", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 0);
        });
        b.Step("reopen-enter", "重开进入恢复唯一站", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，单站章，共1条线路，1、唯一线路",
                "进入唯一线路，共1站，1、唯一站，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "恢复唯一站");
            StoryCheck.StationIs(r, 1, 0, 0);
        });
        return b.Build();
    }

    static ScenarioSpec D05()
    {
        H.Player(0, 0, 0);
        var ch = StoryFixture.Standard(1, "第一章");
        StoryFixture.Use(ch);
        var b = Case("D05-invalid-line-history", "D05 历史线路下标超出范围：安全回退第一条并归一化，不越界");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("down-side1", "到支线一", () => NavMenu.OnDown(), r => StoryCheck.Quiet(r));
        b.Step("down-side2", "到支线二下标2", () => NavMenu.OnDown(), r =>
        {
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 2);
        });
        b.Step("exit", "退出", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 2);
        });
        b.Step("shrink-lines-to-two", "章节线路由3条缩为2条，旧下标2失效", () =>
        {
            ch.Lines.RemoveAt(2);
        }, r =>
        {
            H.Eq(ch.Lines.Count, 2, "只剩两条线路");
            StoryCheck.LineIs(r, 1, 2);
        });
        b.Step("reopen", "重开回退第一条", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共2条线路，1、主线");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "线路焦点回退0");
            H.Eq(r.StateAfter.LineSel, 0, "当前线路0");
            H.Eq(r.StateAfter.MenuCount, 2, "两条线路");
            StoryCheck.LineIs(r, 1, 0);
            H.Eq(r.StateAfter.StoryLock, "null", "回退不锁定");
        });
        return b.Build();
    }

    static ScenarioSpec D06()
    {
        H.Player(0, 0, 0);
        var ch = StoryFixture.Standard(1, "第一章");
        StoryFixture.Use(ch);
        var b = Case("D06-invalid-station-history", "D06 历史站点下标超出范围：进入线路时回落首站并归一化，不越界");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter-main", "进入主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "seed", "主线站", 1, 5, chapter: 1, lineIndex: 0);
        b.Step("back", "返回线路表", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("exit", "退出", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 4);
        });
        b.Step("shrink-main-to-three", "主线路由10站缩为3站，旧下标4失效", () =>
        {
            ch.Lines[0].Route.RemoveRange(3, ch.Lines[0].Route.Count - 3);
        }, r =>
        {
            H.Eq(ch.Lines[0].Route.Count, 3, "主线只剩3站");
            StoryCheck.StationIs(r, 1, 0, 4);
        });
        b.Step("reopen-enter", "重开进主线回退首站", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第一章，共3条线路，1、主线",
                "进入主线，共3站，1、主线站1，10米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 0, "站点焦点回退0");
            H.Eq(r.StateAfter.MenuCount, 3, "共3站");
            StoryCheck.StationIs(r, 1, 0, 0);
            H.Eq(r.StateAfter.StoryLock, "null", "回退不锁定");
        });
        return b.Build();
    }

    static ScenarioSpec D07()
    {
        H.Player(0, 0, 0);
        var ch = StoryFixture.Standard(1, "第一章");
        StoryFixture.Use(ch);
        var b = Case("D07-station-count-decreases-valid-index", "D07 站点数量从10减到8：原第6站仍在范围时按新总数合法恢复，不越界不丢失");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter-main", "进主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "seed", "主线站", 1, 6, chapter: 1, lineIndex: 0);
        b.Step("back", "返回", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("exit", "退出", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 5);
        });
        b.Step("shrink-main-to-eight", "主线由10站缩为8站，旧下标5仍有效", () =>
        {
            ch.Lines[0].Route.RemoveRange(8, ch.Lines[0].Route.Count - 8);
        }, r =>
        {
            H.Eq(ch.Lines[0].Route.Count, 8, "主线变为8站");
            StoryCheck.StationIs(r, 1, 0, 5);
        });
        b.Step("reopen-enter", "重开进入主线按8站恢复第6站", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第一章，共3条线路，1、主线",
                "进入主线，共8站，6、主线站6，60米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 5, "合法下标5恢复");
            H.Eq(r.StateAfter.MenuCount, 8, "按新的8站总数");
            H.Eq(r.StateAfter.StoryLock, "null", "恢复不锁定");
            StoryCheck.StationIs(r, 1, 0, 5);
        });
        return b.Build();
    }

    static ScenarioSpec D08()
    {
        H.Player(0, 0, 0);
        var ch1 = StoryFixture.Standard(1, "第一章");
        StoryFixture.Use(ch1);
        var b = Case("D08-chapter-load-failure", "D08 章节数据加载失败：保留原反馈与空闲态，不清空也不污染任何历史");
        b.Step("open", "第一章打开", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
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
        b.Step("load-fail-open", "当前章节2但剧情表加载失败时打开", () =>
        {
            NavTestState.CurrentChapter = 2;
            NavTestState.Chapter = null;
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "剧情数据加载失败");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Mode, "Idle", "仍空闲");
            StoryCheck.MemoryUnchanged(r);
            StoryCheck.LineIs(r, 1, 0);
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.LineIsAbsent(r, 2);
        });
        b.Step("restore-open-enter", "加载恢复后第一章仍恢复第3站", () =>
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
            H.Eq(r.StateAfter.Sel, 2, "原第3站保留");
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.LineIsAbsent(r, 2);
        });
        return b.Build();
    }

    static ScenarioSpec D09()
    {
        H.Player(0, 0, 0);
        var s1 = H.Station("甲站", "d9s1", pos: new FVector(1000, 0, 0));
        var s2 = H.Station("乙站", "d9s2", pos: new FVector(2000, 0, 0));
        var s3 = H.Station("丙站", "d9s3", pos: new FVector(3000, 0, 0));
        H.Resolve(s1, 1000, 0, 0);
        H.Resolve(s2, 2000, 0, 0);
        H.Resolve(s3, 3000, 0, 0);
        StoryFixture.Use(StoryFixture.Chapter(1, "解析章", H.Line("主线", s1, s2, s3)));
        var b = Case("D09-distance-resolution-fails", "D09 恢复过程中站点目标暂无法解析：只念原有序号/站名，不抛异常、不越界、不缓存旧距离");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter", "进入主线", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共3站，1、甲站，10米");
            StoryCheck.Quiet(r);
        });
        b.Step("down-2", "下移到乙站可解析”，原格式带20米", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "2、乙站，20米");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 1);
        });
        b.Step("leave", "不确认退出", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "返回线路列表，1、主线", "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 1);
        });
        b.Step("make-b-unresolvable", "模拟再次打开前乙站暂无法解析", () =>
        {
            NavTestState.AddResolve(s2, null);
        }, r => StoryCheck.StationIs(r, 1, 0, 1));
        b.Step("reopen-enter", "重开进主线恢复乙站，只念序号和站名", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，解析章，共1条线路，1、主线",
                "进入主线，共3站，2、乙站");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 1, "乙站下标1");
            H.Eq(r.StateAfter.InStations, true, "站点表仍正常");
            StoryCheck.StationIs(r, 1, 0, 1);
            H.Eq(r.StateAfter.StoryLock, "null", "解析失败恢复不锁定");
        });
        b.Step("up-other-station", "上移到仍可解析的甲站，按当前坐标正常念10米", () => NavMenu.OnUp(), r =>
        {
            H.Speech(r, "1、甲站，10米");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 0);
        });
        return b.Build();
    }

    static ScenarioSpec D10()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("D10-new-process", "D10 关闭游戏后重新进入的新进程：本进程内记忆生效，新进程为空白且无持久化依赖");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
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
        b.Step("same-process-reopen", "同一进程重开：证明记录确实存在", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第一章，共3条线路，1、主线",
                "进入主线，共10站，3、主线站3，30米");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 2);
        });
        b.StepResult<string>("fresh-process-probe", "启动全新 NavMenuCheck 子进程只读取初始记忆", () =>
        {
            var psi = new System.Diagnostics.ProcessStartInfo("dotnet")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add(typeof(Program).Assembly.Location);
            psi.ArgumentList.Add("--fresh-process-probe");
            using var p = System.Diagnostics.Process.Start(psi)
                ?? throw new CaseFailureException("无法启动新进程探针");
            string stdout = p.StandardOutput.ReadToEnd();
            string stderr = p.StandardError.ReadToEnd();
            if (!p.WaitForExit(15000))
            {
                try { p.Kill(); } catch { }
                throw new CaseFailureException("新进程探针15秒未退出");
            }
            // 业务指纹必须跨两次运行稳定：只记退出码和记忆计数，不把子进程 PID 写进业务记录。
            string result = $"exit={p.ExitCode}; stdout={stdout.Trim()}; stderr={stderr.Trim()}";
            NavTestState.RecordGeneric("NewProcessProbe", Array.Empty<KeyValue>(), result);
            return result;
        }, r =>
        {
            H.Check(r.ReturnValue != null && r.ReturnValue.StartsWith("exit=0;", StringComparison.Ordinal),
                "新进程探针必须以0退出：" + r.ReturnValue);
            H.Check(r.ReturnValue!.Contains("lineMemory=0", StringComparison.Ordinal),
                "新进程线路记忆必须为空：" + r.ReturnValue);
            H.Check(r.ReturnValue.Contains("stationMemory=0", StringComparison.Ordinal),
                "新进程站点记忆必须为空：" + r.ReturnValue);
            H.Check(r.ReturnValue.Contains("mode=Idle", StringComparison.Ordinal),
                "新进程菜单必须为空闲：" + r.ReturnValue);
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 2);
            StoryCheck.MemoryUnchanged(r);
        });
        return b.Build();
    }
}
