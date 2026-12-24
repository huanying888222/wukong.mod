using WkAccess.TravelBoundaryCheck;

namespace b1;

public static class BGUFuncLibActorTransformCS
{
    public static void BGUSetActorLocation(AActor actor, FVector location, bool sweep, bool teleport,
        bool needReturnHitResult, bool forceUpdate)
    {
        NavTestState.RecordTeleport(new TeleportBoundaryCall
        {
            Kind = "SetActorLocation",
            Actor = NavTestState.Label(actor),
            X = location.X,
            Y = location.Y,
            Z = location.Z,
            Success = NavTestState.TeleportMoveEnabled && !NavTestState.TeleportMoveThrows,
            Detail = NavTestState.TeleportMoveEnabled
                ? (NavTestState.TeleportMoveThrows ? "模拟移动接口异常" : "移动成功")
                : "模拟移动接口不移动",
        });
        if (NavTestState.TeleportMoveThrows)
            throw new InvalidOperationException("测试替身：移动接口异常");
        if (!NavTestState.TeleportMoveEnabled) return;
        switch (actor)
        {
            case FakeActor a:
                a.Position = location;
                break;
            case FakePawn p:
                p.Position = location;
                break;
        }
    }
}
