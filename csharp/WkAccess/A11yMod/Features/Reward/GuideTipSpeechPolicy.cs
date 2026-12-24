using WkAccess.BM.Features.Reward;

namespace WkAccess.A11yMod.Features.Reward;

/// <summary>
/// 第 65 页教学提示条的纯播报规则（第一步整理）：
/// 只认 Normal 组、同文间隔小于 1500ms 拦下、整条「教学：标题。正文」的拼法。
/// <para>本类型不读引导表、不持有上一次文本或时间、不调用语音/复查出口；
/// 引导表读取在 <c>BM.Features.Reward.GuideTipGroupReader</c>，去重状态与
/// 追加式 Tolk 输出仍留在 <c>BM.UI.GuideTipSpeaker</c>（保持原有「不打断」行为）。</para>
/// </summary>
internal sealed class GuideTipSpeechPolicy : IGuideTipSpeechPolicy
{
    /// <summary>同一条提示 1.5 秒内不重念（重复回调/页面重入兜底）。</summary>
    public int DedupMs => 1500;

    /// <summary>只念教学横幅的 Normal 组；Task/Pause 等弹窗类引导归其他读口。</summary>
    public bool IsNormalGroup(string? groupType)
        => string.Equals(groupType, "Normal", StringComparison.Ordinal);

    /// <summary>同文且距上次不足 1500ms 才拦；不同文、达到或超过 1500ms 都放行。</summary>
    public bool IsDuplicate(string? lastText, int lastAt, string? text, int now)
        => !string.IsNullOrEmpty(text) && string.Equals(text, lastText, StringComparison.Ordinal)
           && now - lastAt < DedupMs;

    /// <summary>整条拼法：前缀「教学：」+ 正文段用「。」连接；没有任何正文段则不播。</summary>
    public string? Compose(System.Collections.Generic.IReadOnlyList<string> parts)
        => parts.Count == 0 ? null : "教学：" + string.Join("。", parts);
}
