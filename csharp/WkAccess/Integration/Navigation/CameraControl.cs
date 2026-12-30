using System;
using b1;
using b1.Plugins.GSInput;
using B1UI;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.Core.Navigation;
using WkAccess.Core.Runtime;

namespace WkAccess.Navigation;

/// <summary>Game-thread camera yaw only, and only for a route explicitly started by the player.</summary>
internal sealed partial class CameraControl
{
    private readonly RuntimeDiagnostics _errors;
    private readonly Func<bool> _canGuide;
    private readonly CameraFollow _follow = new();
    private APlayerController? _owner;
    private ACharacter? _pawn;
    private string _lastState = "";
    private long _nextState, _nextTurnLog;
    private bool Blocked(string state)
    {
        long now = global::WkAccess.A11y.MonotonicClock.SharedNow;
        if (state != _lastState && now >= _nextState)
        {
            _lastState = state;
            _nextState = now + 700;
            global::WkAccess.A11y.A11yLog.Info("[自动转视角] " + state);
        }
        return false;
    }
    internal bool OwnsView(object route) => _follow.Current(route) && !_follow.CombatPaused && !_follow.TakenOver;
    internal bool ReadyForWalk(object route) => OwnsView(route) && ReadView(out _);

    public CameraControl(RuntimeDiagnostics errors, Func<bool> canGuide) =>
        (_errors, _canGuide) = (errors, canGuide);

    public void Begin(object route)
    {
        if (_follow.Current(route)) return;
        Reset();
        _follow.Begin(route);
    }

    public void Reset()
    {
        _follow.Reset();
        _owner = null;
        _pawn = null;
        _lastState = "";
        _nextState = _nextTurnLog = 0;
    }

    public void TakeOver() => _follow.TakeOver();

    internal void SetCombat(object route, bool active)
    {
        if (_follow.SetCombat(route, active)) _lastState = "";
    }

    internal void Refresh(object route, bool enabled)
    {
        if (_follow.Refresh(route, enabled)) _lastState = "";
    }

    public void Tick(object route, WorldPoint player, WorldPoint? verifiedNext, double deltaSeconds, bool enabled)
    {
        if (!_follow.Current(route) || _follow.CombatPaused) return;
        if (verifiedNext is not WorldPoint anchor || !enabled) { _follow.Suspend(); return; }
        try
        {
            if (!ReadView(out var view))
            {
                _follow.Suspend();
                return;
            }
            if (_follow.TakenOver) { Blocked("手动接管，Tab 可恢复"); return; }
            var yaw = _follow.Tick(route, player, verifiedNext, view.Yaw, view.Control.Yaw,
                deltaSeconds, enabled, true, false);
            if (yaw is double angle)
            {
                // The same game-frame sample authorized this command. Never store it for later.
                view.Controller.AddYawInput((float)angle / global::WkAccess.A11yMod.CameraTurnKeys.EngineInputScale);
            }
            long now = global::WkAccess.A11y.MonotonicClock.SharedNow;
            if (_lastState != "" || now >= _nextTurnLog)
            {
                _lastState = "";
                _nextTurnLog = now + 1500;
                global::WkAccess.A11y.A11yLog.Info($"[自动转视角] 路线前方{player.DistanceTo(anchor):0.00}米，" +
                    $"控制角{view.Control.Yaw:0.0}，偏差{player.BearingTo(anchor,view.Control.Yaw):0.0}，本帧转角{yaw ?? 0:0.0}");
            }
        }
        catch (Exception error)
        {
            TakeOver();
            _errors.Fault("camera.follow", error);
        }
    }

    private readonly struct Frame
    {
        public readonly APlayerController Controller;
        public readonly FRotator Control;
        public readonly float Yaw;
        public Frame(APlayerController controller, FRotator control, float yaw) =>
            (Controller, Control, Yaw) = (controller, control, yaw);
    }

    internal bool Aim(double pitchStep, double yawStep, bool reset, WorldPoint? target, WorldPoint origin)
    {
        if (!ReadView(out var view, manualKey:true) || _pawn == null) return false;
        double pitch = view.Control.Pitch % 360;
        if (pitch > 180) pitch -= 360;
        if (pitch < -180) pitch += 360;
        double yaw = view.Control.Yaw + yawStep;
        pitch += pitchStep;
        if (reset)
        {
            pitch = 0;
            yaw = _pawn.GetActorRotation().Yaw;
        }
        if (target is WorldPoint point)
        {
            if (origin.BearingTo(point, view.Yaw) is not double angle) return false;
            yaw = view.Control.Yaw + angle;
            var dx = point.X-origin.X;
            var dy = point.Y-origin.Y;
            pitch = Math.Atan2(point.Z-origin.Z,Math.Sqrt(dx*dx+dy*dy))*180/Math.PI;
        }
        if (double.IsNaN(pitch) || double.IsInfinity(pitch) || double.IsNaN(yaw) || double.IsInfinity(yaw)) return false;
        TakeOver();
        view.Controller.SetControlRotation(new FRotator(Math.Max(-75,Math.Min(75,pitch)),yaw,view.Control.Roll));
        return true;
    }

    // While a route or landing is being verified, respect a real manual turn
    // without trying to acquire the camera or reading combat components.
    internal void WatchManualInput(object route, APlayerController? pc)
    {
        if (OwnsView(route) && FThreading.IsInGameThread() && _canGuide() && UGSE_InputFuncLib.IsAppActive() &&
            pc is { IsDestroyed: false } && PlayerTurned(pc)) TakeOver();
    }

