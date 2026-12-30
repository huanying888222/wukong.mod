using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;

namespace WkAccess.Core.Exploration
{
    internal enum TerrainSite { None, Lava }
}

namespace WkAccess.Exploration
{
    internal sealed partial class NativeWalkQuery
    {
        private const float Skin=2,Drift=2;
        private static FVector Up(double cm) => new(0,0,cm);
        private readonly record struct Pose(FVector Floor,FVector Centre,TerrainSite Site=TerrainSite.None);
        private static bool UnsafeFloor(TerrainSite site) => site == TerrainSite.Lava;
        private static TerrainSite TerrainMesh(FHitResult hit) => TerrainSite.None;
        private static bool SupportedFootprint(Body body,Pose pose) => body.Footprint(pose.Centre);

        private sealed partial class Body
        {
            private const float Step=45;
            public bool Navigation=true;
            public Func<FVector,bool> HasSupport = _=>true;
            public Func<FVector,bool> Footprint = _=>true;
            public Func<FVector,bool> HasFloor = _=>true;
            public Func<FVector,TerrainSite> Material = _=>TerrainSite.None;
            public Func<FVector,double> Height = _=>0;
            public readonly List<FVector> Rays=new();
            private bool Supported(FVector centre) => HasSupport(centre);
            private bool Walkable(FHitResult hit) => hit.BlockingHit && !hit.StartPenetrating &&
                hit.ImpactNormal.Z >= .7 && hit.ImpactNormal.Z <= 1.0001;
            private bool NavClear(FVector from,FVector to) => Navigation;
            private bool Floor(FVector seed,double down,List<AActor> ignore,out Pose pose,bool survey=false)
            {
                Rays.Add(seed);
                var floor=seed with { Z=Height(seed) };
                pose=new(floor,floor+Up(Half+Skin),survey ? Material(seed) : TerrainSite.None);
                return HasFloor(seed) && floor.Z-seed.Z <= Step && seed.Z-floor.Z <= down;
            }
        }

