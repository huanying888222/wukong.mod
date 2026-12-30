using System;
using WkAccess.Core.Exploration;
using WkAccess.Core.Input;
using WkAccess.Core.Navigation;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

internal static class WalkSimulationChecks
{
    private static void ConsecutiveObstructions()
    {
        Require(WalkRepair.CanRetry(true,WalkBlock.Capsule) && WalkRepair.CanRetry(true,WalkBlock.Riser) &&
            !WalkRepair.CanRetry(true,WalkBlock.None) && !WalkRepair.CanRetry(true,(WalkBlock)100) &&
            WalkRepair.CanRetry(false,WalkBlock.None), "unconfirmed terrain cannot become a soft obstruction");
        // Stress the retry budget with every diagnostic, including releases
        // which did not actually end a walk. Command origin is synthetic.
        var feet = new WorldPoint[] {
            new(-453.34,-549.36,-3.95), new(-445.67,-553.88,-3.88),
            new(-443.84,-554.98,-3.83), new(-443.17,-555.51,-3.83),
            new(-441.87,-556.33,-3.69), new(-441.92,-557.08,-3.82),
            new(-441.43,-557.97,-3.75)
        };
        var repair = new WalkRepair();
        repair.Arm(new(-466,-542,-3.91),new(-436.95,-560.49,-3.8));
        long now=0;
        foreach (var p in feet)
        {
            Require(repair.Begin(now,p,.3) && repair.Waiting &&
                repair.Observe(now+1400,p,false) && repair.Observe(now+1461,p,true) && repair.Waiting &&
                repair.Observe(now+1477,p,true) && !repair.Waiting, "exhausted while still making progress");
            now+=2000;
        }
        Require(repair.Attempts == feet.Length && repair.Allow(feet[^1]) && !repair.Allow(feet[^1]),
            "repeated attempts on the same wall");
        repair.Arm(default,new(120,0,0));
        for(int i=1;i<=10;++i) Require(repair.Allow(new(i*6,0,0)), "long path making progress");
        Require(!repair.Allow(new(70,0,0)), "absolute retry cap");
        repair.Arm(default,new(120,0,0));
        for(int i=1;i<=5;++i) Require(repair.Allow(new(i%2*3,0,0)), "original budget");
        Require(!repair.Allow(default), "oscillating near the same obstacle replenished the budget");
        repair.Arm(default,new(8,0,0));
        Require(repair.Allow(default) && repair.Allow(new(.1,0,0)) && !repair.Allow(new(.3,0,0)),
            "drifting near the same wall gave another retry");
    }

    private static void TestBrakeRecovery()
    {
        // 17:18:32.546 -> .637. A one-frame coast must not cost a new route.
        var repair = new WalkRepair();
        var drift = new WorldPoint(.37,0,-.05);
        Require(repair.Begin(546, default, .30) && repair.Waiting, "start coasting");
        Require(!WalkClearance.OriginFits(37,5,true,false,2) &&
            repair.Observe(637,drift,false) && repair.Waiting, "replanned at 91 ms");
        Require(!repair.Begin(638,drift,.30), "nested attempt reset the wait");
        Require(repair.Observe(700,drift,true) && repair.Observe(800,drift,true) && repair.Waiting,
            "direction filter still active");
        Require(repair.Observe(850,drift,false) && repair.Observe(867,drift,true) && repair.Waiting,
            "last movement input stale");
        var stand = new WorldPoint(.37,0,0);
        Require(repair.Observe(883,stand,true) && repair.Waiting, "height still drifting");
        Require(repair.Observe(900,stand,true) && !repair.Waiting, "same goal should be queried from rest");
        Require(repair.Begin(950,stand,0) && !repair.Observe(2751,stand,false), "unbounded recovery");
        repair.Reset();
        Require(!repair.Waiting && !repair.Observe(2800,stand,true), "late wake after takeover");
        Require(repair.Begin(3000,stand,0) && !repair.Observe(3000,stand,true), "reused the same frame");
        repair.Reset();
        Require(!repair.Begin(1,stand,double.NaN) && !repair.Begin(1,stand,-1), "bad filter");
        Require(WalkClearance.TurnReady(358,2,.016,.3) &&
            !WalkClearance.TurnReady(359,40,.2,.3) && WalkClearance.TurnReady(90,270,.3,.3),
            "turning too soon or missed a wrap");
        Require(WalkClearance.Pulse(0,500,2000,1000,35,.02) == 75 &&
            WalkClearance.Pulse(100,500,2000,1000,35,.1) == 110 &&
            WalkClearance.Pulse(450,500,2000,1000,35,.02) == 210 &&
            WalkClearance.Pulse(600,500,2000,1000,35,.02) == 275, "pulse envelope");
        Require(WalkClearance.Pulse(0,500,0,1000,35,.02) == null &&
            WalkClearance.Pulse(0,500,2000,0,35,.02) == null &&
            WalkClearance.Pulse(0,500,2000,1000,35,.101) == null &&
            WalkClearance.Pulse(0,500,double.PositiveInfinity,1000,35,.02) == null &&
            WalkClearance.Pulse(double.NaN,500,2000,1000,35,.02) == null, "unverified pulse");
        // Bound the next frame and friction-free deceleration even at minimum frame rate.
        for (int speed=0; speed<=700; speed+=25)
        for (int ms=1; ms<=100; ms++)
        {
            double dt=ms/1000d;
            double peak=Math.Max(speed,Math.Min(500,speed+2000*dt));
            Require(WalkClearance.Pulse(speed,500,2000,1000,35,dt) >= 35+peak*dt+peak*peak/2000,
                "braking estimate shorter than a full pulse plus an inertial stop");
        }
    }

