using WkAccess.Core.Navigation;
using System.Reflection;
using b1.Plugins.GSInput;
using ResB1;

namespace WkAccess.A11yMod;

/// <summary>Apply only the view correction for a live, user-authorized marker on the current manual target.</summary>
internal static class WeakPointAim
{
    private const string PatchId = "wkaccess.combat.weakpoint.view";
    private static readonly object Gate = new();
    private static readonly MethodInfo? Unit = typeof(BGW_GameDB).GetMethod("GetUnitCommDesc", new[] { typeof(int) });
    private static volatile Connection? _active;

    private sealed class Connection : IDisposable
    {
        public readonly Harmony Hooks = new(PatchId);
        public readonly Func<APawn?> RequestedPlayer;
        public readonly Action Update;
        public readonly MethodInfo Target;
        // Set only on the game thread while the owner's camera frame is being submitted.
        public GSCameraControlData? Frame;
        public APawn? Player;
        public float Seconds;
        public FRotator? Correction;

        public Connection(Func<APawn?> requestedPlayer, Action update, MethodInfo target) =>
            (RequestedPlayer, Update, Target) = (requestedPlayer, update, target);

        public void Dispose()
        {
            lock (Gate)
            {
                if (!ReferenceEquals(_active, this)) return;
                _active = null;
                try { Hooks.Unpatch(Target, HarmonyPatchType.All, PatchId); }
                catch (Exception error) { CombatText.Fault("combat.pointCameraRemove", error); }
            }
        }
    }

    /// <summary>One callback per native camera submission, with no deferred turn or background update.</summary>
    public static IDisposable? Attach(Func<APawn?> requestedPlayer, Action onCameraFrame)
    {
        lock (Gate)
        {
            if (_active != null) return null;
            try
            {
                var method = AccessTools.Method(typeof(BUS_PlayerCameraCompImpl), "ApplyCameraControlData",
                    new[] { typeof(GSCameraControlData), typeof(float) });
                if (method == null || method.IsStatic || method.ReturnType != typeof(void))
                    throw new MissingMethodException(nameof(BUS_PlayerCameraCompImpl), "ApplyCameraControlData");
                var link = new Connection(requestedPlayer, onCameraFrame, method);
                _active = link;
                link.Hooks.Patch(method, prefix: new HarmonyMethod(typeof(WeakPointAim), nameof(Begin)),
                    finalizer: new HarmonyMethod(typeof(WeakPointAim), nameof(End)));
                return link;
            }
            catch (Exception error)
            {
                _active?.Dispose();
                CombatText.Fault("combat.pointCameraInstall", error);
                return null;
            }
        }
    }

    private readonly struct Restore
    {
        public readonly GSCameraControlData? Data;
        public readonly FRotator Original, Applied;
        public Restore(GSCameraControlData data, FRotator applied) =>
            (Data, Original, Applied) = (data, data.ControllerRotation, applied);
    }

    private static void Begin(BUS_PlayerCameraCompImpl __instance, GSCameraControlData __0, float __1, out Restore __state)
    {
        __state = default;
        if (_active is not { } link || __0 == null || link.Frame != null || !FThreading.IsInGameThread()) return;
        try
        {
            if (link.RequestedPlayer() is not { IsDestroyed: false } pawn ||
                !ReferenceEquals(__instance.GetOwner(), pawn) || !pawn.IsLocallyControlled()) return;
            link.Frame = __0;
            link.Player = pawn;
            link.Seconds = __1;
            link.Update();
            if (!ReferenceEquals(_active, link) || link.Correction is not { } rotation) return;
            __state = new Restore(__0, rotation);
            __0.ControllerRotation = rotation;
        }
        catch (Exception error) { CombatText.Fault("combat.pointCamera", error); }
        finally
        {
            link.Frame = null;
            link.Player = null;
            link.Correction = null;
        }
    }

    // The game can reuse this data object. Do not leave a marker rotation in a subsequent camera frame.
    private static void End(Restore __state)
    {
        if (__state.Data is { } data && data.ControllerRotation.Equals(__state.Applied))
            data.ControllerRotation = __state.Original;
    }

