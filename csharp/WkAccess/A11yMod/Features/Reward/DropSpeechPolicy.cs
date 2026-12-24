using WkAccess.BM.Features.Reward;

namespace WkAccess.A11yMod.Features.Reward;

/// <summary>
/// 物品掉落的纯播报规则（第二步整理）：获得文案、槽位键、待念文本、整批连接、
/// 明确退场判据。槽位身份用「原始槽位下标」，退场只认明确状态。
/// <para>本类型不读控件、不持有防重集合或队列、不创建计时器、不调用语音出口；
/// 控件读取在 <c>BM.UI.PopupSpeaker</c> 的掉落分文件，防重/计时/发布仍由该分文件
/// 的唯一一份状态负责。</para>
/// </summary>
internal sealed class DropSpeechPolicy : IDropSpeechPolicy
{
    // 页面横幅与语音占用分开。保险只放行页面层，语音层仍由 BannerHold 处理。
    public bool CanSubmit(bool force, bool bannerShowing) => force || !bannerShowing;

    public bool AcceptKey(HashSet<string> seen, string key) => seen.Add(key);

    public bool IsSpiritExit(int? id) => id == 0;

    /// <summary>中件键前缀。</summary>
    public string MiddlePrefix => "mid|";

    /// <summary>精魄键前缀。</summary>
    public string SpiritPrefix => "spirit|";

    /// <summary>小件槽位：TxtNum 文本优先（"×2"/"2"），去掉自带乘号后统一拼「×N」；有数量就念 1。</summary>
    public string BuildListGainText(string name, string? displayedNum)
    {
        if (displayedNum == null) return $"获得{name}";
        var n = displayedNum.Trim().TrimStart('×', 'x', 'X');
        return n.Length > 0 ? $"获得{name}×{n}" : $"获得{name}";
    }

    /// <summary>中件/精魄：数量大于 1 才拼「×N」。</summary>
    public string BuildStackGainText(string name, int num)
        => num > 1 ? $"获得{name}×{num}" : $"获得{name}";

    /// <summary>小件槽位键：「原始槽位下标|获得文本」。</summary>
    public string BuildSlotKey(int slotIndex, string gainText) => $"s{slotIndex}|{gainText}";

    /// <summary>中件键：mid|获得文本。</summary>
    public string BuildMiddleKey(string gainText) => MiddlePrefix + gainText;

    /// <summary>精魄键：spirit|获得文本。</summary>
    public string BuildSpiritKey(string gainText) => SpiritPrefix + gainText;

    /// <summary>槽位键前缀（小件按原始下标、中件/精魄按部件）。</summary>
    public string SlotPrefix(int slotIndex) => $"s{slotIndex}|";

    /// <summary>待念队列只保留「|」之后的获得文本。</summary>
    public string PendingText(string key)
    {
        int bar = key.IndexOf('|');
        return bar >= 0 ? key.Substring(bar + 1) : key;
    }

    /// <summary>整批用「。」连接；顺序就是入队顺序。</summary>
    public string ComposeBatch(System.Collections.Generic.IReadOnlyList<string> pending)
        => string.Join("。", pending);

    /// <summary>槽位明确退场状态：只有 Min / HideComplete；读空、未知值一律不算退场。</summary>
    public bool IsConfirmedExitState(string? state)
        => state == "Min" || state == "HideComplete";

    /// <summary>槽位在用：Show，或 IsShow 为真（与原判据一致）。</summary>
    public bool IsSlotActive(string? state, bool isShow)
        => state == "Show" || isShow;
}
