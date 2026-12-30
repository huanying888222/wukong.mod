using System;
using System.Collections.Generic;
using WkAccess.Core.Input;
using WkAccess.Core.Navigation;

namespace WkAccess.Core.Exploration;

[Flags]
public enum WalkHazard
{
    None = 0, PlayerInput = 1, LostFocus = 2, Cancel = 4, Collision = 8, Edge = 16,
    Paused = 32, InCombat = 64, Airborne = 128, Loading = 256, Unknown = 512
}

public enum WalkDecision { Stopped, TurnLeft, TurnRight, Forward, Arrived, Replan }

// One route and one revision per explicit request. Movement is issued only by the game adapter.
public sealed class WalkSimulation
{
    public static WalkDecision Preview(RouteFollower current, WorldPoint feet, double yaw, WalkHazard hazard,
        Func<WorldPoint, bool> clear)
    {
        if (hazard != WalkHazard.None || !current.PlainWalk || current.State != RouteProgress.OnRoute ||
            current.NextSample is not WorldPoint point || !WorldPoint.Finite(yaw) || !feet.Valid ||
            !point.Valid || point.DistanceTo(feet) > 1 || Math.Abs(point.Z - feet.Z) > .35 ||
            feet.BearingTo(point, yaw) is not double turn || !clear(point)) return WalkDecision.Stopped;
        return Direction(turn);
    }

    private static WalkDecision Direction(double turn) => Math.Abs(turn) <= 8 ? WalkDecision.Forward :
        turn < 0 ? WalkDecision.TurnLeft : WalkDecision.TurnRight;
    private RouteFollower? _follower;
    private object? _identity;
    private long _revision, _frame = -1, _progress;
    private double _best, _bestTurn;
    private WorldPoint _last;
    public bool Active => _follower != null;

    // A short navigation rebuild may interrupt an otherwise valid stride.
    // Never reconnect an old movement sample across a long or displaced gap.
    internal bool CanRejoin(long now, WorldPoint feet) => Active && _frame >= 0 &&
        now > _frame && now - _frame <= 100 && feet.Valid && feet.DistanceTo(_last) <= .65;

    // A long search may still produce spoken directions. It must never start moving
    // the character long after the player's request. A pending search only extends
    // the grace period while it belongs to this exact target.
    internal static bool PendingWithinLimit(long elapsed, bool checking) =>
        elapsed >= 0 && elapsed <= (checking ? 15000 : 5000);

    // Shared by the incremental native search and by the control loop. Test every
    // segment, including samples that the follower would skip on the first frame.
    internal static bool Supported(Passage kind) => kind is Passage.Walk or Passage.Bridge or Passage.Stairs;

    internal static bool AcceptsStep(WorldPoint from, WorldPoint next, Passage step)
    {
        if (!Supported(step) || !from.Valid || !next.Valid) return false;
        double height = Math.Abs(next.Z - from.Z);
        // A classified step still needs the native movement limit and support probes this frame.
        double limit = step == Passage.Stairs ? .30 : .25;
        return height <= limit && (step == Passage.Stairs || height <= .05 || height <= .65 * next.DistanceTo(from));
    }

    public static bool Accepts(IReadOnlyList<WorldPoint> points, IReadOnlyList<Passage>? segments)
    {
        if (points.Count < 2 || segments == null || segments.Count != points.Count - 1 || !points[0].Valid) return false;
        for (int i = 0; i < segments.Count; i++)
            if (!AcceptsStep(points[i],points[i + 1],segments[i])) return false;
        return true;
    }

    public bool Start(RouteResult path, object identity)
    {
        Stop();
        if (identity == null || path == null || path.HasRisk || path.Distance.State != RouteState.Reachable ||
            path.Distance.Revision is not long revision || !Accepts(path.Points,path.Segments)) return false;
        _follower = new RouteFollower(path);
        _identity = identity;
        _revision = revision;
        _best = _bestTurn = double.PositiveInfinity;
        _frame = -1;
        _last = path.Points[0];
        return true;
    }

    public WalkDecision Stop() => Finish(WalkDecision.Stopped);

    private WalkDecision Finish(WalkDecision reason)
    {
        _follower = null;
        _identity = null;
        return reason;
    }

