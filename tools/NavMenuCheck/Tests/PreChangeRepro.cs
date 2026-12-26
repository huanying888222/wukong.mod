namespace WkAccess.NavMenuCheck;

/// <summary>
/// 只由 run-story-before-repro.ps1 复制进“修前工具副本”编译。
/// 这里故意使用修前的 StateProbe.LastMenuIndex/LastLineSel 和旧行为期望，
/// 证明两个公开体验问题在正式改动前就存在；当前正式工具通过 Tests/**/*.cs 排除本文件。
/// </summary>
public static class PreChangeRepro
{
    public static readonly ScenarioSpec[] Cases = { OnlyBrowseLosesStation(), SharedStationAcrossLines() };

    static StoryData.StoryStation Station(string name, string label, float x)
    {
        var st = H.Station(name, label);
        H.Resolve(st, x, 0, 0);
        return st;
    }

    static StoryData.StoryStation[] ThreeStations(string prefix, string labelPrefix, float firstX)
    {
        var result = new StoryData.StoryStation[3];
        for (int i = 0; i < result.Length; i++)
            result[i] = Station($"{prefix}{i + 1}", $"{labelPrefix}#{i}", firstX + i * 1000f);
        return result;
    }

    static ScenarioSpec OnlyBrowseLosesStation()
    {
        return new ScenarioSpec
        {
            Id = "P01-before-only-browse-loses"
            ,
            Title = "修前复现1：主线只浏览到第3站，不确认就退出，重开回到第1站"
            ,
            Plan = new[] { "init", "open", "enter-main", "down-2", "down-3", "back-to-lines", "exit", "reopen", "reenter-main" },
            Body = ctx =>
            {
                H.Player(0, 0, 0);
                var main = ThreeStations("主线站", "p01-main", 1000);
                var side = ThreeStations("支线站", "p01-side", 1000);
                H.Chapter(1, "第一章", H.Line("主线", main), H.Line("支线一", side));
                H.Init(ctx);
                ctx.Step("open", "打开F2", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "剧情菜单，第一章，共2条线路，1、主线");
                });
                ctx.Step("enter-main", "进入主线", () => NavMenu.OnConfirm(), r =>
                {
                    H.Speech(r, "进入主线，共3站，1、主线站1，10米");
                    H.Eq(r.StateAfter.LastMenuIndex, 0, "修前初始全局站点记忆为0");
                });
                ctx.Step("down-2", "只浏览到第2站", () => NavMenu.OnDown(), r =>
                {
                    H.Speech(r, "2、主线站2，20米");
                    H.Eq(r.StateAfter.LastMenuIndex, 0, "修前只下移不更新站点记忆");
                });
                ctx.Step("down-3", "只浏览到第3站", () => NavMenu.OnDown(), r =>
                {
                    H.Speech(r, "3、主线站3，30米");
                    H.Eq(r.StateAfter.LastMenuIndex, 0, "修前未确认时全局记忆仍为0");
                });
                ctx.Step("back-to-lines", "不确认，返回线路表", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "返回线路列表，1、主线");
                    H.Eq(r.StateAfter.LastMenuIndex, 0, "返回线路表仍没保存站点");
                });
                ctx.Step("exit", "退出F2", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "退出导航");
                    H.Eq(r.StateAfter.LastMenuIndex, 0, "退出仍没保存站点");
                });
                ctx.Step("reopen", "重开F2", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "剧情菜单，第一章，共2条线路，1、主线");
                });
                ctx.Step("reenter-main", "重新进入主线：预期恢复第3站，修前实际回到第1站", () => NavMenu.OnConfirm(), r =>
                {
                    H.Speech(r, "进入主线，共3站，3、主线站3，30米");
                });
            },
        };
    }

    static ScenarioSpec SharedStationAcrossLines()
    {
        return new ScenarioSpec
        {
            Id = "P02-before-lines-share-station",
            Title = "修前复现2：主线确认第3站后，进入从没浏览过的支线一也被全局站点下标带到第3站"
            ,
            Plan = new[] { "init", "open", "enter-main", "down-2", "down-3", "confirm-3", "cleanup", "reopen", "down-side1", "enter-side1" },
            Body = ctx =>
            {
                H.Player(0, 0, 0);
                var main = ThreeStations("主线站", "p02-main", 1000);
                var side = ThreeStations("支线站", "p02-side", 1000);
                H.Chapter(1, "第一章", H.Line("主线", main), H.Line("支线一", side));
                H.Init(ctx);
                ctx.Step("open", "打开F2", () => NavMenu.OnUpLongPress());
                ctx.Step("enter-main", "进入主线", () => NavMenu.OnConfirm());
                ctx.Step("down-2", "到第2站", () => NavMenu.OnDown());
                ctx.Step("down-3", "到第3站", () => NavMenu.OnDown());
                ctx.Step("confirm-3", "确认第3站（修前只有确认才写全局站点下标）", () =>
                {
                    NavMenu.OnConfirm();
                    H.LabelLastStart("prechangeStory");
                }, r =>
                {
                    H.Eq(r.StateAfter.LastMenuIndex, 2, "修前确认后全局站点记忆为2");
                    H.Eq(r.StateAfter.LastLineSel, 0, "修前上次线路为主线下标0");
                });
                ctx.Step("cleanup", "清理确认后的剧情锁", () => NavMenu.OnTeleportArrived(), r =>
                {
                    H.Eq(r.StateAfter.StoryLock, "null", "清理原剧情锁");
                });
                ctx.Step("reopen", "重开F2在主线上", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "剧情菜单，第一章，共2条线路，1、主线");
                });
                ctx.Step("down-side1", "下移到从没进入过的支线一", () => NavMenu.OnDown(), r =>
                {
                    H.Speech(r, "2、支线一");
                    H.Eq(r.StateAfter.LastMenuIndex, 2, "全局站点下标2仍在");
                });
                ctx.Step("enter-side1", "进入支线一：预期默认首站，修前串成主线留下的下标2", () => NavMenu.OnConfirm(), r =>
                {
                    H.Speech(r, "进入支线一，共3站，1、支线站1，10米");
                });
            },
        };
    }
}
