using System.Diagnostics;
using UnrealEngine.MediaAssets;
using UnrealEngine.Plugins.BinkMediaPlayer;
using WkAccess.A11y;
using WkAccess.A11yMod;

namespace WkAccess.BM.UI;

internal static partial class AudioDescriptionHandler
{
    private sealed class Chapter
    {
        internal readonly WeakReference<MovieInstance>? Owner;
        internal readonly WeakReference<GSUIPage>? Film;
        internal WeakReference<UBinkMediaPlayer>? Bink;
        internal double BinkFrameSeconds;
        internal readonly int Parent;
        internal Chapter? Behind;
        internal HashSet<string> Delivered = new();
        internal readonly int Id, Movie;
        internal readonly string Kind;
        internal readonly int Epoch = _generation;
        internal readonly EMoviePlayState State;
        internal string? Asset;
        internal string? FilmSource;
        internal int Length, Previous = -1, Samples;
        internal long Cost, Max;
        internal bool AwaitingGame, Jumping, Hidden, Covered, Paused, Checked;
        internal ChapterDescriptions.Playback? Track;
        internal bool Conditional;
        internal WeakReference<VISubfixItem>? Widget;
        internal ChapterGaps.Gap? Anchor;
        internal int ShownAt = -1, ConsumedHide = -1;
        internal Chapter(MovieInstance owner, EMoviePlayState state, string kind)
        {
            Owner = new(owner);
            Id = owner.SequenceId;
            Movie = owner.MovieId;
            State = state;
            Kind = kind;
        }
        internal Chapter(GSUIPage page, int id, string kind, string asset, int parent = 0, int movie = 0)
        {
            Film = new(page);
            Parent = parent;
            Movie = movie;
            Id = id;
            Kind = kind;
            Asset = asset;
        }
        internal bool Matches(int sequence, int movie) => Movie == movie &&
            (Owner != null ? Id == sequence : Parent > 0 && Parent == sequence);
        internal bool Owns(MovieInstance owner) => Owner != null && Matches(owner.SequenceId, owner.MovieId) &&
            Owner!.TryGetTarget(out var existing) && ReferenceEquals(owner, existing);
    }

    private static ChapterDescriptions? _chapters;
    private static ChapterGaps? _gaps, _edges;
    // FeedbackLine is an optional observer, never a log file or a budgeted trace.
    private static bool ChapterTraceRequested => HasFeedback;

    // A real story notification may arrive before the player has a camera. It is
    // useful for finding holes but cannot bind a cue or start a playback clock.
    private static bool Eligible(int id, int movie) =>
        id > 0 && movie >= 0 && id != DescriptionBank.TrialSequence && id != DescriptionBank.NextSequence &&
        id != DescriptionBank.Clash && id != DescriptionBank.Shoulder && !(id >= 1103000 && id < 1104000);

    internal static void StoryBoundary(int id, int movie, bool opening)
    {
        if (!_running || !Enabled || !Eligible(id, movie) || !HasFeedback) return;
        try
        {
            if (!FThreading.IsInGameThread() || !GameWindow.IsForeground() ||
                !Chinese(UInternationalizationLibrary.GetCurrentLanguage())) return;
            PublishFeedback($"[Description] chapter kind=story id={id} instance={movie} event={(opening ? "open" : "close")}");
        }
        catch (Exception ex) { NarrationLog.WarningLimited("description:story-boundary", ex); }
    }

    private static Chapter? _chapter;
    private static GameFrameTick.Entry? _chapterRequest, _chapterTick;
    private static readonly System.Reflection.MethodInfo? MediaPlayerGetter =
        AccessTools.Method(typeof(GSUIView), "GetMediaPlayer");

    private static void LogChapter(Chapter c, string message)
    {
        // 导出格式只收根过场；内嵌影片仍正常播放，但其细项不冒充根场景记录。
        if (c.Parent != 0 || !HasFeedback) return;
        PublishFeedback($"[Description] chapter kind={c.Kind} id={c.Id} instance={c.Movie} {message}");
    }

