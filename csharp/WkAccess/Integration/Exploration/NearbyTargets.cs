using System;
using System.Collections.Generic;
using WkAccess.Core.Navigation;
using WkAccess.Core.Settings;

namespace WkAccess.Core.Exploration;

// All is a browsing scope only. Each live actor still has exactly one category.
public enum NearbyCategory { Interaction, Building, Enemy, All }
public enum NearbyKind { Other, Herb, Chest, Npc, Mechanism, Breakable, Shrine, Meditation, Pickup, Enemy, Animal, Hazard }

public readonly struct NearbyId : IEquatable<NearbyId>
{
    public long Scene { get; }
    public string Key { get; }
    public long Generation { get; }
    public NearbyId(long scene, string key, long generation) => (Scene, Key, Generation) = (scene, key, generation);
    public bool Equals(NearbyId other) => Scene == other.Scene && Key == other.Key && Generation == other.Generation;
    public override bool Equals(object? obj) => obj is NearbyId other && Equals(other);
    public override int GetHashCode() => Scene.GetHashCode() ^ (Key?.GetHashCode() ?? 0) ^ Generation.GetHashCode();
    public static bool operator ==(NearbyId a, NearbyId b) => a.Equals(b);
    public static bool operator !=(NearbyId a, NearbyId b) => !a.Equals(b);
}

public sealed class NearbyTarget
{
    public NearbyId Id { get; }
    public string Name { get; internal set; } = "";
    public WorldPoint Position { get; internal set; }
    public NearbyCategory Category { get; internal set; }
    public NearbyKind Kind { get; internal set; }
    public RouteDistance Route { get; internal set; }
    public double? InteractionMetres { get; internal set; }
    public bool IsInteractable { get; internal set; }
    public bool MissingItem { get; internal set; }
    internal bool AwaitingSelection;
    public string UnavailableKey => MissingItem ? "nearby.missingItem" :
        AwaitingSelection ? "route.cue.CheckStand" :
        Route.State == RouteState.Blocked ? "nearby.blocked" : "nearby.unknown";
    public string Details { get; internal set; } = "";
    internal WorldPoint RoutePosition;
    internal long? Pending;
    internal bool PendingGuidance;
    internal readonly long Order;

    internal NearbyTarget(NearbyId id, long order) => (Id, Order) = (id, order);
    public VolumeGroup ScanSound(WorldPoint origin, bool details)
    {
        if (details && Category != NearbyCategory.Enemy && InteractionMetres is > 0 && DistanceFrom(origin) <= InteractionMetres)
            return VolumeGroup.NearTarget;
        return Category switch
        {
            NearbyCategory.Enemy => VolumeGroup.ScanEnemy,
            NearbyCategory.Building => VolumeGroup.ScanBuilding,
            _ => VolumeGroup.ScanObject
        };
    }

    public double DistanceFrom(WorldPoint origin) => origin.DistanceTo(Position);

    internal bool UsesDirectDistance(bool combat) => Category == NearbyCategory.Enemy;
    internal double? ScanDistance(WorldPoint player, bool combat) =>
        UsesDirectDistance(combat) ? DistanceFrom(player) : Route.WalkingMetres;
}

public readonly struct NearbyRouteRequest
{
    public NearbyId Id { get; }
    public long Revision { get; }
    public WorldPoint Position { get; }
    internal NearbyRouteRequest(NearbyTarget target, long revision) =>
        (Id, Revision, Position) = (target.Id, revision, target.Position);
}

/// <summary>Game-thread registry. Pending route results are identified by scene, instance and request.</summary>
public sealed class NearbyTargets
{
    private readonly Dictionary<string, NearbyTarget> _targets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _generations = new(StringComparer.Ordinal);
    private readonly Queue<NearbyId> _routes = new();
    private readonly HashSet<NearbyId> _queued = new();
    private WorldPoint _player, _origin;
    private long _order, _revision;
    private long? _progress;
    private bool _browsing, _combat, _positioned, _animals, _paused;
    private NearbyCategory _category;
    private NearbyKind? _filter;
    private double _range = 200;
    public long Scene { get; private set; } = 1;
    public int Count => _targets.Count;
    public NearbyTarget? Selected { get; private set; }
    public NearbyTarget? Navigation { get; private set; }
    // A change to interactable invalidates the old path before the follower can
    // see it. This is permission to recheck the native stand, never proof of arrival.
    internal NearbyTarget? InteractionArrivalCandidate =>
        _progress == null && Navigation is { IsInteractable: true, MissingItem: false,
            InteractionMetres: > 0, Category: not NearbyCategory.Enemy,
            Kind: not (NearbyKind.Enemy or NearbyKind.Breakable or NearbyKind.Animal or NearbyKind.Hazard) } live
            ? live : null;
    public event Action<NearbyId>? Invalidated;
    public double Range
    {
        get => _range;
        set
        {
            if (!WorldPoint.Finite(value) || value <= 0) throw new ArgumentOutOfRangeException(nameof(value));
            if (_range == value) return;
            _range = value;
            RefreshScope();
        }
    }
    public bool IncludeAnimals
    {
        get => _animals;
        set { if (_animals != value) { _animals = value; RefreshScope(); } }
    }

