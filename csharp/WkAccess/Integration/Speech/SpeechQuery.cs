namespace WkAccess.Core.Speech;

/// <summary>Lifetime of one game-thread query across posting and playback.</summary>
public sealed class SpeechQuery
{
    private readonly AmbientCue _cue = new();
    public bool Discarded => _cue.Discarded;
    public bool Active => _cue.Active;
    public bool IsCurrent(RouteSpeech queue) => !Discarded && ReferenceEquals(queue.Current?.Cue, _cue);
    public void Cancel() => _cue.Cancel();

    public void Deliver(RouteOutput session, string source, string line)
    {
        if (!_cue.IsPending) return;
        if (session.Menu.IsOpen) _cue.Discard();
        else session.Queue.Enqueue(SpeechPriority.Action, source, line, _cue);
    }
}
