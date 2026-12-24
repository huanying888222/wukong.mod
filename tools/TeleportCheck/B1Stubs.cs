using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.TeleportCheck;

namespace b1;

public static class BGUFuncLibActorTransformCS
{
    public static void BGUSetActorLocation(AActor actor, FVector location, bool sweep, bool teleport,
        bool needReturnHitResult, bool forceUpdate)
    {
        var request = new MoveRequest(location, 0);
        TestState.RecordMove(location);
        TestState.MoveHandler?.Invoke(request);
    }
}
