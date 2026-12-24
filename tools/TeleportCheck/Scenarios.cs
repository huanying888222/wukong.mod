using System.Diagnostics;
using System.Text.RegularExpressions;

namespace WkAccess.TeleportCheck;

public sealed class ScenarioSpec
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string ExpectedOutcome { get; init; } = "";
    public string ExpectedSpeech { get; init; } = "";
    public string RawTargetText { get; init; } = "";
    public Action Setup { get; init; } = () => { };
    public bool WaitForSpeech { get; init; } = true;
    public int FixedWaitMs { get; init; }
    public Func<ScenarioObservation, List<string>> Validate { get; init; } = _ => new List<string>();
}

public static class Scenarios
{
    public const float TX = 100000f;
    public const float TY = 100000f;
    public const float TZ = 10000f;
    public static readonly FVector Target = new FVector(TX, TY, TZ);

    static readonly Regex OperationRegex = new(@"\[传送\] 操作#(\d+) 开始:", RegexOptions.Compiled);
    static readonly Regex ResultRegex = new(@"\[传送\] 操作#(\d+) 结果=([A-Za-z]+)", RegexOptions.Compiled);

    public static IReadOnlyList<ScenarioSpec> All { get; } = Build();

    static IReadOnlyList<ScenarioSpec> Build() => new List<ScenarioSpec>
    {
        Spec("S01", "普通剧情站点正常到达", "ConfirmedArrived", "已到达普通站点",
            Setup: () =>
            {
                SetPawn(0, 0, 0);
                SetExactMove();
                Start("普通站点");
            },
            Validate: o =>
            {
                var p = ExpectSuccess(o, "已到达普通站点");
                ExpectResult(o, p, "ConfirmedArrived");
                ExpectCounts(o, p, moves: 1, cleanup: 1, preloadArms: 1, preloadReleases: 1, navRetained: false);
                ExpectBetween(o, p, 2200, 8000, "普通传送到达播报延时");
                return p;
            }),
        Spec("S02", "交互点正常到达", "ConfirmedArrived", "已到达交互点",
            Setup: () =>
            {
                SetPawn(0, 0, 0);
                TestState.InteractLandingAvailable = true;
                TestState.InteractLandingOverride = new FVector(TX + 300, TY, TZ);
                SetExactMove();
                Start("交互点", withInteractTarget: true);
            },
            Validate: o =>
            {
                var p = ExpectSuccess(o, "已到达交互点");
                ExpectResult(o, p, "ConfirmedArrived");
                ExpectCounts(o, p, moves: 1, cleanup: 1, preloadArms: 1, preloadReleases: 1, navRetained: false);
                ExpectEqual(o.FacingCalls, 1, "交互点转向次数", p);
                ExpectEqual(o.ForceReannounceCalls, 1, "交互提示补播次数", p);
                ExpectLastMoveAround(o, p, new FVector(TX + 300, TY, TZ), "交互锚点落点");
                return p;
            }),
        Spec("S03", "怪物快速传送正常到达", "ConfirmedArrived", "已到达怪物",
            Setup: () =>
            {
                SetPawn(0, 0, 0);
                SetExactMove();
                Start("怪物", monster: true, live: true);
            },
            Validate: o =>
            {
                var p = ExpectSuccess(o, "已到达怪物");
                ExpectResult(o, p, "ConfirmedArrived");
                ExpectCounts(o, p, moves: 1, cleanup: 1, preloadArms: 0, preloadReleases: 0, navRetained: false);
                ExpectBetween(o, p, 250, 2000, "怪物快速传送到达播报延时");
                return p;
            }),
        Spec("S04", "第一次移动失败，重试后到达", "ConfirmedArrived", "已到达补踢后到达",
            Setup: () =>
            {
                SetPawn(0, 0, 0);
                int calls = 0;
                TestState.MoveHandler = request =>
                {
                    if (Interlocked.Increment(ref calls) == 1)
                        throw new InvalidOperationException("测试：第一次移动接口抛异常");
                    TestState.Pawn?.SetLocation(request.Target);
                };
                Start("补踢后到达");
            },
            Validate: o =>
            {
                var p = ExpectSuccess(o, "已到达补踢后到达");
                ExpectResult(o, p, "ConfirmedArrived");
                ExpectCounts(o, p, moves: 2, cleanup: 1, preloadArms: 1, preloadReleases: 1, navRetained: false);
                return p;
            }),
        Spec("S05", "移动接口抛异常", "Failed", "传送失败，导航保留",
            Setup: () =>
            {
                SetPawn(0, 0, 0);
                TestState.MoveHandler = _ => throw new InvalidOperationException("测试：移动接口抛异常");
                Start("移动异常");
            },
            Validate: o => ExpectFailure(o, "传送失败，导航保留", "Failed", moves: 3, preloadArms: 1, preloadReleases: 1)),
        Spec("S06", "角色在等待期间为空", "Unconfirmed", "无法确认位置，导航保留",
            Setup: () =>
            {
                SetPawn(0, 0, 0);
                TestState.PreloadFactory = _ => Task.Run(async () =>
                {
                    await Task.Delay(120);
                    TestState.Pawn = null;
                });
                SetExactMove();
                Start("角色为空");
            },
            Validate: o => ExpectFailure(o, "无法确认位置，导航保留", "Unconfirmed", moves: 0, preloadArms: 1, preloadReleases: 1)),
        Spec("S07", "读取角色位置抛异常", "Unconfirmed", "无法确认位置，导航保留",
            Setup: () =>
            {
                SetPawn(0, 0, 0);
                TestState.PreloadFactory = _ => Task.Run(async () =>
                {
                    await Task.Delay(120);
                    TestState.ThrowLocationRead = true;
                });
                SetExactMove();
                Start("位置异常");
            },
            Validate: o => ExpectFailure(o, "无法确认位置，导航保留", "Unconfirmed", moves: 0, preloadArms: 1, preloadReleases: 1)),
        Spec("S08", "角色仍在原地", "Failed", "传送失败，导航保留",
            Setup: () =>
            {
                SetPawn(0, 0, 0);
                TestState.MoveHandler = _ => { };
                Start("仍在原地");
            },
            Validate: o => ExpectFailure(o, "传送失败，导航保留", "Failed", moves: 3, preloadArms: 1, preloadReleases: 1)),
        Spec("S09", "角色距离目标79米", "Failed", "传送失败，导航保留",
            Setup: () =>
            {
                SetPawn(0, 0, 0);
                TestState.MoveHandler = r => TestState.Pawn?.SetLocation(new FVector(r.Target.X + 7900, r.Target.Y, r.Target.Z));
                Start("距离79米");
            },
            Validate: o => ExpectFailure(o, "传送失败，导航保留", "Failed", moves: 3, preloadArms: 1, preloadReleases: 1)),
        Spec("S10", "角色距离目标120米", "Failed", "传送失败，导航保留",
            Setup: () =>
            {
                SetPawn(0, 0, 0);
                TestState.MoveHandler = r => TestState.Pawn?.SetLocation(new FVector(r.Target.X + 12000, r.Target.Y, r.Target.Z));
                Start("距离120米");
            },
            Validate: o => ExpectFailure(o, "传送失败，导航保留", "Failed", moves: 3, preloadArms: 1, preloadReleases: 1)),
        Spec("S11", "目标水平坐标相同但高度差30米", "Failed", "传送失败，导航保留",
            Setup: () =>
            {
                SetPawn(0, 0, 0);
                TestState.MoveHandler = r => TestState.Pawn?.SetLocation(new FVector(r.Target.X, r.Target.Y, r.Target.Z + 3000));
                Start("高度差30米");
            },
            Validate: o => ExpectFailure(o, "传送失败，导航保留", "Failed", moves: 3, preloadArms: 1, preloadReleases: 1)),
        Spec("S12", "角色已离开原地但仍未到达落点", "Failed", "传送失败，导航保留",
            Setup: () =>
            {
                SetPawn(0, 0, 0);
                TestState.MoveHandler = r => TestState.Pawn?.SetLocation(new FVector(r.Target.X + 5000, r.Target.Y, r.Target.Z));
                Start("离开原地未到达");
            },
            Validate: o => ExpectFailure(o, "传送失败，导航保留", "Failed", moves: 3, preloadArms: 1, preloadReleases: 1)),
        Spec("S13", "传送A未完成时切换传送B", "ConfirmedArrived", "已到达新目标B",
            WaitForSpeech: false, FixedWaitMs: 3600,
            Setup: () =>
            {
                SetPawn(0, 0, 0);
                SetExactMove();
                Start("旧目标A");
                Thread.Sleep(30);
                Start("新目标B");
            },
            Validate: o =>
            {
                var p = ExpectSuccess(o, "已到达新目标B");
                ExpectResult(o, p, "ConfirmedArrived");
                RequireAnyResult(o, p, "Superseded");
                ExpectNoSpeechContaining(o, p, "旧目标A");
                ExpectCounts(o, p, moves: 1, cleanup: 1, preloadArms: 2, preloadReleases: 1, navRetained: false);
                RequireOperations(o, p, 2);
                return p;
            }),
        Spec("S14", "传送A未完成时热重载", "Superseded", "",
            WaitForSpeech: false, FixedWaitMs: 3300,
            Setup: () =>
            {
                SetPawn(0, 0, 0);
                SetExactMove();
                Start("热重载旧目标A");
                Thread.Sleep(80);
                TeleportHelper.Stop();
                TeleportHelper.SetAlive();
            },
            Validate: o =>
            {
                var p = new List<string>();
                RequireAnyResult(o, p, "Superseded");
                RequireOperations(o, p, 1);
                ExpectEqual(o.SpeechCount, 0, "热重载后旧任务播报次数", p);
                ExpectCounts(o, p, moves: 0, cleanup: 0, preloadArms: 1, preloadReleases: 0, navRetained: true);
                return p;
            }),
        Spec("S15", "传送A的延迟结果晚于传送B返回", "ConfirmedArrived", "已到达新目标B",
            WaitForSpeech: false, FixedWaitMs: 7200,
            Setup: () =>
            {
                SetPawn(0, 0, 0);
                SetExactMove();
                int arm = 0;
                TestState.PreloadFactory = _ =>
                {
                    int n = Interlocked.Increment(ref arm);
                    return n == 1
                        ? Task.Run(async () => await Task.Delay(4000))
                        : Task.CompletedTask;
                };
                Start("延迟旧目标A");
                Thread.Sleep(40);
                Start("新目标B");
            },
            Validate: o =>
            {
                var p = ExpectSuccess(o, "已到达新目标B");
                ExpectResult(o, p, "ConfirmedArrived");
                RequireAnyResult(o, p, "Superseded");
                ExpectNoSpeechContaining(o, p, "延迟旧目标A");
                ExpectCounts(o, p, moves: 1, cleanup: 1, preloadArms: 2, preloadReleases: 1, navRetained: false);
                RequireOperations(o, p, 2);
                return p;
            }),
        Spec("S16", "连续快速切换多个目标", "ConfirmedArrived", "已到达最终目标D",
            WaitForSpeech: false, FixedWaitMs: 3600,
            Setup: () =>
            {
                SetPawn(0, 0, 0);
                SetExactMove();
                Start("旧目标A");
                Thread.Sleep(20);
                Start("旧目标B");
                Thread.Sleep(20);
                Start("旧目标C");
                Thread.Sleep(20);
                Start("最终目标D");
            },
            Validate: o =>
            {
                var p = ExpectSuccess(o, "已到达最终目标D");
                ExpectResult(o, p, "ConfirmedArrived");
                RequireAnyResult(o, p, "Superseded");
                ExpectNoSpeechContaining(o, p, "旧目标A");
                ExpectNoSpeechContaining(o, p, "旧目标B");
                ExpectNoSpeechContaining(o, p, "旧目标C");
                ExpectCounts(o, p, moves: 1, cleanup: 1, preloadArms: 4, preloadReleases: 1, navRetained: false);
                RequireOperations(o, p, 4);
                return p;
            }),
        Spec("S17", "开始时角色对象为空", "Unconfirmed", "无法确认位置，导航保留",
            Setup: () =>
            {
                TestState.Pawn = null;
                TestState.MoveHandler = _ => { };
                Start("开始时无角色");
            },
            Validate: o => ExpectFailure(o, "无法确认位置，导航保留", "Unconfirmed", moves: 0, preloadArms: 0, preloadReleases: 0)),
        Spec("S18", "锚点落空后改用保底落点并到达", "ConfirmedArrived", "已到达锚点悬空补踢",
            Setup: () =>
            {
                SetPawn(0, 0, 0);
                TestState.InteractLandingAvailable = true;
                TestState.InteractLandingOverride = new FVector(TX + 300, TY, TZ);
                int calls = 0;
                TestState.MoveHandler = request =>
                {
                    if (Interlocked.Increment(ref calls) == 1)
                        TestState.Pawn?.SetLocation(new FVector(request.Target.X, request.Target.Y, request.Target.Z - 500));
                    else
                        TestState.Pawn?.SetLocation(request.Target);
                };
                Start("锚点悬空补踢", withInteractTarget: true);
            },
            Validate: o =>
            {
                var p = ExpectSuccess(o, "已到达锚点悬空补踢");
                ExpectResult(o, p, "ConfirmedArrived");
                ExpectCounts(o, p, moves: 2, cleanup: 1, preloadArms: 1, preloadReleases: 1, navRetained: false);
                ExpectLastMoveAround(o, p, Target, "悬空后的保底落点");
                return p;
            }),
        Spec("S19", "带固定偏移的目标", "ConfirmedArrived", "已到达固定偏移目标",
            Setup: () =>
            {
                SetPawn(TX, TY + 1000, TZ);
                SetExactMove();
                Start("固定偏移目标");
            },
            Validate: o =>
            {
                var p = ExpectSuccess(o, "已到达固定偏移目标");
                ExpectResult(o, p, "ConfirmedArrived");
                ExpectCounts(o, p, moves: 1, cleanup: 1, preloadArms: 1, preloadReleases: 1, navRetained: false);
                if (o.Moves.Count == 0)
                {
                    p.Add("没有记录到实际落点");
                }
                else
                {
                    var landing = o.Moves[^1].Target;
                    double offsetY = landing.Y - TY;
                    if (offsetY < 100 || offsetY > 400)
                        p.Add($"固定偏移目标最终落点 Y 偏移为 {offsetY:F0}cm，预期约 200cm");
                }
                return p;
            }),
        Spec("S20", "角色在等待期间被销毁", "Unconfirmed", "无法确认位置，导航保留",
            Setup: () =>
            {
                SetPawn(0, 0, 0);
                TestState.PreloadFactory = _ => Task.Run(async () =>
                {
                    await Task.Delay(120);
                    if (TestState.Pawn != null) TestState.Pawn.IsDestroyed = true;
                });
                SetExactMove();
                Start("角色被销毁");
            },
            Validate: o => ExpectFailure(o, "无法确认位置，导航保留", "Unconfirmed", moves: 0, preloadArms: 1, preloadReleases: 1)),
    };

