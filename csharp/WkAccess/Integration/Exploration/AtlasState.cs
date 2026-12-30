using System;
using System.Collections.Generic;
using WkAccess.Core.Interface;
using WkAccess.Core.Speech;

namespace WkAccess.Core.Exploration;

public enum AtlasSymbol { Player, Npc, Shrine, Pin, Other }
public enum AtlasMode { Browse, PlacePin, BrowsePins }

public sealed class AtlasMarker
{
    public AtlasSymbol Symbol { get; }
    public int Id { get; }
    public string Name { get; }
    public TravelPoint? Shrine { get; }

    public AtlasMarker(AtlasSymbol symbol, int id, bool hasDescription, string? name, TravelPoint? point = null)
    {
        Symbol = symbol;
        Id = id;
        Name = hasDescription ? FocusReader.Plain(name) : "";
        if (symbol == AtlasSymbol.Shrine && id > 0 && point?.Id == id && point.MapId > 0 &&
            Name.Length != 0 && point.Name == Name) Shrine = point;
    }
}

public sealed class AtlasFrame
{
    public int Sprite { get; }
    public string Name { get; }
    public string PlayerArea { get; }
    public string CursorArea { get; }
    public AtlasMarker? Marker { get; }
    public AtlasMode Mode { get; }
    public int Index { get; }
    internal HashSet<int>? Pins { get; }
    internal bool HasPinPosition { get; }

    public AtlasFrame(int sprite, string? name, string? playerArea, string? cursorArea, bool disclosed,
        AtlasMarker? marker = null, AtlasMode mode = AtlasMode.Browse, int index = -1,
        IReadOnlyList<int>? pins = null, IReadOnlyList<int>? displayedPins = null)
    {
        Sprite = sprite;
        Name = FocusReader.Plain(name);
        PlayerArea = FocusReader.Plain(playerArea);
        CursorArea = disclosed ? FocusReader.Plain(cursorArea) : "";
        Marker = mode == AtlasMode.PlacePin ? null : marker;
        Mode = mode;
        Index = index;
        if (pins == null) return;
        var unique = new HashSet<int>();
        foreach (int id in pins)
            if (id < 0 || id == 9999999 || !unique.Add(id)) return;
        // The saved set confirms edits. FocusPinIdx indexes the native display list, whose
        // order can differ. Repeated or missing symbols cannot establish a complete frame.
        var order = displayedPins ?? pins;
        if (order.Count != unique.Count || !unique.SetEquals(order)) return;
        Pins = unique;
        HasPinPosition = index >= 0 && index < order.Count &&
            Marker is { Symbol: AtlasSymbol.Pin } pin && order[index] == pin.Id;
    }
}

/// <summary>The map cursor and a committed walking request have independent lifetimes.</summary>
public sealed class AtlasState
{
    private const string Source = "atlas";
    private readonly IReadOnlyDictionary<string, string> _labels;
    private readonly Func<Action<RouteOutput>, bool> _post;
    private AtlasFrame? _frame;
    private string Separator => _labels["speech.fieldSeparator"];
    private string Word(string key, params object[] args) => string.Format(_labels["atlas." + key], args);

    public AtlasState(IReadOnlyDictionary<string, string> labels, Func<Action<RouteOutput>, bool> post)
        => (_labels, _post) = (labels, post);

    private string Cursor(AtlasFrame frame) =>
        frame.CursorArea.Length > 0 ? Word("cursor", frame.CursorArea) : Word("unknown");

