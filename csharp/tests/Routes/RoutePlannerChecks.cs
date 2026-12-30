using System;
using System.Collections.Generic;
using System.IO;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using WkAccess.Core.Input;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

internal static class RoutePlannerChecks
{
    private static readonly WorldPoint Zero = new(0, 0, 0);
    private static readonly WorldPoint[] Long = { Zero, new(0, 57.5, 0), new(5, 57.5, 0), new(5, 0, 0) };
    private static readonly WorldPoint[] Short = { Zero, new(-2.5, 0, 0), new(-2.5, 20, 0), new(0, 20, 0) };

    public static void Routes()
    {
        var memory = new LocalRouteIdentity(new NearbyId(1,"old",1), 10, "guid", "herb", NearbyKind.Herb, "save", 1);
        Require(memory.InWorld(1,10,"save",1) && !memory.InWorld(1,10,"save",2) &&
            !memory.InWorld(2,10,"save",1) && !memory.InWorld(1,10,"other",1) &&
            !memory.InWorld(1,20,"save",1), "cross-world cached route");
        var replacement = new NearbyId(1,"reloaded",2);
        Require(memory.Matches(replacement,"guid",NearbyKind.Herb) &&
            !memory.Matches(replacement,"different",NearbyKind.Herb) &&
            !memory.Matches(replacement,"guid",NearbyKind.Chest) &&
            !memory.Matches(new NearbyId(2,"reloaded",2),"guid",NearbyKind.Herb), "identity reused");
        memory.Remember(RoutePlanner.Native(1, new[] { Short }));
        Require(memory.Stand?.DistanceTo(Short[Short.Length-1]) == 0, "last confirmed stand");
        SurfaceChecks.Run();
        var a = RoutePlanner.Native(1, new[] { Long });
        var b = RoutePlanner.Native(2, new[] { Short });
        Require(a.Distance.WalkingMetres == 120 && b.Distance.WalkingMetres == 25, "detour distance");
        var best = RoutePlanner.Native(3, new[] { Long, Short, new[] { Zero, new WorldPoint(double.NaN, 1, 1) } });
        Require(best.Distance.WalkingMetres == 25 && best.Distance.Revision == 3, "nearest approach");
        Require(RoutePlanner.Native(4, Array.Empty<WorldPoint[]>()).Distance.State == RouteState.Unknown, "empty");
        SearchSurface();
        InteractionRestriction();
        var end = new WorldPoint(0, 0, 4);
        var ramp = new[] { Zero, new WorldPoint(3, 0, 4), end };
        var drop = new[] { Zero, end };
        var tags = new Dictionary<WorldPoint[], List<Passage>>
        {
            [ramp] = new() { Passage.Walk, Passage.Walk },
            [drop] = new() { Passage.Drop }
        };
        foreach (var alternatives in new[] { new[] { ramp, drop }, new[] { drop, ramp } })
        {
            var safe = RoutePlanner.Native(4, alternatives, tags);
            Require(safe.Distance.WalkingMetres == 8 && !safe.HasRisk && safe.Points[1].X == 3,
                "the hazardous shortcut replaced the supported detour");
        }
        Require(RoutePlanner.Native(5, new[] { new[] { end, Zero } }, tags).Distance.State == RouteState.Unknown,
            "reverse path inferred");
        Require(RoutePlanner.Native(6, new[] { new[] { Zero, end } }, tags).Distance.State == RouteState.Unknown,
            "different survey with coincident coordinates");
        Require(Surveyed(7, new[] { Zero, Zero, end }, Passage.Drop, Passage.Walk).Distance.State == RouteState.Unknown,
            "zero-length action marker became ordinary walking");
        Require(Surveyed(7, drop, (Passage)999).Distance.State == RouteState.Unknown, "unknown surface tag");
        Require(Surveyed(8, new[] { Zero }).Distance.WalkingMetres == 0, "on stand");
        var f = new RouteFollower(b);
        Require(f.Update(Zero, true) == RouteProgress.OnRoute && f.ToNext == 2.5 && f.Remaining == 25, "wrong start");
        Require(f.Update(Short[1], false) == RouteProgress.OnRoute && f.ToNext == 20 && f.Remaining == 22.5, "turn");
        f.Update(Short[2], true);
        Require(f.Update(Short[3], false) != RouteProgress.VerifiedArrival && f.Replan &&
            f.Cue == RouteCue.CheckStand, "arrived at adjacent chest");
        var good = new RouteFollower(b);
        foreach (var p in Short) good.Update(p, true);
        Require(good.State == RouteProgress.VerifiedArrival && good.Remaining == 0, "missed verified arrival");
        Require(good.Update(Short[3], false) == RouteProgress.Unknown && good.Replan && good.Remaining == null,
            "arrival outlived the native stand while waiting for a shrine handoff");
        var below = new RouteFollower(b);
        Require(below.Update(new WorldPoint(0,0,-4),true) == RouteProgress.ClearlyOffRoute &&
            below.Next == null && below.Replan, "reported wrong floor");
        Require(new RouteFollower(a).Update(Long[3],true) != RouteProgress.VerifiedArrival, "skipped wall");
        Require(new RouteFollower(a).Update(Zero,true,false) == RouteProgress.Unknown, "stale route");
        DenseSamples();
        WalkingWhilePlanning();
        LastApproach();
    }

