using System.Reflection;
using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.A11yMod;
using WkAccess.BM.Battle;

namespace WkAccess.BM.UI;

/// <summary>
/// 第 36 项：原电影实例通知、真实播放/切换媒体与操作权限制只提供“是否真的接管/交还”的判据。
/// 一声开始+一声结束只属于一次连续接管；是否可交还看原输入/暂停/黑幕/加载等闸，不按固定时间猜。
/// 所有可变状态只在游戏线程回调里修改；留给画面口述的通知走 StoryMediaSignals。
/// </summary>
internal static class StoryEvents
{
    static readonly HashSet<(int Seq, int Movie)> stories = new();
    static readonly HashSet<object> media = new();
    static readonly Dictionary<object, (object Player, string? Asset)> opening = new();
    // A cached path identifies a candidate only. Playback is confirmed separately.
    static readonly Dictionary<UISeqMediaPlayer, string> cached = new();
    static volatile bool mediaActive;
    static bool running, blocked, session, started;
    static int life;
    static GameFrameTick.Entry? check;
    static DSBlackOut? curtain;
    static readonly PropertyInfo? instances = AccessTools.Property(typeof(FInputMappingContextProcessor), "InstancesMap");
    static readonly MethodInfo? player = AccessTools.Method(typeof(GSUIView), "GetMediaPlayer");

    internal static bool TryMovie(int sequence, out int movie)
    {
        movie = -1;
        foreach (var active in stories)
        {
            if (active.Seq != sequence) continue;
            if (movie != -1) return false;
            movie = active.Movie;
        }
        return movie >= 0;
    }

    internal static bool MediaActive => mediaActive;
    internal static bool HasTakeover => session || mediaActive;
    internal static bool IsStory(int sequence, int movie) => stories.Contains((sequence, movie));

    internal static void Apply(Harmony harmony)
    {
        Stop();
        life++;
        running = true;
        void Observe(Type? type, string method, string after)
        {
            try
            {
                var target = type == null ? null : AccessTools.DeclaredMethod(type, method);
                if (target == null) throw new MissingMethodException(type?.Name, method);
                harmony.Patch(target, postfix: new HarmonyMethod(typeof(StoryEvents), after));
            }
            catch (Exception ex) { Warn("hook:" + type?.Name + "." + method, ex); }
        }
        Observe(typeof(FInputMappingContextProcessor), "BeginBlockCinematicInput", nameof(Block));
        Observe(typeof(FInputMappingContextProcessor), "EndBlockCinematicInput", nameof(Unblock));
        Observe(typeof(FInputMappingContextInstance), "RefreshSubsystem", nameof(MappingChanged));
        Observe(typeof(MovieInstance).Assembly.GetType("b1.BGS_MovieSystem"), "ConvertToNoCameraMovie", nameof(GiveBack));
        Observe(typeof(DSBlackOut), "DoASetActiveBlackOut", nameof(CurtainChanged));
        Observe(typeof(DSBlackOut).Assembly.GetType("B1UI.GSUI.UIBlackOut"), "OnAnimFinish", nameof(Recheck));
        Observe(typeof(UIChapterMovie), "BinkEDMoviePlayTargetMovieNowWithResObj", nameof(ChapterStarted));
        Observe(typeof(UIChapterMovie), "EDMoviePlayTargetMovieNowWithResObj", nameof(ChapterStarted));
        Observe(typeof(UISeqMediaPlayer), "BinkEDMovieCacheTargetMovieNowWithResObj", nameof(VideoCached));
        Observe(typeof(UISeqMediaPlayer), "EDMovieCacheTargetMovieNowWithResObj", nameof(VideoCached));
        Observe(typeof(UISeqMediaPlayer), "EDMovieStop", nameof(VideoEnded));
        Observe(typeof(UISeqMediaPlayer), "OnSeqMediaPlayerRequestPlay", nameof(VideoStarted));
        Observe(typeof(UGSE_UMGFuncLib), "IsMediaBeginPlay", nameof(MediaConfirmed));
        // UISeqMediaPlayer checks this result itself after asynchronous Play.
        // Observe its successful read only while a matching request is pending.
        Observe(player?.ReturnType, "IsPlaying", nameof(SequencePlaying));
        foreach (var type in new[] { typeof(UIChapterMovie), typeof(UISeqMediaPlayer) })
        {
            Observe(type, "OnSeekComplete", nameof(SeekComplete));
            Observe(type, "EDMovieDoEnd", nameof(VideoEnded));
            Observe(type, "OnUIPageDestructImpl", nameof(VideoEnded));
        }
    }

