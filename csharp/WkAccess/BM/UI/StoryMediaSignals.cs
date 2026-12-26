using WkAccess.A11y;

namespace WkAccess.BM.UI;

/// <summary>
/// 第 36/37 项的事实出口。只在游戏原生回调或页面通知到点时发出，不保存订阅者、不自行轮询。
/// 画面口述（学生 2）只订这些事件；本文件不引用尚未交付的口述实现。
/// </summary>
internal static class StoryMediaSignals
{
    internal static event Action? Reset;
    internal static event Action? EnteredGame;
    internal static event Action<EnPageID, bool>? PageChanged;
    internal static event Action<int, int, bool>? StoryBoundary;
    internal static event Action<int, int>? Closed;
    internal static event Action<UIChapterMovie, string?>? ChapterConfirmed;
    internal static event Action<UISeqMediaPlayer, string>? SequenceConfirmed;
    internal static event Action<object>? ChapterEnded;
    internal static event Action<object>? FilmSeeked;
    internal static event Action<bool>? ChapterPauseChanged;

    internal static void NotifyReset() => Fire(Reset, "reset");
    internal static void NotifyEnteredGame() => Fire(EnteredGame, "entered-game");
    internal static void NotifyPageChanged(EnPageID page, bool active) => Fire(PageChanged, page, active, "page");
    internal static void NotifyStoryBoundary(int sequence, int movie, bool opening) =>
        Fire(StoryBoundary, sequence, movie, opening, "story-boundary");
    internal static void NotifyClosed(int sequence, int movie) => Fire(Closed, sequence, movie, "closed");
    internal static void NotifyChapterConfirmed(UIChapterMovie page, string? asset) =>
        Fire(ChapterConfirmed, page, asset, "chapter-confirmed");
    internal static void NotifySequenceConfirmed(UISeqMediaPlayer page, string asset) =>
        Fire(SequenceConfirmed, page, asset, "sequence-confirmed");
    internal static void NotifyChapterEnded(object page) => Fire(ChapterEnded, page, "chapter-ended");
    internal static void NotifyFilmSeeked(object page) => Fire(FilmSeeked, page, "film-seeked");
    internal static void NotifyChapterPauseChanged(bool paused) =>
        Fire(ChapterPauseChanged, paused, "pause");

    // One observer's exception must not suppress later observers or unwind into the game callback.
    private static void Fire(Action? signal, string source)
    {
        if (signal == null) return;
        foreach (Action handler in signal.GetInvocationList())
        {
            try { handler(); }
            catch (Exception ex) { Warn(source, ex); }
        }
    }

    private static void Fire<T>(Action<T>? signal, T value, string source)
    {
        if (signal == null) return;
        foreach (Action<T> handler in signal.GetInvocationList())
        {
            try { handler(value); }
            catch (Exception ex) { Warn(source, ex); }
        }
    }

    private static void Fire<T1, T2>(Action<T1, T2>? signal, T1 first, T2 second, string source)
    {
        if (signal == null) return;
        foreach (Action<T1, T2> handler in signal.GetInvocationList())
        {
            try { handler(first, second); }
            catch (Exception ex) { Warn(source, ex); }
        }
    }

    private static void Fire<T1, T2>(Action<T1, T2, bool>? signal, T1 first, T2 second, bool flag, string source)
    {
        if (signal == null) return;
        foreach (Action<T1, T2, bool> handler in signal.GetInvocationList())
        {
            try { handler(first, second, flag); }
            catch (Exception ex) { Warn(source, ex); }
        }
    }

    private static void Warn(string source, Exception ex) =>
        A11yLog.Warning($"[StoryMedia] {source} 观察者异常: {ex.GetType().Name}");
}