    internal static RouteResult Surveyed(long revision, WorldPoint[] points, params Passage[] survey) =>
        RoutePlanner.Native(revision, new[] { points },
            new Dictionary<WorldPoint[], List<Passage>> { [points] = new(survey) });

    private static void InteractionRestriction()
    {
        var list = new NearbyTargets();
        list.SetPlayer(Zero);
        var id = new NearbyId(list.Scene, "gate", 1);
        NearbyTarget Gate(bool missing) => list.Observe(id, "山门", new WorldPoint(2,0,0),
            NearbyCategory.Interaction, NearbyKind.Mechanism, 2, true, missingItem:missing)!;
        var gate = Gate(false);
        Require(list.Browse(NearbyCategory.Interaction, 1) == gate && list.StartNavigation(id),
            "missing gate");
        var first = list.TakeRoute(id)!.Value;
        Require(list.ApplyRoute(id, RouteDistance.Verified(first.Revision, 2)) && list.Following(first),
            "could not approach unlocked gate");
        Gate(true);
        var blocked = gate.Route;
        list.SetPlayer(new WorldPoint(0,1,0));
        list.RefreshRoutes();
        var text = ReaderChecks.Labels;
        var line = NearbyTargets.Label(text, new DirectionText(text), Zero, gate, false);
        Require(gate.MissingItem && !gate.IsInteractable && blocked.State == RouteState.Blocked &&
            blocked.Revision > first.Revision && gate.Route.Revision == blocked.Revision &&
            line.Contains("山门") && line.Contains("北") && line.Contains(text["nearby.missingItem"]) &&
            !line.Contains(text["nearby.blocked"]) && gate.Route.WalkingMetres == null &&
            list.Selected == gate && list.Navigation == gate &&
            !list.ReportProgress(first, 1) && list.TakeRoute(id, true) == null && list.TakeRoutes(5).Count == 0,
            "item condition erased the bearing, claimed a road closure or allowed stale progress");
        var other = list.Observe(new NearbyId(list.Scene, "other", 1), "山门", gate.Position,
            NearbyCategory.Interaction, NearbyKind.Mechanism, 2)!;
        var probe = list.TakeRoute(other.Id)!.Value;
        var unknown = RoutePlanner.Native(probe.Revision, Array.Empty<WorldPoint[]>()).Distance;
        Require(list.ApplyRoute(other.Id, unknown) && other.Route.State == RouteState.Unknown &&
            !other.MissingItem && other.UnavailableKey == "nearby.unknown", "restriction leaked to a nearby actor");
        Gate(false);
        var late = list.TakeRoute(id)!.Value;
        Gate(true);
        Require(!list.ApplyRoute(id, RouteDistance.Verified(late.Revision, 1)) &&
            gate.Route.State == RouteState.Blocked, "late path overrode an item requirement");
        Gate(false);
        var fresh = list.TakeRoute(id)!.Value;
        Require(fresh.Revision > late.Revision && gate.Route.State == RouteState.Unknown &&
            list.ApplyRoute(id, RouteDistance.Verified(fresh.Revision, 3)) &&
            list.Following(fresh) && gate.Route.WalkingMetres == 3, "did not recheck after acquiring the item");

        // Two actors can occupy the same radius. Being near this gate does not mean it owns the prompt.
        var near = list.TakeRoute(id, true)!.Value;
        Require(list.ApplyRoute(id, RouteDistance.Verified(near.Revision, 0), awaitingSelection: true) &&
            gate.Route.State == RouteState.Unknown && gate.Route.WalkingMetres == null &&
            !list.Following(near) && gate.UnavailableKey == "route.cue.CheckStand" &&
            !list.ReportProgress(near, 0) && list.Navigation == gate && list.TakeRoutes(3).Count == 0,
            "overlapping interaction became a zero-metre route or scheduled an immediate background retry");
        var confirmed = list.TakeRoute(id, true)!.Value;
        Require(list.ApplyRoute(id, RouteDistance.Verified(confirmed.Revision, 0)) &&
            list.Following(confirmed) && gate.Route.WalkingMetres == 0 && gate.UnavailableKey != "route.cue.CheckStand",
            "native selection could not confirm a previous near miss");
    }

