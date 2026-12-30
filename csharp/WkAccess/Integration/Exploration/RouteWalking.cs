using System;
using b1;
using b1.Plugins.GSInput;
using B1UI;
using UnrealEngine.Engine;
using UnrealEngine.NavigationSystem;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using WkAccess.Core.Speech;
using WkAccess.Navigation;

namespace WkAccess.Exploration;

internal sealed partial class ExplorationSession
{
    private readonly WalkSimulation _walking = new();
    private object? _walkRoute;
    private NearbyId _walkGoal;
    private long _walkScene, _walkStart, _walkLast;
    private RouteResult? _walkPath;
    private BUS_GSEventCollection? _walkEvents;
    private bool _ownPulse;
    private double _filterTime;
    private double? _pulseYaw;
    private double _quietTime;

    private bool _passagePaused;
    private readonly WalkRepair _repair = new();
    private NativeWalkQuery? _preparing;
    private int _coastingFrames, _inputFrames;
    private long? _meshSince;

    // A streaming tile can briefly lock the entire world navmesh. Preserve
    // the command, never its clearance. WalkFrame still checks control and
    // ownership on every held frame. Only Guide may resume output.
    private bool WaitForNavigation(long now, object route)
    {
        if (_world.Pawn is not ACharacter { IsDestroyed:false } pawn ||
            pawn.World is not { IsDestroyed:false } world)
        {
            Withdraw();
            return true;
        }
        if (UNavigationSystemV1.IsNavigationBeingBuiltOrLocked(world))
        {
            if (!_meshSince.HasValue)
            {
                _meshSince = now;
                _preparing = null;
                CancelProgress();
                // Keep an unfinished search through a short update. Its next
                // Step rechecks world, actor, origin, goal and native path.
                _query.Follower?.Suspend();
                _guide.Suspend();
                _camera.Tick(route,default,null,0,false);
                _query.TraceChange(now,"导航网格更新，暂停本帧引导");
            }
            if (_walkRoute != null || _reader.Choices?.Enabled("route.camera") == true)
                _camera.WatchManualInput(route,_world.Controller);
            if (NativeWalkQuery.ProbeAhead(pawn,true) is { Kind:AheadKind.Drop or AheadKind.MissingSupport } risk)
            {
                _autoJourney = false;
                Withdraw();
                _sound.Stop();
                if (!_warnedUnsafe && _reader.Labels is { } labels)
                    _warnedUnsafe = Post(SpeechPriority.Urgent,"route.edge",new object[] {risk.Describe(labels)});
            }
            else if (_walkRoute != null && (!_camera.OwnsView(route) || _meshSince is not long since ||
                now < since || now - since > 100 || !NativeWalkQuery.TryPlayerGround(out _)))
                StopWalk(true);
            return true;
        }
        if (_meshSince is not long held) return false;
        _meshSince = null;
        if (now <= held || now - held > 100 || Targets.Navigation is not { MissingItem:false } target ||
            _query.Follower != null && !_query.Current(target))
        {
            if (_walkRoute != null) StopWalk(true);
            Withdraw();
            return true;
        }
        if (_walkRoute != null && _walking.Active)
        {
            if (!NativeWalkQuery.TryPlayerGround(out var feet)) { StopWalk(true); Withdraw(); return true; }
            if (!_walking.CanRejoin(now,feet))
            {
                if (!RepairWalk(now,feet)) { StopWalk(true); Withdraw(); }
                return true;
            }
        }
        return false;
    }

    private bool RepairWalk(long now, WorldPoint feet)
    {
        if (_walkRoute == null || _route != _walkRoute || WalkRestriction(out _) != null ||
            Targets.Navigation is not { MissingItem:false } live || live.Id != _walkGoal ||
            _walkScene != Targets.Scene || (_walkPath != null && !_query.Current(live)) ||
            !_camera.OwnsView(_walkRoute)) return false;
        if (!_repair.Begin(now,feet,_filterTime,_quietTime))
        {
            WalkLog("无法继续自动复核，已达到重试上限或站位无效");
            return false;
        }
        _walking.Stop();
        _preparing = null;
        _coastingFrames = _inputFrames = 0;
        _walkPath=null;
        _walkStart=0;
        _query.Invalidate();
        CancelProgress();
        _guide.Suspend();
        _camera.Tick(_walkRoute,feet,null,0,false);
        WalkLog($"已收回移动输入，等待站稳后重新查路，目标={live.Name}，本次第{_repair.Attempts}次复核，剩余滤波{_repair.FilterWait}毫秒");
        return true;
    }

