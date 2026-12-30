using WkAccess.Core.Navigation;
using System.Reflection;
using b1.Plugins.GSInput;
using ResB1;

namespace WkAccess.A11yMod;

internal static class PartAim
{
    private static readonly MethodInfo? Unit = typeof(BGW_GameDB).GetMethod("GetUnitCommDesc", new[] { typeof(int) });

    // Actor locks use the game's default camera point. Never infer a point from damage rules.
    public static string? Socket(UnitLockTargetInfo info) => info.LockTargetType switch
    {
        ELockTargetType.Actor or ELockTargetType.SceneComp => "CAMERA_LOCK",
        ELockTargetType.SkeletonSocket => info.LockTargetSkeletonSocketName,
        _ => null
    };

    // Gate both native and assisted choices using the current manual lock.
    public static bool Collect(APawn pawn, BGUCharacterCS enemy, UnitLockTargetInfo target,
        List<WeakPoint> output, bool assisted, bool automatic, out bool manual)
    {
        manual = false;
        if (!FThreading.IsInGameThread() || pawn is not ACharacter player || !player.IsLocallyControlled() ||
            GSG.Context == null || GSG.Context.IsDestroyed || !UGSE_InputFuncLib.IsAppActive() ||
            UGameplayStatics.IsGamePaused(GSG.Context) || BGW_PauseGameMgr.Get(GSG.Context)?.IsBattlePaused != false ||
            BGW_SettingMgrV2.Get(GSG.Context)?.GetCVBoolByType(UISettingConfigType.LockSwitchTarget) != true ||
            BGW_EnhancedInputMgrV2.Get(GSG.Context)?.InputModeTracker?.InputMode != EGSInputMode.GameOnly ||
            !BGUFuncLibInput.BGUIsCanReceiveBattleInput(player)) return false;
        var controller = UGSE_EngineFuncLib.GetFirstLocalPlayerController(GSG.Context);
        if (controller == null || controller.IsDestroyed || !ReferenceEquals(controller.GetControlledPawn(), player) ||
            !ReferenceEquals(controller.GetViewTarget(), player) || controller.IsLookInputIgnored() ||
            BM.PlayerPerformance.Read(controller) != false ||
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SimpleStateData>(player) is not { } simple ||
            simple.HasSimpleState(EBGUSimpleState.PlayerCantLock) || simple.HasSimpleState(EBGUSimpleState.PlayerInSeq) ||
            simple.HasSimpleState(EBGUSimpleState.InAnimationSyncing) || simple.HasSimpleState(EBGUSimpleState.IgnoreAllInput) ||
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SimpleStateData>(enemy)?.HasSimpleState(EBGUSimpleState.CantBeLock) != false)
            return false;
        var camera = BGU_DataUtil.GetReadOnlyData<BUC_PlayerCameraData>(player)?.CameraState;
        if (camera == null || !camera.IsLocked || camera.LockTargetId != enemy.GetResID() ||
            camera.IsTurning || camera.bUsePlayerSkillCamera ||
            camera.bUseMonsterSkillCamera || !(camera.LastCameraInputTimer > 0 && camera.LastCameraInputTimer < float.PositiveInfinity))
            return false;
        controller.GetInputMouseDelta(out float mx, out float my);
        controller.GetInputAnalogStickState(EControllerAnalogStick.CAS_RightStick, out float rx, out float ry);
        manual = CameraFollow.ManualInput(mx, my, rx, ry, camera.InputAxisTurnRight, camera.InputAxisLookUp,
            null, camera.LastCameraInputTimer);
        var allowed = BGU_DataUtil.GetReadOnlyData<BUC_TargetInfoData>(enemy);
        if (manual || !BGUFunctionLibraryCS.BGUIsUnitInBattle(player) ||
            allowed?.CachedLockSkeletonSocket is not { } sockets ||
            allowed.DisabledLockSkeletonSocket is not { } disabled || Socket(target) is not { } current ||
            disabled.Contains(current) || !Current(target, current, camera.LockTargetSocketName) ||
            enemy.Mesh is not { IsDestroyed: false } mesh || !ReferenceEquals(mesh.GetOwner(), enemy) ||
            Unit?.Invoke(null, new object[] { enemy.GetResID() }) is not { } row ||
            PartRules.Member(row, "CameraLockDist") is not float max ||
            !(max > 0 && max < float.PositiveInfinity)) return false;
        var origin = pawn.BGUGetActorLocation();
        bool multiple = camera.bTargetSupportMultiPointLock && sockets.Count > 1;
        int id = enemy.GetResID();
        bool special = assisted && id is 3901 or 4121 or 4127 or 4707 or 5001;
        if (!multiple && !special) return false;
        if (automatic && (BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SimpleStateData>(enemy) is not { } phase ||
            phase.HasSimpleState(EBGUSimpleState.ForcePerformance) ||
            phase.HasSimpleState(EBGUSimpleState.InPhaseTransition))) return false;
        var strike = automatic ? new PartStrike(player, enemy) : null;
        foreach (string socket in sockets)
        {
            if ((!multiple && socket != current) || disabled.Contains(socket) ||
                string.IsNullOrWhiteSpace(socket) || socket == "CAMERA_LOCK_FAKE" ||
                !mesh.DoesSocketExist(new FName(socket))) continue;
            var position = mesh.GetSocketLocation(new FName(socket));
            if (position.ContainsNaN() || !(FVector.Dist(origin, position) <= max)) continue;
            bool visible = TargetVisibility.Clear(player, controller, enemy, socket);
            if (!visible && socket != current) continue;
            var vitals = WeakPartVitals.Socket(enemy, socket, player, strike);
            int priority = visible && multiple ? vitals.Priority : 0;
            if (priority > 0 && strike?.Range is PartRange range)
            {
                var contact = PartContacts.Measure(player, enemy, socket);
                if (!WeakPointRules.InReach(range, contact.Distance, contact.Height)) priority = 0;
            }
            output.Add(new WeakPoint(socket, WeakPartVitals.Name(id, socket), position,
                vitals.Percent, priority, enemy, socket));
        }
        if (!output.Exists(p => p.Key == current)) return false;
        if (special)
        {
            int first = output.Count;
            WeakPointTargets.Collect(player, enemy, output, strike);
            for (int i = output.Count - 1; i >= first; --i)
            {
                var p = output[i];
                double distance = FVector.Dist(origin, p.Location);
                if (!(distance <= max) || !WeakPointRules.InReach(strike?.Range, distance, p.Location.Z - origin.Z) ||
                    !WeakPointAim.InView(controller, p.Location) ||
                    !TargetVisibility.ClearPoint(player, controller, enemy, p.Owner, p.Location))
                    output.RemoveAt(i);
            }
        }
        return output.Count > 1;
    }

