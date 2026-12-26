using WkAccess.A11y;
using WkAccess.A11yMod;

namespace WkAccess.BM.UI;

/// <summary>
/// 第38/39项：已确认的剧情片段在游戏帧上局部检查进度，输出批准的中文画面口述。
/// 只在片段内登记帧任务；退出、暂停、跳过、换页或关闭时撤销。没有常驻轮询线程。
/// 本地 WAV 是唯一自动录音输出；关闭旁白时经现有主读屏出口朗读同一文案。
/// </summary>
internal static partial class AudioDescriptionHandler
{
    private sealed class Shot
    {
        internal readonly WeakReference<MovieInstance> Owner;
        internal readonly int Sequence, Movie, Epoch;
        internal readonly EMoviePlayState State;
        internal readonly HashSet<DescriptionBank.Cue> Played = new();
        internal string? Asset;
        internal readonly DescriptionBank.Part? Part;
        internal int Origin, Previous, NextLine, Limit;
        internal bool HasDialogue => Part != null && Part != _bank.Intro;
        internal int CaptionCount;
        internal bool UnderCaption;
        internal bool WaitingForGame, WaitingForFade;
        internal bool AfterSkip, LogoVisible;
        internal bool Closing => Sequence == 1103031 && Part == _bank.Finale && PrologueTrial;
        internal int PriorEnd;

        internal Shot(MovieInstance owner, EMoviePlayState state, DescriptionBank.Part? part)
        {
            Owner = new WeakReference<MovieInstance>(owner);
            Sequence = owner.SequenceId;
            Movie = owner.MovieId;
            State = state;
            Part = part;
            Limit = part?.Limit ?? 0;
            Epoch = _generation;
        }
    }

    private static DescriptionBank _bank = new();
    private static DescriptionBank.Cue? _sample;
    private static bool _previewing;
    private static int _generation;
    private static readonly System.Resources.ResourceManager Strings =
        new("WkAccess.BM.Locale.SubtitleStrings", typeof(AudioDescriptionHandler).Assembly);
    private static Shot? _shot;
    private static GameFrameTick.Entry? _pending;
    private static GameFrameTick.Entry? _openingTick;
    // Only TRIAL2 identified the next player by directory and a verified lead-in.
    private static bool _legacyLeadIn;
    private static int _flightEnd;
    private const int OpeningInterval = 300;
    private static readonly List<(WeakReference<VISubfixItem> Item, WeakReference<GSUIPage> Page, Shot? Shot)> _captions = new();
    private static readonly EnPageID[] _blocking = { EnPageID.LoadingAdaptor, EnPageID.BlackOut,
        EnPageID.Confirm, EnPageID.ConfirmThree, EnPageID.Death, EnPageID.ChapterMovie, EnPageID.SeqMediaPlayer };
    private static bool _running;

    internal static bool Enabled { get; private set; } = true;
    internal static bool NarrationEnabled { get; private set; } = true;
    internal static bool CanPreview => _sample != null;
    internal static bool MissingText => _bank.VoiceOnly && !NarrationEnabled;
    internal static bool OpeningTrial => _bank.Opening.Count > 0;
    internal static bool TwoShotTrial => _bank.Continuation.Count > 0;
    internal static bool PrologueTrial => _bank.FullPrologue;
    internal static bool Available => _bank.Available || OpeningTrial || _chapters?.Available == true ||
        _gaps?.Available == true || _edges?.Available == true;
    internal static bool Failed { get; private set; }
    internal static string VoiceSource => Strings.GetString("VoiceLocal")!;

    /// <summary>
    /// 学生3的独立自动记录只订阅本条事件。事件正文就是 ChapterLogExport 允许的单行，
    /// 不含时间戳；生产者不落盘、不拼日志，也不因订阅者异常中断口述。
    /// </summary>
    internal static event Action<string>? FeedbackLine;
    internal static bool HasFeedback => FeedbackLine != null;

