using System;
using System.Collections.Generic;
using WkAccess.Core.Navigation;

namespace WkAccess.Core.Exploration;

public enum Passage { Walk, Bridge, Stairs, Fork, Jump, Drop, Slide, Squeeze, Lift, Breakable }

public sealed class RouteResult
{
    public RouteDistance Distance { get; }
    public bool HasRisk { get; }
    public IReadOnlyList<WorldPoint> Points { get; }
    public IReadOnlyList<Passage> Segments { get; }
    internal RouteResult(long revision, double metres, WorldPoint[] native, IReadOnlyList<Passage>? surveyed)
    {
        Distance = RouteDistance.Verified(revision,metres);
        var points = new List<WorldPoint>(native.Length) { native[0] };
        var segments = new List<Passage>(native.Length - 1);
        for (int i=1; i<native.Length; ++i)
        {
            if (native[i-1].DistanceTo(native[i]) == 0) continue;
            points.Add(native[i]);
            var kind = surveyed?[i-1] ?? Passage.Walk;
            HasRisk |= kind >= Passage.Jump;
            segments.Add(kind);
        }
        Points = points.AsReadOnly();
        Segments = segments.AsReadOnly();
    }

    internal RouteResult(long revision)
    {
        Distance = RouteDistance.Unknown(revision);
        Points = Array.Empty<WorldPoint>();
        Segments = Array.Empty<Passage>();
    }
}

// SurfaceMap.Plan proposes connected corridors. Only the live verifier may submit its
// finished, independently supported alternatives here alongside native paths.
public static class RoutePlanner
{
    // Each input is independently checked all the way from projected feet to one valid stand.
    // Do not stitch the head of one path onto the tail of another, even if coordinates coincide.
    public static RouteResult Native(long revision, IEnumerable<WorldPoint[]> verifiedPaths,
        IReadOnlyDictionary<WorldPoint[],List<Passage>>? survey = null)
    {
        // Only allocate the winning polyline. Never transfer terrain between similar looking paths.
        WorldPoint[]? best = null;
        double metres = double.PositiveInfinity;
        int fewestManual = int.MaxValue;
        List<Passage>? selected = null;
        foreach (var points in verifiedPaths)
        {
            if (points.Length == 0 || !points[0].Valid) continue;
            List<Passage>? tags = null;
            if (survey != null && (!survey.TryGetValue(points,out tags) || tags.Count != points.Length-1)) continue;
            int manual = 0;
            double length = 0;
            for (int i=1; i<points.Length; ++i)
            {
                var kind = tags?[i-1] ?? Passage.Walk;
                if (!points[i].Valid || kind is < Passage.Walk or > Passage.Breakable)
                {
                    length = double.PositiveInfinity;
                    break;
                }
                double edge = points[i-1].DistanceTo(points[i]);
                // Collapsing an action marker could turn a manual crossing into a normal step.
                if (edge == 0 && kind != Passage.Walk)
                {
                    length = double.PositiveInfinity;
                    break;
                }
                if (kind >= Passage.Jump && (i == 1 || kind != tags![i-2])) ++manual;
                length += edge;
                if (manual > fewestManual || manual == fewestManual && length >= metres) break;
            }
            if (!WorldPoint.Finite(length) || manual > fewestManual ||
                manual == fewestManual && length >= metres) continue;
            fewestManual = manual;
            best = points;
            selected = tags;
            metres = length;
        }
        return best == null ? new RouteResult(revision)
            : new RouteResult(revision,metres,best,selected);
    }
}
