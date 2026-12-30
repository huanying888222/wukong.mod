using System.Collections;
using System.Reflection;

namespace WkAccess.A11yMod.Assist;

// Only a verified cost or damage call grants permission to protect a single player's attribute write.
internal sealed partial class GaugeProtection : IDisposable
{
    private readonly Harmony _patch;
    internal GaugeProtection(Harmony harmony) => _patch = harmony;
    private readonly List<(MethodInfo Target, MethodInfo Hook)> _hooks = new();
    private readonly Dictionary<MethodBase, ResourceLock> _costs = new();
    private readonly GaugeBaseline[] _baselines = new GaugeBaseline[GuardedGauge.All.Count];
    private static readonly MethodInfo? Setter = AccessTools.Method(typeof(BUC_AttrContainer), "SetFloatValue");
    private APawn? _player;
    private BUC_AttrContainer? _data;
    private int _form;
    private const ResourceLock DamageGauges = ResourceLock.Health | ResourceLock.Mana | ResourceLock.Stamina;
    private ResourceLock _allowed, _installed, _requested;
    private bool _disposed, _active, _damage, _setterReady;
    private static GaugeProtection? _owner;
    [ThreadStatic] private static Scope _scope;

    private readonly struct Scope
    {
        public readonly ResourceLock Allowed;
        public readonly ResourceChange Source;
        public Scope(ResourceLock allowed, ResourceChange source) => (Allowed, Source) = (allowed, source);
    }

    private bool Hook(MethodInfo? target, string prefix, string? finalizer = null, bool after = false)
    {
        if (target == null) return false;
        try
        {
            var before = AccessTools.Method(typeof(GaugeProtection), prefix);
            var exit = finalizer == null ? null : AccessTools.Method(typeof(GaugeProtection), finalizer);
            _hooks.Add((target, before));
            if (exit != null) _hooks.Add((target, exit));
            if (after) _patch.Patch(target, postfix: new HarmonyMethod(before));
            else _patch.Patch(target, prefix: new HarmonyMethod(before), finalizer: exit == null ? null : new HarmonyMethod(exit));
            return true;
        }
        catch (Exception error) { CombatAssists.Fault("gauge." + prefix, error); return false; }
    }

    private static MethodInfo? GameMethod(string type, string name)
    {
        Type? host = typeof(BGU_DataUtil).Assembly.GetType("b1." + type);
        return host == null ? null : AccessTools.DeclaredMethod(host, name);
    }

    private void Attach(ResourceLock selected)
    {
        if (_owner != null && !ReferenceEquals(this, _owner)) return;
        _owner = this;

        // Install a cost hook only on first use of that resource. A subsequent menu
        // toggle changes the active mask without repatching the same native method.
        ResourceLock added = selected & ~_requested;
        ResourceLock previous = _requested;
        _requested |= selected;
        if ((added & ResourceLock.BattleMedicine) != 0) AttachMedicine();
        if ((added & ~ResourceLock.BattleMedicine) == 0) return;

        if ((previous & ~ResourceLock.BattleMedicine) == 0)
            _setterReady = Setter?.GetParameters().Length == 2 && Setter.GetParameters()[0].ParameterType.IsEnum &&
                Setter.GetParameters()[1].ParameterType == typeof(float) && Hook(Setter, nameof(Commit));
        if (!_setterReady) return;
        if ((added & DamageGauges) != 0 && (previous & DamageGauges) == 0)
            _damage = Hook(GameMethod("BUS_BeAttackedComp", "DoDamageLogic"), nameof(Damage), nameof(Exit));
        foreach (var gauge in GuardedGauge.All)
        {
            if ((added & gauge.Lock) == 0) continue;
            var cost = GameMethod(gauge.Handler, "DoCostAttrValue");
            if (cost == null || !Hook(cost, nameof(Spending), nameof(Exit))) continue;
            _costs.Add(cost, gauge.Lock);
            _installed |= gauge.Lock;
        }
        if ((added & ResourceLock.Focus) != 0 &&
            !Hook(GameMethod("BUS_PotentialEnergyCompImpl", "ClearPEValue"), nameof(ClearFocus)))
            _installed &= ~ResourceLock.Focus;
    }

    private static void Exit(Scope __state) => _scope = __state;

    private bool Live(AActor? actor) => _active && !_disposed && FThreading.IsInGameThread() &&
        actor != null && ReferenceEquals(actor, _player) && ReferenceEquals(actor, CombatAssists.Controlled()) &&
        _form > 0 && _form == BGU_DataUtil.GetActorResID(actor) &&
        ReferenceEquals(_data, BGU_DataUtil.GetReadOnlyData<BUC_AttrContainer>(actor));

