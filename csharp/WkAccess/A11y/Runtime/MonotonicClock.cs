namespace WkAccess.A11y;

/// <summary>进程内单调毫秒；不依赖系统日期或有符号 TickCount 回绕。</summary>
public static class MonotonicClock
{
    static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
    // 跨程序集共享的记录必须使用相同起点，不能拿两次 StartNew 的经过时间相减。
    internal static long SharedNow
    {
        get
        {
            long ticks = System.Diagnostics.Stopwatch.GetTimestamp();
            long hz = System.Diagnostics.Stopwatch.Frequency;
            return ticks / hz * 1000 + ticks % hz * 1000 / hz;
        }
    }

    public static long Now => Clock.ElapsedMilliseconds;
}
