using System.Collections.Generic;

namespace WkAccess.A11yMod;

// Remember only keys which must return to neutral. No action, timestamp or
// device event is retained for replay when the new map becomes interactive.
internal sealed class LoadingKeyFilter<T> where T : notnull
{
    readonly HashSet<T> _untilRelease = new();

    internal void Block(T key) => _untilRelease.Add(key);
    internal bool Blocked(T key) => _untilRelease.Contains(key);
    internal void Clear() => _untilRelease.Clear();

    internal bool Ignore(T key, bool down, bool loading)
    {
        if (!down) return _untilRelease.Remove(key) || loading;
        if (!loading) return Blocked(key);
        Block(key);
        return true;
    }
}
