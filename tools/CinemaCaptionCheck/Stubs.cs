// Test-only substitutes for game engine objects, devices and the few unprovided
// cross-group endpoints. None of this file is delivered to csharp/WkAccess.

global using History = System.Collections.Generic.List<string>;

static class FThreading
{
    internal static bool GameThread = true;
    internal static bool IsInGameThread() => GameThread;
}

class BGW_SettingMgrV2
{
    public static bool Show = true;
    public static bool Names = true;
    public static BGW_SettingMgrV2 Get(UWidget widget) => new();
    public bool GetCVBoolByType(ResB1.UISettingConfigType key) =>
        key == ResB1.UISettingConfigType.SubtitleShow ? Show : Names;
}

class UWidget
{
    public bool IsDestroyed;
    public bool Visible = true;
    public bool IsVisible() => Visible;
}

class UTextBlock : UWidget
{
    public string Value = "";
    public string GetText() => Value;
}

class URichTextBlock : UTextBlock { }

record Caption(string Name, string Body);

namespace ResB1
{
    enum UISettingConfigType { SubtitleShow, SubtitleRoleShow }
}

namespace b1.EventDelDefine
{
    public delegate void Del_Void_IntInt(int seq, int movie);
    public delegate void Del_Void();
}

namespace BtlB1
{
    public enum ESequenceType { None = 0, StorySequence = 1, InteractorSequence = 2 }
}

namespace b1
{
    public class UObject { public bool IsDestroyed; }

    public class MovieInstance(int seq, int movie)
    {
        public int SequenceId => seq;
        public int MovieId => movie;
    }

    public class BGS_MovieSystem
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void ConvertToNoCameraMovie(MovieInstance movie) => BGS_EventCollectionCS.Events.Camera = 0;
    }

    public class BGS_GSEventCollection
    {
        public EventDelDefine.Del_Void_IntInt? Evt_NotifyMovieBegin, Evt_NotifyMovieEnd;
        public EventDelDefine.Del_Void? Evt_TerminateAllMovies;
        public int Camera;
        public Func<int> Evt_QueryPlayingSequenceID => () => Camera;
        public Func<bool> Evt_QueryIsPlayingCameraMovie => () => Camera != 0;
    }

    public static class BGS_EventCollectionCS
    {
        public static BGS_GSEventCollection Events = new();
        public static BGS_GSEventCollection Get(UObject world) => Events;
    }

    public class MovieDesc
    {
        public BtlB1.ESequenceType? SequenceType;
        public string SeqDesc = "";
        public string MovieGraphPath = "";
    }

    public static class BGW_GameDB
    {
        public static MovieDesc? GetMovieSequenceDesc(int id) => id switch
        {
            0 => null,
            1 => new() { SequenceType = BtlB1.ESequenceType.StorySequence, SeqDesc = "地名卡", MovieGraphPath = "/Game/Seq/CMG_name_location" },
            2 => new() { SequenceType = BtlB1.ESequenceType.InteractorSequence, SeqDesc = "土地庙上香", MovieGraphPath = "/Game/Seq/Interactor_Shrine" },
            20 => new() { SequenceType = BtlB1.ESequenceType.InteractorSequence, SeqDesc = "打坐", MovieGraphPath = "/Game/Seq/RebirthPoint" },
            41 => new() { SequenceType = BtlB1.ESequenceType.StorySequence, SeqDesc = "灵虚子进战", MovieGraphPath = "/Game/Seq/Boss/Intro" },
            42 => new() { SequenceType = BtlB1.ESequenceType.StorySequence, SeqDesc = "转阶段", MovieGraphPath = "/Game/Seq/Boss/Phase2" },
            43 => new() { SequenceType = BtlB1.ESequenceType.StorySequence, SeqDesc = "", MovieGraphPath = "/Game/Seq/boss_die_battlewin" },
            50 => new() { SequenceType = BtlB1.ESequenceType.InteractorSequence, SeqDesc = "击败某妖", MovieGraphPath = "/Game/Seq/boss_die_battlewin" },
            _ => new() { SequenceType = BtlB1.ESequenceType.StorySequence, SeqDesc = "", MovieGraphPath = "/Game/Seq/Story_Normal" },
        };
    }

    public static class UGSE_UMGFuncLib
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool IsMediaBeginPlay(MediaPlayer player) => player.Playing;
    }

    public enum EInputMappingContextTagV2 { Move }

    public class FInputMappingContextInstance
    {
        public EInputMappingContextTagV2 Tag => EInputMappingContextTagV2.Move;
        public bool IsRegisterToSubsystem = true;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void RefreshSubsystem(bool value) => IsRegisterToSubsystem = value;
    }

    public class FInputMappingContextProcessor
    {
        public FInputMappingContextInstance Move = new();
        private Dictionary<EInputMappingContextTagV2, List<FInputMappingContextInstance>> InstancesMap =>
            new() { { EInputMappingContextTagV2.Move, new() { Move } } };
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void BeginBlockCinematicInput(bool a = true, bool b = true, bool c = true) => Move.RefreshSubsystem(false);
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void EndBlockCinematicInput() => Move.RefreshSubsystem(true);
    }

    public class BGW_EnhancedInputMgrV2
    {
        private static readonly BGW_EnhancedInputMgrV2 Manager = new();
        public static BGW_EnhancedInputMgrV2 Get(object context) => Manager;
        public FInputMappingContextProcessor InputMappingContextProcessor = new();
    }

    public class BGW_PauseGameMgr
    {
        private static readonly BGW_PauseGameMgr Manager = new();
        public static BGW_PauseGameMgr Get(object context) => Manager;
        public bool IsBattlePaused;
        public bool Loading;
        public bool IsInAnyPauseEvent() => Loading;
    }

    public class BUC_UnitBarInfoData { public bool IsDead; }

    public static class BGU_DataUtil
    {
        public static T GetReadOnlyData<T>(UObject actor) where T : new() => new();
    }

    public class Desc
    {
        public BtlB1.ESequenceType SequenceType;
        public string SeqDesc = "";
        public string MovieGraphPath = "";
    }
}