    private static void PublishFeedback(string line)
    {
        var handlers = FeedbackLine;
        if (handlers == null) return;
        foreach (Action<string> handler in handlers.GetInvocationList())
        {
            try { handler(line); }
            catch { }
        }
    }

    /// <summary>冷启动/重建设置前回到文档默认值；之后 SettingsRegistry 再贴用户配置。</summary>
    internal static void ResetForConfigLoad()
    {
        Enabled = true;
        NarrationEnabled = true;
    }

    internal static void SetEnabled(bool value)
    {
        Enabled = value;
        if (!value) Reset();
    }

    internal static void SetNarrationEnabled(bool value)
    {
        if (NarrationEnabled == value) return;
        NarrationEnabled = value;
        // Keep the shot's played set. A mode change must not replay the previous sentence.
        Cancel();
    }

    internal static void StopPreview()
    {
        if (_previewing) Cancel();
    }

    internal static void Preview()
    {
        if (!GameWindow.IsForeground()) return;
        if (!Enabled || _sample == null)
        {
            string key = !Enabled ? "Disabled" : Failed ? "Failed" : "Missing";
            A11yTolk.Speak(Strings.GetString(key)!, interrupt: true, bypassSuppress: true);
            return;
        }
        Cancel();
        Output(_sample, preview: true);
    }

    internal static void Apply(Harmony harmony, string modDir)
    {
        Stop();
        Failed = false;
        try
        {
            string folder = Path.Combine(modDir, "descriptions");
            try { _sample = DescriptionBank.LoadPreview(folder); }
            catch (Exception ex) { Failed = true; NarrationLog.WarningLimited("description:preview", ex); }
            _bank = DescriptionBank.Load(folder);
            _chapters = ChapterDescriptions.Load(folder, out _gaps, out _edges, (source, ex) =>
            {
                Failed = true;
                NarrationLog.WarningLimited("description:" + source, ex);
            });
            if (!Available && !CanPreview) return;
            if (Available)
            {
                if (!NarrationStory.Observing) throw new InvalidOperationException("Caption hooks unavailable");
                var transition = AccessTools.DeclaredMethod(typeof(MovieInstance.MovieStateBase), "GotoState",
                    new[] { typeof(MovieInstance), typeof(EMoviePlayState), typeof(bool) });
                var jump = AccessTools.DeclaredMethod(typeof(MovieInstance), "SkipToMarkedFrame", new[] { typeof(string) });
                if (transition == null || jump == null) throw new MissingMethodException("Movie transition");
                harmony.Patch(transition, postfix: new HarmonyMethod(typeof(AudioDescriptionHandler), nameof(Transition)));
                harmony.Patch(jump, postfix: new HarmonyMethod(typeof(AudioDescriptionHandler), nameof(Jumped)));
            }
            _running = true;
        }
        catch (Exception ex)
        {
            var sample = _sample;
            Stop();
            _sample = sample;
            Failed = true;
            NarrationLog.WarningLimited("description:init", ex);
        }
    }

    internal static void Stop()
    {
        _running = false;
        _generation++;
        Reset();
        _generation++;
        _chapter = null;
        _chapterRequest = _chapterTick = null;
        _chapters = null;
        _gaps = null;
        _edges = null;
        _bank = new DescriptionBank();
        _sample = null;
        NarrationAudio.Stop();
        NarrationLog.Reset();
    }

    internal static void Reset()
    {
        CloseChapter("reset");
        _legacyLeadIn = false;
        _flightEnd = 0;
        _captions.Clear();
        EndShot();
    }

    private static void EndShot()
    {
        StopOpening();
        _shot = null;
        Cancel();
    }

    internal static void Cancel()
    {
        GameFrameTick.Unregister(_pending);
        _pending = null;
        _previewing = false;
        ClearVoice();
    }

    private static void ClearVoice() => NarrationAudio.Clear();

    private static bool VoiceBusy(int position) => NarrationAudio.IsPlaying;

    internal static void Closed(int sequence, int movie)
    {
        if (_chapter?.Matches(sequence, movie) == true) CloseChapter("end");
        if (_shot?.Sequence == sequence && _shot.Movie == movie) EndShot();
    }