    public void SetPlayer(WorldPoint player)
    {
        if (!player.Valid) throw new ArgumentException(nameof(player));
        _player = player;
        // The half-metre threshold only governs path costs, not the user's scan radius.
        if (Selected != null && !Eligible(Selected)) Selected = null;
        if (_positioned && _origin.DistanceTo(player) < .5) return;
        _origin = player;
        _positioned = true;
        RefreshRoutes(keepProgress: true);
    }

    public NearbyTarget? Find(NearbyId id) =>
        id.Scene == Scene && id.Key != null && _targets.TryGetValue(id.Key, out var t) && t.Id == id ? t : null;

    public NearbyTarget? Observe(NearbyId id, string name, WorldPoint position, NearbyCategory category,
        NearbyKind kind, double? interactionMetres = null, bool interactable = false, string details = "",
        bool missingItem = false)
    {
        if (id.Scene != Scene || string.IsNullOrWhiteSpace(id.Key) || id.Generation < 1) return null;
        if (category == NearbyCategory.All || !position.Valid || string.IsNullOrWhiteSpace(name))
        {
            Remove(id);
            return null;
        }
        var t = Find(id);
        if (t == null)
        {
            if (_generations.TryGetValue(id.Key, out long generation) && generation >= id.Generation) return null;
            if (_targets.TryGetValue(id.Key, out var previous)) Remove(previous.Id);
            _generations[id.Key] = id.Generation;
            t = new NearbyTarget(id, ++_order) { RoutePosition = position };
            _targets.Add(id.Key, t);
        }
        // This restriction concerns the selected interaction, not the walkability of the area.
        // Only the game's owner-specific item check can supply it. Focus and distance cannot.
        if (category == NearbyCategory.Enemy) missingItem = false;
        if (missingItem) interactable = false;
        bool changed = t.MissingItem != missingItem || t.RoutePosition.DistanceTo(position) >= .25 || t.Category != category ||
            t.Kind != kind || t.InteractionMetres != interactionMetres || t.IsInteractable != interactable;
        t.Name = name;
        t.Position = position;
        t.Category = category;
        t.Kind = kind;
        t.InteractionMetres = interactionMetres;
        t.IsInteractable = interactable;
        t.MissingItem = missingItem;
        t.Details = details;
        if (changed) InvalidateRoute(t);
        if (t == Selected && !Eligible(t)) Selected = null;
        QueueRoute(t);
        return t;
    }

    public bool Remove(NearbyId id)
    {
        var t = Find(id);
        if (t == null) return false;
        _targets.Remove(id.Key);
        if (t == Selected) Selected = null;
        if (t == Navigation) StopNavigation();
        Invalidated?.Invoke(id);
        return true;
    }

    public void Clear()
    {
        var old = new List<NearbyTarget>(_targets.Values);
        _targets.Clear();
        _generations.Clear();
        _queued.Clear();
        _routes.Clear();
        _browsing = _positioned = _paused = false;
        Selected = Navigation = null;
        _progress = null;
        Scene++;
        foreach (var t in old) Invalidated?.Invoke(t.Id);
    }

    internal bool Select(NearbyTarget target, bool combat = false)
    {
        ResetBrowse();
        // A live actor chosen by the scan menu has already passed that menu's
        // filters. An old browse category/radius cannot veto this explicit lock.
        _category = target.Category;
        _filter = null;
        _browsing = true;
        if (!_positioned || !ReferenceEquals(Find(target.Id),target)) return false;
        _paused = false;
        _combat = combat;
        Selected = target;
        QueueRoute(target);
        return true;
    }

