using UnrealEngine.Engine;
using UnrealEngine.Runtime;

namespace WkAccess.ScanLandingCheck;

public sealed record LogEvent(string Level, string Text);
public sealed record SpeechEvent(string Text);
public sealed record MoveEvent(FVector Target, bool ForceUpdate, int Index);

/// <summary>测试专用外部世界替身：平面/缺口、障碍、伪角色位置、预载端点与读屏输出。</summary>
public static class TestState
{
    public static readonly object Sync = new();
    static readonly List<LogEvent> _logs = new();
    static readonly List<SpeechEvent> _speeches = new();
    static readonly List<MoveEvent> _moves = new();
    static readonly List<float> _facings = new();
    static int _preloadArm;
    public static int PreloadAborts;
    static int _preloadRelease;
    static int _gameThread;
    static int _beep;
    static int _cleanupStub;

    public static UWorld? World;
    public static FakePawn? Pawn;
    public static AController? Controller;
    public static Func<float, float, float?> GroundAt = (x, y) => 0f;
    public static readonly List<(float X, float Y, float R)> Obstacles = new();
    public static bool UseNavigationProjection;
    public static FVector NavigationOffset;
    public static Action<AActor, FVector, int>? MoveHandler;
    public static string PreloadName = "";
    public static FVector PreloadTarget;
    public static int GroundQueryCount;

    public static void BeginScenario()
    {
        lock (Sync)
        {
            _logs.Clear(); _speeches.Clear(); _moves.Clear(); _facings.Clear();
            PreloadAborts = 0;
            _preloadArm = _preloadRelease = _gameThread = _beep = _cleanupStub = 0;
            World = new UWorld();
            Controller = new AController();
            Pawn = new FakePawn { BaseLocation = new FVector(500, 0, 90) };
            GroundAt = (x, y) => 0f;
            Obstacles.Clear();
            UseNavigationProjection = false;
            NavigationOffset = default;
            MoveHandler = null;
            PreloadName = "";
            PreloadTarget = default;
            GroundQueryCount = 0;
        }
        GameStateTest.Set("test://map10", 10, 10, true);
        EnvironmentScanner.LastSpokenEnemy = EnvironmentScanner.LastSpokenInteract = EnvironmentScanner.LastSpokenBuilding = null;
        RouteFollowerTest.Reset();
        NavMenu.TestResetForCheck();
    }

    public static void PutLog(string level, string text) { lock (Sync) _logs.Add(new(level, text)); }
    public static void PutSpeech(string text) { lock (Sync) _speeches.Add(new(text)); }
    public static void NoteGameThread() { lock (Sync) _gameThread++; }
    public static void NoteFacing(float yaw) { lock (Sync) _facings.Add(yaw); }
    public static void NoteBeep() { lock (Sync) _beep++; }
    public static void NoteCleanupStub() { lock (Sync) _cleanupStub++; }
    public static void NotePreloadArm(string name, FVector target)
    {
        lock (Sync) { _preloadArm++; PreloadName = name; PreloadTarget = target; }
    }
    public static void NotePreloadRelease() { lock (Sync) _preloadRelease++; }

    public static void ApplyMove(AActor actor, FVector position, bool forceUpdate)
    {
        int index;
        lock (Sync)
        {
            _moves.Add(new MoveEvent(position, forceUpdate, _moves.Count + 1));
            index = _moves.Count;
        }
        var handler = MoveHandler;
        if (handler != null) handler(actor, position, index);
        else actor.ApplyLocation(position);
    }

    public static bool TraceLine(FVector start, FVector end, out FHitResult hit)
    {
        hit = default;
        float? gz;
        lock (Sync) { GroundQueryCount++; gz = GroundAt(start.X, start.Y); }
        if (!gz.HasValue) return false;
        if (start.Z >= gz.Value && end.Z <= gz.Value)
        {
            hit.BlockingHit = true;
            hit.ImpactPoint = new FVector(start.X, start.Y, gz.Value);
            hit.ImpactNormal = new FVector(0, 0, 1);
            return true;
        }
        return false;
    }

    public static bool TraceCapsule(FVector start, FVector end, float radius, float halfHeight, out FHitResult hit)
    {
        hit = default;
        // 站立空间短扫或身体扫掠：测试障碍是水平圆；足迹/地面走 LineTrace。
        if (end.Z <= start.Z - 10f) return false;
        lock (Sync)
        {
            foreach (var o in Obstacles)
            {
                double dx = start.X - o.X, dy = start.Y - o.Y;
                if (Math.Sqrt(dx * dx + dy * dy) < o.R + radius)
                {
                    hit.BlockingHit = true;
                    hit.StartPenetrating = true;
                    hit.ImpactPoint = start;
                    hit.ImpactNormal = new FVector(0, 0, 1);
                    return true;
                }
            }
        }
        return false;
    }

    public static bool ProjectNavigation(FVector candidate, out FVector projected)
    {
        if (UseNavigationProjection)
        {
            projected = new FVector(candidate.X + NavigationOffset.X, candidate.Y + NavigationOffset.Y, candidate.Z + NavigationOffset.Z);
            return true;
        }
        projected = default;
        return false;
    }

    public static List<LogEvent> Logs() { lock (Sync) return _logs.ToList(); }
    public static List<SpeechEvent> Speeches() { lock (Sync) return _speeches.ToList(); }
    public static List<MoveEvent> Moves() { lock (Sync) return _moves.ToList(); }
    public static List<float> Facings() { lock (Sync) return _facings.ToList(); }
    public static int PreloadArm => _preloadArm;
    public static int PreloadRelease => _preloadRelease;
    public static int GameThreadCalls => _gameThread;
    public static int BeepCalls => _beep;
    public static int CleanupStubCalls => _cleanupStub;
}

public sealed class FakePawn : ACharacter
{
    public long DriftWhenTick;
    public FVector DriftOffset;
    public override FVector GetActorLocation()
    {
        if (DriftWhenTick != 0 && Environment.TickCount64 >= DriftWhenTick)
        {
            BaseLocation = new FVector(BaseLocation.X + DriftOffset.X, BaseLocation.Y + DriftOffset.Y, BaseLocation.Z + DriftOffset.Z);
            DriftWhenTick = 0;
        }
        return BaseLocation;
    }
}

public static class EngineStubs
{
    // 仅用于把测试世界注入生产代码已绑定的外部入口。
    public static void Install() { }
}
