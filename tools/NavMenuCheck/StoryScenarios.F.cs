namespace WkAccess.NavMenuCheck;

internal static partial class StoryScenarioCatalog
{
    static void AddF(List<ScenarioSpec> list)
    {
        list.Add(F01());
        list.Add(F02());
        list.Add(F03());
        list.Add(F04());
        list.Add(F05());
        list.Add(F06());
    }

    static ScenarioSpec F01()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("F01-restored-station-index", "F01 恢复后的站点序号正确：主线第6站仍念“6、”而不是列表首项");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter", "进入主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        StoryCheck.BrowseDown(b, "seed", "主线站", 1, 6, chapter: 1, lineIndex: 0);
        b.Step("leave", "退出", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "返回线路列表，1、主线", "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 5);
        });
        b.Step("reopen-enter", "重开进主线恢复第6站", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，第一章，共3条线路，1、主线",
                "进入主线，共10站，6、主线站6，60米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 5, "恢复下标5");
            H.Eq(r.StateAfter.MenuCount, 10, "原共10站");
            H.Check(r.NewSpeeches[1].StartsWith("进入主线，共10站，6、", StringComparison.Ordinal),
                "恢复后站点序号必须为6");
            StoryCheck.StationIs(r, 1, 0, 5);
        });
        return b.Build();
    }

    static ScenarioSpec F02()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("F02-restored-line-name", "F02 恢复后的线路名称正确：回到支线一时念“支线一”，进入线路仍用原格式");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("down-side1", "到支线一", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "2、支线一");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 1);
        });
        b.Step("exit", "退出", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.LineIs(r, 1, 1);
        });
        b.Step("reopen", "重开恢复支线一", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，2、支线一");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 1, "线路焦点1");
            H.Eq(r.StateAfter.LineSel, 1, "当前线路1");
            StoryCheck.LineIs(r, 1, 1);
        });
        b.Step("enter", "进入恢复后的支线一", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入支线一，共5站，1、支线一站1，10米");
            StoryCheck.Quiet(r);
            H.Check(r.NewSpeeches[0].Contains("支线一", StringComparison.Ordinal), "播报应保留线路名称支线一");
            H.Eq(r.StateAfter.Sel, 0, "支线一未访问过站点默认首站");
        });
        return b.Build();
    }

    static ScenarioSpec F03()
    {
        H.Player(0, 0, 0);
        var names = new[] { "起点站", "浮屠界下层", "终点站" };
        var stations = new StoryData.StoryStation[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            float x = (i + 1) * 1000f;
            stations[i] = H.Station(names[i], $"f3s{i}", pos: new FVector(x, 0, 0));
            H.Resolve(stations[i], x, 0, 0);
        }
        StoryFixture.Use(StoryFixture.Chapter(1, "名称章", H.Line("主线", stations)));
        var b = Case("F03-restored-station-name", "F03 恢复后的站点名称正确：恢复第2站念“浮屠界下层”，不使用相邻站名");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter", "进入主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        b.Step("down-2", "下移到第2站浮屠界下层", () => NavMenu.OnDown(), r =>
        {
            H.Speech(r, "2、浮屠界下层，20米");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 1);
        });
        b.Step("leave", "退出", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "返回线路列表，1、主线", "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 1);
        });
        b.Step("reopen-enter", "重开进入恢复浮屠界下层", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，名称章，共1条线路，1、主线",
                "进入主线，共3站，2、浮屠界下层，20米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 1, "恢复第2站");
            H.Check(r.NewSpeeches[1].Contains("浮屠界下层", StringComparison.Ordinal), "恢复播报含原名");
            H.Check(!r.NewSpeeches[1].Contains("起点站", StringComparison.Ordinal), "不能误念相邻站名");
            H.Check(!r.NewSpeeches[1].Contains("终点站", StringComparison.Ordinal), "不能误念其它站名");
            StoryCheck.StationIs(r, 1, 0, 1);
        });
        return b.Build();
    }

    static ScenarioSpec F04()
    {
        H.Player(0, 0, 0);
        var names = new[] { "起点站", "山门站", "石阶站", "平台站", "岔路站", "浮屠界下层" };
        var stations = new StoryData.StoryStation[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            float x = i == 5 ? 17500f : (i + 1) * 1000f;
            stations[i] = H.Station(names[i], $"f4s{i}", pos: new FVector(x, 0, 0));
            H.Resolve(stations[i], x, 0, 0);
        }
        StoryFixture.Use(StoryFixture.Chapter(1, "距离章", H.Line("主线", stations)));
        var b = Case("F04-distance-recomputed", "F04 距离按当前角色位置重新计算：第6站首次175米，角色移动后恢复念120米且只解析一次");
        b.Step("open", "打开F2（玩家0米）", () => NavMenu.OnUpLongPress(), r => StoryCheck.Quiet(r));
        b.Step("enter", "进入主线", () => NavMenu.OnConfirm(), r => StoryCheck.Quiet(r));
        for (int i = 1; i < names.Length; i++)
        {
            int idx = i;
            string distance = idx == 5 ? "175米" : (idx + 1) * 10 + "米";
            b.Step($"down-{idx + 1}", $"下移到第{idx + 1}站，按当前坐标计算距离", () => NavMenu.OnDown(), r =>
            {
                H.Speech(r, $"{idx + 1}、{names[idx]}，{distance}");
                StoryCheck.Quiet(r);
                StoryCheck.StationIs(r, 1, 0, idx);
            });
        }
        b.Step("leave", "未确认退出", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "返回线路列表，1、主线", "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.StationIs(r, 1, 0, 5);
        });
        b.Step("move-player-to-55m", "角色前进到X=5500cm，同一目标现在应为120米", () =>
        {
            H.Player(5500, 0, 0);
        }, r =>
        {
            StoryCheck.Quiet(r);
            StoryCheck.MemoryUnchanged(r);
            H.Eq(NavTestState.Pawn!.Position.X, 5500f, "角色位置已更新");
        });
        b.Step("reopen-enter", "重开进主线恢复第6站，按新位置念120米", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnConfirm();
        }, r =>
        {
            H.Speech(r,
                "剧情菜单，距离章，共1条线路，1、主线",
                "进入主线，共6站，6、浮屠界下层，120米");
            StoryCheck.Quiet(r);
            H.Eq(r.StateAfter.Sel, 5, "恢复第6站");
            int resolveCount = r.NewGenericCalls.Count(c => c.Kind == "StoryData.ResolveStation");
            H.Eq(resolveCount, 1, "恢复位置播报只重新解析一次站点目标");
            H.Check(!r.NewSpeeches[1].Contains("175米", StringComparison.Ordinal), "绝不能复用上次175米距离");
            H.Check(r.NewSpeeches[1].Contains("120米", StringComparison.Ordinal), "必须按当前位置播报120米");
            StoryCheck.StationIs(r, 1, 0, 5);
        });
        return b.Build();
    }

    static ScenarioSpec F05()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("F05-no-duplicate-original-content", "F05 不重复播报原有内容：恢复后每次操作仍只有原有一句，进入线路的合并播报不重复序号/站名");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，1、主线");
            StoryCheck.Quiet(r);
        });
        b.Step("enter", "进入主线", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，1、主线站1，10米");
            StoryCheck.Quiet(r);
        });
        StoryCheck.BrowseDown(b, "seed", "主线站", 1, 3, chapter: 1, lineIndex: 0);
        b.StepResult<bool>("backspace-return", "退格返回线路表", () =>
        {
            TestClock.Set(17000);
            return NavMenu.OnBackspace();
        }, r =>
        {
            H.Eq(r.ReturnValue, "true", "退格消费");
            H.Speech(r, "返回线路列表，1、主线");
            StoryCheck.Quiet(r);
        });
        b.StepResult<bool>("backspace-exit", "退格退出F2", () =>
        {
            TestClock.Set(17150);
            return NavMenu.OnBackspace();
        }, r =>
        {
            H.Eq(r.ReturnValue, "true", "退出退格消费");
            H.Speech(r, "退出导航");
            StoryCheck.Quiet(r);
        });
        b.Step("reopen", "重开F2只保留原有一句开菜单播报", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，1、主线");
            H.Eq(r.NewSpeeches.Count, 1, "重开只有一句完整开场播报");
            StoryCheck.Quiet(r);
        });
        b.Step("reenter", "进入主线恢复第3站只有原有一句合并播报", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，3、主线站3，30米");
            H.Eq(r.NewSpeeches.Count, 1, "恢复进入线路不拆成多次重复播报");
            int nameCount = 0, hits = 0;
            string line = r.NewSpeeches[0];
            for (int pos = 0; (pos = line.IndexOf("主线站3", pos, StringComparison.Ordinal)) >= 0; pos += 3)
                nameCount++;
            for (int pos = 0; (pos = line.IndexOf("3、", pos, StringComparison.Ordinal)) >= 0; pos += 2)
                hits++;
            H.Eq(hits, 1, "序号3只出现一次");
            H.Eq(nameCount, 1, "站名主线站3只出现一次");
            StoryCheck.Quiet(r);
        });
        return b.Build();
    }

    static ScenarioSpec F06()
    {
        H.Player(0, 0, 0);
        StoryFixture.Use(StoryFixture.Standard(1, "第一章"));
        var b = Case("F06-no-extra-memory-hints-or-sounds", "F06 不额外播报记忆成功提示、不加提示音：全部播报/调用逐条审计");
        b.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，1、主线");
            StoryCheck.Quiet(r);
            StoryCheck.MemoryHintNone(r);
        });
        b.Step("enter", "进入主线", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，1、主线站1，10米");
            StoryCheck.Quiet(r);
            StoryCheck.MemoryHintNone(r);
        });
        for (int i = 2; i <= 3; i++)
        {
            int s = i;
            b.Step($"down-{s}", $"下移到第{s}站", () => NavMenu.OnDown(), r =>
            {
                H.Speech(r, $"{s}、主线站{s}，{s * 10}米");
                StoryCheck.Quiet(r);
                StoryCheck.MemoryHintNone(r);
            });
        }
        b.Step("leave", "返回并退出", () =>
        {
            NavMenu.OnUpLongPress();
            NavMenu.OnUpLongPress();
        }, r =>
        {
            H.Speech(r, "返回线路列表，1、主线", "退出导航");
            StoryCheck.Quiet(r);
            StoryCheck.MemoryHintNone(r);
        });
        b.Step("reopen", "重开F2", () => NavMenu.OnUpLongPress(), r =>
        {
            H.Speech(r, "剧情菜单，第一章，共3条线路，1、主线");
            StoryCheck.Quiet(r);
            StoryCheck.MemoryHintNone(r);
        });
        b.Step("reenter", "恢复第3站", () => NavMenu.OnConfirm(), r =>
        {
            H.Speech(r, "进入主线，共10站，3、主线站3，30米");
            StoryCheck.Quiet(r);
            StoryCheck.MemoryHintNone(r);
            H.Check(!r.NewGenericCalls.Any(c => c.Kind.StartsWith("SpatialBeep.", StringComparison.Ordinal)),
                "恢复位置不得额外播放提示音");
        });
        b.Step("audit-all-speeches", "审计整段场景全部实际播报，确认无记忆成功类提示", () => { }, r =>
        {
            string[] forbidden =
            {
                "已恢复", "正在恢复", "恢复上次", "上次浏览", "上次位置", "已记住", "已保存",
                "浏览记录", "记忆", "已记住当前位置", "恢复位置",
            };
            var all = NavTestState.SpeechesSnapshot();
            H.Check(all.Count > 0, "确已录制实际播报");
            foreach (var s in all)
                foreach (var word in forbidden)
                    H.Check(!s.Text.Contains(word, StringComparison.Ordinal),
                        $"整段播报不得含额外提示“{word}”：{s.Text}");
            H.Check(!NavTestState.GenericCallsSnapshot().Any(c => c.Kind.StartsWith("SpatialBeep.", StringComparison.Ordinal)),
                "整段场景无额外提示音");
            H.Check(!NavTestState.LogsSnapshot().Any(l => l.Text.Contains("已恢复", StringComparison.Ordinal) ||
                                                         l.Text.Contains("已记住", StringComparison.Ordinal)),
                "日志也不得声称新增记忆成功提示");
        });
        return b.Build();
    }
}
