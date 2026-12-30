using System;
using b1;
using b1.Plugins.GSInput;
using B1UI;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using WkAccess.Core.Runtime;

namespace WkAccess.Exploration;

// Only an explicitly requested, already mounted, level leg. Never use the cloud auto-move
// trigger, switch modes, hold lift, turn the view, force velocity or mount/dismount the player.
internal sealed class CloudLeg
{
    internal readonly object Route;
    internal readonly long Scene;
    internal readonly NearbyTarget Target;
    internal readonly AActor Actor;
    internal readonly ACharacter Pawn;
    internal readonly APlayerController Controller;
    internal readonly BUC_CloudMoveData Cloud;
    private readonly BUS_GSEventCollection _events;
    private readonly Func<WorldPoint, WorldPoint, bool> _clear;
    private readonly FlightAdvance _pilot;
    private readonly double _filter;

    private bool _own, _cancelled;
    private float? _lastInput;

    internal CloudLeg(object route, long scene, NearbyTarget target, AActor actor, ACharacter pawn, APlayerController pc,
        BUS_GSEventCollection events, BUC_CloudMoveData cloud, FlightPath path,
        Func<WorldPoint, WorldPoint, bool> clear, double filter)
    {
        Route = route;
        Scene = scene;
        Target = target;
        Actor = actor;
        Pawn = pawn;
        Controller = pc;
        _events = events;
        Cloud = cloud;
        _pilot = new FlightAdvance(path);
        _clear = clear;
        _filter = filter;
    }

    internal void Listen()
    {
        _events.Evt_InputMoveForward += Manual;
        _events.Evt_InputMoveRight += Manual;
        _events.Evt_InputCloudMoveLift += Vertical;
        _events.Evt_InputSwitchCloudMoveFreeLook += Vertical;
    }

    private void Manual(float value) { if (!_own && value != 0) _cancelled = true; }
    private void Vertical(bool active) { if (active) _cancelled = true; }

    internal void Release(RuntimeDiagnostics errors)
    {
        _cancelled = true;
        if (_events.IsDestroyed) return;
        try { _events.Evt_InputMoveForward -= Manual; }
        catch (Exception e) { errors.Fault("flight.forward", e); }
        try { _events.Evt_InputMoveRight -= Manual; }
        catch (Exception e) { errors.Fault("flight.right", e); }
        try { _events.Evt_InputCloudMoveLift -= Vertical; }
        catch (Exception e) { errors.Fault("flight.lift", e); }
        try { _events.Evt_InputSwitchCloudMoveFreeLook -= Vertical; }
        catch (Exception e) { errors.Fault("flight.view", e); }
    }

    private bool Control(out float yaw)
    {
        yaw = 0;
        if (_cancelled || !Valid() || !UGSE_InputFuncLib.IsAppActive() || !NativeActionPermission.CanMove(Pawn) ||
            !BGUFunctionLibraryCS.BGUCanMoveRun(Pawn) || Controller.IsLookInputIgnored() ||
            Controller.PlayerCameraManager is not { IsDestroyed: false } || !ReferenceEquals(Controller.GetViewTarget(), Pawn) ||
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SimpleStateData>(Pawn) is not { } simple ||
            !simple.HasSimpleState(EBGUSimpleState.CloudMove) || simple.HasSimpleState(EBGUSimpleState.FlyControlMode) ||
            simple.HasSimpleState(EBGUSimpleState.Dodge) || !WorldTargetReaderData.OutsideParkour(Pawn) ||
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_ManualSplineMoveData>(Pawn) is not { bManualSplineMoving: false } ||
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_UnitStateData>(Pawn) is not { } unit ||
            unit.HasState(EBGUUnitState.Dead) || unit.HasState(EBGUUnitState.Teleporting) ||
            unit.HasState(EBGUUnitState.Attacking) || unit.HasState(EBGUUnitState.ImpactActionPlaying) ||
            unit.HasState(EBGUUnitState.Beatback) || unit.HasState(EBGUUnitState.LifeSavingHair_FakeDead) ||
            BGU_DataUtil.GetReadOnlyData<BUC_MovementData>(Pawn) is not { } move ||
            move.GetMoveType() != EBGUMoveMode.CloudMove || move.IsCloudMoveLift || move.IsCloudFreeLookEnabled ||
            !move.GetCurrentWorldInputVec(Pawn).IsNearlyZero() ||
            BGU_DataUtil.GetReadOnlyData<BUC_PlayerCameraData>(Pawn)?.CameraState is not { } camera ||
            camera.IsLocked || camera.IsTurning || camera.bUsePlayerSkillCamera || camera.bUseMonsterSkillCamera)
            return false;
        var mgr = BGW_EnhancedInputMgrV2.Get(GSG.Context);
        Controller.GetInputAnalogStickState(EControllerAnalogStick.CAS_LeftStick, out float x, out float y);
        Controller.GetInputAnalogStickState(EControllerAnalogStick.CAS_RightStick, out float rx, out float ry);
        Controller.GetInputMouseDelta(out float mx, out float my);
        float timer = camera.LastCameraInputTimer;
        if (!(Math.Abs(x) < .15f && Math.Abs(y) < .15f && timer >= 0 && timer < float.MaxValue) ||
            CameraFollow.ManualInput(mx, my, rx, ry, camera.InputAxisTurnRight, camera.InputAxisLookUp, _lastInput, timer) ||
            mgr == null || !mgr.TryGetInputActionValue(GSBattleActionEn.MoveForward, out var forward) ||
            forward?.GetAxis1D() != 0 || !mgr.TryGetInputActionValue(GSBattleActionEn.MoveSideways, out var right) ||
            right?.GetAxis1D() != 0) return false;
        _lastInput = timer;
        var rot = Pawn.GetControlRotation();
        var config = Cloud.CloudMoveConfig;
        float pitch = FRotator.NormalizeAxis(rot.Pitch);
        yaw = rot.Yaw;
        return Math.Abs(FRotator.NormalizeAxis(rot.Roll)) < .01 &&
            pitch > config.HorizontalFlightDownAngleRange && pitch < config.HorizontalFlightUpAngleRange;
    }