    static ScenarioSpec Spec(string id, string title, string expectedOutcome, string expectedSpeech,
        Action Setup, Func<ScenarioObservation, List<string>> Validate,
        bool WaitForSpeech = true, int FixedWaitMs = 0)
        => new ScenarioSpec
        {
            Id = id,
            Title = title,
            ExpectedOutcome = expectedOutcome,
            ExpectedSpeech = expectedSpeech,
            RawTargetText = TextFormat.Vector(Target),
            Setup = Setup,
            WaitForSpeech = WaitForSpeech,
            FixedWaitMs = FixedWaitMs,
            Validate = Validate,
        };

    static void SetPawn(float x, float y, float z)
    {
        TestState.Pawn = new FakePawn();
        TestState.Pawn.SetLocation(new FVector(x, y, z));
    }

    static void SetExactMove()
        => TestState.MoveHandler = request => TestState.Pawn?.SetLocation(request.Target);

    static void Start(string name, bool withInteractTarget = false, bool monster = false, bool live = false)
    {
        AActor? interactTarget = withInteractTarget ? new AActor() : null;
        TeleportHelper.StartTeleport(name, TX, TY, TZ, 200f, interactTarget, monster, live);
    }

    public static ScenarioObservation Run(ScenarioSpec spec)
    {
        TestState.BeginScenario();
        bool completed = false;
        string completionError = "";
        try
        {
            spec.Setup();
            if (spec.WaitForSpeech)
            {
                completed = WaitUntil(() => TestState.Speeches().Count > 0, 10000);
                if (!completed) completionError = "等待最终播报超时";
                else Thread.Sleep(150);
            }
            else
            {
                Thread.Sleep(spec.FixedWaitMs);
                completed = true;
            }
        }
        catch (Exception ex)
        {
            completionError = ex.GetType().Name + ": " + ex.Message;
        }
        var observation = Observe(spec, completed, completionError);
        if (completed)
        {
            try { observation.Problems = spec.Validate(observation); }
            catch (Exception ex) { observation.Problems = new List<string> { "场景判定异常：" + ex.Message }; }
            observation.Completed = true;
        }
        return observation;
    }

