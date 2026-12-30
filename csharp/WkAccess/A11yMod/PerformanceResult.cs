using WkAccess.A11y;
using Culture = System.Globalization.CultureInfo;
using NumberStyle = System.Globalization.NumberStyles;

namespace WkAccess.A11yMod;

/// <summary>只缓存本轮通过屏幕数值核对的文本，不缓存页面、硬件对象或任何历史文件。</summary>
internal static class PerformanceResult
{
    static volatile string? _last;
    internal static void Clear() => _last = null;
    internal static void Remember(string text) => _last = text;

    internal static void SpeakLast() =>
        A11yTolk.Speak(_last ?? "暂无性能测试结果", interrupt: true, bypassSuppress: true);

    // 历史面板选中旧数据后也会关闭，不能仅以 HistoryPanelOpend 为准。
    internal static bool Current(bool running, bool historyOpen, long timestamp, int samples, int displayedSamples,
        long first, long last, long displayedFirst, long displayedLast) =>
        !running && !historyOpen && timestamp > 0 && samples > 0 && samples == displayedSamples &&
        first > 0 && last >= first && first == displayedFirst && last == displayedLast;

    static bool Valid(string? text) => !string.IsNullOrWhiteSpace(text) &&
        text!.IndexOf("Text Block", StringComparison.OrdinalIgnoreCase) < 0;

    internal static string? Format(string timestamp, IEnumerable<(string Key, string Shown, int Recorded)> metrics,
        string shownMemory, float recordedMemory, string lowGpuTip,
        IEnumerable<(string Title, string Content, bool System)> info)
    {
        var labels = global::WkAccess.Integration.Catalog.Labels;
        var lines = new List<string> { labels["startup.benchmark"] };
        if (Valid(timestamp)) lines.Add(timestamp);
        bool hasAverage = false;
        foreach (var (key, shown, recorded) in metrics)
        {
            if (!int.TryParse(shown, out int value) || value != recorded || value < 0) continue;
            if (key == "average") hasAverage = value > 0;
            lines.Add(string.Format(labels["startup." + key], shown));
        }
        if (!hasAverage) return null;

        if (recordedMemory > 0 && recordedMemory < float.PositiveInfinity &&
            double.TryParse(shownMemory.Replace(',', '.'), NumberStyle.AllowDecimalPoint, Culture.InvariantCulture,
                out double memory) && memory > 0 && memory == Math.Round(recordedMemory, 1))
            lines.Add(string.Format(labels["startup.videoMem"], shownMemory));
        if (Valid(lowGpuTip)) lines.Add(lowGpuTip);

        var graphics = new List<string>();
        var system = new List<string>();
        foreach (var (title, content, isSystem) in info)
        {
            if (!Valid(title) || !Valid(content)) continue;
            (isSystem ? system : graphics).Add(title + " " + content);
        }
        if (graphics.Count > 0) lines.Add("画质信息。" + string.Join("，", graphics));
        if (system.Count > 0) lines.Add("系统信息。" + string.Join("，", system));
        return string.Join("；", lines);
    }
}
