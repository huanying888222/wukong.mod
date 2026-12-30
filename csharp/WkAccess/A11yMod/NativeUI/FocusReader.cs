using System.Text;
namespace WkAccess.Core.Interface;

internal static class FocusReader
{
    public static bool BagReady(bool list, bool configuring, bool aiming, int focusedId, int selectedId, int detailId)
        => list && !configuring && aiming && focusedId > 0 && focusedId == selectedId && focusedId == detailId;

    // Use the native sorted data, not the recycled subset of widgets or spacer cells.
    public static string Position<T>(IReadOnlyDictionary<string, string> labels, List<List<T>>? groups, object? row)
        where T : class
    {
        if (row == null || groups == null) return "";
        int count = 0, ordinal = 0;
        foreach (var group in groups)
        {
            if (group == null) return "";
            foreach (var item in group)
            {
                if (item == null) return "";
                count++;
                if (!ReferenceEquals(row, item)) continue;
                if (ordinal != 0) return "";
                ordinal = count;
            }
        }
        return ordinal == 0 ? "" : string.Format(labels["focus.position"], ordinal, count);
    }

    public static string Join(params string?[] parts) => JoinFields("\n", parts);

    public static string JoinFields(string separator, params string?[] parts)
    {
        var fields = new List<string>();
        foreach (var part in parts)
        {
            var clean = Plain(part);
            if (clean.Length != 0 && !fields.Contains(clean)) fields.Add(clean);
        }
        return string.Join(separator, fields);
    }

    // UE rich text uses <Style ...>text</>. Preserve numeric comparisons, signs and units.
    public static string Plain(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        string text = raw!.Trim();
        if (text.IndexOf('<') < 0) return text;
        var plain = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '<' && i + 1 < text.Length &&
                (text[i + 1] == '/' || text[i + 1] == '_' || char.IsLetter(text[i + 1])))
            {
                int end = text.IndexOf('>', i + 1);
                if (end >= 0) { i = end; continue; }
            }
            plain.Append(text[i]);
        }
        return plain.ToString().Trim();
    }
}
