namespace WkAccess.A11yMod.NativeUI;

/// <summary>Text from the current native row only. An absent row is never evidence of a free slot.</summary>
internal sealed class StartPageText
{
    public string Label { get; }
    public string Details { get; }

    public StartPageText(string label, string? details = null)
    {
        Label = FocusReader.Plain(label);
        Details = FocusReader.Plain(details);
    }

    public static StartPageText? Menu(IReadOnlyDictionary<string, string> text, string name,
        bool disabled, bool resume, bool regionVisible, string region, string place)
    {
        if (FocusReader.Plain(name).Length == 0) return null;
        string location = resume && !disabled && regionVisible ? FocusReader.Join(region, place) : "";
        return new StartPageText(FocusReader.Join(name, disabled ? text["start.disabled"] : null, location), location);
    }

    public static StartPageText? Archive(IReadOnlyDictionary<string, string> text, int selectedId, int rowId,
        bool disabled, bool overwrite, string warning, string place, string level, string cycle,
        string duration, string date, string time)
    {
        if (rowId <= 0 || selectedId != rowId) return null;
        string Format(string key, string value)
        {
            string plain = FocusReader.Plain(value);
            return plain.Length == 0 ? "" : string.Format(text[key], plain);
        }
        string? alert = overwrite
            ? (FocusReader.Plain(warning).Length > 0 ? warning : text["start.overwrite"])
            : null;
        string label = FocusReader.Join(alert, string.Format(text["start.archive"], rowId),
            disabled ? text["start.disabled"] : null, place, Format("start.level", level));
        string saved = Format("start.saved", FocusReader.Join(date, time).Replace('\n', ' '));
        string extra = FocusReader.Join(cycle, Format("start.duration", duration), saved);
        return new StartPageText(label, extra.Length > 0 ? FocusReader.Join(label, extra) : null);
    }
}
