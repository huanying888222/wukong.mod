namespace WkAccess.A11yMod;

// Same camera channel and ignored target as BGUSelectLockTargetInRange.
internal static class TargetVisibility
{
    internal static bool Clear(APawn owner, APlayerController controller, BGUCharacterCS actor,
        string? socket = null)
    {
        if (!FThreading.IsInGameThread() || controller.IsDestroyed ||
            !ReferenceEquals(controller.GetControlledPawn(),owner) ||
            controller.PlayerCameraManager is not { IsDestroyed:false } camera ||
            owner.IsDestroyed || actor.IsDestroyed || actor.Hidden || actor.IsActorBeingDestroyed() ||
            !ReferenceEquals(owner.World,actor.World)) return false;
        var to = actor.GetActorLocation();
        if (socket != null)
        {
            if (actor.Mesh is not { IsDestroyed:false } mesh || !ReferenceEquals(mesh.GetOwner(),actor)) return false;
            var name = new FName(socket);
            if (!mesh.DoesSocketExist(name)) return false;
            to = mesh.GetSocketLocation(name);
        }
        return ClearPoint(owner, controller, actor, actor, to);
    }

    internal static bool ClearPoint(APawn owner, APlayerController controller, BGUCharacterCS enemy,
        BGUCharacterCS actor, FVector to)
    {
        if (controller.PlayerCameraManager is not { IsDestroyed:false } camera || actor.IsDestroyed ||
            actor.Hidden || actor.IsActorBeingDestroyed() || !ReferenceEquals(owner.World, actor.World)) return false;
        var from = camera.GetCameraLocation();
        if (from.ContainsNaN() || to.ContainsNaN()) return false;
        var ignore = new List<AActor> { actor };
        if (!ReferenceEquals(actor, enemy)) ignore.Add(enemy);
        UBGUSelectUtil.LineTraceSimple(owner,from,to,(ETraceTypeQuery)0,false,out var hit,ignore,false);
        return hit != null && !hit.IsBlockingHit;
    }
}
