namespace WkAccess.Core.Navigation;

// A failed submission does not consume a full beat. Only Follow, with a live
// direction, can request another one. No delayed playback of cached positions.
internal struct BeaconCadence
{
    private long _next;
    private long? _accepted;
    private bool _playing;
    internal readonly bool Due(long now) => now >= _next;

    internal long Submitted(long now, int interval, bool accepted)
    {
        _next = now + (accepted ? interval : 100);
        if (!accepted) return 0;
        long gap = _accepted.HasValue ? now - _accepted.Value : 0;
        _accepted = now;
        _playing = true;
        return gap;
    }

    internal bool Pause()
    {
        bool stop = _playing;
        _playing = false;
        _next = 0;
        return stop;
    }
}
