namespace WkAccess.A11y;

/// <summary>与 GameFrameTick 同一毫秒时基。专项可注入虚拟时间；生产默认系统 TickCount。</summary>
internal static class NarrationClock
{
    internal static Func<long>? Source { get; set; }
    internal static long Now => Source != null ? Source() : Environment.TickCount;
}
