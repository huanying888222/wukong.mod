using System;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

internal static class ShrineSearchChecks
{
    public static void Run()
    {
        var origin = new WorldPoint(10, 5, 2);
        var start = new TravelPoint(1003, 10, 10, "前山", "黑风山", "苍狼林");
        var other = new TravelPoint(1002, 10, 10, "林外", "黑风山", "苍狼林");
        var goal = new TravelPoint(3102, 31, 31, "村口", "如意画轴", "六六村");
        var sameName = new TravelPoint(2002, 20, 20, "村口", "黄风岭", "沙门村");
        var allowed = new[] { goal };
        const ShrinePreference time = ShrinePreference.Time;
        Require(ShrineSearch.Preference(0) == ShrinePreference.WalkOnly &&
            ShrineSearch.Preference(1) == time && ShrineSearch.Preference(2) == ShrinePreference.LessWalking &&
            ShrineSearch.Preference(-1) == ShrinePreference.WalkOnly, "saved mode used enum ordinals");
        RouteDistance Walk(double n) => RouteDistance.Verified(5, n);
        var search = new ShrineSearch(5, 7, 10, origin, goal, time);
        Require(search.Current(7, 10, origin, time) && !search.Current(8, 10, origin, time) &&
            !search.Current(7, 31, origin, time) && !search.Current(7, 10, new WorldPoint(10, 5, 2.1), time) &&
            !search.Current(7, 10, origin, ShrinePreference.WalkOnly), "changed origin, map or mode accepted");
        Require(!search.Measure(start, Walk(0), false) && !search.AtDeparture &&
            !search.Measure(goal, Walk(30), false) && !search.Measure(start, RouteDistance.Verified(4, 8), true),
            "guessed stand, wrong map or old revision accepted");
        Require(search.Measure(start, Walk(84), false) && search.Measure(other, Walk(11), false) &&
            !search.Measure(other, Walk(1), false), "duplicate start or invalid measurement");
        var partial = search.Compare(allowed, _ => true);
        Require(partial.Start?.Point == other && partial.End?.Point == goal && partial.WalkingMetres == null &&
            !partial.RecommendTransfer && partial.Direct.WalkingMetres == null &&
            partial.Describe(ReaderChecks.Labels).Contains("传送后路程待核实"), "unknown landing counted as zero");
        Require(search.Compare(allowed, p => p != other).Start?.Point == start &&
            search.Compare(allowed, _ => false).Start == null &&
            search.Compare(new[] { sameName }, _ => true).Start == null &&
            search.Compare(Array.Empty<TravelPoint>(), _ => true).Start == null &&
            search.Compare(null, _ => true).NeedsList, "lost permission or failed source was reused");
        Require(search.Compare(allowed, _ => true, RouteDistance.Verified(6, 1)).WalkingMetres == null &&
            search.Compare(allowed, _ => true, Walk(14)).WalkingMetres == 25, "mixed old and new journey legs");
        double? Delay(TravelPoint p, TravelPoint end) => p == other ? 30 : end == goal ? 4 : null;
        var fast = search.Compare(allowed, _ => true, speed:5, transferSeconds:Delay);
        Require(fast.Start?.Point == start && fast.ToLandingSeconds == 20.8 && fast.Seconds == null &&
            !fast.RecommendTransfer && fast.Describe(ReaderChecks.Labels).Contains("未计后续步行"),
            "partial estimate passed off as the entire trip");
        var fallback = search.Compare(allowed, _ => true, speed:5, transferSeconds:(p,_) => p == other ? null : 1);
        Require(fallback.Start?.Point == other && fallback.ToLandingSeconds == null, "partial timings mixed");
        var byDistance = new ShrineSearch(5, 7, 10, origin, goal, ShrinePreference.LessWalking);
        Require(byDistance.Measure(start, Walk(84), false) && byDistance.Measure(other, Walk(11), false) &&
            byDistance.Compare(allowed, _ => true, speed:5, transferSeconds:Delay).Start?.Point == other,
            "distance preference replaced by timing");
        var local = new ShrineSearch(5, 7, 10, origin, other, time);
        Require(local.Measure(other, Walk(120), false) && local.Measure(start, Walk(0), true) &&
            local.AtDeparture && local.Compare(new[] { other }, _ => true, Walk(8), start.Id).RecommendTransfer,
            "confirmed departure was ignored");
        var only = new ShrineSearch(5, 7, 10, origin, other, ShrinePreference.WalkOnly);
        Require(!only.Measure(start, Walk(0), true) && only.Measure(other, Walk(120), false) &&
            only.Compare(allowed, _ => true).Direct.WalkingMetres == 120, "walk-only created a transfer");
    }
}
