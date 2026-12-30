using b1.Localization;

namespace WkAccess;

// These factories return a new native FText. Convert or copy it synchronously
// on its caller's thread, including cleanup if conversion or SetText throws.
// Do not accept existing FText instances from game data stores or events.
internal static class OwnedGameText
{
    internal static string Localize(string key, bool removeRich = false)
    {
        using var value = removeRich ? GSLocalization.ToFTextRemoveRich(key) : GSLocalization.ToFText(key, false);
        return value?.ToString() ?? "";
    }

    internal static string UiWord(EUIWordID id)
    {
        using var value = GSB1UIUtil.GetUIWordDescFText(id);
        return value?.ToString() ?? "";
    }

    internal static void SetCaption(UTextBlock target, string caption)
    {
        using var value = FText.FromString(caption);
        target.SetText(value);
    }
}
