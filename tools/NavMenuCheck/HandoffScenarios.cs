namespace WkAccess.NavMenuCheck;

public static partial class Scenarios
{
    static void ReleaseEnd()
    {
        NavTestState.FThreadingQueueMode = false;
        FThreading.FlushQueued();
    }

    static ScenarioSpec QueuedEnd(string id, bool auto, bool switchTarget) => new()
    {
        Id = id,
        Title = (auto ? "剧情自动停止" : "普通到达") + (switchTarget ? "排队后切建筑" : "排队到导航结束后执行"),
        Plan = new[] { "init", "old", "queue", "switch", "release", "manual" },
        Body = ctx =>
        {
            H.Player(0, 0, 0);
            H.Init(ctx);
            ctx.Step("old", "先锁 A", () =>
            {
                if (auto) NavMenu.TryLockInteractPoint("甲", 1000, 0, 0, null);
                else { H.ScanBuilding("甲", 1000, 0, 0); NavMenu.OnLeftLongPress(); }
                H.LabelLastStart("oldA");
            });
            ctx.Step("queue", "暂扣结束通知", () =>
            {
                NavTestState.FThreadingQueueMode = true;
                if (auto) RouteFollower.RaiseAutoStopped("剧情推进");
                else RouteFollower.RaiseArrived("甲");
                H.Check(FThreading.QueueCount > 0 && RouteFollower.OwnerForTest == null, "通知已排队，发起人已清");
            }, r => H.Eq(auto ? r.StateAfter.InteractLock : r.StateAfter.LandmarkLock, "oldA", "A 尚未解锁"));
            ctx.Step("switch", switchTarget ? "同名同坐标新建筑 B" : "不换目标", () =>
            {
                if (!switchTarget) return;
                H.ScanBuilding("甲", 1000, 0, 0);
                NavMenu.OnLeftLongPress();
                H.LabelLastStart("newB");
            });
            ctx.Step("release", "放行旧通知", ReleaseEnd, r =>
            {
                H.NoSpeech(r);
                H.Eq(r.StateAfter.InteractLock, "null", "自动停止应清旧交互锁");
                H.Eq(r.StateAfter.LandmarkLock, switchTarget ? "newB" : "null", "旧通知仅清原目标");
                H.Eq(r.StateAfter.LastLock, switchTarget ? "newB" : "null", "最近锁归属");
                H.Eq(RouteFollower.IsFollowingForTest, switchTarget, "导航状态");
            });
            ctx.Step("manual", "新锁仍能手动解除", () =>
            {
                if (switchTarget) NavMenu.OnLeftLongPress();
            }, r =>
            {
                H.Eq(r.StateAfter.LandmarkLock, "null", "未留建筑锁");
                H.Check(!RouteFollower.IsFollowingForTest, "未留导航");
                if (switchTarget) H.Check(H.StopCalls(r).Single().Matched == true, "手动解锁命中 B");
            });
        }
    };

    static ScenarioSpec DelayedRelock() => new()
    {
        Id = "S15-relock", Title = "旧通知排队，手动解锁后在同槽重新锁定同名同坐标目标",
        Plan = new[] { "init", "old", "end", "replace", "release", "no-owner", "stop-relock" },
        Body = ctx =>
        {
            H.Player(0, 0, 0);
            H.Init(ctx);
            ctx.Step("old", "锁 A", () =>
            {
                H.ScanBuilding("同名", 1000, 0, 0);
                NavMenu.OnLeftLongPress();
                H.LabelLastStart("oldA");
            });
            ctx.Step("end", "到达排队", () =>
            {
                NavTestState.FThreadingQueueMode = true;
                RouteFollower.RaiseArrived("同名");
                H.Check(FThreading.QueueCount > 0, "旧通知已排队");
            });
            ctx.Step("replace", "解除 A，再锁 B", () =>
            {
                NavMenu.OnLeftLongPress();
                NavMenu.OnLeftLongPress();
                H.LabelLastStart("newB");
            }, r => H.Eq(r.StateAfter.LandmarkLock, "newB", "同槽 B"));
            ctx.Step("release", "执行 A 通知", ReleaseEnd, r =>
            {
                H.Eq(r.StateAfter.LandmarkLock, "newB", "同槽 B 不得清除");
                H.Eq(NavTestState.Label(RouteFollower.OwnerForTest), "newB", "新导航仍在");
            });
            ctx.Step("no-owner", "无发起人的结束通知不伤后来目标", () =>
            {
                NavMenu.OnLeftLongPress();
                NavTestState.FThreadingQueueMode = true;
                RouteFollower.RaiseAutoStopped("无目标");
                NavMenu.OnLeftLongPress();
                H.LabelLastStart("newC");
                ReleaseEnd();
            }, r => H.Eq(r.StateAfter.LandmarkLock, "newC", "保留 C"));
            ctx.Step("stop-relock", "停止并重新锁定后才放行前次通知", () =>
            {
                NavTestState.FThreadingQueueMode = true;
                RouteFollower.RaiseArrived("同名");
                H.Check(FThreading.QueueCount > 0, "C 的通知仍排队");
                NavMenu.Stop();
                NavMenu.UnlockAll();
                NavMenu.OnLeftLongPress();
                H.LabelLastStart("newD");
                ReleaseEnd();
            }, r =>
            {
                H.Eq(r.StateAfter.LandmarkLock, "newD", "重开后保留 D");
                H.Eq(NavTestState.Label(RouteFollower.OwnerForTest), "newD", "D 导航仍在");
            });
        }
    };

