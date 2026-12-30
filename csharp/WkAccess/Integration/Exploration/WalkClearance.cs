using System;

namespace WkAccess.Core.Exploration;

// UE movement units are centimetres and seconds. The direction filter and the
// translational stopping distance are independent in the game's normal mover.
public static class WalkClearance
{
    // All inputs in centimetres. Only a pending manual guide can be rejoined
    // after movement. Other consumers depend on an exact origin measurement.
    internal static bool OriginFits(double xy, double z, bool active, bool allowMovingStart, double drift)
    {
        if (!(xy >= 0 && z >= 0)) return false;
        if (!active) return xy <= drift && z <= drift;
        if (!allowMovingStart) return xy <= 30 && z <= drift;
        return xy <= RouteFollower.SearchDrift * 100 && z <= 150;
    }

    // NormalMoveMode consumes one unit direction and closes it on Finish. The
    // filter can retain a direction on a turn, but does not hold the axis down.
    // Bound one accepted game frame, including an acceleration from rest.
    internal static double? Pulse(double speed, double limit, double acceleration, double braking,
        double radius, double delta)
    {
        if (!(speed >= 0 && limit > 0 && acceleration > 0 && delta > 0 && delta <= .1) ||
            double.IsInfinity(acceleration) || double.IsInfinity(limit)) return null;
        const double longestFrame = .1;
        double peak = Math.Min(limit, speed + acceleration * longestFrame);
        return Required(speed, peak, braking, radius, longestFrame, 0);
    }

    internal static bool TurnReady(double from, double to, double quiet, double filter) =>
        quiet >= filter || Math.Abs(Math.IEEERemainder(to - from, 360)) <= 8;

    public static double? Required(double speed, double limit, double braking, double radius,
        double frameSeconds, double filterSeconds)
    {
        if (!(speed>=0 && limit>0 && braking>0 && radius>0 && filterSeconds>=0 &&
            frameSeconds>0 && frameSeconds<=.1) || double.IsInfinity(braking)) return null;
        double v=Math.Max(speed,limit);
        double distance=radius+v*(filterSeconds+frameSeconds)+v*v/(2*braking);
        return distance>0 && distance<=800 ? distance : null;
    }
}