    private static bool BeginChapter(MovieInstance owner, EMoviePlayState state)
    {
        int id = owner.SequenceId;
        if (!Eligible(id,owner.MovieId)) return false;
        var kind = state == EMoviePlayState.StartSequencePlaying ? "start" : "cut";
        bool fixedTrack = _chapters?.Contains(kind, id) == true;
        bool conditional = !fixedTrack && kind=="start" &&
            (_gaps?.Contains(id)==true || _edges?.Contains(id)==true);
        if (!fixedTrack && !conditional) return false;
        _chapter = new Chapter(owner, state, kind) { Conditional=conditional };
        QueueChapter("begin");
        return true;
    }

    private static void BeginFilm(UIChapterMovie page, int id, string asset, DSChapterMovie data)
    {
        var state = AccessTools.Field(page.GetType(), "BinkMediaPlayState")?.GetValue(page);
        string kind = state is EGSBinkMediaPlayState.Playing ? "bink" : "media";
        if (_chapters?.Accepts(kind, id, asset) != true) return;
        EndShot();
        CloseChapter("new-film");
        _chapter = new Chapter(page, id, kind, asset);
        if (HasFeedback)
        {
            _chapter.FilmSource = FormattableString.Invariant($"confirmed source={data.OpenSource.Value} from={data.GetStartTime()} to={data.GetEndTime()} asset={asset}");
            LogChapter(_chapter, _chapter.FilmSource);
        }
        QueueChapter("film");
    }

    private static int SequenceMediaId(UISeqMediaPlayer page) =>
        (AccessTools.Field(typeof(UISeqMediaPlayer), "DataStore")?.GetValue(page) as DSSeqMediaPlayer)?.MediaId?.Value ?? 0;

    internal static void SequenceConfirmed(UISeqMediaPlayer page, string asset)
    {
        if (!_running || !ObserveCurrent || _chapters == null || !FThreading.IsInGameThread() ||
            !GameWindow.IsForeground() || !NarrationStory.MediaActive) return;
        int id = SequenceMediaId(page);
        int parent = 0, movie = -1;
        foreach (int sequence in _chapters.Parents(id))
        {
            if (!NarrationStory.TryMovie(sequence, out var active)) continue;
            if (parent != 0) return;
            parent = sequence;
            movie = active;
        }
        if (parent == 0 || _chapter != null && !_chapter.Matches(parent, movie)) return;
        var state = AccessTools.Field(typeof(UISeqMediaPlayer), "BinkMediaPlayState")?.GetValue(page);
        string kind = state is EGSBinkMediaPlayState.Playing ? "bink" : "media";
        if (!_chapters.Accepts(kind, id, asset) || _chapter?.Film != null) return;
        var c = new Chapter(page, id, kind, asset, parent, movie);
        if (_chapter != null)
        {
            SuspendChapter("embedded");
            c.Behind = _chapter;
            c.Delivered = _chapter.Delivered;
        }
        _chapter = c;
        QueueChapter("film");
    }

    internal static void ChapterEnded(object page)
    {
        if (_chapter?.Film?.TryGetTarget(out var current) != true || !ReferenceEquals(page, current)) return;
        var behind = _chapter.Behind;
        _chapter.Behind = null;
        CloseChapter("film-end");
        if (behind == null) return;
        if (behind.Epoch != _generation || !NarrationStory.IsStory(behind.Id, behind.Movie))
        {
            behind.Track?.Retire();
            return;
        }
        _chapter = behind;
        // The embedded page may have received both edges of a fade or only its end.
        behind.Hidden = GameState.IsPageOpen((int)EnPageID.BlackOut);
        behind.Covered = _blocking.Any(p => CoversChapter(behind,p) && GameState.IsPageOpen((int)p));
        if (!behind.Covered) QueueChapter("film-return");
    }

