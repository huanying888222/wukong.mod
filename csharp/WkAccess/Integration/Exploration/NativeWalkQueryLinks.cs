using System;
using UnrealEngine.NavigationSystem;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;

namespace WkAccess.Exploration;

internal sealed partial class NativeWalkQuery
{
    private sealed partial class Body : IGuideFloor
    {
        private string _reason = "";
        private WalkBlock _obstruction;
        public string Reason => _reason;
        public WalkBlock Obstruction => _obstruction;
        public bool Clear(WorldPoint next) => CheckAhead(this, next, out _, out _reason, out _obstruction);

        private bool CanLink() => FThreading.IsInGameThread() && !World.IsDestroyed && !Player.IsDestroyed &&
            !UNavigationSystemV1.IsNavigationBeingBuiltOrLocked(World);

        public WorldPoint? Reconnect(WorldPoint next) => next.Valid && CanLink() &&
            TryWalkLink(this, Start, next, RouteFollower.SearchDrift, 24, out _, out var link) ? link : null;

        // Both legs must pass. The second sweep starts at the measured corner.
        public bool CheckBend(WorldPoint via, WorldPoint next) =>
            via.Valid && next.Valid && CanLink() &&
            TryWalkLink(this, Start, via, RouteFollower.LiveReach, 8, out var corner, out _) &&
            TryWalkLink(this, corner, next, RouteFollower.LiveReach, 8, out _, out _);
    }

    // Both the long manual rejoin and each short leg of a bend require the
    // whole connection. A partial result must not expose a steering point.
    private static bool TryWalkLink(Body b, Pose source, WorldPoint next, double limitMetres, int maxSamples,
        out Pose reached, out WorldPoint? link)
    {
        reached = default;
        link = null;
        var start = source.Floor;
        var end = new FVector(next.X * 100, next.Y * 100, next.Z * 100);
        double length = FVector.Dist(start, end);
        double count = Math.Ceiling(length / Math.Min(40, Math.Min(b.Radius, b.Step)));
        if (!(length > 0 && length <= limitMetres * 100 && count >= 1 && count <= maxSamples) ||
            !b.NavClear(start, end)) return false;
        var prior = source;
        WorldPoint? shortStep = null;
        for (int i = 1; i <= count; ++i)
        {
            if (!b.TrySafeStep(prior, start + (end - start) * (i / count), out var pose, true) ||
                UnsafeFloor(pose.Site) ||
                !WalkSimulation.AcceptsStep(Metres(prior.Floor), Metres(pose.Floor), Passage.Walk)) return false;
            if (FVector.Dist(start, pose.Floor) <= 90) shortStep = Metres(pose.Floor);
            prior = pose;
        }
        if (!(FVector.Dist(prior.Floor, end) <= Drift)) return false;
        reached = prior;
        link = shortStep;
        return true;
    }
}
