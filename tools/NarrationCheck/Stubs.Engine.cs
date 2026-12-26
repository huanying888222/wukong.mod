using System.Reflection;
using System.Runtime.CompilerServices;
using NAudio.Wave;

// 以下类型只替代游戏引擎/外部时间/学生1端点，不是口述实现的副本。
// 真正的 AudioDescriptionHandler、AudioDescriptionChapters、DescriptionBank、
// ChapterDescriptions、ChapterGaps、NarrationAudio、NarrationStory、NarrationSettings 均由工程直接链接。

static class FThreading
{
    public static void RunOnGameThread(Action a) => a();
    public static bool IsInGameThread() => true;
}

static class UGSE_SequencerFuncLib
{
    public static float FQualifiedTimeAsSeconds(float time) => time;
}

enum EMoviePlayState { Starting, StartSequencePlaying, CutSequencePlaying, Paused, Skipping }

sealed class MovieInstance
{
    public sealed class MovieStateBase
    {
        private readonly EMoviePlayState previous;
        public MovieStateBase(EMoviePlayState previous) => this.previous = previous;
        public EMoviePlayState StateTag => previous;
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void GotoState(MovieInstance instance, EMoviePlayState state, bool finished)
            => instance.State = state;
        public void Move(MovieInstance instance, EMoviePlayState state) => GotoState(instance, state, false);
    }

    public EMoviePlayState State;
    public int SequenceId;
    public int MovieId;
    public uint FastForwardSkipStage;
    public int SkipType;
    public float Skip2Time;
    public bool IsDestroyed;
    public bool IsInState(EMoviePlayState state) => State == state;
    public readonly SequencePlayer Player = new();
    public SequencePlayer BetaGetSequencePlayer() => Player;
    public void Move(EMoviePlayState state) => new MovieStateBase(State).Move(this, state);
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void SkipToMarkedFrame(string mark) { }
}

sealed class SequencePlayer
{
    public string Asset = "";
    // Seconds on this stub's sequence clock, relative to Start.
    public double Position;
    public bool IsDestroyed;
    public bool Playing = true;
    public bool IsDestroyedFlag;
    public bool IsPlaying() => Playing;
    public bool IsDestroyedValue => IsDestroyed;
    public SequencePlayer GetSequence() => this;
    public string GetPathName() => Asset;
    public int Reads;
    public double Start = 0;
    public double Duration = 90;
    public float GetCurrentTime() { Reads++; return (float)(Start + Position); }
    public float GetStartTime() => (float)Start;
    public float GetEndTime() => (float)(Start + Duration);
}

enum EOpenSource { ChapterMovie, Ending, PastMemory }
sealed class Prop<T> { public T Value = default!; }

sealed class DSChapterMovie
{
    public Prop<EOpenSource> OpenSource = new();
    public Prop<int> MovieId = new();
    public float GetStartTime() => 0f;
    public float GetEndTime() => 15f;
}

enum EGSBinkMediaPlayState { Default, Playing }

namespace UnrealEngine.MediaAssets
{
    public class UMediaPlayer
    {
        public float Time;
        public double Duration = 15;
        public bool IsDestroyed;
        public bool Playing = true;
        public bool IsPlaying() => Playing;
    }
}
namespace UnrealEngine.Plugins.BinkMediaPlayer
{
    public class UBinkMediaPlayer
    {
        public int Frame;
        public bool IsDestroyed;
    }
}

static class UGSE_EngineFuncLib
{
    public static int GetBinkMediaPlayerCurFrame(UnrealEngine.Plugins.BinkMediaPlayer.UBinkMediaPlayer p) => p.Frame;
    public static double GetMediaPlayerTime(UnrealEngine.MediaAssets.UMediaPlayer p) => p.Time;
    public static double GetMediaPlayerDuartion(UnrealEngine.MediaAssets.UMediaPlayer p) => p.Duration;
}

class UWidget
{
    public bool IsDestroyed;
    public bool Visible = true;
    public bool IsVisible() => Visible;
}

class GSUIPage
{
    public bool ActiveShowing = true;
    public UWidget? Root = new UWidget();
    public bool IsActiveShowing() => ActiveShowing;
    public UWidget? GetRootUserWidget() => Root;
}