    private static void SuspendChapter(string reason)
    {
        GameFrameTick.Unregister(_chapterRequest);
        GameFrameTick.Unregister(_chapterTick);
        _chapterRequest = _chapterTick = null;
        if (_chapter == null) return;
        // Keep an already validated gap through a pause. Caption changes still retire it.
        if (_chapter.Conditional && (_chapter.Track == null ||
            reason is not ("muted" or "pause" or "paused" or "world-pause"))) EndGap(_chapter);
        ClearVoice();
        if (reason == "pause") _chapter.Paused = true;
        if (HasFeedback) LogChapter(_chapter, $"event={reason} last={_chapter.Previous}");
    }

    private static void CloseChapter(string reason)
    {
        if (_chapter is not Chapter c) return;
        _speakers.Clear();
        SuspendChapter(reason);
        c.Track?.Retire();
        c.Behind?.Track?.Retire();
        if (c.Samples != 0)
        {
            double us = 1000000d / Stopwatch.Frequency;
            if (HasFeedback && c.Parent == 0)
                LogChapter(c, FormattableString.Invariant($"samples={c.Samples} meanUs={us * c.Cost / c.Samples:F1} maxUs={us * c.Max:F1}"));
        }
        _chapter = null;
    }

    internal static void ChapterPauseChanged(bool paused)
    {
        if (_chapter == null) { if (!paused) ResumeOpening(); return; }
        if (paused) SuspendChapter("world-pause");
        else QueueChapter("world-resume");
    }

    internal static void FilmSeeked(object page)
    {
        if (_chapter?.Film?.TryGetTarget(out var current) != true || !ReferenceEquals(page, current)) return;
        _speakers.Clear();
        SuspendChapter("sync");
        _chapter.Jumping = true;
        QueueChapter("seek");
    }

    private static void ChapterJump(bool marked, bool direct = false)
    {
        if (_chapter == null) return;
        _speakers.Clear();
        SuspendChapter(marked ? "marked" : "skip");
        _chapter.Jumping = true;
        if (marked || direct) QueueChapter("landed");
    }

    private static bool CoversChapter(Chapter c, EnPageID page) =>
        page == EnPageID.LoadingAdaptor || page == EnPageID.SeqMediaPlayer && c.Parent == 0 ||
        page == EnPageID.ChapterMovie && (c.Film == null || c.Parent != 0);

    private static void ChapterPageChanged(EnPageID page, bool active)
    {
        if (_chapter is not Chapter c) return;
        if (!active && c.Film != null &&
            page == (c.Parent == 0 ? EnPageID.ChapterMovie : EnPageID.SeqMediaPlayer))
        {
            if (c.Film.TryGetTarget(out var ended)) ChapterEnded(ended);
            else CloseChapter("page-end");
            return;
        }
        if (page is EnPageID.Confirm or EnPageID.ConfirmThree)
        {
            if (active) SuspendChapter("confirm");
            else QueueChapter("dismiss");
        }
        else if (page == EnPageID.BlackOut)
        {
            if (active) { c.Hidden = true; SuspendChapter("blackout"); }
            else if (c.Hidden) { c.Hidden = false; QueueChapter("visible"); }
        }
        else if (active && page == EnPageID.Death) CloseChapter("death");
        else if (CoversChapter(c, page))
        {
            // An overlay arrived during 10101101 while the story continued.
            // Hold the cursor, never the clock. A genuine end still retires the owner.
            if (active)
            {
                c.Covered = true;
                SuspendChapter("overlay-" + page);
            }
            else if (c.Covered && !_blocking.Any(p => CoversChapter(c, p) && GameState.IsPageOpen((int)p)))
            {
                c.Covered = false;
                QueueChapter("uncover-" + page);
            }
        }
    }

    // A new subtitle, an interruption or a page change invalidates both sides of
    // the previous caption. Keep the consumed marker when seeking backwards.
    private static void EndGap(Chapter c)
    {
        GameFrameTick.Unregister(_chapterRequest);
        GameFrameTick.Unregister(_chapterTick);
        _chapterRequest = _chapterTick = null;
        c.Widget = null;
        c.Anchor = null;
        c.ShownAt = -1;
        c.Track?.Retire();
        c.Track = null;
    }

