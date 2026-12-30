using System.Threading;
namespace WkAccess.Core.Speech;
public enum SpeechPriority { Urgent, Action, Event, Ambient }
internal sealed class AmbientCue
{
    private const int Pending = 0, Started = 1, Cancelled = 2, Ended = 3;
    private int _state;
    public bool IsPending => Volatile.Read(ref _state) == Pending;
    public bool Active => Volatile.Read(ref _state) is Pending or Started;
    public bool Discarded => Volatile.Read(ref _state) == Cancelled;
    public bool TryStart() => Interlocked.CompareExchange(ref _state, Started, Pending) == Pending;
    // Direction and settlement prompts still need to know whether speech ever started.
    public bool Cancel() => Interlocked.Exchange(ref _state, Cancelled) is Started or Ended;
    public void End() => Interlocked.CompareExchange(ref _state, Ended, Started);
    public void Discard() => Interlocked.CompareExchange(ref _state, Cancelled, Pending);
}

/// <summary>The dispatcher serializes calls. A submission is immutable, even when it is interrupted.</summary>
