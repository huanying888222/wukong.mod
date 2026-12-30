using System.Threading;

namespace WkAccess.Core.Runtime;

/// <summary>Events only set a flag. Read the committed state once on the next game-thread dispatch.</summary>
public sealed class ReadRequests
{
    public const int BackgroundInterval = 300;
    private int _requested = 1;
    private long _next;
#if DEBUG
    // The game thread owns these counters. No UI text or engine references are retained.
    public WorkMeter FromEvent { get; } = new();
    public WorkMeter Fallback { get; } = new();
    private WorkMeter? _current;
    private long _start;
    public void FinishRead()
    {
        _current?.Record(System.Diagnostics.Stopwatch.GetTimestamp() - _start, 0);
        _current = null;
    }
#endif
    public void Request() => Interlocked.Exchange(ref _requested, 1);

    public bool Take(long now, bool active, bool allowFallback)
    {
        if (!active)
        {
            Request(); // The first foreground read always starts fresh.
            return false;
        }
        bool requested = Interlocked.Exchange(ref _requested, 0) != 0;
        if (!requested && (!allowFallback || now < _next)) return false;
        _next = now + BackgroundInterval;
#if DEBUG
        _current = requested ? FromEvent : Fallback;
        _start = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
        return true;
    }
}