    private static bool InputReleased(ACharacter pawn) =>
        pawn.GetPendingMovementInputVector().IsNearlyZero() && pawn.GetLastMovementInputVector().IsNearlyZero();

    private static bool AtRest(ACharacter pawn) => pawn.GetVelocity().Size() <= 1 && InputReleased(pawn);

    // Only observe a move already in progress. The game owns every jump, glide and
    // scripted traversal. Never keep a pre-jump sample or restart movement on landing.
    private bool WaitForPassage()
    {
        string? reason = null;
        if (_world.Pawn is not ACharacter { IsDestroyed:false } pawn ||
            pawn.CharacterMovement is not { IsDestroyed:false } movement) reason = "route.noGround";
        else
        {
            var unit = BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_UnitStateData>(pawn);
            if (unit?.HasState(EBGUUnitState.GlideMoving)==true) reason = "route.gliding";
            else if (unit?.HasState(EBGUUnitState.JumpMoving)==true) reason = "route.jumping";
            else if (BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_ManualSplineMoveData>(pawn)?.bManualSplineMoving==true)
                reason = "route.traversing";
            else if (!movement.IsMovingOnGround()) reason = "route.noGround";
        }
        if (reason == null)
        {
            if (!_passagePaused) return false;
            if (!ControlRestored()) return true;
            _passagePaused = false;
            Announce("route.regrounded");
            return false;
        }
        if (!_passagePaused)
        {
            _passagePaused = true;
            Withdraw();
            _guide.Hold();
            _sound.Stop();
            Say(reason);
        }
        return true;
    }

    // BUS_MovementSystem.MoveForward can pick a different mover on this very pulse.
    // Check its current state inputs as well as the mode left over from the last frame.
    private static bool NormalMovement(ACharacter pawn, BUC_MovementData move)
    {
        if (move.GetMoveType() is not (EBGUMoveMode.None or EBGUMoveMode.Normal) ||
            move.IsMoveModeActive(EBGUMoveMode.SplineFlyControl) ||
            move.IsMoveModeActive(EBGUMoveMode.NpcGuideSplineMove) ||
            move.IsMoveModeActive(EBGUMoveMode.AISpiderMove) ||
            !BGUFunctionLibraryCS.BGUCanMoveRun(pawn) || !WorldTargetReaderData.OutsideParkour(pawn) ||
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_ABPJumpV2Data>(pawn)?.bIsInLandCantMoveTime==true ||
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_ManualSplineMoveData>(pawn) is not { bManualSplineMoving:false } ||
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SimpleStateData>(pawn) is not { } simple ||
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_UnitStateData>(pawn) is not { } state) return false;
        return !simple.HasSimpleState(EBGUSimpleState.FlyControlMode) &&
            !simple.HasSimpleState(EBGUSimpleState.UseCarMontageMoveMode) &&
            !simple.HasSimpleState(EBGUSimpleState.PhysicsSimulationMoveMode) &&
            !state.HasState(EBGUUnitState.JumpMoving) && !state.HasState(EBGUUnitState.GlideMoving) &&
            !state.HasState(EBGUUnitState.SideWalking);
    }

    private static void WalkLog(string reason) => global::WkAccess.A11y.A11yLog.Info("[自动寻路] " + reason);
    private bool RefuseWalk(string reason)
    {
        WalkLog("未启动，" + reason);
        return Say("walk.refuse");
    }

