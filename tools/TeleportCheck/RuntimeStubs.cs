namespace UnrealEngine.Runtime;

public readonly struct FVector
{
    public readonly float X;
    public readonly float Y;
    public readonly float Z;

    public FVector(float x, float y, float z)
    {
        X = x;
        Y = y;
        Z = z;
    }
}

public readonly struct FRotator
{
    public readonly float Pitch;
    public readonly float Yaw;
    public readonly float Roll;

    public FRotator(float pitch, float yaw, float roll)
    {
        Pitch = pitch;
        Yaw = yaw;
        Roll = roll;
    }
}

public delegate void FSimpleDelegate();

/// <summary>
/// 测试替身：执行动作并按线程记录。正式代码依赖这个调用在返回前完成，
/// 因此替身同步执行，模拟已在游戏线程内联执行的情况。
/// </summary>
public static class FThreading
{
    public static void RunOnGameThread(FSimpleDelegate action)
    {
        WkAccess.TeleportCheck.TestState.RecordGameThreadInvocation();
        action();
    }
}
