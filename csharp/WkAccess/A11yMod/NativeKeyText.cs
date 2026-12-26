using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11yMod;

/// <summary>原生配置存的是本地化索引，不能把索引或未解析的 key 当成动作名念出。</summary>
internal static class NativeKeyText
{
    public static string Resolve(string? raw, int wordId = 0, bool preferOriginal = false)
    {
        // 解锁占位词会覆盖 ConfigName，原始 UIWordID 仍指向动作名称；锁定状态仍由游戏单独决定。
        if (preferOriginal && wordId > 0)
        {
            string original = Resolve(null, wordId);
            if (original != "名称暂不可用") return original;
        }
        string? text = B1WidgetResolvers.ResolveLocKey(raw);
        if (!string.IsNullOrWhiteSpace(text) && !B1WidgetResolvers.LooksLikeLocKey(text)) return text!;
        if (wordId > 0)
        {
            try
            {
                text = GSB1UIUtil.GetUIWordDescFText((EUIWordID)wordId)?.ToString();
                if (!string.IsNullOrWhiteSpace(text) && !B1WidgetResolvers.LooksLikeLocKey(text)) return text!;
            }
            catch (Exception ex) { A11yLog.Warning($"[NativeUnbind] localization: {ex.GetType().Name}"); }
        }
        return "名称暂不可用";
    }
}