    private static void CheckRecoveryTiming()
    {
        foreach (int interval in new[] {100, 300, 500, 1000, 2000})
        {
            var tone = new BeaconCadence();
            Require(tone.Due(0) && tone.Submitted(0,interval,true) == 0 &&
                !tone.Due(interval-1) && tone.Due(interval), "honour the selected interval");
            Require(tone.Submitted(interval,interval,false) == 0 && !tone.Due(interval+99) &&
                tone.Due(interval+100), "audio rejection must not cost a whole beat");
            Require(tone.Submitted(interval+100,interval,true) == interval+100 &&
                tone.Pause() && !tone.Pause(), "count only delivered submissions and clear once");
            Require(tone.Due(interval+101) && tone.Submitted(interval+101,interval,true) == 1 &&
                !tone.Due(interval+102), "first fresh direction after a recheck");
            tone = default;
            Require(!tone.Pause() && tone.Submitted(5000,interval,true) == 0, "no previous route gap");
        }
        var feet = new WorldPoint(-444.75,-554.39,-3.87);
        var repair = new WalkRepair();
        Require(!repair.Begin(1,feet,.3,-.1) && !repair.Begin(1,feet,.3,double.NaN), "unknown quiet interval");
        Require(repair.Begin(238,feet,.30000001192092896,.274) && repair.FilterWait == 27,
            "do not restart the input filter on a late obstruction");
        Require(repair.Observe(254,feet,true,false) && repair.Waiting && !repair.Prepare(254,16) &&
            repair.Prepare(254,1) && !repair.Prepare(254,0), "only one near-rest candidate");
        Require(repair.Observe(270,feet,true,false) && repair.Waiting, "game time has not elapsed");
        Require(repair.Observe(286,feet,true,true) && !repair.Waiting && repair.Elapsed == 48 &&
            repair.Fresh(286) && !repair.Fresh(253) && repair.Fresh(374) && !repair.Fresh(375),
            "freshness, actual input release, or stable feet");
        repair.Reset();
        Require(!repair.Fresh(287) && !repair.Prepare(287,0), "stale query after cancellation");
        Require(repair.Begin(1000,feet,.3,.9) && repair.FilterWait == 0 &&
            repair.Observe(1016,feet,false) && repair.Waiting &&
            repair.Observe(1032,feet,true) && repair.Waiting &&
            repair.Observe(1048,feet,true) && !repair.Waiting, "must still stop when filter expires");
        repair.Reset();
        Require(repair.Begin(1200,feet,.3) && repair.Observe(1300,feet,false) &&
            !repair.Prepare(1300,10) && repair.Observe(1420,feet,false) && repair.Prepare(1420,15) &&
            repair.Waiting && !repair.Fresh(1541) && !repair.Prepare(1541,0),
            "bound preparation to the end of a recovery");

        var retry = new RouteRetry();
        var id = new NearbyId(24,"gate",1);
        var other = new NearbyId(24,"gate",2);
        var moved = new WorldPoint(feet.X+1, feet.Y, feet.Z);
        Require(retry.Ready(id,0,feet,false), "new command should start immediately");
        retry.Started(id,1000);
        Require(!retry.Ready(id,1099,feet,false) && retry.Ready(id,1100,moved,false) &&
            retry.Ready(other,1001,feet,false), "short restart is per live target");
        retry.Failed(1200,feet,false);
        Require(!retry.Ready(id,1499,moved,false) && retry.Ready(id,1500,moved,false) &&
            !retry.Ready(id,2099,feet,false) && retry.Ready(id,2100,feet,false), "failed stand or moving retry");
        Require(!retry.Ready(id,1600,null,false) && !retry.Ready(id,1600,new WorldPoint(feet.X,feet.Y,feet.Z+2),false) &&
            !retry.Ready(id,1600,new WorldPoint(double.NaN,0,0),false), "unknown and height-only movement");
        Require(retry.Ready(id,1201,feet,true), "became interactable");
        retry.Started(id,1201);
        retry.Failed(1201,feet,true);
        retry.Selected(other);
        Require(!retry.Ready(id,1202,feet,true), "no wake on constant availability or recycled actor");
        retry.Selected(id);
        Require(retry.Ready(id,1203,feet,true), "native selection should wake the exact goal");
        var candidates = new NativeWalkCandidates<string>();
        Require(!candidates.NeedsSurface(true,0,0) && candidates.NeedsSurface(false,1,6) &&
            candidates.NeedsSurface(true,1,1) && !candidates.NeedsSurface(true,1,6), "compare native alternatives first");
        candidates.Add("jump",true,2);
        Require(!candidates.NeedsSurface(true,2,6) && candidates.NeedsSurface(true,3,6) &&
            candidates.NeedsSurface(true,2,2), "surface fallback still reachable after blocked or manual proposals");
        candidates.Add("walk",false,5);
        Require(!candidates.NeedsSurface(true,3,6) && candidates.Best(_=>true) == "walk",
            "fully checked walk takes priority");
    }

