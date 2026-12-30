using System;
using System.Collections.Generic;
using WkAccess.Core.Navigation;

namespace WkAccess.Core.Exploration;

public enum TerrainRoad { Unknown, Level, Rising, Falling, Blocked, Gap }

/// <summary>One requested, bounded survey. Only value samples survive between game ticks.</summary>
public sealed class TerrainSurvey
{
    public const int Count = 8;
    private readonly TerrainRoad[] _roads = new TerrainRoad[Count];
    private readonly bool[] _openings = new bool[Count];
    private readonly Dictionary<string, WorldPoint> _marks = new(StringComparer.Ordinal);
    private readonly double _yaw;
    public WorldPoint Origin { get; }
    public int Read { get; private set; }
    public bool Done => Read == Count;
    public double Bearing => (_yaw + 45 * Read) % 360;

    public TerrainSurvey(WorldPoint origin, double yaw)
    {
        if (!origin.Valid || !WorldPoint.Finite(yaw)) throw new ArgumentException();
        (Origin, _yaw) = (origin, yaw % 360);
    }

    // A turn reprojects each world bearing. A step away invalidates the set instead.
    public bool Current(WorldPoint feet) => feet.Valid && Origin.DistanceTo(feet) <= .35;

    public void Landmark(string name, WorldPoint point)
    {
        if (string.IsNullOrWhiteSpace(name) || !point.Valid || Math.Abs(point.Z - Origin.Z) > 2 ||
            Origin.HorizontalTo(point) < .25 || Origin.DistanceTo(point) > 15) return;
        if (!_marks.TryGetValue(name, out var old) || Origin.DistanceTo(point) < Origin.DistanceTo(old))
            _marks[name] = point;
    }

    private static bool Open(TerrainRoad road) => road is TerrainRoad.Level or TerrainRoad.Rising or TerrainRoad.Falling;

    public void Add(TerrainRoad road, bool leavingCover = false)
    {
        if (Done) throw new InvalidOperationException();
        _roads[Read] = road;
        _openings[Read++] = leavingCover && Open(road);
    }

    // Count cyclic runs, so front-left and front are the same opening. Unknown support
    // between directions is not a positive separator and cannot establish a junction.
    public bool Fork
    {
        get
        {
            if (!Done) return false;
            int runs = 0;
            for (int i = 0; i < Count; ++i)
            {
                if (_roads[i] is TerrainRoad.Unknown or TerrainRoad.Gap) return false;
                if (Open(_roads[i]) && _roads[(i + Count - 1) % Count] == TerrainRoad.Blocked) ++runs;
            }
            return runs >= 3;
        }
    }

    public string Describe(IReadOnlyDictionary<string, string> text, WorldPoint feet, double yaw)
    {
        if (!Current(feet)) return text["terrain.moved"];
        if (!Done || !WorldPoint.Finite(yaw)) return text["terrain.noSurroundings"];
        var direction = new DirectionText(text);
        var reports = new List<string>();
        // Round the angular offset once. Converting every ray through sin/cos
        // independently can duplicate sectors exactly at the 22.5 degree boundary.
        var directions = text["navigation.relative"].Split('|');
        string first = direction.Relative(default, new WorldPoint(1, 0, 0), yaw % 360 - _yaw);
        int offset = Array.IndexOf(directions, first);
        if (offset < 0) return text["terrain.noSurroundings"];
        if (Fork) reports.Add(text["terrain.fork"]);
        foreach (var pair in _marks)
            if (feet.HorizontalTo(pair.Value) >= .25 && Math.Abs(feet.Z - pair.Value.Z) <= 2)
                reports.Add(string.Format(text["terrain.landmark"], direction.Relative(feet, pair.Value, yaw), pair.Key));
        Report("terrain.opening", i => _openings[i]);
        Report("terrain.level", i => _roads[i] == TerrainRoad.Level);
        Report("terrain.rising", i => _roads[i] == TerrainRoad.Rising);
        Report("terrain.falling", i => _roads[i] == TerrainRoad.Falling);
        Report("terrain.blocked", i => _roads[i] == TerrainRoad.Blocked);
        Report("terrain.gap", i => _roads[i] == TerrainRoad.Gap);
        return reports.Count == 0 ? text["terrain.noSurroundings"] : AreaState.Place(text, reports.ToArray());

        void Report(string key, Func<int, bool> include)
        {
            var group = new List<string>();
            for (int i = 0; i < Count; ++i)
                if (include(i)) group.Add(directions[(offset + i) % Count]);
            if (group.Count != 0) reports.Add(string.Format(text[key], string.Join("、", group)));
        }
    }
}
