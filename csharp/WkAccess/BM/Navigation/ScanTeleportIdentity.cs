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
        HasInteractData = hasInteractData;
        HasInteractiveUnitId = hasInteractiveUnitId;
        InteractiveUnitId = interactiveUnitId;
        World = world;
        Pawn = pawn;
        MapName = mapName ?? "";
        LevelId = levelId;
        MapId = mapId;
    }

    /// <summary>装锁时取本地事实。读取失败保存为缺失，不回查、不猜来源，也不拿之后的事件补写。</summary>
    internal static ScanLockIdentity? Capture(ScanLockOrigin origin, string name, AActor? actor)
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
        try { mapId = AreasData.MapIdFromMapName(map); } catch { }
        try { world = WkUtils.GetWorld(); } catch { }
        try { pawn = WkUtils.GetControlledPawn(); } catch { }
        // 纯坐标点沿用旧流程。实体锁即使暂时读不到世界或角色，也要保留扫描来源，
        // 由传送前的 Validate 拒绝这把无法核对的锁，不能当作概览锁放行。
        if (actor == null) return null;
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

    /// <summary>
    /// 只有地图 + 交互编号 + 当次主动扫描来源三项同时成立才是两个背部例外。
    /// 名称、坐标、Boss 资源编号、偏移、整图或物件类都不参与。
    /// </summary>
    internal bool IsVerifiedBackException(out string label)
    {
        label = "";
        if (!HasInteractiveUnitId) return false;
        if (MapId == 25 && Origin == ScanLockOrigin.Interact && InteractiveUnitId == 2888)
        {
            label = "独角仙取珠点（地图25/交互物2888）";
            return true;
        }
        if (MapId == 98 && (Origin == ScanLockOrigin.Enemy || Origin == ScanLockOrigin.Interact)
            && InteractiveUnitId == 9809)
        {
            label = "蟋蟀击杀点（地图98/怪物或交互物9809）";
            return true;
        }
        return false;
    }

    internal static bool IsKnownBackMapId(int mapId) => mapId == 25 || mapId == 98;
}
