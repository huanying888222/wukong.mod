using System;
using System.Collections.Generic;
using System.Reflection;
using b1;
using b1.Plugins.GSInput;
using B1UI;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;
using WkAccess.Core.Interface;
using WkAccess.Core.Navigation;
using WkAccess.Core.Runtime;
using WkAccess.Speech;
using static WkAccess.Exploration.WorldTargetReaderData;

namespace WkAccess.Exploration;

internal sealed class TerrainReader : IDisposable
{
    private static readonly MethodInfo? Region = typeof(BGW_GameDB).GetMethod("GetRebirthAreaDesc", new[] { typeof(int) });
    private static readonly MethodInfo? MapLayer = typeof(BPC_MapAreaData).GetMethod("TryGetMapLayer",
        BindingFlags.NonPublic | BindingFlags.Instance, null,
        new[] { typeof(int), typeof(float), typeof(int).MakeByRefType() }, null);
    private readonly RouteContext _reader;
    private readonly RuntimeDiagnostics _errors;
    private readonly WorldTargetReader _world;
    private readonly ReadRequests _reads = new();
    private BUS_GSEventCollection? _events;
    private TerrainState? _state;
    private TerrainSurvey? _survey;
    private AheadAlerts? _ahead;
    private long _nextAhead;
    private long _motionTraceScene = long.MinValue;
    private long _scene;
    private bool _disposed;

    public TerrainReader(RouteContext reader, RuntimeDiagnostics errors, WorldTargetReader world) =>
        (_reader, _errors, _world) = (reader, errors, world);

    private APawn? Current()
    {
        if (_world.Targets.Scene != _scene)
        {
            Clear();
            _scene = _world.Targets.Scene;
        }
        if (!_reader.Ready || _reader.Labels is not { } labels || _world.Pawn is not { IsDestroyed: false } pawn ||
            pawn.IsActorBeingDestroyed() || _world.Controller is not { IsDestroyed: false } controller ||
            !ReferenceEquals(controller.GetControlledPawn(), pawn) || GSG.Context == null || !GSG.IsPlayerReady() ||
            !UGSE_InputFuncLib.IsAppActive() || UGameplayStatics.IsGamePaused(pawn) ||
            BGUFunctionLibraryCS.BGUIsUnitDead(pawn)) return null;
        _state ??= new TerrainState(labels, _reader.Post);
        return pawn;
    }

    private static int Level(AActor actor)
    {
        int level = BGUFuncLibMap.GetCurLevelId(actor);
        if (level <= 0) return 0;
        string path = BGUFuncLibMap.GetLevelPathById(level);
        return !string.IsNullOrEmpty(path) && string.Equals(path, UGameplayStatics.GetCurrentLevelName(actor, true),
            StringComparison.OrdinalIgnoreCase) ? level : 0;
    }

    // Use the current map layer and pixel, including the layered maps with repeated area numbers.
    private int Area(APawn pawn, int level, out string localName, out int? layer)
    {
        localName = "";
        layer = null;
        if (level <= 0 || _world.Controller?.PlayerState is not { IsDestroyed: false } state) return 0;
        var mapData = BGU_DataUtil.GetReadOnlyData<BPC_MapAreaData>(state);
        if (mapData == null || !mapData.TryGetMapAreaInfoByPlayer(pawn, out var where) ||
            where.LevelId != level || where.AreaId <= 0) return 0;
        int region = MatchArea(where, out localName, out _);
        if (region > 0 && where.IsSupportMapLayer) layer = where.MapLayer;
        return region;
    }

    private static int MatchArea(BPC_MapAreaData.FFindMapAreaConfigParam where, out string localName, out int rowId)
    {
        localName = "";
        rowId = 0;
        int? region = null;
        foreach (var row in GameDBRuntime.GetTBMapAreaConfigDesc().List)
        {
            if (!where.IsMatch(row)) continue;
            rowId = region.HasValue ? 0 : row.Id;
            if (region.HasValue && region != row.RebirthPointAreaId) { localName = ""; return 0; }
            localName = region.HasValue && localName != row.AreaName ? "" : row.AreaName;
            region = row.RebirthPointAreaId;
        }
        return region ?? 0;
    }

