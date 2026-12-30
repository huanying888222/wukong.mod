using System;
using b1;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;
using WkAccess.Core.Interface;
using WkAccess.Core.Runtime;
using WkAccess.Core.Speech;
using WkAccess.Speech;

namespace WkAccess.Exploration;

internal sealed class InteractionReader : IDisposable
{
    internal event Action<AActor>? Recheck;
    private const string Source = "exploration.interaction";
    private readonly RouteContext _reader;
    private readonly RuntimeDiagnostics _errors;
    private readonly WorldTargetReader _world;
    private BUS_GSEventCollection? _events;
    private BGW_EventCollection? _game;
    private APawn? _pawn;
    private AActor? _target;
    private InteractionState? _state;
    private long _next, _qteVersion;
    private long? _attempt;
    private bool _qte, _disposed;
    private int? _holdSecond;
    private SpeechQuery? _speech;

    public InteractionReader(RouteContext reader, RuntimeDiagnostics errors, WorldTargetReader world) =>
        (_reader, _errors, _world) = (reader, errors, world);

    public void Tick(long now)
    {
        if (_disposed || !FThreading.IsInGameThread()) return;
        try
        {
            var pawn = _world.Pawn;
            if (!ReferenceEquals(pawn, _pawn)) Clear();
            if (pawn == null || pawn.IsDestroyed || _reader.Labels is not { } labels) return;
            if (_events == null)
            {
                _pawn = pawn;
                _state = new InteractionState(labels, Say, Confirmed);
                _events = BUS_EventCollectionCS.Get(pawn);
                if (_events == null) return;
                _events.Evt_EnterInteractiveArea += Entered;
                _events.Evt_PlayerBeInteractInput += Begin;
                _events.Evt_PlayerBreakInteractInput += Break;
                _events.Evt_PlayerFinishInteractInput += End;
                _events.Evt_OnPlayerBreakInteract += Break;
                _events.Evt_PlayerCollectedV2 += Collected;
                _events.Evt_TriggerInteactItemLack += Missing;
                _events.Evt_HoldingQTEInteract += QteHold;
                _events.Evt_OnInteractCricketSuccess += QteSuccess;
                _events.Evt_BreakInteractCricket += QteBreak;
                _game = BGW_EventCollection.Get(pawn);
                if (_game != null) _game.Evt_ActiveQTEInteractUI += Qte;
            }
            if (now < _next || _qte) return;
            _next = now + global::WkAccess.Core.Runtime.ReadRequests.BackgroundInterval;
            var data = _world.ReadSelection();
            var actor = data?.BestInteractEntityRef?.Actor();
            if (data == null || actor == null || actor.IsDestroyed) { Leave(); return; }
            if (!ReferenceEquals(_target, actor)) Leave();
            if (!data.IsInInteraction()) Show(actor);
            else if (_state?.Holding == true && _state.Current is NearbyId id && _attempt is long attempt &&
                data.CurrentStep is InteractStepInput && data.StartInteractTime > 0 &&
                WorldTargetReaderData.Value(WorldTargetReaderData.Value(data, "InteractActionDesc"), "InteractInputTime")
                    is float length && length >= 2)
            {
                double remaining = length - (UGameplayStatics.GetTimeSeconds(pawn) - data.StartInteractTime);
                if (remaining > 0 && remaining < length - .5 && remaining <= 3 && _holdSecond != (int)Math.Ceiling(remaining))
                {
                    _holdSecond = (int)Math.Ceiling(remaining);
                    _state.Remaining(id, attempt, remaining);
                }
            }
        }
        catch (Exception error)
        {
            _errors.Fault("exploration.interact", error);
            Leave();
        }
    }

    private void Show(AActor actor)
    {
        var data = BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(actor);
        if (data == null || !data.bIsInteractTarget ||
            data.InteractUIState is EInteractUIState.Min or EInteractUIState.Invisiable ||
            _world.Observe(actor) is not { } current || _reader.Labels is not { } labels)
        {
            Leave();
            return;
        }
        if (_state?.Current != current.Id) _attempt = null;
        _target = actor;
        string items = WorldTargetReaderData.Requirements(data);
        _state?.Show(current.Id, current.Name, current.Details, current.IsInteractable,
            items.Length == 0 ? "" : string.Format(labels["interaction.needs"], items), data.InteractinputTime, announceSelection: false);
    }

    private void Guard(Action action)
    {
        if (_disposed || !global::WkAccess.Integration.Journey.WorldReady ||
            !FThreading.IsInGameThread() || !ReferenceEquals(_pawn, _world.Pawn)) return;
        try { action(); }
        catch (Exception error) { _errors.Fault("exploration.event", error); }
    }