        private static void StepChecks(Action<bool,string> test,UPrimitiveComponent obstacle)
        {
            var body=new Body();
            body.Capsule.Responses[ECollisionChannel.ECC_WorldStatic]=ECollisionResponseType.ECR_Block;
            test(body.CollisionReady(),"step collision profile");
            var start=new Pose(default,new(0,0,92));
            var target=new FVector(40,0,0);
            bool Walk() => body.TrySafeStep(start,target,out _,true);
            test(Walk(),"open level step");

            // Centimetres. Sweep the capsule's lower sphere against the tip of a
            // narrow 5 cm ridge extending across Y. Both endpoints have height 0.
            // A direct sweep and a 2 cm lift both intersect the ridge, whereas
            // a measured pair of short sweeps clears it with the full body.
            var ridge=new FVector(20,0,5);
            var segments=new List<(FVector From,FVector To)>();
            FHitResult Hit(FVector normal) => new() { Component=new(obstacle),Time=.5f,
                BlockingHit=true,ImpactPoint=ridge,ImpactNormal=normal };
            FHitResult? Sweep(FVector from,FVector to,float radius,float half)
            {
                if (radius!=40 || half!=90) throw new Exception("reduced capsule");
                segments.Add((from,to));
                var offset=from-Up(half-radius)-ridge;
                var move=to-from;
                double d=move.X*move.X+move.Z*move.Z;
                double t=d==0 ? 0 : Math.Clamp(-(offset.X*move.X+offset.Z*move.Z)/d,0,1);
                var nearest=offset+move*t;
                double separation=Math.Sqrt(nearest.X*nearest.X+nearest.Z*nearest.Z);
                return separation<radius ? Hit(nearest*(1/separation)) : null;
            }
            try
            {
                body.Height=p=>p.X==20 ? 5 : 0;
                USystemLibrary.Sweep=Sweep;
                body.Rays.Clear();
                test(Walk() && body.StepBlock==WalkBlock.None,"two clear steps over a measured ridge");
                test(segments.Any(s=>s.From==start.Centre && s.To==new FVector(20,0,97)) &&
                    segments.Any(s=>s.From==new FVector(20,0,97) && s.To==new FVector(40,0,92)),
                    "recovery needs both capsule sweeps");
                test(new[]{10,20,30,40}.All(x=>body.Rays.Any(p=>p.X==x && p.Y==40) &&
                    body.Rays.Any(p=>p.X==x && p.Y==-40)),"both banks on both halves");
                body.Navigation=false;
                test(!Walk() && body.StepBlock==WalkBlock.None,"navigation ray blocked");
                body.Navigation=true;
                body.HasSupport=p=>p.X!=20;
                test(!Walk() && body.StepBlock==WalkBlock.None,"missing native support on ridge");
                body.HasSupport=_=>true;
                body.Material=p=>p.X==20 ? TerrainSite.Lava : TerrainSite.None;
                test(!Walk() && body.StepBlock==WalkBlock.None,"unsafe ridge surface");
                body.Material=p=>p.X==30 ? TerrainSite.Lava : TerrainSite.None;
                test(!Walk() && body.StepBlock==WalkBlock.None,"unsafe surface on second half");
                body.Material=_=>TerrainSite.None;
                foreach(int x in new[]{10,20,30,40})
                foreach(int y in new[]{-40,40})
                {
                    body.HasFloor=p=>p.X!=x || p.Y!=y;
                    test(!Walk() && body.StepBlock==WalkBlock.None,$"unsupported bank at {x},{y}");
                }
                body.HasFloor=p=>p.X!=20;
                test(!Walk() && body.StepBlock==WalkBlock.None,"no ground under intermediate stand");
                body.HasFloor=_=>true;
                body.Height=p=>p.X==20 ? 22 : 0;
                test(!Walk() && body.StepBlock==WalkBlock.None,"intermediate step slope excessive");
                body.Height=_=>0;
                USystemLibrary.Sweep=(_,_,_,_)=>Hit(default) with { StartPenetrating=true };
                test(!Walk() && body.StepBlock==WalkBlock.None,"initial penetration is not retryable");
                USystemLibrary.Sweep=(_,_,_,_)=>Hit(default) with { BlockingHit=false };
                test(!Walk() && body.StepBlock==WalkBlock.None,"unknown collision is not retryable");
                USystemLibrary.Sweep=(_,_,_,_)=>Hit(new(-1,0,0));
                body.Rays.Clear();
                test(!Walk() && body.StepBlock==WalkBlock.Capsule,"an actual wall cannot be subdivided away");
                test(!body.Rays.Any(p=>p.X==5),"no recursive subdivision of wall");
                body.Height=p=>p.X==40 ? 12 : 0;
                USystemLibrary.Sweep=(a,b,_,_)=>a.X!=b.X && a.Z!=b.Z ? Hit(new(-1,0,0)) : null;
                test(Walk() && body.StepBlock==WalkBlock.None,"ordinary low riser with overhead clearance");
                foreach(var blocked in new[]{"lift","across","descent"})
                {
                    USystemLibrary.Sweep=(a,b,_,_)=>a.X!=b.X ?
                        (a.Z==b.Z && blocked!="across" || b.X<=20 ? null : Hit(new(-1,0,0))) :
                        ((b.Z>a.Z ? "lift" : "descent")==blocked ? Hit(new(0,0,-1)) : null);
                    test(!Walk() && body.StepBlock==WalkBlock.Riser,$"obstructed {blocked}");
                }
                body.Height=p=>p.X==40 ? 35 : 0;
                test(!Walk() && body.StepBlock==WalkBlock.None,"cannot split an excessive riser");
                LandingChecks(test,body,obstacle,start,target);
            }
            finally { USystemLibrary.Sweep=null; }
        }

