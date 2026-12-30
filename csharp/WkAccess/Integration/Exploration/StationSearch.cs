using System;
using System.Collections.Generic;
using b1;
using B1UI;
using UnrealEngine.Engine;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using WkAccess.Core.Runtime;

namespace WkAccess.Exploration;

// A player-initiated comparison. Work on one registered point at a time, on the game thread.
internal sealed class StationSearch
{
    private readonly WorldTargetReader _world;
    private readonly RuntimeDiagnostics _errors;
    private readonly ShrineSearch _plan;
    private readonly SurfaceMap? _map;
    private readonly Queue<int> _candidates = new();
    private NativeWalkQuery? _walk;
    private TravelPoint? _point;
    private AActor? _actor;
    public StoryRequest Request { get; }
    public TravelPoint Destination { get; }
    public bool Changed { get; private set; }
    public static int Map => BGUFuncLibMap.GetCurLevelId(GSG.Context);

    // Read on menu entry. Activation is evidence for the shrine name only.
    public static IReadOnlyDictionary<int, string>? Discovered()
    {
        if (!GSG.IsPlayerReady()) return null;
        var controller = UGSE_EngineFuncLib.GetFirstLocalPlayerController(GSG.Context);
        if (controller == null || controller.IsDestroyed) return null;
        var data = BGU_DataUtil.GetUnPersistentReadOnlyData<BPC_RebirthPointData>(controller);
        if (data?.ActivedRebirthPointList == null) return null;
        data.GetActivedRebirthPoints(out var active);
        var seen = new Dictionary<int, string>();
        var wanted = new HashSet<(int, int)>();
        foreach (var row in StoryCatalog.Default.Stations)
            if (row.HasAnchor) wanted.Add((row.MapId, row.ShrineId));
        foreach (int id in active)
        {
            if (seen.ContainsKey(id) || RegionReader.Point(id) is not { } point ||
                !wanted.Contains((point.MapId, id))) continue;
            seen[id] = Core.Interface.FocusReader.Join(point.MapName, point.AreaName, point.Name);
        }
        return seen;
    }

    public static AActor? Registered(WorldTargetReader world, int id)
    {
        if (world.Controller is not { IsDestroyed:false } controller) return null;
        var actor = RegisteredSource(controller,id);
        return actor != null && ReferenceEquals(actor.World,world.Pawn?.World) ? actor : null;
    }

    internal static AActor? RegisteredSource(APlayerController controller, int id)
    {
        var data = BGU_DataUtil.GetUnPersistentReadOnlyData<BPC_RebirthPointData>(controller);
        if (data == null || !data.RegisteredRebirthPointIDActorMap.TryGetValue(id, out var actor) ||
            actor == null || actor.IsDestroyed || actor.Hidden || actor.IsActorBeingDestroyed() ||
            !ReferenceEquals(actor.World, controller.World) ||
            !data.RegisteredRebirthPointActorIDMap.TryGetValue(actor, out var reverse) || reverse != id ||
            ShrineJourney.Station(actor)?.Id != id) return null;
        return actor;
    }

    public StationSearch(WorldTargetReader world, RuntimeDiagnostics errors, SurfaceMap? surfaces, StoryRequest request,
        TravelPoint destination, long revision, ShrinePreference preference, IReadOnlyList<TravelPoint>? available)
    {
        _world = world;
        _errors = errors;
        _map = surfaces;
        Request = request;
        Destination = destination;
        int map = Map;
        _plan = new ShrineSearch(revision, world.Targets.Scene, map, world.Player!.Value, destination, preference);
        if (map == destination.MapId) _candidates.Enqueue(destination.Id);
        if (preference == ShrinePreference.WalkOnly || available == null) return;
        var stand = ShrineJourney.Stand();
        foreach (var point in available)
        {
            if (point.MapId != map || point.Id == destination.Id || RegionReader.TeleportEnabled(point.Id) != true)
                continue;
            if (stand?.Id == point.Id && Registered(world, point.Id) != null)
                _plan.Measure(point, RouteDistance.Verified(revision, 0), true);
            else _candidates.Enqueue(point.Id);
        }
    }

    private bool Eligible(TravelPoint point, ShrineJourney journey) =>
        journey.CanRetryFrom(point, Request.Station.Id) && RegionReader.TeleportEnabled(point.Id) == true &&
        Registered(_world, point.Id) != null;

    public bool Step(ShrinePreference preference, ShrineJourney journey)
    {
        if (_world.Player is not WorldPoint player || !_plan.Current(_world.Targets.Scene, Map, player, preference))
            return Changed = true;
        if (_walk == null)
        {
            if (_candidates.Count == 0) return true;
            int id = _candidates.Dequeue();
            // With no timing for the current shrine, all candidates fall back to
            // distance. Another departure cannot improve on standing at the shrine.
            if (id != Destination.Id && _plan.AtDeparture &&
                _plan.CanStopAtDeparture(p => Eligible(p, journey) && ShrineJourney.Stand()?.Id == p.Id &&
                    (preference == ShrinePreference.LessWalking || !journey.MeasuredSeconds(p,Destination).HasValue)))
                return true;
            _actor = Registered(_world, id);
            if (_actor == null || _world.Pawn == null || ShrineJourney.Station(_actor) is not { } point) return false;
            var data = BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(_actor);
            var desc = WorldTargetReaderData.Value(data, "InteractiveUnitCommDesc");
            if (WorldTargetReaderData.Value(desc, "InteractDistance") is not float cm || !(cm > 0)) return false;
            var pos = _actor.GetActorLocation();
            _point = point;
            _walk = new NativeWalkQuery(_actor, WorldPoint.FromCentimetres(pos.X, pos.Y, pos.Z), cm / 100d, _errors, _map);
        }
        if (!_walk.Step(8)) return false;
        if (ReferenceEquals(Registered(_world, _point!.Id), _actor))
        {
            var route = RoutePlanner.Native(_plan.Revision, _walk.Candidates);
            _plan.Measure(_point, route.Distance, ShrineJourney.Stand()?.Id == _point.Id);
        }
        _walk = null;
        _actor = null;
        return _candidates.Count == 0;
    }

    public ShrineRoute Finish(IReadOnlyList<TravelPoint>? allowed, ShrineJourney journey)
    {
        var active = new HashSet<int>();
        if (allowed != null)
            foreach (var p in allowed) if (p.MapId == Map) active.Add(p.Id);
        double? speed = (_world.Pawn as ACharacter)?.CharacterMovement is { IsDestroyed:false } m
            ? m.MaxWalkSpeed / 100d : null;
        return _plan.Compare(allowed, start => active.Contains(start.Id) && Eligible(start, journey),
            currentStand: _plan.AtDeparture ? ShrineJourney.Stand()?.Id : null, speed:speed,
            transferSeconds:journey.MeasuredSeconds);
    }
}
