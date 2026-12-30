using System.Reflection;
using b1.UI;

namespace WkAccess.A11yMod;

internal sealed class AilmentStatus
{
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static FieldInfo? Field<T>(string name) => typeof(T).GetField(name, Private);
    private static readonly FieldInfo? AccPanel = Field<UIBattleMainCon>("AbnormalAccCon");
    private static readonly FieldInfo? Box = Field<UIBattleMainCon>("AbnormalStateBox");
    private static readonly FieldInfo? Ready = Field<BI_AbnormalStateAccBoxCS>("IsLateInit");
    private static readonly FieldInfo? Bars = Field<BI_AbnormalStateAccBoxCS>("StateAccBarList");
    private static readonly FieldInfo? BoxAttrs = Field<BI_AbnormalStateAccBoxCS>("AttrContainer");
    private static readonly FieldInfo? BoxHandlers = Field<BI_AbnormalStateAccBoxCS>("AbnormalStateHandlers");
    private static readonly FieldInfo? AttrData = Field<DS_IBUC_AttrContainer>("Data");
    private static readonly FieldInfo? HandlerData = Field<DS_IBUC_AbnormalStateHandlers>("Data");
    private static readonly FieldInfo? Full = Field<BI_AbnormalStateAccBarCS>("AccBar_FullAnim");
    private static readonly FieldInfo? PlayerBar = Field<UIBattleMainCon>("PlayerBar");
    private static readonly FieldInfo? PlayerWidget = PlayerBar?.FieldType.GetField("PlayerBarCS", Private);
    private static readonly FieldInfo? HealthBar = Field<BI_PlayerBarCS>("HpProgBar");
    private static readonly PropertyInfo? HpStore = typeof(BI_HpProgBarCS).GetProperty("HpDataStore", Private);
    private static readonly FieldInfo? HealthData = Field<DS_IBUC_AbnormalStateData>("Data");

    private readonly float[] _timers = new float[(int)AilmentKind.Yang];
    private readonly bool[] _active = new bool[(int)AilmentKind.Yang];
    private readonly List<int> _visibleIcons = new();
    private static bool Visible(object? o) => VisibleEffectHud.Visible(o);

    private static bool Bound(object? store, FieldInfo? field, object current) =>
        store != null && ReferenceEquals(field?.GetValue(store), current);

    private static DSHpProgBar? Health(UIBattleMainCon page, BUC_AbnormalStateData states)
    {
        if (PlayerBar?.GetValue(page) is not { } view || PlayerWidget?.GetValue(view) is not BI_PlayerBarCS bar ||
            !Visible(bar) || HealthBar?.GetValue(bar) is not BI_HpProgBarCS hp || !Visible(hp) || !hp.UseAbnormalFx ||
            HpStore?.GetValue(hp) is not DSHpProgBar ds ||
            !Bound(ds.AbnormalStateData?.Value, HealthData, states)) return null;
        return ds;
    }

    // An icon ID can have multiple sources. Only the exact backing active buff can identify it.
    private bool HasBuff(BPC_BattleMainInfoData data, int buff)
    {
        foreach (int id in _visibleIcons)
        {
            if (!data.BuffIconList.Contains(id) || !data.BuffIconInfo.ContainsKey(id)) continue;
            foreach (var source in data.BuffIconInfo[id])
                if (source?.BuffID == buff && source.bActive && data.BattleMainBuffInstDic.ContainsKey(buff) &&
                    ReferenceEquals(data.BattleMainBuffInstDic[buff], source)) return true;
        }
        return false;
    }

    // The accumulation panel can be hidden after a status takes effect. It is only one
    // of three independent sources of visible evidence for the current pawn.
    private static List<BI_AbnormalStateAccBarCS>? MeterBars(UIBattleMainCon page, APawn pawn,
        BUC_AbnormalStateHandlers handlers)
    {
        if (!Visible(AccPanel?.GetValue(page)) || Box?.GetValue(page) is not BI_AbnormalStateAccBoxCS box ||
            !Visible(box) || Ready?.GetValue(box) is not true ||
            !Bound(BoxHandlers?.GetValue(box), HandlerData, handlers) ||
            BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_AttrContainer>(pawn) is not { } attrs ||
            !Bound(BoxAttrs?.GetValue(box), AttrData, attrs)) return null;
        return Bars?.GetValue(box) as List<BI_AbnormalStateAccBarCS>;
    }

