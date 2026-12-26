using System.Collections.Generic;
using WkAccess.A11y;
using WkAccess.A11y.UE;

namespace WkAccess.BM.Navigation;

/// <summary>
/// 协作版 TeleportLanding 所需的局部几何，只负责站立/投影/胶囊与地面查询。
/// 从 reference 的 WalkGeometry/WalkSupport/SpatialRules 精确抽取扫描传送用到的路径；
/// 不含寻路、路线求解、连续移动或自动行走。所有引擎查询只能在游戏线程调用。
/// </summary>
internal static class ScanLandingGeometry
{
    internal static bool Finite(double n) => !double.IsNaN(n) && !double.IsInfinity(n);
    internal static bool Finite(FVector p) => Finite(p.X) && Finite(p.Y) && Finite(p.Z);
    internal static double Distance(double x, double y, double z) => Math.Sqrt(x * x + y * y + z * z);
    internal static float HalfHeight(AActor pawn) => (pawn as ACharacter)?.CapsuleComponent?.GetScaledCapsuleHalfHeight() ?? 88f;
    internal static float Radius(AActor pawn) => (pawn as ACharacter)?.CapsuleComponent?.GetScaledCapsuleRadius() ?? 34f;
    static float StepHeight(AActor pawn) => Math.Max(0, Math.Min(60, (pawn as ACharacter)?.CharacterMovement?.MaxStepHeight ?? 40f));
    static float FloorZ(AActor pawn) => Math.Max(0.01f, Math.Min(1f, (pawn as ACharacter)?.CharacterMovement?.GetWalkableFloorZ() ?? 0.7f));
    static FName Profile(AActor pawn) => (pawn as ACharacter)?.CapsuleComponent?.GetCollisionProfileName() ?? new FName("Pawn");

    static FVector Offset(AActor pawn)
    {
        var p = pawn.GetActorLocation();
        var c = (pawn as ACharacter)?.CapsuleComponent?.GetWorldLocation() ?? p;
        return new FVector(c.X - p.X, c.Y - p.Y, c.Z - p.Z);
    }

    internal static FVector Centre(AActor pawn, FVector origin)
    {
        var o = Offset(pawn);
        return new FVector(origin.X + o.X, origin.Y + o.Y, origin.Z + o.Z);
    }

    static FVector Origin(AActor pawn, FVector floor, FVector normal)
    {
        var o = Offset(pawn);
        return new FVector(floor.X - o.X, floor.Y - o.Y,
            (float)CentreZ(floor.Z, HalfHeight(pawn), Radius(pawn), normal.Z) - o.Z);
    }

    static bool GroundMovementReady(AActor pawn)
    {
        var movement = (pawn as ACharacter)?.CharacterMovement;
        if (movement == null) return true;
        var mode = movement.MovementMode;
        return mode != EMovementMode.MOVE_None && mode != EMovementMode.MOVE_Falling
            && mode != EMovementMode.MOVE_Flying && mode != EMovementMode.MOVE_Swimming;
    }

    static double Rise(double radius, double normalZ)
    {
        if (!Finite(radius) || !Finite(normalZ) || radius <= 0 || normalZ <= 0 || normalZ > 1.00001) return double.NaN;
        normalZ = Math.Min(1, normalZ);
        return radius * (1 / normalZ - 1);
    }

    static double CentreZ(double floorZ, double halfHeight, double radius, double normalZ)
        => floorZ + halfHeight + Rise(radius, normalZ) + 3;

    internal static double PlaneZ(double x, double y, FVector hit, FVector normal)
        => normal.Z > 0 ? hit.Z - ((x - hit.X) * normal.X + (y - hit.Y) * normal.Y) / normal.Z : double.NaN;

    static double Lift(double x, double y, double centreZ, double halfHeight, double radius, FVector hit, FVector normal)
        => Math.Max(0, CentreZ(PlaneZ(x, y, hit, normal), halfHeight, radius, normal.Z) - centreZ);

    /// <summary>在期望脚底附近向下探测，另以真实胶囊足迹修正轴心探到低处的情况。</summary>
    internal static bool Ground(AActor pawn, FVector near, out FVector floor, out FVector normal)
    {
        floor = normal = default;
        if (!Finite(near)) return false;
        try
        {
            var c = Centre(pawn, near);
            float half = HalfHeight(pawn), step = StepHeight(pawn);
            var a = new FVector(c.X, c.Y, c.Z - half + step + 12);
            var b = new FVector(c.X, c.Y, c.Z - half - 75);
            bool found = USystemLibrary.LineTraceSingleByProfile(pawn, a, b, Profile(pawn), false,
                new List<AActor> { pawn }, EDrawDebugTrace.None, out var hit, true, default, default, 0);
            bool lineOk = found && hit.BlockingHit && !hit.StartPenetrating && hit.ImpactNormal.Z >= FloorZ(pawn);
            if (lineOk)
            {
                floor = new FVector(hit.ImpactPoint.X, hit.ImpactPoint.Y, hit.ImpactPoint.Z);
                normal = new FVector(hit.ImpactNormal.X, hit.ImpactNormal.Y, hit.ImpactNormal.Z);
            }
            float r = Math.Max(12, Radius(pawn) - 2), h = Math.Max(r, half - 3);
            var down = new FVector(c.X, c.Y, c.Z - 75);
            bool body = USystemLibrary.CapsuleTraceSingleByProfile(pawn, c, down, r, h, Profile(pawn), false,
                new List<AActor> { pawn }, EDrawDebugTrace.None, out var support, true, default, default, 0);
            if (body && support.BlockingHit && !support.StartPenetrating && support.ImpactNormal.Z >= FloorZ(pawn))
            {
                var q = new FVector(support.ImpactPoint.X, support.ImpactPoint.Y, support.ImpactPoint.Z);
                var n = new FVector(support.ImpactNormal.X, support.ImpactNormal.Y, support.ImpactNormal.Z);
                double z = PlaneZ(c.X, c.Y, q, n);
                double centre = CentreZ(z, half, Radius(pawn), n.Z);
                if (Finite(z) && centre <= c.Z + step + 6 && centre >= c.Z - 75 && (!lineOk || z > floor.Z + 2))
                {
                    floor = new FVector(c.X, c.Y, (float)z);
                    normal = new FVector(support.ImpactNormal.X, support.ImpactNormal.Y, support.ImpactNormal.Z);
                    lineOk = true;
                }
            }
            return lineOk && Finite(floor) && Finite(normal);
        }
        catch { return false; }
    }

