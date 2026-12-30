using System;
using System.Collections.Generic;
using System.Reflection;
using b1;
using B1UI;
using B1UI.GSSvc;
using B1UI.GSUI;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;
using WkAccess.Core.Runtime;
using WkAccess.Core.Speech;
using WkAccess.Speech;

namespace WkAccess.Exploration;

/// <summary>Game-thread owner of one planned shrine leg. Browsing never creates a journey.</summary>
internal sealed partial class ShrineJourney : IDisposable
{
    private const string Source = "shrine.journey";
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly FieldInfo? Transfer = typeof(B1BattleLogicSvc).GetField("TransferParam", Private);
    private static readonly FieldInfo? Effect = typeof(B1BattleLogicSvc).GetField("bEnableRebirthPointPP", Private);
    private static readonly FieldInfo? Data = typeof(UIShrineMain).GetField("DataStore", Private);
    private readonly RegionReader _regions;
    private readonly RouteContext _reader;
    private readonly RuntimeDiagnostics _errors;
    private readonly Action _retireGuidance;
    private readonly Func<bool> _allowsPresentation;
    private ShrineJourneyState? _state;
    private Hooks? _hooks;
    private bool _loading, _disposed, _canControl, _opened, _inList, _stood;
    // Process-local, successful automated trips only. No actor, position or archive data retained.
    private readonly Dictionary<(int,int,int,int),double> _durations=new();
    private TravelPoint? _timedStart, _timedEnd;
    private long _timedAt;
    internal double? MeasuredSeconds(TravelPoint from, TravelPoint to) =>
        _durations.TryGetValue((from.MapId,from.Id,to.MapId,to.Id),out var value) ? value : null;
    private long _next;
    private readonly HashSet<(int map, int id)> _shown = new();
    internal ShrinePhase Phase => _state?.Phase ?? ShrinePhase.Idle;
    internal string? PendingTargetId => _state?.Goal?.Id;
    internal int TargetMapId => _state?.TargetMapId ?? 0;
    internal bool CanRetryFrom(TravelPoint point, string targetId) =>
        _state?.CanRetryFrom(point, targetId) != false;

    public ShrineJourney(RegionReader regions, RouteContext reader, RuntimeDiagnostics errors,
        Action retireGuidance, Func<bool> allowsPresentation)
        => (_regions, _reader, _errors, _retireGuidance, _allowsPresentation) =
            (regions, reader, errors, retireGuidance, allowsPresentation);

    private static bool Ready()
    {
        var game = BGWGameInstanceCS.Get(null);
        return game != null && !game.IsDestroyed && game.InitGameInstObjDone && !game.IsInLoading() &&
            GSG.Context != null && !GSG.Context.IsDestroyed && GSG.UIMgr != null && GSG.IsPlayerReady();
    }

    private static bool? Teleporting() =>
        BGU_DataUtil.GetGameInstanceReadonlyData<IBIC_TeleportData, BIC_TeleportData>(GSG.Context)?.IsTeleporting();

    // These are in-memory getters. SharedArchiveUid can read a file and is deliberately not used.
    internal static bool Identity(out string save, out int cycle)
    {
        save = "";
        cycle = -1;
        var archive = BGW_GameArchiveMgr.Get(GSG.Context);
        var actor = GSG.GamePlayer?.RoleData?.RoleCs?.Actor;
        if (archive == null || archive.IsDestroyed || actor == null ||
            ShrineJourneyState.SaveKey(archive.CurrentArchiveId, archive.CurrentArchiveUid) is not { } key)
            return false;
        save = key;
        cycle = actor.NewGamePlusCount;
        return cycle >= 0;
    }

    public bool Begin(string stableTargetId, int targetMapId, ShrineRoute route)
    {
        if (_disposed || _loading || !FThreading.IsInGameThread() || !_reader.Ready || _reader.Labels is not { } labels ||
            Phase is not (ShrinePhase.Idle or ShrinePhase.Paused)) return false;
        try
        {
            if (!Ready() || !Identity(out var save, out var cycle) || Teleporting() != false ||
                Effect?.GetValue(GSG.BattleLogicSvc) is not false)
                return false;
            var events = BGW_EventCollection.Get(GSG.Context);
            if (events == null || events.IsDestroyed) return false;
            var state = _state ??= new ShrineJourneyState(labels, _retireGuidance);
            if (!state.Begin(new TravelGoal(save, cycle, stableTargetId), BGUFuncLibMap.GetCurLevelId(GSG.Context),
                targetMapId, route)) return false;
            Detach();
            _hooks = new Hooks(this, events, state.Attempt);
            _next = 0;
            return true;
        }
        catch (Exception error) { _errors.Fault("shrine.begin", error); Cancel(); return false; }
    }

