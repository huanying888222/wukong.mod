using System;
using UnrealEngine.Runtime;
using WkAccess.Core.Navigation;

namespace WkAccess.Navigation;

internal sealed partial class CameraControl
{
    internal bool FaceLanding(object route, WorldPoint player, WorldPoint target, bool verify)
    {
        if (!_follow.Current(route) || _follow.TakenOver || !ReadView(out var view)) return false;
        if (verify) return player.BearingTo(target, view.Yaw) is double difference && Math.Abs(difference) <= 5;
        if (player.BearingTo(target, 0) is not double yaw) return false;
        view.Controller.SetControlRotation(new FRotator(view.Control.Pitch, yaw, view.Control.Roll));
        return true;
    }
}
