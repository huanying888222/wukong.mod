namespace WkAccess.BM;

// 只替换引擎和下游服务，进场判定、订退、初始化、时钟与事件处理来自正式源码。
public enum EPauseEvent { LoadingScreen, Other }
public enum EnPageID { BattleMainCon }
public enum EChangeReason { Set }
public sealed class UIBattleMainCon : GSUIPage { }
public sealed class GSBindProp<T> where T : class
{
    public event Action<EChangeReason, T?, T?>? OnValueChanged;
    public T? Value { get; private set; }
    public bool Watched => OnValueChanged != null;
    public void Set(T? value)
    {
        var old = Value;
        Value = value;
        OnValueChanged?.Invoke(EChangeReason.Set, old, value);
    }
}
sealed class BGWGameInstanceCS
{
    public static int Loading;
    public static BGWGameInstanceCS Get(object context) => new();
    public int GetCurLoadingScreenState() => Loading;
}
sealed class BGUCharacterCS
{
    public static bool Initialized;
    public bool IsDestroyed => false;
    public bool IsBeginPlayFinished() => Initialized;
}
sealed class UGSE_EngineFuncLib
{
    public static UGSE_EngineFuncLib GetFirstLocalPlayerController(object context)
    {
        Probe.Poll("controller");
        return new();
    }
    public BGUCharacterCS GetControlledPawn() => new();
}

public static partial class SceneMonitor
{
    static void TryInitGSG() { }
    public static void PrepareHotReload()
    {
        BGUCharacterCS.Initialized = true;
        Signal('H');
        SetPlayerStartup(() => Probe.Poll("player"));
    }

    public static void ColdStart(bool attach = false)
    {
        GameState.GameplayReady = false;
        GameState.LastScene = GameState.GameScene.Startup;
        SimEnv.FsmState = SGI_Global.None;
        Start();
        SetPlayerStartup(() => Probe.Poll("player"));
        if (!attach) UpdateScene(GameState.GameScene.MainMenu);
    }
    public static void Signal(char signal)
    {
        switch (signal)
        {
            case 'T': UpdateScene(GameState.GameScene.MainMenu); break;
            case 'L': UpdateScene(GameState.GameScene.Loading); break;
            case 'G': UpdateScene(GameState.GameScene.InGame); break;
            case 'O': OnScreenOpened(); break;
            case 'C': OnScreenClosed(); break;
            case 'P': OnEvtPlayerDelayBeginPlayFinished(); break;
            case 'W': LeavingWorld(); break;
            case 'S': OnEvtSetGamePause(EPauseEvent.LoadingScreen, true); break;
            case 'R': OnEvtSetGamePause(EPauseEvent.LoadingScreen, false); break;
            case 'H':
                GSG.GSPageOP!.Showing = true;
                GSG.GSPageOP.TopPage.Set(new UIBattleMainCon());
                CheckEntry();
                break;
            case 'M': GSG.GSPageOP!.TopPage.Set(new GSUIPage()); break;
            default: throw new ArgumentException("Unknown event");
        }
    }
    public static void Signals(string sequence) { foreach (char signal in sequence) Signal(signal); }
}

static class StoryMediaSignals { public static void NotifyChapterPauseChanged(bool paused) { } public static void NotifyEnteredGame() { } }
static class StoryEvents { public static void Recheck() { } }
static class FollowLock { public static void OnSceneReady() { } public static void Reset() { } }
static class SkillCdMonitor { public static void ResumeAfterSceneChange() { } public static void LeaveGameplay() { } }
static class InvisibleMonitor { public static void ResumeAfterSceneChange() { } public static void LeaveGameplay() { } }
static class NativeLockObserver { public static void OnLeaving() { } public static void Stop() { } public static void OnSceneReady() { } }
static class PlayerStanceFacts { public static void Stop() { } public static void OnSceneReady() { } }
static class StatusOnset { public static void Stop() { } }
static class EquipChangeAnnouncer { public static void Stop() { } }
static class InteractTracker { public static void Stop() { } }
static class NavMenu { public static void LeaveGameplay() => Probe.Poll("NavMenu.leave"); }
static class WaypointSonar { public static void ClearAnchor() => Probe.Poll("WaypointSonar.clear"); }
static class WorldEntityScanner { public static void InvalidateCache() { } }