    private void Begin(AActor actor) => Guard(() =>
    {
        if (_qte || actor == null || actor.IsDestroyed ||
            !ReferenceEquals(_world.ReadSelection()?.BestInteractEntityRef?.Actor(), actor)) return;
        Show(actor);
        if (_state?.Current is not NearbyId id || _state.Holding) return;
        var data = BGU_DataUtil.GetReadOnlyData<BUC_InteractData>(actor);
        _holdSecond = null;
        _attempt = _state.Begin(id, data?.InteractinputTime > 0);
    });

    private void Break(AActor actor) => Finish(actor, true);
    private void Entered(AActor actor) => Guard(() => Recheck?.Invoke(actor));
    private void End(AActor actor) => Finish(actor, false);
    private void Finish(AActor actor, bool interrupted) => Guard(() =>
    {
        if (!_qte && !interrupted) Recheck?.Invoke(actor);
        if (!_qte && ReferenceEquals(_target, actor) && _state?.Current is NearbyId id && _attempt is long token)
            _state.End(id, token, interrupted);
    });

    private void Collected(AActor actor) => Guard(() =>
    {
        if (!_qte && ReferenceEquals(_target, actor) && _state?.Current is NearbyId id && _attempt is long token)
            _state.Result(id, token, true);
    });

    private void Missing(FText missing) => Guard(() =>
    {
        if (_qte || _target == null || _state?.Current is not NearbyId id || _attempt is not long token ||
            !ReferenceEquals(_target, _world.ReadSelection()?.BestInteractEntityRef?.Actor())) return;
        var items = FocusReader.Plain(missing?.ToString());
        if (items.Length > 0 && _reader.Labels is { } labels)
            _state.Result(id, token, false, string.Format(labels["interaction.lack"], items));
    });

    // The second QTE event parameter is a mode. Never speak it as seconds left.
    private void Qte(bool visible, int mode) => Guard(() =>
    {
        if (_state == null || _reader.Labels is not { } labels || visible == _qte) return;
        Leave();
        _qte = visible;
        if (!visible) return;
        var id = new NearbyId(_world.Targets.Scene, "qte", ++_qteVersion);
        _state.Show(id, labels["interaction.qte"], "", true, "", 0, limited: true);
    });

    private void QteHold(bool pressed) => Guard(() =>
    {
        if (!_qte || _state?.Current is not NearbyId id) return;
        if (pressed && !_state.Holding) _attempt = _state.Begin(id, true);
        else if (!pressed && _attempt is long token) _state.End(id, token, false);
    });

    private void QteSuccess() => Guard(() =>
    {
        if (_qte && _state?.Current is NearbyId id && _attempt is long token) _state.Result(id, token, true);
    });

    private void QteBreak() => Guard(() =>
    {
        if (_qte && _state?.Current is NearbyId id && _attempt is long token) _state.End(id, token, true);
    });

    private void Confirmed(string line) =>
        _reader.Post(session => session.Queue.Enqueue(SpeechPriority.Event, "exploration.outcome", line));

    private void Say(string? line)
    {
        _speech?.Cancel();
        if (line == null)
        {
            _speech = null;
            _reader.Post(session => session.Queue.Cancel(Source));
            return;
        }
        var current = _speech = new SpeechQuery();
        _reader.Post(session => current.Deliver(session, Source, line));
    }

    private void Leave()
    {
        _target = null;
        _attempt = null;
        _state?.Clear();
    }

    public void Clear()
    {
        if (_events != null)
        {
            _events.Evt_EnterInteractiveArea -= Entered;
            _events.Evt_PlayerBeInteractInput -= Begin;
            _events.Evt_PlayerBreakInteractInput -= Break;
            _events.Evt_PlayerFinishInteractInput -= End;
            _events.Evt_OnPlayerBreakInteract -= Break;
            _events.Evt_PlayerCollectedV2 -= Collected;
            _events.Evt_TriggerInteactItemLack -= Missing;
            _events.Evt_HoldingQTEInteract -= QteHold;
            _events.Evt_OnInteractCricketSuccess -= QteSuccess;
            _events.Evt_BreakInteractCricket -= QteBreak;
            _events = null;
        }
        if (_game != null && !_game.IsDestroyed) _game.Evt_ActiveQTEInteractUI -= Qte;
        _game = null;
        _pawn = null;
        _qte = false;
        _next = 0;
        Leave();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Clear();
    }
}
