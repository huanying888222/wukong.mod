using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using WkAccess.Core.Settings;

namespace WkAccess.Exploration;

internal sealed partial class ExplorationSession
{
    // Entering interaction range can invalidate a follower or happen while
    // coasting with the old path already withdrawn.
    private bool TryFinishInteraction()
    {
        if (_route is not { } route || _journey.Phase == ShrinePhase.Approach ||
            Targets.InteractionArrivalCandidate is not { } target ||
            _world.Player is not WorldPoint player ||
            _world.Pawn is not { IsDestroyed: false } pawn) return false;
        if (!_query.Tracks(target) && !(_repair.Waiting && _walkRoute == route &&
            _walkScene == Targets.Scene && _walkGoal == target.Id && _walkEvents is { IsDestroyed:false } &&
            ReferenceEquals(_walkEvents,b1.BUS_EventCollectionCS.Get(pawn)))) return false;
        var objective = _objective;
        if (!_world.TryGetActor(target.Id, out var actor) || actor == null ||
            !_world.IsCurrentInteraction(actor, target) || target.InteractionMetres is not double range ||
            (objective != null && !MatchesObjective(objective, actor))) return false;

        // One initialization step only. A single point means the *current* floor
        // passed the same level, sight, angle, range and selection checks as a route
        // of zero length. Never use a proposed seat or continue a new search here.
        var stand = new NativeWalkQuery(actor, target.Position, range, _errors);
        if (!stand.Step(1) || stand.Candidates.Count != 1 || stand.Candidates[0].Length != 1 ||
            NativeWalkQuery.ProbeAhead(pawn, true) is { Kind: AheadKind.Drop or AheadKind.MissingSupport } ||
            !CanReadWorld || _route != route || _objective != objective || _world.Pawn != pawn ||
            Targets.InteractionArrivalCandidate != target) return false;
        FinishArrival(route, target, false, player);
        return true;
    }

    private void FinishArrival(object route, NearbyTarget target, bool enemy, WorldPoint player)
    {
        // A departure is never the final goal. Wait for the native interaction observer.
        if (_journey.Phase == ShrinePhase.Approach)
        {
            StopWalk();
            _guide.Suspend();
            _camera.Tick(route, player, null, 0, false);
            return;
        }
        bool anchor = _stationAnchor;
        var objective = _objective;
        Stop(arrived: true);
        ArriveLeg(objective, target, anchor, enemy);
        if (_segments == null) global::WkAccess.Integration.Journey.Arrival(target.Name, enemy);
        Sound(VolumeGroup.Arrival);
        global::WkAccess.A11y.A11yLog.Info($"[路线抵达] {target.Name}，类型={target.Kind}，分段={_segments != null}");
    }
}
