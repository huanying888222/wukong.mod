using System;

namespace WkAccess.Core.Navigation;

public enum Grade { Unknown, Brief, Level, Up, Down }

public struct GroundProfile
{
    // Provisional speech thresholds, not tests of walkability. Calibrate with actual ground samples.
    private const double LookAhead = 5, MinimumRise = 1, LevelRun = 3;
    private const double LevelRatio = 0.08;

    private WorldPoint _previous;
    private double _length, _rise;
    private int _direction;
    public Grade Result { get; private set; }

    public GroundProfile(WorldPoint ground) : this() => _previous = ground;

    // Append only adjacent, supported points up to the next special action or unverified join.
    // Return false as soon as the local result is final, even if the remaining route is long.
    public bool Append(WorldPoint end)
    {
        var start = _previous;
        _previous = end;
        if (!start.Valid || !end.Valid) { Result = Grade.Unknown; return false; }
        double run = start.HorizontalTo(end), dz = end.Z - start.Z;
        if (!WorldPoint.Finite(run) || Math.Abs(dz) > run) { Result = Grade.Unknown; return false; }
        if (run == 0) return true;
        double grade = dz / run;
        int sign = Math.Abs(grade) <= LevelRatio ? 0 : Math.Sign(grade);
        // Never look through a landing or a crest to announce a later slope.
        if (_length != 0 && _direction != sign) return false;
        _direction = sign;
        double take = Math.Min(run, LookAhead - _length);
        _rise += grade * take;
        _length += take;
        if (_direction == 0 && _length >= LevelRun) { Result = Grade.Level; return false; }
        if (Math.Abs(_rise) >= MinimumRise)
        {
            Result = _rise > 0 ? Grade.Up : Grade.Down;
            return false;
        }
        Result = Grade.Brief;
        return _length < LookAhead;
    }
}