    internal static void Stop()
    {
        running = false;
        life++;
        Reset();
    }

    internal static void Reset()
    {
        life++;
        GameFrameTick.Unregister(check);
        check = null;
        stories.Clear();
        media.Clear();
        opening.Clear();
        cached.Clear();
        mediaActive = blocked = session = started = false;
        curtain = null;
        StoryMediaSignals.NotifyReset();
        SubtitleSpeaker.Invalidate();
        A11yMod.NativeUI.NativeEvents.ResetStory();
        StorySounds.Stop();
        CgSpeaker.RefreshCombatMute();
    }

    private static bool Valid => running;

    private static void ObserveSafely(Action action)
    {
        if (!Valid) return;
        try { action(); }
        catch (Exception ex) { Warn("native", ex); }
    }

    private static void Warn(string stage, Exception ex) =>
        A11yLog.Warning($"[StoryAudio] {stage}: {ex.GetType().Name}");

    private static FInputMappingContextProcessor? CurrentInput =>
        BGW_EnhancedInputMgrV2.Get(GSG.Context)?.InputMappingContextProcessor;

    private static bool IsDead()
    {
        try
        {
            var pawn = WkUtils.GetControlledPawn();
            return pawn != null && !pawn.IsDestroyed &&
                   BGU_DataUtil.GetReadOnlyData<BUC_UnitBarInfoData>(pawn)?.IsDead == true;
        }
        catch { return false; }
    }

    private static void Block(FInputMappingContextProcessor __instance) => ObserveSafely(() =>
    {
        if (!ReferenceEquals(CurrentInput, __instance)) return;
        blocked = true;
        int camera = CgSpeaker.CameraSequence;
        // The same restriction is also used by weak performances and normal interactions.
        // Only a native camera that really belongs to a story in our set starts the takeover.
        if (camera > 0 && stories.Any(s => s.Seq == camera)) Enter("sequence=" + camera);
    });

    private static void Unblock(FInputMappingContextProcessor __instance) => ObserveSafely(() =>
    {
        if (!ReferenceEquals(CurrentInput, __instance)) return;
        blocked = false;
        Recheck();
    });

    private static void GiveBack(MovieInstance __0) => ObserveSafely(() =>
    {
        if (__0 != null) CgSpeaker.GiveBack(__0.SequenceId, __0.MovieId);
    });

    private static void MappingChanged(FInputMappingContextInstance __instance)
    {
        if (session && __instance.Tag == EInputMappingContextTagV2.Move && __instance.IsRegisterToSubsystem) Recheck();
    }

    private static void Enter(string reason)
    {
        if (session || IsDead()) return;
        session = true;
        started = false;
        if (GameWindow.IsForeground())
        {
            StorySounds.Play(StoryCue.Start);
            A11yMod.NativeUI.NativeEvents.Story(true);
            started = true;
        }
        A11yLog.Info("[StoryAudio] takeover " + reason);
    }

    // A backgrounded game must not produce a lone end cue if it returns after the
    // story has already finished. Only a still-visible native story may start late.
    private static bool StoryStillOnScreen()
    {
        if (mediaActive) return true;
        int camera = CgSpeaker.CameraSequence;
        return camera > 0 && stories.Any(s => s.Seq == camera);
    }

    private static void MaybeEnterFromCamera(string reason)
    {
        if (!blocked) return;
        int camera = CgSpeaker.CameraSequence;
        if (camera > 0 && stories.Any(s => s.Seq == camera)) Enter(reason + camera);
    }

    // Both Bink and MediaPlayer paths exist. Don't equate opening a file, prefetching a
    // sequence or clicking skip with playback. Keep UI playback identity until end/destruct.
    private static void ChapterStarted(UIChapterMovie __instance, object __0) => ObserveSafely(() =>
    {
        // A page can switch MovieId without an intervening EDMovieDoEnd.
        if (media.Remove(__instance))
        {
            StoryMediaSignals.NotifyChapterEnded(__instance);
            mediaActive = media.Count != 0;
            CgSpeaker.RefreshCombatMute();
        }
        opening.Remove(__instance);
        string? asset = __0 as string;
        if (asset == null && FThreading.IsInGameThread() && __0 is UnrealEngine.MediaAssets.UFileMediaSource file &&
            !file.IsDestroyed) asset = file.GetPathName();
        Started(__instance, asset);
    });