    // Check raw input on the camera event even when the current aim is a native socket.
    public static bool HasManualInput(APawn player)
    {
        if (player.IsDestroyed || GSG.Context == null || GSG.Context.IsDestroyed ||
            UGSE_EngineFuncLib.GetFirstLocalPlayerController(GSG.Context) is not { IsDestroyed:false } pc ||
            !ReferenceEquals(pc.GetControlledPawn(), player) ||
            BGU_DataUtil.GetReadOnlyData<BUC_PlayerCameraData>(player)?.CameraState is not { } camera) return false;
        pc.GetInputMouseDelta(out float mx, out float my);
        pc.GetInputAnalogStickState(EControllerAnalogStick.CAS_RightStick, out float rx, out float ry);
        return CameraFollow.ManualInput(mx, my, rx, ry, camera.InputAxisTurnRight, camera.InputAxisLookUp,
            null, camera.LastCameraInputTimer);
    }

    public static bool InView(APlayerController pc, FVector point)
    {
        if (pc.PlayerCameraManager is not { IsDestroyed: false } manager) return false;
        var direction = point - manager.GetCameraLocation();
        var view = manager.GetCameraRotation();
        if (direction.ContainsNaN() || view.ContainsNaN() || !(direction.Size2D() > 0) ||
            !(FVector.DotProduct(direction, view.Vector()) > 0)) return false;
        var required = FRotator.NormalizeAxis(pc.GetControlRotation().Pitch) +
            FRotator.NormalizeAxis(direction.Rotation().Pitch - view.Pitch);
        return required >= manager.ViewPitchMin && required <= manager.ViewPitchMax;
    }