        private static void LandingChecks(Action<bool,string> test,Body body,UPrimitiveComponent floor,
            Pose start,FVector target)
        {
            // The line at X40 measures 6 cm. At X36 a second walkable surface
            // touches the lower sphere 1 cm before the estimated centre.
            var support = new FVector(36,0,49-Math.Sqrt(40*40-4*4));
            var landing = new FHitResult { Component=new(floor), Time=.5f, BlockingHit=true,
                ImpactPoint=support, ImpactNormal=new(.1,0,Math.Sqrt(.99)) };
            var actual=landing;
            double middle=0;
            body.Height=p=>p.X==40 ? 6 : p.X==36 ? actual.ImpactPoint.Z : p.X==20 ? middle : 0;
            var corrected=new FVector(40,0,101);
            var up=new FVector(20,0,103);
            var across=new FVector(40,0,103);
            var seen=new List<(FVector From,FVector To)>();
            (FVector From,FVector To)? blocked=null;
            bool Walk(out Pose pose) => body.TrySafeStep(start,target,out pose);
            USystemLibrary.Sweep=(a,b,r,h)=>
            {
                if (r!=40 || h!=90) throw new Exception("incomplete landing capsule");
                seen.Add((a,b));
                if (blocked==(a,b) || a.X!=b.X && b.X==40 && a.Z!=b.Z)
                    return landing with { ImpactNormal=new(-1,0,0) };
                return a.X==40 && b.X==40 && b.Z==98 ? actual : null;
            };
            body.Rays.Clear();
            test(!body.TryStep(start,target,out _),"a single blocked step cannot authorize a landing");
            test(Walk(out var pose) && pose.Centre==corrected && pose.Floor==new FVector(40,0,6) &&
                body.StepBlock==WalkBlock.None,"remeasure only the capsule at the walkable seam");
            test(body.Rays.Contains(support) && body.Rays.Any(p=>p.X==40 && p.Y==40) &&
                body.Rays.Any(p=>p.X==40 && p.Y==-40),"measure the contact and both banks");
            foreach(var edge in new[]{(new FVector(20,0,92),up),(up,across),(across,corrected)})
            {
                test(seen.Contains(edge),"corrected step must sweep the full envelope");
                blocked=edge;
                test(!Walk(out _),"obstructed corrected envelope");
            }
            blocked=null;
            foreach(var bad in new[]{landing with {Time=0},landing with {StartPenetrating=true},
                landing with {BlockingHit=false},landing with {ImpactNormal=new(1,0,0)},
                landing with {ImpactNormal=new(0,0,-1)},landing with {ImpactNormal=new(.8,0,.6)},
                landing with {ImpactPoint=new(-1,0,7)},landing with {ImpactPoint=new(40,0,52)},
                landing with {ImpactPoint=new(36,0,1)}})
            {
                actual=bad;
                test(!Walk(out _),"invalid capsule contact cannot authorize movement");
            }
            middle=9;
            actual=landing with {Time=.2f,ImpactPoint=support+Up(3)};
            test(!Walk(out _),"a surface significantly higher than the estimated landing");
            actual=landing;
            middle=-10;
            test(!Walk(out _),"adjustment cannot turn a steep rise into a safe step");
            middle=0;
            body.HasSupport=p=>p!=corrected;
            test(!Walk(out _),"corrected centre requires native ground support");
            body.HasSupport=_=>true;
            body.Footprint=p=>p!=corrected;
            test(!Walk(out _),"corrected landing requires a complete footprint");
            body.Footprint=_=>true;
            body.Material=p=>p.X==36 ? TerrainSite.Lava : TerrainSite.None;
            test(!Walk(out _),"reject unsafe contact material");
            body.Material=_=>TerrainSite.None;
            body.HasFloor=p=>p.X!=36;
            test(!Walk(out _),"a hit alone cannot establish ground under the contact");
            body.HasFloor=p=>p.X!=40 || p.Y!=40;
            test(!Walk(out _),"corrected step still requires lateral support");
        }
    }
}
