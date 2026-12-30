namespace WkAccess.A11yMod;

internal sealed class WeakPointSession : IDisposable
{
    private readonly IDisposable? _camera;
    private readonly List<WeakPoint> _points = new();
    private readonly List<string> _order = new();
    private APawn? _player;
    private BGUCharacterCS? _enemy;
    private BUC_TargetInfoData? _targets;
    private BUS_GSEventCollection? _events, _attackEvents;
    private int _form, _enemyForm;
    private bool _manual, _changing, _dirty, _auto;
    private string? _anchor;
    private WeakPoint? MarkerPoint { get; set; }

    public WeakPointSession()
    {
        try { _camera = WeakPointAim.Attach(RequestedPlayer, CameraFrame); }
        catch (Exception error) { CombatText.Fault("combat.pointHook", error); }
    }

    private void Changed(UnitLockTargetInfo old, UnitLockTargetInfo current)
    {
        if (_changing || (current?.IsValidManualTargetInfo() == true && old?.IsValidManualTargetInfo() == true &&
            ReferenceEquals(current.LockTargetActor, old.LockTargetActor) && PartAim.Socket(old) == PartAim.Socket(current)))
            return;
        _dirty = true;
        if (current?.IsValidManualTargetInfo() != true || !ReferenceEquals(current.LockTargetActor, _enemy))
        {
            MarkerPoint = null;
            _manual = false;
        }
        else if (_anchor != null && PartAim.Socket(current) != _anchor)
        {
            // A native camera switch may come from the player or a phase transition. Never fight it.
            MarkerPoint = null;
            if (!_phaseChanged) _manual = true;
        }
    }

    private bool _phaseChanged;
    private void Phase() => _dirty = _phaseChanged = true;
    private void Phase(int _, bool __) => Phase();
    private void Point(string _, bool __) => Phase();

    // The callbacks mark the current attack dirty only. Read the final sweep map on the next game tick.
    private void Cast(int _) { if (_auto && !_manual) _dirty = true; }
    private void Sweep(int id, int weapon, List<FUStCheckShape> shape, List<int> effects,
        List<AbnormalStateAccConfig> ailments, List<int> scene, FHitDestructibleActorConfig destructible,
        int sound, int weight, FHitCheckConf hit, bool bullet, float delay, UAnimSequenceBase animation,
        UAnimMontage rebound, UAnimMontage low, int group, int source,
        List<FTriggerEffectWithCondition> before, List<FTriggerEffectWithCondition> after, float begin) => Cast(id);
    private void End(int id, int source, float end) => Cast(id);

    private void Bind(APawn player, BGUCharacterCS enemy)
    {
        int form = BGU_DataUtil.GetActorResID(player), enemyForm = enemy.GetResID();
        var targets = BGU_DataUtil.GetReadOnlyData<BUC_TargetInfoData>(player);
        if (ReferenceEquals(player, _player) && ReferenceEquals(enemy, _enemy) &&
            ReferenceEquals(targets, _targets) && form == _form && enemyForm == _enemyForm) return;
        Unbind();
        (_player, _enemy, _form, _enemyForm, _targets) = (player, enemy, form, enemyForm, targets);
        if (_targets != null) _targets.OnTargetInfoChg += Changed;
        _attackEvents = BUS_EventCollectionCS.Get(player);
        if (_attackEvents is { IsDestroyed: false })
        {
            _attackEvents.Evt_SweepCheckBegin += Sweep;
            _attackEvents.Evt_SweepCheckEnd += End;
        }
        _events = BUS_EventCollectionCS.Get(enemy);
        if (_events == null || _events.IsDestroyed) return;
        _events.Evt_SetPartRuleID += Phase;
        _events.Evt_ResetPartRuleID += Phase;
        _events.Evt_SetPartActive += Phase;
        _events.Evt_SetLockPartHP += Phase;
        _events.Evt_SetCameraLockPointEnabled += Point;
        _events.Evt_SetAutoLockPointEnabled += Point;
    }

    private void Unbind()
    {
        MarkerPoint = null;
        _anchor = null;
        _manual = _phaseChanged = false;
        if (_targets != null) _targets.OnTargetInfoChg -= Changed;
        _targets = null;
        if (_events != null && !_events.IsDestroyed)
        {
            _events.Evt_SetPartRuleID -= Phase;
            _events.Evt_ResetPartRuleID -= Phase;
            _events.Evt_SetPartActive -= Phase;
            _events.Evt_SetLockPartHP -= Phase;
            _events.Evt_SetCameraLockPointEnabled -= Point;
            _events.Evt_SetAutoLockPointEnabled -= Point;
        }
        _events = null;
        if (_attackEvents is { IsDestroyed: false })
        {
            _attackEvents.Evt_SweepCheckBegin -= Sweep;
            _attackEvents.Evt_SweepCheckEnd -= End;
        }
        _attackEvents = null;
        _player = null;
        _enemy = null;
        _points.Clear();
        _order.Clear();
    }