    // NarrationStory has already confirmed playback. Never use an ID alone as a trigger.
    internal static void ChapterConfirmed(UIChapterMovie page, string? asset = null)
    {
        if (!_running || !Enabled || _chapters?.Available != true) return;
        try
        {
            if (!FThreading.IsInGameThread() || !GameWindow.IsForeground()) return;
            var data = AccessTools.Field(typeof(UIChapterMovie), "ChapterMovieData")?.GetValue(page) as DSChapterMovie;
            var source = data?.OpenSource?.Value;
            if (data == null || (source != EOpenSource.ChapterMovie && source != EOpenSource.Ending)) return;
            int id = data.MovieId.Value;
            if (id <= 0) return;
            if (!string.IsNullOrEmpty(asset)) BeginFilm(page, id, asset!, data);
        }
        catch (Exception ex) { NarrationLog.WarningLimited("description:chapter", ex); }
    }

    internal static void PageChanged(EnPageID page, bool active)
    {
        if (!_running) return;
        ChapterPageChanged(page, active);
        if (page == EnPageID.SeqLogo && _shot is Shot title && title.Closing)
        {
            if (!active && title.LogoVisible) { EndShot(); return; }
            title.LogoVisible = active;
            if (active) ResumeClosing(title);
        }
        if (PrologueTrial && page == EnPageID.BlackOut && _shot is Shot shot && shot.HasDialogue)
        {
            if (active && (_pending != null || _openingTick != null || shot.AfterSkip))
            {
                shot.WaitingForFade = true;
                StopOpening();
            }
            else if (!active && (shot.WaitingForFade || shot.AfterSkip))
            {
                shot.WaitingForFade = false;
                Schedule("visible");
            }
        }
        if (page == EnPageID.Story && !active)
        {
            if (_chapter is { Conditional: true } c) EndGap(c);
            _captions.Clear();
            Cancel();
        }
        if (active && _blocking.Contains(page)) Cancel();
    }

    // The last movie can skip forward without opening another movie. Keep only
    // its weak owner and cursor. No tick runs during the fast-forward itself.
    private static void SkipShot(MovieInstance owner, bool marked)
    {
        var shot = _shot;
        if (shot == null || shot.Sequence != owner.SequenceId || shot.Movie != owner.MovieId ||
            !shot.Owner.TryGetTarget(out var current) || !ReferenceEquals(current, owner)) return;
        if (!shot.Closing) { EndShot(); return; }
        StopOpening();
        Cancel();
        shot.AfterSkip = true;
        if (marked || shot.LogoVisible) ResumeClosing(shot);
    }

    // A native jump, fade completion, subtitle end or title page can release
    // the same player. Deliver revalidates the scene, resource and live position.
    private static void ResumeClosing(Shot shot)
    {
        if (!shot.Closing || _openingTick != null || shot.WaitingForFade ||
            shot.NextLine >= shot.Part!.Lines.Count || shot.Epoch != _generation) return;
        Schedule("visible");
    }

    private static void Jumped(MovieInstance __instance)
    {
        if (!_running) return;
        try
        {
            if (FThreading.IsInGameThread() && __instance != null && !__instance.IsDestroyed)
            {
                if (__instance.SequenceId == DescriptionBank.TrialSequence) _legacyLeadIn = false;
                if (_chapter is { Parent: > 0 } embedded && embedded.Matches(__instance.SequenceId, __instance.MovieId))
                    CloseChapter("embedded-jump");
                if (_chapter?.Owns(__instance) == true) ChapterJump(marked: true);
                SkipShot(__instance, marked: true);
            }
        }
        catch (Exception ex) { Reset(); NarrationLog.WarningLimited("description:jump", ex); }
    }

