using WkAccess.BM.Features.Reward;

namespace WkAccess.A11yMod.Features.Reward;

internal sealed class RewardComposition : IRewardPolicies
{
    static readonly RewardComposition Instance = new();
    internal static void Install() => RewardRules.Install(Instance);

    public IProgressRewardPolicy Progress { get; } = new ProgressRewardPolicy();
    public IDropSpeechPolicy Drops { get; } = new DropSpeechPolicy();
    public IAchievementSpeechPolicy Achievements { get; } = new AchievementSpeechPolicy();
    public IPopupTextPolicy Popup { get; } = new PopupTextPolicy();
    public IGuideTipSpeechPolicy Guide { get; } = new GuideTipSpeechPolicy();
    public IChapterCardSpeechPolicy Chapters { get; } = new ChapterCardSpeechPolicy();
    public IGourdReplyPolicy Gourd { get; } = new GourdReplyPolicy();
}
