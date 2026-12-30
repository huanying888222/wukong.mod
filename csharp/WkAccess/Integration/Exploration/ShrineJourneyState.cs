using System;
using System.Collections.Generic;
using System.Globalization;
using WkAccess.Core.Navigation;

namespace WkAccess.Core.Exploration;

/// <summary>Correlates one player's choice with the game's unnumbered teleport callbacks.</summary>
public sealed class ShrineJourneyState
{
    private readonly ShrineTransit _trip;
    private bool _atSource, _requested, _triggered, _finished;
    private (int map, int id) _source;
    private int _landingMap, _landingPoint;
    private TravelPoint? _planned;
    private bool _opening, _submitted;
    public int TargetMapId { get; private set; }
    public long Attempt => _trip.Attempt;
    public ShrinePhase Phase => _trip.Phase;
    public TravelGoal? Goal => _trip.Goal;
    public bool Confirmed => _landingPoint > 0;
    public bool Finished => _finished;
    public bool CanRetryFrom(TravelPoint point) => _trip.CanRetryFrom(point);
    // Previewing another station must neither inherit nor clear this goal's failed departures.
    public bool CanRetryFrom(TravelPoint point, string targetId) =>
        Goal?.Id != targetId || CanRetryFrom(point);

    public ShrineJourneyState(IReadOnlyDictionary<string, string> text, Action retireGuidance)
        => _trip = new ShrineTransit(text, retireGuidance);

    // A recycled slot number must not identify an old save. Do not log or persist this value.
    public static string? SaveKey(int slot, string? uid) =>
        slot > 0 && Guid.TryParse(uid, out var guid) && guid != Guid.Empty
            ? slot.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/" + guid.ToString("N") : null;

    public bool Begin(TravelGoal goal, int sourceMap, int targetMap, ShrineRoute route)
    {
        if (targetMap <= 0 || sourceMap <= 0 || route.Start is not { } first || first.Point.MapId != sourceMap ||
            !_trip.Start(goal, route)) return false;
        TargetMapId = targetMap;
        ResetSignals();
        _source = (first.Point.MapId, first.Point.Id);
        _planned = route.End?.Point;
        return true;
    }

    public bool MatchesSave(string? save, int? cycle)
    {
        if (Goal is not { } goal || save == null || cycle == null) return false;
        if (goal.Save == save && goal.Cycle == cycle) return true;
        Cancel();
        return false;
    }

    // Build 21393610, FUStInteractionMappingDesc rows for the five RebirthPoint units.
    public static bool ImmediateAction(int unit, int action, int origin, int group, int kind, float hold) =>
        unit is 1001 or 1008 or 1009 or 1014 or 1023 && unit==origin && action==unit*100+1 &&
        action==group && kind==2 && hold==0;

    public bool MatchesSource(int map, int point) => _source == (map, point);

    // The route authorizes just this pair. Claim each native action before calling into
    // the game because an input handler may synchronously replace or cancel the journey.
    public TravelPoint? Planned(long attempt, TravelPoint origin, IReadOnlyList<TravelPoint>? allowed)
    {
        if (attempt != Attempt || _submitted || Confirmed || !_atSource ||
            Phase is not (ShrinePhase.Manual or ShrinePhase.CheckList) ||
            !MatchesSource(origin.MapId,origin.Id) || _planned is not { } end ||
            end.Id <= 0 || end.Id == origin.Id || TargetMapId != end.MapId || allowed == null) return null;
        TravelPoint? match = null;
        foreach (var p in allowed)
        {
            if (p.Id != end.Id) continue;
            if (match != null || p.MapId != end.MapId || p.GroupMapId != end.GroupMapId ||
                p.GroupMapId <= 0 || p.Name != end.Name || p.Name.Length == 0) return null;
            match = p;
        }
        return match;
    }

    public bool ClaimOpening(long attempt, TravelPoint origin, IReadOnlyList<TravelPoint>? allowed)
    {
        if (_opening || Planned(attempt,origin,allowed) == null) return false;
        return _opening = true;
    }

    public int? ClaimTransfer(long attempt, TravelPoint origin, IReadOnlyList<TravelPoint>? allowed)
    {
        if (!_opening || Phase != ShrinePhase.Manual || Planned(attempt,origin,allowed) is not { } dest ||
            !Confirm(dest.Id,allowed)) return null;
        _submitted = true;
        return dest.Id;
    }

    public string? AtShrine(TravelPoint current, IReadOnlyList<TravelPoint>? available)
    {
        if (!MatchesSource(current.MapId, current.Id)) return null;
        _atSource = true;
        return _trip.AtShrine(Attempt, current, available);
    }

    // The player may choose another destination. Accept only an actual shrine selection
    // present in a newly verified native list. Focusing an item does not call this method.
    public bool Confirm(int pointId, IReadOnlyList<TravelPoint>? available)
    {
        if (Phase is not (ShrinePhase.CheckList or ShrinePhase.Manual)) return false;
        if (_atSource && !Confirmed && pointId > 0 && available != null)
            foreach (var point in available)
                if (point.Id == pointId && point.MapId > 0 && !MatchesSource(point.MapId, pointId))
                {
                    _landingPoint = point.Id;
                    _landingMap = point.MapId;
                    return true;
                }
        Pause();
        return false;
    }

    // BIS_PlayerTeleportMgr can emit the inner graph event before our request delegate runs.
    // A duplicate graph or overlapping request makes the later, unnumbered finish ambiguous.
    public void Requested(long attempt, int actualPointId)
    {
        if (attempt != Attempt) return;
        if (!Confirmed || _requested || _landingPoint != actualPointId) { Pause(); return; }
        _requested = true;
        if (_triggered && !_trip.NativeTravelStarted(attempt)) Pause();
    }

    public void Triggered(long attempt, bool shrineTravel)
    {
        if (attempt != Attempt) return;
        if (!Confirmed || _triggered || !shrineTravel) { Pause(); return; }
        _triggered = true;
        if (_requested && !_trip.NativeTravelStarted(attempt)) Pause();
    }

    public void Finish(long attempt)
    {
        if (attempt != Attempt) return;
        if (Phase != ShrinePhase.Loading || !_triggered || !_requested || _finished) { Pause(); return; }
        _finished = true;
    }

    public ShrineReplan? Recheck(string? save, int? cycle, bool canControl, int map, int? point,
        WorldPoint? ground, string? targetId)
    {
        if (!MatchesSave(save, cycle) || !_finished || !canControl || map <= 0 ||
            point == null || ground is not { Valid: true }) return null;
        if (map != _landingMap || point != _landingPoint || map != TargetMapId)
        {
            Pause();
            return null;
        }
        var resume = _trip.Recheck(Attempt, save, cycle, true, map, ground, targetId);
        if (resume != null) { ResetSignals(); TargetMapId = 0; }
        return resume;
    }

    public void Pause()
    {
        _trip.Failed(Attempt);
        ResetSignals();
    }

    public void Cancel()
    {
        _trip.Cancel();
        TargetMapId = 0;
        ResetSignals();
    }

    private void ResetSignals()
    {
        _landingMap = _landingPoint = 0;
        _planned = null;
        _opening = _submitted = false;
        _source = default;
        _atSource = _requested = _triggered = _finished = false;
    }
}
