using System;
using System.Collections.Generic;

namespace WkAccess.A11y;

/// <summary>关键故障的首次记录与同功能限频。
/// 只记录稳定模块/动作/阶段/异常类型或返回码/备用动作，不记录玩家路径、存档、读屏全文或整句消息。
/// 同一键 30 秒内只写首次，之后只计数；下一次窗口（或恢复时）补一条汇总。无定时器。</summary>
public static class FailureLog
{
    const int WindowMs = 30000;
    const int MaxEntries = 128;
    static readonly object Lock = new();
    static readonly Dictionary<string, Entry> Entries = new(StringComparer.Ordinal);
    static Func<int> _clock = () => System.Environment.TickCount;

    sealed class Entry
    {
        public int Start;
        public int Suppressed;
    }

    static string Key(string module, string action, string stage, string kind)
        => module + "\u001f" + action + "\u001f" + stage + "\u001f" + kind;

    /// <summary>异常只取类型名，不取 Message，避免把路径或整句文本带进日志键。</summary>
    public static void Report(string module, string action, string stage, Exception exception, string fallback)
        => Report(module, action, stage, exception.GetType().Name, fallback);

    /// <summary>没有异常对象时用稳定返回码/结果名（如 1717、1223、Unconfirmed）。</summary>
    public static void ReportCode(string module, string action, string stage, string code, string fallback)
        => Report(module, action, stage, code, fallback);

    static void Report(string module, string action, string stage, string kind, string fallback)
    {
        try
        {
            string key = Key(module, action, stage, kind);
            string? summary = null;
            lock (Lock)
            {
                // 采样与记账按同一顺序进行，避免后进锁的早时间被当成计时器回绕。
                int now = _clock();
                if (Entries.TryGetValue(key, out var entry) && WithinWindow(now, entry.Start))
                {
                    entry.Suppressed++;
                    return;
                }
                if (entry != null)
                {
                    if (entry.Suppressed > 0)
                        summary = Summary(module, action, stage, kind, entry.Suppressed);
                    Entries.Remove(key);
                }
                // 只在同键再次出现、恢复或容量不足时结账，其他键跨窗也不能丢次数。
                else if (Entries.Count >= MaxEntries)
                    summary = EvictOldest(now);
                Entries[key] = new Entry { Start = now };
            }
            if (summary != null) A11yLog.Info(summary);
            A11yLog.Warning($"[故障] 模块={module} 动作={action} 阶段={stage} 类型={kind} 备用={fallback}");
        }
        catch { }
    }

    /// <summary>功能恢复正常时清掉本阶段的限频账，若期间有重复则汇总次数；下次再故障会重新写首次。</summary>
    public static void Recover(string module, string action, string stage, string result)
    {
        try
        {
            string prefix = module + "\u001f" + action + "\u001f" + stage + "\u001f";
            var summaries = new List<string>();
            bool tracked = false;
            lock (Lock)
            {
                var remove = new List<string>();
                foreach (var kv in Entries)
                {
                    if (!kv.Key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    remove.Add(kv.Key);
                    if (kv.Value.Suppressed > 0)
                    {
                        string[] p = kv.Key.Split('\u001f');
                        summaries.Add(Summary(p[0], p[1], p[2], p[3], kv.Value.Suppressed));
                    }
                }
                foreach (var key in remove) Entries.Remove(key);
                tracked = remove.Count > 0;
            }
            if (!tracked) return;
            foreach (var line in summaries) A11yLog.Info(line);
            A11yLog.Info($"[故障恢复] 模块={module} 动作={action} 阶段={stage} 结果={result}");
        }
        catch { }
    }

    static string Summary(string module, string action, string stage, string kind, int suppressed)
        => $"[故障汇总] 模块={module} 动作={action} 阶段={stage} 类型={kind} 期间另有={suppressed}次";

    static bool WithinWindow(int now, int start)
        => unchecked((uint)(now - start)) < WindowMs;

    // 调用方持锁。比较相对同一时刻的年龄，取出待写汇总后在锁外记录。
    static string? EvictOldest(int now)
    {
        string? oldestKey = null;
        uint maxAge = 0;
        foreach (var kv in Entries)
        {
            uint age = unchecked((uint)(now - kv.Value.Start));
            if (oldestKey == null || age > maxAge)
            {
                oldestKey = kv.Key;
                maxAge = age;
            }
        }
        if (oldestKey == null) return null;
        int suppressed = Entries[oldestKey].Suppressed;
        Entries.Remove(oldestKey);
        if (suppressed == 0) return null;
        string[] parts = oldestKey.Split('\u001f');
        return Summary(parts[0], parts[1], parts[2], parts[3], suppressed);
    }

    internal static void SetClockForTests(Func<int>? clock)
        => _clock = clock ?? new Func<int>(() => System.Environment.TickCount);

    internal static void ResetForTests()
    {
        lock (Lock) Entries.Clear();
    }
}
