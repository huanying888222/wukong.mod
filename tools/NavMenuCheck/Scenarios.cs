namespace WkAccess.NavMenuCheck;

public sealed class ScenarioSpec
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string[] Plan { get; init; } = Array.Empty<string>();
    public Action<ScenarioContext> Body { get; init; } = _ => { };
}

public static partial class Scenarios
{
    public static readonly ScenarioSpec[] All = BuildAll();

    static ScenarioSpec[] BuildAll()
    {
        var list = new List<ScenarioSpec>();
        list.Add(Smoke());
        list.Add(MenuTwoLevel());
        list.Add(BackspaceBoundary());
        list.Add(LocksAndHandoff());
        list.Add(EventsAndQueuedArrival());
        list.Add(MenuTeleportFlow());
        list.Add(LockTeleportRequests());
        list.Add(DynamicTeleportEdges());
        list.Add(TeleportOutcomes());
        list.Add(TeleportIntegration());
        list.Add(StationLockEdges());
        list.Add(StaleIndices());
        list.Add(QueuedEnd("S12-auto-switch", true, true));
        list.Add(QueuedEnd("S13-arrive-alone", false, false));
        list.Add(QueuedEnd("S14-auto-alone", true, false));
        list.Add(DelayedRelock());
        list.Add(TeleportHandoff("S16-teleport-switch", true));
        list.Add(TeleportHandoff("S17-teleport-empty", false));
        list.Add(TeleportNewMenu());
        list.Add(FailedStart());
        list.AddRange(StoryScenarioCatalog.Cases);
        return list.ToArray();
    }

    public static ScenarioSpec Get(string id)
        => All.FirstOrDefault(s => s.Id == id) ?? throw new ArgumentException("未知案例：" + id);

    public static void Check(bool condition, string message)
    {
        if (!condition) throw new CaseFailureException(message);
    }

    static ScenarioSpec Smoke()
    {
        return new ScenarioSpec
        {
            Id = "S00-smoke",
            Title = "工具冒烟：真实 NavMenu 静态初始化和模式读取",
            Plan = new[] { "init", "read-mode" },
            Body = ctx =>
            {
                H.Init(ctx);
                ctx.StepResult<string>("read-mode", "读取 CurrentMode", () => NavMenu.CurrentMode.ToString(), r =>
                {
                    H.Eq(r.ReturnValue, "Idle", "初始模式");
                    H.Eq(r.StateAfter.Mode, "Idle", "探针模式");
                });
            }
        };
    }