    private static void ShortInterruptions()
    {
        var a = new WorldPoint(-1178.79,-221.73,53.82);
        var b = new WorldPoint(-1178.95,-222.10,53.88);
        var c = new WorldPoint(-1179.13,-222.59,53.9);
        var path = RoutePlanner.Native(35,new[]{new[]{a,b,c}});
        object token = new();
        double facing = a.BearingTo(b,0)!.Value;
        var run = new WalkSimulation();
        var guide = new RouteFollower(path);
        Require(run.Start(path,token) && !run.CanRejoin(1,a) &&
            guide.Update(a,false,true,1,_=>true)==RouteProgress.OnRoute &&
            run.Sample(token,35,1,a,facing,WalkHazard.None,false,_=>true,guide)==WalkDecision.Forward,
            "prime the herb walk");
        guide.Suspend();
        Require(guide.NextSample==null && guide.Next==null && guide.Remaining==null &&
            run.CanRejoin(76,a) && run.CanRejoin(101,a) && !run.CanRejoin(102,a) &&
            !run.CanRejoin(76,c) && !run.CanRejoin(1,a) && !run.CanRejoin(70,new(double.NaN,0,0)),
            "short mesh update keeps only the command, with a bounded window");
        int calls=0;
        Require(guide.Update(a,false,true,76,_=>{++calls;return true;})==RouteProgress.OnRoute &&
            calls==1 && run.Sample(token,35,76,a,facing,WalkHazard.None,false,
                _=>{++calls;return true;},guide)==WalkDecision.Forward && calls==2,
            "even at the same feet recheck guidance and movement independently");
        Require(run.Sample(token,35,77,a,facing,WalkHazard.PlayerInput,false,_=>true,guide)==WalkDecision.Stopped &&
            !run.CanRejoin(80,a), "no reconnect after takeover");

        foreach (var block in new[]{WalkBlock.Capsule,WalkBlock.Riser})
        {
            RouteFollower Blocked()
            {
                var g = new RouteFollower(path);
                Require(g.Update(a,false,true,10,_=>false)==RouteProgress.Unknown && g.UnsafeStep &&
                    !g.DeferContact(10,WalkBlock.None) && g.DeferContact(10,block) &&
                    g.Next==null && g.NextSample==null && g.Remaining==null, "withhold direction on solid contact");
                return g;
            }
            var once=Blocked();
            Require(once.Update(a,false,true,27,_=>false)==RouteProgress.Unknown && once.Replan &&
                !once.DeferContact(27,block),"do not wait forever for the same obstruction");
            var same=Blocked();
            Require(same.Update(a,false,true,27,p=>p.DistanceTo(b)<.001)==RouteProgress.OnRoute &&
                !same.Replan && !same.UnsafeStep, "fresh same point passed");
            var changed=Blocked();
            Require(changed.Update(b,false,true,27,p=>p.DistanceTo(b)>.001)==RouteProgress.Unknown &&
                changed.Replan && changed.CurrentPoint==0,"coasting past a blocked sample must not skip it");
            Require(Blocked().Update(a,false,false,27,_=>true)==RouteProgress.Unknown &&
                Blocked().Update(a,false,true,111,_=>true)==RouteProgress.Unknown &&
                Blocked().Update(a,false,true,10,_=>true)==RouteProgress.Unknown &&
                Blocked().Update(a,false,true,27)==RouteProgress.Unknown, "invalid recheck cannot resume");
        }
    }

