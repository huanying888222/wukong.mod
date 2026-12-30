using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using WkAccess.Core.Settings;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

internal static class RouteNoticeChecks
{
    internal static void Run()
    {
        var directions = new DirectionText(ReaderChecks.Labels);
        var feet = new WorldPoint(0, 0, 0);
        var takeoff = new WorldPoint(1, 0, 0);
        var landing = new WorldPoint(3, 0, 0);
        var points = new[] { feet, new WorldPoint(.5,0,0), takeoff, landing, new WorldPoint(4,0,0) };
        RouteResult Plan(Passage at) => RoutePlanner.Native(12, new[] {points},
            new Dictionary<WorldPoint[], List<Passage>> {
                [points] = new() { Passage.Walk, Passage.Walk, at, Passage.Walk }
            });
        var path = Plan(Passage.Jump);
        var follow = new RouteFollower(path);
        follow.Update(feet, false);
        Require(follow.ToJump == 1 && follow.Total == 4 && follow.JumpLanding == null, "first takeoff distance");
        var notice = directions.RouteNotice(follow, feet, 0, false, "村口", true);
        Require(notice != null && notice.Contains("手动跳跃") && notice.Contains("路线总长约4米"),
            "present jump and length in one utterance");
        Require(directions.RouteNotice(follow, feet, 0, false, null, false) == null, "no replay");
        Require(directions.Progress(follow, "土地庙", feet, 0, leg:true) is string status &&
            status.Contains("本段全长4米") && !status.Contains("路线总长"), "shrine leg is not a final distance");
        Require(follow.OnPlannedGap(feet, new WorldPoint(1.3,0,0)), "expected gap");
        foreach (var edge in new[] { new WorldPoint(0,1,0), new WorldPoint(-1,0,0),
            new WorldPoint(.4,0,0), new WorldPoint(1.4,.15,0), new WorldPoint(1.4,0,1),
            new WorldPoint(3.2,0,0), new WorldPoint(double.NaN,0,0) })
            Require(!follow.OnPlannedGap(feet, edge), "never excuse unrelated drop near a jump");
        follow.Update(points[1], false);
        follow.Update(takeoff, false);
        Require(follow.JumpLanding?.X == landing.X && follow.Next == null && follow.ToJump == null,
            "no walking point in mid-air");
        var atJump = directions.RouteNotice(follow, takeoff, 0, true, "入口", true, "停步");
        Require(atJump != null && atJump.StartsWith("停步") && atJump.Contains("前约2米") &&
            atJump.Contains("本段全长约4米"), "edge first, then jump and known leg");
        Require(!new WalkSimulation().Start(path,new object()), "never auto-walk over a manual jump");
        follow.Update(landing, false);
        Require(follow.Replan && follow.JumpLanding == null && !follow.OnPlannedGap(feet, new WorldPoint(2,0,0)),
            "manual landing requires a new plan");
        var plain = new RouteFollower(Plan(Passage.Walk));
        plain.Update(feet, false);
        Require(!plain.OnPlannedGap(feet, new WorldPoint(1.5,0,0)), "no gap exemption on flat routes");
        Require(ShrineSearch.Preference(new RouteOptions()["route.preference"]) == ShrinePreference.LessWalking,
            "use verified walking distances, even when loading times are available");
        Require(WalkSimulation.PendingWithinLimit(5000, false) && !WalkSimulation.PendingWithinLimit(5001, false) &&
            WalkSimulation.PendingWithinLimit(5001, true) && !WalkSimulation.PendingWithinLimit(15001, true) &&
            !WalkSimulation.PendingWithinLimit(-1, true), "never arm delayed movement indefinitely");
    }
}