    private static void Transition(MovieInstance.MovieStateBase __instance, MovieInstance __0, EMoviePlayState __1)
    {
        if (!_running || !Enabled) return;
        try
        {
            if (!FThreading.IsInGameThread() || __0 == null || __0.IsDestroyed || !__0.IsInState(__1)) return;
            if (_chapter is { Parent: > 0 } embedded && embedded.Matches(__0.SequenceId, __0.MovieId))
            {
                if (__1 == EMoviePlayState.Paused) { SuspendChapter("pause"); return; }
                if (__instance.StateTag == EMoviePlayState.Paused &&
                    __1 is EMoviePlayState.StartSequencePlaying or EMoviePlayState.CutSequencePlaying)
                { QueueChapter("resume"); return; }
                CloseChapter("embedded-leave");
            }
            if (_chapter?.Owns(__0) == true)
            {
                if (__1 == EMoviePlayState.Paused) { SuspendChapter("pause"); return; }
                if (__1 == EMoviePlayState.Skipping) { ChapterJump(marked: false, direct: (int)__0.SkipType == 2); return; }
                if (__1 is EMoviePlayState.StartSequencePlaying or EMoviePlayState.CutSequencePlaying)
                {
                    if (__instance.StateTag is EMoviePlayState.Paused or EMoviePlayState.Skipping &&
                        _chapter.State == __1) { QueueChapter("resume"); return; }
                }
                else CloseChapter("leave");
            }
            bool same = _shot?.Sequence == __0.SequenceId && _shot.Movie == __0.MovieId;
            if (__1 == EMoviePlayState.Paused && same) { Cancel(); return; }
            if (__1 != EMoviePlayState.StartSequencePlaying && __1 != EMoviePlayState.CutSequencePlaying)
            {
                if (same && __1 == EMoviePlayState.Skipping)
                {
                    _legacyLeadIn = false;
                    // Stop only this shot. A measured flight duration is still valid for the next player.
                    SkipShot(__0, marked: false);
                    return;
                }
                if (same) EndShot();
                return;
            }
            // A resume re-enters the previous state without starting a new shot.
            if (__instance.StateTag == EMoviePlayState.Paused) return;
            if (__instance.StateTag == EMoviePlayState.Skipping)
            {
                if (same && _shot!.AfterSkip) ResumeClosing(_shot);
                return;
            }
            if (!NarrationStory.IsStory(__0.SequenceId, __0.MovieId)) return;
            CloseChapter("cut");
            EndShot();
            int priorEnd = _flightEnd;
            _flightEnd = 0;
            DescriptionBank.Part? part = null;
            if (OpeningTrial)
            {
                int sequence = __0.SequenceId;
                if (sequence == DescriptionBank.TrialSequence && __0.MovieId == 0) part = _bank.Intro;
                // TRIAL3 checks the exact ranks asset in MatchesTrial, independently of how
                // the previous movie ended. A skip or input reset must not mute the next shot.
                else if ((PrologueTrial || _legacyLeadIn) && sequence == DescriptionBank.NextSequence && __0.MovieId == 1)
                    part = _bank.Ranks;
                else if (PrologueTrial && __0.MovieId >= 0)
                {
                    // The movie counter can change after a reload. Check the live owner and asset
                    // independently for each battle interlude, without carrying a combat timer.
                    if (sequence == DescriptionBank.Clash) part = _bank.FirstClash;
                    else if (sequence == DescriptionBank.Shoulder) part = _bank.SecondClash;
                    else if (sequence >= 1103000 && sequence < 1104000) part = _bank.Finale;
                }
                _legacyLeadIn = false;
                if (part != null && __1 != EMoviePlayState.StartSequencePlaying && part != _bank.Finale) return;
            }
            if (part == null)
            {
                if (BeginChapter(__0, __1)) return;
                if (!_bank.Contains(__0.SequenceId) && (OpeningTrial || !HasFeedback)) return;
            }
            _shot = new Shot(__0, __1, part) { PriorEnd = priorEnd };
            _captions.RemoveAll(w => !w.Item.TryGetTarget(out _));
            if (_captions.Count == 0 || _shot.HasDialogue) Schedule("start");
        }
        catch (Exception ex) { Reset(); NarrationLog.WarningLimited("description:transition", ex); }
    }