    public WalkDecision Sample(object identity, long revision, long now, WorldPoint feet, double facing,
        WalkHazard hazard, bool verifiedArrival, Func<WorldPoint, bool> flatAndClear,
        RouteFollower? guidance = null)
    {
        var follower = _follower;
        if (follower == null || !ReferenceEquals(identity, _identity) || revision != _revision ||
            now < 0 || (_frame >= 0 && (now <= _frame || now - _frame > 200)) ||
            !feet.Valid || !WorldPoint.Finite(facing) || flatAndClear == null ||
            hazard != WalkHazard.None || feet.DistanceTo(_last) > .65) return Stop();
        _frame = now;
        _last = feet;
        int prior = follower.CurrentPoint;
        var status = follower.Update(feet, verifiedArrival, true, now);
        if (status is not (RouteProgress.VerifiedArrival or RouteProgress.OnRoute)) return Finish(WalkDecision.Replan);
        try
        {
            // The speech follower may advance past nearby waypoints. Check every crossed point,
            // including the last one, before reporting a move or accepting arrival.
            int last = follower.CurrentPoint + (status == RouteProgress.OnRoute ? 1 : 0);
            for (int i = prior + 1; i <= last; i++)
            {
                var point = follower.PointAt(i);
                if (point.DistanceTo(feet) > 1 || Math.Abs(point.Z - feet.Z) > .35) return Finish(WalkDecision.Replan);
                if (!flatAndClear(point) || !ReferenceEquals(follower, _follower) || now != _frame) return Stop();
            }
        }
        catch { return Stop(); }
        if (status == RouteProgress.VerifiedArrival) return Finish(WalkDecision.Arrived);
        if (follower.NextSample is not WorldPoint next || follower.Remaining is not double left)
            return Finish(WalkDecision.Replan);
        // Use the same verified bearing as the camera without skipping the independent checks above.
        if (guidance != null)
        {
            if (!guidance.SameStep(follower) || guidance.NextSample is not WorldPoint aim ||
                feet.DistanceTo(aim) > RouteFollower.LiveReach || Math.Abs(aim.Z-feet.Z) > .35)
                return Finish(WalkDecision.Replan);
            next = aim;
        }
        if (feet.BearingTo(next, facing) is not double turn) return Finish(WalkDecision.Replan);
        if (left < _best - .05) { _best = left; _bestTurn = Math.Abs(turn); _progress = now; }
        else if (_bestTurn > 8 && Math.Abs(turn) < _bestTurn - 2)
        {
            // A half-turn can take over one second at the camera's angular speed limit.
            _bestTurn = Math.Abs(turn);
            _progress = now;
        }
        if (now - _progress >= 1000) return Finish(WalkDecision.Replan);
        return Direction(turn);
    }
}

// Bound attempts over the whole command as well as at the same obstruction.
public sealed class WalkRepair
{
    internal static bool CanRetry(bool unsafeStep, WalkBlock block) =>
        !unsafeStep || block is WalkBlock.Capsule or WalkBlock.Riser;

    private WorldPoint _last;
    private WorldPoint? _goal;
    private double _initialRange, _closest, _localRange;
    private int _attempts, _local;
    internal int Attempts => _attempts;
    private long _since, _lastFrame, _quietUntil;
    private long? _preparedAt;
    internal long Elapsed => _lastFrame - _since;
    internal long FilterWait => _quietUntil - _since;
    private WorldPoint? _fixedFeet;
    internal bool Waiting { get; private set; }

    public void Reset()
    {
        _attempts = _local = 0;
        _goal = null;
        _initialRange = _closest = _localRange = 0;
        Waiting = false;
        _preparedAt = null;
        _fixedFeet = null;
    }

    internal void Arm(WorldPoint start, WorldPoint goal)
    {
        Reset();
        if (!start.Valid || !goal.Valid || !WorldPoint.Finite(start.DistanceTo(goal))) return;
        _goal = goal;
        _initialRange = _closest = _localRange = start.DistanceTo(goal);
    }

    internal bool Begin(long now, WorldPoint feet, double filterSeconds, double quietSeconds = 0)
    {
        if (Waiting || now < 0 || !(filterSeconds >= 0 && filterSeconds <= 1) ||
            !WorldPoint.Finite(quietSeconds) || quietSeconds < 0 || !Allow(feet)) return false;
        _since = _lastFrame = now;
        // The game counts this down from the input, not from the obstruction.
        _quietUntil = now + (long)Math.Ceiling(Math.Max(0, filterSeconds - quietSeconds) * 1000);
        _preparedAt = null;
        _fixedFeet = null;
        return Waiting = true;
    }

    // At most one speculative query per recovery. At 15 cm/s the player can
    // move 1.8 cm in 120 ms. A fresh pose check still rejects drift over 2 cm.
    internal bool Prepare(long now, double speed)
    {
        if (!Waiting || now != _lastFrame || _preparedAt.HasValue ||
            !(speed >= 0 && speed <= 15) || now < _quietUntil - 100) return false;
        _preparedAt = now;
        return true;
    }

    internal bool Fresh(long now) => _preparedAt is long at && now >= at && now - at <= 120;

    // A stopped input axis does not mean the capsule has stopped. Never use the old
    // query origin again, even if the actor's XY displacement is very small on a slope.
    internal bool Observe(long now, WorldPoint feet, bool atRest, bool filterCleared = true)
    {
        if (!Waiting || now <= _lastFrame || now - _since > 1800 || !feet.Valid) return false;
        _lastFrame = now;
        if (atRest && filterCleared && now >= _quietUntil && _fixedFeet is WorldPoint last && last.DistanceTo(feet) <= .02)
            Waiting = false;
        _fixedFeet = atRest ? feet : null;
        return true;
    }

    public bool Allow(WorldPoint at)
    {
        if (!at.Valid) return false;
        // The fixed original destination only limits retries. Movement and
        // arrival must still use a fresh route to the live actor. A wandering
        // target or repeated laps cannot buy new retries.
        double range = _goal is WorldPoint goal ? at.DistanceTo(goal) : _closest;
        _closest = Math.Min(range, _closest);
        int limit = 5 + (int)Math.Min(5, Math.Floor((_initialRange - _closest) / 5));
        if (_attempts >= limit) return false;
        if (_attempts == 0 || _last.DistanceTo(at) >= 2 || _localRange - range >= 1)
        {
            _last=at;
            _localRange=_closest;
            _local=0;
        }
        if (_local>=2) return false;
        ++_local;
        ++_attempts;
        return true;
    }
}