    private string? WalkRestriction(out ACharacter player)
    {
        player=null!;
        if (_disposed || !_live || _passagePaused || _loading || _teleport!=null || !FThreading.IsInGameThread() ||
            !_allowed() || !UGSE_InputFuncLib.IsAppActive() || !_reader.Ready || B1Global.GIsBossRushMode)
            return "世界或操作环境未就绪";
        if (_world.Pawn is not ACharacter pawn || pawn.IsDestroyed || pawn.IsActorBeingDestroyed() ||
            _world.Controller is not { IsDestroyed:false } controller ||
            !ReferenceEquals(controller.GetControlledPawn(),pawn)) return "本地角色已变更";
        if (CameraControl.Restriction(controller,pawn,false,false) is string reason) return reason;
        if (!RegionReader.GameplayInputAvailable()) return "战斗界面不可用或游戏暂停";
        if (!NativeActionPermission.CanMove(pawn) || !BGUFuncLibInput.BGUCanReceiveYAxisInput(pawn,1f))
            return "原生移动权限未通过";
        if (_world.ReadSelection()?.IsInInteraction()!=false) return "交互中或状态未知";
        if (BGU_DataUtil.GetReadOnlyData<BUC_MovementData>(pawn) is not { } move ||
            !NormalMovement(pawn,move)) return "非普通地面移动";
        if (!move.GetCurrentWorldInputVec(pawn).IsNearlyZero()) return "玩家正在移动";
        if (NativeWalkQuery.TerrainMaterial(pawn) is TerrainSite.SlidingSand or TerrainSite.SlidingSnow or
                TerrainSite.SlidingIce or TerrainSite.Ice or TerrainSite.Marsh or TerrainSite.Lava or TerrainSite.Water)
            return "特殊地形";
        if (BGUFuncLibMap.IsPartyLevel(pawn) || BGUFuncLibMap.IsEndingLevel(pawn)) return "特殊关卡";
        controller.GetInputAnalogStickState(EControllerAnalogStick.CAS_LeftStick,out float x,out float y);
        var mgr=BGW_EnhancedInputMgrV2.Get(GSG.Context);
        if (!(Math.Abs(x)<.15f && Math.Abs(y)<.15f) || mgr==null ||
            !mgr.TryGetInputActionValue(GSBattleActionEn.MoveForward,out var forward) || forward?.GetAxis1D()!=0 ||
            !mgr.TryGetInputActionValue(GSBattleActionEn.MoveSideways,out var right) || right?.GetAxis1D()!=0)
            return "移动键或摇杆没有回中，或输入状态未确认";
        player=pawn;
        return null;
    }

    private bool RequestWalk(NearbyTarget? selected)
    {
        StopWalk();
        if (WalkRestriction(out var pawn) is string reason) return RefuseWalk(reason);
        if (!AtRest(pawn)) return RefuseWalk("角色尚未停稳");
        if (!NativeWalkQuery.TryPlayerGround(out var start)) return RefuseWalk("脚下支撑未确认");
        if (!NativeWalkQuery.InputFilterTime(pawn,out _filterTime)) return RefuseWalk("移动输入滤波时间未知");
        var target=Targets.Navigation;
        if (target==null && _segments!=null) return Say("journey.status",_segments.Station.Name,
            _waitingFor==null ? _reader.Labels!["journey.wait"] : LegName(_waitingFor));
        target??=selected;
        if (target==null || !_world.TryGetActor(target.Id,out _) ||
            target.Kind is NearbyKind.Enemy or NearbyKind.Animal or NearbyKind.Hazard ||
            target.InteractionMetres is not >0 || _world.CanUse(target.Id)) return RefuseWalk("无需前进或缺少有效交互目标");
        if (target.MissingItem) return Say(target.UnavailableKey);
        if (_route==null)
        {
            CancelDirections();
            if (!StartWalking(target)) return RefuseWalk("目标已变更");
        }
        Withdraw();
        var route=_route!;
        _camera.Reset();
        _camera.Begin(route);
        if (!_camera.ReadyForWalk(route) || BUS_EventCollectionCS.Get(pawn) is not { IsDestroyed:false } events)
            return RefuseWalk("镜头或角色输入事件未就绪");
        _repair.Arm(start, target.Position);
        _walkScene=Targets.Scene;
        _walkGoal=target.Id;
        _walkRoute=route;
        _walkEvents=events;
        bool armed=false;
        try
        {
            events.Evt_InputMoveForward+=ManualForward;
            events.Evt_InputMoveRight+=ManualRight;
            WalkLog("开始核实自动移动路线，目标=" + target.Name);
            return armed=Say("walk.start",target.Name);
        }
        finally
        {
            // A failed subscription or a closed speech queue cannot leave a walk armed.
            if (!armed) StopWalk();
        }
    }

