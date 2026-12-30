using b1.EventDelDefine;
using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.A11yMod.Assist;
using WkAccess.BM;
using WkAccess.Exploration;

namespace WkAccess.A11yMod;

// ModMain owns the session. SceneMonitor, the controlled-pawn signal and settings
// changes refresh the adapters. No second input handler, worker thread or timer.
internal static class CombatAssists
{
    private static Harmony? _harmony;
    private static GaugeProtection? _gauges;
    private static EffectProtection? _effects;
    private static GameRewards? _rewards;
    private static PerfectDodge? _dodge;
    private static BPS_GSEventCollection? _events;
    private static Del_Param_APawn? _onPawn;
    private static readonly HashSet<string> Faults = new(StringComparer.Ordinal);
    private static readonly HashSet<string> Selected = new(StringComparer.Ordinal);
    private static int _exp, _will, _generation;
    private static bool _updating, _pending, _worldActive;
    private static GameFrameTick.Entry? _retry;

    internal static readonly int[] Rates = { 1, 2, 3, 5, 10 };
    internal static int Experience => Rates[_exp];
    internal static int Will => Rates[_will];
    internal static bool ExternalDrops { get; private set; }
    internal static bool InWorld => _harmony != null && SceneMonitor.WorldReady && !GameState.IsTutorialMap;
    internal static bool Enabled(string key) => Selected.Contains(key);
    internal static int Index(string key) => key == GameRewards.Exp ? _exp : _will;
    internal static object? Value(object? owner, string name) => WorldTargetReaderData.Value(owner, name);

    internal static void ResetOptions()
    {
        Selected.Clear();
        _exp = _will = 0;
        try { ExternalDrops = GameAssistRules.ExternalDropTable(AppDomain.CurrentDomain.BaseDirectory); }
        catch (Exception ex) { ExternalDrops = true; Fault("external drop pack", ex); }
    }

    internal static void Set(string key, bool on)
    {
        if (key == GameRewards.Drop && ExternalDrops) on = false;
        if (on ? Selected.Add(key) : Selected.Remove(key)) Refresh();
    }

    internal static void SetIndex(string key, int index)
    {
        if ((uint)index >= Rates.Length) index = 0;
        if (key == GameRewards.Exp) _exp = index;
        else if (key == GameRewards.Will) _will = index;
        else return;
        Refresh();
    }

    internal static APawn? Controlled()
    {
        if (!InWorld || !FThreading.IsInGameThread() || GSG.Context == null || GSG.Context.IsDestroyed ||
            !GSG.IsPlayerReady() || GSG.GamePlayer?.IsLocalPlayer() != true) return null;
        var controller = UGSE_EngineFuncLib.GetFirstLocalPlayerController(GSG.Context);
        if (controller == null || controller.IsDestroyed || controller.GetControlledPawn() is not { } pawn ||
            pawn.IsDestroyed || pawn.IsActorBeingDestroyed() || !pawn.IsLocallyControlled() ||
            !pawn.BGUGetActorHasAuthority() || BGUFunctionLibraryCS.BGUIsUnitDead(pawn)) return null;
        return pawn;
    }

    internal static void Start(Harmony harmony)
    {
        if (_harmony != null) return;
        _harmony = harmony;
        ++_generation;
        try
        {
            _dodge = new PerfectDodge();
            _dodge.Prepare();
        }
        catch (Exception error)
        {
            Dispose(ref _dodge);
            Selected.Remove(PerfectDodge.Key);
            Fault("PerfectDodgeV2.4.prepare",error);
        }
        _retry = GameFrameTick.Register("战斗辅助就绪复核", 250, CheckBindings);
        if (InWorld) Refresh();
    }

    // Loading can finish before the pawn, battle events or local reward owner
    // exist. Retry only the missing binding, never refill healthy gauges on a timer.
    private static void CheckBindings()
    {
        if (!_worldActive || !InWorld || _updating || _pending || !FThreading.IsInGameThread()) return;
        try
        {
            if (_rewards is { NeedsBinding: true })
                _rewards.Refresh(Enabled(GameRewards.Drop), _exp != 0 || _will != 0);
            if (_gauges == null && _effects == null) return;
            if (_events == null || _events.IsDestroyed) Bind();
            var pawn = Controlled();
            if (pawn != null && (_gauges?.NeedsBinding(pawn) == true || _effects?.NeedsBinding(pawn) == true))
                Refresh();
        }
        catch (Exception ex) { Fault("binding.check",ex); }
    }

