using WkAccess.Core.Exploration;
using WkAccess.Core.Navigation;
using static WkAccess.Checks.GestureChecks;

namespace WkAccess.Checks;

internal static class CorridorChecks
{
    private static WorldPoint P(double x,double y,double z=0)=>new(x,y,z);

    // Synthetic, paired Recast faces in the same memory-mapped format as the shipped map.
    private static void Grid(int w,int h,Func<int,int,bool> valid,Action<SurfaceMap> test,bool pairEdges=true,
        Func<int,int,int,WorldPoint>? point=null,bool oneWay=false)
    {
        string file=Path.GetTempFileName();
        try
        {
            var ids=new Dictionary<(int,int),int>();
            for(int x=0;x<w;x++) for(int y=0;y<h;y++) if (valid(x,y)) ids[(x,y)]=ids.Count;
            using(var writer=new BinaryWriter(File.Create(file)))
            {
                writer.Write(0x3146525553414b57L); writer.Write(21393610); writer.Write(1); writer.Write(24);
                int cells=(w+7)/8*((h+7)/8);
                writer.Write(cells);writer.Write(ids.Count);writer.Write(ids.Count);
                var indices=new List<int>();
                for(int x=0;x<w;x+=8) for(int y=0;y<h;y+=8)
                {
                    int first=indices.Count;
                    foreach(var pair in ids)
                        if(pair.Key.Item1/8==x/8 && pair.Key.Item2/8==y/8) indices.Add(pair.Value);
                    writer.Write(x/8);writer.Write(y/8);writer.Write(first);writer.Write(indices.Count-first);
                }
                foreach(int id in indices) writer.Write(id);
                foreach(var (x,y) in ids.Keys)
                {
                    void Vertex(int px,int py,int id)
                    {
                        var v=point?.Invoke(x,px,py) ?? P(px,py);
                        writer.Write((float)v.X);writer.Write((float)v.Y);writer.Write((float)v.Z);writer.Write(id);
                    }
                    int N(int a,int b)=>pairEdges || oneWay && x==1 ? ids.GetValueOrDefault((a,b),-1) : -1;
                    writer.Write(4);
                    Vertex(x,y,N(x,y-1));Vertex(x+1,y,N(x+1,y));Vertex(x+1,y+1,N(x,y+1));Vertex(x,y+1,N(x-1,y));
                    Vertex(0,0,-1);Vertex(0,0,-1);
                }
            }
            using var map=new SurfaceMap(file);
            test(map);
        }
        finally { File.Delete(file); }
    }

