using WkAccess.A11y;

/// <summary>
/// 测试时钟/登记表的同签名替身。只驱动口述登记的任务；真实生产处理器调用同一 API，
/// 因而可以精确观察片段内登记、注销与零登记。虚拟毫秒由 NarrationClock.Source 注入。
/// </summary>
internal static class GameFrameTick
{
    internal sealed class Entry
    {
        public string Name = "";
        public int IntervalMs;
        public Action Callback = null!;
        public long NextDueMs;
        public bool Quiet;
        public bool FiredLogged;
    }

    internal static readonly List<Entry> Entries = new();
    internal static int TotalRegistered;
    internal static int TotalUnregistered;
    internal static int Fired;

    public static Entry Register(string name, int intervalMs, Action callback)
    {
        var e = new Entry
        {
            Name = name, IntervalMs = Math.Max(1, intervalMs), Callback = callback,
            NextDueMs = NarrationClock.Now,
        };
        Entries.Add(e);
        TotalRegistered++;
        return e;
    }

    public static void Unregister(Entry? e)
    {
        if (e == null) return;
        if (Entries.Remove(e)) TotalUnregistered++;
    }

    public static void Reset()
    {
        Entries.Clear();
        TotalRegistered = TotalUnregistered = Fired = 0;
    }

    public static int Count(string name) => Entries.Count(e => e.Name == name);

    /// <summary>推进虚拟时间并按 NextDueMs 驱动任务；回调可注销/新增任务。</summary>
    internal static void Advance(long ms)
    {
        long target = NarrationClock.Now + ms;
        // 真实游戏只在某一帧到达时看到 now>=NextDue；回调重排也以这一帧的 now 为基准，
        // 所以虚拟时钟先跳到本帧时刻，不把迟到的帧压回它错过的理论到期点。
        Harness.Clock = target;
        int guard = 0;
        while (true)
        {
            if (++guard > 200000) throw new InvalidOperationException("tick loop guard");
            Entry? next = null;
            foreach (var e in Entries)
                if (e.NextDueMs <= target && (next == null || e.NextDueMs < next.NextDueMs))
                    next = e;
            if (next == null) break;
            if (!Entries.Contains(next)) continue;
            next.NextDueMs = NarrationClock.Now + next.IntervalMs;
            Fired++;
            next.Callback();
        }
    }
}
