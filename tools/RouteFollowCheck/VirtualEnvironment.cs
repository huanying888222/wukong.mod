namespace WkAccess.RouteFollowCheck
{
    /// <summary>
    /// 只供被链接的导航源码和调度器使用。工具自身的文件、进程和系统时间一律写 System.Environment。
    /// </summary>
    public static class VirtualEnvironment
    {
        public static long CurrentMs { get; private set; } = 10000;

        public static int TickCount => unchecked((int)CurrentMs);

        public static void Reset(long startMs = 10000) => CurrentMs = startMs;

        public static void Set(long ms)
        {
            if (ms < 0) throw new ArgumentOutOfRangeException(nameof(ms));
            CurrentMs = ms;
        }

        public static void Advance(long deltaMs)
        {
            if (deltaMs < 0) throw new ArgumentOutOfRangeException(nameof(deltaMs));
            CurrentMs += deltaMs;
        }
    }
}