    private static void VideoCached(UISeqMediaPlayer __instance, object __0) => ObserveSafely(() =>
    {
        cached.Remove(__instance);
        if (!FThreading.IsInGameThread()) return;
        if (__0 is string path &&
            AccessTools.Field(typeof(UISeqMediaPlayer), "BinkMediaPlayState")?.GetValue(__instance) is EGSBinkMediaPlayState.Paused)
            cached[__instance] = path;
        else if (__0 is UnrealEngine.MediaAssets.UFileMediaSource file && !file.IsDestroyed &&
                 AccessTools.Field(typeof(UISeqMediaPlayer), "Prepare")?.GetValue(__instance) is true)
            cached[__instance] = file.GetPathName();
    });

    private static void VideoStarted(UISeqMediaPlayer __instance) => ObserveSafely(() =>
    {
        cached.TryGetValue(__instance, out var asset);
        Started(__instance, asset);
    });

    private static void Started(object __instance, string? asset)
    {
        if (__instance is UIChapterMovie)
        {
            var data = AccessTools.Field(typeof(UIChapterMovie), "ChapterMovieData")?.GetValue(__instance) as DSChapterMovie;
            var source = data?.OpenSource?.Value;
            if (source != EOpenSource.ChapterMovie && source != EOpenSource.Ending) return;
        }
        else if (CgSpeaker.MovieActive && stories.Count == 0) return;
        var state = AccessTools.Field(__instance.GetType(), "BinkMediaPlayState")?.GetValue(__instance);
        if (state is EGSBinkMediaPlayState.Playing) { Confirm(__instance, asset); return; }
        var current = player?.Invoke(__instance, null);
        if (current == null) return;
        opening[__instance] = (current, asset);
        SeekComplete(__instance);
    }

    private static void SeekComplete(object __instance) => ObserveSafely(() =>
    {
        if (media.Contains(__instance))
        {
            StoryMediaSignals.NotifyFilmSeeked(__instance);
            return;
        }
        if (opening.TryGetValue(__instance, out var current) &&
            ReferenceEquals(player?.Invoke(__instance, null), current.Player) &&
            AccessTools.Method(current.Player.GetType(), "IsPlaying")?.Invoke(current.Player, null) is true &&
            opening.TryGetValue(__instance, out var pending) && ReferenceEquals(pending.Player, current.Player))
            Confirm(__instance, current.Asset);
    });

    private static void SequencePlaying(object __instance, bool __result)
    {
        if (__result && FThreading.IsInGameThread() && opening.Count != 0)
            ConfirmPending(__instance, sequenceOnly: true);
    }

    private static void MediaConfirmed(object __0, bool __result)
    {
        if (__result && FThreading.IsInGameThread() && opening.Count != 0)
            ConfirmPending(__0, sequenceOnly: false);
    }

    private static void ConfirmPending(object current, bool sequenceOnly) => ObserveSafely(() =>
    {
        var pair = opening.FirstOrDefault(p => (!sequenceOnly || p.Key is UISeqMediaPlayer) &&
                                              ReferenceEquals(p.Value.Player, current));
        if (pair.Key != null && ReferenceEquals(player?.Invoke(pair.Key, null), current))
            Confirm(pair.Key, pair.Value.Asset);
    });

    private static void Confirm(object page, string? asset)
    {
        opening.Remove(page);
        if (!media.Add(page)) return;
        mediaActive = true;
        CgSpeaker.RefreshCombatMute();
        Enter(page.GetType().Name);
        if (page is UIChapterMovie chapter) StoryMediaSignals.NotifyChapterConfirmed(chapter, asset);
        else if (page is UISeqMediaPlayer seq && !string.IsNullOrEmpty(asset))
            StoryMediaSignals.NotifySequenceConfirmed(seq, asset!);
    }

    private static void VideoEnded(object __instance) => ObserveSafely(() =>
    {
        if (__instance is UISeqMediaPlayer seq) cached.Remove(seq);
        opening.Remove(__instance);
        media.Remove(__instance);
        mediaActive = media.Count != 0;
        StoryMediaSignals.NotifyChapterEnded(__instance);
        CgSpeaker.RefreshCombatMute();
        Recheck();
    });

