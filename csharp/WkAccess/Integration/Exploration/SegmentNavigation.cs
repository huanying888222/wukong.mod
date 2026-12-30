using System;
using b1;
using B1UI;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;

namespace WkAccess.Exploration;

internal sealed partial class ExplorationSession
{
    private MapJourney? _segments;
    private BGW_EventCollection? _segmentEvents;
    private MapObjective? _waitingFor;
    private int _legMap, _tries;
    private long _legScene, _nextLeg, _nextMapCheck;
    private bool _wasFighting, _restoreControl;
    private const int RetryDelay = 1000;
    private string? _journeyWait;

    private static void JourneyLog(string message) =>
        global::WkAccess.A11y.A11yLog.Info("[分段导航] " + message);

    private void JourneyWait(string reason)
    {
        if (_journeyWait == reason) return;
        _journeyWait = reason;
        JourneyLog($"站点={_segments?.Station.Id}，地图={_legMap}，{reason}");
    }

    private string LegName(MapObjective goal) =>
        goal.Kind == ObjectiveKind.Passage ? _reader.Labels![goal.Name] : goal.Name;

    private void WatchJourney()
    {
        var events = BGW_EventCollection.Get(GSG.Context);
        if (ReferenceEquals(events, _segmentEvents)) return;
        UnwatchJourney();
        if (events == null || events.IsDestroyed) return;
        _segmentEvents = events;
        events.Evt_BGW_BeKilled += JourneyKilled;
        events.Evt_MarkMoviePlayed += JourneySequence;
        events.Evt_BGW_PlayerTeleportToFinished += JourneyWake;
        events.Evt_OnTeleportFinished += JourneyWake;
        events.Evt_ResetGameInstanceData += JourneyReset;
        _interactions.Recheck += JourneyInteraction;
    }

    private void UnwatchJourney()
    {
        _interactions.Recheck -= JourneyInteraction;
        var events = _segmentEvents;
        _segmentEvents = null;
        if (events == null || events.IsDestroyed) return;
        events.Evt_BGW_BeKilled -= JourneyKilled;
        events.Evt_MarkMoviePlayed -= JourneySequence;
        events.Evt_BGW_PlayerTeleportToFinished -= JourneyWake;
        events.Evt_OnTeleportFinished -= JourneyWake;
        events.Evt_ResetGameInstanceData -= JourneyReset;
    }

    private void JourneyReset(EGameInstanceResetType reason)
    {
        if (FThreading.IsInGameThread() && _segments != null) CancelDirections();
    }

    private void JourneyWake()
    {
        if (_segments == null || !FThreading.IsInGameThread()) return;
        _tries = 4;
        _nextLeg = 0;
    }

    private void JourneyInteraction(AActor actor)
    {
        // Finishing an input only requests a recheck. It proves neither an opened gate nor a reward.
        if (!CanReadWorld || _segments == null || actor == null || actor.IsDestroyed ||
            !ReferenceEquals(actor.World, _world.Pawn?.World)) return;
        int map = StationSearch.Map;
        var active = _waitingFor ?? _objective;
        if (active == null) _segments.Next(map, false, true, out active);
        if (active is { Kind: ObjectiveKind.Passage or ObjectiveKind.Chest or ObjectiveKind.Harvest or ObjectiveKind.Bell })
        {
            string guid = BGU_DataUtil.GetActorGuid(actor);
            if (active.Accepts(map, guid) || _segments.Passage?.Entrance.Accepts(map, guid) == true) JourneyWake();
        }
    }

    private void JourneySequence(int id)
    {
        if (!CanReadWorld || !FThreading.IsInGameThread() || _segments?.Passage is not { } p ||
            id != p.OpeningSequence && id != p.VictorySequence) return;
        try
        {
            _segments.Observe(StationSearch.Map, B1Global.GIsBossRushMode, sequence: id);
            JourneyWake();
        }
        catch (Exception error) { _errors.Fault("journey.sequence", error); }
    }

