namespace WkAccess.A11y;

/// <summary>口述影像自身的故障限频；不提供测试记录、导出或普通流程日志。</summary>
internal static class NarrationLog
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, long> Last = new(StringComparer.Ordinal);

    internal static void WarningLimited(string key, Exception ex)
    {
        try
        {
            long now = MonotonicClock.Now;
            lock (Gate)
            {
                if (Last.TryGetValue(key, out long prior) && now - prior < 30000) return;
                if (Last.Count >= 96) Last.Clear();
                Last[key] = now;
            }
            A11yLog.Warning($"[口述影像] {key} {ex.GetType().Name}");
        }
        catch { }
    }

    internal static void Reset()
    {
        lock (Gate) Last.Clear();
    }
}
