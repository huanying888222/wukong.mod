using WkAccess.BM.Features.Page;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod.Features.Page;

/// <summary>本组引导弹窗策略的结论：静默，或给出这一句要播的文本。</summary>
public readonly struct PageGuideDecision
{
    public PageGuideDecision(bool announce, string? text)
    {
        Announce = announce;
        Text = text;
    }

    public bool Announce { get; }
    public string? Text { get; }

    public static PageGuideDecision Silent => default;
}

/// <summary>
/// 引导弹窗（页 67）的纯判断集合：占位过滤、拼句、同一显示周期内按最终文本防重。
/// 不含页面查找与字段读取（<see cref="PageGuidePopboxReader"/> 负责），也不直接决定通道
/// （<see cref="PageGuidePopboxPresenter"/> 负责记录复查并转交统一入口）。
///
/// 行为沿用 2026-12-21 冻结版：
/// - 页面在但三个字段都空 / 读到设计器占位（"标题"、"引导文本…"、"Text Block"、"None"）→ 清上次内容，
///   不设防重，等正文写完的通知再来；
/// - 同一显示周期里最终文本没变 → 不重读；
/// - 关页由调用方清防重，关闭后同文重开还能再念（由呈现层接线，策略只提供 ResetContent）。
/// </summary>
public sealed class PageGuidePopboxPolicy
{
    string? _lastSeenText;

    /// <summary>清掉上一次的防重基准（开始、停止、关页、空文、占位都走这里）。</summary>
    public void ResetContent() => _lastSeenText = null;

    /// <summary>本次显示最新文本（测试可读）。</summary>
    public string? LastSeenText => _lastSeenText;

    /// <summary>评估一次读数：决定是否播、播什么；内部维护本次显示的防重。</summary>
    public PageGuideDecision Evaluate(PageGuidePopboxData data)
    {
        var text = Compose(data);
        if (string.IsNullOrEmpty(text))
        {
            ResetContent();          // 页面在但字段全空（激活早于字段赋值）→ 不设防重
            return PageGuideDecision.Silent;
        }

        if (IsPlaceholder(text!))
        {
            ResetContent();          // 设计器占位（未绑定）→ 不设防重，等正文写完那一下
            return PageGuideDecision.Silent;
        }

        if (string.Equals(text, _lastSeenText, StringComparison.Ordinal))
            return PageGuideDecision.Silent;   // 内容没变 → 不重读

        _lastSeenText = text;
        return new PageGuideDecision(true, text);
    }

    /// <summary>标题 + 正文 + 按键引导；正文尾部句号去掉后用"。"连接。</summary>
    public static string? Compose(PageGuidePopboxData data)
    {
        if (!data.PagePresent) return null;

        var parts = new List<string>();
        if (!string.IsNullOrEmpty(data.Title)) parts.Add(GuidePopboxSpeaker.Clean(data.Title!));
        if (!string.IsNullOrEmpty(data.Guide)) parts.Add(GuidePopboxSpeaker.Clean(data.Guide!));
        // 只有 TxtInputGuide 是 GSInputRichTextBlock（游戏把 InputAction 字段里的 IA/KB/GP 标记
        // 或裸写图标名画成当前设备的键图标）；TxtTitle / TxtGuide 是普通 TextBlock，不补键以免多念。
        if (!string.IsNullOrEmpty(data.Input)) parts.Add(GuidePopboxSpeaker.Clean(InputKeyDisplay.Resolve(data.Input!)));

        var text = string.Join("。", parts.Select(p => p.TrimEnd('。')));
        return string.IsNullOrEmpty(text) ? null : text;
    }

    /// <summary>占位文本特征：UMG 设计器默认占位（标题/引导文本本本本/Text Block/None）。</summary>
    public static bool IsPlaceholder(string text)
    {
        return text.Contains("引导文本") || text.Contains("Text Block")
               || text.Contains("None") || text.Trim() == "标题";
    }

}
