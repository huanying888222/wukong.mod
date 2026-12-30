using System;
using System.Collections.Generic;
using WkAccess.Core.Navigation;

namespace WkAccess.Core.Exploration;

// A broad-phase exclusion only. A corner overlap can reject a possible route but never
// authorizes passage through a nonblocking trigger volume.
public readonly struct FlightExclusion
{
    private readonly WorldPoint _mid, _size;
    public FlightExclusion(WorldPoint mid, WorldPoint size) => (_mid, _size) = (mid, size);

    public bool Separates(WorldPoint from, WorldPoint to, double radius, double half)
    {
        if (!from.Valid || !to.Valid || !_mid.Valid || !_size.Valid ||
            !(_size.X > 0 && _size.Y > 0 && _size.Z > 0 && radius > 0 && half >= radius)) return false;
        return Apart(from.X, to.X, _mid.X, _size.X + radius) || Apart(from.Y, to.Y, _mid.Y, _size.Y + radius) ||
            Apart(from.Z, to.Z, _mid.Z, _size.Z + half);
    }

    private static bool Apart(double a, double b, double middle, double extent) =>
        Math.Min(a, b) > middle + extent || Math.Max(a, b) < middle - extent;
}

// A local survey, never authorization to move. Positions are capsule centres in
// metres. The limit callback includes the game's approach margin and returns null on no data.
public sealed class FlightPath
{
    public WorldPoint Start { get; }
    public WorldPoint End { get; }
    public double Rise { get; }
    public double Across { get; }
    public double Descent { get; }

    private FlightPath(WorldPoint start, WorldPoint end, double altitude, double nearGround)
    {
        Start = start;
        End = end;
        Rise = altitude - start.Z;
        Across = start.HorizontalTo(end);
        Descent = Math.Max(0, altitude - end.Z - nearGround);
    }

    internal static bool IsCloudMap(int level) => level is 9 or 98;

    public static bool Eligible(int level, bool supportRide, bool correctMode, bool manualControl, bool canDismount,
        bool inBattle, bool streaming, bool sameTarget) =>
        IsCloudMap(level) && supportRide && correctMode && manualControl && canDismount && !inBattle && !streaming && sameTarget;

    public static bool Local(WorldPoint start, WorldPoint end, double halfHeight)
    {
        // Limit the number of native samples taken by a manual query. Beyond this scope
        // we have no evidence that all intermediate collision geometry is resident.
        if (!start.Valid || !end.Valid || !(halfHeight > 0)) return false;
        double horizontal = start.HorizontalTo(end);
        return horizontal >= 2 * halfHeight && horizontal <= 40 && Math.Abs(start.Z - end.Z) <= 12;
    }

    public static FlightPath? Find(WorldPoint start, WorldPoint end, double halfHeight, double lowAir,
        Func<WorldPoint, double?> ceiling, Func<WorldPoint, WorldPoint, bool> sweep, double radius = 0, double hoverClearance = 0)
    {
        if (!Local(start, end, halfHeight) || !(lowAir > 0) || !WorldPoint.Finite(lowAir) ||
            !(radius >= 0 && radius <= halfHeight) || !WorldPoint.Finite(hoverClearance) ||
            hoverClearance != 0 && hoverClearance < halfHeight) return null;
        double horizontal = start.HorizontalTo(end);
        int samples = (int)Math.Ceiling(horizontal);
        double minimum = double.PositiveInfinity;
        double sideX = radius * (start.Y - end.Y) / horizontal;
        double sideY = radius * (end.X - start.X) / horizontal;
        for (int i = 0; i <= samples; ++i)
        {
            double fraction = (double)i / samples;
            double x = start.X + (end.X - start.X) * fraction, y = start.Y + (end.Y - start.Y) * fraction;
            if (!Sample(x, y) || (radius > 0 && (!Sample(x + sideX, y + sideY) || !Sample(x - sideX, y - sideY))))
                return null;
        }
        // Pure vertical lift, level flight, then a vertical approach to a low dismount.
        // A failed segment invalidates this whole candidate. Never join two partial plans.
        for (int factor = 2; factor <= 6; factor += 2)
        {
            // A player already on the cloud can cruise at the present height. The ground
            // survey still budgets a full vertical lift before crossing.
            double z = hoverClearance > 0
                ? Math.Max(start.Z, end.Z + hoverClearance) + (factor - 2) * halfHeight
                : Math.Max(start.Z, end.Z) + factor * halfHeight;
            if (!(z < minimum)) break;
            var top = new WorldPoint(start.X, start.Y, z);
            var above = new WorldPoint(end.X, end.Y, z);
            if ((z > start.Z && !sweep(start, top)) || !sweep(top, above) || !sweep(above, end)) continue;
            return new FlightPath(start, end, z, Math.Max(hoverClearance, Math.Min(lowAir / 2, halfHeight)));
        }
        return null;

        bool Sample(double x, double y)
        {
            if (ceiling(new WorldPoint(x, y, start.Z)) is not double height || !WorldPoint.Finite(height)) return false;
            minimum = Math.Min(minimum, height);
            return true;
        }
    }

    public string Describe(string name, IReadOnlyDictionary<string, string> text)
    {
        string facing = new DirectionText(text).Facing(Start.BearingTo(End, 0)!.Value);
        if (Rise >= .05) return string.Format(text["flight.plan"], name, Rise, facing, Across, Descent);
        return Descent < .05 ? string.Format(text["flight.cruise"], name, facing, Across)
            : string.Format(text["flight.approach"], name, facing, Across, Descent);
    }
}