    private static bool PlayerTurned(APlayerController pc)
    {
        pc.GetInputMouseDelta(out float mx, out float my);
        pc.GetInputAnalogStickState(EControllerAnalogStick.CAS_RightStick, out float rx, out float ry);
        return CameraFollow.PhysicalTurn(mx, my, rx, ry);
    }

    private bool ReadView(out Frame frame, bool manualKey=false)
    {
        frame = default;
        if (!FThreading.IsInGameThread() || !_canGuide() || !UGSE_InputFuncLib.IsAppActive()) return Blocked("窗口或引导不可用");
        var context = GSG.Context;
        if (context == null || context.IsDestroyed || !GSG.IsPlayerReady() || UGameplayStatics.IsGamePaused(context) ||
            BGW_PauseGameMgr.Get(context)?.IsBattlePaused != false ||
            BGW_EnhancedInputMgrV2.Get(context)?.InputModeTracker?.InputMode != EGSInputMode.GameOnly) return Blocked("暂停或界面占用输入");
        var pc = UGSE_EngineFuncLib.GetFirstLocalPlayerController(context);
        if (pc == null || pc.IsDestroyed || pc.GetControlledPawn() is not ACharacter player ||
            player.IsDestroyed || player.IsActorBeingDestroyed()) return false;
        if (_owner is not null && (!ReferenceEquals(_owner, pc) || !ReferenceEquals(_pawn, player)))
        {
            Reset();
            return false;
        }
        _owner = pc;
        _pawn = player;
        var camera = BGU_DataUtil.GetReadOnlyData<BUC_PlayerCameraData>(player)?.CameraState;
        if (camera == null) return Blocked("未取得相机状态");
        if (PlayerTurned(pc))
        {
            TakeOver();
            return Blocked("鼠标或右摇杆接管");
        }
        var manager = pc.PlayerCameraManager;
        if (camera.IsLocked || BGUFunctionLibraryCS.BGUGetTargetInfo(player)?.LockTargetActor is { IsDestroyed:false })
            return Blocked("原生锁定中");
        if (manager == null || manager.IsDestroyed || pc.IsLookInputIgnored() ||
            !ReferenceEquals(pc.GetViewTarget(), player)) return Blocked("镜头未交给玩家");
        if (camera.IsTurning || camera.bUsePlayerSkillCamera || camera.bUseMonsterSkillCamera)
            return Blocked("游戏转向或技能镜头");
        if (player.CharacterMovement is not { IsDestroyed: false } movement || !movement.IsMovingOnGround())
            return Blocked("角色未站稳");
        if (Restriction(pc, player, manualKey, turningOnly: true) is string reason) return Blocked(reason);
        var view = manager.GetCameraRotation();
        var control = pc.GetControlRotation();
        if (view.ContainsNaN() || control.ContainsNaN()) return false;
        frame = new Frame(pc, control, view.Yaw);
        return true;
    }

    internal static bool Free(APlayerController controller, ACharacter player) =>
        Restriction(controller, player, false, false) == null;

    internal static string? Restriction(APlayerController controller, ACharacter player, bool manualKey, bool turningOnly)
    {
        var battle = BGU_DataUtil.GetReadOnlyData<BUC_BattleStateData>(player);
        if (battle == null || !battle.IsPlayerUnit) return "玩家战斗数据未就绪";
        if (!manualKey && battle.IsUnitInBattle()) return "玩家处于战斗中";
        var unit = BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_UnitStateData>(player);
        if (unit == null) return "角色状态未就绪";
        if (unit.HasState(EBGUUnitState.Dead) || unit.HasState(EBGUUnitState.Teleporting) ||
            unit.HasState(EBGUUnitState.LifeSavingHair_FakeDead)) return "死亡或传送中";
        if (unit.HasState(EBGUUnitState.Attacking) || unit.HasState(EBGUUnitState.ImpactActionPlaying) ||
            unit.HasState(EBGUUnitState.Beatback)) return "攻击或受击中";
        if (BM.PlayerPerformance.Read(controller) is not bool performing) return "玩家演出数据未就绪";
        if (performing) return "玩家处于剧情演出中";
        var skills = BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SkillInstsData>(player);
        if (skills == null) return "技能状态未就绪";
        if (skills.CurrentCastingSkillID > 0) return "施放技能 " + skills.CurrentCastingSkillID;
        var simple = BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SimpleStateData>(player);
        if (simple == null) return "角色输入状态未就绪";
        if (simple.HasSimpleState(EBGUSimpleState.PlayerInSeq) ||
            simple.HasSimpleState(EBGUSimpleState.InAnimationSyncing)) return "剧情或同步动作中";
        if (simple.HasSimpleState(EBGUSimpleState.IgnoreAllInput)) return "游戏禁止输入";
        if (!turningOnly && (controller.IsMoveInputIgnored() ||
            simple.HasSimpleState(EBGUSimpleState.IgnoreMoveInput) ||
            simple.HasSimpleState(EBGUSimpleState.BanInputButCamera) ||
            simple.HasSimpleState(EBGUSimpleState.CantMove))) return "游戏禁止移动";
        if (simple.HasSimpleState(EBGUSimpleState.CloudMove)) return "乘云中";
        return simple.HasSimpleState(EBGUSimpleState.Dodge) ? "闪避中" : null;
    }
}