    // Exercise the production memory-mapped reader and resumable A* even without the optional full map.
    private static void SearchSurface()
    {
        string file = Path.GetTempFileName();
        try
        {
            using (var writer = new BinaryWriter(File.Create(file)))
            {
                const int count = 7;
                writer.Write(0x3146525553414b57L);
                writer.Write(21393610);
                writer.Write(1); // one package
                writer.Write(10);
                writer.Write(1); // one grid cell
                writer.Write(count);
                writer.Write(count);
                writer.Write(0);
                writer.Write(0);
                writer.Write(0);
                writer.Write(count);
                for (int i=0; i<count; ++i) writer.Write(i);
                void Vertex(float x, float y, float z, int neighbor)
                {
                    writer.Write(x); writer.Write(y); writer.Write(z); writer.Write(neighbor);
                }
                void Tile(float x, float z, int left, int right)
                {
                    writer.Write(4);
                    Vertex(x, 0, z, -1);
                    Vertex(x+1, 0, z, right);
                    Vertex(x+1, 1, z, -1);
                    Vertex(x, 1, z, left);
                    Vertex(0, 0, 0, -1);
                    Vertex(0, 0, 0, -1);
                }
                Tile(0, 0, -1, 1);
                Tile(1, 0, 0, 2);
                Tile(2, 0, 1, 3);
                Tile(3, 0, -1, -1); // unpaired portal
                Tile(0, 4, -1, -1);
                Tile(0, 6, -1, -1);
                Tile(0, 6.02f, -1, -1);
            }
            using var map = new SurfaceMap(file);
            var from = new WorldPoint(.5, .5, 0);
            var to = new WorldPoint(2.5, .5, 0);
            var path = map.Begin(10, from, to)!;
            Require(!path.Advance(1) && path.Expanded == 1 && path.Proposal == null, "partial route");
            Require(path.Advance(2) && path.Proposal is { Length: 4 } points && points[0].X == .5 &&
                points[1].X == 1 && points[2].X == 2 && points[3].X == 2.5, "portal order or resume");
            void Disconnected(WorldPoint a, WorldPoint b)
            {
                var missing = map.Begin(10, a, b);
                Require(missing != null && missing.Advance(8) && missing.Proposal == null, "invented connection");
            }
            var isolated = new WorldPoint(3.5, .5, 0);
            Disconnected(from, isolated);
            Disconnected(isolated, from);
            Disconnected(from, new WorldPoint(.5, .5, 4));
            Require(map.Begin(10, from, new WorldPoint(.5, .5, 6.01)) == null &&
                map.Begin(11, from, to) == null, "ambiguous floor or other map");
        }
        finally { File.Delete(file); }
    }

