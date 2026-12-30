using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using WkAccess.Core.Input;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

internal static class SurfaceChecks
{
    private static void Valley(SurfaceMap map)
    {
        // HFM02_PersistentLevel #317 (teleport marker), #358 (rebirth pose)
        // and a split border between Valley faces 15037 and 15020. These are
        // geometry-only test positions, not confirmed live contact points.
        var outside=new WorldPoint(-1249.92914,-345.8769,91.1);
        var goal=new WorldPoint(-1178.35377155,-210.38505614,53.5357);
        var west=new WorldPoint(-1265.2,-189.6,55.91);
        var east=new WorldPoint(-1264.1,-189.6,55.84);
        WorldPoint[]? Search(SurfaceMap.Corridor? route)
        {
            if (route==null) return null;
            while (!route.Advance(48))
                if (route.Expanded>50000) throw new InvalidOperationException("Valley search runaway");
            return route.Proposal;
        }
        Require(map.Plan(20,outside,new[]{goal})==null && Search(map.Plan(20,west,new[]{east}))==null,
            "Valley source and split edge must not be reported as known connectivity");
        foreach (var (a,b) in new[]{(west,east),(east,west)})
        {
            var border=map.PlanLive(20,a,new[]{b},default,.35);
            var path=Search(border);
            Require(path is { Length:4 } && path[0].DistanceTo(a)==0 && path[^1].DistanceTo(b)==0 &&
                !border!.IsJump(2) && border.Reject(2),"separate live checks in both directions");
            var retry=Search(border);
            Require(retry==null || retry.Length!=4 || retry[1].DistanceTo(path![1])>.01,
                "no reuse of the rejected border");
        }
        foreach(double radius in new[]{.35,.55})
        {
            var live=map.PlanLive(20,outside,new[]{goal},default,radius);
            var complete=Search(live);
            Require(complete is { Length:>3 } && complete[0].DistanceTo(outside)==0 &&
                complete[1].DistanceTo(outside) is >.02 and <=8 && complete[^1].DistanceTo(goal)==0 &&
                !Enumerable.Range(1,complete.Length-1).Any(live!.IsJump),"Valley multiple-source candidate");
            Console.WriteLine($"Valley live candidate only: radius {radius}, {live!.Expanded} expansions, {complete!.Length} points.");
            Require(live.Reject(1) && Search(live) is {Length:>3} retry && retry[0].DistanceTo(outside)==0 &&
                retry[1].DistanceTo(complete[1])>=radius,"Valley entry rejected, try a different live connector");
        }
    }

