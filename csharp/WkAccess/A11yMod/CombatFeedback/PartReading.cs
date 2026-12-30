namespace WkAccess.A11yMod;

public enum PartReach { Unknown, Inside, Outside, Height }

/// <summary>Current cast and verified contact point, all game-space distances in centimetres.</summary>
public readonly struct PartRange
{
    public int Skill { get; }
    public double Radius { get; }
    public double Height { get; }

    public PartRange(int skill, double radius, double height)
    {
        this = default;
        if (skill > 0 && radius > 0 && radius < double.PositiveInfinity &&
            height >= 0 && height < double.PositiveInfinity)
            (Skill, Radius, Height) = (skill, radius, height);
    }

    public PartReach Check(double distance, double z)
    {
        if (Skill <= 0 || !(distance >= 0 && distance < double.PositiveInfinity) || !(Math.Abs(z) <= distance))
            return PartReach.Unknown;
        if (Height > 0 && Math.Abs(z) > Height) return PartReach.Height;
        return distance <= Radius ? PartReach.Inside : PartReach.Outside;
    }
}
