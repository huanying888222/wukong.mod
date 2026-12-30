using System;

namespace WkAccess.Core.Exploration;

/// <summary>Leave a shared definition untouched and only restore a copy we still own.</summary>
public sealed class InteractionAngleLease<T> : IDisposable where T : class
{
    private readonly Func<T?> _current;
    private readonly Action<T> _set;
    private readonly T _original, _copy;
    private bool _released;

    public InteractionAngleLease(Func<T?> current, Action<T> set, Func<T, T?> clone, Action<T, float> setAngle)
    {
        _current = current;
        _set = set;
        _original = current() ?? throw new InvalidOperationException("Missing interaction definition");
        _copy = clone(_original) ?? throw new InvalidOperationException("Missing interaction copy");
        if (ReferenceEquals(_copy, _original)) throw new InvalidOperationException("Shared interaction definition");
        setAngle(_copy, 360);
        _set(_copy);
    }

    public void Dispose()
    {
        if (_released) return;
        if (ReferenceEquals(_current(), _copy)) _set(_original);
        _released = true;
    }
}
