using WkAccess.A11y;
using WkAccess.A11y.UE;

namespace WkAccess.BM.Navigation;

internal enum ScanTeleportDisposition
{
    Rejected,
    OriginalFlow,
    NewFlowStarted,
}

/// <summary>
/// 第61项的同步入口：先核对装锁时的同一实体/同一来源/同一世界和角色，再只对非例外目标
/// 计算协作版落点并交给 TeleportHelper 的扫描执行段。两个已核实的 Boss 背部点返回
/// OriginalFlow，由调用方原样继续旧的 TeleportHelper/TeleportPreloader 流程。
/// </summary>
internal static class ScanTeleport
{
    internal static ScanTeleportDisposition TryStart(NavMenu.NavPoint pending, bool farLanding,
        float tx, float ty, float tz, bool preloadRequested)
    {
        try
        {
            var token = pending.ScanOrigin;
            if (token == null) return ScanTeleportDisposition.OriginalFlow;

            var reason = Validate(pending, token, out var actor);
            if (reason != null) return Reject(reason, reason);
            if (actor == null) return Reject("目标已失效，无法传送。", "目标已失效，无法传送。");
            if (token.IsVerifiedBackException(out var label))
            {
                A11yLog.Info($"[扫描直传] {label} → 协作版落点检查之前转我方原流程");
                return ScanTeleportDisposition.OriginalFlow;
            }

            var position = new FVector(tx, ty, tz);
            if (!ScanLandingGeometry.Finite(position) || !TryReadPosition(actor, out position))
                return Reject("目标位置无法读取。", "目标位置无法读取。");

            var pawn = token.Pawn;
            if (pawn == null || pawn.IsDestroyed) return Reject("传送前角色已失效。", "当前无法传送。");

            // 协作版首次落点检查。
            if (!ScanTeleportLanding.TryFind(pawn, actor, token.Origin, position, out var stand, out var facing))
                return Reject("目标附近没有可站立的位置。", "目标附近没有可站立的位置。");

            // 同一实体在首次检查后有一次重读；位移超过 20cm 才允许有限重算一次。
            reason = Validate(pending, token, out actor);
            if (reason != null) return Reject(reason, reason);
            if (actor == null || !TryReadPosition(actor, out var moved))
                return Reject("目标位置无法读取。", "目标位置无法读取。");
            double moveCm = ScanLandingGeometry.Distance(moved.X - position.X, moved.Y - position.Y, moved.Z - position.Z);
            if (moveCm > 20)
            {
                A11yLog.Info($"[扫描直传] 目标在两次读取间移动 {moveCm:F1}cm → 只重算落点一次");
                if (!ScanTeleportLanding.TryFind(pawn, actor, token.Origin, moved, out stand, out facing))
                    return Reject("目标附近没有可站立的位置。", "目标附近没有可站立的位置。");
            }
            var plannedPosition = moved;

            // 重算窗口之后只再核对一次身份；位置若又变了，不追着目标扩大范围或反复重算。
            reason = Validate(pending, token, out actor);
            if (reason != null) return Reject(reason, reason);
            if (actor == null || !TryReadPosition(actor, out var latest))
                return Reject("目标位置无法读取。", "目标位置无法读取。");
            double driftCm = ScanLandingGeometry.Distance(latest.X - plannedPosition.X, latest.Y - plannedPosition.Y, latest.Z - plannedPosition.Z);
            if (driftCm > 20)
                return Reject($"[扫描直传] 规划后目标又移动 {driftCm:F1}cm，不重试", "目标位置已变化，请重试。");

            FVector before;
            try { before = pawn.GetActorLocation(); }
            catch (Exception ex)
            {
                A11yLog.Warning($"[扫描直传] 读取传送前角色位置异常：{ex.Message}");
                return Reject("当前角色位置不可读。", "当前无法传送。");
            }
            if (!ScanLandingGeometry.Finite(before)) return Reject("当前角色位置无效。", "当前无法传送。");

            A11yLog.Info($"[扫描直传] 身份核对通过：来源={token.Origin} 地图={token.MapId} 交互编号="
                + (token.HasInteractiveUnitId ? token.InteractiveUnitId.ToString() : "未读到")
                + $" 目标={pending.Name} 落点=({stand.X:F1},{stand.Y:F1},{stand.Z:F1})"
                + $" 原位置=({before.X:F1},{before.Y:F1},{before.Z:F1})");

            Func<bool, string?> validate = beforeMove =>
            {
                var failure = Validate(pending, token, out var live);
                if (failure != null) return failure;
                if (!beforeMove) return null;
                if (live == null || !TryReadPosition(live, out var now)) return "目标位置无法读取。";
                double gap = ScanLandingGeometry.Distance(now.X - plannedPosition.X, now.Y - plannedPosition.Y, now.Z - plannedPosition.Z);
                return gap > 20 ? "目标位置已变化，请重试。" : null;
            };

            if (!TeleportHelper.StartScanTeleport(pending.Name, stand, facing, plannedPosition, before, pawn,
                    preloadRequested, validate))
            {
                return Reject("扫描直传启动被拒绝。", "传送失败。");
            }
            return ScanTeleportDisposition.NewFlowStarted;
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[扫描直传] 预检异常：{ex.GetType().Name}: {ex.Message}");
            A11yTolk.Speak("传送失败。", interrupt: true);
            return ScanTeleportDisposition.Rejected;
        }
    }

