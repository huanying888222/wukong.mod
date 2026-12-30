using static WkAccess.A11yMod.NativeUI.StartupWidgets;
using ArchiveB1;
using ResB1;

namespace WkAccess.A11yMod.NativeUI;

/// <summary>Participate in the single confirmed InventoryChanges operation.</summary>
internal sealed class ServiceChanges
{
    private readonly OPReason _cause;
    private readonly ServiceUpgrades? _changes;
    private readonly string? _operation;

    public ServiceChanges(RoleDataCS role, OPReason cause)
    {
        _cause = cause;
        _operation = cause switch
        {
            OPReason.ArmorUpgrade => "armor",
            OPReason.HuluUpgrade => "hulu",
            OPReason.WineUpgrade => "wine",
            OPReason.SoulSkillUpgrade => "soul",
            _ => null
        };
        if (_operation == null || role.Bag == null) return;
        _changes = new ServiceUpgrades();
        foreach (var pair in Instances(role.Bag)) _changes.Before(pair.Uid, pair.Id);
    }

    private IEnumerable<(ulong Uid, int Id)> Instances(RoleBag bag)
    {
        if (_cause == OPReason.SoulSkillUpgrade)
        {
            foreach (var item in bag.SoulSkillList) yield return (item.Uid, item.SoulSkillId);
        }
        else if (_cause == OPReason.WineUpgrade)
        {
            foreach (var item in bag.WineList) yield return (item.Uid, item.WineId);
        }
        else
        {
            foreach (var item in bag.EquipList) yield return (item.Uid, item.EquipId);
        }
    }

    public void Append(RoleDataCS role, List<string> result, IReadOnlyDictionary<string, string> text)
    {
        if (_changes == null || _operation == null || role.Bag == null) return;
        foreach (var pair in Instances(role.Bag))
        {
            var line = _changes.After(pair.Uid, pair.Id, _operation,
                id => Word(GameDBRuntime.GetItemDesc(id)?.Name), text);
            if (line == null) continue;
            result.Add(line);
        }
    }
}