    private static void ChapterGap(VISubfixItem item)
    {
        if (_chapter is { Conditional:true } c &&
            (c.Widget == null || !c.Widget.TryGetTarget(out var widget) || !ReferenceEquals(widget,item) ||
             c.Anchor == null))
            EndGap(c);
        QueueChapter("gap");
    }

    private static void ChapterCaption(VISubfixItem item)
    {
        if (_chapter is not Chapter c) return;
        if (c.Conditional) EndGap(c);
        else if (!HasFeedback) return;
        try
        {
            var anchor = NarrationStory.DescriptionAnchor(item);
            if (string.IsNullOrEmpty(anchor)) return;
            if (c.Conditional) c.Widget = new WeakReference<VISubfixItem>(item);
            QueueChapter("caption " + anchor);
        }
        catch (Exception ex) { NarrationLog.WarningLimited("description:anchor", ex); }
    }

    // A single post-event dispatch for localization. A trace alone never registers a clock.
    private static void QueueChapter(string reason)
    {
        if (_chapter is not Chapter c) return;
        if (reason == "resume") c.Paused = false;
        if (!Enabled || c.Paused || c.Hidden || c.Covered || _chapterRequest != null) return;
        // 固定轨道在没有观察者时不另加一次性任务；有 FeedbackLine 时允许发出
        // begin/seek/stop 等真实事件。条件缺口本身始终依赖 caption/gap 事件。
        if (!c.Conditional && !HasFeedback &&
            (c.Checked && (c.Track == null || c.Track.Finished) || _chapterTick != null)) return;
        GameFrameTick.Entry? request = null;
        request = GameFrameTick.Register("A08 chapter event", 1, () =>
        {
            GameFrameTick.Unregister(request);
            if (!ReferenceEquals(request, _chapterRequest) || !ReferenceEquals(c, _chapter)) return;
            _chapterRequest = null;
            CheckChapter(c, reason);
        });
        _chapterRequest = request;
    }

    private static bool Position(Chapter c, out int ms, out int length)
    {
        ms = length = -1;
        if (c.Owner != null)
        {
            if (!c.Owner.TryGetTarget(out var owner) || owner == null || owner.IsDestroyed || !c.Owns(owner) ||
                !NarrationStory.IsStory(c.Id, c.Movie) || NarrationStory.MediaActive || NarrationStory.CameraReleased ||
                NarrationStory.CameraSequence != c.Id || owner.FastForwardSkipStage != 0 ||
                !(owner.IsInState(c.State) || (!c.Conditional && owner.IsInState(EMoviePlayState.Skipping))))
                return false;
            var player = owner.BetaGetSequencePlayer();
            if (player == null || player.IsDestroyed || !player.IsPlaying()) return false;
            var seq = player.GetSequence();
            if (seq == null || seq.IsDestroyed) return false;
            var path = seq.GetPathName();
            if (string.IsNullOrEmpty(path) || (c.Asset != null && c.Asset != path)) return false;
            c.Asset = path;
            var start = UGSE_SequencerFuncLib.FQualifiedTimeAsSeconds(player.GetStartTime());
            var current = UGSE_SequencerFuncLib.FQualifiedTimeAsSeconds(player.GetCurrentTime());
            if (owner.IsInState(EMoviePlayState.Skipping) && (owner.Skip2Time <= 0 || current < owner.Skip2Time)) return false;
            return Times(current - start,
                UGSE_SequencerFuncLib.FQualifiedTimeAsSeconds(player.GetEndTime()) - start, out ms, out length);
        }
        if (!NarrationStory.MediaActive || !c.Film!.TryGetTarget(out var page) || !Visible(page)) return false;
        if (page is UISeqMediaPlayer embedded)
        {
            if (c.Parent == 0 || !NarrationStory.IsStory(c.Parent, c.Movie) || SequenceMediaId(embedded) != c.Id)
                return false;
        }
        else if (AccessTools.Field(typeof(UIChapterMovie), "ChapterMovieData")?.GetValue(page) is not DSChapterMovie data ||
            data.MovieId.Value != c.Id || data.OpenSource.Value is not (EOpenSource.ChapterMovie or EOpenSource.Ending))
            return false;
        if (c.Kind == "bink")
        {
            if (AccessTools.Field(page.GetType(), "BinkMediaPlayState")?.GetValue(page) is not EGSBinkMediaPlayState.Playing ||
                AccessTools.Field(page.GetType(), "BinkMediaPlayer")?.GetValue(page) is not UBinkMediaPlayer bink ||
                bink.IsDestroyed || AccessTools.Field(page.GetType(), "BinkMediaFrameRateDiv")?.GetValue(page) is not double step ||
                AccessTools.Field(page.GetType(), "BinkMediaTotalFrames")?.GetValue(page) is not int frames)
                return false;
            if (c.Bink==null) c.Bink=new WeakReference<UBinkMediaPlayer>(bink);
            else if (!c.Bink.TryGetTarget(out var currentBink) || !ReferenceEquals(currentBink,bink)) return false;
            c.BinkFrameSeconds = step;
            return Times(UGSE_EngineFuncLib.GetBinkMediaPlayerCurFrame(bink) * step, frames * step, out ms, out length);
        }
        if (MediaPlayerGetter?.Invoke(page, null) is not UMediaPlayer media || media.IsDestroyed || !media.IsPlaying())
            return false;
        return Times(UGSE_EngineFuncLib.GetMediaPlayerTime(media), UGSE_EngineFuncLib.GetMediaPlayerDuartion(media),
            out ms, out length);
    }