    private static string RegionName(int id) =>
        id > 0 ? Word(Value(Region?.Invoke(null, new object[] { id }), "Name") as string) : "";

    // The actor can be on another floor than the player. Use the same layer resolver
    // as TryGetMapAreaInfoByPlayer with the target's own height in UE centimetres.
    internal static string TargetArea(APlayerController controller, AActor actor, int map, out int rowId)
    {
        rowId = 0;
        if (!FThreading.IsInGameThread() || controller.IsDestroyed || map <= 0 || actor.IsDestroyed ||
            actor.IsActorBeingDestroyed() || !ReferenceEquals(controller.World, actor.World) || Level(actor) != map ||
            controller.PlayerState is not { IsDestroyed: false } state || MapLayer == null ||
            BGU_DataUtil.GetReadOnlyData<BPC_MapAreaData>(state) is not { } data ||
            !data.TryGetAreaId(actor, out int areaId) || areaId <= 0) return "";
        var position = actor.BGUGetActorLocation();
        if (position.ContainsNaN()) return "";
        object[] args = { map, (float)position.Z, 0 };
        var where = new BPC_MapAreaData.FFindMapAreaConfigParam { LevelId = map, AreaId = areaId };
        where.IsSupportMapLayer = MapLayer.Invoke(data, args) is true;
        where.MapLayer = (int)args[2];
        int region = MatchArea(where, out var local, out rowId);
        if (rowId <= 0 || region <= 0) return "";
        return TerrainEvidence.TargetArea(rowId, TerrainEvidence.MapTitle(map, FocusReader.Plain(BGUFuncLibMap.GetMapName(actor))),
            TerrainEvidence.PlaceTitle(map, Word(local)), TerrainEvidence.PlaceTitle(map, RegionName(region)));
    }

    private static WorldPoint Origin(APawn pawn)
    {
        var point = pawn.GetActorLocation();
        return WorldPoint.FromCentimetres(point.X, point.Y, point.Z);
    }

    public void Tick(long now, bool guiding = false)
    {
        if (_disposed || !FThreading.IsInGameThread()) return;
        if (_scene != _world.Targets.Scene) { Clear(); _scene = _world.Targets.Scene; }
        // Guidance has a separate safety check on the exact movement frame. Surface
        // change events must never enqueue a second check or reset its cadence.
        bool warn = !guiding && _reader.Choices is { } options && options.Enabled("scan.ahead");
        if (!warn) { _ahead?.Clear(); _nextAhead = 0; }
        bool checkAhead = warn && now >= _nextAhead;
        if (checkAhead) _nextAhead = now + ReadRequests.BackgroundInterval;
        try
        {
            // Forced updates are discrete. Walking across materials is a continuous
            // movement-system result with no corresponding per-contact notification.
            bool auto = _reads.Take(now, active: true, allowFallback: true);
            if (!auto && !checkAhead && _survey == null) return;
            if (Current() is not { } pawn) { _survey = null; _state?.Pause(); _ahead?.Clear(); return; }
            if (_survey != null && _reader.Labels is { } text) Advance(pawn, text);
            if (!auto && !checkAhead) return;
            if (auto && _events == null && BUS_EventCollectionCS.Get(pawn) is { } events)
            {
                _events = events;
                events.Evt_ForceUpdateSurfaceType += _reads.Request;
            }
            bool probe = checkAhead && _world.Controller is { } controller && RegionReader.CanAct(controller, pawn);
            if (checkAhead && !probe) _ahead?.Clear();
            if (!auto && !probe) return;
            bool trace = probe && _motionTraceScene != _scene && pawn.GetVelocity().Size2D() > 15;
            if (trace)
            {
                _motionTraceScene = _scene;
                global::WkAccess.A11y.A11yLog.Info("[移动复核] 首次移动，开始读取地面与前方支撑");
            }
            var support = NativeWalkQuery.InspectContact(pawn, auto, probe,
                out var site, out var material, out var grade, out var ahead);
            if (trace) global::WkAccess.A11y.A11yLog.Info($"[移动复核] 首次读取返回，地面={support.HasValue}，前方={ahead.Kind}");
            if (probe && _reader.Labels is { } labels)
            {
                _ahead ??= new AheadAlerts(labels, _reader.Post);
                _ahead.Observe(ahead, now);
            }
            if (!auto) return;
            if (support is WorldPoint ground)
            {
                int level = BGUFuncLibMap.GetCurLevelId(pawn);
                if (TerrainEvidence.NearSample(level, ground) && Level(pawn) == level)
                    site = LocalSite(level, Area(pawn, level, out _, out _), ground, site);
                site = TerrainEvidence.AutomaticSite(site, material, grade);
            }
            _state?.Observe(site, now);
        }
        catch (Exception error)
        {
            bool requested = _survey != null;
            _survey = null;
            _state?.Pause();
            _ahead?.Clear();
            _errors.Fault("terrain.tick", error);
            if (requested && _reader.Labels is { } text) _state?.Query(text["terrain.noSurroundings"]);
        }
#if DEBUG
        finally { _reads.FinishRead(); }
#endif
    }

