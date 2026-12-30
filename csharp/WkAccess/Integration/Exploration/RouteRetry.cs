using WkAccess.Core.Navigation;

namespace WkAccess.Core.Exploration;

// Only an active route owns this state. No timer, scan or actor reference.
internal struct RouteRetry
{
    private NearbyId? _goal;
    private long _since;
    private WorldPoint? _failedAt;
    private bool _failed, _wasUsable;

    internal void Started(NearbyId goal, long now)
    {
        this = default;
        _goal = goal;
        _since = now;
    }

    internal void Failed(long now, WorldPoint? player, bool usable)
    {
        _failed = true;
        _since = now;
        _failedAt = player;
        _wasUsable = usable;
    }

    internal void Selected(NearbyId goal)
    {
        if (_failed && _goal == goal) this = default;
    }

    internal readonly bool Ready(NearbyId goal, long now, WorldPoint? player, bool usable)
    {
        if (_goal != goal || now < _since) return true;
        long elapsed = now - _since;
        // Moving beyond the old query origin or an adjacent segment isn't a path
        // failure. Bound rapid restarts from the START of the previous query.
        if (!_failed) return elapsed >= 100;
        // A real interaction edge may wake one new query. The native selection,
        // level, support, range, cone and line of sight still have to pass.
        if (usable && !_wasUsable) return true;
        if (elapsed >= 900) return true;
        return elapsed >= 300 && _failedAt is WorldPoint from && from.Valid &&
            player is WorldPoint at && at.Valid && from.HorizontalTo(at) >= .5;
    }
}