    public bool Select(int step)
    {
        if (PartStatus.Observe() is not { } state) return false;
        Bind(state.Player, state.Enemy);
        if (!Choose(state.Player, state.Enemy, state.Target, state.Socket, step, out var selected) ||
            selected == null) return false;
        _manual = true;
        var line = WeakPointRules.Describe(CombatText.Labels, selected.Name, selected.Percent);
        A11y.A11yTolk.Speak(line, interrupt: true);
        return true;
    }

    private bool Choose(APawn player, BGUCharacterCS enemy, UnitLockTargetInfo target, string socket,
        int step, out WeakPoint? selected)
    {
        selected = null;
        _points.Clear();
        bool canSelect = PartAim.Collect(player, enemy, target, _points, _camera != null, step == 0, out bool manual);
        if (manual) { _manual = true; MarkerPoint = null; }
        if (MarkerPoint != null && !_points.Exists(p => p.Key == MarkerPoint.Key && ReferenceEquals(p.Owner, MarkerPoint.Owner)))
            MarkerPoint = null;
        if (!canSelect) return false;
        if (step == 0 && MarkerPoint is { } marker && !_points.Exists(p => p.Key == marker.Key && p.Priority > 0))
            MarkerPoint = null;
        string current = MarkerPoint?.Key ?? socket;
        int index = _points.FindIndex(p => p.Key == current);
        if (index < 0) return false;
        if (step == 0)
        {
            int best = WeakPointRules.Best(_points.Count, index, i => _points[i].Priority);
            if (best < 0) return false;
            selected = _points[best];
        }
        else
        {
            _order.Clear();
            foreach (var option in _points) _order.Add(option.Key);
            var next = PartAimRules.Next(_order, current, step, false, true, _ => true);
            if (next == null) return false;
            selected = _points[_order.IndexOf(next)];
        }
        _changing = true;
        try
        {
            if (!PartAim.Apply(player, enemy, target, selected)) return false;
            MarkerPoint = selected.Socket == null ? selected : null;
            _anchor = selected.Socket ?? socket;
            return true;
        }
        finally { _changing = false; }
    }

    private APawn? RequestedPlayer() => MarkerPoint != null || (_auto && !_manual) ? _player : null;

    // Native camera callback updates only a previously selected world point, never the full list.
    private void CameraFrame()
    {
        if (_changing || _player == null || !FThreading.IsInGameThread() ||
            (MarkerPoint == null && (!_auto || _manual))) return;
        try
        {
            if (WeakPointAim.HasManualInput(_player))
            {
                _manual = true;
                MarkerPoint = null;
                return;
            }
            if (MarkerPoint is not { } marker) return;
            if ((_manual || CombatFeedbackSession.Automatic) &&
                PartStatus.Observe() is { } state && Same(state.Player, state.Enemy, state.Socket) &&
                WeakPointTargets.TryRefresh(state.Player, state.Enemy, marker, _manual, out var location))
            {
                marker.Location = location;
                if (WeakPointAim.Aim(state.Player, state.Enemy, marker)) return;
            }
        }
        catch (Exception error) { CombatText.Fault("combat.pointFrame", error); _manual = true; }
        MarkerPoint = null;
    }

    private bool Same(APawn player, BGUCharacterCS enemy, string socket) =>
        ReferenceEquals(player, _player) && ReferenceEquals(enemy, _enemy) && socket == _anchor &&
        BGU_DataUtil.GetActorResID(player) == _form && enemy.GetResID() == _enemyForm;

    public WeakPoint? Marker(APawn player, BGUCharacterCS enemy, string socket, bool retireMissing = true)
    {
        if (MarkerPoint is not { } marker || !Same(player, enemy, socket)) return null;
        _points.Clear();
        WeakPointTargets.Collect(player, enemy, _points);
        var current = _points.Find(p => p.Key == marker.Key && ReferenceEquals(p.Owner, marker.Owner));
        if (current == null && retireMissing)
        {
            MarkerPoint = null;
        }
        return current;
    }

    public void MarkChanged() => _dirty = true;
    public bool Pending => _dirty || _auto != CombatFeedbackSession.Automatic || MarkerPoint != null;

    public void Tick(bool automatic)
    {
        if (_auto != automatic)
        {
            _auto = automatic;
            if (!_manual) MarkerPoint = null;
            _dirty = true;
        }
        if (!_auto && MarkerPoint == null)
        {
            _dirty = false;
            if (_player != null) Unbind();
            return;
        }
        if (!_dirty) return;
        _dirty = _phaseChanged = false;
        if (PartStatus.Observe() is not { } state || !BGUFunctionLibraryCS.BGUIsUnitInBattle(state.Player))
        {
            if (_player != null) Unbind();
            return;
        }
        Bind(state.Player, state.Enemy);
        if (_anchor != null && state.Socket != _anchor) MarkerPoint = null;
        _anchor = state.Socket;
        if (automatic && !_manual)
            Choose(state.Player, state.Enemy, state.Target, state.Socket, 0, out _);
    }

    public void Clear()
    {
        _dirty = false;
        _auto = CombatFeedbackSession.Automatic;
        Unbind();
    }

    public void Dispose()
    {
        try { Clear(); }
        finally { _camera?.Dispose(); }
    }
}
