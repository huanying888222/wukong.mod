using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.A11y.UE;

namespace WkAccess.BM.Navigation;

internal static class ScanTeleport
{
    // 键盘直接执行，手柄在询问前和确认后各核对一次。两种输入共用同一个落点检查和回退流程。
    internal static bool Request(NavMenu.NavPoint pending, bool execute)
    {
        if (!FThreading.IsInGameThread()) return false;
        try
        {
            var actor = pending.Actor;
            var token = pending.ScanOrigin;
            var error = token != null && actor is { IsDestroyed: false }
                ? Validate(pending, token, actor) : "目标已失效，请重新锁定。";
            if (error != null)
            {
                A11yTolk.Speak(error, interrupt: true);
                return false;
            }
            // A new lock on the same actor is a new request. During streaming only check
            // ownership; re-read the complete native identity immediately before moving.
            bool CheckLock(bool beforeMove) =>
                NavMenu.IsCurrentLockReference(pending) && ReferenceEquals(pending.ScanOrigin, token) &&
                ReferenceEquals(pending.Actor, actor) && actor is { IsDestroyed: false } &&
                (!beforeMove || Validate(pending, token!, actor) == null);
            if (!execute || global::WkAccess.Integration.Journey.Teleport(actor!, CheckLock)) return true;
            A11yLog.Warning($"[扫描直传] 请求未受理，目标={pending.Name}");
            A11yTolk.Speak(global::WkAccess.Integration.Journey.Initialized
                ? "暂时无法传送，请检查角色状态和锁定目标" : "探索模块未启动，无法传送", interrupt: true);
            return false;
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[扫描直传] 核对失败: {ex.Message}");
            A11yTolk.Speak("传送失败。", interrupt: true);
            return false;
        }
    }

    static string? Validate(NavMenu.NavPoint pending, ScanLockIdentity token, AActor actor)
    {
        if (!ReferenceEquals(pending.ScanOrigin, token)) return "锁定来源已经变化。";
        if (!NavMenu.IsCurrentLockReference(pending)) return "锁定目标已经变化，请重新锁定。";
        if (!ReferenceEquals(pending.Actor, token.Actor)) return "锁定实体已经变化。";
        if (!string.Equals(pending.Name ?? "", token.Name ?? "", StringComparison.Ordinal)) return "目标名称已经变化。";
        if (ValidateScene(token) is string error) return error;
        if (actor.Hidden || actor.IsActorBeingDestroyed() || !ReferenceEquals(actor.World, token.World))
            return "目标尚未加载或已消失，暂时无法传送。";
        if (token.ActorGuid.Length > 0 && BGU_DataUtil.GetActorGuid(actor) != token.ActorGuid)
            return "目标身份已经变化，请重新锁定。";
        if (token.Origin == ScanLockOrigin.Enemy && (actor is not BGUCharacterCS enemy ||
            token.EnemyResource <= 0 || enemy.GetResID() != token.EnemyResource ||
            token.Pawn is not APawn pawn || !WorldEntityScanner.IsHostileAlive(pawn, enemy)))
            return "敌人已失效，请重新锁定。";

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

    static string? ValidateScene(ScanLockIdentity token)
    {
        if (UI.CgSpeaker.IsInCg || SettingsMenu.IsOpen || UI.ReviewMode.IsOpen ||
            NavMenu.CurrentMode != NavMenu.Mode.Idle || EnvironmentScanSpeaker.IsInputPageBlocked())
            return "当前无法传送。";
        if (!GameState.IsInGame || GameState.IsTutorialMap) return "当前不在可传送的游戏场景。";
        var world = WkUtils.GetWorld();
        if (token.World == null || !ReferenceEquals(world, token.World)) return "世界已经变化，请重新锁定。";
        var pawn = WkUtils.GetControlledPawn();
        if (token.Pawn == null || pawn == null || pawn.IsDestroyed || !ReferenceEquals(pawn, token.Pawn))
            return "当前角色已经变化，请重新锁定。";

        string map = "";
        int level = -1;
        int mapId = -1;
        try { map = GameState.CurrentMapName ?? ""; level = GameState.CurrentLevelId; mapId = ScanLockIdentity.ResolveMap(map,level); }
        catch { return "地图身份无法读取。"; }
        if (string.IsNullOrWhiteSpace(map) || mapId <= 0 || level <= 0 || !string.Equals(map, token.MapName, StringComparison.Ordinal) || level != token.LevelId || mapId != token.MapId)
            return "当前世界或地图已经变化，请重新锁定。";
        return null;
    }
}