    private static void Spending(MethodBase __originalMethod, AActor __0, object __1, out Scope __state)
    {
        __state = _scope;
        _scope = default;
        var current = _owner;
        try
        {
            if (current == null || !ReferenceEquals(current._data, __1) || !current.Live(__0) ||
                !current._costs.TryGetValue(__originalMethod, out var resource) || (current._allowed & resource) == 0) return;
            _scope = new Scope(resource, resource == ResourceLock.GourdUses ?
                ResourceChange.DrinkGourd : ResourceChange.SkillCost);
        }
        catch (Exception error) { CombatAssists.Fault("gauge.cost", error); }
    }

    private static void Damage(UActorCompBaseCS __instance, AActor __0, ref FSkillDamageConfig __6, out Scope __state)
    {
        __state = _scope;
        _scope = default;
        var current = _owner;
        try
        {
            if (current == null || (current._allowed & DamageGauges) == ResourceLock.None ||
                !FThreading.IsInGameThread() || !current.Live(__instance.GetOwner())) return;
            // DeadZone and FallDmg never qualify. The fall timer shares the ordinary landing reason.
            var reason = __6.DmgReason;
            if (reason != EDamageReason.Skill && reason != EDamageReason.Buff) return;
            if (reason == EDamageReason.Skill && (__0 == null || __0.IsDestroyed ||
                !BGUFunctionLibraryCS.BGUIsEnemyTeam(current._player, __0))) return;
            _scope = new Scope(DamageGauges,
                reason == EDamageReason.Skill ? ResourceChange.Hit : ResourceChange.DamageOverTime);
        }
        catch (Exception error) { CombatAssists.Fault("gauge.damage", error); }
    }

    private static bool ClearFocus(UActorCompBaseCS __instance)
    {
        var current = _owner;
        try
        {
            if (current == null || (current._allowed & ResourceLock.Focus) == 0 ||
                !CombatAssists.Enabled("battle.lockFocus") ||
                !FThreading.IsInGameThread() || !current.Live(__instance.GetOwner())) return true;
            for (int i = 0; i < GuardedGauge.All.Count; i++)
                if (GuardedGauge.All[i].Lock == ResourceLock.Focus) return !current.Matches(i);
            return true;
        }
        catch (Exception error) { CombatAssists.Fault("gauge.focus", error); return true; }
    }

    private static void Commit(BUC_AttrContainer __instance, object __0, ref float __1)
    {
        var current = _owner;
        var scope = _scope;
        if (current == null || (current._allowed & scope.Allowed) == 0 || !ReferenceEquals(current._data, __instance)) return;
        try
        {
            int id = Convert.ToInt32(__0);
            var values = __instance.FloatAttrs;
            for (int i = 0; i < GuardedGauge.All.Count; i++)
            {
                var gauge = GuardedGauge.All[i];
                if (id != gauge.Current || (scope.Allowed & current._allowed & gauge.Lock) == 0 ||
                    !CombatAssists.Enabled(gauge.Key)) continue;
                if (!current.Live(current._player) || !current.Matches(i)) return;
                __1 = gauge.BeforeDebit(scope.Allowed & current._allowed, scope.Source, values[id], __1, values[gauge.Maximum]);
                break;
            }
        }
        catch (Exception error) { CombatAssists.Fault("gauge.beforeWrite", error); }
    }

    // Zero means an unavailable form or equipment slot. A change of equipment gets a fresh baseline.
    private static int Source(APawn pawn, ResourceLock resource)
    {
        switch (resource)
        {
            case ResourceLock.Might:
                var state = pawn.PlayerState;
                return state != null && !state.IsDestroyed &&
                    BGU_DataUtil.GetReadOnlyData<BPC_TransData>(state)?.GetIsTrans() == true ? 1 : 0;
            case ResourceLock.Focus:
                return BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_PotentialEnergyData>(pawn)?.LevelMap?.ContainsKey(0) == true ? 1 : 0;
            case ResourceLock.VesselEnergy:
                return BGU_DataUtil.GetReadOnlyData<BUC_EquipFaBaoData>(pawn)?.GetEquippedFaBaoID() ?? 0;
            case ResourceLock.GourdUses:
                // EquipPosition.Hulu = 4 on 21393610. The persistent and live equipment must agree.
                if (GSG.GamePlayer?.RoleData?.RoleCs?.Actor?.Wear?.EquipList is not { } wear ||
                    CombatAssists.Value(BGU_DataUtil.GetReadOnlyData<BUC_EquipData>(pawn),
                        "SelfEquipMap") is not IDictionary map) return 0;
                foreach (var item in wear)
                {
                    if (item.Uid == 0 || item.Id <= 0 ||
                        CombatAssists.Value(item, "Position") is not { } slot ||
                        Convert.ToInt32(slot) != 4) continue;
                    foreach (DictionaryEntry pair in map)
                        if (Convert.ToInt32(pair.Key) == 4 && pair.Value is int id && id == item.Id) return id;
                }
                return 0;
            case ResourceLock.SpiritEnergy:
                var spirit = GSG.GamePlayer?.RoleData?.RoleCs?.Actor?.Wear?.WearSoulSkill;
                return spirit?.Uid > 0 ? spirit.SoulSkillId : 0;
            default: return 1;
        }
    }

