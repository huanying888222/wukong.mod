namespace WkAccess.BM.UI;

/// <summary>
/// AD659 第38项联合订阅适配：只在学生1的真实类型已合入后编译。
/// 本组不另挂剧情/字幕游戏钩子；只把学生1已经发出的事件转入口述处理器，
/// 并将其只读事实查询填入 NarrationStory。重复Install先Remove，DeInit成对Remove。
/// </summary>
internal static class NarrationStoryWiring
{
    private static bool _installed;

    internal static void Install()
    {
        Remove();
        NarrationStory.Bind(
            StoryEvents.IsStory,
            StoryEvents.TryMovie,
            () => StoryEvents.MediaActive,
            () => StoryEvents.HasTakeover,
            () => SubtitleSpeaker.Observing,
            () => CgSpeaker.CameraSequence,
            () => CgSpeaker.CameraReleased,
            SubtitleSpeaker.MatchesStoryCaption,
            SubtitleSpeaker.DescriptionAnchor);

        StoryMediaSignals.Reset += AudioDescriptionHandler.Reset;
        StoryMediaSignals.EnteredGame += AudioDescriptionHandler.EnteredGame;
        StoryMediaSignals.PageChanged += AudioDescriptionHandler.PageChanged;
        StoryMediaSignals.StoryBoundary += AudioDescriptionHandler.StoryBoundary;
        StoryMediaSignals.Closed += AudioDescriptionHandler.Closed;
        StoryMediaSignals.ChapterConfirmed += AudioDescriptionHandler.ChapterConfirmed;
        StoryMediaSignals.SequenceConfirmed += AudioDescriptionHandler.SequenceConfirmed;
        StoryMediaSignals.ChapterEnded += AudioDescriptionHandler.ChapterEnded;
        StoryMediaSignals.FilmSeeked += AudioDescriptionHandler.FilmSeeked;
        StoryMediaSignals.ChapterPauseChanged += AudioDescriptionHandler.ChapterPauseChanged;
        SubtitleSpeaker.StoryCaption += AudioDescriptionHandler.Caption;
        SubtitleSpeaker.StoryPageDestroyed += AudioDescriptionHandler.ReleaseCaptions;
        _installed = true;
    }

    internal static void Remove()
    {
        if (!_installed) return;
        _installed = false;
        StoryMediaSignals.Reset -= AudioDescriptionHandler.Reset;
        StoryMediaSignals.EnteredGame -= AudioDescriptionHandler.EnteredGame;
        StoryMediaSignals.PageChanged -= AudioDescriptionHandler.PageChanged;
        StoryMediaSignals.StoryBoundary -= AudioDescriptionHandler.StoryBoundary;
        StoryMediaSignals.Closed -= AudioDescriptionHandler.Closed;
        StoryMediaSignals.ChapterConfirmed -= AudioDescriptionHandler.ChapterConfirmed;
        StoryMediaSignals.SequenceConfirmed -= AudioDescriptionHandler.SequenceConfirmed;
        StoryMediaSignals.ChapterEnded -= AudioDescriptionHandler.ChapterEnded;
        StoryMediaSignals.FilmSeeked -= AudioDescriptionHandler.FilmSeeked;
        StoryMediaSignals.ChapterPauseChanged -= AudioDescriptionHandler.ChapterPauseChanged;
        SubtitleSpeaker.StoryCaption -= AudioDescriptionHandler.Caption;
        SubtitleSpeaker.StoryPageDestroyed -= AudioDescriptionHandler.ReleaseCaptions;
        NarrationStory.Unbind();
    }
}