    private void ManualForward(float value)
    {
        if (!_ownPulse && value!=0 && _walkRoute!=null) { _camera.TakeOver(); StopWalk(true); }
    }

    private void ManualRight(float value)
    {
        if (value!=0 && _walkRoute!=null) { _camera.TakeOver(); StopWalk(true); }
    }

    private void StopWalk(bool announce=false)
    {
        if (_walkRoute==null) return;
        _walking.Stop();
        _walkRoute=null;
        _walkGoal=default;
        _pulseYaw=null;
        _quietTime=0;
        _preparing=null;
        _repair.Reset();
        _walkPath=null;
        _walkLast=_walkStart=0;
        var events=_walkEvents;
        _walkEvents=null;
        if (events!=null && !events.IsDestroyed)
        {
            try { events.Evt_InputMoveForward-=ManualForward; }
            catch (Exception error) { _errors.Fault("walk.forward",error); }
            try { events.Evt_InputMoveRight-=ManualRight; }
            catch (Exception error) { _errors.Fault("walk.right",error); }
        }
        if (announce) { _autoJourney = false; Say("walk.stop"); }
    }

    private bool WalkFrame(long now, double delta)
    {
        if (_walkStart==0) _walkStart=now;
        if (!ReferenceEquals(_walkRoute,_route) || _walkScene!=Targets.Scene ||
            Targets.Navigation?.Id != _walkGoal) return false;
        if (!(_walkLast==0 || now>_walkLast && now-_walkLast<=100) || !(delta>0 && delta<=.1))
        {
            _query.TraceChange(now,"两次移动核实间隔过长或时钟异常，已停步");
            return false;
        }
        if (!_walking.Active && !WalkSimulation.PendingWithinLimit(now - _walkStart,
                Targets.Navigation is { } goal && _query.Checking(goal)))
        {
            _query.TraceChange(now,"等待路线超时，已解除自动行走");
            return false;
        }
        if (WalkRestriction(out var pawn) is string reason)
        {
            WalkLog("停步，" + reason);
            return false;
        }
        if (_walkEvents is not { IsDestroyed:false } || !ReferenceEquals(_walkEvents,BUS_EventCollectionCS.Get(pawn)) ||
            !_camera.ReadyForWalk(_walkRoute!))
        {
            _query.TraceChange(now,"角色移动、输入或镜头控制不可用，已停步");
            return false;
        }
        _walkLast=now;
        _quietTime+=delta;
        if (_repair.Waiting)
        {
            _camera.WatchManualInput(_walkRoute!, _world.Controller);
            double speed = pawn.GetVelocity().Size();
            bool released = InputReleased(pawn);
            if (speed > 1) ++_coastingFrames;
            if (!released) ++_inputFrames;
            if (!_camera.OwnsView(_walkRoute!) || Targets.Navigation is not { MissingItem:false } currentGoal ||
                !_world.TryGetActor(_walkGoal,out var actor) || actor == null || !NativeWalkQuery.TryPlayerGround(out var ground) ||
                !_repair.Observe(now,ground,speed <= 1 && released,_quietTime >= _filterTime))
            {
                WalkLog("恢复取消，控制权、目标或稳定站位未确认");
                return false;
            }
            if (_repair.Waiting)
            {
                // The pending query cannot publish progress, cues or movement.
                if (currentGoal.InteractionMetres is double radius && radius > 0 && _repair.Prepare(now, speed))
                    _preparing = new NativeWalkQuery(actor, currentGoal.Position, radius, _errors, _map, true);
                if (_preparing != null && (!_repair.Fresh(now) || speed > 15 || _preparing.Step(12, true, preparing:true)))
                    _preparing = null;
            }
            else
            {
                _walkStart=now;
                if (!_repair.Fresh(now)) _preparing = null;
                WalkLog($"已站稳，从当前脚下重新查路，等稳{_repair.Elapsed}毫秒，减速{_coastingFrames}帧，输入未清零{_inputFrames}帧");
            }
        }
        return true;
    }

