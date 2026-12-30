using System;
using System.Collections.Generic;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

internal static class FlightChecks
{
    public static void Run()
    {
        for (int mask = 0; mask < 256; mask++)
        {
            bool Has(int bit) => (mask & (1 << bit)) != 0;
            Require(FlightPath.Eligible(Has(0) ? 9 : 6, Has(1), Has(2), Has(3), Has(4),
                !Has(5), !Has(6), Has(7)) == (mask == 255), "cloud eligibility " + mask);
        }
        var start = new WorldPoint(1, 2, 3);
        var end = new WorldPoint(1, 14, 7);
        var legs = new List<(WorldPoint A, WorldPoint B)>();
        bool Clear(WorldPoint a, WorldPoint b) { legs.Add((a, b)); return true; }
        int samples = 0;
        var plan = FlightPath.Find(start, end, 1, 1, p => { ++samples; return 20; }, Clear);
        Require(plan is { Rise: 6, Across: 12, Descent: 1.5 } && samples == 13 &&
            legs.Count == 3 && legs[0].A.Equals(start) && legs[0].B.Equals(legs[1].A) &&
            legs[1].A.Z == legs[1].B.Z && legs[1].B.Equals(legs[2].A) && legs[2].B.Equals(end) &&
            plan.Describe("测试", ReaderChecks.Labels) ==
                "测试；预计原地上升6米；向东平飞12米；下降1.5米至近地；落地前请重新确认",
            "flight legs, direction and landing warning");
        var raised = FlightPath.Find(start, end, 1, 1, _ => 20, (a, b) => a.Z != b.Z || a.Z > 9);
        Require(raised?.Rise == 8 && raised.Descent == 3.5, "recheck all legs above obstruction");
        var exclusion = new FlightExclusion(new WorldPoint(2.5, 8, 9), new WorldPoint(1, 1, 1));
        Require(!exclusion.Separates(legs[1].A, legs[1].B, .5, 1) &&
            !exclusion.Separates(legs[1].B, legs[1].A, .5, 1) &&
            exclusion.Separates(legs[1].A, legs[1].B, .49, 1) &&
            exclusion.Separates(legs[0].A, legs[0].B, .5, 1) &&
            !default(FlightExclusion).Separates(start, end, .5, 1), "trigger volume, capsule edge or no bounds");
        Require(FlightPath.Find(start, end, 1, 1, p => p.Y == 7 ? 9 : 20, Clear) == null &&
            FlightPath.Find(start, end, 1, 1, p => p.Y == 7 ? null : 20, Clear) == null &&
            FlightPath.Find(start, end, 1, 1, _ => double.PositiveInfinity, Clear) == null,
            "unknown or low limit on an intermediate sample");
        Require(FlightPath.Find(start, end, 1, 1, p => p.X < 1 ? 8 : 20, Clear, .5) == null &&
            FlightPath.Find(start, end, 1, 1, p => p.X > 1 ? null : 20, Clear, .5) == null &&
            FlightPath.Find(start, end, 1, 1, _ => 20, Clear, double.NaN) == null,
            "lateral ceiling, missing height field or unusable width");
        int limitChecks = 0;
        Require(FlightPath.Find(start, new WorldPoint(1, 42, 15), 1, 1, _ => { ++limitChecks; return 25; },
                (_, _) => true, .5) != null && limitChecks == 123, "bounded local corridor");
        Require(FlightPath.Find(start, end, 1, 1, _ => 20, (a, _) => !a.Equals(start)) == null &&
            FlightPath.Find(start, end, 1, 1, _ => 20, (a, b) => a.Z != b.Z) == null &&
            FlightPath.Find(start, end, 1, 1, _ => 20, (_, b) => !b.Equals(end)) == null &&
            FlightPath.Find(start, end, 1, 1, _ => 20, (a, b) => a.Z == b.Z ? b.Z == 9 : a.Z != 9) == null,
            "blocked takeoff, transit, descent or joining unrelated partial candidates");
        Require(FlightPath.Find(start, start, 1, 1, _ => 20, Clear) == null &&
            FlightPath.Find(start, new WorldPoint(42, 2, 3), 1, 1, _ => 20, Clear) == null &&
            FlightPath.Find(start, new WorldPoint(4, 2, 16), 1, 1, _ => 20, Clear) == null &&
            FlightPath.Find(start, new WorldPoint(double.NaN, 0, 0), 1, 1, _ => 20, Clear) == null &&
            FlightPath.Find(start, end, 1, 0, _ => 20, Clear) == null,
            "invalid or unbounded request");
        Mounted();
    }

