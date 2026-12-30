using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

// Offline only. Never create a player, invoke a game delegate, or infer live clearance from a mesh.
internal sealed class NavigationFeasibilityChecks
{
    private readonly List<string> _report = new() { "局部样本\t采样上限厘米\t相邻最大高差厘米\t启动筛查\t第一帧模拟" };
    private readonly Dictionary<int, int> _started = new() { [30] = 0, [40] = 0 };
    private readonly Dictionary<int, int> _moving = new() { [30] = 0, [40] = 0 };

    public void Probe(string key, WorldPoint[] proposal)
    {
        // Real gameplay samples both capsule size and step height at runtime. Two hypothetical
        // spacings demonstrate sensitivity to sampling. Interpolated Z cannot prove footing.
        foreach (int cm in new[] { 30, 40 })
        {
            var points = new List<WorldPoint> { proposal[0] };
            double largest = 0;
            for (int i=1; i<proposal.Length; ++i)
            {
                var a=proposal[i-1];
                var b=proposal[i];
                int n=(int)Math.Ceiling(a.DistanceTo(b)*100/cm);
                for (int j=1; j<=n; ++j)
                {
                    double t=j/(double)n;
                    var p=new WorldPoint(a.X+(b.X-a.X)*t,a.Y+(b.Y-a.Y)*t,a.Z+(b.Z-a.Z)*t);
                    largest=Math.Max(largest,Math.Abs(p.Z-points[^1].Z));
                    points.Add(p);
                }
            }
            var path=RoutePlanner.Native(1,new[] {points.ToArray()});
            var run=new WalkSimulation();
            var identity=new object();
            bool start=run.Start(path,identity);
            string first="未启动";
            if (start)
            {
                ++_started[cm];
                Require(largest<=.25,"accepted excessive step height");
                for (int i = 1; i < points.Count; i++)
                {
                    double dz = Math.Abs(points[i].Z - points[i-1].Z);
                    Require(dz <= .05 || dz <= .65 * points[i].DistanceTo(points[i-1]),
                        "accepted near-vertical ordinary step");
                }
                var decision=run.Sample(identity,1,0,points[0],0,WalkHazard.None,false,_=>true);
                first=decision switch
                {
                    WalkDecision.Forward => "前进",
                    WalkDecision.TurnLeft => "左转",
                    WalkDecision.TurnRight => "右转",
                    WalkDecision.Replan => "需重算",
                    WalkDecision.Stopped => "停止",
                    _ => throw new InvalidOperationException("arrival without an interaction stand")
                };
                if (decision==WalkDecision.Replan)
                {
                    var guide=new RouteFollower(path);
                    guide.Update(points[0],false);
                    if (guide.NextSample is { } next && Math.Abs(next.Z-points[0].Z)>.05)
                        first="需重算，下一引导点相对脚下高差超过五厘米";
                }
                if (decision is WalkDecision.Forward or WalkDecision.TurnLeft or WalkDecision.TurnRight)
                {
                    ++_moving[cm];
                    Require(run.Sample(identity,1,16,points[0],0,WalkHazard.PlayerInput,false,_=>true)==WalkDecision.Stopped &&
                        !run.Active,"takeover failed on surface proposal");
                }
                Require(run.Start(path,identity) &&
                    run.Sample(identity,1,0,points[0],0,WalkHazard.Edge,false,_=>true)==WalkDecision.Stopped &&
                    !run.Active,"edge warning failed to suppress simulated start");
            }
            _report.Add(FormattableString.Invariant($"{key}\t{cm}\t{largest*100:0.000000}\t{(start?"通过":"未通过")}\t{first}"));
        }
    }

    public void Report(string folder, int count)
    {
        Require(_report.Count==1+2*count,"incomplete local walk screening");
        File.WriteAllLines(Path.Combine(folder,"walk-screen.tsv"),_report);
        foreach (int cm in _started.Keys)
            Console.WriteLine($"Walk geometry only ({cm} cm): {_started[cm]}/{count} accepted at start, {_moving[cm]} initial forward or turn decisions.");
    }

