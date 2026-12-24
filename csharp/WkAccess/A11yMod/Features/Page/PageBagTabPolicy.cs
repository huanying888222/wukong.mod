using WkAccess.BM.Features.Page;

namespace WkAccess.A11yMod.Features.Page;

/// <summary>
/// 行囊二级分类（<c>DSBagMain.WorkingTab</c>）播报判断（从 <c>BagSubTabAnnouncer</c> 提纯，2026-12）：
/// 进入行囊页的第一次值只建基线不播（避免打断一级"行囊"播报），之后真正切换才播；
/// 分类名读不到时退回 <c>分类{tab}</c>。只保存上一次分类普通整数，不读页面。
/// </summary>
internal sealed class PageBagSubTabPolicy : IBagTabPolicy
{
    int _lastTab = -1;

    public int LastTab => _lastTab;

    /// <summary>页面起来/切回行囊时按当前值建基线（-1 表示未建立）。</summary>
    public void SetBaseline(int? currentTab) => _lastTab = currentTab ?? -1;

    public void Reset() => _lastTab = -1;

    /// <summary>分类值变化后决定：None 忽略；首次只记基线；其余播报并记新值。</summary>
    public PageBagTabDecision OnTabChanged(int tab)
    {
        if (tab <= 0) return PageBagTabDecision.Skip;       // EBagTab.None
        if (tab == _lastTab) return PageBagTabDecision.Skip;
        if (_lastTab == -1)
        {
            _lastTab = tab;
            return PageBagTabDecision.Baseline;
        }
        _lastTab = tab;
        return PageBagTabDecision.Announce;
    }

    /// <summary>分类名：优先读游戏自己显示的文本，读不到退回"分类N"。</summary>
    public string ResolveName(string? widgetText, int tab)
        => string.IsNullOrEmpty(widgetText) ? $"分类{tab}" : widgetText!;
}

/// <summary>
/// 行囊分类名播报后"吞掉下一个物品格子"的单次窗口（从 <c>BagSubTabAnnouncer</c> 提纯，2026-12）：
/// 分类名刚念完时首格物品名的聚焦播报会打断它，所以 600ms 内只吞行囊物品格子一次；
/// 离开行囊页、超时、遇到非物品格都不吞。时间由调用方传入，便于离线验证。
/// </summary>
internal sealed class PageBagFocusEatPolicy : IBagFocusPolicy
{
    const int EatMaxAgeMs = 600;

    bool _armed;
    DateTime _armedAt;

    public void Arm(DateTime now)
    {
        _armed = true;
        _armedAt = now;
    }

    public void Reset() => _armed = false;

    public bool ShouldEat(string? className, Func<bool> isOpen, Func<DateTime> now)
    {
        if (!_armed) return false;
        if (!isOpen())
        {
            _armed = false;
            return false;
        }
        if ((now() - _armedAt).TotalMilliseconds > EatMaxAgeMs)
        {
            _armed = false;
            return false;
        }
        if (className == null) return false;
        // 只吞行囊物品格子；商店格子前缀相近但不是行囊页，排除。
        if (!className.StartsWith("BI_InventoryItem", StringComparison.Ordinal)) return false;
        if (className.StartsWith("BI_InventoryItem_Shop", StringComparison.Ordinal)) return false;
        _armed = false;   // 单次消费
        return true;
    }
}
