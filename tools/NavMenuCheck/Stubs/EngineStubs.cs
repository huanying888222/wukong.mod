using WkAccess.NavMenuCheck;

namespace UnrealEngine.Engine;

public class AActor
{
    static readonly object TestWorld = new();
    public object? World = TestWorld;
    public bool IsDestroyed { get; set; }
    public bool Hidden { get; set; }
    public virtual FVector GetActorLocation() => default;
    public virtual FVector GetActorForwardVector() => new FVector(1, 0, 0);
    public virtual void SetActorRotation(FRotator rotation, bool teleportPhysics) { }
    public virtual void GetActorBounds(bool bOnlyCollidingComponents, out FVector origin, out FVector boxExtent, bool bIncludeFromChildActors)
    {
        origin = GetActorLocation();
        boxExtent = default;
    }
}

public class APawn : AActor
{
}

public class AController
{
    public FRotator CurrentRotation { get; private set; }
    public FRotator GetControlRotation() => CurrentRotation;
    public void SetControlRotation(FRotator rotation) => CurrentRotation = rotation;
}

// 第 54 项 BossDistance 所需的最小编译替身；导航既有 FakeActor 不是 BGUCharacterCS，不会触发估距。
public class USkeletalMeshComponent
{
    public AActor? Owner;
    public bool IsDestroyed;
    public AActor? GetOwner() => Owner;
    public bool GetClosestPointOnPhysicsAsset(FVector worldPosition, out FVector closestWorldPosition, out FVector normal, out FName boneName, out float distance)
    {
        closestWorldPosition = default;
        normal = default;
        boneName = FName.None;
        distance = 0f;
        return false;
    }
    public int GetBoneIndex(FName boneName) => -1;
    public float GetClosestPointOnCollision(FVector point, out FVector pointOnBody, FName boneName)
    {
        pointOnBody = default;
        return 0f;
    }
    public FVector GetSocketLocation(FName socketName) => default;
}

public class UWorld
{
    public List<AActor> Actors { get; } = new();

    public List<T> GetAllActorsOfClassList<T>() where T : AActor
        => Actors.OfType<T>().ToList();
}