    public static void Run()
    {
        ShortInterruptions();
        CheckRecoveryTiming();
        TestBrakeRecovery();
        ConsecutiveObstructions();
        var routes = new NativeWalkCandidates<string>();
        routes.Add("manual", true, 2);
        Require(!routes.HasWalk && routes.CanImprove(30), "a manual path cannot block a walkable alternative");
        routes.Add("around", false, 30);
        routes.Add("near", false, 7);
        routes.Add("last", false, 24);
        Require(routes.HasWalk && routes.Best(_ => true) == "near" && routes.CanImprove(6.9) && !routes.CanImprove(7),
            "use shortest verified alternative rather than first or last");
        Require(routes.Best(name => name != "near") == "last" &&
            routes.Best(name => name == "manual") == "manual" && routes.Best(_ => false) == null,
            "recheck the winner, preserve a manual fallback and reject stale candidates");
        routes.Clear();
        routes.Add("invalid", false, double.NaN);
        Require(routes.Count == 0 && routes.CanImprove(100), "no previous query or non-finite length");
        var text = ReaderChecks.Labels;
        Require(text["binding.menu.WalkRoute"] == "寻路" &&
            text["operation.explore.WalkRoute"].StartsWith("寻路。", StringComparison.Ordinal) &&
            string.Format(text["walk.start"], "村口") == "核对寻路路线；村口" &&
            text["walk.stop"] == "寻路停止；保留语音导航" &&
            text["walk.refuse"] == "无法寻路；请站稳并核对目标", "route walking prompts");
        Require(WalkClearance.Required(0,500,1000,35,.02,.3)==320 &&
            WalkClearance.Required(600,500,1000,35,.02,.3)==407 &&
            WalkClearance.Required(600,500,0,35,.02,.3)==null &&
            WalkClearance.Required(0,500,1000,35,.11,.3)==null &&
            WalkClearance.Required(0,500,1000,35,.02,double.NaN)==null &&
            WalkClearance.Required(double.PositiveInfinity,500,1000,35,.02,.3)==null &&
            WalkClearance.Required(0,500,1,35,.02,.3)==null,
            "stopping distance must include input filter, control lag, braking and body radius");
        object token = new();
        var run = new WalkSimulation();
        var path = RoutePlanner.Native(25, new[] { new[] { new WorldPoint(0,0,0), new WorldPoint(.6,0,0),
            new WorldPoint(.6,.6,0), new WorldPoint(.6,1.2,0) } });
        Require(WalkSimulation.Accepts(path.Points,path.Segments) &&
            !WalkSimulation.Accepts(path.Points,null) &&
            WalkSimulation.Accepts(path.Points,new[] { Passage.Walk,Passage.Bridge,Passage.Walk }) &&
            !WalkSimulation.Accepts(path.Points,new[] { Passage.Walk }) &&
            WalkSimulation.Accepts(new[] {new WorldPoint(0,0,0),new WorldPoint(.5,0,.06)},new[] {Passage.Walk}) &&
            WalkSimulation.Accepts(new[] {default(WorldPoint),new WorldPoint(.3,0,.18)},new[] {Passage.Stairs}) &&
            !WalkSimulation.Accepts(new[] {default(WorldPoint),new WorldPoint(.3,0,-.36)},new[] {Passage.Stairs}),
            "automatic path selection did not require a complete plain route");
        var repair=new WalkRepair();
        Require(repair.Allow(default) && repair.Allow(new WorldPoint(.1,0,0)) && !repair.Allow(default) &&
            repair.Allow(new WorldPoint(3,0,0)) && repair.Allow(new WorldPoint(5,0,0)) &&
            repair.Allow(new WorldPoint(7,0,0)) && !repair.Allow(new WorldPoint(10,0,0)), "unbounded repairs");
        repair.Reset();
        Require(repair.Allow(default), "fresh command");
        void Begin() => Require(run.Start(path, token), "flat path rejected");
        var current = new RouteFollower(path);
        current.Update(default, false);
        Require(WalkSimulation.Preview(current, default, 0, 0, _ => true) == WalkDecision.Forward &&
            WalkSimulation.Preview(current, default, 90, 0, _ => true) == WalkDecision.TurnLeft &&
            WalkSimulation.Preview(current, default, 0, 0, _ => false) == WalkDecision.Stopped &&
            WalkSimulation.Preview(current, default, 0, WalkHazard.InCombat, _ => throw new Exception()) == WalkDecision.Stopped,
            "read-only next step");
        int presses = 0, releases = 0;
        using var control = new WalkControl(_ => presses++, () => releases++);
        Require(!control.Begin(path, token, false, true, true) && !control.Begin(path, token, true, false, true) &&
            !control.Begin(path, token, true, true, false), "walk accepted without prerequisites");
        foreach (var reason in Enum.GetValues<WalkHazard>())
        {
            if (reason == WalkHazard.None) continue;
            Require(control.Begin(path, token, true, true, true) &&
                control.Step(token, 25, 0, default, 0, 0, false, _ => true) == WalkDecision.Forward &&
                control.Step(token, 25, 1, default, 0, reason, false, _ => true) == WalkDecision.Stopped, "walk cancel");
            control.Stop();
            Require(presses == releases, "unreleased or duplicated output");
        }
        using var failed = new WalkControl(_ => throw new InvalidOperationException("device"), () => releases++);
        Require(failed.Begin(path, token, true, true, true), "failed driver setup");
        try { failed.Step(token, 25, 0, default, 0, 0, false, _ => true); }
        catch (InvalidOperationException ex) when (ex.Message == "device") { }
        Require(releases == presses + 1, "output exception leaked movement");
        WalkDecision Tick(long ms, WalkHazard hazard = WalkHazard.None, bool clear = true) =>
            run.Sample(token, 25, ms, default, 0, hazard, false, _ => clear);
        foreach (var hazard in Enum.GetValues<WalkHazard>())
        {
            if (hazard == WalkHazard.None) continue;
            Begin();
            Require(Tick(0) == WalkDecision.Forward && Tick(1, hazard) == WalkDecision.Stopped &&
                !run.Active && Tick(2) == WalkDecision.Stopped, "continued after " + hazard);
        }
        Begin();
        Require(Tick(0) == WalkDecision.Forward && Tick(10, clear: false) == WalkDecision.Stopped &&
            Tick(20) == WalkDecision.Stopped, "stale clearance");
        Begin();
        Require(Tick(0) == WalkDecision.Forward && Tick(201) == WalkDecision.Stopped, "stale frame");
        Begin();
        for (int i = 0; i < 1000; i += 100) Require(Tick(i) == WalkDecision.Forward, "early stall");
        Require(Tick(1000) == WalkDecision.Replan && !run.Active, "no progress");
        Begin();
        for (int i=0;i<12;++i)
            Require(run.Sample(token,25,i*100,default,179-15*i,0,false,_=>true)==WalkDecision.TurnLeft,
                "turn still progressing");
        Require(run.Sample(token,25,1200,default,1,0,false,_=>true)==WalkDecision.Forward,"half turn aborted");
        Begin();
        Require(run.Sample(new object(), 25, 0, default, 0, 0, false, _ => true) == WalkDecision.Stopped, "target");
        Begin();
        Require(run.Sample(token, 26, 0, default, 0, 0, false, _ => true) == WalkDecision.Stopped, "old revision");
        Begin();
        Require(run.Sample(token, 25, 0, default, 0, 0, false, _ => throw new Exception()) == WalkDecision.Stopped,
            "clearance failure");
        Begin();
        WalkDecision Step(int i, int frame, double angle, bool arrived = false) =>
            run.Sample(token, 25, frame, path.Points[i], angle, 0, arrived, _ => true);
        Require(Step(0, 1, 30) == WalkDecision.TurnLeft && Step(0, 2, 0) == WalkDecision.Forward &&
            Step(1, 3, 0) == WalkDecision.TurnRight && Step(1, 4, 90) == WalkDecision.Forward &&
            Step(2, 5, 90) == WalkDecision.Forward && Step(3, 6, 90, true) == WalkDecision.Arrived &&
            !run.Active, "bend or arrival");
        var pair = new[] { default(WorldPoint), new WorldPoint(.5, 0, 0) };
        foreach (var segment in Enum.GetValues<Passage>())
        {
            var measured = RoutePlannerChecks.Surveyed(1, pair, segment);
            Require(run.Start(measured, token) == (segment is Passage.Walk or Passage.Bridge or Passage.Stairs), "unsafe path " + segment);
        }
        Require(!run.Start(RoutePlannerChecks.Surveyed(1, pair), token), "missing risk evidence");
        Require(!run.Start(RoutePlanner.Native(1, Array.Empty<WorldPoint[]>()), token), "unverified path");
        var dense = RoutePlanner.Native(25, new[] { new[] { default(WorldPoint),
            new WorldPoint(.1, 0, .15), new WorldPoint(.7, 0, 0) } });
        Require(!run.Start(dense, token) && !run.Active, "short elevated sample bypassed by walking tolerance");
        var flat = RoutePlanner.Native(25, new[] { new[] { default(WorldPoint),
            new WorldPoint(.1, 0, 0), new WorldPoint(.7, 0, 0) } });
        Require(run.Start(flat, token) &&
            run.Sample(token, 25, 0, default, 0, 0, false, p => p.X > .2) == WalkDecision.Stopped &&
            !run.Active && Tick(1) == WalkDecision.Stopped, "obstructed short sample skipped");
        Require(run.Start(flat, token) && Tick(2) == WalkDecision.Forward &&
            run.Sample(token, 25, 3, new WorldPoint(.55,0,0), 0, 0, true, _ => false) == WalkDecision.Stopped,
            "accepted arrival with lost support");
        Begin();
        Require(run.Sample(token, 25, 0, default, 0, 0, false, _ => { run.Stop(); return true; }) ==
            WalkDecision.Stopped && !run.Active, "continued after cancellation during probe");
    }
}

