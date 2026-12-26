using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.ScanLandingCheck;

namespace WkAccess.BM.Navigation;

public static class StoryData
{
    public sealed class StoryStation { public string Name = ""; public FVector? Pos; }
    public sealed class StationResolve { public FVector Pos; public AActor? Actor; }
    public static StationResolve? NextResolve;
    public static StationResolve? ResolveStation(StoryStation st, float px, float py, float pz) => NextResolve;
}

public static partial class NavMenu
{
    public enum Mode { Idle, Selecting, TeleportConfirm }
    public class NavPoint
    {
        public string Name = "";
        public float X, Y, Z;
        public AActor? Actor;
        public StoryData.StoryStation? Station;
        public int InteractCounterAtLock = -1;
        public EBGUInteractUnitState? InteractStateAtLock;
        public int ReacquireCount, LastReacquireMs, LostCount;
        internal ScanLockIdentity? ScanOrigin;
    }

    static NavPoint? _landmarkLock, _enemyLock, _interactLock, _storyLock, _lastLockSlot;
    static int _menuCount;
    static object? _menuChapter, _lines;
    static bool _inStations;
    static long _menuRevision;
    public static Mode CurrentMode { get; set; }
    internal static StoryData.StoryStation? StationOverride;
    static StoryData.StoryStation? CurrentStation => StationOverride;

    static void Speak(string text, bool interrupt = false) => TestState.PutSpeech(text);
    static bool TutorialBlocked() => false;
    static void ExitMenuState() { CurrentMode = Mode.Idle; _menuCount = 0; _menuChapter = null; _lines = null; _inStations = false; }
    static void Exit(string msg)
    {
        ExitMenuState();
#if WIRED
        _teleportPending = null;
#endif
        if (!string.IsNullOrEmpty(msg)) Speak(msg);
    }
    static NavPoint? CurrentLock()
    {
        if (_lastLockSlot != null && (ReferenceEquals(_lastLockSlot, _storyLock) || ReferenceEquals(_lastLockSlot, _enemyLock)
            || ReferenceEquals(_lastLockSlot, _landmarkLock) || ReferenceEquals(_lastLockSlot, _interactLock))) return _lastLockSlot;
        return _storyLock ?? _enemyLock ?? _landmarkLock ?? _interactLock;
    }
    public static void NoteLockAttached() { }
    static void StealNavigation(NavPoint? newOwner)
    {
        var old = RouteFollower.CurrentOwner as NavPoint;
        if (old != null && !ReferenceEquals(old, newOwner)) UnlockSlot(old);
    }
    static double CalcAzimuth(FVector p, float x, float y) => 0;
    internal static void PlayNearBeep(FVector target, double az, double dist) => TestState.NoteBeep();

#if !WIRED
    internal static Action CaptureTeleportCleanup()
    {
        var landmark = _landmarkLock; var enemy = _enemyLock; var interact = _interactLock; var story = _storyLock;
        return () => { UnlockSlot(enemy); UnlockSlot(interact); UnlockSlot(landmark); UnlockSlot(story); TestState.NoteCleanupStub(); };
    }
    static void UnlockSlot(NavPoint? t)
    {
        if (t == null) return;
        if (_landmarkLock == t) _landmarkLock = null;
        if (_enemyLock == t) _enemyLock = null;
        if (_interactLock == t) _interactLock = null;
        if (_storyLock == t) _storyLock = null;
        if (ReferenceEquals(_lastLockSlot, t)) _lastLockSlot = null;
    }
#endif

