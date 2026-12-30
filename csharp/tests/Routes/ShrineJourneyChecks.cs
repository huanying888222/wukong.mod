using System;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

internal static class ShrineJourneyChecks
{
    public static void Run()
    {
        // Entirely synthetic in-memory identities. No game classes, save files or travel execution.
        const string uid = "82cfdae8-7428-4cf3-8990-15f31f66106b";
        string save = ShrineJourneyState.SaveKey(1, uid)!;
        string recycled = ShrineJourneyState.SaveKey(1, "4ee70424-f5ff-4864-8358-47106552de8d")!;
        MapJourneyChecks.Run(save, recycled);
        NavigationFeasibilityChecks.ShrinePairs(save);
        Require(save == ShrineJourneyState.SaveKey(1, uid.ToUpperInvariant()) && save != recycled &&
            save != ShrineJourneyState.SaveKey(2, uid) && ShrineJourneyState.SaveKey(1, null) == null &&
            ShrineJourneyState.SaveKey(1, Guid.Empty.ToString()) == null &&
            ShrineJourneyState.SaveKey(0, uid) == null, "slot reused or missing identity accepted");
        var goal = new TravelGoal(save, 0, "stable:target");
        var origin = new TravelPoint(11, 1, 1, "甲", "第一图", "东");
        var selected = new TravelPoint(22, 2, 2, "乙", "第二图", "西");
        var other = new TravelPoint(23, 2, 2, "乙", "第二图", "南");
        var elsewhere = new TravelPoint(33, 3, 3, "乙", "第三图", "北");
        var allowed = new[] { selected, other, elsewhere };
        RouteDistance Walk(double d) => RouteDistance.Verified(7, d);
        ShrineRoute Plan(double first) => ShrineRoute.Compare(Walk(700),
            new[] { new ShrineLeg(origin, Walk(first)) }, new[] { new ShrineLeg(selected, Walk(10)) }, allowed);
        var gate = new ShrineJourneyState(ReaderChecks.Labels, () => { });
        var feet = new WorldPoint(25, 12, 5);
        Require(!gate.Begin(goal, 3, 2, Plan(0)) && !gate.Begin(goal, 1, 0, Plan(0)),
            "departure or target map mismatch");
        Require(gate.Begin(goal, 1, 2, Plan(0)) && gate.AtShrine(elsewhere, allowed) == null &&
            !gate.Confirm(selected.Id, allowed), "wrong actual shrine accepted at zero distance");
        void Open()
        {
            gate.Cancel();
            Require(gate.Begin(goal, 1, 2, Plan(8)), "failed to begin new journey");
            Require(gate.AtShrine(origin, null) != null && gate.AtShrine(origin, allowed) != null &&
                gate.Phase == ShrinePhase.Manual && !gate.Confirmed, "selection was treated as confirmation");
        }
        long Choose(int point)
        {
            Open();
            Require(gate.Confirm(point, allowed), "live destination rejected");
            return gate.Attempt;
        }
        long Load(int point, bool nested = true)
        {
            long token = Choose(point);
            if (nested) gate.Triggered(token, true);
            gate.Requested(token, point);
            if (!nested) gate.Triggered(token, true);
            Require(gate.Phase == ShrinePhase.Loading && !gate.Finished, "callback order rejected");
            return token;
        }
        Open();
        Require(!gate.Confirm(selected.Id, new[] { other }) && gate.Phase == ShrinePhase.Paused &&
            !gate.CanRetryFrom(origin), "no longer listed point retained");
        var fallback = new TravelPoint(12, 1, 1, "丙", "第一图", "西");
        var retry = new ShrineSearch(7, 1, 1, feet, selected, ShrinePreference.Time);
        retry.Measure(origin, Walk(0), true);
        bool SameGoal(TravelPoint point) => gate.CanRetryFrom(point, goal.Id);
        Require(!retry.CanStopAtDeparture(SameGoal), "failed zero-metre shrine hid the alternative");
        if (!retry.CanStopAtDeparture(SameGoal)) retry.Measure(fallback, Walk(9), false);
        Require(retry.Compare(allowed, SameGoal, currentStand: origin.Id).Start?.Point == fallback &&
            retry.Compare(allowed, _ => true, currentStand: null).Start?.Point == fallback &&
            retry.CanStopAtDeparture(p => gate.CanRetryFrom(p, "other:target")) &&
            retry.Compare(allowed, p => gate.CanRetryFrom(p, "other:target"), currentStand: origin.Id).Start?.Point == origin &&
            gate.Goal?.Id == goal.Id && gate.Phase == ShrinePhase.Paused && !gate.CanRetryFrom(origin),
            "route preview discarded a previous goal or reused its exclusion for a new target");
        Require(!retry.CanStopAtDeparture(_ => false) && retry.Compare(allowed, _ => false).Start == null,
            "withdrawn permission kept a zero-metre departure");
        Open();
        Require(!gate.Confirm(selected.Id, null), "unconfirmed list accepted");
        Open();
        gate.Triggered(gate.Attempt, true);
        Require(gate.Phase == ShrinePhase.Paused, "unsolicited travel treated as confirmation");
        long first = Choose(selected.Id);
        gate.Requested(first, other.Id);
        Require(gate.Phase == ShrinePhase.Paused, "different request accepted");
        long token = Choose(other.Id);
        gate.Triggered(token, false);
        Require(gate.Phase == ShrinePhase.Paused, "non-shrine transfer accepted");
        token = Load(selected.Id);
        gate.Triggered(token, true);
        gate.Finish(token);
        Require(gate.Phase == ShrinePhase.Paused && !gate.Finished, "ambiguous completion accepted");
        token = Load(other.Id, false);
        gate.Finish(first);
        Require(gate.Recheck(save, 0, true, 2, other.Id, feet, goal.Id) == null,
            "old graph completion advanced the new attempt");
        gate.Finish(token);
        Require(gate.Recheck(null, 0, true, 2, other.Id, feet, goal.Id) == null &&
            gate.Recheck(save, 0, false, 2, other.Id, feet, goal.Id) == null &&
            gate.Recheck(save, 0, true, 2, null, feet, goal.Id) == null &&
            gate.Recheck(save, 0, true, 2, other.Id, null, goal.Id) == null &&
            gate.Recheck(save, 0, true, 2, other.Id, feet, "same-name") == null &&
            gate.Phase == ShrinePhase.CheckTarget, "identity, controls, point or terrain were assumed");
        var moved = new WorldPoint(28, 12, 5);
        var resume = gate.Recheck(save, 0, true, 2, other.Id, moved, goal.Id);
        Require(resume?.MapId == 2 && resume?.From.DistanceTo(moved) == 0 && gate.Goal == null &&
            gate.Recheck(save, 0, true, 2, other.Id, moved, goal.Id) == null, "stale position or duplicate replan");
        var local = new TravelPoint(12, 1, 1, "同图庙", "第一图", "西");
        var localRoute = ShrineRoute.Compare(Walk(700), new[] { new ShrineLeg(origin, Walk(0)) },
            new[] { new ShrineLeg(local, Walk(25)) }, new[] { local });
        Require(gate.Begin(goal, 1, 1, localRoute) && gate.AtShrine(origin, new[] { local }) != null &&
            gate.Confirm(local.Id, new[] { local }), "same-map selection was rejected");
        gate.Triggered(gate.Attempt, true);
        gate.Requested(gate.Attempt, local.Id);
        gate.Finish(gate.Attempt);
        Require(gate.Recheck(save, 0, true, 1, local.Id, feet, goal.Id)?.Goal.Id == goal.Id,
            "same-map travel incorrectly required a map reload");
        gate.Finish(Load(elsewhere.Id));
        Require(gate.Recheck(save, 0, true, 3, elsewhere.Id, feet, goal.Id) == null &&
            gate.Phase == ShrinePhase.Paused && gate.Goal?.Id == goal.Id, "resumed on non-target map");
        gate.Finish(Load(selected.Id));
        Require(gate.Recheck(save, 0, true, 2, other.Id, feet, goal.Id) == null &&
            gate.Phase == ShrinePhase.Paused, "selected point differed from landing");
        foreach (var (key, cycle) in new[] { (recycled, 0), (save, 1) })
        {
            gate.Finish(Load(selected.Id));
            Require(gate.Recheck(key, cycle, true, 2, selected.Id, feet, goal.Id) == null &&
                gate.Goal == null, "old target kept on slot reuse or new cycle");
        }
        token = Load(selected.Id);
        gate.Cancel();
        gate.Finish(token);
        Require(gate.Goal == null && gate.Phase == ShrinePhase.Idle, "late finish revived cancelled route");
    }
}