/// <summary>One explicit walk at a time. A driver owns only its own forward or turn request.</summary>
internal sealed class WalkControl : IDisposable
{
    private readonly WalkSimulation _run = new();
    private readonly Action<WalkDecision> _apply;
    private readonly Action _release;
    private bool _owned;
    public WalkControl(Action<WalkDecision> apply, Action release) => (_apply, _release) = (apply, release);

    public bool Begin(RouteResult path, object target, bool explicitRequest, bool routeVerified, bool controlVerified)
    {
        Stop();
        return explicitRequest && routeVerified && controlVerified && _run.Start(path, target);
    }

    public void Stop()
    {
        _run.Stop();
        if (!_owned) return;
        _owned = false;
        _release();
    }

    public WalkDecision Step(object target, long revision, long now, WorldPoint feet, double yaw,
        WalkHazard hazard, bool atStand, Func<WorldPoint, bool> clear)
    {
        try
        {
            var decision = _run.Sample(target, revision, now, feet, yaw, hazard, atStand, clear);
            if (decision is WalkDecision.Forward or WalkDecision.TurnLeft or WalkDecision.TurnRight)
            {
                _owned = true;
                _apply(decision);
                return _owned ? decision : WalkDecision.Stopped;
            }
            Stop();
            return decision;
        }
        catch { Stop(); throw; }
    }
    public void Dispose() => Stop();
}
