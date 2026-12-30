using System;

namespace WkAccess.Core.Navigation;

/// <summary>World position in metres. Convert UE centimetres once at the game boundary.</summary>
public readonly struct WorldPoint
{
    public readonly double X, Y, Z;
    public WorldPoint(double x, double y, double z) => (X, Y, Z) = (x, y, z);
    public static WorldPoint FromCentimetres(double x, double y, double z) => new(x / 100, y / 100, z / 100);
    public bool Valid => Finite(X) && Finite(Y) && Finite(Z);

    public double DistanceTo(WorldPoint other)
    {
        double x = other.X - X, y = other.Y - Y, z = other.Z - Z;
        return Math.Sqrt(x * x + y * y + z * z);
    }

    internal static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    internal double HorizontalTo(WorldPoint other)
    {
        double x = other.X - X, y = other.Y - Y;
        return Math.Sqrt(x * x + y * y);
    }

    // Signed azimuth for both the unrounded sound direction and the spoken camera-relative sector.
    public double? BearingTo(WorldPoint other, double yawDegrees)
    {
        if (!Valid || !other.Valid || !Finite(yawDegrees)) return null;
        double x = other.X - X, y = other.Y - Y;
        if (!Finite(x) || !Finite(y) || (x == 0 && y == 0)) return null;
        double angle = (Math.Atan2(y, x) * 180 / Math.PI - yawDegrees % 360) % 360;
        return angle > 180 ? angle - 360 : angle <= -180 ? angle + 360 : angle;
    }
}
