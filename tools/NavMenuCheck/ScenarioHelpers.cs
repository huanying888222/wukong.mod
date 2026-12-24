using System.Threading;

namespace WkAccess.NavMenuCheck;

public static class H
{
    public static void Init(ScenarioContext ctx)
    {
        ctx.StepResult<string>("init", "读取 CurrentMode 触发真实静态构造并核对 RouteFollower/DefeatSpeaker 订阅", () =>
        {
            var mode = NavMenu.CurrentMode;
            return mode.ToString();
        }, r =>
        {
            Eq(r.ReturnValue, "Idle", "初始模式");
            Eq(RouteFollower.ArrivedSubscriberCount, 1, "RouteFollower.Arrived 订阅数");
            Eq(RouteFollower.AutoStoppedSubscriberCount, 1, "RouteFollower.AutoStopped 订阅数");
            Eq(DefeatSpeaker.DefeatedSubscriberCount, 1, "DefeatSpeaker.Defeated 订阅数");
        });
    }

    public static void Check(bool condition, string message)
    {
        if (!condition) throw new CaseFailureException(message);
    }

    public static void Eq<T>(T actual, T expected, string message)
    {
        if (!EqualityComparer<T>.Default.Equals(actual, expected))
            throw new CaseFailureException($"{message}：期望 {expected}，实际 {actual}");
    }

    public static StoryData.StoryStation Station(string name, string label, bool optional = false, bool hidden = false,
        bool final = false, float arriveRadius = 0, FVector? pos = null)
    {
        var st = new StoryData.StoryStation
        {
            Name = name,
            Optional = optional,
            Hidden = hidden,
            Final = final,
            ArriveRadius = arriveRadius,
            Pos = pos,
        };
        NavTestState.Label(st, label);
        return st;
    }

    public static StoryData.StoryLine Line(string name, params StoryData.StoryStation[] stations)
        => new() { Name = name, Route = stations.ToList() };

    public static void Chapter(int id, string name, params StoryData.StoryLine[] lines)
    {
        var ch = new StoryData.StoryChapter
        {
            ChapterId = id,
            Name = name,
            Lines = lines.ToList(),
        };
        NavTestState.Chapter = ch;
        NavTestState.CurrentChapter = id;
    }

    public static void Resolve(StoryData.StoryStation st, float x, float y, float z,
        bool coordsFallback = false, AActor? actor = null, FVector? backup = null)
    {
        NavTestState.AddResolve(st, new StoryData.StationResolve
        {
            Pos = new FVector(x, y, z),
            Actor = actor,
            CoordsFallback = coordsFallback,
            BackupPos = backup,
        });
    }

    public static void Player(float x, float y, float z)
        => NavTestState.EnsurePlayer(new FVector(x, y, z));

    public static void ScanBuilding(string name, float x, float y, float z, AActor? actor = null)
        => EnvironmentScanner.LastSpokenBuilding = new ScanTarget
        {
            Name = name,
            Position = new FVector(x, y, z),
            Actor = actor,
        };

    public static void ScanInteract(string name, float x, float y, float z, AActor? actor = null)
        => EnvironmentScanner.LastSpokenInteract = new ScanTarget
        {
            Name = name,
            Position = new FVector(x, y, z),
            Actor = actor,
        };

    public static void ScanEnemy(string name, float x, float y, float z, AActor? actor = null)
        => EnvironmentScanner.LastSpokenEnemy = new ScanTarget
        {
            Name = name,
            Position = new FVector(x, y, z),
            Actor = actor,
        };

    public static string LabelLastStart(string label)
    {
        var owner = NavTestState.LastStartOwner();
        Check(owner != null, "本步没有 StartFollowTo owner，无法标注");
        return NavTestState.Label(owner, label);
    }

    public static RouteCallDto LastStart(StepRecord r)
    {
        var call = r.NewRouteCalls.LastOrDefault(c => c.Kind == "StartFollowTo");
        Check(call != null, "本步没有 StartFollowTo 记录");
        return call!;
    }

    public static RouteCallDto[] StopCalls(StepRecord r)
        => r.NewRouteCalls.Where(c => c.Kind == "StopIfOwner").ToArray();

    public static void Speech(StepRecord r, params string[] expected)
    {
        var actual = r.NewSpeeches;
        if (actual.Count != expected.Length || !actual.SequenceEqual(expected))
            throw new CaseFailureException($"播报不符：期望 [{string.Join(" | ", expected)}]，实际 [{string.Join(" | ", actual)}]");
    }

    public static void NoSpeech(StepRecord r)
    {
        if (r.NewSpeeches.Count != 0)
            throw new CaseFailureException($"不应播报，实际 [{string.Join(" | ", r.NewSpeeches)}]");
    }

    public static void ContainsSpeech(StepRecord r, string fragment)
    {
        if (!r.NewSpeeches.Any(s => s.Contains(fragment, StringComparison.Ordinal)))
            throw new CaseFailureException($"本步播报未包含 {fragment}，实际 [{string.Join(" | ", r.NewSpeeches)}]");
    }

    public static void WaitUntil(Func<bool> condition, string what, int timeoutMs = 15000)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.ElapsedMilliseconds > timeoutMs)
                throw new CaseFailureException($"等待超时：{what}");
            Thread.Sleep(20);
        }
    }

    public static void WaitTeleportConfirmed()
    {
        WaitUntil(() => NavTestState.ConfirmedCleanupCount > 0, "真实 TeleportHelper 确认到达并调用 NavMenu.OnTeleportArrived");
        Thread.Sleep(120);
    }

    public static void WaitTeleportOutcome(string outcome)
    {
        WaitUntil(() => NavTestState.LastTeleportOutcome == outcome,
            $"真实 TeleportHelper 结果 {outcome}", 15000);
        if (outcome == "Failed")
            WaitUntil(() => NavTestState.SpeechesSnapshot().Any(s => s.Text.Contains("传送失败，导航保留", StringComparison.Ordinal)),
                "失败播报");
        else if (outcome == "Unconfirmed")
            WaitUntil(() => NavTestState.SpeechesSnapshot().Any(s => s.Text.Contains("无法确认位置，导航保留", StringComparison.Ordinal)),
                "未确认播报");
        Thread.Sleep(120);
    }

    public static void ClearPlayer() => NavTestState.Pawn = null;

    public static void StopNavigationKeepLocks()
        => RouteFollower.Stop();

    public static void SetClock(int tick) => TestClock.Set(tick);

    public static void ResetTeleportObservation()
    {
        NavTestState.ConfirmedCleanupCount = 0;
        NavTestState.LastTeleportOutcome = "";
    }
}