    private void JourneyKilled(AActor victim, AActor attacker)
    {
        if (!CanReadWorld || !FThreading.IsInGameThread() || _segments is not { Dragon:true } trip ||
            victim is not BGUCharacterCS unit || unit.IsDestroyed) return;
        try
        {
            if (_world.Pawn is not { IsDestroyed:false } player || !ReferenceEquals(unit.World,player.World) ||
                !BGUFunctionLibraryCS.BGUIsEnemyTeam(player, unit)) return;
            trip.Observe(StationSearch.Map, B1Global.GIsBossRushMode, killed: BGU_DataUtil.GetFinalBattleInfoExtendID(unit));
            if (trip.Victory) JourneyWake();
        }
        catch (Exception error) { _errors.Fault("journey.kill", error); }
    }

    private void EndJourney()
    {
        UnwatchJourney();
        _journeyWait = null;
        _segments = null;
        _autoJourney = _comparedLocal = false;
        _anchorComparison = null;
        _autoLeg = null;
        _waitingFor = null;
        _legMap = _tries = 0;
        _legScene = _nextLeg = _nextMapCheck = 0;
        _wasFighting = _restoreControl = false;
    }

    private void RetryJourney()
    {
        if (_segments == null) return;
        _journeyWait = null;
        _waitingFor = null;
        _restoreControl = true;
        JourneyWake();
    }

    // A manual refresh invalidates pending measurements, never an acknowledged
    // shrine transfer or an in-flight interaction.
    private void RefreshJourney()
    {
        JourneyLog($"主动刷新，站点={_segments?.Station.Id}，地图={_legMap}，阶段={_journey.Phase}");
        if (_journey.Phase == ShrinePhase.Paused) _journey.Cancel();
        _direct = null;
        _search = null;
        _anchorComparison = null;
        RetryJourney();
    }

    private void LoseLeg()
    {
        if (_segments == null) { CancelDirections(); Announce("route.lost"); return; }
        if (_journey.Phase == ShrinePhase.Approach) _journey.Cancel();
        Stop();
        RetryJourney();
    }

    private bool ControlRestored()
    {
        if (_world.Controller is not { IsDestroyed:false } controller || _world.Pawn is not { IsDestroyed:false } pawn ||
            !ReferenceEquals(controller.GetControlledPawn(), pawn) || !RegionReader.CanAct(controller, pawn) ||
            _world.ReadSelection()?.IsInInteraction() == true ||
            BGU_DataUtil.GetGameInstanceReadonlyData<IBIC_TeleportData, BIC_TeleportData>(GSG.Context)?.IsTeleporting() != false ||
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_UnitStateData>(pawn) is not { } unit ||
            unit.HasState(EBGUUnitState.Teleporting) || unit.HasState(EBGUUnitState.Dead)) return false;
        return NativeWalkQuery.TryPlayerGround(out _);
    }

    private string? InteractionStateOf(MapObjective item)
    {
        if (item.Level != StationSearch.Map || _world.Pawn is not { IsDestroyed:false } pawn) return null;
        var actor = BGU_DataUtil.GetActorByGuid(pawn, item.Identity);
        if (actor == null || actor.IsDestroyed || actor.IsActorBeingDestroyed() ||
            !ReferenceEquals(pawn.World, actor.World) || !item.Accepts(item.Level, BGU_DataUtil.GetActorGuid(actor))) return null;
        var data = BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(actor);
        if (data == null || data.InteractiveUnitID <= 0 || data.bIsInteracting ||
            item.Kind == ObjectiveKind.Passage && data.InteractiveUnitID != item.InteractionId) return null;
        return WorldTargetReaderData.Value(data, "InteractUnitState")?.ToString();
    }

    private static bool? HasScales()
    {
        var bag = GSG.GamePlayer?.RoleData?.RoleCs?.Bag;
        if (bag?.ItemList == null) return null;
        foreach (var item in bag.ItemList)
            if (item.ItemId == 4011 && item.Num > 0) return true;
        return false;
    }

