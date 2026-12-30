using System;
using System.Collections.Generic;
using WkAccess.Core.Navigation;
using WkAccess.Core.Speech;

namespace WkAccess.Core.Exploration;

public enum AheadKind { Unknown, Sampled, Drop, MissingSupport }

// A missed trace is not proof of a drop. A hit is measured from the last supported
// sample, so walking down a staircase does not accumulate a fictitious cliff height.
public readonly struct AheadReading
{
    public AheadKind Kind { get; }
    public WorldPoint Edge { get; }
    public double Range { get; }
    public double Depth { get; }
    public double Rise { get; }

    private AheadReading(AheadKind kind, WorldPoint edge, double range, double depth, double rise = 0) =>
        (Kind, Edge, Range, Depth, Rise) = (kind, edge, range, depth, rise);

    public static AheadReading Sampled(double range) => range > 0 && WorldPoint.Finite(range)
        ? new AheadReading(AheadKind.Sampled, default, range, 0) : default;

    public static AheadReading Profile(double range, double rise, double tolerance)
    {
        if (!WorldPoint.Finite(rise) || !WorldPoint.Finite(tolerance) || tolerance < 0 ||
            Sampled(range).Kind != AheadKind.Sampled) return default;
        return Math.Abs(rise) <= tolerance ? Sampled(range) :
            new AheadReading(AheadKind.Sampled, default, range, 0, rise);
    }

    public static AheadReading EdgeAt(WorldPoint edge, double range, double step, double halfHeight,
        double? first, double? second, bool clear)
    {
        if (!clear || !edge.Valid || !(range > 0 && step > 0 && halfHeight > 0) ||
            !WorldPoint.Finite(range + step + halfHeight)) return default;
        if (!first.HasValue && !second.HasValue)
            return new AheadReading(AheadKind.MissingSupport, edge, range, 0);
        if (first is not double a || second is not double b || !WorldPoint.Finite(a) || !WorldPoint.Finite(b))
            return default;
        double depth = Math.Min(a, b);
        return depth >= Math.Max(2 * step, halfHeight) ?
            new AheadReading(AheadKind.Drop, edge, range, depth) : default;
    }

    public string Describe(IReadOnlyDictionary<string, string> labels) => Kind switch
    {
        AheadKind.Sampled when Rise != 0 => string.Format(labels[Rise > 0 ? "ahead.up" : "ahead.down"], Range, Math.Abs(Rise)),
        AheadKind.Sampled => string.Format(labels["ahead.sampled"], Range),
        AheadKind.Drop => string.Format(labels["ahead.drop"], Range, Depth),
        AheadKind.MissingSupport => string.Format(labels["ahead.missing"], Range),
        _ => labels["ahead.unknown"]
    };
}

public sealed class AheadAlerts
{
    private const string Source = "exploration.ahead";
    private readonly Func<Action<RouteOutput>, bool> _post;
    private readonly IReadOnlyDictionary<string, string> _labels;
    private AheadReading _previous;
    private long _last;
    private AmbientCue? _cue;

    public AheadAlerts(IReadOnlyDictionary<string, string> labels, Func<Action<RouteOutput>, bool> post) =>
        (_labels, _post) = (labels, post);

    public void Observe(AheadReading current, long now)
    {
        if (current.Kind is not (AheadKind.Drop or AheadKind.MissingSupport)) { Clear(); return; }
        bool repeat = _previous.Kind == current.Kind && now > _last &&
            now - _last <= Runtime.ReadRequests.BackgroundInterval + 100 &&
            _previous.Edge.DistanceTo(current.Edge) <= .75;
        if (!repeat) Clear();
        (_previous, _last) = (current, now);
        if (!repeat || _cue is { Discarded: false }) return;
        var cue = new AmbientCue();
        var message = _labels[current.Kind == AheadKind.Drop ? "ahead.alertDrop" : "ahead.alertMissing"];
        if (_post(session =>
        {
            if (!cue.IsPending || session.Menu.IsOpen) { cue.Discard(); return; }
            session.Queue.Enqueue(SpeechPriority.Event, Source, message, cue);
        })) _cue = cue;
    }

    public void Clear()
    {
        _previous = default;
        _last = 0;
        if (_cue == null) return;
        _cue.Cancel();
        _cue = null;
        _post(session => session.Queue.Cancel(Source));
    }
}
