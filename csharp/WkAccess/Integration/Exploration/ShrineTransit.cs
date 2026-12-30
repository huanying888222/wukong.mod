using System;
using System.Collections.Generic;
using WkAccess.Core.Interface;
using WkAccess.Core.Navigation;

namespace WkAccess.Core.Exploration;

public enum ShrinePhase { Idle, Approach, CheckList, Manual, Loading, CheckTarget, Paused }

// Stable identifiers only. No save contents, actor handles, old waypoints or predicted positions.
public readonly struct TravelGoal
{
    public string Save { get; }
    public int Cycle { get; }
    public string Id { get; }
    public TravelGoal(string save, int cycle, string id) => (Save, Cycle, Id) = (save, cycle, id);
    internal bool Valid => !string.IsNullOrWhiteSpace(Save) && Cycle >= 0 && !string.IsNullOrWhiteSpace(Id);
}

public readonly struct ShrineReplan
{
    public TravelGoal Goal { get; }
    public int MapId { get; }
    public WorldPoint From { get; }
    internal ShrineReplan(TravelGoal goal, int mapId, WorldPoint from) => (Goal, MapId, From) = (goal, mapId, from);
}

/// <summary>Owns route state only. The game adapter authorizes each native transfer separately.</summary>
public sealed class ShrineTransit
{
    private readonly Action _retireGuidance;
    private readonly IReadOnlyDictionary<string, string> _text;
    private (int map, int id) _start, _end;
    private bool _askedForList;
    private readonly HashSet<(int map, int id)> _failed = new();
    public TravelGoal? Goal { get; private set; }
    public ShrinePhase Phase { get; private set; }
    public long Attempt { get; private set; }

    public ShrineTransit(IReadOnlyDictionary<string, string> text, Action retireGuidance)
        => (_text, _retireGuidance) = (text, retireGuidance);

    public bool CanRetryFrom(TravelPoint point) => !_failed.Contains((point.MapId, point.Id));

    public bool Start(TravelGoal goal, ShrineRoute route)
    {
        if (!goal.Valid || route.Start is not { } first || Phase is not (ShrinePhase.Idle or ShrinePhase.Paused))
            return false;
        if (Goal is { } retained && (retained.Save != goal.Save || retained.Cycle != goal.Cycle || retained.Id != goal.Id))
            Cancel();
        var key = (first.Point.MapId, first.Point.Id);
        if (_failed.Contains(key)) return false;
        _retireGuidance();
        Attempt++;
        Goal = goal;
        _start = key;
        _askedForList = false;
        _end = route.End is { } last ? (last.Point.MapId, last.Point.Id) : default;
        Phase = first.Walk.WalkingMetres == 0 ? ShrinePhase.CheckList : ShrinePhase.Approach;
        return true;
    }

    // Call only after verifying the interaction stand. Repeat with a fresh list at the shrine.
    public string? AtShrine(long attempt, TravelPoint actual, IReadOnlyList<TravelPoint>? available)
    {
        if (Attempt != attempt || Phase is not (ShrinePhase.Approach or ShrinePhase.CheckList or ShrinePhase.Manual) ||
            _start != (actual.MapId, actual.Id)) return null;
        if (Phase == ShrinePhase.Approach) _retireGuidance();
        if (available == null || (_end == default && available.Count != 0))
        {
            Phase = ShrinePhase.CheckList;
            if (_askedForList) return null;
            _askedForList = true;
            return _text["shrine.choose"];
        }
        foreach (var point in available)
        {
            if (_end != (point.MapId, point.Id) || point.Name.Length == 0) continue;
            bool alreadyPrompted = Phase == ShrinePhase.Manual;
            Phase = ShrinePhase.Manual;
            _askedForList = false;
            return alreadyPrompted ? null : string.Format(_text["shrine.manual"],
                FocusReader.Join(point.AreaName, point.Name));
        }
        Failed(attempt);
        return _text["shrine.restricted"];
    }

    // Called on observed native travel, even when the player has picked a different destination.
    public bool NativeTravelStarted(long attempt)
    {
        if (Attempt != attempt || Phase is not (ShrinePhase.Manual or ShrinePhase.CheckList)) return false;
        Phase = ShrinePhase.Loading;
        _end = default;
        return true;
    }

    public ShrineReplan? Recheck(long attempt, string? save, int? cycle, bool controlRestored, int mapId,
        WorldPoint? actual, string? confirmedTargetId, bool invalid = false)
    {
        if (Attempt != attempt || Goal is not { } goal) return null;
        if (invalid || (save != null && save != goal.Save) || (cycle != null && cycle != goal.Cycle))
        {
            Cancel();
            return null;
        }
        if (Phase is not (ShrinePhase.Loading or ShrinePhase.CheckTarget) || !controlRestored) return null;
        Phase = ShrinePhase.CheckTarget;
        if (save == null || cycle == null || confirmedTargetId != goal.Id || mapId <= 0 ||
            actual is not { Valid: true } position) return null;
        var request = new ShrineReplan(goal, mapId, position);
        Reset();
        return request;
    }

    // Cancelled native selection, newly blocked destination or failed loading. Keep the final goal.
    public void Failed(long attempt)
    {
        if (Attempt != attempt || Goal == null || Phase == ShrinePhase.Paused) return;
        _failed.Add(_start);
        if (Phase == ShrinePhase.Approach) _retireGuidance();
        Phase = ShrinePhase.Paused;
    }

    public void Cancel()
    {
        if (Phase == ShrinePhase.Approach) _retireGuidance();
        Reset();
    }

    private void Reset()
    {
        Attempt++;
        Goal = null;
        _start = _end = default;
        _failed.Clear();
        Phase = ShrinePhase.Idle;
    }
}