    private static void LastApproach()
    {
        var stand = new WorldPoint(.30, 0, 0);
        var path = RoutePlanner.Native(15, new[] { new[] { Zero, stand } });
        var approach = new RouteFollower(path);
        int probes = 0;
        bool Check(WorldPoint sample) { ++probes; return sample.DistanceTo(stand) == 0; }
        Require(approach.Update(Zero, false, true, 0, Check) == RouteProgress.OnRoute &&
            !approach.Replan && approach.NextSample?.X == stand.X && approach.Cue == RouteCue.None &&
            approach.ToNext == .30 && approach.Remaining == .30 && probes == 1,
            "the last 30 cm were discarded before validating the approach to an unavailable stand");
        Require(approach.Update(new WorldPoint(.28,0,0), true) == RouteProgress.VerifiedArrival &&
            approach.Remaining == 0, "the native selection did not confirm arrival");
        var blocked = new RouteFollower(path);
        Require(blocked.Update(Zero, false, true, 0, _ => false) == RouteProgress.Unknown &&
            blocked.Replan && blocked.Next == null && blocked.Remaining == null && blocked.Cue == RouteCue.None,
            "the blocked final step suggested a stand");
        var adjacent = new RouteFollower(path);
        Require(adjacent.Update(stand, false) == RouteProgress.Unknown && adjacent.Replan &&
            adjacent.Cue == RouteCue.CheckStand, "missing selection at the exact stand was treated as arrival");
        Require(new RouteFollower(path).Update(Zero, true) == RouteProgress.VerifiedArrival,
            "a usable native stand within the original arrival tolerance was missed");
    }

