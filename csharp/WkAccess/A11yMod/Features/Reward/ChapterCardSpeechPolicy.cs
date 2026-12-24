using WkAccess.BM.Features.Reward;

namespace WkAccess.A11yMod.Features.Reward;

/// <summary>
/// 章节卡片念法规则（第一步整理）：「序章」单独一句；「第X章，章名」。
/// <para>章表读取、去重窗口与主动播报时机仍由 <c>BM.UI.ChapterCardAnnouncer</c> 持有；
/// 本类型只决定念出来的字。</para>
/// </summary>
internal sealed class ChapterCardSpeechPolicy : IChapterCardSpeechPolicy
{
    public string Wording(int chapterId, string? chapterName)
    {
        if (chapterId <= 1)
            return string.IsNullOrEmpty(chapterName) ? "序章" : $"序章，{chapterName}";

        int n = chapterId / 10;
        if (n <= 0) return "";   // 认不出第几章就不猜
        string num = CnNumber(n);
        return string.IsNullOrEmpty(chapterName) ? $"第{num}章" : $"第{num}章，{chapterName}";
    }

    static string CnNumber(int n) => n switch
    {
        1 => "一",
        2 => "二",
        3 => "三",
        4 => "四",
        5 => "五",
        6 => "六",
        7 => "七",
        8 => "八",
        9 => "九",
        10 => "十",
        _ => n.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };
}
