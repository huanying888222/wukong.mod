using System;
using System.Collections.Generic;
using WkAccess.Core.Navigation;

namespace WkAccess.Core.Exploration;

/// <summary>One origin and planning revision. A shrine is a route anchor, never proof of a reward.</summary>
public sealed class ShrineSearch
{
    private readonly List<ShrineLeg> _departures = new();
    private readonly HashSet<int> _seen = new();
    private readonly TravelPoint _destination;
    private readonly WorldPoint _origin;
    private readonly long _scene;
    private readonly int _map;
    private readonly ShrinePreference _preference;
    private RouteDistance _direct;
    public long Revision { get; }
    public bool AtDeparture { get; private set; }
    public bool CanStopAtDeparture(Func<TravelPoint, bool> eligible)
    {
        foreach (var leg in _departures)
            if (leg.Walk.WalkingMetres == 0 && eligible(leg.Point)) return true;
        return false;
    }

    public static ShrinePreference Preference(int saved) => saved switch
    {
        1 => ShrinePreference.Time,
        2 => ShrinePreference.LessWalking,
        _ => ShrinePreference.WalkOnly
    };

    public ShrineSearch(long revision, long scene, int map, WorldPoint origin, TravelPoint destination,
        ShrinePreference preference)
    {
        Revision = revision;
        _scene = scene;
        _map = map;
        _origin = origin;
        _destination = destination;
        _preference = preference;
        _direct = RouteDistance.Unknown(revision);
    }

    public bool Current(long scene, int map, WorldPoint origin, ShrinePreference preference) =>
        _scene == scene && map > 0 && _map == map && _preference == preference &&
        _origin.Valid && origin.Valid && Math.Abs(_origin.Z-origin.Z)<=.02 && _origin.HorizontalTo(origin)<=.30;

    public bool Measure(TravelPoint point, RouteDistance walk, bool selectedByGame)
    {
        if (walk.Revision != Revision || point.MapId != _map || point.Id <= 0 ||
            point.Name.Length == 0 || _seen.Contains(point.Id)) return false;
        if (ShrineRoute.Same(point, _destination))
        {
            _direct = walk;
            _seen.Add(point.Id);
            return true;
        }
        if (_preference == ShrinePreference.WalkOnly || walk.WalkingMetres is not double metres ||
            (metres == 0 && !selectedByGame)) return false;
        _seen.Add(point.Id);
        _departures.Add(new ShrineLeg(point, walk));
        if (metres == 0) AtDeparture = true;
        return true;
    }

    public ShrineRoute Compare(IReadOnlyList<TravelPoint>? available, Func<TravelPoint, bool> eligible,
        RouteDistance? verifiedLastWalk = null, int? currentStand = null, double? speed = null,
        Func<TravelPoint,TravelPoint,double?>? transferSeconds = null)
    {
        var starts = _departures.FindAll(leg => eligible(leg.Point) &&
            (leg.Walk.WalkingMetres != 0 || leg.Point.Id == currentStand));
        // The native arrival component need not be the interaction stand. No assumed zero-length leg.
        var last = verifiedLastWalk is { } walk && walk.Revision == Revision
            ? walk : RouteDistance.Unknown(Revision);
        return ShrineRoute.Compare(_direct, starts, new[] { new ShrineLeg(_destination, last) },
            available, _preference, speed, transferSeconds);
    }
}