class GSUIView : GSUIPage
{
    public UnrealEngine.MediaAssets.UMediaPlayer Player = new();
    protected UnrealEngine.MediaAssets.UMediaPlayer GetMediaPlayer() => Player;
}

sealed class UIChapterMovie : GSUIView
{
    public bool Sync_IsSeeking;
    public DSChapterMovie ChapterMovieData = new();
    public EGSBinkMediaPlayState BinkMediaPlayState;
    public double BinkMediaFrameRateDiv = 1d / 30;
    public int BinkMediaTotalFrames = 450;
    public UnrealEngine.Plugins.BinkMediaPlayer.UBinkMediaPlayer BinkMediaPlayer = new();
}

sealed class DSSeqMediaPlayer { public Prop<int> MediaId = new(); }

sealed class UISeqMediaPlayer : GSUIView
{
    public DSSeqMediaPlayer DataStore = new();
    public EGSBinkMediaPlayState BinkMediaPlayState = EGSBinkMediaPlayState.Playing;
    public double BinkMediaFrameRateDiv = 1d / 60;
    public int BinkMediaTotalFrames = 522;
    public UnrealEngine.Plugins.BinkMediaPlayer.UBinkMediaPlayer BinkMediaPlayer = new();
    public bool Sync_IsSeeking;
}

enum EnPageID
{
    Story = 1, LoadingAdaptor = 2, BlackOut = 3, Confirm = 4, ConfirmThree = 5,
    Death = 6, ChapterMovie = 7, SeqMediaPlayer = 8, SeqLogo = 9
}

namespace WkAccess.BM
{
    internal static class GameState
    {
        public static bool IsInGame = true;
        public static readonly HashSet<int> OpenPages = new();
        public static bool IsPageOpen(int pageId) => OpenPages.Contains(pageId);
    }
}

namespace WkAccess.A11yMod
{
    internal static class GameWindow
    {
        public static bool Foreground = true;
        public static bool IsForeground() => Foreground;
    }
}

interface IWaveContext { }

sealed class MockContext { public bool IsDestroyed => false; }
static class GSG { public static MockContext Context { get; } = new(); }

sealed class BGW_PauseGameMgr
{
    public static BGW_PauseGameMgr Current { get; set; } = new();
    public static BGW_PauseGameMgr Get(object _) => Current;
    public bool IsDestroyed { get; set; }
    public bool IsBattlePaused { get; set; }
    public bool AnyPauseEvent { get; set; }
    public bool IsInAnyPauseEvent() => AnyPauseEvent;
}

static class UInternationalizationLibrary
{
    public static string Language = "zh-Hans";
    public static string GetCurrentLanguage() => Language;
}

sealed class VISubfixItem
{
    public GSUIPage Page = new();
    public bool Showing;
    public string? Anchor;
    public string Text = "";
    public GSUIPage GetOwnerPage() => Page;
    public bool IsSubfixInShowing() => Showing;
}

namespace WkAccess.A11y
{
    internal static class A11yTolk
    {
        public sealed class Said
        {
            public string Text = "";
            public bool Interrupt, BypassSuppress, BypassBannerHold;
        }
        public static bool Suppressed;
        public static bool Speaking;
        public static readonly List<Said> Spoken = new();
        public static bool IsSpeaking() => Speaking;
        public static void Speak(string text, bool interrupt = false, bool bypassSuppress = false, bool bypassBannerHold = false)
        {
            if (Suppressed && !bypassSuppress) return;
            Spoken.Add(new Said { Text = text, Interrupt = interrupt, BypassSuppress = bypassSuppress, BypassBannerHold = bypassBannerHold });
        }
    }

    internal static class A11yLog
    {
        public static readonly List<string> Warnings = new();
        public static readonly List<string> Infos = new();
        public static void Warning(string message) => Warnings.Add(message);
        public static void Info(string message) => Infos.Add(message);
        public static void Error(string message) { throw new Exception(message); }
    }

    internal static class MonotonicClock { public static long Now => NarrationClock.Now; }
    internal static class SpatialBeep { internal const int SR = 44100; }
}

static class HarmonyHarnessPlaceholder { }