    private bool Read(APawn expected)
    {
        if (VisibleEffectHud.Page() is not { } page) return false;
        var controller = UGSE_EngineFuncLib.GetFirstLocalPlayerController(GSG.Context);
        if (controller == null || controller.IsDestroyed || controller.GetControlledPawn() is not APawn pawn ||
            !ReferenceEquals(expected, pawn) ||
            pawn.IsDestroyed || pawn.IsActorBeingDestroyed() || BGUFunctionLibraryCS.BGUIsUnitDead(pawn)) return false;
        var handlers = BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_AbnormalStateHandlers>(pawn);
        var states = BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_AbnormalStateData>(pawn);
        if (handlers == null || states?.AbnormalStateUIInfoDic is not { } ui) return false;
        var bars = MeterBars(page, pawn, handlers);
        var health = Health(page, states);
        var info = BGU_DataUtil.GetUnPersistentReadOnlyData<BPC_BattleMainInfoData>(controller);
        var icons = VisibleEffectHud.Box(page, info, pawn);
        bool? scanned = null;
        if (bars == null && health == null && icons == null) return false;

        Array.Clear(_active, 0, _active.Length);
        Array.Clear(_timers, 0, _timers.Length);
        for (int i = 0; i < _active.Length; i++)
        {
            try
            {
                var type = (EAbnormalStateType)(i + 1);
                bool final = handlers.IsInFinalState(type);
                if (!final || !ui.ContainsKey(type)) continue;
                var entry = ui[type];
                var evidence = health?.CurAbnormalStateType.Value == type ? AilmentDisplay.Health : AilmentDisplay.None;
                if (evidence == AilmentDisplay.None && bars != null)
                {
                    foreach (var bar in bars)
                    {
                        if (bar == null || bar.IsDestroyed || bar.AbnormalStateType != type || !Visible(bar)) continue;
                        if (Full?.GetValue(bar) is UWidgetAnimation full &&
                            !full.IsDestroyed && bar.IsAnimationPlaying(full)) evidence |= AilmentDisplay.Meter;
                        break;
                    }
                }
                if (evidence == AilmentDisplay.None && icons != null && info != null &&
                    entry?.FinalEffectBuffID?.Value is int buff && buff > 0 &&
                    buff == handlers.GetCurFinalEffectBuffID(type))
                {
                    scanned ??= VisibleEffectHud.Collect(icons, info, _visibleIcons);
                    if (scanned == true && HasBuff(info, buff)) evidence |= AilmentDisplay.Icon;
                }
                _active[i] = AilmentReading.Active(handlers.bNeedShowAbnormalAccUI(type),
                    handlers.IsInState(type), final, entry?.bIsInFinalState?.Value, evidence);
                if (_active[i]) _timers[i] = handlers.GetFinalEffectRemainTime(type);
            }
            catch (Exception error) { CombatText.Fault("combat.ailment", error); }
        }
        return true;
    }

    // FUStBuffDesc and FUStEnvironmentSurfaceEffectDesc, build 21393610. Excludes the
    // pagoda pre-warning, protection from lava and the graphical-only surface marker.
    private static readonly int[] EnvironmentBuffs =
        { 502, 504, 301929, 301932, 500598, 500599, 500588, 463, 465, 411049, 411061, 411152 };

    public string ActiveNames(APawn expected)
    {
        if (!FThreading.IsInGameThread()) return "";
        var text = CombatText.Labels;
        string basic = "";
        try { if (Read(expected)) basic = AilmentReading.Describe(text, _active, _timers); }
        catch (Exception error) { CombatText.Fault("combat.ailments.read", error); }
        try
        {
            if (expected.IsDestroyed || expected.IsActorBeingDestroyed() ||
                BGU_DataUtil.GetReadOnlyData<BUC_BuffData>(expected) is not { } buffs) return basic;
            var fields = new List<string>(4);
            if (basic.Length != 0) fields.Add(basic);
            int seen = 0;
            foreach (int id in EnvironmentBuffs)
            {
                if (!buffs.GetBuffInstData(id, out var live) || live == null || live.BuffID != id ||
                    !live.bActive || !(live.DelayTime <= 0) || !(live.Duration < 0 || live.LeftTime > 0) ||
                    AilmentReading.Environment(id, live.BuffSourceType == EBuffSourceType.EnvironmentSurfaceEffect)
                        is not { } effect || (seen & (1 << (int)effect)) != 0) continue;
                seen |= 1 << (int)effect;
                // A repeating child effect may end before the enclosing hazard. Never present
                // its pulse or damage interval as the remaining time of the whole field.
                float remaining = live.Duration > 0 && live.LeftTime <= live.Duration ? live.LeftTime : 0;
                fields.Add(AilmentReading.WithTime(text, text["ailment." + effect], remaining));
            }
            return string.Join(text["speech.fieldSeparator"], fields);
        }
        catch (Exception error) { CombatText.Fault("combat.environment", error); return basic; }
    }
}
