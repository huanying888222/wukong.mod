using WkAccess.TravelBoundaryCheck;

namespace UnrealEngine.Engine;

public class AActor
{
    public string GetName() => NavTestState.Label(this);
    public FRotator GetActorRotation() => default;
    public bool IsDestroyed { get; set; }
    public bool Hidden { get; set; }
    public virtual FVector GetActorLocation() => default;
    public virtual FVector GetActorForwardVector() => new FVector(1, 0, 0);
    public virtual void SetActorRotation(FRotator rotation, bool teleportPhysics) { }
}

public class APawn : AActor
{
}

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
public class ACharacter : APawn
{
    public UCapsuleComponent CapsuleComponent { get; } = new();
    public UCharacterMovementComponent CharacterMovement { get; } = new();
}

public class UCharacterMovementComponent
{
    public void StopMovementImmediately() { }
    public bool IsDestroyed => false;
    public bool IsFalling() => false;
    public bool IsMovingOnGround() => true;
    public float MaxStepHeight = 40f;
    public float MaxWalkSpeed = 400f;
    public EMovementMode MovementMode = EMovementMode.MOVE_Walking;
    public float GetWalkableFloorZ() => 0.7f;
}

public static class USystemLibrary
{
    public static bool LineTraceSingleByProfile(AActor worldContext, FVector start, FVector end, FName profileName,
        bool traceComplex, List<AActor> actorsToIgnore, EDrawDebugTrace drawDebugType, out FHitResult outHit,
        bool ignoreSelf, object? p1, object? p2, float p3)
    { outHit = default; return false; }
    public static bool CapsuleTraceSingleByProfile(AActor worldContext, FVector start, FVector end, float radius,
        float halfHeight, FName profileName, bool traceComplex, List<AActor> actorsToIgnore,
        EDrawDebugTrace drawDebugType, out FHitResult outHit, bool ignoreSelf, object? p1, object? p2, float p3)
    { outHit = default; return false; }
}

public static class UBGUFunctionLibrary
{
    public static bool BGUProjectPointToNavigation(AActor pawn, FVector candidate, out FVector projected,
        object? navData, object? queryFilter, FVector queryExtent)
    { projected = default; return false; }
}

public class AController
{
    public FRotator CurrentRotation { get; private set; }
    public FRotator GetControlRotation() => CurrentRotation;
    public void SetControlRotation(FRotator rotation) => CurrentRotation = rotation;
}

public class APlayerController : AController
{
    public void AddPitchInput(float value) { }
    public readonly List<float> YawInputs = new();

    /// <summary>正式镜头泵的 2.5 倍遗留缩放由引擎完成；这里按同一倍率模拟。</summary>
    public void AddYawInput(float value)
    {
        YawInputs.Add(value);
        var cur = GetControlRotation();
        SetControlRotation(new FRotator(cur.Pitch, cur.Yaw + value * 2.5f, cur.Roll));
    }
}

public class UWorld
{
    public List<AActor> Actors { get; } = new();

    public List<T> GetAllActorsOfClassList<T>() where T : AActor
        => Actors.OfType<T>().ToList();
}
