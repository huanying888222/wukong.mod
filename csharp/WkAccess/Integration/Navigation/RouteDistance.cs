namespace WkAccess.Core.Navigation;

public enum RouteState { Unknown, Blocked, Reachable }

/// <summary>
/// Assign a revision when checking a target, before dispatching work. Only attach a walking
/// distance after both the complete route and the endpoint have been verified.
/// </summary>
public readonly struct RouteDistance
{
    public long? Revision { get; }
    public RouteState State { get; }
    public double? WalkingMetres { get; }

    private RouteDistance(long revision, RouteState state, double? metres = null)
    {
        Revision = revision;
        State = state;
        WalkingMetres = metres;
    }

    public static RouteDistance Unknown(long revision) => new(revision, RouteState.Unknown);
    public static RouteDistance Blocked(long revision) => new(revision, RouteState.Blocked);
    public static RouteDistance Verified(long revision, double metres) =>
        WorldPoint.Finite(metres) && metres >= 0
            ? new RouteDistance(revision, RouteState.Reachable, metres)
            : Unknown(revision);
}