    private static void WalkingWhilePlanning()
    {
        CheckGroundCamera();
        Require(WalkClearance.OriginFits(95,12,true,true,2), "manual search lost an uphill stride");
        Require(!WalkClearance.OriginFits(95,12,true,false,2) && !WalkClearance.OriginFits(10,3,true,false,2),
            "manual search tolerance leaked into automatic movement");
        Require(!WalkClearance.OriginFits(3,0,false,true,2) && !WalkClearance.OriginFits(0,3,false,false,2),
            "teleport or shrine distance inherited a moving origin");
        Require(!WalkClearance.OriginFits(601,0,true,true,2) && !WalkClearance.OriginFits(0,151,true,true,2) &&
            !WalkClearance.OriginFits(double.NaN,0,true,true,2), "invalid search origin");
        var line = new WorldPoint[21];
        for (int i = 0; i < line.Length; ++i) line[i] = new WorldPoint(i * .4, 0, 0);
        var route = RoutePlanner.Native(15, new[] { line });
        // The inner gate log lost its second segment at 1.04 metres with a 6 cm height difference.
        var drift = new WorldPoint(-.64,0,.06);
        var reconnect = new RouteFollower(route);
        var shortStep = new WorldPoint(.1,0,0);
        Require(reconnect.Update(drift,false,true,100,p=>p.DistanceTo(shortStep)<.001,
            p=>p.DistanceTo(line[1])<.001 ? shortStep : null) == RouteProgress.OnRoute &&
            reconnect.NextSample?.X == .1 && reconnect.CurrentPoint==0 && !reconnect.Replan,
            "failed to rejoin adjacent walk from gate log");
        foreach (var invalid in new WorldPoint?[] { null, line[1], new(-1,0,0) })
        {
            var bad = new RouteFollower(route);
            bad.Update(drift,false,true,100,_=>true,_=>invalid);
            Require(bad.Replan && bad.NextSample==null, "unverified connector steered the camera");
        }
        var wall = new RouteFollower(route);
        wall.Update(drift,false,true,100,_=>false,_=>shortStep);
        Require(wall.Replan && wall.UnsafeStep && wall.Next == null, "connector crossed an obstacle");
        var stable = new RouteFollower(route);
        stable.Update(Zero,false,true,100,_=>true);
        stable.AimAlongRun(Zero,_=>false);
        Require(stable.NextSample?.X == .4, "blocked lookahead stole the guide");
        stable.AimAlongRun(Zero,_=>true);
        Require(stable.NextSample?.X == .8 && stable.CurrentPoint==0, "lookahead advanced the path");
        var walk = new WalkSimulation();
        var key = new object();
        Require(walk.Start(route,key) && walk.Sample(key,15,120,Zero,0,WalkHazard.None,false,
            _=>true,stable) == WalkDecision.Forward, "walk and guidance lost their common sample");
        var live = new RouteFollower(route);
        int checks = 0;
        WorldPoint probed = default;
        bool Probe(WorldPoint target) { ++checks; probed = target; return true; }
        Require(live.Update(Zero, false, true, 0, Probe) == RouteProgress.OnRoute, "first sample missing");
        for (int i = 2; i <= 16; ++i)
        {
            var feet = new WorldPoint(i * .4, .3, 0);
            Require(live.Update(feet, false, true, i * 60, Probe) == RouteProgress.OnRoute &&
                live.NextSample?.X > feet.X && probed.X == live.NextSample?.X &&
                probed.DistanceTo(feet) <= 1 && !live.UnsafeStep && !live.Replan,
                "ordinary walking on a parallel track pointed backwards or triggered a danger warning");
        }
        int before = checks;
        live.Suspend();
        Require(live.Next == null && live.NextSample == null && live.Remaining == null &&
            live.State == RouteProgress.Unknown && !live.Replan, "lost floor still had a cue");
        Require(live.Update(new WorldPoint(6.4,.3,0),false,true,961,Probe) == RouteProgress.OnRoute &&
            checks == before + 1, "resumed with cached clearance");
        var late = new RouteFollower(route);
        Require(late.Update(new WorldPoint(3.2,.3,0),false,true,100,Probe) == RouteProgress.OnRoute &&
            probed.X > 3.2 && late.Remaining < 5.1, "multi-frame query went back to the old origin");
        var blocked = new RouteFollower(route);
        Require(blocked.Update(new WorldPoint(3.2,.3,0),false,true,100,_=>false) == RouteProgress.Unknown &&
            blocked.UnsafeStep && blocked.Next == null, "reconnection ignored live collision");
        var outside = new RouteFollower(route);
        Require(outside.Update(new WorldPoint(-.65,0,0),false,true,100,_=>throw new Exception("probe beyond one metre")) ==
            RouteProgress.Unknown && outside.Replan && !outside.UnsafeStep && outside.Next == null,
            "distance limit was reported as unsafe terrain");
        var turn = new[] { Zero, line[1], new WorldPoint(.4,.4,0), new(.8,.4,0), new(1.2,.4,0), new(1.6,.4,0) };
        var other = new RouteFollower(RoutePlanner.Native(16, new[] { turn }));
        other.Update(turn[5],false,true,100,Probe);
        Require(other.Replan && other.CurrentPoint == 0 && other.Next == null, "reconnected across a bend");
        var bend = RoutePlanner.Native(19, new[] { turn });
        var corner = new WorldPoint(.7, 0, 0);
        var safeTurn = new RouteFollower(bend);
        safeTurn.Update(Zero,false,true,0,Probe);
        int beforeTurn = checks;
        Require(safeTurn.Update(corner,false,true,50,Probe) == RouteProgress.OnRoute &&
            checks == beforeTurn + 2 && probed.Y == .4 && safeTurn.CurrentPoint == 1,
            "offset corner must verify both the bend and outgoing step");
        foreach (bool beforeBend in new[] { true, false })
        {
            var unsafeTurn = new RouteFollower(bend);
            unsafeTurn.Update(Zero,false,true,0,Probe);
            unsafeTurn.Update(corner,false,true,50,p=>beforeBend ? p.Y != 0 : p.Y == 0);
            Require(unsafeTurn.UnsafeStep && unsafeTurn.Replan && unsafeTurn.NextSample == null,
                "a blocked bend or outgoing segment retained a cue");
        }
        var still = new RouteFollower(bend);
        still.Update(corner,false,true,0,Probe);
        still.Update(corner,false,true,50,Probe);
        Require(still.CurrentPoint == 0, "stationary camera advanced through a corner");
        foreach (var kind in new[] { Passage.Bridge, Passage.Stairs, Passage.Jump, Passage.Drop })
        {
            var marked = new List<Passage>();
            for (int i = 1; i < line.Length; ++i) marked.Add(i == 3 ? kind : Passage.Walk);
            var path = new RouteFollower(new RouteResult(17, 8, line, marked));
            path.Update(new WorldPoint(3.2,.3,0),false,true,100,Probe);
            Require(path.Replan && path.CurrentPoint < 2 && path.Next == null, "skipped a passage boundary");
        }
        var slope = new WorldPoint[21];
        for (int i = 0; i < slope.Length; ++i) slope[i] = new WorldPoint(i * .4,0,i * .06);
        var uphill = new RouteFollower(RoutePlanner.Native(18,new[] { slope }));
        Require(uphill.Update(new WorldPoint(2,.3,.3),false,true,100,Probe) == RouteProgress.OnRoute &&
            probed.X > 2 && probed.Z > .3, "ordinary uphill search retained its old start");
        var offFloor = new RouteFollower(route);
        offFloor.Update(new WorldPoint(3.2,.3,1),false,true,100,Probe);
        Require(offFloor.Replan && offFloor.Next == null, "reconnected from another floor");
        var automatic = new WalkSimulation();
        Require(automatic.Start(route,route) && automatic.Sample(route,15,100,new WorldPoint(3.2,.3,0),0,
            WalkHazard.None,false,_=>true) == WalkDecision.Stopped, "late guidance armed stale movement");
    }

