using static WkAccess.A11yMod.NativeUI.StartupWidgets;
using System.Collections;
using System.Reflection;
using ArchiveB1;
using ResB1;

namespace WkAccess.A11yMod.NativeUI;

internal sealed class CharacterTalentChanges
{
    private readonly CharacterChange _kind;
    private readonly CharacterChanges? _changes;
    private static readonly MethodInfo? TalentDisplay = typeof(BGW_GameDB).GetMethod("GetTalentDisplayDesc", new[] { typeof(int) });

    public CharacterTalentChanges(RoleDataCS role, OPReason cause)
    {
        _kind = cause switch
        {
            OPReason.UnlockTalent or OPReason.TalentLevelUp => CharacterChange.Talent,
            OPReason.RebuildTalent => CharacterChange.Refund,
            OPReason.LearnSpell => CharacterChange.Spell,
            OPReason.ActiveLegacyTalent => CharacterChange.Legacy,
            OPReason.RebuildLegacyTalent => CharacterChange.ResetLegacy,
            _ => CharacterChange.None
        };
        if (Snapshot(role) is { } before) _changes = new CharacterChanges(_kind, before);
    }

    private Dictionary<int, int>? Snapshot(RoleDataCS role)
    {
        if (_kind == CharacterChange.None) return null;
        var values = new Dictionary<int, int>();
        if (role.Actor?.Progress is not { } progress) return null;
        switch (_kind)
        {
            case CharacterChange.Talent:
            case CharacterChange.Refund:
                foreach (var talent in progress.TalenList) values[talent.Id] = talent.Level;
                break;
            case CharacterChange.Spell:
                foreach (var id in progress.SpellList) values[id] = 1;
                break;
            case CharacterChange.Legacy:
            case CharacterChange.ResetLegacy:
                foreach (var legacy in progress.LegacyList)
                    foreach (var talent in legacy.TalentList) values[talent.TalentId] = talent.IsActive ? 1 : 0;
                break;
        }
        return values;
    }

    internal static string? TalentName(int id, int level)
    {
        var display = TalentDisplay?.Invoke(null, new object[] { id });
        if (Value(display, "DisplayCfg") is not IEnumerable list) return null;
        foreach (var item in list)
            if (Value(item, "Level") is int index && index == level)
                return Word(Value(item, "Name") as string);
        return null;
    }

    private string? Title(int id, int level)
    {
        if (_kind == CharacterChange.Spell) return Word(GameDBRuntime.GetSpellDesc(id)?.Name);
        if (_kind is CharacterChange.Talent or CharacterChange.Refund)
        {
            var talent = GameDBRuntime.GetTalentSDesc(id);
            if (talent == null || (int)talent.IsHide != 0) return null;
        }
        return TalentName(id, level);
    }

    internal void Append(RoleDataCS role, List<string> result)
    {
        if (_changes != null && Snapshot(role) is { } after) _changes.Append(after, Title, result);
    }
}
