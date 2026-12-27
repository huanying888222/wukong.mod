using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.A11yMod;

namespace WkAccess.BM.Navigation;

public static partial class TeleportHelper
{
    // AD659 ScannerTeleport：确认、瞬移、检查角色实际位置和朝向全部在本次游戏线程调用内完成。
    // 只与旧流程共享操作编号，防止先前站点传送的迟到回调把玩家拉走。
    internal static bool ExecuteScanTeleport(NavMenu.NavPoint pending, ScanLockIdentity token,
        AActor pawn, FVector stand, FVector facing, FVector before)
    {
        long operation;
        lock (_gate)
        {
            if (!_alive) return false;
            operation = ++_operation;
        }
        var cleanup = NavMenu.CaptureTeleportCleanup();
        TeleportPreloader.Abort("扫描直传取代旧传送");
        CameraTurnKeys.CancelSeek("扫描目标传送");
        AutoPath.NotePlayerTurnedCamera("扫描目标传送");
        if (!IsCurrent(operation)) return false;
        if (ScanTeleport.Validate(pending, token, out _) is string reason)
        {
            A11yTolk.Speak(reason, interrupt: true);
            return false;
        }

        (pawn as ACharacter)?.CharacterMovement?.StopMovementImmediately();
        if (!IsCurrent(operation) || ScanTeleport.ValidateScene(token) != null) return false;
        b1.BGUFuncLibActorTransformCS.BGUSetActorLocation(pawn, stand, false, true, false, true);
        if (!IsCurrent(operation) || ScanTeleport.ValidateScene(token) != null) return false;

        var actual = pawn.GetActorLocation();
        bool arrived = ScanLandingGeometry.Finite(actual)
            && ScanLandingGeometry.Distance(actual.X - stand.X, actual.Y - stand.Y, 0) <= 30
            && Math.Abs(actual.Z - stand.Z) <= 35;
        if (!arrived || !ScanTeleportLanding.ClearStanding(pawn, actual))
        {
            // 只在出发点仍能站立时尝试回原位一次。绝不向目标补传或切换到旧传送。
            if (ScanTeleportLanding.ClearStanding(pawn, before) && IsCurrent(operation)
                && ScanTeleport.ValidateScene(token) == null)
                b1.BGUFuncLibActorTransformCS.BGUSetActorLocation(pawn, before, false, true, false, true);
            A11yLog.Warning($"[扫描直传] 操作#{operation} 结果=Failed 落点复核失败：{token.Name} 预期={Text(stand)} 实际={Text(actual)}");
            if (IsCurrent(operation)) A11yTolk.Speak("传送失败。", interrupt: true);
            return false;
        }

        if (!IsCurrent(operation)) return false;
        FaceScanTarget(pawn, actual, facing);
        if (!IsCurrent(operation)) return false;
        try { cleanup(); }
        catch (Exception ex) { A11yLog.Warning($"[扫描直传] 导航清理异常：{ex.Message}"); }
        A11yLog.Info($"[扫描直传] 操作#{operation} 结果=ConfirmedArrived 完成：{token.Name} 实际={Text(actual)}");
        if (IsCurrent(operation)) A11yTolk.Speak($"已到达{token.Name}", interrupt: true);
        return true;
    }

    static void FaceScanTarget(AActor pawn, FVector from, FVector target)
    {
        try
        {
            double dx = target.X - from.X, dy = target.Y - from.Y;
            if (dx * dx + dy * dy < 1) return;
            float yaw = (float)(Math.Atan2(dy, dx) * 180 / Math.PI);
            pawn.SetActorRotation(new FRotator(0, yaw, 0), true);
            var controller = WkUtils.GetPlayerController();
            if (controller == null) return;
            var current = controller.GetControlRotation();
            controller.SetControlRotation(new FRotator(current.Pitch, yaw, 0));
        }
        catch (Exception ex) { A11yLog.Warning($"[扫描直传] 转向异常：{ex.Message}"); }
    }
}