    private static void CheckGroundCamera()
    {
        var c = new CameraFollow();
        var owner = new object();
        c.Begin(owner);
        var east = new WorldPoint(0,3,0);
        double? Turn(double yaw, WorldPoint? p, bool manual = false) =>
            c.Tick(owner,Zero,p,yaw,yaw,.025,true,true,manual);
        Require(!CameraFollow.PhysicalTurn(0,0,.1f,0) && CameraFollow.PhysicalTurn(1,0,0,0) &&
            CameraFollow.PhysicalTurn(0,0,0,.5f), "physical camera input");
        Require(Turn(0,null) == null && Turn(0,east) == 6 && Turn(120,east) == -6, "bounded native yaw");
        Require(Turn(179,new(-1,-.1,0)) > 0 && Turn(-179,new(-1,.1,0)) < 0, "long turn across seam");
        Require(Turn(0,east,true)==null && Turn(0,east)==null && c.TakenOver, "manual takeover lost");
        Require(!c.Refresh(new object(),true) && c.Refresh(owner,true) && Turn(0,east)>0, "Tab did not recover");
        Require(c.SetCombat(owner,true) && Turn(0,east)==null && c.SetCombat(owner,false) &&
            Turn(0,null)==null && Turn(0,east)>0, "combat recovery replayed stale yaw or lost the route");
        var text = new DirectionText(ReaderChecks.Labels);
        Require(text.Direct(Zero,east,0)=="直线方位；右；3米" && text.Direct(Zero,east,90)=="直线方位；前；3米"
            && text.Direct(Zero,Zero,0)==null, "destination direction was confused with a verified route");
    }

