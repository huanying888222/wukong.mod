using System.Collections.Generic;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;

namespace WkAccess.BM.Navigation;

/// <summary>
/// 协作版扫描直传的局部站立搜索。只检查目的地附近三层环的实际胶囊空间，
/// 不寻路、不扩展到其他楼层、不发起流送、不连续追着目标重传。
/// </summary>
internal static class ScanTeleportLanding
{
    static readonly double[] Angles = { 0, 30, -30, 60, -60, 90, -90, 180 };
    static float Radius(AActor actor) => ScanLandingGeometry.Radius(actor);
    static float Half(AActor actor) => ScanLandingGeometry.HalfHeight(actor);
    static FVector Centre(AActor pawn, FVector origin) => ScanLandingGeometry.Centre(pawn, origin);
    static FName Profile(AActor pawn) => (pawn as ACharacter)?.CapsuleComponent?.GetCollisionProfileName() ?? new FName("Pawn");
    static float FloorZ(AActor pawn) => (pawn as ACharacter)?.CharacterMovement?.GetWalkableFloorZ() ?? 0.7f;
    static double Distance(FVector a, FVector b) => ScanLandingGeometry.Distance(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    static bool Finite(FVector p) => ScanLandingGeometry.Finite(p);

    internal static bool TryFind(AActor pawn, AActor? actor, ScanLockOrigin origin, FVector targetPosition,
        out FVector stand, out FVector facing)
    {
        stand = default;
        facing = targetPosition;
        if (!Finite(facing)) return false;
        bool enemy = origin == ScanLockOrigin.Enemy;
        var info = default(InteractLanding.InteractInfo);
        bool interaction = !enemy && actor != null && InteractLanding.TryReadInfo(actor, out info)
            && info.InteractCm > 0 && Finite(info.Anchor);
        if (interaction) facing = info.Anchor;
        var player = pawn.GetActorLocation();
        double heading = interaction && info.HasForward ? Math.Atan2(info.Fy, info.Fx)
            : Math.Atan2(player.Y - facing.Y, player.X - facing.X);
        float? expectedFloor = null;
        if (actor is ACharacter character && character.CapsuleComponent != null)
            expectedFloor = character.CapsuleComponent.GetWorldLocation().Z - character.CapsuleComponent.GetScaledCapsuleHalfHeight();
        var groundReference = facing;
        if (expectedFloor.HasValue)
        {
            var originAtPawn = pawn.GetActorLocation();
            groundReference.Z = expectedFloor.Value + Half(pawn) - (Centre(pawn, originAtPawn).Z - originAtPawn.Z);
        }
        // 无 Actor 的登记点只允许原坐标；有实体时按体积留出站立空间。
        if (actor == null)
        {
            if (TryCandidate(pawn, facing, facing, null, out stand)) return true;
        }
        for (int ring = 0; ring < 3; ++ring)
        {
            double radius = interaction ? Math.Max(Radius(pawn) + 25, Math.Min(250, info.InteractCm * (0.45 + 0.15 * ring)))
                : enemy ? Math.Max(200, Radius(pawn) + (actor == null ? 40 : Radius(actor)) + 60) + ring * 70
                : 100 + ring * 80;
            if (interaction && radius >= info.InteractCm) continue;
            foreach (double angle in Angles)
            {
                if (interaction && info.HasForward && info.AngleDeg > 0 && Math.Abs(angle) > info.AngleDeg / 2 - 3) continue;
                double radians = heading + angle * Math.PI / 180;
                var candidate = new FVector((float)(facing.X + Math.Cos(radians) * radius),
                    (float)(facing.Y + Math.Sin(radians) * radius), groundReference.Z);
                if (!TryCandidate(pawn, candidate, groundReference, expectedFloor, out var result)) continue;
                if (interaction)
                {
                    if (Distance(result, facing) > info.InteractCm) continue;
                    if (info.HasForward && info.AngleDeg > 0)
                    {
                        double dx = result.X - facing.X, dy = result.Y - facing.Y, len = Math.Sqrt(dx * dx + dy * dy);
                        if (len < 1 || (dx * info.Fx + dy * info.Fy) / len < Math.Cos((info.AngleDeg / 2 - 3) * Math.PI / 180)) continue;
                    }
                }
                if (enemy && actor != null)
                {
                    var body = actor.GetActorLocation();
                    if (ScanLandingGeometry.Distance(result.X - body.X, result.Y - body.Y, 0) < Radius(pawn) + Radius(actor) + 25) continue;
                }
                stand = result;
                return true;
            }
        }
        return false;
    }

    static bool TryCandidate(AActor pawn, FVector candidate, FVector anchor, float? expectedFloor, out FVector stand)
    {
        stand = default;
        if (!ScanLandingGeometry.Project(pawn, candidate, out var projected, out _)) return false;
        // 投影只作候选。限制水平/高度改动，防跳到旁边平台或另一层。
        if (ScanLandingGeometry.Distance(projected.X - candidate.X, projected.Y - candidate.Y, 0) > 110
            || Math.Abs(projected.Z - anchor.Z) > Half(pawn) + 100) return false;
        projected.Z += 2;
        if (!ClearStanding(pawn, projected, expectedFloor)) return false;
        stand = projected;
        return true;
    }

    /// <summary>实际落点仍须在可走地面、完整胶囊空间不重叠，且四向足迹均有同层可走支撑。</summary>
    internal static bool ClearStanding(AActor pawn, FVector origin, float? expectedFloor = null)
    {
        if (!Finite(origin) || !ScanLandingGeometry.Ground(pawn, origin, out var floor, out var normal)) return false;
        if (expectedFloor.HasValue && Math.Abs(floor.Z - expectedFloor.Value) > 70) return false;
        var centre = Centre(pawn, origin);
        var end = centre;
        end.Z += 0.1f;
        // 完整胶囊检查；行走时可跨越的矮障碍不能直接成为瞬移重叠。
        if (USystemLibrary.CapsuleTraceSingleByProfile(pawn, centre, end, Radius(pawn), Half(pawn), Profile(pawn), false,
            new List<AActor> { pawn }, EDrawDebugTrace.None, out var hit, true, default, default, 0) || hit.StartPenetrating) return false;
        // 检查足迹的四个方向，拒绝仅中心一点有地面、身体悬在平台外的落点。
        float r = Radius(pawn) * 0.65f;
        foreach (var delta in new[] { new FVector(r, 0, 0), new FVector(-r, 0, 0), new FVector(0, r, 0), new FVector(0, -r, 0) })
        {
            float x = centre.X + delta.X, y = centre.Y + delta.Y;
            float z = (float)ScanLandingGeometry.PlaneZ(x, y, floor, normal);
            if (!ScanLandingGeometry.Finite(z)) return false;
            var a = new FVector(x, y, z + 25);
            var b = new FVector(x, y, z - 25);
            if (!USystemLibrary.LineTraceSingleByProfile(pawn, a, b, Profile(pawn), false, new List<AActor> { pawn },
                EDrawDebugTrace.None, out var support, true, default, default, 0) || !support.BlockingHit || support.StartPenetrating
                || support.ImpactNormal.Z < FloorZ(pawn) || Math.Abs(support.ImpactPoint.Z - z) > 20) return false;
        }
        return true;
    }
}