    public bool QueryAhead()
    {
        if (_disposed || !FThreading.IsInGameThread() || _reader.Labels is not { } text) return false;
        try
        {
            if (Current() is not { } pawn || _state == null) return false;
            _survey = null;
            var reading = _world.Controller is { } controller && RegionReader.CanAct(controller, pawn)
                ? NativeWalkQuery.ProbeAhead(pawn, moving: false) : default;
            return _state.Query(reading.Describe(text));
        }
        catch (Exception error)
        {
            _errors.Fault("terrain.ahead", error);
            return _state?.Query(text["ahead.unknown"]) == true;
        }
    }

    private static TerrainSite LocalSite(int level, int region, WorldPoint? support, TerrainSite structure)
    {
        var site = TerrainEvidence.Identify(level, region, support);
        return site != TerrainSite.None ? site : structure;
    }

    public bool Query(bool detailed = false, bool facing = false)
    {
        if (_disposed || !FThreading.IsInGameThread()) return false;
        try
        {
            if (Current() is not { } pawn || _state == null || _reader.Labels is not { } text) return false;
            _survey = null;
            int level = Level(pawn);
            int region = Area(pawn, level, out var local, out var layer);
            var support = NativeWalkQuery.InspectFloor(pawn, out var structure, out var material, out var grade, requested: true);
            var site = LocalSite(level, region, support, structure);
            if (site == TerrainSite.None && material == TerrainSite.None) site = grade;
            string area = RegionName(region);
            if (area.Length == 0 && level > 0 && ShrineJourney.Stand() is { } point && point.MapId == level)
                area = point.AreaName;
            string map = level > 0 ? TerrainEvidence.MapTitle(level, FocusReader.Plain(BGUFuncLibMap.GetMapName(pawn))) : "";
            double? yaw = facing ? pawn.GetActorRotation().Yaw : null;
            return _state.Query(TerrainEvidence.Location(text, site, TerrainEvidence.PlaceTitle(level, area), map, detailed ? Origin(pawn) : null,
                TerrainEvidence.PlaceTitle(level, Word(local)), layer, detailed || site == TerrainSite.None ? material : TerrainSite.None, grade, yaw));
        }
        catch (Exception error)
        {
            _errors.Fault("terrain.query", error);
            return _reader.Labels is { } labels && _state?.Query(labels["terrain.noPosition"]) == true;
        }
    }

    public bool Surroundings()
    {
        if (_disposed || !FThreading.IsInGameThread() || _reader.Labels is not { } text) return false;
        try
        {
            _survey = null;
            if (Current() is not { } pawn || _state == null) return false;
            _state.CancelQuery();
            double yaw = pawn.GetActorRotation().Yaw;
            if (double.IsNaN(yaw) || double.IsInfinity(yaw) || !NativeWalkQuery.TryPlayerGround(out var feet))
                return _state.Query(text["terrain.noSurroundings"]);
            _survey = new TerrainSurvey(feet, yaw);
            return true;
        }
        catch (Exception error)
        {
            _errors.Fault("terrain.surroundings", error);
            return _state?.Query(text["terrain.noSurroundings"]) == true;
        }
    }

