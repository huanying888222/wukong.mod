using System;
using System.Collections.Generic;
using WkAccess.Core.Interface;
using WkAccess.Core.Navigation;

namespace WkAccess.Core.Exploration;

public enum ShrinePreference { Time, LessWalking, WalkOnly }

// For departures the walk ends at an interaction stand. For destinations it starts at the
// actual arrival stand. Both measurements belong to the same planning revision as Direct.
public readonly struct ShrineLeg
{
    public TravelPoint Point { get; }
    public RouteDistance Walk { get; }
    public bool? Allowed { get; }

    public ShrineLeg(TravelPoint point, RouteDistance walk, bool? allowed = true) =>
        (Point, Walk, Allowed) = (point, walk, allowed);
}

public sealed class ShrineRoute
{
    public RouteDistance Direct { get; }
    public ShrineLeg? Start { get; private set; }
    public ShrineLeg? End { get; private set; }
    public bool NeedsList { get; private set; }
    public bool Restricted { get; private set; }
    public bool RecommendTransfer { get; private set; }
    public double? WalkingMetres { get; private set; }
    public double? Seconds { get; private set; }
    public double? ToLandingSeconds { get; private set; }
    public double? DirectSeconds { get; private set; }

    private ShrineRoute(RouteDistance direct) => Direct = direct;

    internal static bool Same(TravelPoint a, TravelPoint b) => a.MapId == b.MapId && a.Id == b.Id;
    private static bool Valid(TravelPoint? p) => p != null && p.Id > 0 && p.MapId > 0 && p.Name.Length > 0;
    private static bool Finite(double? n) => n is double number && number >= 0 && WorldPoint.Finite(number);

    // transferSeconds includes menu, selection, loading and regaining control. Missing timing
    // for any comparable pair makes the whole comparison use walking distances.
    public static ShrineRoute Compare(RouteDistance direct, IReadOnlyList<ShrineLeg> starts,
        IReadOnlyList<ShrineLeg> ends, IReadOnlyList<TravelPoint>? allowed,
        ShrinePreference preference = ShrinePreference.Time, double? speed = null,
        Func<TravelPoint, TravelPoint, double?>? transferSeconds = null)
    {
        var route = new ShrineRoute(direct);
        if (preference == ShrinePreference.WalkOnly) return route;
        if (allowed?.Count == 0) { route.Restricted = true; return route; }
        var keys = new HashSet<(int map, int id)>();
        if (allowed != null)
            foreach (var p in allowed)
                if (Valid(p)) keys.Add((p.MapId, p.Id));

        bool timed = speed > 0 && Finite(speed) && transferSeconds != null;
        double? directSeconds = timed ? direct.WalkingMetres / speed : null;
        if (direct.WalkingMetres != null && !Finite(directSeconds)) timed = false;
        // To the same landing, all departures have the same unknown onward walk.
        // An estimate to that landing must never be presented as time to the final objective.
        bool timeToLanding = timed && ends.Count == 1;
        ShrineRoute? quickestLanding = null;
        ShrineRoute? shortest = null, fastest = null, partial = null;
        foreach (var start in starts)
        {
            if (start.Allowed == false) { route.Restricted = true; continue; }
            if (start.Walk.Revision != direct.Revision || start.Walk.WalkingMetres is not double first ||
                !Valid(start.Point)) continue;
            if (allowed == null || start.Allowed == null)
            {
                if (partial == null || (partial.NeedsList && first < partial.Start?.Walk.WalkingMetres))
                    partial = new ShrineRoute(direct) { Start = start, NeedsList = true };
                continue;
            }
            foreach (var end in ends)
            {
                if (end.Walk.Revision != direct.Revision || !Valid(end.Point) || Same(start.Point, end.Point) ||
                    end.Walk.State == RouteState.Blocked) continue;
                if (end.Allowed != true || !keys.Contains((end.Point.MapId, end.Point.Id)))
                {
                    if (end.Allowed != null) route.Restricted = true;
                    continue;
                }
                if (end.Walk.WalkingMetres is not double last)
                {
                    if (partial == null || partial.NeedsList || first < partial.Start?.Walk.WalkingMetres)
                        partial = new ShrineRoute(direct) { Start = start, End = end };
                    if (timeToLanding)
                    {
                        var secondsToLand = transferSeconds!(start.Point, end.Point);
                        if (Finite(secondsToLand)) secondsToLand += first / speed;
                        if (!Finite(secondsToLand)) timeToLanding = false;
                        else if (quickestLanding == null || secondsToLand < quickestLanding.ToLandingSeconds)
                            quickestLanding = new ShrineRoute(direct)
                                { Start=start, End=end, ToLandingSeconds=secondsToLand };
                    }
                    continue;
                }
                double metres = first + last;
                if (!Finite(metres)) continue;
                double? seconds = null;
                if (timed)
                {
                    double? delay = transferSeconds!(start.Point, end.Point);
                    if (Finite(delay)) seconds = metres / speed + delay;
                    if (!Finite(seconds)) timed = false;
                }
                if (shortest == null || metres < shortest.WalkingMetres)
                    shortest = new ShrineRoute(direct) { Start = start, End = end, WalkingMetres = metres, Seconds = seconds };
                if (timed && (fastest == null || seconds < fastest.Seconds))
                    fastest = new ShrineRoute(direct) { Start = start, End = end, WalkingMetres = metres, Seconds = seconds };
            }
        }
        bool compareTime = timed && preference == ShrinePreference.Time;
        var best = (compareTime ? fastest : shortest) ??
            (timeToLanding && preference == ShrinePreference.Time ? quickestLanding : null) ?? partial;
        if (best == null) return route;
        best.DirectSeconds = timed ? directSeconds : null;
        if (!timed) best.Seconds = null;
        best.RecommendTransfer = best.WalkingMetres != null && (direct.WalkingMetres == null ||
            (compareTime ? best.Seconds < directSeconds : best.WalkingMetres < direct.WalkingMetres));
        return best;
    }

    public string Describe(IReadOnlyDictionary<string, string> text)
    {
        string walk = Direct.WalkingMetres is double direct ? string.Format(text["shrine.walk"], direct) :
            text[Direct.State == RouteState.Blocked ? "shrine.walk.blocked" : "shrine.walk.unknown"];
        if (Start is not { } start) return FocusReader.Join(walk, Restricted ? text["shrine.restricted"] : null);
        string first = string.Format(text["shrine.first"], start.Walk.WalkingMetres);
        if (NeedsList) return FocusReader.Join(walk, start.Point.Name, first, text["shrine.verify"]);
        string last = End?.Walk.WalkingMetres is double metres ?
            string.Format(text["shrine.last"], metres) : text["shrine.last.unknown"];
        double? saved = Direct.WalkingMetres - WalkingMetres;
        double? time = DirectSeconds - Seconds;
        return FocusReader.Join(walk, start.Point.Name, first, End?.Point.AreaName, End?.Point.Name, last,
            ToLandingSeconds is double eta ? string.Format(text["shrine.toLanding"],eta) : null,
            WalkingMetres == null ? null : string.Format(text["shrine.via"], WalkingMetres),
            saved > 0 ? string.Format(text["shrine.saved"], saved) : null,
            RecommendTransfer && time > 0 ? string.Format(text["shrine.time"], time) : null);
    }
}
