using WkAccess.TeleportCheck;

namespace UnrealEngine.Engine;

public class AActor
{
    public bool IsDestroyed { get; set; }

    public virtual FVector GetActorLocation() => new FVector();
}

public class APawn : AActor
{
}

public class AController
{
    public FRotator CurrentRotation { get; private set; }

    public FRotator GetControlRotation() => CurrentRotation;

    public void SetControlRotation(FRotator rotation)
    {
        CurrentRotation = rotation;
        TestState.RecordFacing(rotation.Yaw);
    }
}
