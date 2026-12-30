using System.Globalization;

namespace WkAccess.A11yMod.NativeUI;

internal enum BagUse { Unknown, Available, Indirect, Disabled, Locked, Empty, ShortcutOnly }

/// <summary>Plain fields from one verified bag entry. Browsing never queries item use.</summary>
internal static class BagPageText
{
    public static bool MatchesTab(int working, int selected, int item) =>
        working > 0 && working == selected && working == item;

    // A zero-count shortcut remains a real entry. It is not an empty grid cell.
    public static BagUse Restriction(int? count, bool disabled, bool locked) =>
        count == 0 ? BagUse.Empty : disabled ? BagUse.Disabled : locked ? BagUse.Locked : BagUse.Unknown;

    public static string Details(IReadOnlyDictionary<string, string> labels, string? tier, string? tab,
        string? itemType, BagUse use, string? reason, string? carryLimit, string? stored, string? effect, string? story)
    {
        string Number(string key, string? text, int minimum) =>
            int.TryParse(FocusReader.Plain(text), NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int number) &&
            number >= minimum ? string.Format(labels[key], number) : "";

        string native = FocusReader.Plain(reason);
        string status = use switch
        {
            BagUse.Available => labels["bag.canUse"],
            BagUse.Indirect => labels["bag.indirect"],
            BagUse.Disabled => native.Length == 0 ? labels["bag.disabled"] : native,
            BagUse.Locked => labels["bag.locked"],
            BagUse.Empty => labels["bag.empty"],
            BagUse.ShortcutOnly => labels["bag.shortcutOnly"],
            _ => ""
        };
        return FocusReader.Join(tier, tab, itemType, status,
            use is BagUse.Locked or BagUse.ShortcutOnly or BagUse.Indirect ? native : null,
            Number("bag.limit", carryLimit, 1), Number("bag.stored", stored, 0), effect, story);
    }
}