    // A destroyed page is not a dialogue gap. Drop only its own anchors and
    // avoid calling back into widgets after the UI has released them.
    internal static void ReleaseCaptions(GSUIPage page)
    {
        if (!_running) return;
        for (int i = _captions.Count - 1; i >= 0; --i)
        {
            var caption = _captions[i];
            if (caption.Page.TryGetTarget(out var owner) && !ReferenceEquals(owner, page)) continue;
            _captions.RemoveAt(i);
            if (_chapter is { Conditional: true, Widget: not null } c &&
                (!c.Widget.TryGetTarget(out var widget) ||
                 (caption.Item.TryGetTarget(out var item) && ReferenceEquals(widget, item)))) EndGap(c);
        }
    }

    internal static void Caption(VISubfixItem item, bool showing)
    {
        if (!_running || !Enabled) return;
        _captions.RemoveAll(w => !w.Item.TryGetTarget(out _));
        int index = _captions.FindIndex(w => w.Item.TryGetTarget(out var current) && ReferenceEquals(current, item));
        Shot? origin = index >= 0 ? _captions[index].Shot : null;
        if (index >= 0) _captions.RemoveAt(index);
        if (!showing && index >= 0 && _captions.Count == 0 && _chapter != null)
            ChapterGap(item);
        if (showing)
        {
            if (_chapter != null) ChapterCaption(item);
            // First native line ends the silent opening, even if dialogue reading is disabled.
            if (_shot?.Part == _bank.Intro) EndShot();
            else if (_shot?.HasDialogue == true)
            {
                _shot.CaptionCount++;
                if (!_previewing) ClearVoice();
            }
            else Cancel();
            _captions.Add((new WeakReference<VISubfixItem>(item), new WeakReference<GSUIPage>(item.GetOwnerPage()), _shot));
        }
        else if (origin != null && ReferenceEquals(origin, _shot) && origin.AfterSkip && _captions.Count == 0)
        {
            ResumeClosing(origin);
        }
        else if (origin != null && origin.Part == null && ReferenceEquals(origin, _shot) && _captions.Count == 0 &&
                 !item.IsSubfixInShowing() && Visible(item.GetOwnerPage()))
        {
            Schedule("gap", new WeakReference<GSUIPage>(item.GetOwnerPage()));
        }
    }

    private static bool Visible(GSUIPage page) => page.IsActiveShowing() &&
        page.GetRootUserWidget() is UWidget root && !root.IsDestroyed && root.IsVisible();

    // Dialogue busy is derived only from the subtitle module's live notifications;
    // this module does not install a second native subtitle/dialogue hook.
    private static bool DialogueActive()
    {
        _captions.RemoveAll(w => !w.Item.TryGetTarget(out _));
        return _captions.Count != 0;
    }

    internal static void EnteredGame()
    {
        if (_chapter?.AwaitingGame == true) QueueChapter("visible");
        // Loading may still obscure the sequence on its start event. Only the actual
        // transition into InGame can release that shot; no retries during loading.
        if (!_running || !Enabled || !OpeningTrial || _shot?.WaitingForGame != true ||
            _openingTick != null || (_captions.Count != 0 && !_shot.HasDialogue)) return;
        try { Schedule("visible"); }
        catch (Exception ex) { Reset(); NarrationLog.WarningLimited("description:entered", ex); }
    }

    private static void Schedule(string kind, WeakReference<GSUIPage>? owner = null)
    {
        var shot = _shot;
        if (shot == null || _pending != null) return;
        int epoch = _generation;
        GameFrameTick.Entry? entry = null;
        entry = GameFrameTick.Register("AudioDescription", 1, () =>
        {
            GameFrameTick.Unregister(entry);
            if (!ReferenceEquals(_pending, entry) || epoch != _generation) return;
            _pending = null;
            if (!ReferenceEquals(_shot, shot) || !_running || shot.Epoch != _generation) return;
            try
            {
                if (!FThreading.IsInGameThread()) return;
                if (owner != null && (!owner.TryGetTarget(out var page) || !Visible(page))) return;
                Deliver(shot, kind);
            }
            catch (Exception ex) { Reset(); NarrationLog.WarningLimited("description:deliver", ex); }
        });
        _pending = entry;
    }