    private void AppendSelection(List<string> lines, AtlasFrame frame)
    {
        if (frame.Marker is { } marker)
        {
            string group = marker.Symbol switch
            {
                AtlasSymbol.Player => "playerMarker", AtlasSymbol.Npc => "npc", AtlasSymbol.Shrine => "shrine",
                AtlasSymbol.Pin => "pin", _ => "other"
            };
            if (marker.Symbol != AtlasSymbol.Pin || frame.Mode != AtlasMode.BrowsePins) lines.Add(Word(group));
            if (marker.Shrine is { } point)
            {
                if (point.MapName.Length > 0 && point.MapName != frame.Name) lines.Add(point.MapName);
                if (point.AreaName.Length > 0 && point.AreaName != frame.CursorArea) lines.Add(point.AreaName);
            }
            if (marker.Name.Length > 0) lines.Add(marker.Name);
        }
        if (frame.Mode == AtlasMode.PlacePin)
        {
            lines.Add(Word("place"));
            if (frame.Index >= 0) lines.Add(Word("type", frame.Index + 1));
        }
        else if (frame.Mode == AtlasMode.BrowsePins)
        {
            lines.Add(Word("browse"));
            if (frame.Pins != null && frame.HasPinPosition)
                lines.Add(Word("position", frame.Index + 1, frame.Pins.Count));
        }
    }

    public string Describe(AtlasFrame frame)
    {
        var lines = new List<string>();
        if (frame.Name.Length > 0) lines.Add(frame.Name);
        if (frame.PlayerArea.Length > 0) lines.Add(Word("player", frame.PlayerArea));
        lines.Add(Cursor(frame));
        AppendSelection(lines, frame);
        if (frame.Pins != null && frame.Mode != AtlasMode.BrowsePins) lines.Add(Word("count", frame.Pins.Count));
        return string.Join(Separator, lines);
    }

    private bool Say(string text) => _post(session =>
    {
        if (!session.Menu.IsOpen) session.Queue.Enqueue(SpeechPriority.Action, Source, text);
    });

    public bool Update(AtlasFrame current, bool repeat = false)
    {
        var previous = _frame;
        _frame = current;
        if (repeat) return Say(Describe(current));
        // MapAtlasAnnouncer owns map open, sheet changes and lock state. A new
        // sheet supplies only the baseline for subsequent cursor and pin changes.
        if (previous == null || previous.Sprite != current.Sprite) return false;
        var lines = new List<string>();
        if (previous.Pins is { } before && current.Pins is { } after)
        {
            if (after.Count == before.Count + 1 && before.IsSubsetOf(after)) lines.Add(Word("added"));
            if (after.Count == before.Count - 1 && after.IsSubsetOf(before)) lines.Add(Word("removed"));
        }
        if (previous.PlayerArea != current.PlayerArea && current.PlayerArea.Length > 0)
            lines.Add(Word("player", current.PlayerArea));
        bool modeChanged = previous.Mode != current.Mode;
        if (modeChanged && current.Mode == AtlasMode.Browse) lines.Add(Word("normal"));
        if (previous.CursorArea != current.CursorArea ||
            (previous.Marker != null && current.Marker == null && current.Mode == AtlasMode.Browse))
            lines.Add(Cursor(current));
        if (modeChanged || previous.Marker?.Id != current.Marker?.Id ||
            previous.Marker?.Symbol != current.Marker?.Symbol || previous.Marker?.Name != current.Marker?.Name ||
            previous.Index != current.Index || previous.HasPinPosition != current.HasPinPosition ||
            current.Mode == AtlasMode.BrowsePins && previous.Pins?.Count != current.Pins?.Count)
            AppendSelection(lines, current);
        return lines.Count > 0 && Say(string.Join(Separator, lines));
    }

    public bool Navigate(AtlasFrame frame, StationCommands? commands, object? visit)
    {
        _frame = frame;
        if (frame.Marker == null) return Say(Word("noTarget"));
        if (frame.Marker.Symbol != AtlasSymbol.Shrine) return Say(Word("flat"));
        if (frame.Marker.Shrine is not { } point || commands == null) return Say(Word("unavailable"));
        var marker = new StoryStation("atlas:" + point.Id, 0, "", point.MapId, point.Id, point.Name, "");
        var request = new StoryRequest(StoryOperation.Walk, marker);
        return Say(commands.Post(visit, request) ? Word("request", point.Name) : Word("unavailable"));
    }

    public void Clear()
    {
        if (_frame == null) return;
        _frame = null;
        _post(session => session.Queue.Cancel(Source));
    }
}