namespace WkAccess.A11y.UE
{
    static class WkUtils
    {
        public static UObject? ControlledPawn = new();
        public static UObject? GetControlledPawn() => ControlledPawn;
    }
}

namespace WkAccess.A11y
{
    static class SpatialBeep { internal const int SR = 44100; }
    static class A11yLog
    {
        public static readonly List<string> Warnings = new();
        public static void Info(string text) { }
        public static void Debug(string text) { }
        public static void Warning(string text) => Warnings.Add(text);
    }

    static class A11yTolk
    {
        public static bool Suppressed;
        public static readonly List<string> Lines = new();
        public static readonly List<bool> Interrupts = new();
        public static bool LastInterrupt;
        public static int BannerViolations;
        public static void Speak(string text, bool interrupt = false, bool bypassSuppress = false, bool bypassBannerHold = false)
        {
            if (!bypassBannerHold) BannerViolations++;
            LastInterrupt = interrupt;
            Interrupts.Add(interrupt);
            Lines.Add(text);
        }
    }
}

namespace WkAccess.A11yMod
{
    public enum SettingKind { Bool, Int, Action, Key, Cycle }

    public sealed class SettingDef
    {
        public string Key = "";
        public string Name = "";
        public SettingKind Kind;
        public bool DefaultBool;
        public string OnText = "开";
        public string OffText = "关";
        public Func<bool>? ReadBool;
        public Action<bool>? ApplyBool;
        public int DefaultInt;
        public Func<int>? ReadInt;
        public Action<int>? ApplyInt;
    }

    public sealed class SettingGroup
    {
        public string Name = "";
        public List<SettingDef> Items = new();
    }

    static class GameWindow
    {
        public static bool Foreground = true;
        public static bool IsForeground() => Foreground;
    }

    static class GameFrameTick
    {
        public sealed class Entry
        {
            internal readonly string Name;
            internal readonly Action Callback;
            internal Entry(string name, Action callback) { Name = name; Callback = callback; }
            public bool Quiet;
        }
        private static readonly List<Entry> Work = new();
        public static int Count => Work.Count;
        public static Entry Register(string name, int interval, Action callback)
        {
            var entry = new Entry(name, callback);
            Work.Add(entry);
            return entry;
        }
        public static void Unregister(Entry? entry) { if (entry != null) Work.Remove(entry); }
        public static void Dispatch()
        {
            foreach (var entry in Work.ToArray())
            {
                if (Work.Contains(entry)) entry.Callback();
            }
        }
        public static void ResetForTests() => Work.Clear();
        public static void RequireIdle(string label)
        {
            if (Work.Count != 0) throw new Exception($"{label}: 仍有 {Work.Count} 个常驻/延时任务 [{string.Join(",", Work.Select(x => x.Name))}]");
        }
    }

