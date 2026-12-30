using System;
using System.Collections.Generic;
using System.Reflection;
using b1;
using b1.UI;
using B1UI;
using B1UI.GSUI;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;
using static WkAccess.Exploration.WorldTargetReaderData;

namespace WkAccess.Exploration;

internal sealed partial class RegionReader
{
    // The descriptor classes are in the game's embedded GSE.ProtobufDB.
    private static readonly MethodInfo? PointDesc = typeof(BGW_GameDB).GetMethod("GetRebirthPointDesc", new[] { typeof(int) });
    private static readonly MethodInfo? AreaDesc = typeof(BGW_GameDB).GetMethod("GetRebirthAreaDesc", new[] { typeof(int) });
    private static readonly FieldInfo? ShrineStore = typeof(UIShrineMain).GetField("ShrineDStore", Private);

    internal static TravelPoint? Point(int id)
    {
        if (id <= 0) return null;
        object? desc = PointDesc?.Invoke(null, new object[] { id });
        if (Value(desc, "ID") is not int key || key != id || Value(desc, "MapID") is not int map ||
            Value(desc, "GroupMapID") is not int group || Value(desc, "GroupAreaID") is not int area) return null;
        string name = Word(Value(desc, "Name") as string);
        if (name.Length == 0) return null;
        string areaName = area > 0 ? Word(Value(AreaDesc?.Invoke(null, new object[] { area }), "Name") as string) : "";
        string mapName = group > 0 ? Word(BGUFuncLibMap.GetRebirthGroupNameById(group)) : "";
        return new TravelPoint(id, map, group, name, TerrainEvidence.PlaceTitle(map, mapName), TerrainEvidence.PlaceTitle(map, areaName));
    }

    internal static int? CurrentShrine(UIShrineMain shrine) =>
        (ShrineStore?.GetValue(shrine) as DSShrine)?.PlayerCurShrineId.Value;

    private static DS_IBPC_RebirthPointData? Points() =>
        B1GSUIActorMgr.Get(GSG.Context)?.GetBattleData<DS_IBPC_RebirthPointData>(B1ActorTag.PlayerController);

    // Match UIShrineMain's registered functions and its extra gate at the starting shrine.
    internal static bool? TeleportEnabled(int current)
    {
        var role = GSG.GamePlayer?.RoleData?.RoleCs;
        if (role?.Interaction?.InteractionFuncList == null) return null;
        if (current == 1002)
        {
            if (role.Task?.QuestList == null) return null;
            bool unlocked = false;
            foreach (var stage in role.Task.QuestList)
                if (stage.Id == 20103 && (int)stage.Stage == 2) { unlocked = true; break; }
            if (!unlocked) return false;
        }
        foreach (int id in role.Interaction.InteractionFuncList)
        {
            if (id >= 1000) continue;
            var desc = GameDBRuntime.GetInteractionFuncDesc(id);
            if (desc != null && (int)desc.MenuBtnActionType == 6) return true;
        }
        return false;
    }

    // null means unknown. An empty native list is meaningful only if its backing data was present.
    internal IReadOnlyList<TravelPoint>? ReadDestinations()
    {
        if (_disposed || !FThreading.IsInGameThread()) return null;
        try
        {
            if (!InWorld() || Points() is not { } points) return null;
            int current = 0;
            if (Page(EnPageID.ShrineMain) is UIShrineMain shrine)
            {
                current = CurrentShrine(shrine) ?? 0;
                if (current <= 0) return null;
            }
            bool? enabled = TeleportEnabled(current);
            if (enabled == null) return null;
            if (enabled == false) return Array.Empty<TravelPoint>();
            points.GetActivedRebirthPoints(out var active);
            points.GetBlockedRebirthPoints(out var blocked);
            if (active == null || blocked == null) return null;
            var result = new List<TravelPoint>();
            foreach (int id in GSEUtil.GetCanTeleportRebirthPointList(GSG.Context))
            {
                if (id == current) continue;
                var point = Point(id);
                if (point == null || point.MapId <= 0 || point.GroupMapId <= 0 || point.AreaName.Length == 0 ||
                    !BGUFuncLibMap.IsValidLevelId(point.GroupMapId)) return null;
                result.Add(point);
            }
            return result;
        }
        catch (Exception error)
        {
            _errors.Fault("area.destinations", error);
            return null;
        }
    }
}