    public static void ShrinePairs(string save)
    {
        foreach (int unit in new[]{1001,1008,1009,1014,1023})
        {
            int id=unit*100+1;
            Require(ShrineJourneyState.ImmediateAction(unit,id,unit,id,2,0) &&
                !ShrineJourneyState.ImmediateAction(unit,id,unit,id,2,1) &&
                !ShrineJourneyState.ImmediateAction(unit,id,unit,id,10,0) &&
                !ShrineJourneyState.ImmediateAction(unit,id,unit,id+1,2,0) &&
                !ShrineJourneyState.ImmediateAction(unit,id,unit+1,id,2,0),"dynamic shrine action replacement");
        }
        // Keep real station/map keys. Names, unlocks, control, callback order and landing are fixtures.
        var stations=StoryCatalog.Default.Stations.Where(s=>s.HasAnchor)
            .DistinctBy(s=>(s.MapId,s.ShrineId)).ToArray();
        var points=stations.Select(s=>new TravelPoint(s.ShrineId,s.MapId,s.MapId,s.Id,"map","area")).ToArray();
        Require(points.Length==83 && points.Select(x=>x.Id).Distinct().Count()==points.Length,"shrine key collision");
        int same=0,cross=0;
        var state=new ShrineJourneyState(ReaderChecks.Labels,()=>{});
        var ground=new WorldPoint(1,2,3);
        foreach(var station in stations)
        {
            var trip=new MapJourney(station,save,0);
            var destination=trip.Landing(points,ShrinePreference.Time);
            Require(destination?.Id==station.ShrineId && destination.MapId==station.MapId,
                "planning lost preferred station "+station.Id);
            foreach (var source in points)
            {
                if (source.Id==destination!.Id) continue;
                if (source.MapId==destination.MapId) ++same; else ++cross;
                var allowed=new[] { destination };
                var plan=ShrineRoute.Compare(RouteDistance.Unknown(1),
                    new[] {new ShrineLeg(source,RouteDistance.Verified(1,0))},
                    new[] {new ShrineLeg(destination,RouteDistance.Unknown(1))},allowed);
                void Open()
                {
                    state.Cancel();
                    Require(state.Begin(trip.Goal,source.MapId,destination.MapId,plan) &&
                        state.AtShrine(source,allowed)!=null && !state.Confirmed,"menu opening confirmed travel");
                }
                Open();
                Require(!state.Confirm(destination.Id,Array.Empty<TravelPoint>()) &&
                    state.Phase==ShrinePhase.Paused,"withdrawn shrine accepted");
                Open();
                Require(state.Confirm(destination.Id,allowed),"permitted selection rejected");
                  Open();
                  long stale = state.Attempt;
                  Require(state.ClaimOpening(stale,source,allowed) &&
                      state.ClaimTransfer(stale,source,Array.Empty<TravelPoint>())==null &&
                      !state.Confirmed,"permission withdrawn during opening");
                  state.Cancel();
                  Require(state.Begin(trip.Goal,source.MapId,destination.MapId,plan) &&
                      !state.ClaimOpening(state.Attempt,source,allowed) &&
                      state.AtShrine(source,null)!=null,"route preview triggered interaction");
                var attempt=state.Attempt;
                  Require(!state.ClaimOpening(stale,source,allowed) &&
                      !state.ClaimOpening(attempt,destination,allowed) &&
                      !state.ClaimOpening(attempt,source,new[]{destination,destination}) &&
                      state.ClaimOpening(attempt,source,allowed) &&
                      !state.ClaimOpening(attempt,source,allowed) &&
                      state.ClaimTransfer(attempt,source,allowed)==null &&
                      state.AtShrine(source,allowed)!=null &&
                      state.ClaimTransfer(stale,source,allowed)==null &&
                      state.ClaimTransfer(attempt,destination,allowed)==null &&
                      state.ClaimTransfer(attempt,source,allowed)==destination.Id &&
                      state.ClaimTransfer(attempt,source,allowed)==null && state.Confirmed,
                      "automatic transfer must match the current origin and destination exactly once");
                state.Requested(attempt,destination.Id);
                state.Triggered(attempt,true);
                state.Finish(attempt);
                Require(state.Recheck(save,0,false,destination.MapId,destination.Id,ground,station.Id)==null &&
                    state.Recheck(save,0,true,destination.MapId,destination.Id,ground,station.Id) is { } resumed &&
                    resumed.Goal.Id==station.Id && resumed.MapId==trip.ApproachMap &&
                    state.Recheck(save,0,true,destination.MapId,destination.Id,ground,station.Id)==null,
                    "resumed early, lost goal or resumed twice");
            }
        }
        Require(same+cross==83*82,"missing shrine pair");
        Console.WriteLine($"Shrine event simulation: {same} same-map, {cross} cross-map pairs, revoked and confirmed variants.");
    }
}