    static class MenuGate
    {
        public static bool WorldInputReady = true;
        public static bool OffBattleMain(out string why)
        {
            why = WorldInputReady ? "" : "UI only";
            return !WorldInputReady;
        }
    }
}

namespace WkAccess.BM
{
    static class GameState
    {
        public static bool IsInGame = true;
        public static bool IsBattleMainShowing = true;
        public static HashSet<int> Pages = new();
        public static bool IsPageOpen(int id) => Pages.Contains(id);
    }
}

namespace WkAccess.BM.Battle
{
    static class CombatTracker
    {
        public static bool Muted;
        public static int Transitions;
        public static readonly List<bool> History = new();
        public static void SetCgMuted(bool inCg)
        {
            if (Muted == inCg) return;
            Muted = inCg;
            Transitions++;
            History.Add(inCg);
        }
        public static void ResetProbe()
        {
            Muted = false;
            Transitions = 0;
            History.Clear();
        }
    }
}

namespace UnrealEngine.MediaAssets
{
    public class UFileMediaSource
    {
        public bool IsDestroyed;
        public string GetPathName() => "/Game/Mock.Mock";
    }
}

namespace B1UI.GSUI
{
    public static class GSG { public static object Context = new(); }
    public enum EnPageID { BattleMainCon, BossRushSettlement, BossIterationsAward, Death, BlackOut, ChapterAward, EndCredits, LoadingAdaptor, ChapterMovie, SeqMediaPlayer, Story, Confirm, ConfirmThree }
    public enum EGSBinkMediaPlayState { Default, Playing, End, Paused }
    public enum EOpenSource { ChapterMovie, PastMemory, Ending }
    public class Prop<T> { public T Value = default!; }
    public class DSChapterMovie { public Prop<EOpenSource> OpenSource = new(); }
    public class DSBlackOut
    {
        public Prop<bool> TargetIsActive = new();
        public bool IsAinmPlaying;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void DoASetActiveBlackOut(bool active) { TargetIsActive.Value = active; IsAinmPlaying = true; }
    }
    public class UIBlackOut(DSBlackOut data)
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void OnAnimFinish() => data.IsAinmPlaying = false;
    }
    public class MediaPlayer
    {
        public bool Playing;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public bool IsPlaying() => Playing;
    }
    public class GSUIView
    {
        public EGSBinkMediaPlayState BinkMediaPlayState;
        public MediaPlayer Player = new();
        protected MediaPlayer GetMediaPlayer() => Player;
    }
    public class UIChapterMovie : GSUIView
    {
        public DSChapterMovie ChapterMovieData = new();
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void BinkEDMoviePlayTargetMovieNowWithResObj(string url = "/Movies/Test.bk2") => BinkMediaPlayState = EGSBinkMediaPlayState.Playing;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void EDMoviePlayTargetMovieNowWithResObj(object? file = null) => BinkMediaPlayState = EGSBinkMediaPlayState.Default;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void OnSeekComplete() => Player.Playing = true;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void EDMovieDoEnd() => BinkMediaPlayState = EGSBinkMediaPlayState.End;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void OnUIPageDestructImpl() => Player.Playing = false;
    }
    public class UISeqMediaPlayer : GSUIView
    {
        public bool Prepare;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void EDMovieStop() => BinkMediaPlayState = EGSBinkMediaPlayState.End;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void BinkEDMovieCacheTargetMovieNowWithResObj(string path) => BinkMediaPlayState = EGSBinkMediaPlayState.Paused;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void EDMovieCacheTargetMovieNowWithResObj(UnrealEngine.MediaAssets.UFileMediaSource file) => Prepare = true;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void OnSeqMediaPlayerRequestPlay()
        {
            if (!Prepare) BinkMediaPlayState = EGSBinkMediaPlayState.Playing;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void OnSeekComplete() => Player.Playing = true;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void EDMovieDoEnd() => BinkMediaPlayState = EGSBinkMediaPlayState.End;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void OnUIPageDestructImpl() => Player.Playing = false;
    }
}

namespace GSE.GSUI
{
    // Production-reflection target only: the story driver reflects GSUIView.GetMediaPlayer.
}

// The story driver resolves GSUIView from the global game namespace set; this alias keeps
// the stub types visible there without duplicating them.
namespace System { }
