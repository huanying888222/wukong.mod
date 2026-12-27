// AD659-61：旧 NavMenuCheck 链接新生产文件所需的最小编译替身；只模拟外部引擎查询，
// 不改旧断言或旧场景。新路径是否执行仍由真实锁身份、真实 NavMenu.Teleport 分支决定。
using WkAccess.NavMenuCheck;

namespace UnrealEngine.Engine
{
    public enum EMovementMode { MOVE_None, MOVE_Walking, MOVE_NavWalking, MOVE_Falling, MOVE_Swimming, MOVE_Flying }
    public enum EDrawDebugTrace { None }

    public struct FHitResult
    {
        public bool BlockingHit;
        public bool StartPenetrating;
        public FVector ImpactPoint;
        public FVector ImpactNormal;
    }

    public class UCapsuleComponent
    {
        public float GetScaledCapsuleRadius() => 34f;
        public float GetScaledCapsuleHalfHeight() => 88f;
        public FName GetCollisionProfileName() => new FName("Pawn");
        public FVector GetWorldLocation() => default;
    }

    public class UCharacterMovementComponent
    {
        public void StopMovementImmediately() { }
        public float MaxStepHeight = 40f;
        public EMovementMode MovementMode = EMovementMode.MOVE_Walking;
        public float GetWalkableFloorZ() => 0.7f;
    }

    public class ACharacter : APawn
    {
        public UCapsuleComponent CapsuleComponent = new();
        public UCharacterMovementComponent CharacterMovement = new();
    }

    public static class USystemLibrary
    {
        // 旧回归场景的 FakeActor/FakePawn 以 z=0 记位置，并未建模物理世界。为让真实新路径在旧场景中
        // 也有“一整片可站的平坦地面”，这里把地面固定在世界 z=-100（矮于旧角色根），仅属外部引擎替身；
        //  geometries 仍跑真实生产方法，坐标/反馈的实值验收由 ScanLandingCheck 自己的场景负责。
        const float LegacyFlatFloorZ = -100f;
        public static bool LineTraceSingleByProfile(AActor worldContext, FVector start, FVector end, FName profileName,
            bool traceComplex, List<AActor> actorsToIgnore, EDrawDebugTrace drawDebugType, out FHitResult outHit,
            bool ignoreSelf, object? p1, object? p2, float p3)
        {
            outHit = default;
            if (start.Z < LegacyFlatFloorZ || end.Z > LegacyFlatFloorZ) return false;
            outHit.BlockingHit = true;
            outHit.ImpactPoint = new FVector(start.X, start.Y, LegacyFlatFloorZ);
            outHit.ImpactNormal = new FVector(0, 0, 1);
            return true;
        }

        public static bool CapsuleTraceSingleByProfile(AActor worldContext, FVector start, FVector end, float radius,
            float halfHeight, FName profileName, bool traceComplex, List<AActor> actorsToIgnore,
            EDrawDebugTrace drawDebugType, out FHitResult outHit, bool ignoreSelf, object? p1, object? p2, float p3)
        {
            outHit = default;
            if (end.Z <= start.Z - 10f && start.Z >= LegacyFlatFloorZ && end.Z <= LegacyFlatFloorZ)
            {
                outHit.BlockingHit = true;
                outHit.ImpactPoint = new FVector(start.X, start.Y, LegacyFlatFloorZ);
                outHit.ImpactNormal = new FVector(0, 0, 1);
                return true;
            }
            return false;
        }
    }

    public static class UBGUFunctionLibrary
    {
        public static bool BGUProjectPointToNavigation(AActor pawn, FVector candidate, out FVector projected,
            object? navData, object? queryFilter, FVector queryExtent)
        { projected = default; return false; }
    }
}