    private static bool Times(double current, double end, out int ms, out int length)
    {
        ms = length = -1;
        if (!(current >= 0 && current < end && end < int.MaxValue / 1000d)) return false;
        ms = (int)(current * 1000);
        length = (int)Math.Round(end * 1000);
        return ms < length;
    }

    private static void CheckChapterLine(Chapter c, ChapterDescriptions.Playback track, int ms, int last)
    {
        int before = track.Index;
        track.Prepare(ms);
        int due = track.Index;
        string? result = null;
        try
        {
            if (track.Finished || ms <= last || ms < track.Current.Start) return;
            var task = track.Pending;
            if (!task.IsCompleted || (NarrationEnabled && VoiceBusy(ms))) return;
            result = "failed";
            var line = task.GetAwaiter().GetResult();
            var readerText = track.Current.ReaderText;
            bool first = _chapters?.IsLinked(track.Current.Hash) != true || c.Delivered.Add(track.Current.Hash);
            track.Advance();
            result = !first || _captions.Count != 0 || DialogueActive() || A11yTolk.IsSpeaking() ? "busy" :
                !Output(line, readerText) ? "failed" :
                NarrationEnabled ? "voice" : "reader";
            track.Prepare(ms);
        }
        finally
        {
            // Only final outcomes, after dispatch. Pending audio may still fit the current window.
            if (HasFeedback && c.Parent == 0)
            {
                for (int i = before; i < due; i++)
                    LogChapter(c, $"cue={track.StartAt(i)} at={ms} result=missed");
                if (result != null)
                    LogChapter(c, $"cue={track.StartAt(due)} at={ms} result={result}");
            }
        }
    }

