using System.Reflection;

namespace WkAccess.A11yMod;

// GSE.ProtobufDB is embedded in this build of the game. Bind only the verified actor-specific
// read paths. No fallback to generic tables when an actor's effective descriptor is unavailable.
internal static class PartRules
{
    internal static MethodInfo? Lookup(string name) =>
        typeof(BGW_GameDB).GetMethod(name, new[] { typeof(int), typeof(AActor) });
    internal static readonly MethodInfo? Skill = Lookup("GetSkillSDesc");
    internal static readonly MethodInfo? Control = Lookup("GetPlayerSkillCtrlDesc");
    internal static object? Member(object? obj, string name) => obj?.GetType().GetProperty(name)?.GetValue(obj);
    internal static int? Flag(object obj, string name) => Member(obj, name) is Enum e ? Convert.ToInt32(e) : null;
    internal static object? Read(MethodInfo? method, int id, AActor actor)
    {
        var row = method?.Invoke(null, new object[] { id, actor });
        return Member(row, "ID") is int actual && id == actual ? row : null;
    }

    public static PartRange Attack(APawn pawn) => Attack(pawn, out _, out _, out _);

    // Range cues and automatic selection must use the same, currently executing cast.
    internal static PartRange Attack(APawn pawn, out object? skill, out StrikeKind strike, out bool casting)
    {
        skill = null;
        strike = StrikeKind.Unknown;
        var skills = BGU_DataUtil.GetReadOnlyData<BUC_SkillInstsData>(pawn);
        var state = BGU_DataUtil.GetReadOnlyData<BUC_UnitStateData>(pawn);
        casting = skills?.CurrentCastingSkillID > 0;
        if (state == null || skills == null || !casting ||
            !(state.HasState(EBGUUnitState.Attacking) || state.HasState(EBGUUnitState.AttackMoving) ||
              state.HasState(EBGUUnitState.AttackRotation))) return default;
        int id = skills.CurrentCastingSkillID;
        skill = Read(Skill, id, pawn);
        if (skill == null || Flag(skill, "DmgRangeType") is not (0 or 1)) return default;
        strike = WeakPointRules.Strike(Flag(skill, "SkillType"), Flag(skill, "IsComboSkill") == 1,
            Flag(skill, "SkillRotateType") == 1);
        if (strike == StrikeKind.Unknown) return default;
        var control = Read(Control, id, pawn);
        return Member(control, "AttackRange") is float range && Member(control, "AttackSelectZLimit") is float height
            ? new PartRange(id, range, height) : default;
    }
}