    private static bool NamedAsset(string path, string suffix)
    {
        string name = "LS_mgd_start_cpt" + suffix;
        return string.Equals(path, DescriptionBank.TrialDirectory + name + "." + name, StringComparison.OrdinalIgnoreCase);
    }

    // Validate the actual asset before asking for any playback time. The two interludes
    // have distinct native sequence IDs even where the level and voice suffixes differ.
    private static bool MatchesTrial(Shot shot, string asset)
    {
        if (shot.Part == _bank.Intro) return asset == DescriptionBank.TrialAsset;
        if (shot.Part == _bank.Ranks)
            return PrologueTrial ? asset == DescriptionBank.NextAsset :
                asset.StartsWith(DescriptionBank.TrialDirectory, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(asset, DescriptionBank.TrialAsset, StringComparison.OrdinalIgnoreCase);
        if (shot.Part == _bank.FirstClash || shot.Part == _bank.SecondClash)
            return NamedAsset(asset, "020_seq020") || NamedAsset(asset, "020_seq025") || NamedAsset(asset, "020_seq030");
        return shot.Part == _bank.Finale &&
            ((shot.Sequence == DescriptionBank.Flight && NamedAsset(asset, "030_seq010")) ||
             NamedAsset(asset, "030_seq020") || NamedAsset(asset, "030_seq030"));
    }

    private static bool BindTimeline(Shot shot, string asset, int duration)
    {
        if (duration <= 0) return false;
        if (shot.Part == _bank.Finale && !NamedAsset(asset, "030_seq010"))
        {
            // An intermediate player continues at the preceding player's measured
            // endpoint. The title player is anchored to the end of the P1 edit.
            int offset = NamedAsset(asset, "030_seq020") ? shot.PriorEnd : DescriptionBank.FinaleLength - duration;
            // A split can follow the spear formation, up to the old monkey's appearance.
            if (offset < 393709 - 364033 || offset > 579760 - 364033) return false;
            shot.Origin = -offset;
            var lines = shot.Part.Lines;
            while (shot.NextLine < lines.Count && lines[shot.NextLine].Start < offset) shot.NextLine++;
        }
        shot.Limit = Math.Min(duration, shot.Limit + shot.Origin);
        if (shot.Part == _bank.Finale && NamedAsset(asset, "030_seq010")) _flightEnd = shot.Limit;
        return shot.Limit > 0;
    }

    private static bool TryPosition(Shot shot, out int position)
    {
        position = -1;
        if (!_running || !Enabled || shot.Epoch != _generation ||
            !GameWindow.IsForeground() || A11yTolk.Suppressed ||
            (_captions.Count != 0 && !shot.HasDialogue) ||
            NarrationStory.MediaActive || !NarrationStory.IsStory(shot.Sequence, shot.Movie) ||
            NarrationStory.CameraSequence != shot.Sequence || NarrationStory.CameraReleased ||
            _blocking.Any(page => GameState.IsPageOpen((int)page))) return false;
        var pause = BGW_PauseGameMgr.Get(GSG.Context);
        if (pause == null || pause.IsDestroyed || pause.IsBattlePaused || pause.IsInAnyPauseEvent()) return false;
        if (!shot.Owner.TryGetTarget(out var owner) || owner == null || owner.IsDestroyed ||
            owner.SequenceId != shot.Sequence || owner.MovieId != shot.Movie) return false;
        if (!owner.IsInState(shot.State) &&
            !(shot.Closing && owner.IsInState(EMoviePlayState.Skipping) && owner.FastForwardSkipStage == 0)) return false;
        var player = owner.BetaGetSequencePlayer();
        if (player == null || player.IsDestroyed || !player.IsPlaying()) return false;
        var sequence = player.GetSequence();
        if (sequence == null || sequence.IsDestroyed) return false;
        string asset = sequence.GetPathName();
        if (string.IsNullOrEmpty(asset) || (shot.Asset != null && shot.Asset != asset)) return false;
        if (shot.Part != null && shot.Asset == null && !MatchesTrial(shot, asset)) return false;
        float start = UGSE_SequencerFuncLib.FQualifiedTimeAsSeconds(player.GetStartTime());
        if (PrologueTrial && shot.Part != null && shot.Asset == null && shot.Part != _bank.Intro && shot.Part != _bank.Ranks)
        {
            float duration = UGSE_SequencerFuncLib.FQualifiedTimeAsSeconds(player.GetEndTime()) - start;
            if (!(duration > 0 && duration < int.MaxValue / 1000) ||
                !BindTimeline(shot, asset, (int)Math.Round(duration * 1000))) return false;
        }
        shot.Asset = asset;
        float elapsed = UGSE_SequencerFuncLib.FQualifiedTimeAsSeconds(player.GetCurrentTime()) - start;
        if (!(elapsed >= 0 && elapsed < int.MaxValue / 1000)) return false;
        position = (int)(elapsed * 1000);
        return true;
    }

    private static bool Chinese(string language) =>
        language == "zh-Hans" || language == "zh-CN" || language == "zh-Hans-CN";

    private static void Deliver(Shot shot, string kind)
    {
        if (PrologueTrial && shot.HasDialogue && GameState.IsPageOpen((int)EnPageID.BlackOut))
        {
            shot.WaitingForFade = true;
            return;
        }
        if (shot.Part != null && !GameState.IsInGame)
        {
            shot.WaitingForGame = true;
            return;
        }
        if (!TryPosition(shot, out int position)) return;
        string language = UInternationalizationLibrary.GetCurrentLanguage();
        if (!Chinese(language)) return;
        if (shot.Part != null)
        {
            if ((kind == "start" || kind == "visible") && position < shot.Limit && _openingTick == null)
            {
                if (position < shot.Previous) { EndShot(); return; }
                shot.Previous = position;
                if (kind == "visible" && shot.Part == _bank.Intro) shot.Origin = position;
                shot.WaitingForGame = false;
                if (shot.Closing)
                {
                    // A seek can remove a subtitle widget without sending its hide callback.
                    _captions.RemoveAll(c => !c.Item.TryGetTarget(out var item) ||
                        item.GetOwnerPage() is not GSUIPage page || !Visible(page) || !item.IsSubfixInShowing());
                    shot.AfterSkip = false;
                }
                _legacyLeadIn = TwoShotTrial && !PrologueTrial && shot.Part == _bank.Intro;
                _openingTick = GameFrameTick.Register("A08 prologue", OpeningInterval, () => OpeningTick(shot));
                _openingTick.NextDueMs = NarrationClock.Now + OpeningInterval;
                if (shot.HasDialogue) DispatchTrial(shot, position);
            }
            return;
        }
        var cue = _bank.Match(shot.Sequence, shot.Asset!, kind, position);
        if (cue == null || !shot.Played.Add(cue)) return;
        // A busy reader vetoes this cue. No timer or delayed catch-up after speech ends.
        if (DialogueActive() || A11yTolk.IsSpeaking()) return;
        Output(cue, preview: false, position: position);
    }

    private static void StopOpening()
    {
        if (_openingTick == null) return;
        GameFrameTick.Unregister(_openingTick);
        _openingTick = null;
    }

    // Each verified prologue shot owns its clock. Never advance by wall time.
    private static void OpeningTick(Shot shot)
    {
        if (_openingTick == null || !ReferenceEquals(_shot, shot)) return;
        try
        {
            if (_running == false || !Enabled || shot.Epoch != _generation || !GameWindow.IsForeground())
            { EndShot(); return; }
            if (A11yTolk.Suppressed) return; // F3 owns its preview until the menu closes.
            var pause = BGW_PauseGameMgr.Get(GSG.Context);
            if (pause == null || pause.IsDestroyed) { EndShot(); return; }
            if (pause.IsBattlePaused || pause.IsInAnyPauseEvent() ||
                (shot.Owner.TryGetTarget(out var movie) && !movie.IsDestroyed && movie.IsInState(EMoviePlayState.Paused)))
            { Cancel(); return; }
            if (!TryPosition(shot, out int position) || !Chinese(UInternationalizationLibrary.GetCurrentLanguage()) ||
                position < shot.Previous || position >= shot.Limit)
            { EndShot(); return; }
            if (position == shot.Previous) return;
            shot.Previous = position;
            if (!GameState.IsInGame) { EndShot(); return; }
            DispatchTrial(shot, position);
        }
        catch (Exception ex) { Reset(); NarrationLog.WarningLimited("description:opening", ex); }
    }

    // P1 417.420–418.020 and 421.140–423.140 share a single visible caption.
    // Use only the verified pause, leaving a full sample interval before the second shout.
    private static bool InAxePause(Shot shot, int position, int duration)
    {
        const int flightStart = 364033;
        if (position < 418670 - flightStart || position + duration + OpeningInterval > 421140 - flightStart ||
            _captions.Count != 1 || !ReferenceEquals(_captions[0].Shot, shot) ||
            !_captions[0].Item.TryGetTarget(out var item)) return false;
        return NarrationStory.MatchesStoryCaption(item, Strings.GetString("PrologueAxeCaption") ?? "");
    }

    private static void DispatchTrial(Shot shot, int position)
    {
        int elapsed = position - shot.Origin;
        var lines = shot.Part!.Lines;
        bool caption = _captions.Count != 0;
        shot.UnderCaption = caption;
        while (shot.NextLine < lines.Count && lines[shot.NextLine].Start <= elapsed)
        {
            var line = lines[shot.NextLine];
            int number = shot.Part.FirstLine + shot.NextLine;
            bool flight = shot.Part == _bank.Finale && shot.Sequence == DescriptionBank.Flight && shot.Origin == 0;
            bool raised = flight && number == 46 && line.Start == 54637;
            bool resisted = flight && number == 47 && line.Start == 59517;
            bool blocked = (caption || DialogueActive()) && !(raised && InAxePause(shot, position, line.Duration));
            int deadline = line.Start + 2 * OpeningInterval;
            if (resisted)
            {
                // A late hide must not cost the block. Leave room for the following cloud shot.
                deadline = lines[shot.NextLine + 1].Start - line.Duration - OpeningInterval;
            }
            bool fits = elapsed <= deadline && position + line.Duration <= shot.Limit;
            if (resisted && fits && blocked) break;
            // Keep the approved deadline while the preceding narration is active.
            if (fits && !blocked && NarrationEnabled && VoiceBusy(position)) break;
            shot.NextLine++;
            string outcome = !fits ? "missed" : blocked ? "caption" : A11yTolk.IsSpeaking() ? "busy" :
                !Output(line, preview: false, position: position) ? "failed" : NarrationEnabled ? "voice" : "reader";
        }
        if (shot.NextLine == lines.Count || lines[shot.NextLine].End + shot.Origin > shot.Limit) StopOpening();
    }

    private static bool Output(DescriptionBank.Cue cue, bool preview, string? readerText = null, int position = 0)
    {
        if (!NarrationEnabled)
        {
            // Legacy WKAD1 packs have no text. Never substitute an asset name or play audio here.
            if (cue.Text != null)
                A11yTolk.Speak(readerText ?? cue.Text, interrupt: preview, bypassSuppress: preview, bypassBannerHold: true);
            return cue.Text != null;
        }
        if (!NarrationAudio.Submit(cue.Clip))
        {
            A11yLogWarningAudioUnavailable();
            A11yTolk.Speak(Strings.GetString("OutputFailed")!, interrupt: preview,
                bypassSuppress: preview, bypassBannerHold: true);
            return false;
        }
        _previewing = preview;
        return true;
    }

    private static void A11yLogWarningAudioUnavailable() =>
        NarrationLog.WarningLimited("description:audio", new InvalidOperationException("Description output unavailable"));
}
