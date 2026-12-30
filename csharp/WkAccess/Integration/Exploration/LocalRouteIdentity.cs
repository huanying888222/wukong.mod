using System;
using WkAccess.Core.Navigation;

namespace WkAccess.Core.Exploration;

// Identifies a streamed actor independently of its temporary Unreal wrapper.
// An old stand is only a destination for advisory guidance, never an interaction.
public sealed class LocalRouteIdentity
{
    public NearbyId Id { get; }
    public int Map { get; }
    public string Guid { get; }
    public string Name { get; }
    public NearbyKind Kind { get; }
    private readonly string _save;
    private readonly int _cycle;
    public WorldPoint? Stand { get; private set; }

    public LocalRouteIdentity(NearbyId id, int map, string guid, string name, NearbyKind kind, string save, int cycle)
        => (Id, Map, Guid, Name, Kind, _save, _cycle) = (id, map, guid, name, kind, save, cycle);

    public bool InWorld(long scene, int map, string save, int cycle) =>
        Id.Scene == scene && Map > 0 && Map == map && !string.IsNullOrWhiteSpace(_save) &&
        _save == save && _cycle == cycle;

    public bool Matches(NearbyId id, string guid, NearbyKind kind) =>
        id.Scene == Id.Scene && !string.IsNullOrWhiteSpace(Guid) && Guid == guid && Kind == kind;

    public void Remember(RouteResult path)
    {
        if (path.Distance.State == RouteState.Reachable && path.Points.Count > 0)
            Stand = path.Points[path.Points.Count - 1];
    }
}
