using WkAccess.BM.UI;

namespace WkAccess.A11yMod.Features.Page;

/// <summary>
/// AD659 功能 16 的判定与拼句（A11yMod 层）。输入是 CraftFocus 刚读出的当前候选件事实，
/// 输出最多一种短状态；本类不读游戏对象、不发声、不订阅、不延时。
///
/// <para>优先级：身份未核实 → 不追加；未解锁 → 只报“未解锁”；游戏明确可操作 →
/// “可强化”/“可铸造”；能确认的缺料名列名；游戏只说 CostNotEnough 但列不出可信名字 →
/// 只说“缺少材料”；其余保持原名。</para>
///
/// <para>缺料证据门槛：材料行当前可见、物品编号/需求数有效、持有数可确认且确实小于需求，
/// 同时游戏没有把它标为 IsEnough。名字解析不了、持有数读不到、材料行已隐藏或在游戏中
/// 连名字都显示为未知时，绝不猜名字。只按原列表顺序去重名称，不带数量或差额。</para>
/// </summary>
internal static class CraftFocusPolicy
{
    /// <summary>把短状态合入原有的一次焦点朗读文本；没有可信状态时返回原文。</summary>
    public static string AppendStatus(string originalText, CraftFocusFacts? facts)
    {
        if (string.IsNullOrEmpty(originalText)) return originalText;
        var suffix = Suffix(facts);
        return string.IsNullOrEmpty(suffix) ? originalText : originalText + "，" + suffix;
    }

    /// <summary>当前候选件状态，最多一个；null 表示保持原播报不加状态。</summary>
    public static string? Suffix(CraftFocusFacts? facts)
    {
        if (facts == null || !facts.IdentityConfirmed || facts.CandidateId <= 0) return null;
        if (facts.Page != CraftFocusPageKind.WeaponForge && facts.Page != CraftFocusPageKind.ArmorForge
            && facts.Page != CraftFocusPageKind.EquipEnhance) return null;
        // 解锁字段缺失时既不能说未解锁，也不能越过它断言可操作。
        if (!facts.IsUnlock.HasValue) return null;
        if (facts.IsUnlock.Value == false) return "未解锁";

        if (facts.Page == CraftFocusPageKind.EquipEnhance)
        {
            // 游戏“可长按”状态 + 当前装备编号的实时可强化检查都为真才说；任一读不到都不猜。
            if (facts.Action == "LongPressAction" && facts.CanEnhance == true) return "可强化";
        }
        else
        {
            // 已解锁且游戏当前详情给出实际可执行的长按铸造动作。纯更换页不会走到这里。
            if (facts.Action == "LongPressAction") return "可铸造";
        }

        // 已拥有、满级、前置不足等动作可能仍带复用的材料行。
        if (facts.Action != "CostNotEnough") return null;
        var missing = MissingMaterialNames(facts);
        if (missing.Count > 0) return "缺少" + string.Join("，", missing);
        return "缺少材料";
    }

    /// <summary>能确认缺少且游戏会显示名称的材料名；按 CostItemList→KeyCostItemList 原顺序去重。</summary>
    internal static List<string> MissingMaterialNames(CraftFocusFacts facts)
    {
        var names = new List<string>();
        if (!facts.IdentityConfirmed || facts.IsUnlock != true) return names;
        foreach (var row in facts.Costs)
        {
            if (row == null || !row.Visible) continue;
            if (row.ItemId <= 0 || row.CostNum <= 0) continue;
            if (!row.OwnNum.HasValue || row.OwnNum.Value < 0) continue;
            // 游戏自己的足够标志为真，或数值上已经够：都不是缺料。
            if (row.IsEnough == true || row.OwnNum.Value >= row.CostNum) continue;
            if (string.IsNullOrWhiteSpace(row.Name)) continue;

            // 灵蕴等货币按固定名显示；普通材料若游戏选择隐藏未知材料名且玩家并未持有，
            // 实际界面不会给出可读的真名，不能从外泄的 ItemId 反推。
            if (row.ItemId != 1002)
            {
                bool nameShown = row.ShowUnknown == true || row.OwnNum.Value > 0;
                if (!nameShown) continue;
            }
            var name = row.Name!;
            if (!names.Contains(name, StringComparer.Ordinal)) names.Add(name);
        }
        return names;
    }
}
