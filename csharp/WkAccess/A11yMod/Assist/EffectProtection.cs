using System.Reflection;
using static WkAccess.A11yMod.Assist.EffectProtectionRules;

namespace WkAccess.A11yMod.Assist;

internal sealed partial class EffectProtection : IDisposable
{
    private sealed class Option
    {
        public readonly string Key;
        public readonly List<(MethodInfo Target, MethodInfo Callback)> Hooks = new();
        public bool Enabled, Failed;
        public Option(string key) => Key = key;
    }

    private static EffectProtection? _current;
    private readonly Harmony _harmony;
    internal EffectProtection(Harmony harmony) => _harmony = harmony;
    private readonly ProtectionOptions _selected = new();
    private readonly Option _stagger = new(Stagger), _banes = new(Banes), _terrain = new(Terrain);
    private APawn? _player;
    private int _form;
    private bool _disposed;

    private void Install(Option option, Type type, string name, string callback, bool transpile = false)
    {
        var target = AccessTools.DeclaredMethod(type, name);
        var hook = AccessTools.DeclaredMethod(typeof(EffectProtection), callback);
        if (target == null || target.IsStatic || target.ReturnType != typeof(void) || hook == null)
            throw new MissingMethodException(type.Name, name);
        option.Hooks.Add((target, hook));
        if (transpile) _harmony.Patch(target, transpiler: new HarmonyMethod(hook));
        else _harmony.Patch(target, prefix: new HarmonyMethod(hook));
    }

    private void Remove(Option option)
    {
        foreach (var (target, hook) in option.Hooks)
            try { _harmony.Unpatch(target, hook); }
            catch (Exception error) { CombatAssists.Fault("effects.remove", error); }
        option.Hooks.Clear();
    }

    private void Fault(Option option, Exception error)
    {
        option.Failed = true;
        _selected.Set(option.Key, false);
        CombatAssists.Fault(option.Key, error);
    }

    private void Configure(Option option, bool enabled)
    {
        if (option.Enabled == enabled) return;
        option.Enabled = enabled;
        option.Failed = false;
        _selected.Set(option.Key, false);
        if (!enabled) { Remove(option); return; }
        try
        {
            if (option == _stagger)
            {
                // BreakFrozen, BreakImmobilized and BreakSuperSkillArmor also call SolveNormalStiff
                // with its default enum value. Restrict this hook to the ordinary event itself.
                var normal = typeof(BUS_BeAttackedComp).GetNestedType("BeAttackedEvent_NormalStiff",
                    BindingFlags.NonPublic) ?? throw new MissingMemberException("NormalStiff");
                _victim = normal.BaseType?.GetField("VictimChr", BindingFlags.Instance | BindingFlags.NonPublic);
                if (_victim?.FieldType != typeof(BGUCharacterCS)) throw new MissingFieldException("VictimChr");
                Install(option, normal, "EventSettlementProcess", nameof(BeforeStiff));
                Install(option, typeof(BUS_BeImmobilizedComp), "OnTriggerImmobilize", nameof(BeforeImmobilize));
                Install(option, typeof(BGS_AnimationSyncSystem), "DoSphereOverlap", nameof(BeforeDetection));
            }
            else if (option == _banes)
            {
                Install(option, typeof(BUS_AbnormalStateCompImpl), "HandleAbnormal", nameof(BeforeBane));
                Install(option, typeof(BGU_AbnormalStateHandlerBase), "IncreaseAccumulatedValue", nameof(BeforeIncrease));
                Install(option, typeof(BGU_AbnormalStateHandlerBase), "TriggerFinalEffect_Immediately", nameof(BeforeImmediate));
            }
            else
            {
                var type = typeof(UActorCompBaseCS).Assembly.GetType("b1.BUS_HardMoveCompImpl", true)!;
                Install(option, type, "UpdateHardMovingState", nameof(MovementChecks), transpile: true);
            }
            _selected.Set(option.Key, true);
        }
        catch (Exception error) { Fault(option, error); Remove(option); }
    }

    private static bool Scripted(BUC_SimpleStateData simple, BUC_UnitStateData unit) =>
        simple.HasSimpleState(EBGUSimpleState.PlayerInSeq) || simple.HasSimpleState(EBGUSimpleState.ForcePerformance) ||
        simple.HasSimpleState(EBGUSimpleState.PreAnimationSyncing) || simple.HasSimpleState(EBGUSimpleState.InAnimationSyncing) ||
        simple.HasSimpleState(EBGUSimpleState.InInteractAnimationSyncing) || simple.HasSimpleState(EBGUSimpleState.Interacting) ||
        simple.HasSimpleState(EBGUSimpleState.PendingDeathInAnimationSyncing) ||
        unit.HasState(EBGUUnitState.PhasePerformance) || unit.HasState(EBGUUnitState.LifeSavingHair_FakeDead);

    private static APawn? Controlled()
    {
        if (CombatAssists.Controlled() is not { } pawn ||
            UGSE_EngineFuncLib.GetFirstLocalPlayerController(GSG.Context) is not { IsDestroyed: false } controller ||
            BM.PlayerPerformance.Read(controller) != false ||
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SimpleStateData>(pawn) is not { } simple ||
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_UnitStateData>(pawn) is not { } unit ||
            Scripted(simple, unit)) return null;
        return pawn;
    }

    private bool Live(Option option, AActor? owner) => !_disposed && option.Enabled && !option.Failed &&
        _player != null && ReferenceEquals(_player, owner) &&
        CombatAssists.Enabled(option.Key) && ReferenceEquals(_player, Controlled()) &&
        _form == BGU_DataUtil.GetActorResID(_player);

    private void ClearExisting(Option option, APawn pawn)
    {
        if (!option.Enabled || option.Failed) return;
        try
        {
            if (option == _stagger) CheckImmobilize(pawn);
            else if (option == _banes) ClearBanes(pawn);
        }
        catch (Exception error) { Fault(option, error); }
    }

    internal bool NeedsBinding(APawn pawn) => !_disposed &&
        (!ReferenceEquals(_player,pawn) || _form != BGU_DataUtil.GetActorResID(pawn));

    internal void Refresh()
    {
        if (_disposed || !FThreading.IsInGameThread() || (_current != null && !ReferenceEquals(_current, this))) return;
        try
        {
            _current = this;
            Configure(_stagger, CombatAssists.Enabled(Stagger));
            Configure(_banes, CombatAssists.Enabled(Banes));
            Configure(_terrain, CombatAssists.Enabled(Terrain));
            if (Controlled() is not { } pawn) { Clear(); return; }
            int form = BGU_DataUtil.GetActorResID(pawn);
            if (form <= 0) { Clear(); return; }
            if (_form != form || !ReferenceEquals(pawn, _player))
            {
                Clear();
                (_form, _player) = (form, pawn);
            }
            ClearExisting(_stagger, pawn);
            ClearExisting(_banes, pawn);
        }
        catch (Exception error) { Clear(); CombatAssists.Fault("effects.frame", error); }
    }

    public void Clear()
    {
        _player = null;
        _form = 0;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (ReferenceEquals(_current, this)) _current = null;
        Clear();
        Remove(_stagger);
        Remove(_banes);
        Remove(_terrain);
    }
}
