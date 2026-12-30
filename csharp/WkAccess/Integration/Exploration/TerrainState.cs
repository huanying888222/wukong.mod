using System;
using System.Collections.Generic;
using WkAccess.Core.Speech;

namespace WkAccess.Core.Exploration;

/// <summary>Confirm a local surface twice. A brief loss of support never announces the old site again.</summary>
public sealed class TerrainState
{
    private const string AutoSource = "exploration.terrain", QuerySource = "exploration.position";
    private readonly IReadOnlyDictionary<string, string> _text;
    private readonly Func<Action<RouteOutput>, bool> _post;
    private TerrainSite _candidate, _announced;
    private long _since, _last;
    private AmbientCue? _cue, _query;

    public TerrainState(IReadOnlyDictionary<string, string> text, Func<Action<RouteOutput>, bool> post) =>
        (_text, _post) = (text, post);

    public void Observe(TerrainSite site, long now)
    {
        if (_candidate != site || now < _last || now - _last > Runtime.ReadRequests.BackgroundInterval + 100)
        {
            if (site != _candidate) CancelAuto();
            _candidate = site;
            _since = now;
        }
        _last = now;
        // Lack of evidence (jump, loading frame, stale floor) is not a transition.
        if (site == TerrainSite.None) return;
        if (now - _since < 70 || _announced == site || _cue is { Discarded: false }) return;
        var message = _text["terrain." + site];
        var cue = new AmbientCue();
        if (!_post(session =>
        {
            if (!cue.IsPending || session.Menu.IsOpen) { cue.Discard(); return; }
            session.Queue.Cancel(AutoSource);
            session.Queue.EnqueueAmbient(AutoSource, message, cue);
        })) return;
        _cue = cue;
    }

    public bool Query(string report)
    {
        if (string.IsNullOrWhiteSpace(report)) return false;
        _query?.Cancel();
        var cue = _query = new AmbientCue();
        return _post(session =>
        {
            if (!cue.IsPending || session.Menu.IsOpen) return;
            session.Queue.Cancel(QuerySource);
            session.Queue.Enqueue(SpeechPriority.Action, QuerySource, report);
        });
    }

    private void CancelAuto()
    {
        if (_cue == null) return;
        // Preserve the last spoken name when a different pending cue was suppressed.
        if (_cue.Cancel()) _announced = _candidate;
        _cue = null;
        _post(session => session.Queue.Cancel(AutoSource));
    }

    public void Pause()
    {
        CancelAuto();
        CancelQuery();
        _candidate = TerrainSite.None;
        _since = _last = 0;
    }

    public void StopAutomatic()
    {
        CancelAuto();
        _candidate = _announced = TerrainSite.None;
        _since = _last = 0;
    }

    public void CancelQuery()
    {
        if (_query == null) return;
        _query.Cancel();
        _query = null;
        _post(session => session.Queue.Cancel(QuerySource));
    }

    public void Clear()
    {
        StopAutomatic();
        CancelQuery();
    }
}
