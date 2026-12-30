using System;
using WkAccess.Core.Speech;

namespace WkAccess.Core.Navigation;

/// <summary>Game-thread transitions. One instance follows the active navigation across replans.</summary>
public sealed class GuidanceCues
{
    internal const string Source = "navigation.grade";
    private const string TurnSource = "navigation.turn";
    private readonly Func<Action<RouteOutput>, bool> _post;
    private Grade _last;
    private AmbientCue? _active, _turn;

    public GuidanceCues(Func<Action<RouteOutput>, bool> post) => _post = post;

    public void Update(Grade grade)
    {
        if (grade == Grade.Level) { _last = Grade.Unknown; Withdraw(); return; }
        if (grade != Grade.Up && grade != Grade.Down)
        {
            // A short seam or a pending replan invalidates old words but doesn't start a new hill.
            if (grade != Grade.Brief || _active?.IsPending == true) Withdraw();
            return;
        }
        if (_last == grade && _active?.Discarded != true) return;
        _active?.Cancel();
        var cue = new AmbientCue();
        _active = cue;
        if (_post(session =>
        {
            if (!cue.IsPending) return;
            session.Queue.Cancel(Source);
            if (session.Menu.IsOpen)
            {
                // Don't retry every frame in a menu. On close, wait for a new verified update.
                cue.Discard();
                return;
            }
            session.Queue.EnqueueAmbient(Source, session.Directions.Slope(grade), cue);
        }))
            _last = grade;
        else
        {
            _last = Grade.Unknown;
            _active = null;
        }
    }

    // One notification per corner. Once past it, invalidate even a queued turn before the
    // reader thread can pick it up. A grade change alone must not clear the corner.
    public void Turn(string? words)
    {
        if (_turn == null && words == null) return;
        _turn?.Cancel();
        if (words == null)
        {
            _turn = null;
            _post(session => session.Queue.Cancel(TurnSource));
            return;
        }
        var cue = _turn = new AmbientCue();
        if (!_post(session =>
        {
            if (!cue.IsPending) return;
            session.Queue.Cancel(TurnSource);
            if (!session.Menu.IsOpen) session.Queue.EnqueueAmbient(TurnSource, words, cue);
        })) _turn = null;
    }

    // Use on cancellation, a different target or travel.
    public void Reset()
    {
        _last = Grade.Unknown;
        Withdraw();
        Turn(null);
    }

    private void Withdraw()
    {
        if (_active == null) return;
        // Retry on the next verified section if the previous cue never reached the head of the queue.
        if (!_active.Cancel()) _last = Grade.Unknown;
        _active = null;
        _post(session => session.Queue.Cancel(Source));
    }
}
