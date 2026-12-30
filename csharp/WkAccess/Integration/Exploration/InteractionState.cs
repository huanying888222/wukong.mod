using System;
using System.Collections.Generic;
using WkAccess.Core.Interface;

namespace WkAccess.Core.Exploration;

/// <summary>The native target and the current attempt both have to match an incoming result.</summary>
public sealed class InteractionState
{
    private readonly IReadOnlyDictionary<string, string> _text;
    private readonly Action<string?> _speak;
    private readonly Action<string> _confirmed;
    private string _label = "";
    private int? _remaining;
    private bool _timed, _ended, _resolved, _started;
    public NearbyId? Current { get; private set; }
    public bool Holding { get; private set; }
    public long Attempt { get; private set; }

    public InteractionState(IReadOnlyDictionary<string, string> text, Action<string?> speak,
        Action<string>? confirmed = null) =>
        (_text, _speak, _confirmed) = (text, speak, confirmed ?? speak);

    public void Show(NearbyId id, string name, string action, bool available, string requirement,
        double holdSeconds, bool limited = false, bool announceSelection = true)
    {
        if (string.IsNullOrWhiteSpace(name)) { Clear(); return; }
        string label = FocusReader.Join(name, action,
            holdSeconds > 0 && !double.IsInfinity(holdSeconds) ? string.Format(_text["interaction.hold"], holdSeconds) : "",
            limited ? null : _text[available ? "interaction.available" : "interaction.unavailable"], requirement);
        bool changed = Current != id;
        if (changed)
        {
            Clear();
            Current = id;
            _timed = limited;
        }
        if (label == _label) return;
        _label = label;
        if (!Holding && (!changed || announceSelection)) _speak(label);
    }

    public long? Begin(NearbyId id, bool hold)
    {
        if (Current != id || Holding) return null;
        ++Attempt;
        _remaining = null;
        _resolved = _ended = false;
        _started = true;
        Holding = hold;
        if (hold) _speak(_text["interaction.holding"]);
        return Attempt;
    }

    private bool Matches(NearbyId id, long attempt) => Current == id && Attempt == attempt && _started && !_resolved;

    public void Remaining(NearbyId id, long attempt, double seconds)
    {
        if (!Matches(id, attempt) || _ended || (!_timed && !Holding) || double.IsNaN(seconds) ||
            seconds < 0 || seconds > int.MaxValue) return;
        int left = (int)Math.Ceiling(seconds);
        if (_remaining.HasValue && left >= _remaining.Value) return;
        _remaining = left;
        if (left == 0)
        {
            if (!_timed) return; // A hold still needs the game's input-end event.
            Holding = false;
            _ended = true;
            _speak(_text["interaction.timeout"]);
        }
        else _speak(string.Format(_text["interaction.time"], left));
    }

    public void End(NearbyId id, long attempt, bool interrupted)
    {
        if (!Matches(id, attempt) || _ended) return;
        _ended = true;
        _resolved = interrupted;
        if (Holding) _speak(_text[interrupted ? "interaction.interrupted" : "interaction.ended"]);
        Holding = false;
    }

    public void Result(NearbyId id, long attempt, bool success, string? reason = null)
    {
        if (!Matches(id, attempt)) return;
        Holding = false;
        _resolved = true;
        _confirmed(FocusReader.Join(_text[success ? "interaction.success" : "interaction.failed"], reason));
    }

    public void Clear()
    {
        if (!Current.HasValue) return;
        ++Attempt;
        Current = null;
        _remaining = null;
        _timed = Holding = _resolved = _ended = _started = false;
        _label = "";
        _speak(null);
    }
}