    private static void CheckChapter(Chapter c, string? reason)
    {
        long began = Stopwatch.GetTimestamp();
        try
        {
            if (!_running || !Enabled || c.Epoch != _generation || !FThreading.IsInGameThread() ||
                !GameWindow.IsForeground()) { CloseChapter("inactive"); return; }
            if (A11yTolk.Suppressed) { SuspendChapter("muted"); return; }
            if (GameState.IsPageOpen((int)EnPageID.BlackOut))
            {
                c.Hidden = true;
                SuspendChapter("blackout");
                return;
            }
            if (c.Owner != null && !GameState.IsInGame)
            {
                if (reason == null) CloseChapter("left-game");
                else c.AwaitingGame = true;
                return;
            }
            c.AwaitingGame = false;
            if (GameState.IsPageOpen((int)EnPageID.Confirm) || GameState.IsPageOpen((int)EnPageID.ConfirmThree))
            { SuspendChapter("confirm"); return; }
            if (GameState.IsPageOpen((int)EnPageID.Death)) { CloseChapter("death"); return; }
            foreach (var page in _blocking)
            {
                if (!CoversChapter(c, page) || !GameState.IsPageOpen((int)page)) continue;
                c.Covered = true;
                SuspendChapter("blocked-" + page);
                return;
            }
            var pause = BGW_PauseGameMgr.Get(GSG.Context);
            if (pause == null || pause.IsDestroyed) { CloseChapter("pause-owner"); return; }
            if (pause.IsBattlePaused || pause.IsInAnyPauseEvent())
            {
                SuspendChapter("paused");
                return;
            }
            var language = UInternationalizationLibrary.GetCurrentLanguage();
            if (!Chinese(language)) { CloseChapter("language"); return; }
            if (c.Kind == "media" && c.Film!.TryGetTarget(out var film) &&
                AccessTools.Field(film.GetType(), "Sync_IsSeeking")?.GetValue(film) is true)
            { SuspendChapter("seeking"); return; }
            if (!Position(c, out int ms, out int length))
            {
                if (reason != null && HasFeedback && c.Parent == 0)
                    LogChapter(c, $"event={reason} unavailable asset={c.Asset}");
                // The last frame may precede EDMovieDoEnd. Leave the parent
                // suspended until the native end/page event hands it back.
                if (c.Parent != 0) SuspendChapter("embedded-unavailable");
                else if (reason == null) CloseChapter("lost-player");
                return;
            }
            if (reason != null && HasFeedback && c.Parent == 0)
                LogChapter(c, $"event={reason} ms={ms} length={length} lang={language} asset={c.Asset}");
            // A resume, seek or uncovered page must never arm the pre-caption track.
            bool freshStart = c.Conditional && !c.Checked && reason=="begin" && !c.Jumping && _captions.Count==0;
            if (!c.Checked)
            {
                if (!c.Conditional) c.Track = _chapters?.Match(c.Kind, c.Id, c.Asset!, length);
                c.Length = length;
                c.Checked = true;
            }
            if (c.Length != length) { CloseChapter("changed"); return; }
            if (ms < c.Previous && !c.Jumping)
            {
                // DoTickForBink corrects frames directly, without OnSeekComplete.
                // Position already matched the page, movie, player and frame range.
                if (c.Bink==null) { CloseChapter("changed"); return; }
                ClearVoice();
                c.Jumping=true;
            }
            if (c.Jumping)
            {
                // A backwards media correction never rewinds the spoken-line cursor.
                c.Previous = -1;
                _captions.RemoveAll(x => !x.Item.TryGetTarget(out var item) || !item.IsSubfixInShowing() ||
                    item.GetOwnerPage() is not GSUIPage page || !Visible(page));
                c.Jumping = false;
            }
            if (reason != null && _chapterTick != null) return;
            int last = c.Previous;
            c.Previous = ms;
            if (freshStart)
            {
                c.Track = _edges?.Begin(c.Id, c.Asset!, length, ms);
            }
            else if (c.Conditional && c.Track == null && reason != null)
            {
                if (c.Widget==null || !c.Widget.TryGetTarget(out var widget) ||
                    widget.GetOwnerPage() is not GSUIPage owner || !Visible(owner)) return;
                if (reason.StartsWith("caption ",StringComparison.Ordinal))
                {
                    string anchor = reason.Substring(8);
                    if (_captions.Count==1 && NarrationStory.DescriptionAnchor(widget)==anchor)
                    {
                        c.Anchor = _gaps?.Match(c.Id,c.Asset!,length,anchor,ms,c.ConsumedHide) ??
                            _edges?.Match(c.Id,c.Asset!,length,anchor,ms,c.ConsumedHide);
                        c.ShownAt = ms;
                    }
                    return;
                }
                if (reason!="gap" || c.Anchor is not ChapterGaps.Gap gap) return;
                c.Anchor = null;
                c.Widget = null;
                if (_captions.Count!=0 || widget.IsSubfixInShowing() || ms<=last) return;
                c.Track = gap.Catalog.Open(gap,c.ShownAt,ms);
                if (c.Track!=null) c.ConsumedHide = gap.Hide;
            }
            var track = c.Track;
            if (track == null || track.Finished) return;
            CheckChapterLine(c, track, ms, last);
            if (track.Finished)
            {
                GameFrameTick.Unregister(_chapterTick);
                _chapterTick = null;
            }
            else if (_chapterTick == null)
            {
                _chapterTick = GameFrameTick.Register("A08 chapter", OpeningInterval, () =>
                {
                    if (_chapterTick != null && ReferenceEquals(c, _chapter) && c.Epoch == _generation) CheckChapter(c, null);
                });
                _chapterTick.NextDueMs = NarrationClock.Now + OpeningInterval;
            }
            // After a caption, use only the window already intersected by ChapterGaps.Open.
            if (!track.Finished && _chapterTick!=null && (c.Film!=null || c.Conditional))
            {
                int delay=NextChapterCheck(ms,track.Current.Start,track.Current.Latest,
                    afterCaption:c.Conditional && c.ConsumedHide>=0, binkFrameSeconds:c.BinkFrameSeconds);
                if (delay>OpeningInterval) _chapterTick.NextDueMs=NarrationClock.Now+delay;
            }
        }
        catch (Exception ex)
        {
            CloseChapter("failure");
            Failed = true;
            NarrationLog.WarningLimited("description:chapter-position", ex);
        }
        finally
        {
            long cost = Stopwatch.GetTimestamp() - began;
            c.Samples++;
            c.Cost += cost;
            c.Max = Math.Max(cost, c.Max);
        }
    }

