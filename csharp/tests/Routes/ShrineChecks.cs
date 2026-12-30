using System;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

internal static class ShrineChecks
{
    private static readonly TravelPoint Start = new(1002, 10, 10, "前山", "黑风山", "苍狼林");
    private static readonly TravelPoint End = new(2002, 20, 20, "村口", "黄风岭", "沙门村");
    private static readonly TravelPoint Other = new(2002, 31, 31, "村口", "如意画轴", "六六村");
    private static RouteDistance Walk(double metres) => RouteDistance.Verified(1, metres);
    private static ShrineLeg[] Leg(TravelPoint point, double metres) => new[] { new ShrineLeg(point, Walk(metres)) };
    private static ShrineRoute Route(double first = 40) =>
        ShrineRoute.Compare(Walk(920), Leg(Start, first), Leg(End, 80), new[] { End });

    public static void Focus()
    {
        var text = ReaderChecks.Labels;
        Require(ShrineFocusText.PointId("RebirthPoint_2002") == 2002 &&
            ShrineFocusText.PointId("AreaId_2002") == 0 && ShrineFocusText.PointId("Func_6") == 0 &&
            ShrineFocusText.PointId("RebirthPoint_-1") == 0, "unknown shrine button identified as a destination");
        Require(ShrineFocusText.Icons("None", false) == 0 && ShrineFocusText.Icons("Unusable", false) == 0 &&
            ShrineFocusText.Icons(null, false) == null && ShrineFocusText.Icons("NPC_5", true) == null &&
            ShrineFocusText.Icons("NPC_1", false) == null && ShrineFocusText.Icons("NPC_4", true) == 4,
            "marker count confused with hidden, unreadable or raw NPC lists");
        string label = ShrineFocusText.Label(text, "村口", false, false, false);
        Require(label == "村口" && ShrineFocusText.Label(text, "传送", true, false, false) == "传送\n已锁定" &&
            ShrineFocusText.Label(text, "前山", false, true, true) == "前山\n当前所在土地庙\n暂不可用",
            "missing current shrine or restriction");
        Require(ShrineFocusText.Details(text, "前山", label, true, 3, "<Tip>游戏提示</>") ==
            "当前位置，前山\n选中，村口\nNPC图标3个\n游戏提示", "shrine details or tip");
        Require(ShrineFocusText.Details(text, "", label, true, null, "").Contains("无法确认NPC图标数量") &&
            ShrineFocusText.Details(text, "", label, true, 0, "").Contains("没有NPC图标") &&
            !ShrineFocusText.Details(text, "", "沙门村", false, 0, "").Contains("NPC"),
            "shrine group got an invented NPC count");
    }

    public static void Compare()
    {
        var text = ReaderChecks.Labels;
        var starts = Leg(Start, 40);
        var ends = Leg(End, 80);
        var allowed = new[] { End };
        var plan = Route();
        Require(plan.Direct.WalkingMetres == 920 && plan.WalkingMetres == 120 && plan.RecommendTransfer &&
            plan.Seconds == null && plan.Describe(text).Contains("可少走800米") &&
            !plan.Describe(text).Contains("秒"), "transfer span counted or missing load time fabricated");
        var slower = ShrineRoute.Compare(Walk(920), starts, ends, allowed, speed: 10, transferSeconds: (_, _) => 90);
        Require(slower.Seconds == 102 && slower.DirectSeconds == 92 && !slower.RecommendTransfer,
            "loading time ignored");
        var less = ShrineRoute.Compare(Walk(920), starts, ends, allowed, ShrinePreference.LessWalking, 10, (_, _) => 90);
        Require(less.RecommendTransfer && ShrineRoute.Compare(Walk(920), starts, ends, allowed, ShrinePreference.WalkOnly)
            .Start == null, "route preference ignored");
        var choices = new[] { new ShrineLeg(End, Walk(80)), new ShrineLeg(Other, Walk(90)) };
        var cross = new[] { End, Other };
        var quick = ShrineRoute.Compare(Walk(920), starts, choices, cross, speed: 10,
            transferSeconds: (_, to) => to.MapId == End.MapId ? 90 : 8);
        Require(quick.End?.Point.MapId == Other.MapId && quick.Seconds == 21 &&
            quick.Describe(text).Contains("预计节省71秒"), "map identity or pair-specific time lost");
        var missing = ShrineRoute.Compare(Walk(920), starts, choices, cross, speed: 10,
            transferSeconds: (_, to) => to.MapId == End.MapId ? 90 : null);
        Require(missing.End?.Point.MapId == End.MapId && missing.Seconds == null &&
            missing.RecommendTransfer, "incomparable estimates mixed");
        Require(ShrineRoute.Compare(Walk(920), starts, ends, new[] { Other }).Restricted &&
            ShrineRoute.Compare(Walk(920), starts, ends, Array.Empty<TravelPoint>()).Start == null &&
            ShrineRoute.Compare(Walk(920), starts, Leg(Start, 1), new[] { Start }).Start == null &&
            ShrineRoute.Compare(Walk(920), new[] { new ShrineLeg(Start, Walk(1), false) }, ends, allowed).Start == null,
            "disabled, same or unverified shrine recommended");
        Require(ShrineRoute.Compare(Walk(920), starts, new[] { new ShrineLeg(End, RouteDistance.Blocked(1)) }, allowed)
            .Start == null && ShrineRoute.Compare(Walk(920), starts,
                new[] { new ShrineLeg(End, RouteDistance.Verified(2, 1)) }, allowed).Start == null,
            "stale or blocked second leg reused");
        var pending = ShrineRoute.Compare(RouteDistance.Unknown(1), starts,
            new[] { new ShrineLeg(End, RouteDistance.Unknown(1)) }, allowed);
        Require(!pending.RecommendTransfer && pending.WalkingMetres == null &&
            pending.Describe(text).Contains("传送后路程待核实"), "unloaded end treated as a complete route");
        plan = ShrineRoute.Compare(Walk(920), starts, ends, null);
        Require(plan.NeedsList && plan.End == null && plan.Describe(text).Contains("到庙后确认可传送地点"),
            "unknown list promised a destination");
    }