    internal static void Run()
    {
        var items = CollectionCatalog.Default.Items;
        Require(items.Count(r => r.Kind==CollectionKind.Chest && r.Anchor.Objective?.Kind == ObjectiveKind.Chest) == 176 &&
            items.Count(r => r.Kind==CollectionKind.Harvest && r.Anchor.Objective?.Kind == ObjectiveKind.Harvest) == 451 &&
            items.Count(r => r.Anchor.Objective?.Kind == ObjectiveKind.Meditation) == 24, "entity count");
        foreach (var row in items.Where(x => x.Kind is CollectionKind.Chest or CollectionKind.Harvest))
        {
            var goal=row.Anchor.Objective!;
            Require(goal.Accepts(row.Anchor.MapId,row.Id) && !goal.Accepts(row.Anchor.MapId,row.Id+"1") &&
                !goal.Accepts(row.Anchor.MapId+1,row.Id) && !row.Anchor.HasAnchor,"wrong GUID or level");
        }
        var story=StoryCatalog.Default.Stations;
        Require(story.Count(x=>x.Objective!=null)==288 && story.Single(x=>x.Id=="c1-collect-wight")
            .Objective?.Accepts(10,102401)==true, "story identity assignment");
        Require(story.Single(x=>x.Id=="c1-collect-check").Objective==null, "checklist became a destination");
        var walk = new RouteFollower(RoutePlanner.Native(1,new [] { new [] { default(WorldPoint),new WorldPoint(.8,0,0) } }));
        Require(walk.Update(default,false,true,0,_=>true)==RouteProgress.OnRoute &&
            walk.Update(new WorldPoint(.1,.1,0),false,true,1,_=>false)==RouteProgress.Unknown &&
            walk.Replan && walk.UnsafeStep && walk.Next==null, "stale safe step after lateral movement");
        string path=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../WkAccess/surface-21393610.wkm"));
        using var map = new SurfaceMap(path);
        Valley(map);
        var folder = AppContext.BaseDirectory;
        Require(map.PackageCount==50 && map.Begin(0,default,default)==null &&
            map.Begin(10,new WorldPoint(double.NaN,0,0),default)==null,"index metadata");
        int packages=0,success=0,unknown=0,disconnected=0,missing=0,regions=0;
        int local=0,localOk=0,isolated=0,alternate=0;
        var feasibility=new NavigationFeasibilityChecks();
        var results=new List<string> {"类别\t对象或导航包\t试算结果\t展开面数\t路径点数"};
        var proposals=new List<string> {"地图\t对象或导航包\t候选站位\t展开次数\t路径点数\t几何长度米"};
        void CheckPlan(int level,string name,WorldPoint start,IReadOnlyList<WorldPoint> seats)
        {
            // Exercise the exact runtime multi-goal search alongside the independent
            // face graph. Geometry alone cannot grant clearance or authorize movement.
            var route=map.Plan(level,start,seats,new JumpArc(5,10,3,.25));
            if (route==null) throw new InvalidOperationException("runtime projection failed "+name);
            while (!route.Advance(48))
                if (route.Expanded>1000000) throw new InvalidOperationException("runtime runaway "+name);
            var path=route.Proposal;
            if (path==null) throw new InvalidOperationException("runtime disconnected "+name);
            Require(path.Length>1 && path[0].DistanceTo(start)==0 && seats.Any(s=>path[^1].DistanceTo(s)==0)
                && path.All(p=>p.Valid) && !Enumerable.Range(1,path.Length-1).Any(route.IsJump),
                "walk-connected controls must not need manual jumps "+name);
            var length=RoutePlanner.Native(1,new[]{path}).Distance.WalkingMetres;
            Require(length>=start.DistanceTo(path[^1])-1e-6,"underestimated route length "+name);
            proposals.Add(FormattableString.Invariant($"{level}\t{name}\t{seats.Count}\t{route.Expanded}\t{path.Length}\t{length:F3}"));
        }
        foreach(var sample in File.ReadLines(Path.Combine(folder,"cases.tsv")))
        {
            var f=sample.Split('\t');
            if(f[0]=="isolated")
            {
                ++isolated;
                results.Add($"局部试算\t{f[2]}\t无相邻面\t0\t0");
                continue;
            }
            WorldPoint Point(int i) => new(double.Parse(f[i],CultureInfo.InvariantCulture),
                double.Parse(f[i+1],CultureInfo.InvariantCulture),double.Parse(f[i+2],CultureInfo.InvariantCulture));
            if(f[0]=="missing")
            {
                ++missing;
                results.Add($"目标\t{f[2]}\t缺少成对样本\t0\t0");
                continue;
            }
            var level=int.Parse(f[1]);
            var from=Point(3);var to=Point(6);
            var search=map.Begin(level,from,to);
            if(search!=null)
            {
                while(!search.Advance(128)) Require(search.Expanded<1000000,"unbounded search");
                if(search.Proposal is { } points)
                    Require(points[0].DistanceTo(from)<=.001 && points[^1].DistanceTo(to)<=.001 &&
                        points.All(p=>p.Valid),"bad endpoints");
            }
            bool ok=search?.Proposal!=null;
            if(f[0]=="local")
            {
                ++local;
                if(ok) { ++localOk; feasibility.Probe(f[2],search!.Proposal!); }
                string localResult=ok?"局部几何连通":search==null?"投影待核实":"局部未连通";
                results.Add($"局部试算\t{f[2]}\t{localResult}\t{search?.Expanded??0}\t{search?.Proposal?.Length??0}");
                // The 35 cm Z window is a test assumption. Live queries use the player's step.
                var root=Point(9);
                double radius=double.Parse(f[12],CultureInfo.InvariantCulture);
                double yaw=double.Parse(f[13],CultureInfo.InvariantCulture)*Math.PI/180;
                double halfAngle=double.Parse(f[14],CultureInfo.InvariantCulture);
                double cosine=Math.Cos(halfAngle*Math.PI/180);
                var anchor=new WorldPoint(root.X,root.Y,to.Z);
                var seats=map.Approaches(level,anchor,Math.Min(8,radius),.35,from,yaw,halfAngle)
                    .Where(seat=>
                    {
                        double distance=root.DistanceTo(seat);
                        return distance>0 && distance<=radius && seat.DistanceTo(from)>=.1 &&
                            (seat.X-root.X)*Math.Cos(yaw)+(seat.Y-root.Y)*Math.Sin(yaw)>=distance*cosine;
                    }).ToList();
                if (!ok)
                {
                    // Same search start, alternate triangle interiors within the extracted sector.
                    SurfaceMap.Search? proof=null;
                    foreach(var seat in seats)
                    {
                        var candidate=map.Begin(level,from,seat);
                        if(candidate==null) continue;
                        while(!candidate.Advance(128)) Require(candidate.Expanded<1000000,"alternate runaway");
                        if(candidate.Proposal==null) continue;
                        proof=candidate;
                        feasibility.Probe(f[2],candidate.Proposal);
                        ++alternate;
                        break;
                    }
                    results.Add($"局部换站位\t{f[2]}\t{(proof!=null?"另有局部连通站位":"站位待核实")}\t{proof?.Expanded??0}\t{proof?.Proposal?.Length??0}");
                }
                seats.Add(to);
                CheckPlan(level,f[2],from,seats);
                continue;
            }
            if(f[0]=="region")
            {
                Require(ok,"same-region face connectivity "+f[2]);
                ++regions;
                results.Add($"同区面复查 {f[9]} {f[10]}\t{f[2]}\t几何连通\t{search?.Expanded}\t{search?.Proposal?.Length}");
                continue;
            }
            if(f[0]=="package")
            {
                Require(ok, "connected package sample not found "+f[2]);
                var seats=map.Approaches(level,to,2,.45,from);
                Require(seats.Count is >0 and <=16 && seats.All(s=>s.DistanceTo(to)<=2 && Math.Abs(s.Z-to.Z)<=.45)
                    && map.Approaches(level,new WorldPoint(to.X,to.Y,to.Z+10000),2,.45,from).Count==0,
                    "approach on wrong floor "+f[2]);
                Require(map.Begin(level,from,new WorldPoint(to.X,to.Y,to.Z+10000))==null,"wrong floor");
                CheckPlan(level,f[2],from,new[]{to});
                ++packages;
            }
            else if(ok) ++success;
            else if(search==null) ++unknown;
            else ++disconnected;
            string status=ok?"几何连通":search==null?"投影待核实":"本次起点未连通";
            results.Add($"{(f[0]=="package"?"导航包":"目标")}\t{f[2]}\t{status}\t{search?.Expanded??0}\t{search?.Proposal?.Length??0}");
        }
        File.WriteAllLines(Path.Combine(folder,"report.tsv"),results);
        File.WriteAllLines(Path.Combine(folder,"corridor.tsv"),proposals);
        Require(proposals.Count==packages+local+1,"missing runtime corridor checks");
        Console.WriteLine($"Runtime corridor controls: {packages} package paths and {local} local paths without jumps.");
        Console.WriteLine($"Surface check: {packages} packages, {success} linked, {unknown} unknown, {disconnected} disconnected, {missing} missing.");
        Console.WriteLine($"Independent same-region face checks: {regions}.");
        Console.WriteLine($"Local controls: {localOk}/{local} linked, {alternate} additional seats, {isolated} isolated.");
        Require(local==331 && isolated==0 && localOk==261 && alternate==70,
            "local controls or alternate interaction seats changed");
        feasibility.Report(folder,local);
        Require(packages==map.PackageCount && regions==287 && success==142 && unknown==186 &&
            disconnected==278 && missing==22,"probe coverage changed, review the map report");
    }
}