    // 用替身控制预载完成时刻，正式传送的移动、到达判定和成功收尾按原链路执行。
    static ScenarioSpec TeleportHandoff(string id, bool replace) => new()
    {
        Id = id, Title = replace ? "四槽传送后同名站点换锁" : "发出传送后在空槽导航并打开新确认框",
        Plan = new[] { "init", "prepare", "send", "switch", "complete", "unlock" },
        Body = ctx =>
        {
            H.Player(0, 0, 0);
            var station = H.Station("同站", "station");
            H.Resolve(station, 9000, 0, 0);
            H.Chapter(1, "测试章", H.Line("主线", station));
            NavTestState.MapBoundsResult = true;
            NavTestState.MapBoundsMode = "same";
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            TeleportPreloader.Pending = gate.Task;
            H.Init(ctx);
            ctx.Step("prepare", "准备传送前的锁", () =>
            {
                H.ScanBuilding("建筑I", 1000, 0, 0);
                NavMenu.OnLeftLongPress();
                H.LabelLastStart("buildingI");
                if (!replace) return;
                RouteFollower.Stop();
                NavMenu.TryLockInteractPoint("交互J", 2000, 0, 0, null);
                H.LabelLastStart("interactJ");
                RouteFollower.Stop();
                H.Check(NavMenu.TryLockStation(station), "初始站点");
                H.LabelLastStart("oldK");
                RouteFollower.Stop();
                H.ScanEnemy("怪物L", 3000, 0, 0);
                NavMenu.ForceLockEnemy();
                H.LabelLastStart("enemyL");
            }, r =>
            {
                H.Eq(r.StateAfter.LandmarkLock, "buildingI", "原建筑锁");
                H.Eq(r.StateAfter.StoryLock, replace ? "oldK" : "null", "原剧情槽");
                H.Eq(r.StateAfter.EnemyLock, replace ? "enemyL" : "null", "原怪物槽");
                H.Eq(r.StateAfter.InteractLock, replace ? "interactJ" : "null", "原交互槽");
            });
            ctx.Step("send", "只发出一次传送", () =>
            {
                H.ResetTeleportObservation();
                // 延迟交接只发生在旧流程。由概览出发，保留同一组在途旧锁和新导航。
                H.Check(NavMenu.TryTeleportInteractPoint("建筑I", 1000, 0, 0, null, true), "概览传送已发出");
            }, r => H.Check(r.NewTeleportCalls.Count(c => c.Kind == "PreloadArm") == 1 &&
                            NavTestState.ConfirmedCleanupCount == 0, "预载等待中"));
            ctx.Step("switch", "仅开启新导航 N", () =>
            {
                if (replace) H.Check(NavMenu.TryLockStation(station), "同站重新锁定");
                else H.Check(NavMenu.TryLockInteractPoint("新交互", 3000, 0, 0, null), "新交互锁");
                H.LabelLastStart("newN");
                if (!replace)
                {
                    NavMenu.OnInteractTeleportRequest();
                    NavMenu.OnTeleportChoiceSet(false);
                }
            }, r =>
            {
                H.Eq(NavTestState.Label(RouteFollower.OwnerForTest), "newN", "N 已启动");
                H.Eq(replace ? r.StateAfter.StoryLock : r.StateAfter.InteractLock, "newN", "N 在槽中");
                if (!replace) H.Eq(r.StateAfter.TeleportPending, "newN", "已新开确认框");
            });
            ctx.Step("complete", "真实传送 I 确认到达", () =>
            {
                gate.SetResult(true);
                H.WaitTeleportConfirmed();
            }, r =>
            {
                H.Speech(r, "已到达建筑I");
                H.Eq(NavTestState.LastTeleportOutcome, "ConfirmedArrived", "真实落地");
                H.Eq(NavTestState.ConfirmedCleanupCount, 1, "只清一次");
                H.Eq(r.StateAfter.LandmarkLock, "null", "旧建筑已清");
                H.Eq(r.StateAfter.EnemyLock, "null", "旧怪物已清");
                H.Eq(r.StateAfter.StoryLock, replace ? "newN" : "null", "剧情锁归属");
                H.Eq(r.StateAfter.InteractLock, replace ? "null" : "newN", "交互锁归属");
                H.Eq(r.StateAfter.LastLock, "newN", "最近锁");
                H.Eq(NavTestState.Label(RouteFollower.OwnerForTest), "newN", "未误停 N");
                H.Check(RouteFollower.IsFollowingForTest, "N 仍在导航");
                var stops = H.StopCalls(r);
                H.Check(stops.Length == 4 && stops.All(c => c.Matched == false && c.Owner != "newN"), "只能尝试旧锁");
                H.Check(r.NewTeleportCalls.Count(c => c.Kind == "PreloadRelease") == 1, "释放预载一次");
                if (!replace)
                {
                    H.Eq(r.StateAfter.Mode, "TeleportConfirm", "保留新确认框");
                    H.Eq(r.StateAfter.TeleportPending, "newN", "保留新待确认目标");
                    H.Eq(r.StateAfter.TeleportChoice, false, "保留取消选项");
                }
            });
            ctx.Step("unlock", "取消新框并主动解锁", () =>
            {
                if (!replace) NavMenu.OnTeleportConfirm();
                H.Check(RouteFollower.IsFollowingForTest, "取消不停止 N");
                if (replace) NavMenu.OnUpLongPress(); else NavMenu.OnInteractLongPress();
            }, r => H.Check(!RouteFollower.IsFollowingForTest && H.StopCalls(r).Any(c => c.Matched == true && c.Owner == "newN"), "可主动停止 N"));
        }
    };

