using System.Collections;
using System.Reflection;
using static WkAccess.A11yMod.PartRules;

namespace WkAccess.A11yMod;

/// <summary>Snapshot a single attack on the game thread. Never estimate damage or alter a sweep.</summary>
internal sealed class PartStrike
{
    private static readonly MethodInfo? Effect = Lookup("GetSkillEffectDesc");

    private readonly StrikeKind _strike;
    private readonly List<int> _effects = new();
    private readonly int? _stiffness;
    private readonly bool _bounce, _rebound;
    // Null allows an idle camera to preselect a point. A cast with no verified
    // melee range has a default (invalid) range and cannot cause a switch.
    internal readonly PartRange? Range;

    internal PartStrike(APawn player, BGUCharacterCS enemy)
    {
        _bounce = BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SimpleStateData>(enemy)?
            .HasSimpleState(EBGUSimpleState.BounceAttack) != false;
        var range = PartRules.Attack(player, out var skill, out _strike, out bool casting);
        if (!casting) return;
        Range = range;
        int id = range.Skill;
        if (id <= 0 || skill == null) return;
        _rebound = !string.IsNullOrWhiteSpace(Member(skill, "AtkReboundingMontage") as string);
        if (BGU_DataUtil.GetUnPersistentReadOnlyData<BUC_SweepCheckHitData>(player)?.SweepCheckConfigMap is not { } active ||
            BGU_DataUtil.GetReadOnlyData<BUC_AttrContainer>(enemy)?.FloatAttrs is not { Count: > 164 } attrs) return;

        // SweepCheckBegin pairs each live hitbox with a casting skill and an effect list.
        // Take the weakest verified hit if several checks overlap. No prior skill is reused.
        bool uncertain = false;
        foreach (var sweep in active.Values)
        {
            if (sweep == null || sweep.bPaused || sweep.TriggerSkillID != id || sweep.EffectIDList == null) continue;
            if (sweep.SPAtkReboundingAM != null) _rebound = true;
            foreach (int effect in sweep.EffectIDList)
            {
                if (Read(Effect, effect, player) is not { } row) { uncertain = true; continue; }
                if (Flag(row, "EffectType") != (int)EBuffAndSkillEffectType.SkillDamage) continue;
                _effects.Add(effect);
                if (Member(row, "EffectParamsInt") is not IList { Count: > 1 } args ||
                    args[1] is not int stiffId || Read(Effect, stiffId, player) is not { } stiff ||
                    Flag(stiff, "EffectType") != (int)EBuffAndSkillEffectType.AttackStiff ||
                    Member(stiff, "EffectParamsFloat") is not IList { Count: > 0 } weights ||
                    weights[0] is not float weight || !(weight - attrs[164] is > int.MinValue and < int.MaxValue))
                {
                    uncertain = true;
                    continue;
                }
                int value = (int)(weight - attrs[164]);
                if (BGW_GameDB.GetBeAttackedDispInfoDescDictByResID(enemy.GetResID(), value, out int mapped))
                    value = mapped;
                _stiffness = Math.Min(_stiffness ?? value, value);
            }
        }
        if (uncertain) _stiffness = null;
    }

    internal int Rank(int rule, int id, PartInfoData part, object row, bool breakable, bool marker)
    {
        bool forbidden = false;
        if (_effects.Count != 0 && Member(row, "CantBreakPartDmgEffectIDList") is IList excluded)
            foreach (int effect in _effects)
                if (excluded.Contains(effect)) { forbidden = true; break; }
        bool? finish = WeakPointRules.CanFinish(part.PartDamagedStiffLevel, _stiffness, forbidden);
        bool risk = (_bounce || Flag(row, "CanTriggerAtkRebounding") == 1) &&
            (_strike != StrikeKind.Heavy || _rebound || !_stiffness.HasValue);
        return WeakPointRules.Rank(rule, id, marker, breakable, part.CurrentPartDamagedValue,
            part.CanReduceUnitHP, part.ReduceHPAdditionRatio, risk, _strike, finish);
    }
}