    internal static void TestResetForCheck()
    {
        _landmarkLock = _enemyLock = _interactLock = _storyLock = _lastLockSlot = null;
        CurrentMode = Mode.Idle; StationOverride = null; _menuCount = 0; _menuChapter = null; _lines = null;
        _inStations = false; _menuRevision++;
#if WIRED
        _teleportChoice = true; _teleportPending = null; _teleportPendingFar = false;
#endif
        MapBoundsProvider.ForceSameMap = true;
        StoryData.NextResolve = null;
        SettingsMenu.IsOpen = false;
    }

#if WIRED
    internal static bool TestLockEnemy() => LockEnemy(true);
    internal static bool TestLockBuilding() => LockBuilding(true);
    internal static bool TestLockInteract() => LockInteract(true);
    internal static NavPoint? TestEnemyLock => _enemyLock;
    internal static NavPoint? TestInteractLock => _interactLock;
    internal static NavPoint? TestLandmarkLock => _landmarkLock;
    internal static NavPoint? TestStoryLock => _storyLock;
    internal static void TestInstallStory(StoryData.StoryStation st)
    {
        _storyLock = new NavPoint { Name = st.Name, Station = st, X = st.Pos?.X ?? 0, Y = st.Pos?.Y ?? 0, Z = st.Pos?.Z ?? 0 };
        _lastLockSlot = _storyLock;
    }
    internal static void TestInstallOverview(string name, float x, float y, float z, AActor? actor)
    {
        _interactLock = new NavPoint { Name = name, X = x, Y = y, Z = z, Actor = actor };
        _lastLockSlot = _interactLock;
    }
    internal static void TestPrepareStoryMenu(StoryData.StoryStation st)
    {
        StationOverride = st;
        _menuCount = 1;
        _menuChapter = new object();
        _inStations = true;
        CurrentMode = Mode.Selecting;
    }
#else
    internal static bool TestLockEnemy()
    {
        var t = EnvironmentScanner.LastSpokenEnemy;
        if (t?.Actor == null) return false;
        TestInstallEnemy(t.Actor, t.Name, t.Position.X, t.Position.Y, t.Position.Z);
        return true;
    }
    internal static NavPoint? TestEnemyLock => _enemyLock;
    internal static NavPoint? TestInteractLock => _interactLock;
    internal static NavPoint? TestLandmarkLock => _landmarkLock;
    internal static void TestInstallEnemy(AActor actor, string name, float x, float y, float z, bool capture = true)
    {
        _enemyLock = new NavPoint { Name = name, Actor = actor, X = x, Y = y, Z = z,
            ScanOrigin = capture ? ScanLockIdentity.Capture(ScanLockOrigin.Enemy, name, actor) : null };
        _lastLockSlot = _enemyLock;
    }
    internal static void TestInstallBuilding(AActor actor, string name, float x, float y, float z)
    {
        _landmarkLock = new NavPoint { Name = name, Actor = actor, X = x, Y = y, Z = z,
            ScanOrigin = ScanLockIdentity.Capture(ScanLockOrigin.Building, name, actor) };
        _lastLockSlot = _landmarkLock;
    }
    internal static void TestInstallInteract(AActor actor, string name, float x, float y, float z, ScanLockOrigin origin = ScanLockOrigin.Interact)
    {
        _interactLock = new NavPoint { Name = name, Actor = actor, X = x, Y = y, Z = z,
            ScanOrigin = ScanLockIdentity.Capture(origin, name, actor) };
        _lastLockSlot = _interactLock;
    }
    internal static void TestInstallOverview(string name, float x, float y, float z, AActor? actor)
    {
        _interactLock = new NavPoint { Name = name, X = x, Y = y, Z = z, Actor = actor };
        _lastLockSlot = _interactLock;
    }
    internal static void TestInstallStory(StoryData.StoryStation st)
    {
        _storyLock = new NavPoint { Name = st.Name, Station = st, X = st.Pos?.X ?? 0, Y = st.Pos?.Y ?? 0, Z = st.Pos?.Z ?? 0 };
        _lastLockSlot = _storyLock;
    }
#endif

    internal static void TestUnlockAllSlots()
    {
        _landmarkLock = _enemyLock = _interactLock = _storyLock = _lastLockSlot = null;
        RouteFollowerTest.ActiveOwner = null;
    }
}
