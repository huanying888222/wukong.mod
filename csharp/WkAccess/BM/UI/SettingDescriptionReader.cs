using WkAccess.A11y;

namespace WkAccess.BM.UI;

/// <summary>
/// 游戏原生设置页右侧说明区的读取（N / 手柄 Y「读描述」用）。
///
/// <para>文字不在选项行里，而在设置页的 <c>GSTxtDesc</c>（路径
/// <c>BUI_Setting → RightCon → SecRInfoCon → InfoCon → GSTxtDesc</c>，富文本控件）。
/// 游戏自己在焦点落到设置项时通过 <c>UISetting.UpdateSettingItemDesc</c> 把说明写好，
/// 所以这里只在按键那一瞬间读一次 —— 不订阅焦点、不定时器、不做每帧检查。</para>
/// </summary>
internal static class SettingDescriptionReader
{
    /// <summary>当前最上层页面是不是游戏原生设置页。</summary>
    public static bool IsCurrentPage()
    {
        try
        {
            var top = GSG.UIMgr?.GetStackTopUIPage();
            return top != null && (EnPageID)top.PageID == EnPageID.Setting;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>读设置页右侧说明区当前显示的文字（读不到返回 null）。</summary>
    public static string? Read()
    {
        try
        {
            var top = GSG.UIMgr?.GetStackTopUIPage();
            if (top == null) return null;

            var root = top.GetRootBUIWidget();
            if (root == null) return null;

            var w = WidgetTreeDumper.FindChildByName(root, "GSTxtDesc");
            if (w == null || !w.IsValidLowLevel() || w is not URichTextBlock text) return null;

            // 说明里会夹按键图标（如「长按&lt;IAAS&gt;Spell_Chord&lt;/&gt;键」），
            // 先换成游戏当前设备/输入类型下真正显示的键名，再清富文本标记。
            var s = B1WidgetResolvers.CleanRichText(InputKeyDisplay.Resolve(text.GetText()));
            // 文案本身在图标后面还写了一个「键」（如「长按<IAAS>Spell_Chord</>键」），
            // 键名已经自带了「键」，收掉重复的那一个。
            return s?.Replace("键(手柄)键", "键(手柄)")
                    .Replace("键(PS手柄)键", "键(PS手柄)")
                    .Replace("键键", "键");
        }
        catch (Exception ex)
        {
            A11yLog.Warning($"[设置描述] 读取异常: {ex.Message}");
            return null;
        }
    }
}
