using WkAccess.BM.Features.Page;

namespace WkAccess.A11yMod.Features.Page;

/// <summary>
/// 游戏原生设置页数值行的纯判断（从 <c>SettingsRowSpeaker</c> 提纯，2026-12）：
/// 行种类识别、值变化何时该念、松手时滑条何时该念。
/// 页面读取（哪个控件、显示什么值）和输出通道仍由原类负责；本类不接触游戏对象，
/// 不保存焦点/上次值等跨事件状态（状态仍在唯一的 <c>SettingsRowSpeaker</c> 里）。
/// </summary>
internal sealed class PageSettingsRowPolicy : ISettingsRowPolicy
{
    public PageSettingsRowKind ClassifyRow(string? className)
    {
        if (string.IsNullOrEmpty(className)) return PageSettingsRowKind.None;
        var name = className!;
        if (name.StartsWith("BI_SettingSliderItem", StringComparison.Ordinal))
            return PageSettingsRowKind.Slider;
        if (name.StartsWith("BI_SettingFixedItem", StringComparison.Ordinal))
            return PageSettingsRowKind.Fixed;
        if (name.StartsWith("BI_SettingMenuItem", StringComparison.Ordinal))
            return PageSettingsRowKind.Menu;
        return PageSettingsRowKind.None;
    }

    /// <summary>
    /// 游戏自身的值变化通知是否该念：UiInit 对账不念；空值、同一对象引用（ForceInvoke）不念；
    /// 设置页不在前台不念；名字解不出或仍是本地化 key（念出会是 "FUStUIWordDesc.45.Content" 这类）不念。
    /// 名字解析与 key 判定通过委托传入，保留冻结版的短路顺序（不该念时不去查表）。
    /// </summary>
    public PageSettingsValueDecision EvaluateValueChange(
        bool isUiInit,
        bool valueNull,
        bool sameValue,
        Func<string?> resolveName,
        Func<string, bool> looksLikeLocKey,
        Func<bool> settingPageOpen)
    {
        if (isUiInit) return default;
        if (valueNull) return default;
        if (sameValue) return default;
        var text = resolveName();
        if (string.IsNullOrEmpty(text)) return default;
        if (looksLikeLocKey(text!)) return default;
        if (!settingPageOpen()) return default;
        return new PageSettingsValueDecision(true, text);
    }

    /// <summary>松手时是否该念滑条的当前值：只服务滑动条行，值非空且相对上次焦点记录的显示值有变化。</summary>
    public bool ShouldSpeakSliderRelease(PageSettingsRowKind kind, string? value, string? lastValue)
    {
        if (kind != PageSettingsRowKind.Slider) return false;
        if (string.IsNullOrEmpty(value)) return false;
        return !string.Equals(value, lastValue, StringComparison.Ordinal);
    }
}