    private static WorldPoint[]? Find(SurfaceMap.Corridor path)
    {
        int slices=0;
        while(!path.Advance(7)) Require(++slices<10000,"search termination");
        return path.Proposal;
    }
    public static void Run()
    {
        LiveConnectors();
        var start=P(.5,.5);
        var end=P(2.5,.5);
        Grid(3,161,(x,y)=>x!=1 || y==160,map=>
        {
            var search=map.Plan(24,start,new[]{end})!;
            Require(!search.Advance(1) && search.Proposal==null,"no partial guidance");
            var path=Find(search)!;
            var result=RoutePlanner.Native(1,new[]{path});
            Require(path.Max(p=>p.Y)>=160 && result.Distance.WalkingMetres is >320 and <325,
                "two metres apart, wall requires a 320 metre detour");
            Require(Math.Abs(new RouteFollower(result).Total-result.Distance.WalkingMetres!.Value)<.001,"measured detour");
            var nearer=map.Plan(24,start,new[]{end,P(.5,3.5)})!;
            Require(Find(nearer)![^1].X==.5,"pick a reachable stand by walking cost");
            Require(map.Plan(25,start,new[]{end})==null,"map identity");
        });
        Grid(3,4,(x,y)=>x!=1,map=>
        {
            var closed=map.Plan(24,start,new[]{end})!;
            Require(Find(closed)==null,"no passage through a sealed room");
        });
        Grid(5,5,(x,y)=>true,map=>
        {
            var search=map.Plan(24,P(.5,2.5),new[]{P(4.5,2.5)})!;
            int rejected=0;
            while (true)
            {
                var path=Find(search)!;
                int edge=0;
                for(int i=1;i<path.Length;i++)
                {
                    var a=path[i-1];var b=path[i];
                    if ((a.X<2.5)==(b.X<2.5)) continue;
                    double y=a.Y+(b.Y-a.Y)*(2.5-a.X)/(b.X-a.X);
                    if(y>1 && y<4) {edge=i;break;}
                }
                if (edge==0)
                {
                    Require(rejected>0 && (path.Min(p=>p.Y)<=1 || path.Max(p=>p.Y)>=4),"planner detours around live wall");
                    break;
                }
                Require(++rejected<500 && search.Reject(edge),"exclude observed obstruction, try another entry");
            }
            var fresh=map.Plan(24,P(.5,2.5),new[]{P(4.5,2.5)})!;
            Require(Find(fresh)!.All(p=>p.Y==2.5),"obstruction local to one request");
        });
        var arc=new JumpArc(5,10,3,.25);
        Grid(4,12,(x,y)=>x is 0 or 3 || y==11,map=>
        {
            var safe=map.Plan(24,start,new[]{P(3.5,.5)},arc)!;
            var detour=Find(safe)!;
            Require(detour.Max(p=>p.Y)>=11 && !Enumerable.Range(1,detour.Length-1).Any(safe.IsJump),
                "a long supported walk must win over a short manual jump");
        });
        var seam=P(1,.25);
        Grid(2,1,(x,y)=>true,map=>
        {
            foreach (var inFace in new[]{P(.75,.25),P(1.25,.25)})
            {
                var entering=map.Plan(24,seam,new[]{inFace});
                var leaving=map.Plan(24,inFace,new[]{seam});
                Require(entering!=null && Find(entering) is { Length: 2 } &&
                    leaving!=null && Find(leaving) is { Length: 2 },
                    "both sides of a paired portal are valid at the shared edge");
            }
            Require(map.Plan(24,P(1,.25,1),new[]{start})==null,"do not snap a different floor onto the portal");
            var only=map.Plan(24,start,new[]{seam},arc)!;
            int last=Find(only)!.Length-1;
            int expanded=only.Expanded;
            Require(only.Reject(last,true) && only.Advance(1) && only.Proposal==null && only.Expanded==expanded,
                "invalid shared stand must retire both faces without searching a goal-less map");
            var alternative=P(1.8,.75);
            var retry=map.Plan(24,start,new[]{seam,alternative})!;
            var first=Find(retry)!;
            Require(first[^1].DistanceTo(seam)==0 && retry.Reject(first.Length-1,true) &&
                Find(retry)![^1].DistanceTo(alternative)==0,"invalid first seat must preserve a separate reachable goal");
        });
        Grid(2,1,(x,y)=>true,map=>
        {
            Require(map.Plan(24,seam,new[]{start})==null &&
                map.Plan(24,start,new[]{seam})==null,"touching but unpaired polygons remain ambiguous");
        },pairEdges:false);
        Grid(4,1,(x,y)=>x is 0 or 3,map=>
        {
            var goal=P(3.5,.5);
            Require(Find(map.Plan(24,start,new[]{goal})!)==null,"no walk across gap");
            var jump=map.Plan(24,start,new[]{goal},arc)!;
            var path=Find(jump)!;
            int edge=Enumerable.Range(1,path.Length-1).Single(i=>jump.IsJump(i));
            Require(arc.Flight(path[edge-1],path[edge],out double t) && t==1 &&
                arc.At(path[edge-1],path[edge],t,.5).Z==1.25,"ballistic arc");
            Require(jump.Reject(edge) && Find(jump)==null,"blocked arc cannot become a walk");
        });
        Require(!arc.Flight(start,P(8,1),out _) && !arc.Flight(start,P(2,1,5),out _) &&
            !arc.Flight(start,P(2,1,-5),out _) && !new JumpArc(5,0,3,.25).Usable,"invalid or unsafe arc");
        Require(TerrainEvidence.MapTitle(24,"黄风岭 尺木林")=="黄风岭·藏龙洞" &&
            TerrainEvidence.PlaceTitle(12,"尺木林")=="尺木间" &&
            TerrainEvidence.MapTitle(25,"隐· 斯哈哩国")=="隐·斯哈里国" &&
            TerrainEvidence.MapTitle(30,"小西天")=="小西天","map names scoped by level");
        var nearby=new NearbyTargets { Range=20 };
        nearby.SetPlayer(start);
        var id=new NearbyId(nearby.Scene,"plant",1);
        var herb=nearby.Observe(id,"老山参",P(70,0),NearbyCategory.Interaction,NearbyKind.Herb,2)!;
        Require(nearby.Browse(NearbyCategory.All,1)==null && nearby.Select(herb) &&
            nearby.StartNavigation(id) && nearby.TakeRoute(id,true)!=null,"explicit live lock outside browse radius");
    }