    private GaugeBaseline Baseline(GuardedGauge gauge, PlayerMeter meter)
    {
        if (!meter.Valid || gauge.Lock == ResourceLock.Health && meter.Value <= 0) return default;
        float limit = gauge.Lock == ResourceLock.Focus
            ? GuardedGauge.FocusLimit(meter,
                BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_PotentialEnergyData>(_player)?.PELimit_Normal)
            : meter.Limit;
        return new GaugeBaseline(_form, Source(_player!, gauge.Lock), meter.Limit, limit);
    }

    private bool Matches(int index)
    {
        var gauge = GuardedGauge.All[index];
        var values = _data?.FloatAttrs;
        return values != null && gauge.Maximum < values.Count && gauge.Current < values.Count && _baselines[index].Matches(
            Baseline(gauge, new PlayerMeter(values[gauge.Current], values[gauge.Maximum])));
    }

    private bool Fill(GuardedGauge gauge, int index)
    {
        var values = _data!.FloatAttrs;
        if ((_installed & gauge.Lock) == 0 || values == null || gauge.Maximum >= values.Count || gauge.Current >= values.Count ||
            (!_damage && gauge.Lock is ResourceLock.Health or ResourceLock.Mana or ResourceLock.Stamina)) return false;
        var meter = new PlayerMeter(values[gauge.Current], values[gauge.Maximum]);
        var baseline = Baseline(gauge, meter);
        if (!baseline.Valid) return false;
        float limit = baseline.Limit;
        if (!_baselines[index].Matches(baseline) || (_allowed & gauge.Lock) == 0)
        {
            if (meter.Value < limit && CombatAssists.Enabled(gauge.Key))
            {
                if (!Live(_player)) return false;
                if (gauge.Lock == ResourceLock.Focus)
                    BUS_EventCollectionCS.Get(_player)?.Evt_IncreasePEValue.Invoke(
                        limit - meter.Value, EPotentialEnergyIncreaseReason.Normal);
                else
                {
                    var attr = Enum.ToObject(Setter!.GetParameters()[0].ParameterType, gauge.Current);
                    Setter.Invoke(_data, new[] { attr, (object)limit });
                }
            }
            if (!(values[gauge.Current] >= limit)) return false;
            _baselines[index] = baseline;
        }
        return true;
    }

    internal bool NeedsBinding(APawn pawn) => !_disposed &&
        (!_active || !ReferenceEquals(_player,pawn) || _form != BGU_DataUtil.GetActorResID(pawn));

    internal void Refresh(ResourceLock selected)
    {
        _active = false;
        if (_disposed || !FThreading.IsInGameThread()) return;
        if ((selected & ResourceLock.BattleMedicine) == 0) _receipt.Clear();
        else _receipt.Expire(_clock.ElapsedMilliseconds);
        _allowed &= selected;
        try
        {
            if (CombatAssists.Controlled() is not { } pawn || BGU_DataUtil.GetReadOnlyData<BUC_AttrContainer>(pawn) is not { } data)
            {
                Clear();
                return;
            }
            int form = BGU_DataUtil.GetActorResID(pawn);
            if (form <= 0) { Clear(); return; }
            if ((selected & ~_requested) != 0) Attach(selected);
            if (_form != form || !ReferenceEquals(_player, pawn) || !ReferenceEquals(data, _data))
            {
                Clear();
                _player = pawn;
                _form = form;
                _data = data;
            }
            _active = true;
            ResourceLock ready = ResourceLock.None;
            for (int i = 0; i < GuardedGauge.All.Count; i++)
            {
                var gauge = GuardedGauge.All[i];
                if ((selected & gauge.Lock) == 0) continue;
                try
                {
                    if (Fill(gauge, i)) ready |= gauge.Lock;
                }
                catch (Exception error) { CombatAssists.Fault(gauge.Key, error); }
            }
            _allowed = ready;
        }
        catch (Exception error) { CombatAssists.Fault("gauge.tick", error); Clear(); }
    }

    public void Clear()
    {
        _player = null;
        _data = null;
        _form = 0;
        _active = false;
        _allowed = ResourceLock.None;
        Array.Clear(_baselines, 0, _baselines.Length);
        _scope = default;
        _medicine = null;
        _receipt.Clear();
    }

    private void Detach()
    {
        Clear();
        if (ReferenceEquals(_owner, this)) _owner = null;
        foreach (var entry in _hooks)
            try { _patch.Unpatch(entry.Target, entry.Hook); }
            catch (Exception error) { CombatAssists.Fault("gauge.detach", error); }
        _hooks.Clear();
        _costs.Clear();
        _installed = _requested = ResourceLock.None;
        _medicineInstalled = _damage = _setterReady = false;
    }

    public void Dispose() { _disposed = true; Detach(); }
}