    /// <summary>One view-only adjustment. The game keeps its own target, skill, movement and hit resolution.</summary>
    public static bool Aim(APawn player, BGUCharacterCS enemy, WeakPoint point)
    {
        if (_active is not { } link || !FThreading.IsInGameThread() || point.Socket != null ||
            point.Location.ContainsNaN() || link.Frame != null && !ReferenceEquals(link.Player, player) ||
            player.IsDestroyed || player.IsActorBeingDestroyed() || !player.IsLocallyControlled() ||
            enemy.IsDestroyed || enemy.IsActorBeingDestroyed() || enemy.Hidden ||
            !ReferenceEquals(enemy.World, player.World) || GSG.Context == null || GSG.Context.IsDestroyed ||
            !GSG.IsPlayerReady() || !UGSE_InputFuncLib.IsAppActive() || UGameplayStatics.IsGamePaused(GSG.Context) ||
            BGW_PauseGameMgr.Get(GSG.Context)?.IsBattlePaused != false ||
            BGW_SettingMgrV2.Get(GSG.Context)?.GetCVBoolByType(UISettingConfigType.LockSwitchTarget) != true ||
            BGW_EnhancedInputMgrV2.Get(GSG.Context)?.InputModeTracker?.InputMode != EGSInputMode.GameOnly ||
            !BGUFunctionLibraryCS.BGUIsUnitInBattle(player)) return false;
        var pc = UGSE_EngineFuncLib.GetFirstLocalPlayerController(GSG.Context);
        if (pc == null || pc.IsDestroyed || !ReferenceEquals(pc.GetControlledPawn(), player) ||
            !ReferenceEquals(pc.GetViewTarget(), player) || pc.PlayerCameraManager is not { IsDestroyed: false } manager ||
            pc.IsLookInputIgnored() || BM.PlayerPerformance.Read(pc) != false ||
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SimpleStateData>(player) is not { } simple ||
            simple.HasSimpleState(EBGUSimpleState.PlayerCantLock) || simple.HasSimpleState(EBGUSimpleState.PlayerInSeq) ||
            simple.HasSimpleState(EBGUSimpleState.InAnimationSyncing) || simple.HasSimpleState(EBGUSimpleState.IgnoreAllInput) ||
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SimpleStateData>(enemy)?.HasSimpleState(EBGUSimpleState.CantBeLock) != false)
            return false;
        var target = BGU_DataUtil.GetReadOnlyData<BUC_TargetInfoData>(player)?.GetTargetInfo();
        var camera = BGU_DataUtil.GetReadOnlyData<BUC_PlayerCameraData>(player)?.CameraState;
        var frame = link.Frame;
        if (target == null || !target.IsValidManualTargetInfo() || !ReferenceEquals(target.LockTargetActor, enemy) ||
            PartAim.Socket(target) is not { } socket || camera == null || !camera.IsLocked ||
            camera.LockTargetId != enemy.GetResID() || !PartAim.Current(target, socket, camera.LockTargetSocketName) ||
            camera.IsTurning || camera.bUsePlayerSkillCamera || camera.bUseMonsterSkillCamera ||
            camera.ResetSpringArmRotationWay != EResetSpringArmRotationWay.None || frame?.bUseCustomCameraPitch == true ||
            BGU_DataUtil.GetReadOnlyData<BUC_TargetInfoData>(enemy)?.DisabledLockSkeletonSocket?.Contains(socket) != false)
            return false;

        float dt = frame == null ? UGameplayStatics.GetWorldDeltaSeconds(GSG.Context) : link.Seconds;
        pc.GetInputMouseDelta(out float mx, out float my);
        pc.GetInputAnalogStickState(EControllerAnalogStick.CAS_RightStick, out float rx, out float ry);
        float timer = camera.LastCameraInputTimer;
        if (!(dt > 0 && dt <= .25f && timer > dt && timer < float.PositiveInfinity) ||
            CameraFollow.ManualInput(mx, my, rx, ry, camera.InputAxisTurnRight, camera.InputAxisLookUp, null, timer) ||
            Unit?.Invoke(null, new object[] { enemy.GetResID() }) is not { } row ||
            PartRules.Member(row, "CameraLockDist") is not float max || !(max > 0 && max < float.PositiveInfinity) ||
            !(FVector.Dist(player.BGUGetActorLocation(), point.Location) <= max) ||
            !TargetVisibility.ClearPoint(player, pc, enemy, point.Owner, point.Location)) return false;

        var direction = point.Location - manager.GetCameraLocation();
        var view = manager.GetCameraRotation();
        var control = pc.GetControlRotation();
        if (!(direction.Size2D() > 0) || view.ContainsNaN() || control.ContainsNaN() ||
            !(FVector.DotProduct(direction, view.Vector()) > 0)) return false;
        var desired = direction.Rotation();
        float floor = frame?.ViewPitchMin ?? manager.ViewPitchMin;
        float ceiling = frame?.ViewPitchMax ?? manager.ViewPitchMax;
        double required = FRotator.NormalizeAxis(control.Pitch) + FRotator.NormalizeAxis(desired.Pitch - view.Pitch);
        if (!(floor < ceiling && floor >= -90 && ceiling <= 90 && required >= floor && required <= ceiling)) return false;

        // Offset the current view rather than rotating the pawn. Bound the step even after a hitch.
        double seconds = Math.Min(.05, dt);
        double Step(double error) => Math.Sign(error) *
            Math.Min(180 * seconds, Math.Abs(error) * (1 - Math.Exp(-10 * seconds)));
        double pitch = FRotator.NormalizeAxis(control.Pitch) + Step(FRotator.NormalizeAxis(desired.Pitch - view.Pitch));
        double yaw = control.Yaw + Step(FRotator.NormalizeAxis(desired.Yaw - view.Yaw));
        var rotation = new FRotator(Math.Max(floor, Math.Min(ceiling, pitch)), FRotator.NormalizeAxis(yaw), control.Roll);
        if (rotation.ContainsNaN() || !ReferenceEquals(_active, link)) return false;
        if (frame != null)
        {
            link.Correction = rotation;
            return true;
        }
        pc.SetControlRotation(rotation);
        var readback = pc.GetControlRotation();
        return !readback.ContainsNaN() && Math.Abs(FRotator.NormalizeAxis(readback.Yaw - rotation.Yaw)) <= .01 &&
            Math.Abs(FRotator.NormalizeAxis(readback.Pitch - rotation.Pitch)) <= .01;
    }
}
