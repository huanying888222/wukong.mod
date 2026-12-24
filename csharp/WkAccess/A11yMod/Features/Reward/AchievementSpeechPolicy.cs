using WkAccess.BM.Features.Reward;

namespace WkAccess.A11yMod.Features.Reward;

/// <summary>
/// 成就播报的纯规则（Reward 组第一步整理）：
/// 同批合并窗口、已念记账上限、运行时名称与兜底名称的选择口径、
/// 开发备注剥离、以及整句「成就达成：A、B、C」的拼法。
/// <para>本类型不读取游戏数据、不持有队列、不创建计时器、不调用任何语音出口；
/// 数据读取仍由 BM 层完成，线程/计时/去重由 <c>BM.UI.AchievementAnnouncer</c> 持有。</para>
/// </summary>
internal sealed class AchievementSpeechPolicy : IAchievementSpeechPolicy
{
    /// <summary>攒稿窗口（毫秒）：同一瞬间完成的几条成就合成一句念。</summary>
    public int MergeWindowMs => 500;

    /// <summary>念过的 id 上限（超了清空重来，防呆不防漏）。</summary>
    public int MaxRemembered => 256;

    /// <summary>只认正整数成就 id。</summary>
    public bool IsUsableId(int achievementId) => achievementId > 0;

    /// <summary>运行时名字为空时才用内置中文名兜底；兜底表也没有就整条不播。</summary>
    public string? ChooseName(string? runtimeName, string? fallbackName)
    {
        if (!string.IsNullOrEmpty(runtimeName)) return runtimeName;
        return string.IsNullOrEmpty(fallbackName) ? null : fallbackName;
    }

    /// <summary>名字里的「请勿修改 id / 勿改 id」开发备注整段剥掉，并清尾部标点与空白。</summary>
    public string StripDevNote(string? name)
    {
        if (string.IsNullOrEmpty(name)) return "";
        if (name!.IndexOf("勿改", StringComparison.Ordinal) < 0
            && name.IndexOf("请勿", StringComparison.Ordinal) < 0)
            return name;
        var s = DevNoteRegex.Replace(name, "");
        return s.Trim().TrimEnd('，', '。', '、', '：', ':', '-', '—', ' ');
    }

    /// <summary>剥掉开发备注后是否还有可念的名字。</summary>
    public bool HasSpeakableName(string? name) => !string.IsNullOrEmpty(name);

    /// <summary>整句拼法：前缀 + 顿号连接（保持原有「成就达成：A、B、C」）。</summary>
    public string Compose(System.Collections.Generic.IEnumerable<string> names)
        => "成就达成：" + string.Join("、", names);

    static readonly System.Text.RegularExpressions.Regex DevNoteRegex =
        new(@"\s*(请勿修改|勿改)\s*(id|ID|Id|iD)?", System.Text.RegularExpressions.RegexOptions.Compiled);
}