    public bool StartNavigation(NearbyId id)
    {
        var target = Find(id);
        if (target == null) return false;
        StopNavigation();
        Navigation = target;
        return true;
    }
    public void StopNavigation()
    {
        if (Navigation is { PendingGuidance: true } old)
        {
            InvalidateRoute(old);
            if (Find(old.Id) != null) QueueRoute(old);
        }
        _progress = null;
        Navigation = null;
    }

    public bool Pinned(NearbyId id) => Navigation?.Id == id;

    // Refresh may remove the actor. Read each remaining role after the previous callback.
    public void RefreshTracked(Action<NearbyTarget> refresh)
    {
        var selected = Selected;
        if (selected != null) refresh(selected);
        var navigation = Navigation;
        if (navigation != null && navigation != selected) refresh(navigation);
    }

    private bool Eligible(NearbyTarget t) => _browsing && _positioned &&
        (_category == NearbyCategory.All || t.Category == _category) &&
        (!_filter.HasValue || _filter.Value == t.Kind) && (_animals || t.Kind != NearbyKind.Animal) &&
        t.DistanceFrom(_player) <= _range;

    // Compare the same distance that will be read. The source must be resolved independently
    // for each target because the combined list contains walkers and combat targets together.
    private (int Rank, double Metres, long Order) Key(NearbyTarget target) =>
        target.ScanDistance(_player, _combat) is double metres ? (0, metres, target.Order) :
        (target.Route.State == RouteState.Blocked ? 1 : 2, 0d, target.Order);

    public void ResetBrowse()
    {
        Selected = null;
        _browsing = false;
        PauseOrdering();
    }

    public NearbyTarget? Browse(NearbyCategory category, int step, bool combat = false, NearbyKind? filter = null)
    {
        if (_browsing && (_category != category || _filter != filter)) ResetBrowse();
        _paused = false;
        if (!_browsing || _combat != combat)
        {
            _category = category;
            _filter = filter;
            _combat = combat;
            _browsing = true;
            RefreshScope();
        }
        // Find the adjacent row and wrap boundary in one pass. Distances can change between
        // keystrokes, so the anchor is the selected instance, never a cached row index.
        var anchor = Selected;
        var anchorKey = anchor == null ? default : Key(anchor);
        NearbyTarget? adjacent = null, edge = null;
        (int Rank, double Metres, long Order) nextKey = default, edgeKey = default;
        int direction = step < 0 ? -1 : 1;
        foreach (var t in _targets.Values)
        {
            if (!Eligible(t)) continue;
            QueueRoute(t);
            var key = Key(t);
            if (edge == null || direction * key.CompareTo(edgeKey) < 0)
            {
                edge = t;
                edgeKey = key;
            }
            if (anchor != null && direction * key.CompareTo(anchorKey) > 0 &&
                (adjacent == null || direction * key.CompareTo(nextKey) < 0))
            {
                adjacent = t;
                nextKey = key;
            }
        }
        return Selected = step == 0 && anchor != null ? anchor : adjacent ?? edge;
    }

    // Stop background route sorting after inactivity. An active navigation request has its own budget.
    public void PauseOrdering()
    {
        if (_paused) return;
        _paused = true;
        _routes.Clear();
        _queued.Clear();
        foreach (var t in _targets.Values)
            if (t.Pending.HasValue && !Pinned(t.Id)) InvalidateRoute(t);
    }

    // Menus and interruptions keep the instances but invalidate all pre-pause measurements.
    public void PauseTracking()
    {
        PauseOrdering();
        RefreshRoutes();
    }

    private void RefreshScope()
    {
        if (Selected != null && !Eligible(Selected)) Selected = null;
        _routes.Clear();
        _queued.Clear();
        foreach (var t in _targets.Values)
        {
            if (t.Pending.HasValue && t != Navigation && (t.UsesDirectDistance(_combat) || !Eligible(t)))
                InvalidateRoute(t);
            QueueRoute(t);
        }
    }

    public void RefreshRoutes() => RefreshRoutes(keepProgress: false);