    internal static bool Current(UnitLockTargetInfo target, string socket, string? cameraSocket) =>
        PartAimRules.Current(target.LockTargetType == ELockTargetType.SkeletonSocket, socket, cameraSocket);

    public static bool Apply(APawn player, BGUCharacterCS enemy, UnitLockTargetInfo target, WeakPoint point)
    {
        var allowed = BGU_DataUtil.GetReadOnlyData<BUC_TargetInfoData>(enemy);
        var camera = BGU_DataUtil.GetReadOnlyData<BUC_PlayerCameraData>(player)?.CameraState;
        if (camera == null || !camera.IsLocked || camera.LockTargetId != enemy.GetResID() ||
            allowed?.CachedLockSkeletonSocket is not { } sockets || allowed.DisabledLockSkeletonSocket is not { } disabled ||
            Socket(target) is not { } current || disabled.Contains(current) ||
            !Current(target, current, camera.LockTargetSocketName)) return false;
        var targets = BGU_DataUtil.GetReadOnlyData<BUC_TargetInfoData>(player);
        var events = BUS_EventCollectionCS.Get(player);
        if (targets == null || events == null || events.IsDestroyed ||
            !ReferenceEquals(target, targets.GetTargetInfo()) || !target.IsValidManualTargetInfo() ||
            !ReferenceEquals(target.LockTargetActor, enemy)) return false;
        if (point.Socket is not { } socket) return WeakPointAim.Aim(player, enemy, point);
        if (!sockets.Contains(socket) || disabled.Contains(socket)) return false;
        // Returning from a temporary marker to the unchanged native lock needs no game event.
        if (socket == current) return true;
        if (!camera.bTargetSupportMultiPointLock) return false;
        var next = new UnitLockTargetInfo(enemy, ETargetSourceType.None, ELockTargetWayType.Manual, "", socket);
        events.Evt_CameraLockTarget.Invoke(next);
        var applied = targets.GetTargetInfo();
        return applied != null && applied.LockTargetType == ELockTargetType.SkeletonSocket &&
            camera.IsLocked && camera.LockTargetSocketName == socket && camera.LockTargetId == enemy.GetResID() &&
            PartAimRules.Confirm(enemy, applied.LockTargetActor, socket, applied.LockTargetSkeletonSocketName,
                applied.IsValidManualTargetInfo(), sockets.Contains(socket) && !disabled.Contains(socket));
    }
}
