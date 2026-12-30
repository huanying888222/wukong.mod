using WkAccess.Core.Review;

namespace WkAccess.A11y;

/// <summary>游戏内各事件只在此登记复查内容。朗读与浏览不会反向写入。</summary>
public static class SpeechHistory
{
    static volatile ReviewLog? _current;
    internal static ReviewLog? Current => _current;
    internal static bool IsCurrentSession => _current?.Active == true;

    public static void Init(string dir)
    {
        lock (AppDomain.CurrentDomain)
        {
            Stop();
            if (string.IsNullOrWhiteSpace(dir)) return;
            try { _current = ReviewLog.ForSession(dir); }
            catch (Exception ex) { A11yLog.Error($"[History] 无法初始化复查记录: {ex.Message}"); }
        }
    }

    public static void Stop()
    {
        lock (AppDomain.CurrentDomain)
        {
            _current?.Stop();
            _current = null;
        }
    }

    public static int Count => _current?.Count() ?? 0;
    public static string? GetAt(int index) => _current?.ReadAt(ReviewCategory.All, index);

    static void Record(ReviewCategory category, string? text) =>
        _current?.Append(category, text, MonotonicClock.SharedNow);

    public static void Add(string? text) => AddGuidance(text);
    public static void AddGuidance(string? text) => Record(ReviewCategory.Guidance, text);
    public static void AddDialogue(string? text) => Record(ReviewCategory.Dialogue, text);
    public static void AddTarget(string? text) => Record(ReviewCategory.Target, text);
    public static void AddGrowth(string? text) => Record(ReviewCategory.Growth, text);
    public static void AddResults(string? text) => Record(ReviewCategory.Results, text);
    public static void AddExploration(string? text) => Record(ReviewCategory.Exploration, text);
    public static void AddObtained(string? text) => Record(ReviewCategory.Obtained, text);
    public static void AddConsumed(string? text, string? saveId = null, string? transactionId = null,
        string? detailId = null) =>
        _current?.Append(ReviewCategory.Consumed, text, MonotonicClock.SharedNow, saveId, transactionId, detailId);
}