    public static void Transit()
    {
        int retired = 0;
        var travel = new ShrineTransit(ReaderChecks.Labels, () => retired++);
        var goal = new TravelGoal("slot", 1, "target-1");
        var list = new[] { End };
        Require(travel.Start(goal, Route()) && travel.Phase == ShrinePhase.Approach, "missing first walk");
        long attempt = travel.Attempt;
        Require(travel.AtShrine(attempt, Other, list) == null && travel.Phase == ShrinePhase.Approach,
            "wrong shrine advanced navigation");
        Require(travel.AtShrine(attempt, Start, list) == "已到土地庙，请手动传送至沙门村\n村口" &&
            travel.Phase == ShrinePhase.Manual && retired == 2 && travel.AtShrine(attempt, Start, list) == null,
            "no manual pause or repeated transfer prompt");
        travel.Failed(attempt);
        Require(travel.Phase == ShrinePhase.Paused && travel.Goal?.Id == goal.Id &&
            !travel.CanRetryFrom(Start) && travel.CanRetryFrom(Other) && !travel.Start(goal, Route()) &&
            !travel.NativeTravelStarted(attempt), "cancelled transfer retried or alternative lost");
        travel.Cancel();
        Require(travel.Start(goal, Route(0)) && travel.Phase == ShrinePhase.CheckList, "walked at an existing entrance");
        long retry = travel.Attempt;
        Require(travel.AtShrine(attempt, Start, list) == null &&
            travel.AtShrine(retry, Start, null) == "请在土地庙确认可传送地点" &&
            travel.AtShrine(retry, Start, null) == null &&
            travel.AtShrine(retry, Start, new[] { Other }) == "当前不能经此庙传送" &&
            travel.Phase == ShrinePhase.Paused, "old attempt or destination ban ignored");
        var feet = new WorldPoint(25, 5, 30);
        long Begin()
        {
            travel.Cancel();
            Require(travel.Start(goal, Route(0)), "failed to start manual trip");
            long id = travel.Attempt;
            travel.AtShrine(id, Start, list);
            Require(travel.NativeTravelStarted(id), "did not observe native transfer");
            return id;
        }
        retry = Begin();
        travel.Failed(retry);
        Require(travel.Recheck(retry, "slot", 1, true, 31, feet, goal.Id) == null &&
            travel.Goal?.Id == goal.Id, "failed load advanced the walk");
        retry = Begin();
        Require(travel.Recheck(retry, "slot", 1, false, 31, feet, goal.Id) == null &&
            travel.Recheck(retry, "slot", 1, true, 31, feet, null) == null &&
            travel.Recheck(retry, "slot", 1, true, 31, feet, "same-name") == null &&
            travel.Phase == ShrinePhase.CheckTarget, "old target or control assumed after loading");
        var resume = travel.Recheck(retry, "slot", 1, true, 31, feet, goal.Id);
        Require(resume?.MapId == 31 && resume?.From.DistanceTo(feet) == 0 && resume?.Goal.Id == goal.Id &&
            travel.Recheck(retry, "slot", 1, true, 31, feet, goal.Id) == null, "expected location or duplicate resume");
        foreach (var (save, cycle, gone) in new[] { ("other", 1, false), ("slot", 2, false), ("slot", 1, true) })
        {
            retry = Begin();
            Require(travel.Recheck(retry, save, cycle, true, 31, feet, goal.Id, gone) == null && travel.Goal == null,
                "travel resumed after losing save, cycle or target");
        }
        retry = Begin();
        travel.Cancel();
        Require(travel.Recheck(retry, "slot", 1, true, 31, feet, goal.Id) == null, "cancelled goal resumed");
    }
}
