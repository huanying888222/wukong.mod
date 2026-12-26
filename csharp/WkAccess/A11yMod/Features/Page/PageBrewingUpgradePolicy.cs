using UnrealEngine.UMG;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod.Features.Page;

/// <summary>
/// AD659 功能 02 / 03 的页面策略：BM 的 BrewingUpgradeReader 只给事实，这里决定
/// 是否追加、优先级、哪些材料名能播、槽位是否比较，以及最终整句怎么拼。
/// 不发声、不订阅、不定时；焦点态由 BUI_Button 焦点入口把返回值并入原有那一次播报，
/// 酒品槽位只在现有键盘 N / 手柄 Y 的详情出口里按需追加。
/// </summary>
internal static class PageBrewingUpgradePolicy
{
    /// <summary>功能 03：把简短升阶状态并入原有焦点文本（原有名称、品质、行列等原样保留）。</summary>
    public static string AppendUpgradeStatus(UUserWidget focusWidget, string originalText)
    {
        if (string.IsNullOrEmpty(originalText)) return originalText;
        try
        {
            var suffix = UpgradeSuffix(BrewingUpgradeReader.ReadUpgradeFacts(focusWidget));
            if (string.IsNullOrEmpty(suffix)) return originalText;
            return originalText + "，" + suffix;
        }
        catch { return originalText; }
    }

    /// <summary>功能 02：仅键盘 N / 手柄 Y 的详情文本传入这里，酒品升阶页按需追加槽位数。</summary>
    public static string AppendWineSlot(string originalDetail, BrewingWineSlotFacts? slots)
    {
        if (string.IsNullOrEmpty(originalDetail)) return originalDetail;
        try
        {
            var suffix = WineSlotSuffix(slots);
            if (string.IsNullOrEmpty(suffix)) return originalDetail;
            // 原有详情从不含这段；保持一词只出现一次，避免任何情况下重复。
            if (originalDetail.IndexOf("泡酒物槽位", StringComparison.Ordinal) >= 0) return originalDetail;
            return originalDetail + "。" + suffix;
        }
        catch { return originalDetail; }
    }

    /// <summary>
    /// 功能 03 的判定顺序（与协作版参考及真实游戏的 DetailActionType 语义核对后）：
    /// 配置无下一阶/游戏 MaxLevel（且无有效下一阶）→ 已满阶；游戏 StateLimit → 当前状态不可升阶；
    /// 下一阶有效且背包的实时检查明确允许 → 可升阶；
    /// 可确认的缺料 → 材料不足[，可见且游戏会显示名字的材料]；DetailActionType=CostNotEnough → 材料不足；
    /// 下一阶有效且背包明确不允许 → 材料不足；背包读不到但详情 LongPressAction → 可升阶；
    /// 其余（状态缺失、背包不可读、只有“没查到缺料”）→ 不追加，保留原播报。
    /// </summary>
    internal static string? UpgradeSuffix(BrewingUpgradeFacts? facts)
    {
        if (facts == null || facts.ItemId <= 0) return null;
        if (facts.Page != BrewingPageKind.HuluStrength && facts.Page != BrewingPageKind.WineStrength) return null;

        // 配置读不到不是“已满阶”：完全保持原播报。
        if (!facts.ConfigKnown) return null;
        if (facts.NextId < 0) return null;
        if (facts.NextId == 0) return "已满阶";

        var state = facts.DetailConfirmed ? facts.DetailAction : null;
        // 状态限制优先于任何材料/背包结论。
        if (state == "StateLimit") return "当前状态不可升阶";
        // 游戏明确说 MaxLevel 且配置没有可确认的下一阶 → 满阶。
        // 若配置确有下一阶，这个 MaxLevel 只能来自尚未刷新完的旧详情（或异常配置），不采信。
        if (state == "MaxLevel" && !facts.NextKnown) return "已满阶";

        // 背包的 CheckHuluCanUpgrade / CheckWineCanUpgrade 是按当前持有量实时算的；
        // DetailActionType / 材料行是详情异步刷新的。两者矛盾时（快速切格子的短暂窗口）
        // 以当前格子的实时背包结论为准：允许 → 可升阶；不允许 → 材料不足。
        // 只有 StateLimit 与（无下一阶时的）MaxLevel 具有更高优先级。
        if (facts.NextKnown && facts.BagCanUpgrade == true) return "可升阶";

        var missing = MissingMaterialNames(facts);
        if (missing.Count > 0) return "材料不足，" + string.Join("、", missing);
        if (state == "CostNotEnough") return "材料不足";
        if (facts.NextKnown && facts.BagCanUpgrade == false) return "材料不足";

        if (facts.NextKnown)
        {
            // 背包读不到，但已核对属于当前物品的详情明确给出可执行的长按升阶动作。
            if (state == "LongPressAction") return "可升阶";
        }
        return null;
    }

    /// <summary>
    /// 可播报的缺少材料名（只返回名字，绝不带需求数/持有数/缺口数）。
    /// 证据门槛：详情身份已核对；当前配置已读到；全部可见材料行与当前配置的 (Id, Num) 一致；
    /// 背包对象可读（不把读不到当持有 0）；该行当前可见（CanVisable）；
    /// 物品 ID、需求数有效；名字解析成功；并且游戏 UI 本身会显示这个名字
    /// （按 VICostItem 的显示条件读取名称），当前持有数可确认。
    /// </summary>
    internal static List<string> MissingMaterialNames(BrewingUpgradeFacts facts)
    {
        var names = new List<string>();
        if (!facts.DetailConfirmed || !facts.ConfigKnown || !facts.CostsMatchConfig || !facts.BagReadable)
            return names;

        foreach (var cost in facts.Costs)
        {
            if (!cost.CanVisable || cost.ItemId <= 0 || cost.CostNum <= 0) continue;
            if (string.IsNullOrWhiteSpace(cost.Name)) continue;
            if (!cost.OwnNum.HasValue || cost.OwnNum.Value < 0) continue;
            // 持有数和足够标志相互矛盾时，行仍在更新，不点名。
            if (cost.OwnNum.Value >= cost.CostNum || cost.IsEnough == true) continue;

            var name = cost.Name!;
            if (!names.Contains(name, StringComparer.Ordinal)) names.Add(name);
        }
        return names;
    }

    /// <summary>
    /// 功能 02 的槽位文案：当前可信 → “泡酒物槽位N”；只下一阶可信 → “升阶后泡酒物槽位N”；
    /// 两者都有且不同 → “泡酒物槽位N，升阶后M”；相同 → 只说一次当前值；都不可信 → 不追加。
    /// </summary>
    internal static string? WineSlotSuffix(BrewingWineSlotFacts? facts)
    {
        if (facts == null || facts.Page != BrewingPageKind.WineStrength) return null;
        var now = facts.CurrentCount;
        var next = facts.NextCount;
        if (!now.HasValue && !next.HasValue) return null;

        var text = now.HasValue ? "泡酒物槽位" + now.Value : "";
        if (next.HasValue && next.Value != now)
        {
            text += now.HasValue
                ? "，升阶后" + next.Value
                : "升阶后泡酒物槽位" + next.Value;
        }
        return text.Length == 0 ? null : text;
    }
}
