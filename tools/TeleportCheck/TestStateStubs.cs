using System.Diagnostics;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;

namespace WkAccess.TeleportCheck;

/// <summary>测试里的玩家角色：位置和读取异常都由场景控制。</summary>
public sealed class FakePawn : APawn
{
    float _x, _y, _z;

    public void SetLocation(FVector p)
    {
        _x = p.X; _y = p.Y; _z = p.Z;
    }

    public override FVector GetActorLocation()
    {
        if (TestState.ThrowLocationRead) throw new InvalidOperationException("测试替身：读取角色位置异常");
        return new FVector(_x, _y, _z);
    }
}

public sealed record LogRecord(string Level, string Text, double ElapsedMs);
public sealed record SpeechRecord(string Text, double ElapsedMs);
public sealed record MoveRequest(FVector Target, double ElapsedMs);

/// <summary>所有替身共享的本次场景状态。场景串行执行，后台任务也通过锁写事件。</summary>
public static class TestState
{
    public static readonly object Sync = new();

    static readonly List<LogRecord> _logs = new();
    static readonly List<SpeechRecord> _speeches = new();
    static readonly List<MoveRequest> _moves = new();

    static long _startTicks;
    static int _gameThreadCalls;
    static int _preloadArmCalls;
    static int _preloadReleaseCalls;
    static int _arrivalCleanupCalls;
    static int _forceReannounceCalls;
    static int _facingCalls;
    static int _beepCalls;

    public static FakePawn? Pawn;
    public static bool ThrowLocationRead;
    public static Action<MoveRequest>? MoveHandler;
    public static Func<string, Task>? PreloadFactory;
    public static FVector? InteractLandingOverride;
    public static bool InteractLandingAvailable;
    public static float FacingYaw = 90f;
    public static bool SpatialBeepReady = true;
    public static bool NavigationRetained = true;

    public static void BeginScenario()
    {
        lock (Sync)
        {
            _logs.Clear();
            _speeches.Clear();
            _moves.Clear();
            _gameThreadCalls = 0;
            _preloadArmCalls = 0;
            _preloadReleaseCalls = 0;
            _arrivalCleanupCalls = 0;
            _forceReannounceCalls = 0;
            _facingCalls = 0;
            _beepCalls = 0;
            Pawn = null;
            ThrowLocationRead = false;
            MoveHandler = null;
            PreloadFactory = null;
            InteractLandingOverride = null;
            InteractLandingAvailable = false;
            FacingYaw = 90f;
            SpatialBeepReady = true;
            NavigationRetained = true;
            _startTicks = Stopwatch.GetTimestamp();
        }
    }

    static double NowMs()
        => (Stopwatch.GetTimestamp() - _startTicks) * 1000.0 / Stopwatch.Frequency;

    public static void RecordLog(string level, string text)
    {
        lock (Sync) _logs.Add(new LogRecord(level, text, NowMs()));
    }

    public static void RecordSpeech(string text)
    {
        lock (Sync) _speeches.Add(new SpeechRecord(text, NowMs()));
    }

    public static void RecordMove(FVector target)
    {
        lock (Sync) _moves.Add(new MoveRequest(target, NowMs()));
    }

    public static void RecordGameThreadInvocation()
    {
        lock (Sync) _gameThreadCalls++;
    }

    public static void RecordPreloadArm()
    {
        lock (Sync) _preloadArmCalls++;
    }

    public static void RecordPreloadRelease()
    {
        lock (Sync) _preloadReleaseCalls++;
    }

    public static void RecordArrivalCleanup()
    {
        lock (Sync)
        {
            _arrivalCleanupCalls++;
            NavigationRetained = false;
        }
    }

    public static void RecordForceReannounce()
    {
        lock (Sync) _forceReannounceCalls++;
    }

    public static void RecordFacing(float yaw)
    {
        lock (Sync)
        {
            _facingCalls++;
            FacingYaw = yaw;
        }
    }

    public static void RecordBeep()
    {
        lock (Sync) _beepCalls++;
    }

    public static List<LogRecord> Logs()
    {
        lock (Sync) return _logs.ToList();
    }

    public static List<SpeechRecord> Speeches()
    {
        lock (Sync) return _speeches.ToList();
    }

    public static List<MoveRequest> Moves()
    {
        lock (Sync) return _moves.ToList();
    }

    public static (int GameThreadCalls, int PreloadArmCalls, int PreloadReleaseCalls,
        int ArrivalCleanupCalls, int ForceReannounceCalls, int FacingCalls, int BeepCalls) Counters()
    {
        lock (Sync)
        {
            return (_gameThreadCalls, _preloadArmCalls, _preloadReleaseCalls,
                _arrivalCleanupCalls, _forceReannounceCalls, _facingCalls, _beepCalls);
        }
    }
}