    static ScenarioSpec TeleportNewMenu() => new()
    {
        Id = "S18-new-menu", Title = "站点传送途中重新打开剧情站点表",
        Plan = new[] { "init", "send", "open", "complete" },
        Body = ctx =>
        {
            H.Player(0, 0, 0);
            var s = H.Station("站A", "sA");
            H.Resolve(s, 1000, 0, 0);
            H.Chapter(1, "测试章", H.Line("主线", s));
            NavTestState.MapBoundsResult = true;
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            TeleportPreloader.Pending = gate.Task;
            H.Init(ctx);
            ctx.Step("send", "面板直传", () => { H.Check(NavMenu.TryTeleportStation(s), "直传启动"); });
            ctx.Step("open", "重开站点表", () => { NavMenu.OnUpLongPress(); NavMenu.OnConfirm(); },
                r => H.Eq(r.StateAfter.InStations, true, "已打开站点表"));
            ctx.Step("complete", "放行传送", () => { gate.SetResult(true); H.WaitTeleportConfirmed(); }, r =>
            {
                H.Eq(r.StateAfter.Mode, "Selecting", "保留新菜单");
                H.Eq(r.StateAfter.InStations, true, "仍在站点表");
                H.Eq(r.StateAfter.MenuCount, 1, "站点完整");
            });
        }
    };

    static ScenarioSpec FailedStart() => new()
    {
        Id = "S19-start-failure", Title = "模拟起步失败后同槽和跨槽换锁",
        Plan = new[] { "init", "fail", "replace", "switch" },
        Body = ctx =>
        {
            H.Player(0, 0, 0);
            H.Init(ctx);
            void Fail(string name)
            {
                RouteFollower.FailNextStart = true;
                NavMenu.TryLockInteractPoint(name, 1000, 0, 0, null);
                H.LabelLastStart(name);
                H.Check(!RouteFollower.IsFollowingForTest && RouteFollower.OwnerForTest == null, "失败后无导航和发起人");
            }
            ctx.Step("fail", "模拟 A 起步失败", () => Fail("A"), r => H.Eq(r.StateAfter.InteractLock, "A", "A 仅有锁"));
            ctx.Step("replace", "同槽 B 替代 A，起步失败", () => Fail("B"), r => H.Eq(r.StateAfter.InteractLock, "B", "同槽替代"));
            ctx.Step("switch", "改锁建筑 C", () =>
            {
                H.ScanBuilding("C", 4000, 0, 0);
                NavMenu.OnLeftLongPress();
                H.LabelLastStart("buildingC");
            }, r =>
            {
                H.Eq(r.StateAfter.InteractLock, "B", "无发起人时保留独立槽");
                H.Eq(NavTestState.Label(RouteFollower.OwnerForTest), "buildingC", "C 正常启动");
            });
        }
    };
}