    // Resolve only the actor that actually owns the interaction, without relying on its name or position.
    internal static TravelPoint? Station(AActor actor)
    {
        if (!FThreading.IsInGameThread() || actor == null || actor.IsDestroyed || !Ready()) return null;
        int id = BGU_DataUtil.GetReadOnlyData<BUC_RebirthPointData>(actor)?.RebirthPointConfigID ?? 0;
        var point = RegionReader.Point(id);
        return point?.MapId == BGUFuncLibMap.GetCurLevelId(GSG.Context) ? point : null;
    }

    internal static TravelPoint? Stand()
    {
        var controller = UGSE_EngineFuncLib.GetFirstLocalPlayerController(GSG.Context);
        if (controller == null || controller.IsDestroyed || controller.PlayerState == null ||
            controller.PlayerState.IsDestroyed) return null;
        var selection = BGU_DataUtil.GetUnPersistentReadOnlyData<BPC_PlayerInteractData>(controller.PlayerState);
        if (selection == null || selection.IsInInteraction() || selection.BestInteractEntityRef?.Actor() is not { } actor ||
            actor.IsDestroyed) return null;
        var interaction = BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(actor);
        if (interaction == null || !interaction.bIsInteractTarget || interaction.bIsInteracting ||
            interaction.InteractUIState != EInteractUIState.Interactable || interaction.InteractConstraint != EInteractConstraint.None)
            return null;
        return Station(actor);
    }

    internal void InterruptOpening()
    {
        if (_autoOpening) Pause();
    }

    public void Tick(long now, bool canControl)
    {
        if (_disposed || !FThreading.IsInGameThread() || _state is not { } state || Phase == ShrinePhase.Idle) return;
        _canControl = canControl && !_loading;
        if (_loading) return;
        try
        {
            if (_autoOpening && (!CanContinueTransfer() || now > _openDeadline))
            { Pause(); return; }
            if (now < _next) return;
            _next = now + global::WkAccess.Core.Runtime.ReadRequests.BackgroundInterval;
            if (!Ready() || !Identity(out var save, out var cycle)) return;
            if (!state.MatchesSave(save, cycle)) { StopPrompt(); Detach(); return; }
            if (Phase == ShrinePhase.Paused) { if (_hooks != null) Detach(); return; }
            if (_hooks == null || !_hooks.Matches(BGW_EventCollection.Get(GSG.Context))) { Pause(); return; }
            if (state.Finished) { Recheck(null); return; }
            if (Phase == ShrinePhase.Loading)
            {
                // A reset may have cleared the native graph without sending a completion callback.
                if (_canControl && Teleporting() == false) Pause();
                return;
            }
            if (Effect?.GetValue(GSG.BattleLogicSvc) is true)
            {
                if (!state.Confirmed) ObserveChoice(state);
                return;
            }
            if (state.Confirmed) { Pause(); return; } // The effect was cancelled without a matching request.
            var page = GSG.UIMgr.FindUIPage(GSG.Context, (int)EnPageID.ShrineMain) as UIShrineMain;
            if (page != null && page.IsShowing.Value && page.IsActiveShowing() &&
                page.GetRootBUIWidget() is { IsDestroyed: false } root && root.IsVisible())
            {
                if (_autoOpening) TransferAtShrine(state, page);
                else ObserveMenu(state, page);
                return;
            }
            if (!_canControl || _reader.Stations?.ReplacingRoute==true) return;
            if (_opened) { Pause(); return; }
            if (!_stood && Stand() is { } point && state.MatchesSource(point.MapId, point.Id))
            {
                _stood = true;
                var manual = state.AtShrine(point, null);
                if (!OpenForRoute(state, point, now)) Speak(manual);
            }
        }
        catch (Exception error) { _errors.Fault("shrine.tick", error); Pause(); }
    }

    private void ObserveMenu(ShrineJourneyState state, UIShrineMain page)
    {
        if (Data?.GetValue(page) is not DSShrineMain data) return;
        int here = RegionReader.CurrentShrine(page) ?? 0;
        if (here <= 0) return;
        if (!state.MatchesSource(BGUFuncLibMap.GetCurLevelId(GSG.Context), here)) { Pause(); return; }
        bool list = data.ShrineType.Value == EShrineType.Teleport;
        if (_inList && !list) { Pause(); return; }
        if (_opened && _inList == list && _shown.Count != 0) return;
        if (RegionReader.Point(here) is not { } point) return;
        _opened = true;
        _inList = list;
        var available = _regions.ReadDestinations();
        _shown.Clear();
        if (available != null)
            foreach (var p in available) _shown.Add((p.MapId, p.Id));
        Speak(state.AtShrine(point, available));
    }

