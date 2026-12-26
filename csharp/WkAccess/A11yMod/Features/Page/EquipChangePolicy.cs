using WkAccess.BM.UI;

namespace WkAccess.A11yMod.Features.Page;

/// <summary>AD659 05 的一次完整档位变化集合；最终合句未定时也不丢项。</summary>
internal sealed class EquipSuitChangeNotice
{
    internal EquipSuitChangeNotice(IReadOnlyList<EquipSuitTier> added, IReadOnlyList<EquipSuitTier> lost)
    {
        Added = added;
        Lost = lost;
    }

    internal IReadOnlyList<EquipSuitTier> Added { get; }
    internal IReadOnlyList<EquipSuitTier> Lost { get; }
    internal bool IsEmpty => Added.Count == 0 && Lost.Count == 0;
}

/// <summary>
/// AD659 05/06 的策略层：只决定拼句和是否追加，不读控件、不订阅、不发声、不定时。
/// 05 在受理成功应答的同一游戏线程上比较前后两次实际生效的档位集合。
/// 06 只在标准披挂更换列表的有效条目后追加“已装备/未装备”；状态不明时原样保留。
/// </summary>
internal static class EquipChangePolicy
{
    internal const string EquippedText = "已装备";
    internal const string NotEquippedText = "未装备";

    /// <summary>AD659 06：标准披挂二级更换列表的名称后同句合读。</summary>
    internal static string AppendFocusStatus(object? dataStore, int itemId, string originalText)
    {
        if (string.IsNullOrEmpty(originalText)) return originalText;
        try
        {
            var state = EquipChangeReader.ReadReplacementEntryStatus(dataStore, itemId);
            return AppendStatus(originalText, state);
        }
        catch { return originalText; }
    }

    /// <summary>
    /// AD659 06 只在角色武器更换的 ScrollList 合读穿戴状态；
    /// 兵器铸造、武器树、UID 不可信/读不到时原样退回传入的名称，不改任何铸造提示。
    /// </summary>
    internal static string AppendWeaponSwitchStatus(object? page, int itemId, string originalText)
    {
        if (string.IsNullOrEmpty(originalText)) return originalText;
        try
        {
            if (!EquipChangeReader.TryReadWeaponSwitchStatus(page, itemId, out bool equipped)) return originalText;
            return AppendStatus(originalText, equipped ? EquipFocusState.Equipped : EquipFocusState.NotEquipped);
        }
        catch { return originalText; }
    }

    static string AppendStatus(string originalText, EquipFocusState state)
    {
        if (string.IsNullOrEmpty(originalText) || state == EquipFocusState.Unknown) return originalText;
        var suffix = state == EquipFocusState.Equipped ? EquippedText : NotEquippedText;
        // 已有同款尾缀时不再叠一遍；正常名称不会含这个尾缀。
        if (originalText.EndsWith("，" + suffix, StringComparison.Ordinal)) return originalText;
        return originalText + "，" + suffix;
    }

    /// <summary>
    /// 对比前后实际生效的档位集合。只报越过/跌破门槛的档位；计数变化但档位集合不变时无变化。
    /// 套装 ID + TriggerNum 才是一个档位，套装名仅用于播报，配置不同档位数由数据决定。
    /// </summary>
    internal static EquipSuitChangeNotice DiffSuitTiers(
        IReadOnlyList<EquipSuitTier> before, IReadOnlyList<EquipSuitTier> after)
    {
        var added = new List<EquipSuitTier>();
        foreach (var tier in after)
        {
            bool present = false;
            foreach (var old in before)
                if (old.Equals(tier)) { present = true; break; }
            if (!present) added.Add(tier);
        }
        var lost = new List<EquipSuitTier>();
        foreach (var tier in before)
        {
            bool present = false;
            foreach (var now in after)
                if (now.Equals(tier)) { present = true; break; }
            if (!present) lost.Add(tier);
        }
        added.Sort(CompareTier);
        lost.Sort(CompareTier);
        return new EquipSuitChangeNotice(added, lost);
    }

    static int CompareTier(EquipSuitTier a, EquipSuitTier b)
        => a.SuitId != b.SuitId ? a.SuitId.CompareTo(b.SuitId) : a.Required.CompareTo(b.Required);

    /// <summary>
    /// 【暂定】单项措辞沿用玩家已确认的“触发/失去 + 套装名 + N件套效果”，不念效果正文。
    /// 同时变化多档的最终合句和顺序尚未由玩家拍板：这里只给一个不丢项的候选：
    /// 先新增、后失去；两组内按套装配置 ID、再按件数升序；每项都带动作与套装名，用分号连成
    /// 同一次 OnAnnounce / 一次 Speak。不得把它当作已定稿；若玩家以后选择别的顺序/句式，
    /// 只需改本方法，DiffSuitTiers 的完整 Added/Lost 集合不变。
    /// </summary>
    internal static string ComposeSuitNotice(EquipSuitChangeNotice notice)
    {
        if (notice.IsEmpty) return string.Empty;
        var parts = new List<string>();
        foreach (var tier in notice.Added)
            parts.Add("触发" + tier.SuitName + tier.Required + "件套效果");
        foreach (var tier in notice.Lost)
            parts.Add("失去" + tier.SuitName + tier.Required + "件套效果");
        return string.Join("；", parts);
    }
}
