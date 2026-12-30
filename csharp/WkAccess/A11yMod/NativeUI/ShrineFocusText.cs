using System.Globalization;

namespace WkAccess.Core.Exploration;

internal static class ShrineFocusText
{
    public static int PointId(string? key)
    {
        const string prefix = "RebirthPoint_";
        return key != null && key.StartsWith(prefix, StringComparison.Ordinal) &&
            int.TryParse(key.Substring(prefix.Length), NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int id) &&
            id > 0 ? id : 0;
    }

    public static int? Icons(string? marker, bool imageVisible)
    {
        if (marker is "None" or "Unusable") return 0;
        if (!imageVisible) return null;
        return marker switch { "NPC_1" => 1, "NPC_2" => 2, "NPC_3" => 3, "NPC_4" => 4, _ => null };
    }

    public static string Label(IReadOnlyDictionary<string, string> text, string name, bool locked,
        bool disabled, bool current)
    {
        string status = locked ? text["shrine.locked"] : disabled ?
            text["shrine.disabled"] : "";
        return FocusReader.Join(name, current ? text["shrine.current"] : "", status);
    }

    public static string Details(IReadOnlyDictionary<string, string> text, string location, string selected,
        bool destination, int? icons, string tips)
    {
        string position = string.IsNullOrWhiteSpace(location) ? text["shrine.here.unknown"] :
            string.Format(text["shrine.here"], location);
        string npc = !destination ? "" : icons switch
        {
            0 => text["shrine.npc.none"],
            >= 1 and <= 4 => string.Format(text["shrine.npc"], icons),
            _ => text["shrine.npc.unknown"]
        };
        return FocusReader.Join(position, string.Format(text["shrine.selected"], selected), npc, tips);
    }
}