    private static void DenseSamples()
    {
        // NativeWalkQuery yields adjacent ground samples. A long frame can straddle more than one.
        var points = new[] { Zero, new WorldPoint(.3,0,0), new(.6,0,0), new(.9,0,0),
            new(1.2,0,0), new(1.5,0,0), new(1.8,0,0), new(2.1,0,0) };
        var follow = new RouteFollower(RoutePlanner.Native(10, new[] { points }));
        follow.Update(Zero, false);
        Require(follow.Update(points[3], false) == RouteProgress.OnRoute &&
            follow.NextSample?.X == 1.2 && Math.Abs(follow.Remaining!.Value - 1.2) < 1e-8,
            "a skipped straight sample sent the ground check backwards or inflated the remaining route");
        var bend = new[] { Zero, points[1], new WorldPoint(.3,1,0), new(1,1,0) };
        var turning = new RouteFollower(RoutePlanner.Native(11, new[] { bend }));
        turning.Update(points[3], false);
        Require(turning.NextSample?.X == .3 && turning.NextSample?.Y == 0, "advanced past an unvisited turn");
        var otherFloor = new RouteFollower(RoutePlanner.Native(12, new[] { points }));
        Require(otherFloor.Update(new WorldPoint(.9,0,3), true) == RouteProgress.ClearlyOffRoute &&
            otherFloor.NextSample == null, "advanced a sample from another floor");

        int checks = 0;
        bool Probe(WorldPoint sample) { ++checks; return sample.X < .6; }
        var path = new RouteFollower(RoutePlanner.Native(13, new[] { points }));
        path.Update(Zero, false, true, 0, Probe);
        path.Update(Zero, false, true, 99, Probe);
        Require(checks == 1 && path.NextSample?.X == .3, "repeated the same ground test too early");
        var direction = new DirectionText(ReaderChecks.Labels);
        Require(direction.Heading(path, Zero, -90) == $"右；{.3:0.#}米" &&
            direction.Progress(path, "山门", Zero, -90) == $"山门；引导点；右；{2.1:0.#}米；剩余{2.1:0.#}米；路线总长{2.1:0.#}米",
            "heading must match the adjacent sonar sample while progress retains the whole route");
        Require(direction.Heading(path, Zero, double.NaN) == null &&
            direction.Heading(path, points[1], 0) == null && direction.Heading(otherFloor, Zero, 0) == null,
            "announced a heading without a valid bearing or floor");
        path.Update(Zero, false, true, 100, Probe);
        Require(checks == 2, "did not revisit the same support after 100 ms");
        Require(path.Update(points[1], false, true, 101, Probe) == RouteProgress.Unknown &&
            direction.Heading(path, points[1], 0) == null &&
            checks == 3 && path.Replan && path.Next == null && path.NextSample == null &&
            path.Remaining == null && path.ToNext == null && path.Grade == Grade.Unknown,
            "new sample inherited the previous ground check or retained guidance after losing support");
        var blocked = new RouteFollower(RoutePlanner.Native(14, new[] { bend }));
        blocked.Update(Zero, false, true, 0, _ => false);
        Require(blocked.Replan && blocked.Cue == RouteCue.None, "a turn was announced before checking its approach");
    }