    private void ReadPassage(MapJourney trip, int map)
    {
        if (trip.Passage is not { } p || map != p.Outside && map != p.Inside) return;
        var played = BGU_DataUtil.GetGameInstanceReadonlyData<IBIC_MovieData, BIC_MovieData>(GSG.Context);
        if (map == p.Outside && !trip.Open)
        {
            bool opened = InteractionStateOf(p.Barrier) == "AfterInactive" ||
                played?.IsSequencePlayed(p.OpeningSequence) == true;
            trip.Observe(map, false, barrierUsed: opened);
        }
        if (map == p.Inside && trip.Dragon && !trip.Victory && played?.IsSequencePlayed(p.VictorySequence) == true &&
            p.Chest is { } box && InteractionStateOf(box) is "BeforeActive" or "AfterInactive")
            trip.Observe(map, false, sequence: p.VictorySequence);
    }

    private void ChestOpened(MapJourney trip)
    {
        var next = trip.NextCollection();
        CancelDirections();
        if (next == null) { Say("journey.opened"); return; }
        // Only continue the selected full collection track. A crafting step has no physical objective.
        _segments = new MapJourney(next, trip.Goal.Save, trip.Goal.Cycle);
        WatchJourney();
        RetryJourney();
        Say("journey.next", next.Name, next.Details);
    }

