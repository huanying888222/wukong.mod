// Compile the production adapter against deterministic doubles for the UE query boundary.
// No running world or game install is required.
using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using b1;
using WkAccess.Exploration;

namespace UnrealEngine.Runtime
{
    internal static class FThreading
    {
        internal static bool OnGameThread;
        internal static bool IsInGameThread() => OnGameThread;
    }
    internal enum FName { None, Player }
    internal readonly record struct FVector(double X,double Y,double Z)
    {
        public static FVector operator +(FVector a,FVector b) => new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        public static FVector operator -(FVector a,FVector b) => new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        public static FVector operator *(FVector v,double scale) => new(v.X*scale,v.Y*scale,v.Z*scale);
        public static double Dist2D(FVector a,FVector b) => Math.Sqrt((a.X-b.X)*(a.X-b.X)+(a.Y-b.Y)*(a.Y-b.Y));
        public static double Dist(FVector a,FVector b) => Math.Sqrt((a.X-b.X)*(a.X-b.X)+(a.Y-b.Y)*(a.Y-b.Y)+(a.Z-b.Z)*(a.Z-b.Z));
    }
}
namespace UnrealEngine.Engine
{
    internal enum EDrawDebugTrace { None }
    internal enum ECollisionEnabled { QueryOnly }
    internal enum ECollisionChannel { ECC_WorldStatic, ECC_WorldDynamic, ECC_Pawn, ECC_Visibility, ECC_GameTraceChannel18=31 }
    internal enum EObjectTypeQuery { ObjectTypeQuery1, ObjectTypeQuery32=31 }
    internal enum ECollisionResponseType { ECR_Ignore, ECR_Overlap, ECR_Block }
    internal class AActor { }
    internal class UPrimitiveComponent
    {
        public bool IsDestroyed { get; set; }
        public ECollisionChannel Type { get; set; }
        public readonly Dictionary<ECollisionChannel,ECollisionResponseType> Responses = new();
        public ECollisionChannel GetCollisionObjectType() => Type;
        public ECollisionResponseType GetCollisionResponseToChannel(ECollisionChannel c) => Responses.GetValueOrDefault(c);
        public ECollisionEnabled GetCollisionEnabled() => ECollisionEnabled.QueryOnly;
        public bool IsQueryCollisionEnabled() => true;
    }
    internal class UCapsuleComponent : UPrimitiveComponent { }
    internal struct FHitResult
    {
        public record struct Weak(UPrimitiveComponent? Value);
        public Weak Component;
        public bool BlockingHit, StartPenetrating;
        public float Time;
        public FVector ImpactNormal,ImpactPoint;
    }
    internal static class USystemLibrary
    {
        public static List<FHitResult> Scene = new();
        public static Func<FVector,FVector,float,float,FHitResult?>? Sweep;
        public static bool LineTraceMultiForObjects(AActor actor,FVector a,FVector b,List<EObjectTypeQuery> types,bool complex,
            List<AActor> ignore,EDrawDebugTrace draw,out List<FHitResult> hits,bool self,int c1,int c2,int duration)
        {
            hits=Scene.Where(h=>h.Component.Value==null || types.Contains((EObjectTypeQuery)h.Component.Value.Type)).ToList();
            return hits.Count>0;
        }
        public static bool CapsuleTraceMultiForObjects(AActor actor,FVector a,FVector b,float radius,float height,
            List<EObjectTypeQuery> types,bool complex,List<AActor> ignore,EDrawDebugTrace draw,out List<FHitResult> hits,
            bool self,int c1,int c2,int duration)
        {
            LineTraceMultiForObjects(actor,a,b,types,complex,ignore,draw,out hits,self,c1,c2,duration);
            if (Sweep?.Invoke(a,b,radius,height) is FHitResult hit) hits.Add(hit);
            return hits.Count>0;
        }
    }
}
namespace b1
{
    internal static class UBGUFunctionLibCollisionChannel
    {
        public static EObjectTypeQuery ConvertToObjectType(ECollisionChannel c) =>
            c==ECollisionChannel.ECC_Visibility ? (EObjectTypeQuery)32 : (EObjectTypeQuery)c;
        public static ECollisionChannel ConvertToCollisionChannelByObjectType(EObjectTypeQuery t) => (ECollisionChannel)t;
        public static bool GetCollisionProfileData(UCapsuleComponent c,FName name,out ECollisionEnabled enabled,
            out ECollisionChannel type,out Dictionary<ECollisionChannel,ECollisionResponseType> profile)
        {
            enabled=c.GetCollisionEnabled(); type=c.Type;
            profile=new() { [ECollisionChannel.ECC_WorldStatic]=ECollisionResponseType.ECR_Block };
            return true;
        }
        public static bool BGUGetCollisionResponseToChannels(UCapsuleComponent c,
            out Dictionary<ECollisionChannel,ECollisionResponseType> live) {live=c.Responses;return true;}
    }
}
namespace WkAccess.Exploration
{
    internal sealed partial class NativeWalkQuery
    {
        private sealed partial class Body
        {
            private readonly UCapsuleComponent _capsule = new() { Type=ECollisionChannel.ECC_Pawn };
            private readonly AActor Player=new();
            private readonly List<AActor> Ignore=new();
            private const float Radius=40,Half=90;
            internal UCapsuleComponent Capsule => _capsule;
        }
        public static void Main()
        {
            int count=0;
            void Test(bool outcome,string message)
            {
                if (!outcome) throw new InvalidOperationException(message);
                count++;
            }
            const ECollisionResponseType block=ECollisionResponseType.ECR_Block, overlap=ECollisionResponseType.ECR_Overlap;
            const ECollisionChannel world=ECollisionChannel.ECC_WorldStatic, moving=ECollisionChannel.ECC_WorldDynamic,
                hero=ECollisionChannel.ECC_Pawn;
            var player=new Body();
            var cap=player.Capsule;
            cap.Responses[world]=block; cap.Responses[moving]=block; cap.Responses[ECollisionChannel.ECC_Visibility]=block;
            Test(!player.CollisionReady(),"must not inspect collision channels off the game thread");
            FThreading.OnGameThread=true;
            Test(player.CollisionReady(),"live capsule overrides must remain usable");
            FThreading.OnGameThread=false;
            Test(!player.CollisionReady(),"a cached object list cannot bypass the game thread check");
            FThreading.OnGameThread=true;
            var invalid=new Body();
            invalid.Capsule.Type=ECollisionChannel.ECC_Visibility;
            invalid.Capsule.Responses[world]=block;
            Test(!invalid.CollisionReady(),"trace-only channel cannot identify a character");
            var floor=new UPrimitiveComponent {Type=world};
            var door=new UPrimitiveComponent {Type=moving};
            var trigger=new UPrimitiveComponent {Type=moving};
            floor.Responses[hero]=door.Responses[hero]=block; trigger.Responses[hero]=overlap;
            FHitResult Hit(UPrimitiveComponent? part,float t,bool penetrate=false) =>
                new() {Time=t,Component=new(part),BlockingHit=true,StartPenetrating=penetrate};
            var scene=USystemLibrary.Scene;
            Test(player.Clear(default,default),"open ground");
            scene.Add(Hit(trigger,0,true));
            Test(player.Clear(default,default),"non-blocking trigger");
            scene.Add(Hit(floor,.8f)); scene.Add(Hit(door,.4f));
            Test(player.Line(default,default,new(),out var hit) && hit.Component.Value==door,"nearest mutual block");
            Test(!player.Clear(default,default),"live-only wall blocks");
            door.Responses[hero]=overlap;
            Test(player.Line(default,default,new(),out hit) && hit.Component.Value==floor,"floor behind trigger");
            scene.Clear(); scene.Add(Hit(null,0));
            Test(!player.Clear(default,default),"unresolved component");
            scene.Clear();scene.Add(Hit(floor,0,true));
            Test(!player.Clear(default,default),"initial penetration");
            cap.Responses[moving]=overlap;
            Test(!player.CollisionReady(),"channel changed mid-query");
            var other=new Body();
            Test(!other.CollisionReady(),"no blocking object channels");
            other.Capsule.Responses[world]=block;
            Test(other.CollisionReady(),"normal player");
            other.Capsule.Type=moving;
            Test(!other.CollisionReady(),"object type changed");
            scene.Clear();
            StepChecks(Test,floor);
            Console.WriteLine($"Live collision checks passed {count} assertions");
        }
    }
}