    static ScenarioSpec MenuTwoLevel()
    {
        var plan = new[]
        {
            "init", "unknown-chapter", "load-fail", "no-lines", "open-menu",
            "down-1", "down-2", "down-wrap", "up-wrap", "enter-empty-line",
            "back-to-main-after-empty", "enter-line1", "station-down", "station-up", "station-up-wrap",
            "back-to-lines", "back-exit", "back-idle", "reopen", "down-line2",
            "enter-line2", "station-down2", "confirm-station", "repeat-confirm", "cleanup",
            "reopen-remember", "enter-line2-remember", "long-up-back", "long-up-exit",
        };
        return new ScenarioSpec
        {
            Id = "S01-menu",
            Title = "S1 菜单基线：两级线路/站点、循环、边界、记忆、退格与长按上",
            Plan = plan,
            Body = ctx =>
            {
                H.Player(0, 0, 0);
                var s1 = H.Station("站A", "s1");
                var s2 = H.Station("站B", "s2");
                var s3 = H.Station("站C", "s3");
                var s4 = H.Station("站D", "s4");
                var s5 = H.Station("站E", "s5");
                H.Resolve(s1, 1000, 0, 0);
                H.Resolve(s2, 2000, 0, 0);
                H.Resolve(s3, 3000, 0, 0);
                H.Resolve(s4, 4000, 0, 0);
                H.Resolve(s5, 5000, 0, 0);
                var line1 = H.Line("主线", s1, s2, s3);
                var line2 = H.Line("支线", s4, s5);
                var line3 = H.Line("空线路");
                H.Chapter(1, "测试章", line1, line2, line3);

                H.Init(ctx);

                ctx.Step("unknown-chapter", "未知章节时打开菜单", () =>
                {
                    NavTestState.CurrentChapter = 0;
                    NavTestState.Chapter = null;
                    NavMenu.OnUpLongPress();
                }, r =>
                {
                    H.Speech(r, "不知道现在在第几章，无法推荐剧情站点");
                    H.Eq(r.StateAfter.Mode, "Idle", "未知章节模式");
                });

                ctx.Step("load-fail", "章节存在但剧情表未加载", () =>
                {
                    NavTestState.CurrentChapter = 1;
                    NavTestState.Chapter = null;
                    NavMenu.OnUpLongPress();
                }, r =>
                {
                    H.Speech(r, "剧情数据加载失败");
                    H.Eq(r.StateAfter.Mode, "Idle", "加载失败模式");
                });

                ctx.Step("no-lines", "剧情表无线路", () =>
                {
                    NavTestState.CurrentChapter = 1;
                    NavTestState.Chapter = new StoryData.StoryChapter { ChapterId = 1, Name = "测试章" };
                    NavMenu.OnUpLongPress();
                }, r =>
                {
                    H.Speech(r, "剧情数据加载失败");
                    H.Eq(r.StateAfter.Mode, "Idle", "无线路模式");
                });

                ctx.Step("open-menu", "空闲长按上打开菜单", () =>
                {
                    NavTestState.CurrentChapter = 1;
                    NavTestState.Chapter = new StoryData.StoryChapter
                    {
                        ChapterId = 1,
                        Name = "测试章",
                        Lines = new List<StoryData.StoryLine> { line1, line2, line3 },
                    };
                    NavMenu.OnUpLongPress();
                }, r =>
                {
                    H.Speech(r, "剧情菜单，测试章，共3条线路，1、主线");
                    H.Eq(r.StateAfter.Mode, "Selecting", "打开后模式");
                    H.Eq(r.StateAfter.InStations, false, "打开在线路表");
                    H.Eq(r.StateAfter.LineSel, 0, "线路下标");
                    H.Eq(r.StateAfter.Sel, 0, "选择下标");
                    H.Eq(r.StateAfter.MenuCount, 3, "菜单项数");
                    H.Check(r.NewGenericCalls.Any(c => c.Kind == "MenuGate.CanOpenInBattle"), "应经过菜单闸");
                });

                ctx.Step("down-1", "线路表下移", () => NavMenu.OnDown(), r =>
                {
                    H.Speech(r, "2、支线");
                    H.Eq(r.StateAfter.Sel, 1, "线路表下移下标");
                });

                ctx.Step("down-2", "线路表继续下移", () => NavMenu.OnDown(), r =>
                {
                    H.Speech(r, "3、空线路");
                    H.Eq(r.StateAfter.Sel, 2, "线路表继续下移下标");
                });

                ctx.Step("down-wrap", "线路表末尾回绕", () => NavMenu.OnDown(), r =>
                {
                    H.Speech(r, "1、主线");
                    H.Eq(r.StateAfter.Sel, 0, "线路表回绕下标");
                });

                ctx.Step("up-wrap", "线路表开头回绕", () => NavMenu.OnUp(), r =>
                {
                    H.Speech(r, "3、空线路");
                    H.Eq(r.StateAfter.Sel, 2, "线路表上移回绕下标");
                });

                ctx.Step("enter-empty-line", "进入空线路", () => NavMenu.OnConfirm(), r =>
                {
                    H.Speech(r, "该线路没有站点");
                    H.Eq(r.StateAfter.InStations, false, "空线路不进站点表");
                    H.Eq(r.StateAfter.MenuCount, 3, "空线路回线路表");
                    // 2026-12-26 F2 浏览记忆修正：空线路保持原线路焦点，不再从临时站点下标 0 污染线路焦点。
                    H.Eq(r.StateAfter.Sel, 2, "空线路后仍停留在原空线路");
                    H.Eq(r.StateAfter.LineSel, 2, "空线路记住线路下标");
                    H.Eq(StateProbe.LineAt(r.StateAfter, 1), 2, "空线路记住本章线路下标");
                    H.Check(StateProbe.StationAt(r.StateAfter, 1, 2) == null, "空线路不得写入站点记忆");
                });

                ctx.Step("back-to-main-after-empty", "空线路后向上回到主线（保持新规则：空线路不跳回首项）", () =>
                {
                    NavMenu.OnUp();
                    NavMenu.OnUp();
                }, r =>
                {
                    H.Speech(r, "2、支线", "1、主线");
                    H.Eq(r.StateAfter.Sel, 0, "回到主线");
                    H.Eq(StateProbe.LineAt(r.StateAfter, 1), 0, "移动后立即记住主线");
                });

                ctx.Step("enter-line1", "进入主线站点表", () => NavMenu.OnConfirm(), r =>
                {
                    H.Speech(r, "进入主线，共3站，1、站A，10米");
                    H.Eq(r.StateAfter.InStations, true, "进入站点表");
                    H.Eq(r.StateAfter.LineSel, 0, "当前线路");
                    H.Eq(r.StateAfter.Sel, 0, "当前站点");
                    H.Eq(r.StateAfter.MenuCount, 3, "站点数");
                    H.Eq(StateProbe.LineAt(r.StateAfter, 1), 0, "记住主线");
                    H.Eq(StateProbe.StationAt(r.StateAfter, 1, 0), 0, "首次进入线路默认首站已归一化");
                });

                ctx.Step("station-down", "站点表下移", () => NavMenu.OnDown(), r =>
                {
                    H.Speech(r, "2、站B，20米");
                    H.Eq(r.StateAfter.Sel, 1, "站点下移下标");
                });

                ctx.Step("station-up", "站点表上移", () => NavMenu.OnUp(), r =>
                {
                    H.Speech(r, "1、站A，10米");
                    H.Eq(r.StateAfter.Sel, 0, "站点上移下标");
                });

                ctx.Step("station-up-wrap", "站点表开头回绕", () => NavMenu.OnUp(), r =>
                {
                    H.Speech(r, "3、站C，30米");
                    H.Eq(r.StateAfter.Sel, 2, "站点回绕下标");
                });

                ctx.StepResult<bool>("back-to-lines", "站点表退格返回线路表", () => NavMenu.OnBackspace(), r =>
                {
                    H.Eq(r.ReturnValue, "true", "退格返回值");
                    H.Speech(r, "返回线路列表，1、主线");
                    H.Eq(r.StateAfter.Mode, "Selecting", "退格后模式");
                    H.Eq(r.StateAfter.InStations, false, "回到线路表");
                    H.Eq(r.StateAfter.Sel, 0, "回到线路下标");
                    H.Eq(r.StateAfter.LastBackAt, 10000, "记录上次退格时刻");
                });

                ctx.StepResult<bool>("back-exit", "线路表退格退出菜单", () =>
                {
                    TestClock.Advance(150);
                    return NavMenu.OnBackspace();
                }, r =>
                {
                    H.Eq(r.ReturnValue, "true", "线路线退格返回值");
                    H.Speech(r, "退出导航");
                    H.Eq(r.StateAfter.Mode, "Idle", "线路退格后模式");
                    H.Eq(r.StateAfter.MenuCount, 0, "退出后菜单项数");
                    H.Eq(r.StateAfter.LastBackAt, 10150, "150ms 后接受退格");
                });

                ctx.StepResult<bool>("back-idle", "空闲退格返回 false", () => NavMenu.OnBackspace(), r =>
                {
                    H.Eq(r.ReturnValue, "false", "空闲退格返回值");
                    H.NoSpeech(r);
                });

                ctx.Step("reopen", "再次长按上打开菜单", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "剧情菜单，测试章，共3条线路，1、主线");
                    H.Eq(r.StateAfter.Mode, "Selecting", "再次打开模式");
                });

                ctx.Step("down-line2", "选到支线", () => NavMenu.OnDown(), r =>
                {
                    H.Speech(r, "2、支线");
                    H.Eq(r.StateAfter.Sel, 1, "支线下标");
                });

                ctx.Step("enter-line2", "进入支线", () => NavMenu.OnConfirm(), r =>
                {
                    H.Speech(r, "进入支线，共2站，1、站D，40米");
                    H.Eq(r.StateAfter.InStations, true, "进入支线站点表");
                    H.Eq(r.StateAfter.LineSel, 1, "支线线路下标");
                    H.Eq(StateProbe.LineAt(r.StateAfter, 1), 1, "记住支线");
                });

                ctx.Step("station-down2", "支线站点下移到第 2 站", () => NavMenu.OnDown(), r =>
                {
                    H.Speech(r, "2、站E，50米");
                    H.Eq(r.StateAfter.Sel, 1, "支线站点下标");
                });

                ctx.Step("confirm-station", "确认站E并锁定（真实 StartFollowTo）", () =>
                {
                    NavMenu.OnConfirm();
                    H.LabelLastStart("story#1");
                }, r =>
                {
                    H.Speech(r, "已锁定，站E，前方，50米");
                    H.Eq(r.StateAfter.Mode, "Idle", "确认后退出菜单");
                    H.Eq(r.StateAfter.MenuCount, 0, "确认后菜单项数");
                    H.Eq(r.StateAfter.StoryLock, "story#1", "剧情锁");
                    H.Eq(r.StateAfter.LastLock, "story#1", "最近锁");
                    H.Eq(StateProbe.StationAt(r.StateAfter, 1, 1), 1, "按章节/线路记住站点下标");
                    var start = H.LastStart(r);
                    H.Eq(start.Name, "站E", "StartFollowTo 名称");
                    H.Eq(start.Owner, "story#1", "StartFollowTo 发起人");
                    H.Eq(start.ArriveRadius, 0f, "到达半径");
                    H.Eq(start.Backup, "null", "备用坐标");
                });

                ctx.Step("repeat-confirm", "菜单已退出后再次 A 确认", () => NavMenu.OnConfirm(), r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.StoryLock, "story#1", "重复确认不改锁");
                    H.Check(!r.NewRouteCalls.Any(c => c.Kind == "StartFollowTo"), "重复确认不再次启动导航");
                });

                ctx.Step("cleanup", "OnTeleportArrived 清理剧情锁", () => NavMenu.OnTeleportArrived(), r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.Mode, "Idle", "清理后模式");
                    H.Eq(r.StateAfter.StoryLock, "null", "剧情锁清空");
                    H.Check(r.NewRouteCalls.Any(c => c.Kind == "StopIfOwner" && c.Owner == "story#1" && c.Matched == true),
                        "应实际停止 story#1 导航");
                    H.Eq(r.StateAfter.LastLock, "null", "传送清理不能留下已解除的最近锁");
                });

                ctx.Step("reopen-remember", "重新打开后记住上次线路", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "剧情菜单，测试章，共3条线路，2、支线");
                    H.Eq(r.StateAfter.Mode, "Selecting", "记忆打开模式");
                    H.Eq(r.StateAfter.LineSel, 1, "记住上次线路下标");
                    H.Eq(r.StateAfter.Sel, 1, "打开时选择上次线路");
                });

                ctx.Step("enter-line2-remember", "重新进入支线记住上次站点", () => NavMenu.OnConfirm(), r =>
                {
                    H.Speech(r, "进入支线，共2站，2、站E，50米");
                    H.Eq(r.StateAfter.InStations, true, "记忆进入站点表");
                    H.Eq(r.StateAfter.Sel, 1, "记住上次站点下标");
                    H.Eq(StateProbe.StationAt(r.StateAfter, 1, 1), 1, "上次站点下标仍在章节/线路键下");
                });

                ctx.Step("long-up-back", "站点表长按上返回线路表", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "返回线路列表，2、支线");
                    H.Eq(r.StateAfter.Mode, "Selecting", "长按上返回模式");
                    H.Eq(r.StateAfter.InStations, false, "长按上回到线路表");
                });

                ctx.Step("long-up-exit", "线路表长按上退出菜单", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "退出导航");
                    H.Eq(r.StateAfter.Mode, "Idle", "长按上退出模式");
                });
            }
        };
    }

    static ScenarioSpec BackspaceBoundary()
    {
        var plan = new[]
        {
            "init", "idle-back", "open-menu", "enter-line", "set-clock-and-first-back",
            "at-149", "at-150", "reopen-150", "enter-line-150", "set-clock-150-first-back",
            "at-150-independent", "reopen-151", "enter-line-151", "set-clock-151-first-back",
            "at-151", "reopen-teleport", "enter-line-teleport", "request-teleport",
            "cancel-teleport-back", "back-to-lines", "back-exit",
        };
        return new ScenarioSpec
        {
            Id = "S02-backspace",
            Title = "S1 退格基线：空闲/线路/站点/传送确认，149/150/151 严格边界",
            Plan = plan,
            Body = ctx =>
            {
                H.Player(0, 0, 0);
                var s1 = H.Station("站A", "s1");
                var s2 = H.Station("站B", "s2");
                H.Resolve(s1, 1000, 0, 0);
                H.Resolve(s2, 2000, 0, 0);
                var line1 = H.Line("主线", s1, s2);
                H.Chapter(1, "测试章", line1);
                NavTestState.MapBoundsResult = true;

                H.Init(ctx);

                ctx.StepResult<bool>("idle-back", "空闲退格", () => NavMenu.OnBackspace(), r =>
                {
                    H.Eq(r.ReturnValue, "false", "空闲退格返回值");
                    H.NoSpeech(r);
                });

                ctx.Step("open-menu", "打开剧情菜单", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "剧情菜单，测试章，共1条线路，1、主线");
                    H.Eq(r.StateAfter.Mode, "Selecting", "菜单模式");
                });

                ctx.Step("enter-line", "进入主线", () => NavMenu.OnConfirm(), r =>
                {
                    H.Speech(r, "进入主线，共2站，1、站A，10米");
                    H.Eq(r.StateAfter.InStations, true, "站点表");
                });

                ctx.StepResult<bool>("set-clock-and-first-back", "设置时钟 10000 后站点表退格", () =>
                {
                    TestClock.Set(10000);
                    return NavMenu.OnBackspace();
                }, r =>
                {
                    H.Eq(r.ReturnValue, "true", "站点退格返回值");
                    H.Speech(r, "返回线路列表，1、主线");
                    H.Eq(r.StateAfter.InStations, false, "站点退格回线路表");
                    H.Eq(r.StateAfter.LastBackAt, 10000, "记录首次退格时刻");
                });

                ctx.StepResult<bool>("at-149", "距上次 149ms 退格应被吞", () =>
                {
                    TestClock.Set(10149);
                    return NavMenu.OnBackspace();
                }, r =>
                {
                    H.Eq(r.ReturnValue, "true", "149ms 退格返回 true");
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.Mode, "Selecting", "149ms 保持线路表");
                    H.Eq(r.StateAfter.InStations, false, "149ms 不回站点表");
                    H.Eq(r.StateAfter.LastBackAt, 10000, "149ms 不更新时刻");
                });

                ctx.StepResult<bool>("at-150", "距上次 150ms 退格应被接受", () =>
                {
                    TestClock.Set(10150);
                    return NavMenu.OnBackspace();
                }, r =>
                {
                    H.Eq(r.ReturnValue, "true", "150ms 退格返回值");
                    H.Speech(r, "退出导航");
                    H.Eq(r.StateAfter.Mode, "Idle", "150ms 线路线退出");
                    H.Eq(r.StateAfter.LastBackAt, 10150, "150ms 更新时刻");
                });

                ctx.Step("reopen-150", "为独立 150ms 复测重开菜单", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "剧情菜单，测试章，共1条线路，1、主线");
                });

                ctx.Step("enter-line-150", "进入主线", () => NavMenu.OnConfirm(), r =>
                {
                    H.Speech(r, "进入主线，共2站，1、站A，10米");
                    H.Eq(r.StateAfter.InStations, true, "站点表");
                });

                ctx.StepResult<bool>("set-clock-150-first-back", "新一次有效退格（11000）", () =>
                {
                    TestClock.Set(11000);
                    return NavMenu.OnBackspace();
                }, r =>
                {
                    H.Speech(r, "返回线路列表，1、主线");
                    H.Eq(r.StateAfter.LastBackAt, 11000, "独立 150ms 首次退格时刻");
                });

                ctx.StepResult<bool>("at-150-independent", "距新起点 150ms 独立复测", () =>
                {
                    TestClock.Set(11150);
                    return NavMenu.OnBackspace();
                }, r =>
                {
                    H.Speech(r, "退出导航");
                    H.Eq(r.StateAfter.Mode, "Idle", "独立 150ms 退出");
                    H.Eq(r.StateAfter.LastBackAt, 11150, "独立 150ms 更新时刻");
                });

                ctx.Step("reopen-151", "为 151ms 复测重开菜单", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "剧情菜单，测试章，共1条线路，1、主线");
                });

                ctx.Step("enter-line-151", "进入主线", () => NavMenu.OnConfirm(), r =>
                {
                    H.Speech(r, "进入主线，共2站，1、站A，10米");
                });

                ctx.StepResult<bool>("set-clock-151-first-back", "新一次有效退格（12000）", () =>
                {
                    TestClock.Set(12000);
                    return NavMenu.OnBackspace();
                }, r =>
                {
                    H.Speech(r, "返回线路列表，1、主线");
                    H.Eq(r.StateAfter.LastBackAt, 12000, "151ms 首次退格时刻");
                });

                ctx.StepResult<bool>("at-151", "距新起点 151ms 复测", () =>
                {
                    TestClock.Set(12151);
                    return NavMenu.OnBackspace();
                }, r =>
                {
                    H.Speech(r, "退出导航");
                    H.Eq(r.StateAfter.Mode, "Idle", "151ms 退出");
                    H.Eq(r.StateAfter.LastBackAt, 12151, "151ms 更新时刻");
                });

                ctx.Step("reopen-teleport", "传送确认前重开菜单", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "剧情菜单，测试章，共1条线路，1、主线");
                });

                ctx.Step("enter-line-teleport", "进入主线以发起传送", () => NavMenu.OnConfirm(), r =>
                {
                    H.Speech(r, "进入主线，共2站，1、站A，10米");
                });

                ctx.Step("request-teleport", "菜单站点表请求传送", () => NavMenu.OnTeleportRequest(), r =>
                {
                    H.Eq(r.StateAfter.Mode, "TeleportConfirm", "进入传送确认");
                    H.Eq(r.StateAfter.TeleportPending, "null", "菜单来源待确认对象为空");
                    H.Eq(r.StateAfter.TeleportChoice, true, "默认确认");
                    H.Speech(r, "是否传送至站A？十字键左右选确认或取消，按A键确定");
                });

                ctx.StepResult<bool>("cancel-teleport-back", "传送确认态退格取消", () =>
                {
                    TestClock.Set(13000);
                    return NavMenu.OnBackspace();
                }, r =>
                {
                    H.Eq(r.ReturnValue, "true", "传送确认退格返回值");
                    H.Speech(r, "已取消传送");
                    H.Eq(r.StateAfter.Mode, "Selecting", "菜单来源取消回菜单");
                    H.Eq(r.StateAfter.InStations, true, "取消保留站点表");
                    H.Eq(r.StateAfter.LastBackAt, 13000, "取消退格更新时刻");
                });

                ctx.StepResult<bool>("back-to-lines", "取消后站点表退格回线路表", () =>
                {
                    TestClock.Set(13150);
                    return NavMenu.OnBackspace();
                }, r =>
                {
                    H.Speech(r, "返回线路列表，1、主线");
                    H.Eq(r.StateAfter.InStations, false, "退回线路表");
                });

                ctx.StepResult<bool>("back-exit", "线路表退格退出", () =>
                {
                    TestClock.Set(13300);
                    return NavMenu.OnBackspace();
                }, r =>
                {
                    H.Speech(r, "退出导航");
                    H.Eq(r.StateAfter.Mode, "Idle", "退出菜单");
                });
            }
        };
    }

    static ScenarioSpec LocksAndHandoff()
    {
        var plan = new[]
        {
            "init", "lock-landmark-a", "stop-nav-a", "lock-interact-b-same-name",
            "unlock-landmark-a-not-stop-b", "arrival-interact-b", "lock-landmark-c",
            "arrival-landmark-c", "lock-enemy-d", "stop-nav-d",
            "lock-landmark-h-currentowner-null", "unlock-all",
            "lock-interact-j-handoff", "trylock-story-k-handoff", "cleanup-k",
            "lock-landmark-i", "stop-nav-i", "lock-interact-j2", "stop-nav-j2",
            "trylock-story-k2", "stop-nav-k2", "lock-enemy-l", "audit-four-slots",
        };
        return new ScenarioSpec
        {
            Id = "S03-locks",
            Title = "S1 锁槽基线：同名 A/B 身份、交接、CurrentOwner 空、解锁、全部解锁、四槽审计",
            Plan = plan,
            Body = ctx =>
            {
                H.Player(0, 0, 0);
                var sHandoff = H.Station("交接同名", "sHandoff");
                var sStoryK2 = H.Station("剧情K", "sStoryK2");
                H.Resolve(sHandoff, 1000, 0, 0);
                H.Resolve(sStoryK2, 2000, 0, 0);
                H.Chapter(1, "测试章");
                NavTestState.NativeReleaseResult = GameTargetLock.NativeUnlock.Nothing;
                var actorA = NavTestState.AddActor("同名点", new FVector(1000, 0, 0), label: "actorA");
                var actorB = NavTestState.AddActor("同名点", new FVector(1000, 0, 0), label: "actorB");
                object? ownerA = null, ownerB = null;

                H.Init(ctx);

                ctx.Step("lock-landmark-a", "长按左锁定建筑 A", () =>
                {
                    H.ScanBuilding("同名点", 1000, 0, 0, actorA);
                    NavMenu.OnLeftLongPress();
                    ownerA = NavTestState.LastStartOwner();
                    NavTestState.Label(ownerA, "landmarkA");
                }, r =>
                {
                    H.Speech(r, "已锁定，同名点");
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkA", "建筑 A 锁槽");
                    H.Eq(r.StateAfter.LastLock, "landmarkA", "最近锁 A");
                    var start = H.LastStart(r);
                    H.Eq(start.Owner, "landmarkA", "A 导航发起人");
                    H.Eq(start.Name, "同名点", "A 名称");
                    H.Eq(start.X, 1000f, "A 坐标 X");
                });

                ctx.Step("stop-nav-a", "外部停止导航，保留锁槽", () => RouteFollower.Stop(), r =>
                {
                    H.Check(!RouteFollower.IsFollowingForTest, "导航应已停止");
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkA", "停止导航不清锁");
                });

                ctx.Step("lock-interact-b-same-name", "长按右锁定同名同坐标的交互物 B", () =>
                {
                    H.ScanInteract("同名点", 1000, 0, 0, actorB);
                    NavMenu.OnInteractLongPress();
                    ownerB = NavTestState.LastStartOwner();
                    NavTestState.Label(ownerB, "interactB");
                }, r =>
                {
                    H.Speech(r, "已锁定");
                    H.Check(!ReferenceEquals(ownerA, ownerB), "A/B 必须是不同锁对象");
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkA", "A 仍在");
                    H.Eq(r.StateAfter.InteractLock, "interactB", "B 锁槽");
                    H.Eq(r.StateAfter.LastLock, "interactB", "最近锁 B");
                    var start = H.LastStart(r);
                    H.Eq(start.Owner, "interactB", "B 导航发起人");
                    H.Eq(start.Name, "同名点", "B 名称");
                    H.Eq(start.X, 1000f, "B 坐标 X");
                    H.Check(ReferenceEquals(RouteFollower.OwnerForTest, ownerB), "当前发起人应为 B");
                });

                ctx.Step("unlock-landmark-a-not-stop-b", "解锁 A 但 A 不是当前发起人", () => NavMenu.OnLeftLongPress(), r =>
                {
                    H.Speech(r, "已解锁");
                    H.Eq(r.StateAfter.LandmarkLock, "null", "A 槽清空");
                    H.Eq(r.StateAfter.InteractLock, "interactB", "B 槽保留");
                    H.Check(r.NewRouteCalls.Any(c => c.Kind == "StopIfOwner" && c.Owner == "landmarkA" && c.Matched == false),
                        "应按引用尝试停止 A 且不命中");
                    H.Check(ReferenceEquals(RouteFollower.OwnerForTest, ownerB), "B 导航不能被误停");
                    H.Check(RouteFollower.IsFollowingForTest, "B 导航应仍在运行");
                });

                ctx.Step("arrival-interact-b", "普通到达交互锁应保留", () => RouteFollower.RaiseArrived("同名点"), r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.InteractLock, "interactB", "到达保留交互锁");
                    H.Check(!RouteFollower.IsFollowingForTest, "到达后导航停止");
                    H.Check(RouteFollower.OwnerForTest == null, "到达后发起人清空");
                });

                ctx.Step("lock-landmark-c", "锁建筑 C", () =>
                {
                    H.ScanBuilding("建筑C", 2000, 0, 0);
                    NavMenu.OnLeftLongPress();
                    H.LabelLastStart("landmarkC");
                }, r =>
                {
                    H.Speech(r, "已锁定，建筑C");
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkC", "建筑 C");
                    H.Eq(r.StateAfter.InteractLock, "interactB", "交互 B 仍在");
                });

                ctx.Step("arrival-landmark-c", "到达非交互锁应解锁", () => RouteFollower.RaiseArrived("建筑C"), r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.LandmarkLock, "null", "到达清建筑 C");
                    H.Eq(r.StateAfter.InteractLock, "interactB", "到达不清交互 B");
                });

                ctx.Step("lock-enemy-d", "强行锁敌人 D", () =>
                {
                    H.ScanEnemy("敌人D", 3000, 0, 0);
                    NavMenu.ForceLockEnemy();
                    H.LabelLastStart("enemyD");
                }, r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.EnemyLock, "enemyD", "怪物 D");
                    H.Check(RouteFollower.IsFollowingForTest, "敌人 D 导航运行");
                });

                ctx.Step("stop-nav-d", "外部停止导航 D", () => RouteFollower.Stop(), r =>
                {
                    H.Check(!RouteFollower.IsFollowingForTest, "D 导航停止");
                    H.Eq(r.StateAfter.EnemyLock, "enemyD", "停止不清敌人 D");
                });

                ctx.Step("lock-landmark-h-currentowner-null", "CurrentOwner 为空时锁建筑 H", () =>
                {
                    H.ScanBuilding("建筑H", 4000, 0, 0);
                    NavMenu.OnLeftLongPress();
                    H.LabelLastStart("landmarkH");
                }, r =>
                {
                    H.Speech(r, "已锁定，建筑H");
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkH", "建筑 H");
                    H.Eq(r.StateAfter.EnemyLock, "enemyD", "旧敌人 D 保留");
                    H.Eq(r.StateAfter.InteractLock, "interactB", "旧交互 B 保留");
                    H.Check(RouteFollower.IsFollowingForTest, "H 导航运行");
                });

                ctx.Step("unlock-all", "全部解锁三个槽", () =>
                {
                    NavMenu.UnlockAll();
                }, r =>
                {
                    H.Speech(r, "已全部解锁，共3个");
                    H.Eq(r.StateAfter.LandmarkLock, "null", "全部解锁后建筑清空");
                    H.Eq(r.StateAfter.EnemyLock, "null", "全部解锁后敌人清空");
                    H.Eq(r.StateAfter.InteractLock, "null", "全部解锁后交互清空");
                    H.Eq(r.StateAfter.LastLock, "null", "全部解锁清最近锁");
                    H.Check(r.NewRouteCalls.Count(c => c.Kind == "StopIfOwner") == 3, "应对三个非空槽各尝试一次");
                    H.Check(r.NewRouteCalls.Any(c => c.Kind == "StopIfOwner" && c.Owner == "landmarkH" && c.Matched == true),
                        "H 导航应被实际停止");
                    H.Check(r.NewRouteCalls.Any(c => c.Kind == "StopIfOwner" && c.Owner == "enemyD" && c.Matched == false),
                        "D 只尝试不命中");
                    H.Check(r.NewRouteCalls.Any(c => c.Kind == "StopIfOwner" && c.Owner == "interactB" && c.Matched == false),
                        "B 只尝试不命中");
                    H.Check(!RouteFollower.IsFollowingForTest, "全部解锁后导航停止");
                });

                ctx.Step("lock-interact-j-handoff", "锁交互 J 以准备交接", () =>
                {
                    H.ScanInteract("交接同名", 1000, 0, 0);
                    NavMenu.OnInteractLongPress();
                    H.LabelLastStart("interactJ");
                }, r =>
                {
                    H.Speech(r, "已锁定");
                    H.Eq(r.StateAfter.InteractLock, "interactJ", "交互 J");
                    H.Check(RouteFollower.IsFollowingForTest, "J 导航运行");
                });

                ctx.StepResult<bool>("trylock-story-k-handoff", "面板 TryLockStation 剧情 K 与旧 J 同名交接", () =>
                {
                    bool ok = NavMenu.TryLockStation(sHandoff);
                    H.LabelLastStart("storyK");
                    return ok;
                }, r =>
                {
                    H.Eq(r.ReturnValue, "true", "TryLockStation 返回");
                    H.Speech(r, "已锁定，交接同名，前方，10米");
                    H.Check(r.StateAfter.InteractLock == "null", "同名交接必须按引用清掉旧交互 J");
                    H.Eq(r.StateAfter.StoryLock, "storyK", "剧情 K 上位");
                    H.Eq(NavTestState.Label(RouteFollower.OwnerForTest), "storyK", "当前发起人已换为 K（不得仍是 J）");
                });

                ctx.Step("cleanup-k", "清理剧情 K", () => NavMenu.OnTeleportArrived(), r =>
                {
                    H.Eq(r.StateAfter.StoryLock, "null", "K 清空");
                    H.Check(!RouteFollower.IsFollowingForTest, "K 导航停止");
                });

                ctx.Step("lock-landmark-i", "锁建筑 I", () =>
                {
                    H.ScanBuilding("建筑I", 5000, 0, 0);
                    NavMenu.OnLeftLongPress();
                    H.LabelLastStart("landmarkI");
                }, r =>
                {
                    H.Speech(r, "已锁定，建筑I");
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkI", "建筑 I");
                });

                ctx.Step("stop-nav-i", "停止 I 导航但保留槽", () => RouteFollower.Stop(), r =>
                {
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkI", "I 槽保留");
                });

                ctx.Step("lock-interact-j2", "锁交互 J2", () =>
                {
                    H.ScanInteract("交互J2", 6000, 0, 0);
                    NavMenu.OnInteractLongPress();
                    H.LabelLastStart("interactJ2");
                }, r =>
                {
                    H.Speech(r, "已锁定");
                    H.Eq(r.StateAfter.InteractLock, "interactJ2", "交互 J2");
                });

                ctx.Step("stop-nav-j2", "停止 J2 导航但保留槽", () => RouteFollower.Stop(), r =>
                {
                    H.Eq(r.StateAfter.InteractLock, "interactJ2", "J2 槽保留");
                });

                ctx.StepResult<bool>("trylock-story-k2", "面板锁定剧情 K2", () =>
                {
                    bool ok = NavMenu.TryLockStation(sStoryK2);
                    H.LabelLastStart("storyK2");
                    return ok;
                }, r =>
                {
                    H.Eq(r.ReturnValue, "true", "TryLockStation K2 返回");
                    H.Speech(r, "已锁定，剧情K，前方，20米");
                    H.Eq(r.StateAfter.StoryLock, "storyK2", "剧情 K2");
                });

                ctx.Step("stop-nav-k2", "停止 K2 导航但保留槽", () => RouteFollower.Stop(), r =>
                {
                    H.Eq(r.StateAfter.StoryLock, "storyK2", "K2 槽保留");
                });

                ctx.Step("lock-enemy-l", "强行锁敌人 L，导航运行", () =>
                {
                    H.ScanEnemy("敌人L", 7000, 0, 0);
                    NavMenu.ForceLockEnemy();
                    H.LabelLastStart("enemyL");
                }, r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkI", "四槽：建筑 I");
                    H.Eq(r.StateAfter.EnemyLock, "enemyL", "四槽：敌人 L");
                    H.Eq(r.StateAfter.InteractLock, "interactJ2", "四槽：交互 J2");
                    H.Eq(r.StateAfter.StoryLock, "storyK2", "四槽：剧情 K2");
                    H.Eq(r.StateAfter.LastLock, "enemyL", "最近锁 L");
                    H.Check(RouteFollower.IsFollowingForTest, "L 导航运行");
                });

                ctx.Step("audit-four-slots", "OnTeleportArrived 四槽审计（按槽顺序 + 实际命中）", () =>
                    NavMenu.OnTeleportArrived(), r =>
                {
                    H.NoSpeech(r);
                    var stops = H.StopCalls(r);
                    H.Eq(stops.Length, 4, "OnTeleportArrived 四次按槽尝试");
                    H.Eq(stops[0].Owner, "landmarkI", "槽顺序 1 建筑");
                    H.Eq(stops[1].Owner, "enemyL", "槽顺序 2 怪物");
                    H.Eq(stops[2].Owner, "interactJ2", "槽顺序 3 交互");
                    H.Eq(stops[3].Owner, "storyK2", "槽顺序 4 剧情");
                    H.Eq(stops[0].Matched, false, "建筑未命中");
                    H.Eq(stops[1].Matched, true, "怪物 L 实际命中");
                    H.Eq(stops[2].Matched, false, "交互未命中");
                    H.Eq(stops[3].Matched, false, "剧情未命中");
                    H.Eq(r.StateAfter.LandmarkLock, "null", "清理建筑");
                    H.Eq(r.StateAfter.EnemyLock, "null", "清理怪物");
                    H.Eq(r.StateAfter.InteractLock, "null", "清理交互");
                    H.Eq(r.StateAfter.StoryLock, "null", "清理剧情");
                    H.Eq(r.StateAfter.LastLock, "null", "传送清理不能留下已解除的最近锁");
                });
            }
        };
    }

    static ScenarioSpec EventsAndQueuedArrival()
    {
        var plan = new[]
        {
            "init", "lock-interact", "arrived-interact", "lock-landmark", "arrived-landmark",
            "lock-enemy-auto", "auto-stopped", "lock-enemy-defeat", "defeated",
            "open-menu", "enter-line", "confirm-story", "prepare-queue",
            "raise-arrived-queued", "lock-landmark-b", "flush-old-arrived",
        };
        return new ScenarioSpec
        {
            Id = "S04-events",
            Title = "S1 事件基线：到达保留交互、自动停止、击败、旧 Arrived 回调排队后切 B",
            Plan = plan,
            Body = ctx =>
            {
                H.Player(0, 0, 0);
                var sQ = H.Station("排队剧情", "sQ");
                H.Resolve(sQ, 5000, 0, 0);
                H.Chapter(1, "测试章", H.Line("主线", sQ));

                H.Init(ctx);

                ctx.Step("lock-interact", "锁交互 I", () =>
                {
                    H.ScanInteract("交互I", 1000, 0, 0);
                    NavMenu.OnInteractLongPress();
                    H.LabelLastStart("interactI");
                }, r =>
                {
                    H.Speech(r, "已锁定");
                    H.Eq(r.StateAfter.InteractLock, "interactI", "交互 I");
                });

                ctx.Step("arrived-interact", "交互锁定到达：保留锁", () => RouteFollower.RaiseArrived("交互I"), r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.InteractLock, "interactI", "到达保留交互 I");
                    H.Check(!RouteFollower.IsFollowingForTest, "到达结束导航");
                });

                ctx.Step("lock-landmark", "锁建筑 A", () =>
                {
                    H.ScanBuilding("建筑A", 2000, 0, 0);
                    NavMenu.OnLeftLongPress();
                    H.LabelLastStart("landmarkA");
                }, r =>
                {
                    H.Speech(r, "已锁定，建筑A");
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkA", "建筑 A");
                });

                ctx.Step("arrived-landmark", "建筑锁定到达：按 owner 清建筑", () => RouteFollower.RaiseArrived("建筑A"), r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.LandmarkLock, "null", "到达清建筑 A");
                    H.Eq(r.StateAfter.InteractLock, "interactI", "交互 I 仍在");
                });

                ctx.Step("lock-enemy-auto", "锁敌人 E", () =>
                {
                    H.ScanEnemy("敌人E", 3000, 0, 0);
                    NavMenu.ForceLockEnemy();
                    H.LabelLastStart("enemyE");
                }, r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.EnemyLock, "enemyE", "怪物 E");
                });

                ctx.Step("auto-stopped", "自动停止事件按 owner 清怪物 E", () => RouteFollower.RaiseAutoStopped("剧情推进"), r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.EnemyLock, "null", "自动停止清怪物 E");
                    H.Eq(r.StateAfter.InteractLock, "interactI", "交互 I 仍在");
                    H.Check(!RouteFollower.IsFollowingForTest, "自动停止后导航停止");
                });

                ctx.Step("lock-enemy-defeat", "锁敌人 D 供击败事件", () =>
                {
                    H.ScanEnemy("敌人D", 4000, 0, 0);
                    NavMenu.ForceLockEnemy();
                    H.LabelLastStart("enemyD");
                }, r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.EnemyLock, "enemyD", "怪物 D");
                });

                ctx.Step("defeated", "DefeatSpeaker.Defeated 按名字清怪物 D", () => DefeatSpeaker.RaiseDefeated("敌人D"), r =>
                {
                    H.Speech(r, "目标已击败，导航结束");
                    H.Eq(r.StateAfter.EnemyLock, "null", "击败清怪物 D");
                    H.Eq(r.StateAfter.InteractLock, "interactI", "击败不清交互 I");
                    H.Check(!RouteFollower.IsFollowingForTest, "击败停止导航");
                });

                ctx.Step("open-menu", "打开剧情菜单", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "剧情菜单，测试章，共1条线路，1、主线");
                    H.Eq(r.StateAfter.Mode, "Selecting", "菜单模式");
                });

                ctx.Step("enter-line", "进入主线", () => NavMenu.OnConfirm(), r =>
                {
                    H.Speech(r, "进入主线，共1站，1、排队剧情，50米");
                    H.Eq(r.StateAfter.InStations, true, "站点表");
                });

                ctx.Step("confirm-story", "锁定排队剧情", () =>
                {
                    NavMenu.OnConfirm();
                    H.LabelLastStart("storyQ");
                }, r =>
                {
                    H.Speech(r, "已锁定，排队剧情，前方，50米");
                    H.Eq(r.StateAfter.StoryLock, "storyQ", "剧情 Q");
                    H.Eq(r.StateAfter.InteractLock, "interactI", "交互 I 仍在");
                    H.Check(RouteFollower.IsFollowingForTest, "Q 导航运行");
                });

                ctx.Step("prepare-queue", "启用游戏线程排队模式", () =>
                {
                    NavTestState.FThreadingQueueMode = true;
                }, r =>
                {
                    H.Check(NavTestState.FThreadingQueueMode, "排队模式已开");
                });

                ctx.Step("raise-arrived-queued", "到达事件已到但处理器排队", () => RouteFollower.RaiseArrived("排队剧情"), r =>
                {
                    H.NoSpeech(r);
                    H.Check(FThreading.QueueCount > 0, "处理器应排队未执行");
                    H.Eq(r.StateAfter.StoryLock, "storyQ", "排队未执行时剧情 Q 仍在");
                    H.Eq(r.StateAfter.InteractLock, "interactI", "交互 I 仍在");
                    H.Check(!RouteFollower.IsFollowingForTest, "RaiseArrived 自身结束导航");
                });

                ctx.Step("lock-landmark-b", "排队期间切到锁建筑 B", () =>
                {
                    H.ScanBuilding("建筑B", 6000, 0, 0);
                    NavMenu.OnLeftLongPress();
                    H.LabelLastStart("landmarkB");
                }, r =>
                {
                    H.Speech(r, "已锁定，建筑B");
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkB", "建筑 B");
                    H.Check(RouteFollower.IsFollowingForTest, "B 导航运行");
                });

                ctx.Step("flush-old-arrived", "放行旧到达处理器，仅清原来的剧情锁", () =>
                {
                    FThreading.FlushQueued();
                    NavTestState.FThreadingQueueMode = false;
                }, r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkB", "旧到达不能清新建筑 B");
                    H.Eq(r.StateAfter.StoryLock, "null", "旧到达应清剧情 Q");
                    H.Eq(r.StateAfter.LastLock, "landmarkB", "最近锁仍为 B");
                    H.Eq(r.StateAfter.InteractLock, "interactI", "旧回调未清交互 I");
                    H.Check(ReferenceEquals(RouteFollower.OwnerForTest, NavTestState.LastStartOwner()),
                        "B 仍为导航发起人");
                    H.Check(RouteFollower.IsFollowingForTest, "B 导航仍在运行");
                });
            }
        };
    }

    static ScenarioSpec MenuTeleportFlow()
    {
        var plan = new[]
        {
            "init", "open-menu", "request-on-line", "enter-line", "request-station",
            "choice-false", "choice-true", "set-false-cancel", "confirm-cancel",
            "request-again", "set-accept", "cross-map-confirm", "reopen", "enter-line",
            "request-again2", "set-accept2", "confirm-success-double", "reopen-page",
            "enter-line-page", "request-page", "page-exit",
        };
        return new ScenarioSpec
        {
            Id = "S05-teleport-menu",
            Title = "S2 剧情菜单来源传送：请求/选项/取消/跨图/真实 TeleportHelper 成功/页面强制退出",
            Plan = plan,
            Body = ctx =>
            {
                H.Player(0, 0, 0);
                var sA = H.Station("站A", "sA", pos: new FVector(1000, 0, 0));
                H.Resolve(sA, 1000, 0, 0);
                H.Chapter(1, "测试章", H.Line("主线", sA));
                NavTestState.MapBoundsResult = true;
                NavTestState.MapBoundsMode = "same";
                NavTestState.PreloadEnabled = false;

                H.Init(ctx);

                ctx.Step("open-menu", "打开剧情菜单", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "剧情菜单，测试章，共1条线路，1、主线");
                });

                ctx.Step("request-on-line", "线路表请求传送", () => NavMenu.OnTeleportRequest(), r =>
                {
                    H.Speech(r, "先选线路（十字键上/下），按A键进入");
                    H.Eq(r.StateAfter.Mode, "Selecting", "线路表请求不进入确认");
                });

                ctx.Step("enter-line", "进入主线", () => NavMenu.OnConfirm(), r =>
                {
                    H.Speech(r, "进入主线，共1站，1、站A，10米");
                    H.Eq(r.StateAfter.InStations, true, "站点表");
                });

                ctx.Step("request-station", "站点表请求传送", () => NavMenu.OnTeleportRequest(), r =>
                {
                    H.Speech(r, "是否传送至站A？十字键左右选确认或取消，按A键确定");
                    H.Eq(r.StateAfter.Mode, "TeleportConfirm", "进入传送确认");
                    H.Eq(r.StateAfter.TeleportPending, "null", "菜单来源无待确认锁对象");
                    H.Eq(r.StateAfter.TeleportChoice, true, "默认确认");
                });

                ctx.Step("choice-false", "选择取消", () => NavMenu.OnTeleportChoiceSet(false), r =>
                {
                    H.Speech(r, "取消");
                    H.Eq(r.StateAfter.TeleportChoice, false, "选项为取消");
                });

                ctx.Step("choice-true", "选择确认", () => NavMenu.OnTeleportChoiceSet(true), r =>
                {
                    H.Speech(r, "确认");
                    H.Eq(r.StateAfter.TeleportChoice, true, "选项为确认");
                });

                ctx.Step("set-false-cancel", "再次选取消", () => NavMenu.OnTeleportChoiceSet(false), r =>
                {
                    H.Speech(r, "取消");
                });

                ctx.Step("confirm-cancel", "A 确认取消传送", () => NavMenu.OnTeleportConfirm(), r =>
                {
                    H.Speech(r, "已取消");
                    H.Eq(r.StateAfter.Mode, "Selecting", "剧情来源取消回菜单");
                    H.Eq(r.StateAfter.InStations, true, "菜单保留");
                    H.Eq(r.StateAfter.TeleportPending, "null", "无待确认锁对象");
                });

                ctx.Step("request-again", "再次请求传送", () => NavMenu.OnTeleportRequest(), r =>
                {
                    H.Speech(r, "是否传送至站A？十字键左右选确认或取消，按A键确定");
                    H.Eq(r.StateAfter.Mode, "TeleportConfirm", "再次进入确认");
                });

                ctx.Step("set-accept", "选项保持确认", () => NavMenu.OnTeleportChoiceSet(true), r =>
                {
                    H.Speech(r, "确认");
                });

                ctx.Step("cross-map-confirm", "已知跨图时确认，不启动传送", () =>
                {
                    NavTestState.MapBoundsResult = false;
                    NavTestState.MapBoundsMode = "cross";
                    NavMenu.OnTeleportConfirm();
                }, r =>
                {
                    H.Speech(r, "该站传送不了，走过去吧");
                    H.Eq(r.StateAfter.Mode, "Idle", "跨图确认后菜单退出");
                    H.Eq(r.StateAfter.InStations, false, "跨图不残留站点表");
                    H.Check(!r.NewTeleportCalls.Any(c => c.Kind == "PreloadArm"), "跨图不应启动真实传送");
                    H.Check(r.NewGenericCalls.Any(c => c.Kind == "MapBoundsProvider.IsSameMap" &&
                        c.Args.Any(a => a.Key == "trustedCoords" && a.Value == "True")),
                        "站点自带坐标应传 trustedCoords=true");
                });

                ctx.Step("reopen", "跨图失败后重开菜单", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "剧情菜单，测试章，共1条线路，1、主线");
                });

                ctx.Step("enter-line", "再次进入主线", () => NavMenu.OnConfirm(), r =>
                {
                    H.Speech(r, "进入主线，共1站，1、站A，10米");
                });

                ctx.Step("request-again2", "恢复同图后再次请求传送", () =>
                {
                    NavTestState.MapBoundsResult = true;
                    NavTestState.MapBoundsMode = "same";
                    NavMenu.OnTeleportRequest();
                }, r =>
                {
                    H.Speech(r, "是否传送至站A？十字键左右选确认或取消，按A键确定");
                    H.Eq(r.StateAfter.Mode, "TeleportConfirm", "同图进入确认");
                });

                ctx.Step("set-accept2", "选项确认为确认", () => NavMenu.OnTeleportChoiceSet(true), r =>
                {
                    H.Speech(r, "确认");
                });

                ctx.Step("confirm-success-double", "连续两次 A：真实 TeleportHelper 确认到达后清菜单", () =>
                {
                    H.ResetTeleportObservation();
                    NavMenu.OnTeleportConfirm();
                    NavMenu.OnTeleportConfirm();
                    H.WaitTeleportConfirmed();
                }, r =>
                {
                    H.Speech(r, "正在前往站A", "已到达站A");
                    H.Eq(NavTestState.LastTeleportOutcome, "ConfirmedArrived", "真实结果");
                    H.Eq(r.StateAfter.Mode, "Idle", "完成后面模式");
                    H.Eq(r.StateAfter.MenuCount, 0, "到达清理菜单");
                    H.Eq(r.StateAfter.ChapterId, null, "到达清理章节");
                    H.Eq(r.StateAfter.InStations, false, "到达清理站点表");
                    H.Check(r.NewTeleportCalls.Any(c => c.Kind == "PreloadArm"), "应走预载入口");
                    H.Check(!r.NewTeleportCalls.Any(c => c.Kind == "PreloadRelease"), "预载未启用时无释放");
                    H.Check(r.NewTeleportCalls.Any(c => c.Kind == "SetActorLocation"), "应发生坐标移动");
                });

                ctx.Step("reopen-page", "页面退出测试前重开菜单", () =>
                {
                    H.Player(0, 0, 0);
                    NavMenu.OnUpLongPress();
                }, r =>
                {
                    H.Speech(r, "剧情菜单，测试章，共1条线路，1、主线");
                });

                ctx.Step("enter-line-page", "进入主线", () => NavMenu.OnConfirm(), r =>
                {
                    H.Speech(r, "进入主线，共1站，1、站A，10米");
                });

                ctx.Step("request-page", "进入传送确认待页面退出", () => NavMenu.OnTeleportRequest(), r =>
                {
                    H.Speech(r, "是否传送至站A？十字键左右选确认或取消，按A键确定");
                    H.Eq(r.StateAfter.Mode, "TeleportConfirm", "确认态");
                });

                ctx.Step("page-exit", "页面切换强制退出传送确认", () => NavMenu.ExitMenuOnUiOpen("切到非战斗主页面"), r =>
                {
                    H.Speech(r, "已取消");
                    H.Eq(r.StateAfter.Mode, "Idle", "页面退出后模式");
                    H.Eq(r.StateAfter.MenuCount, 0, "页面退出清菜单");
                    H.Eq(r.StateAfter.TeleportPending, "null", "页面退出清待确认");
                });
            }
        };
    }

    static ScenarioSpec LockTeleportRequests()
    {
        var plan = new[]
        {
            "init", "lock-landmark", "landmark-request", "choice-false", "confirm-cancel",
            "cleanup-landmark", "lock-interact", "interact-request", "cancel-up",
            "cleanup-interact", "lock-enemy", "enemy-request", "cancel-back",
            "cleanup-enemy", "empty-landmark", "open-menu", "request-non-idle",
            "exit-menu", "lock-cross-landmark", "cross-map-request", "cleanup-cross",
            "lock-enemy-shift", "shift-enter-success", "panel-interact-teleport",
        };
        return new ScenarioSpec
        {
            Id = "S06-teleport-locks",
            Title = "S2 锁定源传送：三锁询问/空槽/非空闲、取消三条路径、跨图、Shift+Enter、面板直传",
            Plan = plan,
            Body = ctx =>
            {
                H.Player(0, 0, 0);
                var sA = H.Station("站A", "sA");
                H.Resolve(sA, 1000, 0, 0);
                H.Chapter(1, "测试章", H.Line("主线", sA));
                NavTestState.MapBoundsResult = true;
                NavTestState.MapBoundsMode = "same";
                NavTestState.PreloadEnabled = false;

                H.Init(ctx);

                ctx.Step("lock-landmark", "锁建筑 A", () =>
                {
                    H.ScanBuilding("建筑A", 1000, 0, 0);
                    NavMenu.OnLeftLongPress();
                    H.LabelLastStart("landmarkA");
                }, r =>
                {
                    H.Speech(r, "已锁定，建筑A");
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkA", "建筑 A");
                });

                ctx.Step("landmark-request", "双击左向建筑锁请求传送", () => NavMenu.OnLandmarkTeleportRequest(), r =>
                {
                    H.Speech(r, "是否传送至建筑A？十字键左右选确认或取消，按A键确定");
                    H.Eq(r.StateAfter.Mode, "TeleportConfirm", "进入确认");
                    H.Eq(r.StateAfter.TeleportPending, "landmarkA", "待确认对象 A");
                    H.Eq(r.StateAfter.TeleportChoice, true, "默认确认");
                });

                ctx.Step("choice-false", "选择取消", () => NavMenu.OnTeleportChoiceSet(false), r =>
                {
                    H.Speech(r, "取消");
                });

                ctx.Step("confirm-cancel", "确认取消锁定点传送", () => NavMenu.OnTeleportConfirm(), r =>
                {
                    H.Speech(r, "已取消");
                    H.Eq(r.StateAfter.Mode, "Idle", "锁定来源取消回空闲");
                    H.Eq(r.StateAfter.TeleportPending, "null", "待确认对象清空");
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkA", "取消保留锁");
                    H.Check(RouteFollower.IsFollowingForTest, "取消保留导航");
                    H.Check(!r.NewTeleportCalls.Any(c => c.Kind == "SetActorLocation"), "取消不应移动");
                });

                ctx.Step("cleanup-landmark", "清理建筑 A", () => NavMenu.OnTeleportArrived(), r =>
                {
                    H.Eq(r.StateAfter.LandmarkLock, "null", "A 清空");
                });

                ctx.Step("lock-interact", "锁交互 A", () =>
                {
                    H.ScanInteract("交互A", 2000, 0, 0);
                    NavMenu.OnInteractLongPress();
                    H.LabelLastStart("interactA");
                }, r =>
                {
                    H.Speech(r, "已锁定");
                    H.Eq(r.StateAfter.InteractLock, "interactA", "交互 A");
                });

                ctx.Step("interact-request", "双击右向交互锁请求传送", () => NavMenu.OnInteractTeleportRequest(), r =>
                {
                    H.Speech(r, "是否传送至交互A？十字键左右选确认或取消，按A键确定");
                    H.Eq(r.StateAfter.Mode, "TeleportConfirm", "进入确认");
                    H.Eq(r.StateAfter.TeleportPending, "interactA", "待确认对象");
                });

                ctx.Step("cancel-up", "传送确认态长按上取消", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "已取消传送");
                    H.Eq(r.StateAfter.Mode, "Idle", "长按上取消回空闲");
                    H.Eq(r.StateAfter.InteractLock, "interactA", "取消保留交互锁");
                    H.Check(RouteFollower.IsFollowingForTest, "取消保留导航");
                });

                ctx.Step("cleanup-interact", "清理交互 A", () => NavMenu.OnTeleportArrived(), r =>
                {
                    H.Eq(r.StateAfter.InteractLock, "null", "交互清空");
                });

                ctx.Step("lock-enemy", "强行锁敌人 A", () =>
                {
                    H.ScanEnemy("敌人A", 3000, 0, 0);
                    NavMenu.ForceLockEnemy();
                    H.LabelLastStart("enemyA");
                }, r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.EnemyLock, "enemyA", "敌人 A");
                });

                ctx.Step("enemy-request", "双击下向怪物锁请求传送", () => NavMenu.OnEnemyTeleportRequest(), r =>
                {
                    H.Speech(r, "是否传送至敌人A？十字键左右选确认或取消，按A键确定");
                    H.Eq(r.StateAfter.Mode, "TeleportConfirm", "进入确认");
                    H.Eq(r.StateAfter.TeleportPending, "enemyA", "待确认对象");
                });

                ctx.StepResult<bool>("cancel-back", "传送确认态退格取消（锁定来源）", () => NavMenu.OnBackspace(), r =>
                {
                    H.Eq(r.ReturnValue, "true", "退格返回值");
                    H.Speech(r, "已取消传送");
                    H.Eq(r.StateAfter.Mode, "Idle", "退格取消回空闲");
                    H.Eq(r.StateAfter.EnemyLock, "enemyA", "取消保留怪物锁");
                });

                ctx.Step("cleanup-enemy", "清理敌人 A", () => NavMenu.OnTeleportArrived(), r =>
                {
                    H.Eq(r.StateAfter.EnemyLock, "null", "敌人清空");
                });

                ctx.Step("empty-landmark", "空建筑槽请求传送", () => NavMenu.OnLandmarkTeleportRequest(), r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.Mode, "Idle", "空槽无操作");
                });

                ctx.Step("open-menu", "打开剧情菜单准备非空闲请求", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "剧情菜单，测试章，共1条线路，1、主线");
                    H.Eq(r.StateAfter.Mode, "Selecting", "菜单模式");
                });

                ctx.Step("request-non-idle", "菜单态请求建筑锁传送应忽略", () => NavMenu.OnLandmarkTeleportRequest(), r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.Mode, "Selecting", "非空闲不进入确认");
                });

                ctx.Step("exit-menu", "退出菜单", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "退出导航");
                    H.Eq(r.StateAfter.Mode, "Idle", "退出菜单");
                });

                ctx.Step("lock-cross-landmark", "锁跨图建筑", () =>
                {
                    H.ScanBuilding("跨图建筑", 4000, 0, 0);
                    NavMenu.OnLeftLongPress();
                    H.LabelLastStart("landmarkCross");
                }, r =>
                {
                    H.Speech(r, "已锁定，跨图建筑");
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkCross", "跨图建筑");
                });

                ctx.Step("cross-map-request", "跨图请求被拦", () =>
                {
                    NavTestState.MapBoundsResult = false;
                    NavTestState.MapBoundsMode = "cross";
                    NavMenu.OnLandmarkTeleportRequest();
                }, r =>
                {
                    H.Speech(r, "跨图建筑不在当前地图，传送不了");
                    H.Eq(r.StateAfter.Mode, "Idle", "跨图不进入确认");
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkCross", "跨图保留锁");
                });

                ctx.Step("cleanup-cross", "清理跨图建筑", () => NavMenu.OnTeleportArrived(), r =>
                {
                    H.Eq(r.StateAfter.LandmarkLock, "null", "跨图建筑清空");
                });

                ctx.Step("lock-enemy-shift", "锁敌人 S 供 Shift+Enter", () =>
                {
                    NavTestState.World = new UWorld();
                    NavTestState.MapBoundsResult = true;
                    NavTestState.MapBoundsMode = "same";
                    H.ScanEnemy("敌人S", 5000, 0, 0);
                    NavMenu.ForceLockEnemy();
                    H.LabelLastStart("enemyS");
                }, r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.EnemyLock, "enemyS", "敌人 S");
                });

                ctx.Step("shift-enter-success", "Shift+Enter 当前锁直传（怪物快传）", () =>
                {
                    H.ResetTeleportObservation();
                    NavMenu.OnCurrentLockTeleportRequest();
                    H.WaitTeleportConfirmed();
                }, r =>
                {
                    H.Speech(r, "已到达敌人S");
                    H.Eq(NavTestState.LastTeleportOutcome, "ConfirmedArrived", "真实结果");
                    H.Eq(r.StateAfter.Mode, "Idle", "直传后空闲");
                    H.Eq(r.StateAfter.EnemyLock, "null", "到达清怪物锁");
                    H.Check(!r.NewTeleportCalls.Any(c => c.Kind == "PreloadArm"), "怪物快传不预载");
                    H.Check(r.NewTeleportCalls.Any(c => c.Kind == "SetActorLocation"), "怪物快传直接搬人");
                });

                ctx.StepResult<bool>("panel-interact-teleport", "面板 TryTeleportInteractPoint 直传（可信坐标）", () =>
                {
                    H.ResetTeleportObservation();
                    bool ok = NavMenu.TryTeleportInteractPoint("面板点", 6000, 0, 0, null, true);
                    H.WaitTeleportConfirmed();
                    return ok;
                }, r =>
                {
                    H.Eq(r.ReturnValue, "true", "面板直传返回");
                    H.Speech(r, "正在前往面板点", "已到达面板点");
                    H.Check(r.NewTeleportCalls.Any(c => c.Kind == "PreloadArm"), "普通面板直传走预载入口");
                    H.Check(!r.NewTeleportCalls.Any(c => c.Kind == "PreloadRelease"), "预载未启用时不释放");
                    H.Check(r.NewGenericCalls.Any(c => c.Kind == "MapBoundsProvider.IsSameMap" &&
                        c.Args.Any(a => a.Key == "trustedCoords" && a.Value == "True")),
                        "面板可信坐标应传 trustedCoords=true");
                });
            }
        };
    }

    static ScenarioSpec DynamicTeleportEdges()
    {
        var plan = new[]
        {
            "init", "lock-enemy-move", "move-and-request", "move-and-confirm-success",
            "lock-enemy-dead", "request-dead", "cleanup-dead", "lock-enemy-destroyed",
            "request-destroyed", "cleanup-destroyed", "lock-landmark-player",
            "landmark-request", "confirm-player-missing", "cleanup-player",
            "restore-player", "lock-enemy-dead-confirm", "enemy-request-ok",
            "confirm-dead", "cleanup-dead2", "lock-enemy-destroyed-confirm",
            "enemy-request-ok2", "confirm-destroyed", "cleanup-destroyed2",
            "lock-enemy-interact-data", "request-interact-data", "confirm-interact-data",
        };
        return new ScenarioSpec
        {
            Id = "S07-teleport-dynamic",
            Title = "S2 动态目标与异常：确认前移动/死亡/销毁/玩家消失，带交互数据的怪物例外",
            Plan = plan,
            Body = ctx =>
            {
                H.Player(0, 0, 0);
                H.Chapter(1, "测试章");
                NavTestState.MapBoundsResult = true;
                NavTestState.MapBoundsMode = "same";
                NavTestState.PreloadEnabled = false;
                // 初始化扫描传送所需的本轮世界。该场景由独立进程直接运行，不经过 NavTestState.Reset。
                NavTestState.World = new UWorld();
                var enemyMove = NavTestState.AddActor("敌人Move", new FVector(1000, 0, 0), label: "enemyMoveActor");
                var enemyDead = NavTestState.AddActor("敌人Dead", new FVector(10000, 0, 0),
                    bar: new BUC_UnitBarInfoData(), label: "enemyDeadActor");
                var enemyDestroyed = NavTestState.AddActor("敌人Destroyed", new FVector(11000, 0, 0),
                    bar: new BUC_UnitBarInfoData(), label: "enemyDestroyedActor");
                var enemyDead2 = NavTestState.AddActor("敌人Dead2", new FVector(12000, 0, 0),
                    bar: new BUC_UnitBarInfoData(), label: "enemyDead2Actor");
                var enemyDestroyed2 = NavTestState.AddActor("敌人Destroyed2", new FVector(13000, 0, 0),
                    bar: new BUC_UnitBarInfoData(), label: "enemyDestroyed2Actor");
                var enemyInteract = NavTestState.AddActor("敌人交互", new FVector(14000, 0, 0),
                    interact: new BUC_InteractData(), label: "enemyInteractActor");

                H.Init(ctx);

                ctx.Step("lock-enemy-move", "锁会移动的敌人", () =>
                {
                    H.ScanEnemy("敌人Move", 1000, 0, 0, enemyMove);
                    NavMenu.ForceLockEnemy();
                    H.LabelLastStart("enemyMove");
                }, r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.EnemyLock, "enemyMove", "动态敌人锁");
                });

                ctx.Step("move-and-request", "目标移动到 P1 后请求传送", () =>
                {
                    enemyMove.Position = new FVector(2000, 0, 0);
                    NavMenu.OnEnemyTeleportRequest();
                }, r =>
                {
                    H.Speech(r, "是否传送至敌人Move？十字键左右选确认或取消，按A键确定");
                    H.Eq(r.StateAfter.Mode, "TeleportConfirm", "进入确认");
                    H.Eq(r.StateAfter.TeleportPending, "enemyMove", "待确认锁对象");
                });

                ctx.Step("move-and-confirm-success", "目标再次移动到 P2 后确认：应使用确认时实时坐标", () =>
                {
                    enemyMove.Position = new FVector(3000, 0, 0);
                    H.ResetTeleportObservation();
                    NavMenu.OnTeleportConfirm();
                    H.WaitTeleportConfirmed();
                }, r =>
                {
                    H.Speech(r, "已到达敌人Move");
                    H.Eq(NavTestState.LastTeleportOutcome, "ConfirmedArrived", "真实结果");
                    H.Eq(r.StateAfter.EnemyLock, "null", "到达清锁");
                    H.Check(!r.NewTeleportCalls.Any(c => c.Kind == "PreloadArm"), "怪物快传不预载");
                    var move = r.NewTeleportCalls.LastOrDefault(c => c.Kind == "SetActorLocation");
                    H.Check(move != null && move.X.HasValue && Math.Abs(move.X.Value - 2800f) < 5f,
                        $"最终落点应基于确认时 P2(3000) 偏移 200cm：实际 X={move?.X}");
                });

                ctx.Step("lock-enemy-dead", "锁敌人 Dead", () =>
                {
                    H.Player(0, 0, 0);
                    H.ScanEnemy("敌人Dead", 10000, 0, 0, enemyDead);
                    NavMenu.ForceLockEnemy();
                    H.LabelLastStart("enemyDead");
                }, r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.EnemyLock, "enemyDead", "Dead 锁");
                });

                ctx.Step("request-dead", "目标已死时请求传送", () =>
                {
                    enemyDead.UnitBar!.IsDead = true;
                    NavMenu.OnEnemyTeleportRequest();
                }, r =>
                {
                    H.Speech(r, "目标已被击败，传送不了");
                    H.Eq(r.StateAfter.Mode, "Idle", "死亡不进入确认");
                    H.Eq(r.StateAfter.EnemyLock, "enemyDead", "死亡保留锁");
                });

                ctx.Step("cleanup-dead", "清理 Dead", () => NavMenu.OnTeleportArrived(), r =>
                {
                    H.Eq(r.StateAfter.EnemyLock, "null", "Dead 清空");
                });

                ctx.Step("lock-enemy-destroyed", "锁敌人 Destroyed", () =>
                {
                    H.ScanEnemy("敌人Destroyed", 11000, 0, 0, enemyDestroyed);
                    NavMenu.ForceLockEnemy();
                    H.LabelLastStart("enemyDestroyed");
                }, r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.EnemyLock, "enemyDestroyed", "Destroyed 锁");
                });

                ctx.Step("request-destroyed", "目标已销毁时请求传送", () =>
                {
                    enemyDestroyed.IsDestroyed = true;
                    NavMenu.OnEnemyTeleportRequest();
                }, r =>
                {
                    H.Speech(r, "目标已消失，传送不了");
                    H.Eq(r.StateAfter.Mode, "Idle", "销毁不进入确认");
                });

                ctx.Step("cleanup-destroyed", "清理 Destroyed", () => NavMenu.OnTeleportArrived(), r =>
                {
                    H.Eq(r.StateAfter.EnemyLock, "null", "Destroyed 清空");
                });

                ctx.Step("lock-landmark-player", "锁建筑 P 并恢复玩家", () =>
                {
                    H.Player(0, 0, 0);
                    H.ScanBuilding("建筑P", 5000, 0, 0);
                    NavMenu.OnLeftLongPress();
                    H.LabelLastStart("landmarkP");
                }, r =>
                {
                    H.Speech(r, "已锁定，建筑P");
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkP", "建筑 P");
                });

                ctx.Step("landmark-request", "请求建筑 P 传送", () => NavMenu.OnLandmarkTeleportRequest(), r =>
                {
                    H.Speech(r, "是否传送至建筑P？十字键左右选确认或取消，按A键确定");
                    H.Eq(r.StateAfter.Mode, "TeleportConfirm", "进入确认");
                });

                ctx.Step("confirm-player-missing", "确认时玩家消失", () =>
                {
                    H.ClearPlayer();
                    NavMenu.OnTeleportConfirm();
                }, r =>
                {
                    H.Speech(r, "无法获取玩家位置");
                    H.Eq(r.StateAfter.Mode, "Idle", "玩家消失退出确认");
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkP", "玩家消失保留锁");
                });

                ctx.Step("cleanup-player", "清理玩家缺失时的建筑 P", () => NavMenu.OnTeleportArrived(), r =>
                {
                    H.Eq(r.StateAfter.LandmarkLock, "null", "建筑 P 清空");
                });

                ctx.Step("restore-player", "恢复玩家", () => H.Player(0, 0, 0), r =>
                {
                    H.Check(NavTestState.Pawn != null, "玩家已恢复");
                });

                ctx.Step("lock-enemy-dead-confirm", "锁敌人 Dead2", () =>
                {
                    H.ScanEnemy("敌人Dead2", 12000, 0, 0, enemyDead2);
                    NavMenu.ForceLockEnemy();
                    H.LabelLastStart("enemyDead2");
                }, r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.EnemyLock, "enemyDead2", "Dead2 锁");
                });

                ctx.Step("enemy-request-ok", "请求敌人 Dead2 传送", () => NavMenu.OnEnemyTeleportRequest(), r =>
                {
                    H.Speech(r, "是否传送至敌人Dead2？十字键左右选确认或取消，按A键确定");
                    H.Eq(r.StateAfter.Mode, "TeleportConfirm", "进入确认");
                });

                ctx.Step("confirm-dead", "确认时目标已死", () =>
                {
                    enemyDead2.UnitBar!.IsDead = true;
                    NavMenu.OnTeleportConfirm();
                }, r =>
                {
                    H.Speech(r, "目标已被击败，传送不了");
                    H.Eq(r.StateAfter.Mode, "Idle", "目标死亡退出确认");
                    H.Eq(r.StateAfter.EnemyLock, "enemyDead2", "死亡保留锁");
                });

                ctx.Step("cleanup-dead2", "清理 Dead2", () => NavMenu.OnTeleportArrived(), r =>
                {
                    H.Eq(r.StateAfter.EnemyLock, "null", "Dead2 清空");
                });

                ctx.Step("lock-enemy-destroyed-confirm", "锁敌人 Destroyed2", () =>
                {
                    H.ScanEnemy("敌人Destroyed2", 13000, 0, 0, enemyDestroyed2);
                    NavMenu.ForceLockEnemy();
                    H.LabelLastStart("enemyDestroyed2");
                }, r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.EnemyLock, "enemyDestroyed2", "Destroyed2 锁");
                });

                ctx.Step("enemy-request-ok2", "请求敌人 Destroyed2 传送", () => NavMenu.OnEnemyTeleportRequest(), r =>
                {
                    H.Speech(r, "是否传送至敌人Destroyed2？十字键左右选确认或取消，按A键确定");
                    H.Eq(r.StateAfter.Mode, "TeleportConfirm", "进入确认");
                });

                ctx.Step("confirm-destroyed", "确认时目标已销毁", () =>
                {
                    enemyDestroyed2.IsDestroyed = true;
                    NavMenu.OnTeleportConfirm();
                }, r =>
                {
                    H.Speech(r, "目标已消失，传送不了");
                    H.Eq(r.StateAfter.Mode, "Idle", "目标销毁退出确认");
                });

                ctx.Step("cleanup-destroyed2", "清理 Destroyed2", () => NavMenu.OnTeleportArrived(), r =>
                {
                    H.Eq(r.StateAfter.EnemyLock, "null", "Destroyed2 清空");
                });

                ctx.Step("lock-enemy-interact-data", "锁带交互数据的敌人", () =>
                {
                    H.ScanEnemy("敌人交互", 14000, 0, 0, enemyInteract);
                    NavMenu.ForceLockEnemy();
                    H.LabelLastStart("enemyInteract");
                }, r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.EnemyLock, "enemyInteract", "交互怪物锁");
                });

                ctx.Step("request-interact-data", "请求带交互数据敌人传送", () => NavMenu.OnEnemyTeleportRequest(), r =>
                {
                    H.Speech(r, "是否传送至敌人交互？十字键左右选确认或取消，按A键确定");
                    H.Eq(r.StateAfter.Mode, "TeleportConfirm", "进入确认");
                });

                ctx.Step("confirm-interact-data", "带交互数据的普通扫描怪物仍直传", () =>
                {
                    H.ResetTeleportObservation();
                    NavMenu.OnTeleportConfirm();
                    H.WaitTeleportConfirmed();
                }, r =>
                {
                    H.Speech(r, "已到达敌人交互");
                    H.Check(!r.NewTeleportCalls.Any(c => c.Kind == "PreloadArm"),
                        "带交互数据不能让普通怪物误走旧预载");
                    H.Check(!r.NewTeleportCalls.Any(c => c.Kind == "PreloadRelease"), "预载未启用时不释放");
                });
            }
        };
    }

    static ScenarioSpec TeleportOutcomes()
    {
        var plan = new[]
        {
            "init", "lock-landmark-fail", "request-fail", "confirm-fail", "cleanup-fail",
            "lock-landmark-unconfirmed", "request-unconfirmed", "confirm-start-unconfirmed",
            "clear-player-during", "wait-unconfirmed", "restore-player", "cleanup-unconfirmed",
            "start-A-and-B", "wait-B-success", "no-preload-A", "no-preload-B",
        };
        return new ScenarioSpec
        {
            Id = "S08-teleport-outcomes",
            Title = "S2 结果链：真实 TeleportHelper 失败/未确认/旧任务被 B 取代，失败不冒充成功",
            Plan = plan,
            Body = ctx =>
            {
                H.Player(0, 0, 0);
                var sA = H.Station("站A", "sA");
                var sB = H.Station("站B", "sB");
                H.Resolve(sA, 1000, 0, 0);
                H.Resolve(sB, 2000, 0, 0);
                H.Chapter(1, "测试章", H.Line("主线", sA, sB));
                NavTestState.MapBoundsResult = true;
                NavTestState.MapBoundsMode = "same";
                NavTestState.PreloadEnabled = false;
                NavTestState.TeleportMoveEnabled = true;

                H.Init(ctx);

                ctx.Step("lock-landmark-fail", "锁建筑 Fail", () =>
                {
                    NavTestState.World = new UWorld();
                    H.ScanBuilding("失败建筑", 5000, 0, 0);
                    NavMenu.OnLeftLongPress();
                    H.LabelLastStart("landmarkFail");
                }, r =>
                {
                    H.Speech(r, "已锁定，失败建筑");
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkFail", "失败建筑锁");
                });

                ctx.Step("request-fail", "请求失败建筑传送", () => NavMenu.OnLandmarkTeleportRequest(), r =>
                {
                    H.Speech(r, "是否传送至失败建筑？十字键左右选确认或取消，按A键确定");
                    H.Eq(r.StateAfter.Mode, "TeleportConfirm", "进入确认");
                });

                ctx.Step("confirm-fail", "确认后真实传送一直未到达：失败", () =>
                {
                    H.ResetTeleportObservation();
                    NavTestState.TeleportMoveEnabled = false;
                    NavMenu.OnTeleportConfirm();
                }, r =>
                {
                    H.Speech(r, "传送失败。");
                    H.Check(!r.NewTeleportCalls.Any(c => c.Kind == "PreloadArm"), "失败也不预载");
                    H.Eq(NavTestState.LastTeleportOutcome, "Failed", "真实结果");
                    H.Eq(NavTestState.ConfirmedCleanupCount, 0, "失败不得调用到达清理");
                    H.Eq(r.StateAfter.Mode, "Idle", "失败后空闲");
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkFail", "失败保留锁");
                    H.Check(RouteFollower.IsFollowingForTest, "失败保留导航");
                });

                ctx.Step("cleanup-fail", "清理失败建筑并恢复移动接口", () =>
                {
                    NavTestState.TeleportMoveEnabled = true;
                    NavMenu.OnTeleportArrived();
                }, r =>
                {
                    H.Eq(r.StateAfter.LandmarkLock, "null", "失败建筑清空");
                });

                ctx.Step("lock-landmark-unconfirmed", "通过概览锁定，验证旧传送等待期间玩家消失", () =>
                {
                    H.Check(NavMenu.TryLockInteractPoint("未确认建筑", 2000, 0, 0, null), "概览锁定成功");
                    H.LabelLastStart("landmarkUnconfirmed");
                }, r =>
                {
                    H.Speech(r, "已锁定，未确认建筑，前方，20米");
                    H.Eq(r.StateAfter.InteractLock, "landmarkUnconfirmed", "未确认建筑锁");
                });

                ctx.Step("request-unconfirmed", "请求未确认建筑传送", () => NavMenu.OnInteractTeleportRequest(), r =>
                {
                    H.Speech(r, "是否传送至未确认建筑？十字键左右选确认或取消，按A键确定");
                    H.Eq(r.StateAfter.Mode, "TeleportConfirm", "进入确认");
                });

                ctx.Step("confirm-start-unconfirmed", "确认发送真实传送任务（不等待）", () =>
                {
                    H.ResetTeleportObservation();
                    NavMenu.OnTeleportConfirm();
                }, r =>
                {
                    H.ContainsSpeech(r, "正在前往未确认建筑");
                    H.Eq(r.StateAfter.Mode, "Idle", "确认后离态");
                    H.Eq(r.StateAfter.InteractLock, "landmarkUnconfirmed", "发送后锁仍在");
                    H.Eq(NavTestState.ConfirmedCleanupCount, 0, "尚未到达清理");
                });

                ctx.Step("clear-player-during", "传送等待期间玩家消失", () => H.ClearPlayer(), r =>
                {
                    H.NoSpeech(r);
                });

                ctx.Step("wait-unconfirmed", "等待真实传送给出未确认", () => H.WaitTeleportOutcome("Unconfirmed"), r =>
                {
                    H.ContainsSpeech(r, "无法确认位置，导航保留");
                    H.Eq(NavTestState.LastTeleportOutcome, "Unconfirmed", "真实结果");
                    H.Eq(NavTestState.ConfirmedCleanupCount, 0, "未确认不得调用到达清理");
                    H.Eq(r.StateAfter.InteractLock, "landmarkUnconfirmed", "未确认保留锁");
                    H.Check(RouteFollower.IsFollowingForTest, "未确认保留导航");
                });

                ctx.Step("restore-player", "恢复玩家", () => H.Player(0, 0, 0), r =>
                {
                    H.Check(NavTestState.Pawn != null, "玩家已恢复");
                });

                ctx.Step("cleanup-unconfirmed", "清理未确认建筑", () => NavMenu.OnTeleportArrived(), r =>
                {
                    H.Eq(r.StateAfter.InteractLock, "null", "未确认建筑清空");
                });

                // 用已有的预载替身分别放行 A、B。先断言旧任务被丢弃，再让 B 移动，
                // 避免两个真实异步任务同时结束时日志先后和步骤归属随线程调度改变。
                var gateA = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var gateB = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                ctx.StepResult<string>("start-A-and-B", "连续发出传送 A 与 B，先放行被取代的 A", () =>
                {
                    H.ResetTeleportObservation();
                    bool a, b;
                    try
                    {
                        TeleportPreloader.Pending = gateA.Task;
                        a = NavMenu.TryTeleportStation(sA);
                        TeleportPreloader.Pending = gateB.Task;
                        b = NavMenu.TryTeleportStation(sB);
                    }
                    finally { TeleportPreloader.Pending = null; }
                    gateA.SetResult(true);
                    H.WaitUntil(() => NavTestState.LogsSnapshot()
                        .Any(l => l.Text.Contains("结果=Superseded", StringComparison.Ordinal)),
                        "A 旧任务晚到并被标记 Superseded", 8000);
                    return $"A={a},B={b}";
                }, r =>
                {
                    H.Eq(r.ReturnValue, "A=True,B=True", "两次启动返回");
                    H.NoSpeech(r);
                    H.Check(r.NewTeleportCalls.Select(c => (c.Kind, c.Name)).SequenceEqual(
                        new[] { ("PreloadArm", "站A"), ("PreloadArm", "站B") }), "只能预载 A、B，不得移动或释放");
                    H.Eq(NavTestState.ConfirmedCleanupCount, 0, "A/B 尚未到达");
                    H.Eq(r.NewLogs.Count(l => l.Text.Contains("结果=Superseded", StringComparison.Ordinal)),
                        1, "A 旧任务应晚到并被标记 Superseded");
                });

                ctx.Step("wait-B-success", "放行 B，只有 B 能移动和收尾", () =>
                {
                    gateB.SetResult(true);
                    H.WaitTeleportConfirmed();
                }, r =>
                {
                    H.Speech(r, "已到达站B");
                    H.Eq(NavTestState.LastTeleportOutcome, "ConfirmedArrived", "最终结果");
                    H.Eq(NavTestState.ConfirmedCleanupCount, 1, "只清理一次");
                    H.Eq(r.NewTeleportCalls.Single(c => c.Kind == "SetActorLocation").X, 1800f, "只有 B 的落点");
                    H.Eq(r.NewTeleportCalls.Count(c => c.Kind == "PreloadRelease"), 1, "只释放 B");
                });

                // 预载时由预载器负责说出发句。分别实跑无预载路径，保留原先两句出发提示的核验。
                void CheckDeparture(string id, StoryData.StoryStation station, string expected)
                {
                    ctx.Step(id, "无预载直传" + expected, () =>
                    {
                        H.Player(0, 0, 0);
                        H.ResetTeleportObservation();
                        H.Check(NavMenu.TryTeleportStation(station), "无预载启动");
                        H.WaitTeleportConfirmed();
                    }, r =>
                    {
                        H.Speech(r, "正在前往" + expected, "已到达" + expected);
                        H.Eq(NavTestState.ConfirmedCleanupCount, 1, "无预载确认到达一次");
                    });
                }
                CheckDeparture("no-preload-A", sA, "站A");
                CheckDeparture("no-preload-B", sB, "站B");
            }
        };
    }

    static ScenarioSpec TeleportIntegration()
    {
        var plan = new[]
        {
            "init", "lock-landmark-i", "stop-nav-i", "lock-interact-j", "stop-nav-j",
            "trylock-story-k", "stop-nav-k", "lock-enemy-l", "request-landmark",
            "accept", "confirm-success-real",
        };
        return new ScenarioSpec
        {
            Id = "S09-teleport-integration",
            Title = "S2 真实联动：四槽占用 + 真实 TeleportHelper 确认到达才由真实 NavMenu 清四槽",
            Plan = plan,
            Body = ctx =>
            {
                H.Player(0, 0, 0);
                var sK = H.Station("剧情K", "sK");
                H.Resolve(sK, 9000, 0, 0);
                H.Chapter(1, "测试章", H.Line("主线", sK));
                NavTestState.MapBoundsResult = true;
                NavTestState.MapBoundsMode = "same";
                NavTestState.PreloadEnabled = true;

                H.Init(ctx);

                ctx.Step("lock-landmark-i", "锁建筑 I", () =>
                {
                    NavTestState.World = new UWorld();
                    H.ScanBuilding("建筑I", 1000, 0, 0);
                    NavMenu.OnLeftLongPress();
                    H.LabelLastStart("landmarkI");
                }, r =>
                {
                    H.Speech(r, "已锁定，建筑I");
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkI", "建筑 I");
                });

                ctx.Step("stop-nav-i", "停止 I 导航但保留槽", () => RouteFollower.Stop(), r =>
                {
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkI", "I 保留");
                });

                ctx.Step("lock-interact-j", "锁交互 J", () =>
                {
                    H.ScanInteract("交互J", 2000, 0, 0);
                    NavMenu.OnInteractLongPress();
                    H.LabelLastStart("interactJ");
                }, r =>
                {
                    H.Speech(r, "已锁定");
                    H.Eq(r.StateAfter.InteractLock, "interactJ", "交互 J");
                });

                ctx.Step("stop-nav-j", "停止 J 导航但保留槽", () => RouteFollower.Stop(), r =>
                {
                    H.Eq(r.StateAfter.InteractLock, "interactJ", "J 保留");
                });

                ctx.StepResult<bool>("trylock-story-k", "面板锁剧情 K", () =>
                {
                    bool ok = NavMenu.TryLockStation(sK);
                    H.LabelLastStart("storyK");
                    return ok;
                }, r =>
                {
                    H.Eq(r.ReturnValue, "true", "剧情 K 返回");
                    H.Speech(r, "已锁定，剧情K，前方，90米");
                    H.Eq(r.StateAfter.StoryLock, "storyK", "剧情 K");
                });

                ctx.Step("stop-nav-k", "停止 K 导航但保留槽", () => RouteFollower.Stop(), r =>
                {
                    H.Eq(r.StateAfter.StoryLock, "storyK", "K 保留");
                });

                ctx.Step("lock-enemy-l", "锁敌人 L，导航运行", () =>
                {
                    H.ScanEnemy("敌人L", 3000, 0, 0);
                    NavMenu.ForceLockEnemy();
                    H.LabelLastStart("enemyL");
                }, r =>
                {
                    H.NoSpeech(r);
                    H.Eq(r.StateAfter.LandmarkLock, "landmarkI", "四槽 I");
                    H.Eq(r.StateAfter.EnemyLock, "enemyL", "四槽 L");
                    H.Eq(r.StateAfter.InteractLock, "interactJ", "四槽 J");
                    H.Eq(r.StateAfter.StoryLock, "storyK", "四槽 K");
                    H.Check(RouteFollower.IsFollowingForTest, "L 导航运行");
                });

                ctx.Step("request-landmark", "从建筑 I 发起锁定点传送请求", () => NavMenu.OnLandmarkTeleportRequest(), r =>
                {
                    H.Speech(r, "是否传送至建筑I？十字键左右选确认或取消，按A键确定");
                    H.Eq(r.StateAfter.Mode, "TeleportConfirm", "进入确认");
                    H.Eq(r.StateAfter.TeleportPending, "landmarkI", "待确认对象 I");
                });

                ctx.Step("accept", "确认传送", () => NavMenu.OnTeleportChoiceSet(true), r =>
                {
                    H.Speech(r, "确认");
                });

                ctx.Step("confirm-success-real", "真实 TeleportHelper 确认到达：真实 NavMenu 清四槽", () =>
                {
                    H.ResetTeleportObservation();
                    NavMenu.OnTeleportConfirm();
                    H.WaitTeleportConfirmed();
                }, r =>
                {
                    H.Speech(r, "已到达建筑I");
                    H.Eq(NavTestState.LastTeleportOutcome, "ConfirmedArrived", "真实结果");
                    H.Eq(r.StateAfter.Mode, "Idle", "到达后空闲");
                    H.Eq(r.StateAfter.LandmarkLock, "null", "清建筑 I");
                    H.Eq(r.StateAfter.EnemyLock, "null", "清怪物 L");
                    H.Eq(r.StateAfter.InteractLock, "null", "清交互 J");
                    H.Eq(r.StateAfter.StoryLock, "null", "清剧情 K");
                    var stops = H.StopCalls(r);
                    H.Eq(stops.Length, 4, "真实到达应四次按槽尝试");
                    H.Eq(stops[0].Owner, "landmarkI", "顺序 1 建筑");
                    H.Eq(stops[1].Owner, "enemyL", "顺序 2 怪物");
                    H.Eq(stops[2].Owner, "interactJ", "顺序 3 交互");
                    H.Eq(stops[3].Owner, "storyK", "顺序 4 剧情");
                    H.Eq(stops[0].Matched, false, "建筑不命中");
                    H.Eq(stops[1].Matched, true, "只有怪物 L 实际停止");
                    H.Eq(stops[2].Matched, false, "交互不命中");
                    H.Eq(stops[3].Matched, false, "剧情不命中");
                    H.Check(!r.NewTeleportCalls.Any(c => c.Kind == "PreloadArm"), "扫描建筑不启动预载");
                    H.Check(!r.NewTeleportCalls.Any(c => c.Kind == "PreloadRelease"), "扫描建筑无预载待释放");
                });
            }
        };
    }

    static ScenarioSpec StationLockEdges()
    {
        var plan = new[]
        {
            "init", "open-menu", "enter-line", "confirm-flags", "cleanup-flags",
            "trylock-resolve-fail", "trylock-player-missing", "restore-player",
            "trylock-story-first", "trylock-story-second", "cleanup-second",
        };
        return new ScenarioSpec
        {
            Id = "S10-station-edges",
            Title = "S1 选站锁定边界：可选/隐藏/最后/坐标兜底/距离/备用坐标/到达半径，解析失败、玩家消失、后续再锁 B",
            Plan = plan,
            Body = ctx =>
            {
                H.Player(0, 0, 0);
                var sFlags = H.Station("旗标站", "sFlags", optional: true, hidden: true, final: true,
                    arriveRadius: 2.5f, pos: new FVector(1000, 0, 0));
                var sFail = H.Station("失败站", "sFail");
                var sPlayer = H.Station("玩家站", "sPlayer");
                var sFirst = H.Station("先锁站", "sFirst");
                var sSecond = H.Station("后锁站", "sSecond");
                H.Resolve(sFlags, 1000, 0, 0, coordsFallback: true, backup: new FVector(2000, 0, 0));
                H.Resolve(sPlayer, 3000, 0, 0);
                H.Resolve(sFirst, 4000, 0, 0);
                H.Resolve(sSecond, 5000, 0, 0);
                H.Chapter(1, "测试章", H.Line("主线", sFlags, sFail, sPlayer, sFirst, sSecond));

                H.Init(ctx);

                ctx.Step("open-menu", "打开菜单", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "剧情菜单，测试章，共1条线路，1、主线");
                });

                ctx.Step("enter-line", "进入主线", () => NavMenu.OnConfirm(), r =>
                {
                    H.Speech(r, "进入主线，共5站，1、旗标站，10米");
                });

                ctx.Step("confirm-flags", "确认带全部旗标的站点", () =>
                {
                    NavMenu.OnConfirm();
                    H.LabelLastStart("storyFlags");
                }, r =>
                {
                    H.Speech(r, "已锁定，旗标站，前方，10米，可打可不打，隐藏站，最后一站，坐标可能不准");
                    H.Eq(r.StateAfter.Mode, "Idle", "确认后退出菜单");
                    H.Eq(r.StateAfter.StoryLock, "storyFlags", "剧情锁");
                    var start = H.LastStart(r);
                    H.Eq(start.Owner, "storyFlags", "发起人");
                    H.Eq(start.Backup, "(2000,0,0)", "备用坐标传给 StartFollowTo");
                    H.Eq(start.ArriveRadius, 2.5f, "到达半径传给 StartFollowTo");
                    H.Eq(start.X, 1000f, "主坐标 X");
                });

                ctx.Step("cleanup-flags", "清理旗标站", () => NavMenu.OnTeleportArrived(), r =>
                {
                    H.Eq(r.StateAfter.StoryLock, "null", "旗标站清空");
                });

                ctx.StepResult<bool>("trylock-resolve-fail", "TryLockStation 解析失败", () =>
                    NavMenu.TryLockStation(sFail), r =>
                {
                    H.Eq(r.ReturnValue, "false", "解析失败返回");
                    H.Speech(r, "未找到失败站，走到附近再试");
                    H.Eq(r.StateAfter.StoryLock, "null", "解析失败不设锁");
                });

                ctx.StepResult<bool>("trylock-player-missing", "TryLockStation 玩家消失", () =>
                {
                    H.ClearPlayer();
                    return NavMenu.TryLockStation(sPlayer);
                }, r =>
                {
                    H.Eq(r.ReturnValue, "false", "玩家消失返回");
                    H.Speech(r, "未找到玩家站，走到附近再试");
                    H.Eq(r.StateAfter.StoryLock, "null", "玩家消失不设锁");
                });

                ctx.Step("restore-player", "恢复玩家", () => H.Player(0, 0, 0), r =>
                {
                    H.Check(NavTestState.Pawn != null, "玩家已恢复");
                });

                ctx.StepResult<bool>("trylock-story-first", "面板锁剧情 A", () =>
                {
                    bool ok = NavMenu.TryLockStation(sFirst);
                    H.LabelLastStart("storyFirst");
                    return ok;
                }, r =>
                {
                    H.Eq(r.ReturnValue, "true", "A 返回");
                    H.Speech(r, "已锁定，先锁站，前方，40米");
                    H.Eq(r.StateAfter.StoryLock, "storyFirst", "剧情 A");
                    H.Check(RouteFollower.IsFollowingForTest, "A 导航运行");
                });

                ctx.StepResult<bool>("trylock-story-second", "面板再锁剧情 B（A 未解锁）", () =>
                {
                    bool ok = NavMenu.TryLockStation(sSecond);
                    H.LabelLastStart("storySecond");
                    return ok;
                }, r =>
                {
                    H.Eq(r.ReturnValue, "true", "B 返回");
                    H.Speech(r, "已锁定，后锁站，前方，50米");
                    H.Eq(r.StateAfter.StoryLock, "storySecond", "剧情 B 上位");
                    H.Check(!r.NewRouteCalls.Any(c => c.Kind == "StopIfOwner" && c.Owner == "storyFirst" && c.Matched == true),
                        "A 不应被当成当前发起人停止");
                    H.Eq(NavTestState.Label(RouteFollower.OwnerForTest), "storySecond", "发起人切换为 B");
                    H.Check(RouteFollower.IsFollowingForTest, "B 导航运行");
                });

                ctx.Step("cleanup-second", "清理剧情 B", () => NavMenu.OnTeleportArrived(), r =>
                {
                    H.Eq(r.StateAfter.StoryLock, "null", "剧情 B 清空");
                });
            }
        };
    }

    static ScenarioSpec StaleIndices()
    {
        var plan = new[]
        {
            "init", "open-menu", "enter-line", "station-down", "confirm-station",
            "cleanup-story", "shrink-line", "reopen", "enter-shrunk", "cleanup-menu",
            "reopen2", "down-line2", "enter-line2", "cleanup-menu2", "remove-line2", "reopen3",
        };
        return new ScenarioSpec
        {
            Id = "S11-stale-indices",
            Title = "S1 旧索引越界：线路站点数变少后旧站点下标回退，线路数变少后旧线路下标回退",
            Plan = plan,
            Body = ctx =>
            {
                H.Player(0, 0, 0);
                var s1 = H.Station("站A", "s1");
                var s2 = H.Station("站B", "s2");
                var s3 = H.Station("站C", "s3");
                H.Resolve(s1, 1000, 0, 0);
                H.Resolve(s2, 2000, 0, 0);
                H.Resolve(s3, 3000, 0, 0);
                var line1 = H.Line("主线", s1, s2);
                var line2 = H.Line("支线", s3);
                H.Chapter(1, "测试章", line1, line2);

                H.Init(ctx);

                ctx.Step("open-menu", "打开菜单", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "剧情菜单，测试章，共2条线路，1、主线");
                });

                ctx.Step("enter-line", "进入主线", () => NavMenu.OnConfirm(), r =>
                {
                    H.Speech(r, "进入主线，共2站，1、站A，10米");
                });

                ctx.Step("station-down", "选择第 2 站", () => NavMenu.OnDown(), r =>
                {
                    H.Speech(r, "2、站B，20米");
                    H.Eq(r.StateAfter.Sel, 1, "站点下标 1");
                });

                ctx.Step("confirm-station", "确认站B并记住站点下标", () =>
                {
                    NavMenu.OnConfirm();
                    H.LabelLastStart("storyB");
                }, r =>
                {
                    H.Speech(r, "已锁定，站B，前方，20米");
                    H.Eq(StateProbe.StationAt(r.StateAfter, 1, 0), 1, "记住第一章主线的站点下标 1");
                });

                ctx.Step("cleanup-story", "清理站B", () => NavMenu.OnTeleportArrived(), r =>
                {
                    H.Eq(r.StateAfter.StoryLock, "null", "剧情 B 清空");
                });

                ctx.Step("shrink-line", "主线路减少到 1 站（旧站下标 1 越界）", () =>
                {
                    line1.Route.Remove(s2);
                }, r =>
                {
                    H.Eq(StateProbe.StationAt(r.StateAfter, 1, 0), 1, "缩短数据源不主动改历史；旧下标仍保留供恢复时校验");
                });

                ctx.Step("reopen", "重新打开菜单", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "剧情菜单，测试章，共2条线路，1、主线");
                });

                ctx.Step("enter-shrunk", "进入缩短后的主线，旧站点下标应回退 0", () => NavMenu.OnConfirm(), r =>
                {
                    H.Speech(r, "进入主线，共1站，1、站A，10米");
                    H.Eq(r.StateAfter.Sel, 0, "越界站点下标回退 0");
                    H.Eq(StateProbe.LineAt(r.StateAfter, 1), 0, "本章线路下标 0");
                    H.Eq(StateProbe.StationAt(r.StateAfter, 1, 0), 0, "越界旧站点下标回落后归一化为 0");
                });

                ctx.Step("cleanup-menu", "清理菜单态", () => NavMenu.OnTeleportArrived(), r =>
                {
                    H.Eq(r.StateAfter.Mode, "Idle", "菜单已退出");
                });

                ctx.Step("reopen2", "再次打开菜单", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "剧情菜单，测试章，共2条线路，1、主线");
                });

                ctx.Step("down-line2", "选择支线", () => NavMenu.OnDown(), r =>
                {
                    H.Speech(r, "2、支线");
                    H.Eq(r.StateAfter.Sel, 1, "线路下标 1");
                });

                ctx.Step("enter-line2", "进入支线并记住线路下标", () => NavMenu.OnConfirm(), r =>
                {
                    H.Speech(r, "进入支线，共1站，1、站C，30米");
                    H.Eq(StateProbe.LineAt(r.StateAfter, 1), 1, "记住本章线路下标 1");
                    H.Eq(StateProbe.StationAt(r.StateAfter, 1, 1), 0, "支线首次进入默认首站");
                    H.Eq(r.StateAfter.Sel, 0, "旧站点下标 1 越界回退 0");
                });

                ctx.Step("cleanup-menu2", "清理菜单态（保留上次线路下标）", () => NavMenu.OnTeleportArrived(), r =>
                {
                    H.Eq(StateProbe.LineAt(r.StateAfter, 1), 1, "退出菜单后本章线路记忆仍为 1");
                    H.Eq(StateProbe.StationAt(r.StateAfter, 1, 1), 0, "支线站点记忆保留");
                });

                ctx.Step("remove-line2", "删除支线（旧线路下标 1 越界）", () =>
                {
                    NavTestState.Chapter!.Lines.Remove(line2);
                }, r =>
                {
                    H.Eq(NavTestState.Chapter!.Lines.Count, 1, "只剩 1 条线路");
                });

                ctx.Step("reopen3", "重新打开，旧线路下标应回退 0", () => NavMenu.OnUpLongPress(), r =>
                {
                    H.Speech(r, "剧情菜单，测试章，共1条线路，1、主线");
                    H.Eq(r.StateAfter.LineSel, 0, "越界线路下标回退 0");
                    H.Eq(r.StateAfter.Sel, 0, "选择下标 0");
                    H.Eq(StateProbe.LineAt(r.StateAfter, 1), 0, "越界线路下标回落后归一化为 0");
                    H.Check(StateProbe.StationAt(r.StateAfter, 1, 0) == 0, "主线站点记忆不受线路缩短影响");
                });
            }
        };
    }
}
