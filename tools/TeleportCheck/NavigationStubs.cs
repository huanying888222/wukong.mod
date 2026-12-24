using System.Threading.Tasks;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.TeleportCheck;

namespace WkAccess.BM.Navigation;

public static class InteractLanding
{
    public static bool TryComputeLanding(AActor actor, FVector playerPos, bool liveEnemy,
        out FVector landingPt, out string diag)
    {
        if (TestState.InteractLandingAvailable && TestState.InteractLandingOverride.HasValue)
        {
            landingPt = TestState.InteractLandingOverride.Value;
            diag = "测试替身：使用配置的交互落点";
            return true;
        }
        landingPt = default;
        diag = "测试替身：无交互落点";
        return false;
    }

    public static bool TryGetFacingYaw(AActor actor, out float yaw)
    {
        yaw = TestState.FacingYaw;
        return true;
    }
}

public static class TeleportPreloader
{
    public static Task? Arm(string name, float x, float y, float z)
    {
        TestState.RecordPreloadArm();
        var factory = TestState.PreloadFactory;
        return factory != null ? factory(name) : Task.CompletedTask;
    }

    public static void ReleaseAfterArrival() => TestState.RecordPreloadRelease();
}

public static class NavMenu
{
    internal static void PlayNearBeep(FVector targetPos, double az, double dist) => TestState.RecordBeep();

    internal static System.Action CaptureTeleportCleanup() => OnTeleportArrived;
    public static void OnTeleportArrived() => TestState.RecordArrivalCleanup();
}

public static class EnvironmentScanner
{
    public static double RecalcAzimuth(FVector targetPos) => 0;
}