    private static void Bind()
    {
        var world = WkUtils.GetWorld();
        var events = world == null || world.IsDestroyed ? null : BPS_EventCollectionCS.GetLocal(world);
        if (ReferenceEquals(events, _events)) return;
        Unbind();
        if (events == null || events.IsDestroyed) return;
        _events = events;
        _onPawn = _ => { if (ReferenceEquals(_events, events)) Refresh(); };
        events.Evt_BPS_OnControlledPawnChange += _onPawn;
    }

    private static void Unbind()
    {
        var events = _events;
        var handler = _onPawn;
        _events = null;
        _onPawn = null;
        if (events == null || handler == null || events.IsDestroyed) return;
        try { events.Evt_BPS_OnControlledPawnChange -= handler; }
        catch (Exception ex) { Fault("unbind", ex); }
    }

    internal static void Refresh()
    {
        if (_harmony == null || _pending || _updating) return;
        if (Selected.Count == 0 && _exp == 0 && _will == 0 && _gauges == null &&
            _effects == null && _rewards == null && !_worldActive) return;
        try
        {
            if (!FThreading.IsInGameThread())
            {
                int generation = _generation;
                _pending = true;
                FThreading.RunOnGameThread(() =>
                {
                    if (generation != _generation) return;
                    _pending = false;
                    Refresh();
                });
                return;
            }

            _updating = true;
            if (!InWorld) { Leave(); return; }
            _worldActive = true;
            bool guard = Selected.Any(k => k != PerfectDodge.Key && k.StartsWith("battle.", StringComparison.Ordinal));
            if (guard)
            {
                try { Bind(); }
                catch (Exception ex) { Unbind(); Fault("bind", ex); }
            }
            else Unbind();

            ResourceLock resources = Enabled("battle.keepMedicine") ? ResourceLock.BattleMedicine : ResourceLock.None;
            foreach (var gauge in GuardedGauge.All)
                if (Enabled(gauge.Key)) resources |= gauge.Lock;
            if (resources != ResourceLock.None)
                (_gauges ??= new GaugeProtection(_harmony)).Refresh(resources);
            else Dispose(ref _gauges);

            if (Enabled(EffectProtectionRules.Stagger) || Enabled(EffectProtectionRules.Banes) ||
                Enabled(EffectProtectionRules.Terrain))
                (_effects ??= new EffectProtection(_harmony)).Refresh();
            else Dispose(ref _effects);

            if (Enabled(PerfectDodge.Key))
            {
                try
                {
                    if (_dodge == null) throw new InvalidOperationException("PerfectDodgeV2.4 unavailable");
                    _dodge.Refresh();
                }
                catch (Exception error)
                {
                    Selected.Remove(PerfectDodge.Key);
                    _dodge?.Clear();
                    Fault("PerfectDodgeV2.4",error);
                }
            }
            else _dodge?.Clear();

            bool drops = Enabled(GameRewards.Drop), scale = _exp != 0 || _will != 0;
            if (drops || scale)
                (_rewards ??= new GameRewards(_harmony)).Refresh(drops, scale);
            else Dispose(ref _rewards);
        }
        catch (Exception ex) { _pending = false; Fault("refresh", ex); }
        finally { _updating = false; }
    }

    internal static void Fault(string stage, Exception error)
    {
        lock (Faults)
            if (!Faults.Add(stage)) return;
        A11yLog.Warning($"[CombatAssists] {stage}: {error.GetType().Name} {error.Message}");
    }

    internal static void Leave()
    {
        _worldActive = false;
        ++_generation;
        _pending = false;
        Unbind();
        _gauges?.Clear();
        _effects?.Clear();
        _dodge?.Clear();
        _rewards?.Suspend();
    }

    private static void Dispose<T>(ref T? value) where T : class, IDisposable
    {
        var old = value;
        value = null;
        try { old?.Dispose(); }
        catch (Exception ex) { Fault(typeof(T).Name + ".dispose", ex); }
    }

    internal static void Stop()
    {
        GameFrameTick.Unregister(_retry);
        _retry = null;
        _harmony = null;
        Leave();
        Dispose(ref _gauges);
        Dispose(ref _effects);
        Dispose(ref _dodge);
        Dispose(ref _rewards);
        Selected.Clear();
        _exp = _will = 0;
        lock (Faults) Faults.Clear();
    }
}
