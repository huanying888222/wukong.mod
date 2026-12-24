using WkAccess.TravelBoundaryCheck;

namespace UnrealEngine.Engine;

public class AActor
{
    public string GetName() => NavTestState.Label(this);
    public FRotator GetActorRotation() => default;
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
