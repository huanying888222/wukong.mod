using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace WkAccess.Core.Runtime;

public sealed class RuntimeDiagnostics
{
    private readonly Dictionary<string, long> _reported = new(StringComparer.Ordinal);
    private readonly Action<string, Exception> _report;
    private readonly Func<long> _timestamp;
    private readonly long _cooldown;
    public RuntimeDiagnostics(Action<string, Exception> report, Func<long>? timestamp = null)
    {
        _report = report ?? throw new ArgumentNullException(nameof(report));
        _timestamp = timestamp ?? Stopwatch.GetTimestamp;
        _cooldown = 5 * Stopwatch.Frequency;
    }

    public void Fault(string source, Exception error)
    {
        var key = source + "/" + error.GetType().FullName;
        var now = _timestamp();
        lock (_reported)
        {
            if (_reported.TryGetValue(key, out var last) && now - last < _cooldown) return;
            _reported[key] = now;
        }
        try { _report(source, error); }
        catch (Exception) { /* Reporting must never break engine callbacks. */ }
    }
}

/// <summary>One instance per measured operation. No samples or history retained per frame.</summary>
public sealed class WorkMeter
{
    public long Samples { get; private set; }
    public long TotalTicks { get; private set; }
    public long PeakTicks { get; private set; }
    public int PeakPending { get; private set; }

    [Conditional("DEBUG")]
    public void Record(long elapsedTicks, int pending)
    {
        Samples++;
        TotalTicks += elapsedTicks;
        PeakTicks = Math.Max(PeakTicks, elapsedTicks);
        PeakPending = Math.Max(PeakPending, pending);
    }
}
