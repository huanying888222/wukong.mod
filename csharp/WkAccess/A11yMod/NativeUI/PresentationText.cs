namespace WkAccess.A11yMod.NativeUI;

internal sealed class PresentationText
{
    private readonly IReadOnlyDictionary<string, string> _text;
    public PresentationText(IReadOnlyDictionary<string, string> text) => _text = text;
    private string Word(string key) => _text["presentation." + key];

    public string Replay(int rowId, int focusId, bool opened, string? chapter, string? chapterName, string? film) =>
        opened && rowId > 0 && rowId == focusId ? FocusReader.Join(chapter, chapterName, film) : "";

    public string Sound(int index, int count, string? name, int selected, string state, string? control = null)
    {
        if (index < 0 || index >= count || string.IsNullOrWhiteSpace(name)) return "";
        string? status = index == selected ? state switch
        {
            "Playing" => Word("playing"),
            "Pause" => Word("pause"),
            "Init" => Word("selected"),
            _ => null
        } : null;
        return FocusReader.Join(control, name, status);
    }

    public string Control(string? control) => control switch
    {
        "Previous" => Word("previous"),
        "Next" => Word("next"),
        "Toggle" => Word("toggle"),
        "Progress" => Word("progress"),
        "Volume" => Word("volume"),
        "Random" => Word("random"),
        "Sequential" => Word("sequential"),
        "Single" => Word("single"),
        _ => ""
    };

    public string Export(string state, bool busy, string? button)
    {
        if (busy != (state is "Exporting" or "Stopping")) return "";
        string? label = state switch
        {
            "Start" => Word("prepare"),
            "Exporting" => Word("exporting"),
            "Success" => Word("success"),
            "Failed" => Word("failed"),
            "Stopping" => Word("stopping"),
            "NoSpace" => Word("noSpace"),
            _ => null
        };
        return label == null ? "" : FocusReader.Join(label, button);
    }

    public string Tab(string tab) => tab switch
    {
        "Camera" => Word("camera"),
        "Dof" => Word("dof"),
        "Photo" => Word("photo"),
        "Display" => Word("display"),
        "Frame" => Word("frame"),
        "Setting" => Word("setting"),
        _ => ""
    };

    public string Photo(string tab, bool shown, string? name, string? value, bool? available)
    {
        string category = Tab(tab);
        if (!shown || category.Length == 0 || string.IsNullOrWhiteSpace(name)) return "";
        return FocusReader.Join(category, name, value, available.HasValue ?
            _text[available.Value ? "startup.available" : "startup.unavailable"] : null);
    }
}
