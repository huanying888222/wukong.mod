using WkAccess.NavMenuCheck;

namespace UnrealEngine.Engine;

public class AActor
{
    public bool IsDestroyed { get; set; }
    public virtual FVector GetActorLocation() => default;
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

public class UWorld
{
    public List<AActor> Actors { get; } = new();

    public List<T> GetAllActorsOfClassList<T>() where T : AActor
        => Actors.OfType<T>().ToList();
}