    static ScenarioObservation Observe(ScenarioSpec spec, bool completed, string completionError)
    {
        var logs = TestState.Logs();
        var speeches = TestState.Speeches();
        var moves = TestState.Moves();
        var counters = TestState.Counters();
        var operationIds = logs.Select(l => OperationRegex.Match(l.Text))
            .Where(m => m.Success)
            .Select(m => long.Parse(m.Groups[1].Value))
            .Distinct()
            .ToList();
        var results = logs.Select(l => ResultRegex.Match(l.Text))
            .Where(m => m.Success)
            .Select(m => (Operation: long.Parse(m.Groups[1].Value), Outcome: m.Groups[2].Value))
            .Distinct()
            .ToList();

        FVector? finalPosition = null;
        string finalText = "无角色";
        if (TestState.Pawn != null)
        {
            if (TestState.Pawn.IsDestroyed) finalText = "角色已销毁";
            else
            {
                try
                {
                    finalPosition = TestState.Pawn.GetActorLocation();
                    finalText = TextFormat.Vector(finalPosition);
                }
                catch (Exception ex)
                {
                    finalText = "读取角色位置异常：" + ex.Message;
                }
            }
        }

        var actualLanding = moves.Count > 0 ? moves[^1].Target : (FVector?)null;
        double? h = null, v = null;
        if (finalPosition.HasValue && actualLanding.HasValue)
        {
            double dx = finalPosition.Value.X - actualLanding.Value.X;
            double dy = finalPosition.Value.Y - actualLanding.Value.Y;
            h = Math.Sqrt(dx * dx + dy * dy) / 100.0;
            v = (finalPosition.Value.Z - actualLanding.Value.Z) / 100.0;
        }

        double lastSpeech = speeches.Count > 0 ? speeches.Max(s => s.ElapsedMs) : 0;
        return new ScenarioObservation
        {
            Id = spec.Id,
            Title = spec.Title,
            ExpectedOutcome = spec.ExpectedOutcome,
            ExpectedSpeech = spec.ExpectedSpeech,
            RawTargetText = spec.RawTargetText,
            ActualLandingText = actualLanding.HasValue ? TextFormat.Vector(actualLanding) : "无移动",
            FinalPositionText = finalText,
            SpeechText = TextFormat.JoinSpeech(speeches),
            ResultText = results.Count == 0
                ? "无"
                : string.Join("、", results.Select(r => $"操作#{r.Operation}={r.Outcome}")),
            OperationText = operationIds.Count == 0 ? "无" : string.Join("、", operationIds.Select(id => $"#{id}")),
            HorizontalToLandingM = h,
            VerticalToLandingM = v,
            DurationMs = lastSpeech > 0 ? lastSpeech : spec.FixedWaitMs,
            SpeechCount = speeches.Count,
            SuccessSpeechCount = speeches.Count(s => s.Text.StartsWith("已到达", StringComparison.Ordinal)),
            FailureSpeechCount = speeches.Count(s => s.Text.Contains("导航保留", StringComparison.Ordinal)),
            PreloadArmCalls = counters.PreloadArmCalls,
            PreloadReleaseCalls = counters.PreloadReleaseCalls,
            ArrivalCleanupCalls = counters.ArrivalCleanupCalls,
            ForceReannounceCalls = counters.ForceReannounceCalls,
            FacingCalls = counters.FacingCalls,
            BeepCalls = counters.BeepCalls,
            MoveCount = moves.Count,
            DiscardedCount = results.Count(r => r.Outcome == "Superseded"),
            NavigationRetained = TestState.NavigationRetained,
            OperationIds = operationIds,
            Results = results,
            Moves = moves,
            Speeches = speeches,
            Logs = logs,
            Completed = completed,
            CompletionError = completionError,
        };
    }