    private static void LiveConnectors()
    {
        var origin=P(-1,.5);
        var goal=P(1.7,.5);
        Grid(2,2,(x,y)=>true,map=>
        {
            Require(map.Plan(24,origin,new[]{goal})==null &&
                map.PlanLive(24,origin,new[]{goal},default,double.NaN)==null &&
                map.PlanLive(24,origin,new[]{goal},default,0)==null &&
                map.PlanLive(24,P(.2,.5,1),new[]{goal},default,.3)==null &&
                map.PlanLive(24,P(-10,.5),new[]{goal},default,.3)==null,
                "outside origins require a live player, a nearby entry and no stacked floor");
            var live=map.PlanLive(24,origin,new[]{goal},default,.3)!;
            var first=Find(live)!;
            Require(first.Length>=3 && first[0].DistanceTo(origin)==0 && first[^1].DistanceTo(goal)==0 &&
                !live.IsJump(1) && live.Reject(1),"real origin and separately checked connector");
            var second=Find(live)!;
            Require(second[0].DistanceTo(origin)==0 && second[1].DistanceTo(first[1])>.01,
                "failed entry is not offered twice");
            for(int i=0;live.Proposal!=null;i++)
            {
                Require(i<12 && live.Reject(1),"finite independent entry retries");
                Find(live);
            }
        });
        var start=P(.6,.5);
        void Border(double dz,double gap,bool oneWay,bool expect)
        {
            Grid(2,1,(x,y)=>true,map=>
            {
                var strict=map.Plan(24,start,new[]{goal})!;
                Require(Find(strict)==null,"a tentative border must not change offline connectivity");
                var live=map.PlanLive(24,start,new[]{goal},default,.35)!;
                var path=Find(live);
                if (!expect) { Require(path==null,"reject wrong height, wall gap, or directed edge"); return; }
                Require(path is {Length:4} && path[1].X<1 && path[2].X>1 && !live.IsJump(2) &&
                    live.Reject(2) && Find(live)==null,"rejecting a split border blocks the crossing");
                var wide=map.PlanLive(24,start,new[]{goal},default,.6)!;
                Require(Find(wide)==null,"overlap must fit the player");
            },false,(face,x,y)=>face==0 ? P(x,y*1.25) : P(x+gap,y,dz),oneWay);
        }
        Border(.01,0,false,true);
        Border(.08,0,false,false);
        Border(0,.01,false,false);
        Border(0,0,true,false);
        Grid(2,1,(x,y)=>true,map=>
        {
            Require(map.PlanLive(24,P(1,.5),new[]{goal},default,.35)==null &&
                Find(map.PlanLive(24,start,new[]{goal},default,.35)!)==null,
                "unpaired full coincident edges remain closed");
        },pairEdges:false);
    }
}