    private void ObserveChoice(ShrineJourneyState state)
    {
        if (!_opened || !_inList || Transfer?.GetValue(GSG.BattleLogicSvc) is not B1BattleLogicSvc.FTransferParam choice ||
            choice.UseMap || choice.TeleportReason != ETeleportReason.RebirthPointManual ||
            RegionReader.Point(choice.RebirthPointID) is not { } point || !_shown.Contains((point.MapId, point.Id)) ||
            !state.Confirm(point.Id, _regions.ReadDestinations()))
        {
            Pause();
            return;
        }
        _shown.Clear();
        StopPrompt();
    }

    public void Travel(bool loading)
    {
        _loading = loading;
        _canControl = false;
        _next = 0;
        if (!loading || Phase == ShrinePhase.Idle) return;
        if (_state?.Confirmed != true || _state.Finished) Cancel();
        else StopPrompt();
    }

    // A graph finish alone cannot identify a landing. Wait for the native point selection and the
    // registered in-world actor to agree, then take the ground under the current pawn, never a DB coordinate.
    public ShrineReplan? Recheck(string? confirmedTargetId, bool invalid = false)
    {
        if (_disposed || !FThreading.IsInGameThread() || _state is not { } state) return null;
        if (invalid) { Cancel(); return null; }
        if (!state.Finished || !_canControl || _loading) return null;
        try
        {
            if (!Ready() || !Identity(out var save, out var cycle) || Teleporting() != false) return null;
            if (!state.MatchesSave(save, cycle)) { Detach(); return null; }
            var controller = UGSE_EngineFuncLib.GetFirstLocalPlayerController(GSG.Context);
            if (controller == null || controller.IsDestroyed || controller.GetControlledPawn() is not { } pawn ||
                pawn.IsDestroyed || !RegionReader.CanAct(controller, pawn)) return null;
            var unit = BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_UnitStateData>(pawn);
            if (unit == null || unit.HasState(EBGUUnitState.Teleporting) || unit.HasState(EBGUUnitState.Dead)) return null;
            int map = BGUFuncLibMap.GetCurLevelId(GSG.Context);
            var data = BGU_DataUtil.GetUnPersistentReadOnlyData<BPC_RebirthPointData>(controller);
            var byMap = data?.CurrentRebirthPointIDMap;
            if (map <= 0 || data == null || byMap == null || !byMap.ContainsKey(map)) return null;
            int point = byMap[map];
            if (!data.RegisteredRebirthPointIDActorMap.TryGetValue(point, out var shrine) ||
                Station(shrine)?.Id != point || !NativeWalkQuery.TryPlayerGround(out var floor)) return null;
            var request = state.Recheck(save, cycle, true, map, point, floor, confirmedTargetId);
            if (request != null && _timedStart is { } from && _timedEnd is { } to &&
                to.Id == point && to.MapId == map && _timedAt > 0)
            {
                double seconds = (System.Diagnostics.Stopwatch.GetTimestamp()-_timedAt) /
                    (double)System.Diagnostics.Stopwatch.Frequency;
                if (seconds > 0) _durations[(from.MapId,from.Id,map,point)] = seconds;
            }
            if (Phase is ShrinePhase.Idle or ShrinePhase.Paused) Detach();
            return request;
        }
        catch (Exception error) { _errors.Fault("shrine.landing", error); Pause(); return null; }
    }

    private void Speak(string? line)
    {
        if (line == null) return;
        _reader.Post(s =>
        {
            s.Queue.Cancel(Source);
            if (!s.Menu.IsOpen) s.Queue.Enqueue(SpeechPriority.Event, Source, line);
        });
    }

    private void StopPrompt() => _reader.Post(s => s.Queue.Cancel(Source));

    private void Detach()
    {
        _hooks?.Dispose();
        _hooks = null;
        _shown.Clear();
        _autoOpening = false;
        _openDeadline = _timedAt = 0;
        _timedStart = _timedEnd = null;
        _canControl = _opened = _inList = _stood = false;
    }

    private void Pause()
    {
        _state?.Pause();
        StopPrompt();
        Detach();
    }

    public void Cancel()
    {
        if (Phase != ShrinePhase.Idle) StopPrompt();
        _state?.Cancel();
        Detach();
    }

    public void Dispose()
    {
        _disposed = true;
        Cancel();
    }
}