    private static void Mounted()
    {
        var start = new WorldPoint(1, 2, 8);
        var end = new WorldPoint(1, 14, 5);
        var legs = new List<(WorldPoint A, WorldPoint B)>();
        bool Clear(WorldPoint a, WorldPoint b) { legs.Add((a, b)); return true; }
        FlightPath? Find(WorldPoint p, double hover = 3) =>
            FlightPath.Find(p, end, 1, 2, _ => 20, Clear, .4, hover);
        var path = Find(start)!;
        Require(path is { Rise: 0, Across: 12, Descent: 0 } && legs.Count == 2 &&
            legs[0].A.Equals(start) && legs[0].B.Z == start.Z && legs[1].B.Equals(end) &&
            path.Describe("测试", ReaderChecks.Labels) == "测试；向东平飞12米；落地前请重新确认",
            "mounted from a real cloud centre, without taking off again");
        Require(Find(new WorldPoint(1, 2, 10))!.Describe("测试", ReaderChecks.Labels) ==
            "测试；向东平飞12米；下降2米至近地；落地前请重新确认", "mounted with a manual descent");
        var rise = Find(new WorldPoint(1, 2, 6))!;
        Require(rise.Rise == 2 && Find(start, .1) == null && Find(start, double.NaN) == null &&
            FlightPath.Find(start, end, 1, 2, _ => 8, Clear, .4, 3) == null, "hover and ceiling bounds");
        var auto = new FlightAdvance(path);
        var pos = start;
        var velocity = default(WorldPoint);
        bool allowed = true, segment = true;
        float forward, right;
        FlightStep Sample(long t, double dt = .016, double yaw = 0, double brake = 12) =>
            auto.Next(t, dt, pos, velocity, 8, 10, brake, .4, .02, yaw, allowed,
                (a, b) => segment && Clear(a, b), out forward, out right);
        Require(Sample(0) == FlightStep.Pulse && Math.Abs(forward) < .001 && right == .25f &&
            legs[^1].B.Y > pos.Y + .4 && legs[^1].B.Y < end.Y, "controller east and nonzero braking sweep");
        Require(Sample(16, yaw: 90) == FlightStep.Pulse && forward == .25f && Math.Abs(right) < .001 &&
            Sample(32, yaw: -90) == FlightStep.Pulse && forward == -.25f, "camera-relative native axes");
        allowed = false;
        Require(Sample(48) == FlightStep.Stop && forward == 0 && right == 0, "manual control cancels both axes");
        allowed = true;
        segment = false;
        Require(Sample(48) == FlightStep.Stop, "changed support, streaming, obstruction or height rejects pulse");
        segment = true;
        Require(Sample(150) == FlightStep.Stop && Sample(64, dt: .09) == FlightStep.Stop &&
            Sample(64, brake: 0) == FlightStep.Stop && Sample(64, yaw: double.NaN) == FlightStep.Stop,
            "stale frame, no braking data or no view");
        auto = new FlightAdvance(rise);
        Require(Sample(0) == FlightStep.Stop, "vertical motion is always manual");
        auto = new FlightAdvance(path);
        pos = new WorldPoint(1, 12, 8);
        Require(Sample(0) == FlightStep.Stop, "invalidated departure after unexpected displacement");
        pos = new WorldPoint(1.3, 2, 8);
        Require(Sample(0) == FlightStep.Stop, "lateral drift");
        pos = new WorldPoint(1, 2, 8.3);
        Require(Sample(0) == FlightStep.Stop, "vertical drift");
        pos = start;
        velocity = new WorldPoint(0, -1, 0);
        Require(Sample(0) == FlightStep.Stop, "backwards velocity");
        velocity = new WorldPoint(0, 3, 0);
        Require(Sample(0) == FlightStep.Coast && forward == 0 && right == 0, "coast at speed cap");
        velocity = default;
        auto = new FlightAdvance(path);
        for (int i = 0; i <= 75; ++i) Require(Sample(i * 20) == FlightStep.Pulse, "stationary grace");
        Require(Sample(1520) == FlightStep.Stop, "do not keep pushing against a barrier");
        auto = new FlightAdvance(path);
        for (int i = 0; i < 220; i++)
        {
            pos = new WorldPoint(1, 2 + i * .05, 8);
            velocity = new WorldPoint(0, 2.5, 0);
            Require(Sample(i * 20) is FlightStep.Pulse or FlightStep.Coast, "continuous horizontal leg");
        }
        velocity = default;
        pos = new WorldPoint(1, 13.2, 8);
        Require(Sample(4400) == FlightStep.Near && forward == 0 && right == 0, "no forced dismount or arrival");
        segment = false;
        Require(Sample(4420) == FlightStep.Stop, "a missing landing at the last frame is not arrival");
    }
}
