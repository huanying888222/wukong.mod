using System.Text.RegularExpressions;

namespace WkAccess.BM.Features.Reward
{
    /// <summary>只替身奖励规则的策略输入；名字清洗/真实 500ms 策略的回归仍由 RewardBoundaryCheck 覆盖。</summary>
    internal interface IAchievementSpeechPolicy
    {
        int MergeWindowMs { get; }
        int MaxRemembered { get; }
        bool IsUsableId(int achievementId);
        string? ChooseName(string? runtimeName, string? fallbackName);
        string StripDevNote(string? name);
        bool HasSpeakableName(string? name);
        string Compose(IEnumerable<string> names);
    }

    internal sealed class TestAchievementPolicy : IAchievementSpeechPolicy
    {
        public int MergeWindowMs { get; set; } = 30;
        public int MaxRemembered => 256;
        public bool IsUsableId(int id) => id > 0;
        public string? ChooseName(string? runtimeName, string? fallbackName)
            => string.IsNullOrEmpty(runtimeName) ? fallbackName : runtimeName;
        public string StripDevNote(string? name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            return Regex.Replace(name, @"\s*(请勿修改|勿改)\s*(id)?", "",
                RegexOptions.IgnoreCase).Trim().TrimEnd('，', '。', '、', '：', ':', '-', '—', ' ');
        }
        public bool HasSpeakableName(string? name) => !string.IsNullOrWhiteSpace(name);
        public string Compose(IEnumerable<string> names) => "成就达成：" + string.Join("、", names);
    }

    internal static class RewardRules
    {
        internal static readonly TestAchievementPolicy Achievements = new();
    }
}

public sealed class TestAchievementCatalog
{
    public readonly Dictionary<int, string?> Names = new();
    public void Reset()
    {
        Names.Clear();
        WkAccess.BM.Features.Reward.RewardRules.Achievements.MergeWindowMs = 30;
    }
}

public static class GameDBRuntime
{
    public static readonly Dictionary<int, string?> Achievements = new();
    public static string? GetAchievementDesc(int id)
        => Achievements.TryGetValue(id, out var name) ? name : null;
}

public static class DescText
{
    public static string? Read(string? value, string field) => value;
}

namespace WkAccess.BM.UI
{
    internal static class AchievementNameFallback
    {
        public static string? Get(int id) => null;
    }
}