    static bool WaitUntil(Func<bool> condition, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (condition()) return true;
            Thread.Sleep(10);
        }
        return condition();
    }

    static List<string> ExpectSuccess(ScenarioObservation o, string expectedSpeech)
    {
        var p = new List<string>();
        if (o.SpeechCount != 1) p.Add($"预期只播报一次，实际 {o.SpeechCount} 次：{o.SpeechText}");
        if (o.SuccessSpeechCount != 1) p.Add($"预期一次到达播报，实际 {o.SuccessSpeechCount} 次");
        if (!o.SpeechText.StartsWith(expectedSpeech, StringComparison.Ordinal))
            p.Add($"到达播报不符：{o.SpeechText}，预期以「{expectedSpeech}」开头");
        if (o.FailureSpeechCount != 0) p.Add("成功场景出现了失败/未确认提示");
        return p;
    }

    static List<string> ExpectFailure(ScenarioObservation o, string expectedSpeech, string expectedOutcome,
        int moves, int preloadArms, int preloadReleases)
    {
        var p = new List<string>();
        if (o.SpeechCount != 1) p.Add($"预期只播报一次，实际 {o.SpeechCount} 次：{o.SpeechText}");
        if (o.SuccessSpeechCount != 0) p.Add("失败场景仍播报了「已到达」");
        if (o.FailureSpeechCount != 1) p.Add($"预期一次失败/未确认提示，实际 {o.FailureSpeechCount} 次");
        if (!o.SpeechText.Contains(expectedSpeech, StringComparison.Ordinal))
            p.Add($"失败提示不符：{o.SpeechText}，预期为「{expectedSpeech}」");
        ExpectResult(o, p, expectedOutcome);
        ExpectCounts(o, p, moves, cleanup: 0, preloadArms, preloadReleases, navRetained: true);
        return p;
    }

    static void ExpectResult(ScenarioObservation o, List<string> p, string expected)
    {
        if (!o.Results.Any(r => r.Outcome == expected))
            p.Add($"结果记录中没有 {expected}；实际：{o.ResultText}");
    }

    static void RequireAnyResult(ScenarioObservation o, List<string> p, string expected)
    {
        if (!o.Results.Any(r => r.Outcome == expected))
            p.Add($"结果记录中没有 {expected}；实际：{o.ResultText}");
    }

    static void RequireOperations(ScenarioObservation o, List<string> p, int minimum)
    {
        if (o.OperationIds.Count < minimum)
            p.Add($"操作编号数量不足：实际 {o.OperationIds.Count}，至少需要 {minimum}");
    }

    static void ExpectCounts(ScenarioObservation o, List<string> p, int moves, int cleanup,
        int preloadArms, int preloadReleases, bool navRetained)
    {
        ExpectEqual(o.MoveCount, moves, "移动调用次数", p);
        ExpectEqual(o.ArrivalCleanupCalls, cleanup, "OnTeleportArrived 调用次数", p);
        ExpectEqual(o.PreloadArmCalls, preloadArms, "预加载 Arm 调用次数", p);
        ExpectEqual(o.PreloadReleaseCalls, preloadReleases, "预加载 ReleaseAfterArrival 调用次数", p);
        if (o.NavigationRetained != navRetained)
            p.Add($"导航保留状态不符：实际 {(o.NavigationRetained ? "保留" : "已清理")}");
    }

    static void ExpectEqual(int actual, int expected, string label, List<string> p)
    {
        if (actual != expected) p.Add($"{label}不符：实际 {actual}，预期 {expected}");
    }

    static void ExpectBetween(ScenarioObservation o, List<string> p, double min, double max, string label)
    {
        if (o.DurationMs < min || o.DurationMs > max)
            p.Add($"{label}不在预期范围：实际 {o.DurationMs:F0}ms，预期 {min:F0}~{max:F0}ms");
    }

    static void ExpectNoSpeechContaining(ScenarioObservation o, List<string> p, string text)
    {
        if (o.Speeches.Any(s => s.Text.Contains(text, StringComparison.Ordinal)))
            p.Add($"旧任务仍播报了「{text}」");
    }

    static void ExpectLastMoveAround(ScenarioObservation o, List<string> p, FVector expected, string label)
    {
        if (o.Moves.Count == 0)
        {
            p.Add("没有记录到实际落点");
            return;
        }
        var actual = o.Moves[^1].Target;
        double dx = actual.X - expected.X, dy = actual.Y - expected.Y, dz = actual.Z - expected.Z;
        double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (dist > 2.0)
            p.Add($"{label}不符：实际 {TextFormat.Vector(actual)}，预期 {TextFormat.Vector(expected)}");
    }
}
