using WkAccess.BM.Features.Reward;

namespace WkAccess.A11yMod.Features.Reward;

/// <summary>决定进度来源、合句时机和顺序。计时器和待念内容由调用方唯一持有。</summary>
internal sealed class ProgressRewardPolicy : IProgressRewardPolicy
{
    public ProgressSource? SourceFor(ProgressPart part, int r, int oldValue, int newValue)
    {
        if (r == 206 || newValue <= oldValue) return null;
        if (part == ProgressPart.Xp && r != 114) return null;
        if (part == ProgressPart.Talent && r == 105) return null;
        return r == 114 ? ProgressSource.Meditation : ProgressSource.Level;
    }

    public bool ShouldFlush(ProgressSource? current, ProgressSource next)
        => current != null && current != next;

    public string? Compose(bool med, string? xp, string? lv, string? tp)
    {
        var parts = new List<string>();
        if (med)
        {
            if (xp != null) parts.Add(xp);
            if (tp != null) parts.Add(tp);
            if (lv != null) parts.Add(lv);
        }
        else
        {
            if (lv != null) parts.Add(lv);
            if (tp != null) parts.Add(tp);
        }
        return parts.Count == 0 ? null : string.Join("，", parts);
    }

    public string XpGain(int delta) => $"获得经验{delta}";

    public string LevelGain() => "等级提升";

    public string TalentGain(int delta) => $"灵光点 +{delta}";
}
