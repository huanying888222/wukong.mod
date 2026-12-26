using WkAccess.TeleportCheck;

namespace UnrealEngine.Engine;

public class AActor
{
    public bool IsDestroyed { get; set; }

    public virtual FVector GetActorLocation() => new FVector();
    // AD659-61：旧 TeleportCheck 直接编译 TeleportHelper.cs；新扫描朝向出口调用此引擎封装，
    // 这条旧工具路径不触发它，只补最小签名以保持原回归可编译，不改变旧断言。
    public virtual void SetActorRotation(FRotator rotation, bool teleportPhysics) { }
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