    private void WalkStep(object route, NearbyTarget target, WorldPoint feet, long now, double delta, bool usable)
    {
        if (usable) { StopWalk(); return; }
        if (!ReferenceEquals(_walkRoute,route) || !_camera.OwnsView(route) || !_query.Current(target) ||
            _query.CurrentPath is not { } path || path.Distance.Revision is not long revision ||
            _world.Pawn is not ACharacter pawn || _world.Controller is not { } pc ||
            _walkEvents is not { } events || pc.PlayerCameraManager is not { IsDestroyed:false } camera)
        { StopWalk(true); return; }
        if (_walkPath==null)
        {
            if (!_walking.Start(path,route)) { WalkLog("当前路线包含不可自动执行的路段"); StopWalk(true); return; }
            _walkPath=path;
        }
        if (!ReferenceEquals(path,_walkPath)) { StopWalk(true); return; }
        double yaw=BGUFunctionLibraryCS.GetMoveYawDirection(pc,camera).Yaw;
        _probeReason="";
        _probeBlock=WalkBlock.None;
        var decision=_walking.Sample(route,revision,now,feet,yaw,WalkHazard.None,false,CheckRouteStep,
            _query.Follower);
        if (decision==WalkDecision.Stopped && _probeReason.Length!=0)
        {
            _query.TraceChange(now,"跨过的路段未通过复核，"+_probeReason,_query.Follower,feet);
            if (WalkRepair.CanRetry(true,_probeBlock) && RepairWalk(now,feet)) return;
        }
        if (decision is WalkDecision.TurnLeft or WalkDecision.TurnRight) return;
        if (decision==WalkDecision.Replan)
        {
            _query.TraceChange(now,"移动进度或引导点需要重新核实",_query.Follower,feet);
            if (RepairWalk(now,feet)) return;
        }
        if (decision==WalkDecision.Forward && _pulseYaw is double prior &&
            !WalkClearance.TurnReady(prior,yaw,_quietTime,_filterTime)) return;
        if (decision==WalkDecision.Forward && !NativeWalkQuery.ClearToBrake(pawn,yaw,delta,
            out var settling,out var reason,out var brakeBlock))
        {
            // No more propulsion until the live speed permits a fully checked stop.
            bool retry = WalkRepair.CanRetry(true,brakeBlock);
            _query.TraceChange(now,reason + (settling ? "，收回前进输入" :
                retry ? "，暂停前进并复核" : "，刹停条件未确认"),_query.Follower,feet,settling);
            if (settling) return;
            if (!retry || !RepairWalk(now,feet)) StopWalk(true);
            return;
        }
        if (decision!=WalkDecision.Forward ||
            !_world.TryGetActor(target.Id,out var live) || live==null ||
            target.Kind is NearbyKind.Enemy or NearbyKind.Animal or NearbyKind.Hazard ||
            target.MissingItem || _world.IsCurrentInteraction(live,target) || _walkRoute!=route ||
            !ReferenceEquals(Targets.Navigation,target) || !_query.Current(target) ||
            WalkRestriction(out var current) != null || !ReferenceEquals(current,pawn))
        {
            WalkLog($"停步，移动决策={decision}，目标={target.Name}，路径版本={revision}");
            StopWalk(true);
            return;
        }
        // A pulse is consumed by BGU_NormalMoveMode.OnUpdate. Finish clears only our X
        // input in this game-thread call. Never emulate a held OS key or suppress player input.
        _pulseYaw=yaw;
        _quietTime=0;
        _ownPulse=true;
        try { BGUFunctionLibraryCS.BGUInputMoveForward(pawn,1f); }
        finally
        {
            _ownPulse=false;
            if (!pawn.IsDestroyed && ReferenceEquals(pc.GetControlledPawn(),pawn) &&
                ReferenceEquals(events,BUS_EventCollectionCS.Get(pawn))) events.Evt_InputMoveForwardFinish.Invoke();
        }
    }
}

