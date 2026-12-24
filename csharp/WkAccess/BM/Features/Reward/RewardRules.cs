namespace WkAccess.BM.Features.Reward;

internal enum ProgressSource { Meditation, Level }
internal enum ProgressPart { Xp, Level, Talent }

internal interface IProgressRewardPolicy
{
    ProgressSource? SourceFor(ProgressPart part, int r, int oldValue, int newValue);
    bool ShouldFlush(ProgressSource? current, ProgressSource next);
    string? Compose(bool med, string? xp, string? lv, string? tp);
    string XpGain(int delta);
    string LevelGain();
    string TalentGain(int delta);
}

internal interface IDropSpeechPolicy
{
    bool CanSubmit(bool force, bool bannerShowing);
    bool AcceptKey(HashSet<string> seen, string key);
    bool IsSpiritExit(int? id);
    string MiddlePrefix { get; }
    string SpiritPrefix { get; }
    string BuildListGainText(string name, string? displayedNum);
    string BuildStackGainText(string name, int num);
    string BuildSlotKey(int slotIndex, string gainText);
    string BuildMiddleKey(string gainText);
    string BuildSpiritKey(string gainText);
    string SlotPrefix(int slotIndex);
    string PendingText(string key);
    string ComposeBatch(System.Collections.Generic.IReadOnlyList<string> pending);
    bool IsConfirmedExitState(string? state);
    bool IsSlotActive(string? state, bool isShow);
}

internal interface IAchievementSpeechPolicy
{
    int MergeWindowMs { get; }
    int MaxRemembered { get; }
    bool IsUsableId(int achievementId);
    string? ChooseName(string? runtimeName, string? fallbackName);
    string StripDevNote(string? name);
    bool HasSpeakableName(string? name);
    string Compose(System.Collections.Generic.IEnumerable<string> names);
}

internal interface IPopupTextPolicy
{
    bool IsPlaceholder(string? text);
    bool IsPlaceholderPiece(string? piece);
}

internal interface IGuideTipSpeechPolicy
{
    int DedupMs { get; }
    bool IsNormalGroup(string? groupType);
    bool IsDuplicate(string? lastText, int lastAt, string? text, int now);
    string? Compose(System.Collections.Generic.IReadOnlyList<string> parts);
}

internal interface IChapterCardSpeechPolicy
{
    string Wording(int chapterId, string? chapterName);
}

internal interface IGourdReplyPolicy
{
    string Compose(float hpDiff, float mpDiff, int drinkLeft);
}

internal interface IRewardPolicies
{
    IProgressRewardPolicy Progress { get; }
    IDropSpeechPolicy Drops { get; }
    IAchievementSpeechPolicy Achievements { get; }
    IPopupTextPolicy Popup { get; }
    IGuideTipSpeechPolicy Guide { get; }
    IChapterCardSpeechPolicy Chapters { get; }
    IGourdReplyPolicy Gourd { get; }
}

/// <summary>安装只含规则的只读实现。生命周期状态、订阅与队列均不随安装复制。</summary>
internal static class RewardRules
{
    static IRewardPolicies? _current;
    static IRewardPolicies Current => _current ?? throw new InvalidOperationException("Reward rules not installed");
    internal static void Install(IRewardPolicies policies) => _current = policies;

    internal static IProgressRewardPolicy Progress => Current.Progress;
    internal static IDropSpeechPolicy Drops => Current.Drops;
    internal static IAchievementSpeechPolicy Achievements => Current.Achievements;
    internal static IPopupTextPolicy Popup => Current.Popup;
    internal static IGuideTipSpeechPolicy Guide => Current.Guide;
    internal static IChapterCardSpeechPolicy Chapters => Current.Chapters;
    internal static IGourdReplyPolicy Gourd => Current.Gourd;
}