    // Coalesce a burst of callbacks (including end -> new movie) at the next game-thread
    // dispatch. No fixed wait, persistent tick, input simulation or retry timer.
    internal static void Recheck()
    {
        if (!Valid || !session || check != null) return;
        if (!started && GameWindow.IsForeground() && StoryStillOnScreen())
        {
            StorySounds.Play(StoryCue.Start);
            A11yMod.NativeUI.NativeEvents.Story(true);
            started = true;
        }
        if (blocked || CgSpeaker.IsInCg) return;
        int token = life;
        GameFrameTick.Entry? own = null;
        own = GameFrameTick.Register("剧情交还操作确认", 1, () =>
        {
            GameFrameTick.Unregister(own);
            if (ReferenceEquals(check, own)) check = null;
            if (token == life) ObserveSafely(ConfirmReturn);
        });
        check = own;
        own.Quiet = true;
    }

    private static void ConfirmReturn()
    {
        if (!session || blocked || CgSpeaker.IsInCg || opening.Count != 0 || IsDead() ||
            !GameWindow.IsForeground() || !GameState.IsInGame || !GameState.IsBattleMainShowing ||
            !CgSpeaker.CameraReleased || MenuGate.OffBattleMain(out _)) return;
        if (curtain?.TargetIsActive?.Value == true || curtain?.IsAinmPlaying == true ||
            (curtain == null && GameState.IsPageOpen((int)EnPageID.BlackOut)) ||
            GameState.IsPageOpen((int)EnPageID.BossRushSettlement) || GameState.IsPageOpen((int)EnPageID.BossIterationsAward) ||
            GameState.IsPageOpen((int)EnPageID.ChapterAward) || GameState.IsPageOpen((int)EnPageID.EndCredits) ||
            GameState.IsPageOpen((int)EnPageID.LoadingAdaptor) || GameState.IsPageOpen((int)EnPageID.Death)) return;
        var manager = BGW_PauseGameMgr.Get(GSG.Context);
        if (manager == null || manager.IsBattlePaused || manager.IsInAnyPauseEvent()) return;
        var pawn = WkUtils.GetControlledPawn();
        if (pawn == null || pawn.IsDestroyed ||
            BGU_DataUtil.GetReadOnlyData<BUC_UnitBarInfoData>(pawn)?.IsDead == true) return;
        // GameOnly is insufficient: Loading/All/BlockBattle can still veto the Move context.
        var processor = CurrentInput;
        if (processor == null || instances?.GetValue(processor) is not Dictionary<EInputMappingContextTagV2, List<FInputMappingContextInstance>> map ||
            !map.TryGetValue(EInputMappingContextTagV2.Move, out var move) || !move.Any(m => m.IsRegisterToSubsystem)) return;
        session = false;
        if (started)
        {
            StorySounds.Play(StoryCue.End);
            A11yMod.NativeUI.NativeEvents.Story(false);
        }
        started = false;
        A11yLog.Info("[StoryAudio] gameplay input restored");
    }

    private static void MovieOpenedImpl(int sequence, int movie, bool story)
    {
        if (!Valid || !story) return;
        if (stories.Add((sequence, movie)))
        {
            StoryMediaSignals.NotifyStoryBoundary(sequence, movie, true);
            MaybeEnterFromCamera("sequence=");
        }
    }

    internal static void MovieOpened(int seq, int id, bool story) => ObserveSafely(() => MovieOpenedImpl(seq, id, story));

    internal static void MovieClosed(int seq, int id)
    {
        if (!Valid) return;
        ObserveSafely(() =>
        {
            StoryMediaSignals.NotifyClosed(seq, id);
            if (stories.Remove((seq, id))) StoryMediaSignals.NotifyStoryBoundary(seq, id, false);
            Recheck();
        });
    }

    internal static void PageChanged(EnPageID page, bool active)
    {
        if (!running) return;
        StoryMediaSignals.NotifyPageChanged(page, active);
        if (page == EnPageID.Death && active) { CgSpeaker.Reset("死亡画面"); return; }
        if (page == EnPageID.BlackOut && !active) curtain = null;
        if (!active && (page == EnPageID.SeqMediaPlayer || page == EnPageID.ChapterMovie))
        {
            bool Match(object p) => page == EnPageID.ChapterMovie ? p is UIChapterMovie : p is UISeqMediaPlayer;
            if (page == EnPageID.SeqMediaPlayer) cached.Clear();
            media.RemoveWhere(Match);
            foreach (var pending in opening.Keys.Where(Match).ToArray()) opening.Remove(pending);
            mediaActive = media.Count != 0;
            CgSpeaker.RefreshCombatMute();
        }
        if (!active || page == EnPageID.BattleMainCon) Recheck();
    }

    private static void CurtainChanged(DSBlackOut __instance)
    {
        if (!Valid) return;
        curtain = __instance;
        Recheck();
    }
}