    public static void Cues()
    {
        var f = new RouteFollower(RoutePlanner.Native(1, new[] { Short }));
        f.Update(Zero,false);
        Require(f.Cue == RouteCue.Left && f.ApproachingTurn, "left turn");
        f.Update(Zero,false);
        Require(f.Cue == RouteCue.None && f.ApproachingTurn, "repeat or premature cancellation");
        f.Update(Short[1], false);
        Require(!f.ApproachingTurn, "turn still active after passing the corner");
        var square = new[] { Zero, new WorldPoint(1,0,0), new(1,1,0), new(0,1,0) };
        var consecutive = new RouteFollower(RoutePlanner.Native(2, new[] { square }));
        foreach (var point in new[] { square[0], square[1] })
        {
            consecutive.Update(point, false);
            Require(consecutive.ApproachingTurn && consecutive.Cue == RouteCue.Right, "a second right turn went missing");
        }
        var mid = new WorldPoint(10,0,0);
        var end = new WorldPoint(13,0,0);
        var stairs = new[] { Zero, new WorldPoint(2,0,1.5), new(4,0,3) };
        var approach = new RouteFollower(Surveyed(43, stairs, Passage.Walk, Passage.Stairs));
        approach.Update(Zero,false);
        Require(approach.Cue == RouteCue.StairsUp && approach.Grade == Grade.Unknown, "stairs and grade overlapped");
        approach.Update(Zero,false);
        Require(approach.Cue == RouteCue.None && approach.Grade == Grade.Unknown,
            "the same staircase generated a duplicate generic grade on the second frame");
        ContinuousPassages();
        var lane = new[] { Zero,new WorldPoint(1,0,0),new(2,0,0),new(3,0,0),new(4,0,.2) };
        var survey = new Dictionary<WorldPoint[], List<Passage>>
            { [lane] = new() { Passage.Bridge,Passage.Bridge,Passage.Walk,Passage.Stairs } };
        var result = RoutePlanner.Native(36,new[]{lane},survey);
        var live = new RouteFollower(result);
        live.Update(Zero,false);
        Require(live.Cue==RouteCue.Bridge && new WalkSimulation().Start(result,new object()),"verified bridge and stairs");
        live.Update(lane[2],false);
        Require(live.Cue==RouteCue.LeaveBridge,"bridge exit not reported");
        live.Update(lane[3],false);
        Require(live.Cue==RouteCue.StairsUp,"native stairs lost");
        survey[lane].RemoveAt(0);
        Require(RoutePlanner.Native(36,new[]{lane},survey).Distance.WalkingMetres==null,"incomplete terrain alignment");
        foreach (var kind in new[] { Passage.Jump, Passage.Drop, Passage.Lift, Passage.Slide, Passage.Squeeze, Passage.Breakable })
        {
            var walk = new RouteFollower(Surveyed(42, new[] { Zero, mid, end }, Passage.Bridge, kind));
            walk.Update(Zero,false);
            Require(walk.Cue == RouteCue.Bridge,"bridge");
            walk.Update(new WorldPoint(3,.3,0),false);
            Require(walk.Cue == RouteCue.AdjustLeft,"centre line");
            walk.Update(mid,false);
            Require(walk.Cue.ToString() == kind.ToString() && walk.Next == null, "manual action");
            walk.Update(mid,false);
            Require(walk.Cue == RouteCue.None, "repeated action");
            walk.Update(end,true);
            Require(walk.Replan && walk.State != RouteProgress.VerifiedArrival,"verify landing");
        }
    }

    private static void ContinuousPassages()
    {
        var end = new WorldPoint(5,0,1);
        var stairs = new[] { Zero, new WorldPoint(1,0,.5), new(2,0,1), new(3,0,1), new(4,0,1.5), end };
        var steps = new RouteFollower(Surveyed(44, stairs, Passage.Stairs, Passage.Stairs,
            Passage.Stairs, Passage.Stairs, Passage.Stairs));
        var cues = new[] { RouteCue.StairsUp, RouteCue.None, RouteCue.None, RouteCue.None, RouteCue.StairsDown };
        for (int i = 0; i < cues.Length; ++i)
        {
            steps.Update(stairs[i],false);
            Require(steps.Cue == cues[i] && steps.Grade == Grade.Unknown,
                $"continuous stair sample {i} repeated a cue or guessed descent on a flat landing");
        }
        var bridge = new[] { Zero, new WorldPoint(1,0,0), new(2,0,0), new(3,0,0), new(4,0,0), end };
        var crossing = new RouteFollower(Surveyed(45, bridge, Passage.Bridge, Passage.Bridge,
            Passage.Bridge, Passage.Bridge, Passage.Bridge));
        var sides = new[] { 0, 0, .25, .25, -.25 };
        var adjustments = new[] { RouteCue.Bridge, RouteCue.None, RouteCue.AdjustLeft, RouteCue.None, RouteCue.AdjustRight };
        for (int i = 0; i < sides.Length; ++i)
        {
            crossing.Update(new WorldPoint(i,sides[i],0),false);
            Require(crossing.Cue == adjustments[i], $"unexpected bridge correction at sample {i}");
        }
    }
}