    private bool Valid() => !_events.IsDestroyed && !Pawn.IsDestroyed && !Controller.IsDestroyed &&
        ReferenceEquals(Controller.GetControlledPawn(), Pawn) && ReferenceEquals(_events, BUS_EventCollectionCS.Get(Pawn));

    internal bool Ready(FlightPath path) =>
        Pawn.GetVelocity().Size() <= 1 && Pawn.GetPendingMovementInputVector().IsNearlyZero() &&
        Pawn.GetLastMovementInputVector().IsNearlyZero() &&
        BGU_DataUtil.GetReadOnlyData<BUC_MovementData>(Pawn) is { } move && move.FinalCloudMoveDir.IsNearlyZero() &&
        move.InputCloudMoveDir.IsNearlyZero() && Control(out float yaw) &&
        Decide(new FlightAdvance(path), 0, .05, yaw, out _, out _) == FlightStep.Pulse;

    private FlightStep Decide(FlightAdvance pilot, long now, double dt, double yaw, out float forward, out float right)
    {
        var p = Pawn.CapsuleComponent.GetWorldLocation();
        var v = Pawn.GetVelocity();
        var movement = Pawn.CharacterMovement;
        return pilot.Next(now, dt, WorldPoint.FromCentimetres(p.X, p.Y, p.Z),
            WorldPoint.FromCentimetres(v.X, v.Y, v.Z), movement.MaxFlySpeed / 100d, movement.MaxAcceleration / 100d,
            movement.BrakingDecelerationFlying / 100d, Pawn.CapsuleComponent.GetScaledCapsuleRadius() / 100d, _filter,
            yaw, !_cancelled, _clear, out forward, out right);
    }

    internal FlightStep Step(long now, double dt)
    {
        if (!Control(out var yaw)) return FlightStep.Stop;
        var result = Decide(_pilot, now, dt, yaw, out float forward, out float right);
        if (result != FlightStep.Pulse) return result;
        if (!Control(out var current) || current != yaw || !RegionReader.CanAct(Controller, Pawn) ||
            !BGUFuncLibInput.BGUCanReceiveYAxisInput(Pawn, forward) ||
            !BGUFuncLibInput.BGUCanReceiveXAxisInput(Pawn, right)) return FlightStep.Stop;
        // CloudMoveMode latches these axes for one update and clears both afterwards.
        // Finish only resets CurrentInputVec in BUS_MovementSystem for the axes we own.
        bool sentX = false, sentY = false;
        _own = true;
        try
        {
            if (Math.Abs(forward) > 1e-5)
            {
                sentX = true;
                BGUFunctionLibraryCS.BGUInputMoveForward(Pawn, forward);
            }
            if (!_cancelled && Math.Abs(right) > 1e-5 && Valid())
            {
                sentY = true;
                BGUFunctionLibraryCS.BGUInputMoveSideways(Pawn, right);
            }
        }
        finally
        {
            _own = false;
            try { if (sentX && Valid()) _events.Evt_InputMoveForwardFinish.Invoke(); }
            finally { if (sentY && Valid()) _events.Evt_InputMoveRightFinish.Invoke(); }
        }
        return result;
    }
}
