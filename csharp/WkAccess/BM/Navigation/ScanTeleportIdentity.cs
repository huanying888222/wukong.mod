using WkAccess.A11y;
using WkAccess.A11y.UE;

namespace WkAccess.BM.Navigation;

/// <summary>主动扫描锁的来源；只在装锁时记一次，之后不由浏览指针或共享锁槽反推。</summary>
internal enum ScanLockOrigin
{
    Building,
    Enemy,
    Interact,
}

/// <summary>
/// 一次主动扫描锁的身份租约。世界、角色、来源、地图和交互编号都在装锁时读取并保存；
/// 传送请求只核对这些事实，不跟随 EnvironmentScanner 最新的浏览项。
/// </summary>
internal sealed class ScanLockIdentity
{
    internal readonly ScanLockOrigin Origin;
    internal readonly string Name;
    internal readonly AActor? Actor;
    internal readonly string ActorGuid;
    internal readonly int EnemyResource;
    internal readonly bool HasInteractData;
    internal readonly bool HasInteractiveUnitId;
    internal readonly int InteractiveUnitId;
    internal readonly UWorld? World;
    internal readonly AActor? Pawn;
    internal readonly string MapName;
    internal readonly int LevelId;
    internal readonly int MapId;

    ScanLockIdentity(ScanLockOrigin origin, string name, AActor? actor,
        bool hasInteractData, bool hasInteractiveUnitId, int interactiveUnitId,
        UWorld? world, AActor? pawn, string mapName, int levelId, int mapId)
    {
        Origin = origin;
        Name = name ?? "";
        Actor = actor;
        ActorGuid = "";
        if (actor is { IsDestroyed: false })
        {
            try
            {
                ActorGuid = BGU_DataUtil.GetActorGuid(actor) ?? "";
                if (origin == ScanLockOrigin.Enemy && actor is BGUCharacterCS enemy)
                    EnemyResource = enemy.GetResID();
            }
            catch (Exception ex) { A11yLog.Warning($"[扫描] 身份读取失败: {ex.Message}"); }
        }
        HasInteractData = hasInteractData;
        HasInteractiveUnitId = hasInteractiveUnitId;
        InteractiveUnitId = interactiveUnitId;
        World = world;
        Pawn = pawn;
        MapName = mapName ?? "";
        LevelId = levelId;
        MapId = mapId;
    }

    // Different arenas share the HFM prefix. Only an exact native level can
    // identify the current map. Never substitute a nearby chapter index.
    internal static int ResolveMap(string path, int level)
    {
        if (level <= 0 || string.IsNullOrEmpty(path)) return -1;
        var name = path.Substring(path.LastIndexOf('/') + 1);
        return string.Equals(BGUFuncLibMap.GetLevelPathById(level), name,
            StringComparison.OrdinalIgnoreCase) ? level : -1;
    }

    /// <summary>装锁时取本地事实。读取失败保存为缺失，不回查、不猜来源，也不拿之后的事件补写。</summary>
    internal static ScanLockIdentity Capture(ScanLockOrigin origin, string name, AActor? actor)
    {
        bool hasData = false;
        bool hasId = false;
        int id = 0;
        if (actor != null && !actor.IsDestroyed)
        {
            hasData = TryReadInteractData(actor, out id, out hasId);
        }
        string map = "";
        int level = -1;
        int mapId = -1;
        UWorld? world = null;
        AActor? pawn = null;
        try { map = GameState.CurrentMapName ?? ""; } catch { }
        try { level = GameState.CurrentLevelId; } catch { }
        try { mapId = ResolveMap(map,level); } catch { }
        try { world = WkUtils.GetWorld(); } catch { }
        try { pawn = WkUtils.GetControlledPawn(); } catch { }
        // 来源取决于装锁入口。扫描到的登记坐标也要直传，概览和剧情站点不调用 Capture。
        var token = new ScanLockIdentity(origin, name, actor, hasData, hasId, id, world, pawn, map, level, mapId);
        // 每个主动扫描锁只在这里读一次游戏事实并留一行，不新增轮询；实机可据它核对传送前能否读到编号。
        try
        {
            A11yLog.Info($"[扫描直传] 装锁身份：来源={origin} 地图={map}({mapId}/LevelId={level}) 名称={name} "
                + $"实体={(actor == null ? "无" : "有")} 交互数据={hasData} InteractiveUnitID={(hasId ? id.ToString() : "未读到")} "
                + $"世界={(world == null ? "缺" : "有")} 角色={(pawn == null ? "缺" : "有")}");
        }
        catch { }
        return token;
    }

    /// <summary>BUC_InteractData 是游戏挂在选中对象上的只读组件；InteractiveUnitID 与交互播报同源。</summary>
    internal static bool TryReadInteractData(AActor actor, out int unitId, out bool hasId)
    {
        unitId = 0;
        hasId = false;
        try
        {
            if (actor == null || actor.IsDestroyed) return false;
            var data = BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(actor);
            if (data == null) return false;
            unitId = data.InteractiveUnitID;
            hasId = true;
            return true;
        }
        catch
        {
            unitId = 0;
            hasId = false;
            return false;
        }
    }
}