    static bool Sweep(AActor pawn, FVector from, FVector to, float lift, out FHitResult hit)
    {
        float half = Math.Max(Radius(pawn), HalfHeight(pawn) - 3 - lift / 2);
        from.Z += lift / 2;
        to.Z += lift / 2;
        return USystemLibrary.CapsuleTraceSingleByProfile(pawn, from, to, Math.Max(12, Radius(pawn) - 2), half,
            Profile(pawn), false, new List<AActor> { pawn }, EDrawDebugTrace.None, out hit, true, default, default, 0);
    }

    static bool BodyClear(AActor pawn, FVector fromFloor, FVector fromNormal, FVector toFloor, FVector toNormal)
    {
        var a = new FVector(fromFloor.X, fromFloor.Y, (float)CentreZ(fromFloor.Z, HalfHeight(pawn), Radius(pawn), fromNormal.Z));
        var b = new FVector(toFloor.X, toFloor.Y, (float)CentreZ(toFloor.Z, HalfHeight(pawn), Radius(pawn), toNormal.Z));
        var actual = Centre(pawn, pawn.GetActorLocation());
        // 不把当前已贴地的胶囊硬降回重建出的地面；只允许当前活体继承自己的实测胶囊高度。
        if (Math.Abs(a.X - actual.X) < 2 && Math.Abs(a.Y - actual.Y) < 2 && GroundMovementReady(pawn)
            && actual.Z > a.Z && actual.Z - a.Z <= StepHeight(pawn) + 12)
        {
            float lift = actual.Z - a.Z;
            a.Z = actual.Z;
            b.Z += lift;
        }
        if (!Sweep(pawn, a, b, 0, out var hit)) return true;

        var initialHit = hit;
        var initialA = a;
        var initialB = b;
        double contactHeight = hit.ImpactPoint.Z - Math.Min(fromFloor.Z, toFloor.Z);
        double totalLift = 0;
        double initialContactHeight = contactHeight;
        for (int supportAttempt = 0; supportAttempt < 3; supportAttempt++)
        {
            bool support = hit.ImpactNormal.Z >= FloorZ(pawn)
                && contactHeight >= -5 && contactHeight <= StepHeight(pawn) + Radius(pawn);
            if (!support) break;
            var point = new FVector(hit.ImpactPoint.X, hit.ImpactPoint.Y, hit.ImpactPoint.Z);
            var normal = new FVector(hit.ImpactNormal.X, hit.ImpactNormal.Y, hit.ImpactNormal.Z);
            double lift = Math.Max(Lift(a.X, a.Y, a.Z, HalfHeight(pawn), Radius(pawn), point, normal),
                Lift(b.X, b.Y, b.Z, HalfHeight(pawn), Radius(pawn), point, normal));
            if (!Finite(lift) || lift <= 0.1 || totalLift + lift > StepHeight(pawn) + 3) break;
            totalLift += lift;
            a.Z += (float)lift;
            b.Z += (float)lift;
            if (!Sweep(pawn, a, b, 0, out hit)) return true;
            contactHeight = hit.ImpactPoint.Z - Math.Min(fromFloor.Z, toFloor.Z);
        }
        bool low = !initialHit.StartPenetrating && initialContactHeight >= -3 && initialContactHeight <= StepHeight(pawn) + 3;
        if (low && !Sweep(pawn, initialA, initialB, StepHeight(pawn) + 6, out _)) return true;
        return false;
    }

    /// <summary>先去导航网格投影（若当前坐标可用），再以候选处及其胶囊中心高度两种口径试算；返回角色原点。</summary>
    internal static bool Project(AActor pawn, FVector candidate, out FVector stand, out string reason, float verticalExtent = 100)
    {
        stand = default;
        reason = "坐标无效";
        if (!Finite(candidate)) return false;
        try
        {
            var probes = new List<FVector>();
            bool nav = false;
            FVector projected = default;
            try
            {
                nav = UBGUFunctionLibrary.BGUProjectPointToNavigation(pawn, candidate, out projected, null, default,
                    new FVector(100, 100, verticalExtent));
            }
            catch { nav = false; }
            if (nav && Finite(projected)
                && Math.Abs(projected.X - candidate.X) <= 110 && Math.Abs(projected.Y - candidate.Y) <= 110
                && Math.Abs(projected.Z - candidate.Z) <= verticalExtent)
                probes.Add(Origin(pawn, projected, new FVector(0, 0, 1)));
            probes.Add(candidate);
            probes.Add(new FVector(candidate.X, candidate.Y, candidate.Z + HalfHeight(pawn) - Offset(pawn).Z));
            foreach (var near in probes)
            {
                if (!Ground(pawn, near, out var floor, out var normal)) continue;
                if (!BodyClear(pawn, floor, normal, floor, normal)) continue;
                stand = Origin(pawn, floor, normal);
                reason = "";
                return true;
            }
            return false;
        }
        catch { reason = "投影异常"; return false; }
    }
}