    private void RefreshRoutes(bool keepProgress)
    {
        foreach (var t in _targets.Values)
        {
            // Movement invalidates scan costs. A live guidance query checks the new feet
            // against the path itself. Keep its original endpoint for cumulative drift checks.
            if (keepProgress && t == Navigation && t.PendingGuidance) continue;
            InvalidateRoute(t, keepProgress);
            QueueRoute(t);
        }
    }
    private void InvalidateRoute(NearbyTarget target, bool keepProgress = false)
    {
        if (!keepProgress && target == Navigation) _progress = null;
        target.Pending = null;
        target.PendingGuidance = false;
        target.AwaitingSelection = false;
        if (!target.MissingItem) target.Route = default;
        else if (target.Route.State != RouteState.Blocked) target.Route = RouteDistance.Blocked(++_revision);
        target.RoutePosition = target.Position;
    }
    private void QueueRoute(NearbyTarget t)
    {
        if (!_paused && t.Pending == null && t.Route.Revision == null && !t.UsesDirectDistance(_combat) && Eligible(t) && _queued.Add(t.Id))
            _routes.Enqueue(t.Id);
    }

    public NearbyRouteRequest? TakeRoute(NearbyId id, bool refresh = false)
    {
        var t = Find(id);
        if (t == null || t.MissingItem || !_positioned || !refresh && (t.Pending != null || t.Route.Revision != null)) return null;
        InvalidateRoute(t);
        t.Pending = ++_revision;
        t.PendingGuidance = refresh && t == Navigation;
        return new NearbyRouteRequest(t, _revision);
    }

    // U/I/O has already selected one actor. Walking costs for other rows cannot be heard.
    // A deliberate Enter is independent of scan distance, including for enemy targets.
    internal NearbyTarget? Preview => !_paused && Navigation == null &&
        Selected is { Category: not NearbyCategory.Enemy, InteractionMetres: > 0, MissingItem: false } item &&
        Eligible(item) ? item : null;

    public bool IsPending(NearbyRouteRequest request) => Find(request.Id)?.Pending == request.Revision;

    public void CancelRoute(NearbyRouteRequest request)
    {
        if (Find(request.Id) is not { } t || t.Pending != request.Revision) return;
        InvalidateRoute(t);
        QueueRoute(t);
    }

    public bool Following(NearbyRouteRequest request) =>
        Navigation?.Id == request.Id && _progress == request.Revision;

    public void WithdrawProgress(NearbyRouteRequest request)
    {
        if (Following(request)) InvalidateRoute(Navigation!);
    }

    // Player movement invalidates a scan distance. Only the same verified route may replace it.
    public bool ReportProgress(NearbyRouteRequest request, double metres)
    {
        if (!Following(request) || !WorldPoint.Finite(metres) || metres < 0) return false;
        Navigation!.Route = RouteDistance.Verified(request.Revision, metres);
        return true;
    }

    public IReadOnlyList<NearbyRouteRequest> TakeRoutes(int budget, bool skipPinned = false)
    {
        if (budget <= 0 || _routes.Count == 0) return Array.Empty<NearbyRouteRequest>();
        var list = new List<NearbyRouteRequest>();
        while (budget-- > 0 && _routes.Count > 0)
        {
            var id = _routes.Dequeue();
            _queued.Remove(id);
            var t = Find(id);
            if (t == null || t.Pending != null || t.Route.Revision != null || t.UsesDirectDistance(_combat) || !Eligible(t) ||
                skipPinned && Pinned(id)) continue;
            t.Pending = ++_revision;
            t.RoutePosition = t.Position;
            list.Add(new NearbyRouteRequest(t, _revision));
        }
        return list;
    }

    public bool ApplyRoute(NearbyId id, RouteDistance result, bool awaitingSelection = false)
    {
        var t = Find(id);
        if (t == null || t.Pending == null || result.Revision != t.Pending) return false;
        if (awaitingSelection)
        {
            t.AwaitingSelection = true;
            result = RouteDistance.Unknown(t.Pending.Value);
        }
        t.Route = result;
        t.Pending = null;
        t.PendingGuidance = false;
        if (t == Navigation && result.State == RouteState.Reachable) _progress = result.Revision;
        return true;
    }

    public static string Label(IReadOnlyDictionary<string, string> text, DirectionText directions,
        WorldPoint player, NearbyTarget t, bool combat)
    {
        double? distance = t.ScanDistance(player, combat);
        string range = distance is double metres ? string.Format(text["nearby.distance"], metres)
            : text[t.UnavailableKey];
        return t.Name + text["speech.fieldSeparator"] + directions.Target(player, t.Position, range);
    }
}
