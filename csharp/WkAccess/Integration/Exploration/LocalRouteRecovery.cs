using System;
using b1;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using WkAccess.Core.Settings;
using WkAccess.Core.Input;

namespace WkAccess.Exploration;

internal sealed partial class ExplorationSession
{
    private LocalRouteIdentity? _trackedLocal, _waitingLocal;
    private NativeWalkQuery? _oldQuery;
    private RouteFollower? _oldPath;
    private long _resolveAt, _oldQueryAt;
    private bool _atLastStand, _failCue;

    internal bool TrackingGuid(string guid) =>
        guid.Length > 0 && (_waitingLocal ?? _trackedLocal)?.Guid == guid;

    private LocalRouteIdentity? CaptureLocal(NearbyTarget target)
    {
        try
        {
            if (StationSearch.Map <= 0 || !ShrineJourney.Identity(out string save, out int cycle) ||
                !_world.TryGetActor(target.Id, out var actor) || actor == null) return null;
            string guid = BGU_DataUtil.GetActorGuid(actor);
            if (string.IsNullOrWhiteSpace(guid) ||
                !ReferenceEquals(BGU_DataUtil.GetActorByGuid(_world.Pawn, guid), actor)) return null;
            return new LocalRouteIdentity(target.Id, StationSearch.Map, guid, target.Name, target.Kind, save, cycle);
        }
        catch (Exception error) { _errors.Fault("route.capture", error); return null; }
    }

    private void ForgetOldPath()
    {
        _oldPath = null;
        _oldQuery = null;
        _oldQueryAt = 0;
        _guide.Suspend();
    }

    private void ResumeLocal(LocalRouteIdentity last, long now, RouteOptions choices)
    {
        if (_world.Pawn is not { IsDestroyed: false } pawn || last.Id.Scene != Targets.Scene ||
            StationSearch.Map != last.Map || BGUFunctionLibraryCS.BGUIsUnitDead(pawn))
        {
            Stop();
            return;
        }
        // There is no per-GUID streaming notification. Resolve only this pending GUID.
        if (now >= _resolveAt)
        {
            _resolveAt = now + 1000;
            if (!ShrineJourney.Identity(out string save, out int cycle) ||
                !last.InWorld(Targets.Scene, StationSearch.Map, save, cycle)) { Stop(); return; }
            var actor = BGU_DataUtil.GetActorByGuid(pawn, last.Guid);
            if (actor is { IsDestroyed: false } && !actor.IsActorBeingDestroyed() &&
                ReferenceEquals(actor.World, pawn.World) && !actor.Hidden)
            {
                if (actor is BGUCharacterCS unit && BGUFunctionLibraryCS.BGUIsUnitDead(unit))
                { Stop(); Say("route.lost"); return; }
                var target = _world.Observe(actor, registeredStation: true);
                if (target != null && last.Matches(target.Id, BGU_DataUtil.GetActorGuid(actor), target.Kind))
                {
                    Stop();
                    if (global::WkAccess.BM.Navigation.NavMenu.RestoreRouteOwner(actor, last.Guid) && StartWalking(target))
                        Say("route.recovered", target.Name);
                    else Say("route.lost");
                    return;
                }
                if (target != null || BGU_DataUtil.GetReadOnlyData<BUC_CollectionData>(actor)?.BeCollected == true)
                { Stop(); Say("route.lost"); return; }
            }
        }
        if (_atLastStand || last.Stand is not WorldPoint stand) return;
        if (!NativeWalkQuery.TryPlayerGround(out var feet)) { ForgetOldPath(); return; }
        if (feet.DistanceTo(stand) <= .6)
        {
            _atLastStand = true;
            ForgetOldPath();
            Say("route.lastStand", last.Name);
            return;
        }
        // Revalidate the entire route to the last verified *floor*. No actor proxy, movement,
        // arrival, inventory request, camera control or teleport can result from this path.
        if (_oldPath == null)
        {
            if (now < _oldQueryAt) return;
            _oldQuery ??= new NativeWalkQuery(null, stand, 0, _errors, _map, true);
            if (!_oldQuery.Step(10)) return;
            var result = RoutePlanner.Native(now, _oldQuery.Candidates, _oldQuery.Survey);
            _oldQuery = null;
            _oldQueryAt = now + 1200;
            if (result.Distance.State != RouteState.Reachable || result.HasRisk) return;
            _oldPath = new RouteFollower(result);
        }
        var follower = _oldPath;
        if (follower.Update(feet, false, true, now, NativeWalkQuery.CheckAhead) != RouteProgress.OnRoute ||
            follower.NextSample is not WorldPoint step)
        {
            _guide.Suspend();
            _oldPath = null;
            _oldQueryAt = now + 1000;
            return;
        }
        _guide.Follow(feet, step, follower.Grade, Yaw, choices.Enabled("route.sonar"));
        if (follower.Cue is RouteCue.Left or RouteCue.Right)
            _guide.Turn(_reader.Labels?["route.cue." + follower.Cue]);
        else if (!follower.ApproachingTurn) _guide.Turn(null);
    }
}