    private void Advance(APawn pawn, IReadOnlyDictionary<string, string> text)
    {
        var survey = _survey!;
        int level = 0, region = 0;
        if (survey.Read == 0)
        {
            try
            {
                level = Level(pawn);
                if (level > 0) region = Area(pawn, level, out _, out _);
            }
            catch (Exception error) { _errors.Fault("terrain.area", error); }
        }
        if (!NativeWalkQuery.SurveyAround(pawn, survey, text, level, region))
        {
            // A missing collision profile must not erase valid, visible interactables.
            survey = new TerrainSurvey(survey.Origin, survey.Bearing);
            while (!survey.Done) survey.Add(TerrainRoad.Unknown);
        }
        if (!survey.Done) return;
        _survey = null;
        if (!NativeWalkQuery.TryPlayerGround(out var feet))
        {
            _state?.Query(text["terrain.noSurroundings"]);
            return;
        }
        if (!survey.Current(feet)) { _state?.Query(text["terrain.moved"]); return; }
        try { Landmarks(pawn, survey, text); }
        catch (Exception error) { _errors.Fault("terrain.landmarks", error); }
        _state?.Query(survey.Describe(text, feet, pawn.GetActorRotation().Yaw));
    }

    // Read native in-range interactables and visible registered shrines on explicit
    // request. Do not restart target scans, change the selection or disclose hidden gates.
    private void Landmarks(APawn pawn, TerrainSurvey survey, IReadOnlyDictionary<string, string> text)
    {
        if (_world.Controller is not { IsDestroyed: false } controller) return;
        int level = Level(pawn);
        var exit = MapPassage.FromInside(level)?.Exit;
        if (_world.ReadSelection() is { } selection)
        {
            foreach (var entry in selection.InteractiveActors)
            {
                if (entry?.Actor() is not { } actor || !Visible(actor, out var point) ||
                    !Describe(actor, pawn, text, out _, out var kind, out string name, out _, out bool available, out _, out _) ||
                    !available || kind is not (NearbyKind.Mechanism or NearbyKind.Meditation or NearbyKind.Npc or NearbyKind.Shrine))
                    continue;
                if (exit != null && exit.Accepts(level, BGU_DataUtil.GetActorGuid(actor)) &&
                    BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(actor)?.InteractiveUnitID == exit.InteractionId)
                    name = text["terrain.exit"];
                survey.Landmark(name, point);
            }
        }
        var data = BGU_DataUtil.GetUnPersistentReadOnlyData<BPC_RebirthPointData>(controller);
        if (data?.ActivedRebirthPointList == null) return;
        data.GetActivedRebirthPoints(out var active);
        foreach (int id in active)
            if (data.RegisteredRebirthPointIDActorMap.TryGetValue(id, out var actor) &&
                Visible(actor, out var point) && ReferenceEquals(StationSearch.Registered(_world, id), actor) &&
                RegionReader.Point(id) is { } shrine && shrine.MapId == level)
                survey.Landmark(shrine.Name, point);

        bool Visible(AActor actor, out WorldPoint point)
        {
            point = default;
            if (actor == null || actor.IsDestroyed || actor.IsActorBeingDestroyed() || actor.Hidden ||
                !ReferenceEquals(actor.World, pawn.World)) return false;
            var position = actor.GetActorLocation();
            point = WorldPoint.FromCentimetres(position.X, position.Y, position.Z);
            return point.Valid && survey.Origin.DistanceTo(point) <= 15 &&
                controller.LineOfSightTo(actor, pawn.GetActorLocation());
        }
    }

    public void Pause()
    {
        _survey = null;
        if (_events != null) _events.Evt_ForceUpdateSurfaceType -= _reads.Request;
        _events = null;
        _reads.Request();
        _nextAhead = 0;
        _ahead?.Clear();
        _ahead = null;
        _state?.Pause();
    }

    public void Clear()
    {
        Pause();
        _state?.Clear();
        _state = null;
    }

    public void Dispose() { _disposed = true; Clear(); }
}