    static ScanTeleportDisposition Reject(string logReason, string speech)
    {
        A11yLog.Warning($"[扫描直传] 未开始传送：{logReason}");
        try { if (!string.IsNullOrEmpty(speech)) A11yTolk.Speak(speech, interrupt: true); }
        catch { }
        return ScanTeleportDisposition.Rejected;
    }

    static bool TryReadPosition(AActor actor, out FVector position)
    {
        position = default;
        try
        {
            position = EnvironmentScanner.ResolveLiveTargetPos(actor);
            return ScanLandingGeometry.Finite(position);
        }
        catch { return false; }
    }

    /// <summary>传送请求、装锁槽、世界、控制角色、来源、实体、地图编号、交互编号逐项同源。</summary>
    internal static string? Validate(NavMenu.NavPoint pending, ScanLockIdentity token, out AActor? actor)
    {
        actor = null;
        if (!ReferenceEquals(pending.ScanOrigin, token)) return "锁定来源已经变化。";
        if (!NavMenu.IsCurrentLockReference(pending)) return "锁定目标已经变化，请重新锁定。";
        if (pending.Actor == null || pending.Actor.IsDestroyed) return "目标已失效。";
        if (token.Actor == null || !ReferenceEquals(pending.Actor, token.Actor)) return "锁定实体已经变化。";
        if (!string.Equals(pending.Name ?? "", token.Name ?? "", StringComparison.Ordinal)) return "目标名称已经变化。";
        actor = pending.Actor;
        if (actor.IsDestroyed || actor.Hidden) return "目标尚未加载或已消失，暂时无法传送。";

        if (!GameState.IsInGame || GameState.IsTutorialMap) return "当前不在可传送的游戏场景。";
        var world = WkUtils.GetWorld();
        if (token.World == null || !ReferenceEquals(world, token.World)) return "世界已经变化，请重新锁定。";
        var pawn = WkUtils.GetControlledPawn();
        if (token.Pawn == null || pawn == null || pawn.IsDestroyed || !ReferenceEquals(pawn, token.Pawn))
            return "当前角色已经变化，请重新锁定。";

        string map = "";
        int level = -1;
        int mapId = -1;
        try { map = GameState.CurrentMapName ?? ""; level = GameState.CurrentLevelId; mapId = AreasData.MapIdFromMapName(map); }
        catch { return "地图身份无法读取。"; }
        if (!string.Equals(map, token.MapName, StringComparison.Ordinal) || level != token.LevelId || mapId != token.MapId)
            return "当前世界或地图已经变化，请重新锁定。";
        if (mapId != token.MapId) return "地图编号已经变化。";

        bool hasData = ScanLockIdentity.TryReadInteractData(actor, out int id, out bool hasId);
        if (hasData != token.HasInteractData || hasId != token.HasInteractiveUnitId
            || (hasId && id != token.InteractiveUnitId))
            return "目标交互身份已经变化。";
        try
        {
            var bar = BGU_DataUtil.GetReadOnlyData<BUC_UnitBarInfoData>(actor);
            if (bar != null && bar.IsDead) return "目标已被击败，无法传送。";
        }
        catch { }
        return null;
    }
}
