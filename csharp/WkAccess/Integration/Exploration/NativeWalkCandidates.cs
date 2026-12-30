using System;
using System.Collections.Generic;
using WkAccess.Core.Navigation;

namespace WkAccess.Core.Exploration;

// Keep complete, independently verified approaches. A manual route is a fallback,
// never a reason to stop looking for a walkable route or prune a longer safe one.
internal sealed class NativeWalkCandidates<T> where T : class
{
    private readonly List<(T Path, bool Fallback, double Length)> _routes = new();
    private double _shortest = double.PositiveInfinity;

    internal int Count => _routes.Count;
    internal bool HasWalk => !double.IsPositiveInfinity(_shortest);
    internal bool CanImprove(double lowerBound) => lowerBound >= 0 && lowerBound < _shortest;

    // A blocked nearest stand says nothing about the next side of a gate.
    // Keep previews and shrine cost comparisons on the original search order.
    internal bool NeedsSurface(bool guidance, int tried, int seats) =>
        !HasWalk && seats > 0 && tried >= Math.Min(seats, guidance ? 3 : 1);

    internal void Add(T path, bool fallback, double length)
    {
        if (!(length >= 0 && WorldPoint.Finite(length))) return;
        _routes.Add((path, fallback, length));
        if (!fallback) _shortest = Math.Min(length, _shortest);
    }

    internal T? Best(Func<T, bool> valid)
    {
        _routes.Sort((a, b) => a.Fallback != b.Fallback
            ? a.Fallback.CompareTo(b.Fallback) : a.Length.CompareTo(b.Length));
        foreach (var route in _routes)
            if (valid(route.Path)) return route.Path;
        return null;
    }

    internal void Clear()
    {
        _routes.Clear();
        _shortest = double.PositiveInfinity;
    }
}