    // Game-thread only. A bounded set of retries covers streamed actors after a transition.
    // While waiting on a gate we read only its exact identity, never enumerate the world.
    private void UpdateJourney(long now, ShrinePreference preference, bool combat)
    {
        if (_segments is not { } trip) return;
        if (B1Global.GIsBossRushMode) { CancelDirections(); Say("route.cancel"); return; }
        // Scene invalidation and the native teleport events wake this immediately. Only an idle
        // pending route needs a slow fallback for in-place level switches without a loader callback.
        int map = _legMap;
        if (_route != null || _legScene != Targets.Scene || _nextLeg == 0 || now >= _nextMapCheck)
        {
            map = StationSearch.Map;
            _nextMapCheck = now + RetryDelay;
        }
        if (map != _legMap || _legScene != Targets.Scene)
        {
            JourneyLog($"站点={trip.Station.Id}，地图={_legMap}→{map}，目标地图={trip.FinalMap}，自动行走={_autoJourney}");
            if (map > 0 && _legMap > 0 && map != _legMap &&
                _journey.Phase is ShrinePhase.Approach or ShrinePhase.CheckList or ShrinePhase.Manual)
                _journey.Cancel();
            if (_route != null) Stop();
            _direct = null;
            _search = null;
            _legMap = map;
            _comparedLocal = false;
            _anchorComparison = null;
            _legScene = Targets.Scene;
            RetryJourney();
        }
        if (combat)
        {
            _wasFighting = true;
            _anchorComparison = null;
            _autoJourney = false;
            _autoLeg = null;
            _direct = null;
            _search = null;
            return;
        }
        if (_wasFighting)
        {
            _wasFighting = false;
            if (_journey.Phase == ShrinePhase.Idle) RetryJourney();
        }
        if (map <= 0 || now < _nextLeg || _direct != null || _search != null ||
            _journey.Phase is not (ShrinePhase.Idle or ShrinePhase.Paused)) return;
        _nextLeg = now + RetryDelay;
        if (_tries == 0) return;
        if (!ShrineJourney.Identity(out string save, out int cycle)) { JourneyWait("等待存档身份"); return; }
        if (!trip.Matches(save, cycle)) { JourneyLog("存档或周目变化，撤销路线"); CancelDirections(); Say("route.cancel"); return; }
        if (!ControlRestored()) { JourneyWait("等待角色可操作、交互结束或站稳"); return; }
        _journeyWait = null;
        _restoreControl = false;
        WatchJourney();
        ReadPassage(trip, map);
        if (trip.VerifyChest && trip.Passage?.Chest is { } chest && map == chest.Level &&
            trip.ConfirmChest(map, chest.Identity, InteractionStateOf(chest) == "AfterInactive" ||
                CollectionReader.Opened(chest), B1Global.GIsBossRushMode))
        {
            ChestOpened(trip);
            return;
        }
        var leg = trip.Next(map, false, true, out var step);
        System.Collections.Generic.IReadOnlyList<TravelPoint>? available = null;
        TravelPoint? landing = null;
        if (leg==JourneyLeg.Transfer)
        {
            if (preference!=ShrinePreference.WalkOnly) available=_regions.ReadDestinations();
            if (trip.Crossing(map,available,preference,out landing) is { } entry)
            {
                step = entry;
                leg = JourneyLeg.Passage;
            }
        }
        if (_waitingFor != null && ReferenceEquals(step, _waitingFor)) { --_tries; return; }
        if (_route != null && (ReferenceEquals(step, _objective) || _stationAnchor &&
            (leg == JourneyLeg.Anchor || trip.UsedGuide && leg == JourneyLeg.Objective)))
        {
            _tries = 0;
            return;
        }
        if (_route != null) Stop();
        _waitingFor = null;
        if (_tries > 0) --_tries;
        if (_journey.Phase == ShrinePhase.Paused)
        {
            if (leg == JourneyLeg.Transfer) { _tries = 0; return; }
            _journey.Cancel();
        }
        var station = trip.Station;
        JourneyLog($"站点={station.Id}，地图={map}，本段={leg}，目标={step?.Name ?? station.Name}，剩余复核={_tries}");
        if (leg == JourneyLeg.Transfer)
        {
            if (landing == null)
            {
                if (_tries == 3) Say(preference == ShrinePreference.WalkOnly ? "journey.walkOnly" : "journey.unavailable", station.Name);
                if (available != null || preference == ShrinePreference.WalkOnly) _tries = 0;
                return;
            }
            _search = new StationSearch(_world, _errors, _map, trip.TransferRequest(),
                landing, ++_searchRevision, preference, available);
            Say("journey.transfer", station.Name, landing.MapName, landing.Name);
            return;
        }
        if (leg == JourneyLeg.Anchor)
        {
            if (ResolveStation(map, station.ShrineId) is { } target &&
                StationSearch.Registered(_world, station.ShrineId) is { } temple)
            {
                if (!_comparedLocal && preference != ShrinePreference.WalkOnly &&
                    CompareLocal(ref _anchorComparison, temple, trip, target, preference))
                {
                    if (!_comparedLocal) { _nextLeg = 0; ++_tries; }
                    else _anchorComparison = null;
                    return;
                }
                _anchorComparison = null;
                if (StartWalking(target, true))
                {
                    _tries = 0;
                    Say("route.start", target.Name);
                }
                else if (_tries == 0) Say("journey.pending", station.Name);
            }
            else if (_tries == 0) Say("journey.pending", station.Name);
            return;
        }
        if (step == null) { if (_tries == 0) Say("journey.pending", station.Name); return; }
        _direct = new DirectRequest(step, true, Targets.Scene);
    }

    private void ArriveLeg(MapObjective? goal, NearbyTarget target, bool anchor, bool enemy)
    {
        if (anchor && goal == null && _segments is { UsedGuide:true } guide && guide.Station.Objective != null)
        {
            JourneyLog($"已到引导起点={target.Name}，重新核实原站点={guide.Station.Id}");
            RetryJourney();
            Say("journey.retry", guide.Station.Name);
            return;
        }
        if (_segments is { } trip && goal != null && (goal.Kind == ObjectiveKind.Passage ||
            trip.Dragon && goal.Kind == ObjectiveKind.Unit || trip.VerifyChest && goal.Kind == ObjectiveKind.Chest))
        {
            _waitingFor = goal;
            JourneyWake();
            if (goal.Kind == ObjectiveKind.Passage)
            {
                Say(ReferenceEquals(goal, trip.Passage?.Barrier) && HasScales() == false
                    ? "journey.scales" : "journey.interact", LegName(goal));
                return;
            }
            if (goal.Kind == ObjectiveKind.Chest) { Say("journey.chest"); return; }
        }
        else EndJourney();
        Announce(enemy ? "route.enemyRange" : anchor ? "story.reached" : "route.arrived", target.Name);
    }
}