internal sealed partial class NativeWalkQuery
{
    private static readonly System.Reflection.MethodInfo? PlayerDesc=typeof(BGW_GameDB)
        .GetMethod("GetPlayerCommDesc",new[] {typeof(int),typeof(AActor)});
    internal static bool InputFilterTime(ACharacter pawn,out double seconds)
    {
        seconds=0;
        if (pawn is not BGUCharacterCS unit || PlayerDesc?.Invoke(null,new object[]{unit.GetResID(),pawn}) is not { } row ||
            WorldTargetReaderData.Value(row,"MoveInputFilterTime") is not float duration || !(duration>=0 && duration<=1)) return false;
        seconds=duration;
        return true;
    }

    internal static bool ClearToBrake(ACharacter pawn,double yaw,double delta,out bool settling,out string reason,
        out WalkBlock obstruction)
    {
        settling=false;
        obstruction=WalkBlock.None;
        reason="刹停起点或角色移动状态未确认";
        if (TeleportBody() is not { } b || !ReferenceEquals(b.Player,pawn) ||
            pawn.CharacterMovement is not { IsDestroyed:false } movement) return false;
        var velocity=pawn.GetVelocity();
        if (velocity.ContainsNaN()) return false;
        double radians=yaw*Math.PI/180, x=Math.Cos(radians), y=Math.Sin(radians);
        double speed=Math.Sqrt(velocity.X*velocity.X+velocity.Y*velocity.Y);
        if (speed>15 && (velocity.X*x+velocity.Y*y)/speed<.99)
        { reason="等待原方向惯性消退"; settling=true; return false; }
        reason="刹停距离或移动参数未确认";
        if (WalkClearance.Pulse(speed,movement.MaxWalkSpeed,movement.GetMaxAcceleration(),
            Math.Min(movement.BrakingDecelerationWalking,movement.GetMaxBrakingDeceleration()),
            b.Radius,delta) is not double distance) return false;
        int samples=(int)Math.Ceiling(distance/Math.Min(b.Radius,b.Step));
        if (samples is <1 or >24) return false;
        string detail="";
        var blocked=WalkBlock.None;
        bool Clear(double dx,double dy)
        {
            var start=b.Start.Floor;
            var previous=b.Start;
            var stride=new FVector(dx*distance/samples,dy*distance/samples,0);
            for (int i=1;i<=samples;i++)
            {
                if (!b.TrySafeStep(previous,previous.Floor+stride,out var next,true))
                {
                    detail=b.StepFailure;
                    blocked=b.StepBlock;
                }
                else if (UnsafeFloor(next.Site)) detail="特殊地面";
                else if (Math.Abs(next.Floor.Z-previous.Floor.Z)>Math.Min(30,b.Step)) detail="跨步高差过大";
                else if (!b.Project(next.Floor,out _)) detail="地面投影未确认";
                if (detail.Length!=0) { detail=$"第{i}/{samples}个采样，{detail}"; return false; }
                previous=next;
            }
            if (!b.NavClear(start,previous.Floor)) detail="导航网格通行射线受阻";
            else if (!SupportedFootprint(b,previous)) detail="刹停落脚区域未确认";
            return detail.Length==0;
        }
        // The pawn already occupies the measured start capsule. Each real
        // sweep (including the last) checks its full height and ground support.
        // Only a teleport needs the extra vertical sweep for placing a new body.
        if (!b.Project(b.Start.Floor,out _)) detail="起点投影未确认";
        else if (!SupportedFootprint(b,b.Start)) detail="当前落脚区域未确认";
        else if (Clear(x,y) && (speed<=15 || Math.Abs(velocity.X*y-velocity.Y*x)/speed<.01 ||
            Clear(velocity.X/speed,velocity.Y/speed))) return true;
        settling=speed>1;
        obstruction=blocked;
        reason=$"刹停检查，速度{speed/100:0.00}米每秒，预留{distance/100:0.00}米，{detail}";
        return false;
    }
}
