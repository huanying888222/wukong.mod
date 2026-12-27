using WkAccess.ScanLandingCheck;

namespace UnrealEngine.Runtime
{
    public struct FVector
    {
        public float X, Y, Z;
        public FVector(float x, float y, float z) { X = x; Y = y; Z = z; }
        public override string ToString() => $"({X:F1},{Y:F1},{Z:F1})";
    }

    public struct FRotator
    {
        public readonly float Pitch, Yaw, Roll;
        public FRotator(float pitch, float yaw, float roll) { Pitch = pitch; Yaw = yaw; Roll = roll; }
    }

    public delegate void FSimpleDelegate();

    public static class FThreading
    {
        public static void RunOnGameThread(FSimpleDelegate action)
        {
            TestState.NoteGameThread();
            action();
        }
    }
}

namespace UnrealEngine.Engine
{
    using UnrealEngine.Runtime;

    public enum EMovementMode { MOVE_None, MOVE_Walking, MOVE_NavWalking, MOVE_Falling, MOVE_Swimming, MOVE_Flying }
    public enum EDrawDebugTrace { None }

    public readonly struct FName
    {
        public readonly string Name;
        public FName(string name) { Name = name ?? ""; }
    }

    public struct FHitResult
    {
        public bool BlockingHit;
        public bool StartPenetrating;
        public FVector ImpactPoint;
        public FVector ImpactNormal;
    }

    public class AActor
    {
        public bool IsDestroyed { get; set; }
        public bool Hidden { get; set; }
        public FVector Forward = new FVector(1, 0, 0);
        public FVector BaseLocation;
        readonly Dictionary<Type, object> _data = new();
        public virtual FVector GetActorLocation() => BaseLocation;
        internal virtual void ApplyLocation(FVector p) => BaseLocation = p;
        public virtual FVector GetActorForwardVector() => Forward;
        public virtual void SetActorRotation(FRotator rotation, bool teleportPhysics) => TestState.NoteFacing(rotation.Yaw);
        public T? GetData<T>() where T : class => _data.TryGetValue(typeof(T), out var v) ? (T)v : null;
        public void PutData<T>(T value) where T : class => _data[typeof(T)] = value;
    }

    public class APawn : AActor { }

    public class AController
    {
        public FRotator CurrentRotation { get; private set; }
        public virtual FRotator GetControlRotation() => CurrentRotation;
        public virtual void SetControlRotation(FRotator rotation) { CurrentRotation = rotation; TestState.NoteFacing(rotation.Yaw); }
    }

    public class UCapsuleComponent
    {
        public float CapsuleRadius = 34f;
        public float CapsuleHalfHeight = 90f;
        public FVector? ExplicitWorldLocation;
        public AActor? Owner;
        public float GetScaledCapsuleRadius() => CapsuleRadius;
        public float GetScaledCapsuleHalfHeight() => CapsuleHalfHeight;
        public FName GetCollisionProfileName() => new FName("Pawn");
        public FVector GetWorldLocation() => ExplicitWorldLocation ?? Owner?.BaseLocation ?? default;
    }

    public class UCharacterMovementComponent
    {
        public int Stops;
        public void StopMovementImmediately() => Stops++;
        public float MaxStepHeight = 45f;
        public float WalkableFloorZ = 0.7f;
        public EMovementMode MovementMode = EMovementMode.MOVE_Walking;
        public float GetWalkableFloorZ() => WalkableFloorZ;
    }

    public class ACharacter : APawn
    {
        public UCapsuleComponent CapsuleComponent;
        public UCharacterMovementComponent CharacterMovement = new();
        public ACharacter() { CapsuleComponent = new UCapsuleComponent { Owner = this }; }
    }

    public class UWorld { }

    public static class USystemLibrary
    {
        public static bool LineTraceSingleByProfile(AActor worldContext, FVector start, FVector end, FName profileName,
            bool traceComplex, List<AActor> actorsToIgnore, EDrawDebugTrace drawDebugType, out FHitResult outHit,
            bool ignoreSelf, object? p1, object? p2, float p3)
            => TestState.TraceLine(start, end, out outHit);

        public static bool CapsuleTraceSingleByProfile(AActor worldContext, FVector start, FVector end, float radius,
            float halfHeight, FName profileName, bool traceComplex, List<AActor> actorsToIgnore,
            EDrawDebugTrace drawDebugType, out FHitResult outHit, bool ignoreSelf, object? p1, object? p2, float p3)
            => TestState.TraceCapsule(start, end, radius, halfHeight, out outHit);
    }

    public static class UBGUFunctionLibrary
    {
        public static bool BGUProjectPointToNavigation(AActor pawn, FVector candidate, out FVector projected,
            object? navData, object? queryFilter, FVector queryExtent)
            => TestState.ProjectNavigation(candidate, out projected);
    }
}

namespace b1
{
    using UnrealEngine.Engine;
    using UnrealEngine.Runtime;

    public enum EBGUInteractUnitState { Unknown = 0, Active = 1, BeforeInactive = 2, AfterInactive = 3 }

    public sealed class BUC_InteractData
    {
        public int InteractiveUnitID;
        public double TrueActivableDistance;
        public int InteractCounter;
        public EBGUInteractUnitState InteractUnitStatePersistent;
        public QAAnchor? QAInteractRangeAnchor;
        public InteractiveComm? InteractiveUnitCommDesc;
    }

    public sealed class QAAnchor
    {
        public FVector WorldLocation;
        public FVector GetWorldLocation() => WorldLocation;
    }

    public sealed class InteractiveComm
    {
        public double InteractDistance;
        public double InteractAngle;
    }

    public sealed class BUC_UnitBarInfoData
    {
        public bool IsDead;
    }

    public static class BGU_DataUtil
    {
        public static T? GetReadOnlyData<T>(AActor? actor) where T : class => actor?.GetData<T>();
    }

    public static class BGUFuncLibActorTransformCS
    {
        public static void BGUSetActorLocation(AActor actor, FVector position, bool sweep, bool teleport,
            bool returnHit, bool forceUpdate)
            => WkAccess.ScanLandingCheck.TestState.ApplyMove(actor, position, forceUpdate);
    }
}