    // If two ordinary samples would straddle a short window, postpone the
    // earlier one. Always read the real player again before dispatching.
    internal static int NextChapterCheck(int position,int start,int latest,bool afterCaption=false,double binkFrameSeconds=0)
    {
        int until=start-position;
        int width=latest-start;
        const int frameAllowance=42; // one frame at 24 fps, rounded up
        // A game tick can be rounded up by one frame while Bink reports the
        // last decoded video frame. At 24 fps a 336 ms step can span 375 ms.
        int videoFrame = (int)Math.Ceiling(Math.Min(frameAllowance,1000*binkFrameSeconds));
        if (width>=OpeningInterval+frameAllowance+videoFrame ||
            until<OpeningInterval-videoFrame || until>=2*OpeningInterval)
            return OpeningInterval;
        int margin=width/2;
        // The current decoded frame can already be nearly one frame old.
        // Leave room for that age and the next game tick on short Bink cues.
        if (videoFrame>0)
            margin=Math.Min(margin,Math.Max(1,width-videoFrame-frameAllowance));
        if (afterCaption)
        {
            // Times truncates fractional milliseconds. If the next ordinary tick
            // could be the only frame in range, keep it eligible despite rounding.
            // CheckChapterLine still requires the actual position to be in range.
            bool near=until<=OpeningInterval+frameAllowance;
            if (near && width<frameAllowance) return Math.Max(OpeningInterval,until-1);
            // Reserve a frame before centering. Further out, allow one millisecond
            // for truncation when the window has room.
            int minimum=!near && width>0 ? 1 : 0;
            margin=Math.Max(minimum,(width-frameAllowance)/2);
        }
        int target=until+Math.Min(frameAllowance,margin);
        // Capping Bink at two ticks can land on the frame immediately before
        // the window. Keep the existing cap for continuous player clocks.
        if (videoFrame>0) return Math.Max(OpeningInterval,target);
        return width>=OpeningInterval ? Math.Min(target,2*OpeningInterval) : target;
    }
}
