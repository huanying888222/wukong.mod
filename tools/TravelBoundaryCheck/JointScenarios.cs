namespace WkAccess.TravelBoundaryCheck;

public static partial class TravelScenarios
{
    static void T17(ScenarioResult result)
    {
        const string open = "PageHintDetector LearnTalentAnnouncer GuidePopboxSpeaker PopupSpeaker ShopAnnouncer SoulCollectAnnouncer WeaponBuildAnnouncer EquipBuildAnnouncer FarmAnnouncer SoulSkillStrengthAnnouncer AlchemyAnnouncer ChapterAwardAnnouncer BossRushSettlementAnnouncer BenchMarkPage LearnLegacyTalentAnnouncer ConfirmSpeaker LoginNoticeAnnouncer";
        const string close = "ShopAnnouncer FarmAnnouncer AlchemyAnnouncer GuidePopboxSpeaker recheck PopupSpeaker ConfirmSpeaker BenchMarkPage";
        foreach (int id in new[] {24,65,67,74})
        foreach (bool active in new[] {true,true,false,true,false})
        {
            SceneProbe.Calls.Clear();
            SceneProbe.Page(id,active);
            var expected = (active ? open : close).Split(' ').Select(s => s + (active ? "+" : s == "recheck" ? ":" : "-") + id)
                .Concat(new[]{ $"GameState:{id}:{active}", $"BannerHold:{id}:{active}", "BagTabAnnouncer", "BagSubTabAnnouncer", "MouseHoldKeys", "RightSideKeys", "MenuGate" });
            Note(result,string.Join(" ", SceneProbe.Calls));
            Check(expected.SequenceEqual(SceneProbe.Calls), "页面通知顺序不符");
        }
    }
    static void T18(ScenarioResult result)
    {
        NavTestState.FThreadingQueueMode = true;
        SceneProbe.Calls.Clear();
        SceneProbe.StartFallbackTimer();
        SceneProbe.StartFallbackTimer();
        Check(SceneProbe.Calls.SequenceEqual(new[] {"reset-gates"}), "同一轮启动只重置一次订阅状态");
        SceneProbe.Fire();
        Check(FThreading.QueueCount == 1,"旧轮未投递");
        SceneProbe.Stop();
        SceneProbe.Calls.Clear();
        SceneProbe.StartFallbackTimer();
        Check(SceneProbe.Calls.SequenceEqual(new[] {"reset-gates"}), "重启没有重置订阅状态");
        SceneProbe.Calls.Clear();
        FThreading.FlushQueued();
        Note(result,"停止重启后放行旧检查 " + string.Join(" ",SceneProbe.Calls));
        Check(SceneProbe.Calls.Count == 0,"旧场景检查复活");
        SceneProbe.Fire();
        FThreading.FlushQueued();
        Note(result,"新检查 " + string.Join(" ",SceneProbe.Calls));
        Check(string.Join(" ",SceneProbe.Calls) == "KeyboardPoller MouseHoldKeys XInputPoller RightSideKeys tick","新场景检查未执行一次");
        SceneProbe.Stop();
    }
    static int Voice(string phrase) => NavTestState.Speeches.Count(s => s.Text == phrase && !s.Interrupt);
    static void Frames(ScenarioResult result, int count=1)
    {
        var pc = (APlayerController)NavTestState.Controller!;
        var frame = GameFrameTick.Active.Single(e=>e.IntervalMs==30);
        for(int i=0;i<count;++i)
        {
            System.Threading.Thread.Sleep(30);
            BeaconClock.Advance(30);
            bool armed = AutoPath.Armed;
            frame.Callback();
            Note(result,$"战斗={CombatGate.IsActive} 按键={CameraDevice.Key} 原生锁={NavTestState.NativeLockActor!=null} Armed={armed}->{AutoPath.Armed} 偏航写入={pc.YawInputs.Count} 暂停={Voice("转视角暂停")} 恢复={Voice("转视角恢复")}");
        }
    }
    static APlayerController Joint(ScenarioResult result,bool combat=true)
    {
        var pc = new APlayerController();
        NavTestState.Controller=pc;
        CameraTurnKeys.Start();
        SetupFollowing(result);
        Check(CameraDevice.Pings.Count>0 && AutoPath.Armed,"正式信标未发布锚点");
        Frames(result,2);
        Check(pc.YawInputs.Count>0 && pc.YawInputs[^1]>0,"真实镜头泵未驱动偏航");
        if(combat) {
            CombatGate.IsActive=true;
            Frames(result);
            Check(!AutoPath.Armed && Voice("转视角暂停")==1,"未进入战斗暂停");
        }
        pc.YawInputs.Clear();
        return pc;
    }
    static void T22(ScenarioResult result)
    {
        var pc=Joint(result);
        CombatGate.IsActive=false;
        NavTestState.NativeLockActor=new FakeActor{DisplayName="未解锁"};
        Frames(result);
        NavTestState.NativeLockActor=null;
        Frames(result,2);
        Check(Voice("转视角恢复")==0 && !AutoPath.Armed && pc.YawInputs.Count==0,"原生锁仍在却宣告恢复");
        RouteFollower.RequestRepath();
        RunRouteUntilDue();
        Check(AutoPath.Armed,"原生解锁并重算后未恢复");
    }
    static void Arrow(ScenarioResult result, bool duringCombat)
    {
        var pc=Joint(result);
        CombatGate.IsActive=duringCombat;
        CameraDevice.Key=37;
        Frames(result,2);
        CameraDevice.Key=0;
        CombatGate.IsActive=false;
        pc.YawInputs.Clear();
        Frames(result,3);
        Check(Voice("转视角恢复")==0 && !AutoPath.Armed && pc.YawInputs.Count==0,"手动接管后脱战仍抢回镜头");
        RouteFollower.RequestRepath();
        RunRouteUntilDue();
        Check(AutoPath.Armed,"主动重算未恢复");
    }
    static void T23(ScenarioResult result) => Arrow(result,false);
    static void T25(ScenarioResult result) => Arrow(result,true);
    static void T24(ScenarioResult result)
    {
        var pc=Joint(result);
        AutoPath.NoteMonsterForcedLock();
        Check(!NavMenu.ForceLockEnemy(),"无目标却装锁成功");
        AutoPath.ReleaseMonsterForcedLock();
        CombatGate.IsActive=false;
        Frames(result,3);
        Check(AutoPath.Armed && Voice("转视角恢复")==1 && pc.YawInputs.Count>0,"锁怪失败丢失战斗暂停原因");
    }
    static void T26(ScenarioResult result)
    {
        var pc=Joint(result,false);
        Check(NavMenu.TryLockInteractPoint("反方向新点",0,-2000,0,null),"未接收新目标");
        Frames(result,2);
        Check(!AutoPath.Armed && pc.YawInputs.Count==0 && !NavigationBeacon.HasFreshAnchor(3000),"换目标后还在跟旧信标");
        for(int i=0;i<6 && !AutoPath.Armed;i++) { BeaconClock.Advance(200);Tick(); }
        Frames(result,2);
        Check(AutoPath.Armed && pc.YawInputs.Count>0 && pc.YawInputs.All(y=>y<0),"新目标未驱动反向偏航");
    }
    static void T27(ScenarioResult result)
    {
        var pc=Joint(result);
        CombatGate.IsActive=false;
        NavTestState.SettingsOpen=true;
        Frames(result);
        NavTestState.SettingsOpen=false;
        CameraDevice.Foreground=false;
        CameraDevice.Key=37;
        Frames(result);
        CameraDevice.Key=0;
        CameraDevice.Foreground=true;
        BeaconClock.Advance(3100);
        Frames(result);
        Check(Voice("转视角恢复")==0 && pc.YawInputs.Count==0,"菜单、失焦或过期锚点误恢复");
        Tick();
        Frames(result,3);
        Check(Voice("转视角恢复")==1 && pc.YawInputs.Count>0,"回前台并刷新信标后未恢复");
    }
    static void T28(ScenarioResult result)
    {
        var pc=Joint(result,false);
        AutoPath.NoteMonsterForcedLock();
        EnvironmentScanner.LastSpokenEnemy = new ScanTarget {Name="原怪", Position=V(0,1700,0)};
        Check(NavMenu.ForceLockEnemy(),"原锁未安装");
        RunRouteUntilDue();
        BeaconClock.Advance(600); Tick();
        EnvironmentScanner.LastSpokenEnemy=null;
        AutoPath.NoteMonsterForcedLock();
        Check(!NavMenu.ForceLockEnemy(),"无目标却装锁成功");
        AutoPath.ReleaseMonsterForcedLock();
        AutoPath.OnRouteRecomputed("原段普通重算");
        Frames(result,2);
        Check(!AutoPath.Armed && pc.YawInputs.Count==0,"再次装锁失败清除了旧的待Tab状态");
        RouteFollower.RequestRepath();
        Check(AutoPath.Armed,"Tab 后未重新允许自动转向");
    }
    static void T29(ScenarioResult result)
    {
        var pc=Joint(result);
        for(int i=1;i<=2;i++)
        {
            if(i==2) { CombatGate.IsActive=true; Frames(result);pc.YawInputs.Clear(); }
            CombatGate.IsActive=false;
            Frames(result,3);
            Check(Voice("转视角恢复")==i && pc.YawInputs.Count>0 && AutoPath.Armed,"纯战斗暂停未在脱战后恢复");
        }
        Check(Voice("转视角暂停")==1,"同段导航暂停重复播报");
    }
    static void T30(ScenarioResult result)
    {
        var pc=Joint(result,false);
        var st=Station("反方向站点",0,-2100,0);
        Chapter(st);
        Check(NavMenu.TryLockStation(st),"站点未受理");
        Frames(result,2);
        Check(!AutoPath.Armed && !NavigationBeacon.HasFreshAnchor(3000) && pc.YawInputs.Count==0,"跨槽切换仍在跟随旧目标");
        for(int i=0;i<6 && !AutoPath.Armed;i++) { BeaconClock.Advance(200); Tick(); }
        Frames(result,2);
        Check(pc.YawInputs.Count>0 && pc.YawInputs.All(y=>y<0),"跨槽切换后未跟随新的方向");
    }
    static void T31(ScenarioResult result)
    {
        var pc=Joint(result,false);
        CameraDevice.Foreground=false;
        CameraDevice.Key=37;
        Frames(result);
        CameraDevice.Key=0;
        CameraDevice.Foreground=true;
        Frames(result,2);
        Check(AutoPath.Armed && pc.YawInputs.Count>0,"失焦的按键被误算成手动接管");
    }
    static void T32(ScenarioResult result)
    {
        var pc=Joint(result,false);
        AutoPath.NoteMonsterForcedLock();
        Check(!NavMenu.ForceLockEnemy(),"无目标却装锁成功");
        AutoPath.ReleaseMonsterForcedLock();
        CombatGate.IsActive=true;
        Frames(result);
        Check(Voice("转视角暂停")==1,"失败装锁吞掉了首次战斗提示");
    }
    static void T33(ScenarioResult result)
    {
        var pc=Joint(result,false);
        CameraTurnKeys.SetRecenterEnabled(false);
        CameraTurnKeys.RequestRecenter();
        Frames(result,2);
        Check(AutoPath.Armed && pc.YawInputs.Count>0,"关闭的回中功能干扰了导航");
        CameraTurnKeys.SetRecenterEnabled(true);
        CameraTurnKeys.RequestRecenter();
        Check(!AutoPath.Armed,"有效回中没有交还镜头");
    }
    static void CheckOrder(ScenarioResult result)
    {
        string trace = string.Join("/",NavTestState.Completion);
        Note(result,trace);
        Check(trace=="确认/到达/补报/清理","确认、到达、补报或清理次序错误");
    }
    static void T34(ScenarioResult result)
    {
        var a=Station("同名",0,1400,0);
        var b=Station("同名",0,3400,0);
        Chapter(a,b);
        Player(0,0,0);
        StartStation(result,a,"A");
        NavTestState.PreloadEnabled = true;
        NavTestState.TeleportMoveEnabled = true;
        var delayed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        TeleportPreloader.Pending = delayed.Task;
        Check(NavMenu.TryTeleportStation(a),"A 未受理");
        TeleportPreloader.Pending = null;
        StartStation(result,b,"B");
        Check(NavMenu.TryTeleportStation(b),"B 未受理");
        WaitOutcome("ConfirmedArrived",15000);
        CheckOrder(result);
        Check(!RouteFollower.IsFollowing,"B 到达未收尾");
        var pos=NavTestState.Pawn!.GetActorLocation();
        StartStation(result,a,"到达后再次锁同名 A");
        object? owner=RouteFollower.CurrentOwner;
        delayed.SetResult(true);
        WaitOutcome("Superseded",5000);
        CheckOrder(result);
        Check(owner!=null && ReferenceEquals(RouteFollower.CurrentOwner,owner) && RouteFollower.IsFollowing,"晚到的同名旧结果清除新锁");
        Check(NavTestState.Pawn!.GetActorLocation().Equals(pos),"旧预载晚到后又搬动角色");
    }
    static void T35(ScenarioResult result)
    {
        var pc=Joint(result,false);
        AutoPath.NoteRouteTruncated();
        AutoPath.OnRouteRecomputed("截断");
        AutoPath.NoteTruncationContinued(false,10);
        Frames(result);
        Check(!AutoPath.Armed && pc.YawInputs.Count==0 && Voice("转视角恢复")==0,"截断无进展仍接管");
        AutoPath.NoteRouteTruncated();
        AutoPath.NoteTruncationContinued(true,2);
        Frames(result,2);
        Check(AutoPath.Armed && pc.YawInputs.Count>0,"有进展却未接管");
        AutoPath.NoteMonsterForcedLock();
        EnvironmentScanner.LastSpokenEnemy=new ScanTarget{Name="新怪",Position=V(0,1600,0)};
        Check(NavMenu.ForceLockEnemy(),"锁怪未成功");
        RunRouteUntilDue();
        BeaconClock.Advance(800); Tick();
        Check(NavigationBeacon.HasFreshAnchor(3000),"锁怪对照缺少信标");
        AutoPath.NoteRouteTruncated();
        AutoPath.NoteTruncationContinued(true,2);
        Frames(result,2);
        Check(!AutoPath.Armed,"续航成功绕过了锁怪待命");
        RouteFollower.RequestRepath();
        Check(AutoPath.Armed,"Tab 未解除待命");
    }
}
