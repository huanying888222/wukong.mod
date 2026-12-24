using System.Diagnostics;
using System.Text.Json;

namespace WkAccess.NavMenuCheck;

public sealed class CaseFailureException : Exception
{
    public CaseFailureException(string message) : base(message) { }
}

public sealed class ScenarioContext
{
    readonly List<string> _plan;
    int _next;
    readonly List<StepRecord> _steps = new();

    public string Id { get; }
    public string Title { get; }
    public IReadOnlyList<StepRecord> Steps => _steps;
    public bool AllStepsExecuted => _next == _plan.Count;

    public ScenarioContext(string id, string title, IEnumerable<string> plan)
    {
        Id = id;
        Title = title;
        _plan = plan.ToList();
    }

    public StepRecord Step(string name, string operation, Func<object?> action, Action<StepRecord>? assert = null)
    {
        if (_next >= _plan.Count)
            throw new CaseFailureException($"执行了计划外步骤：{name}（计划 {_plan.Count} 步）");
        if (!string.Equals(_plan[_next], name, StringComparison.Ordinal))
            throw new CaseFailureException($"预定步骤不符：期望 {_plan[_next]}，实际 {name}");

        string modeBefore = NavMenu.CurrentMode.ToString();
        var stateBefore = StateProbe.Snapshot();

        int speechBefore, logBefore, routeBefore, teleBefore, genericBefore;
        lock (NavTestState.Sync)
        {
            speechBefore = NavTestState.Speeches.Count;
            logBefore = NavTestState.Logs.Count;
            routeBefore = NavTestState.RouteCalls.Count;
            teleBefore = NavTestState.TeleportCalls.Count;
            genericBefore = NavTestState.GenericCalls.Count;
        }

        var record = new StepRecord
        {
            Index = _next,
            Name = name,
            Operation = operation,
            Status = "通过",
            ModeBefore = modeBefore,
            StateBefore = stateBefore,
        };

        object? result = null;
        string? failure = null;
        try
        {
            result = action();
        }
        catch (Exception ex)
        {
            failure = "执行异常：" + ex.Message;
        }

        record.ModeAfter = NavMenu.CurrentMode.ToString();
        record.StateAfter = StateProbe.Snapshot();
        record.ReturnValue = result switch
        {
            null => null,
            bool b => b ? "true" : "false",
            _ => result.ToString(),
        };

        lock (NavTestState.Sync)
        {
            record.NewSpeeches = NavTestState.Speeches.Skip(speechBefore)
                .Select(s => s.Text).ToList();
            record.NewLogs = NavTestState.Logs.Skip(logBefore)
                .Select(l => new LogEntry { Level = l.Level, Text = l.Text }).ToList();
            record.NewRouteCalls = NavTestState.RouteCalls.Skip(routeBefore)
                .Select(RouteDto).ToList();
            record.NewTeleportCalls = NavTestState.TeleportCalls.Skip(teleBefore)
                .Select(CloneTele).ToList();
            record.NewGenericCalls = NavTestState.GenericCalls.Skip(genericBefore)
                .Select(g => new GenericCallDto
                {
                    Kind = g.Kind,
                    Args = g.Args.Select(a => new KeyValue { Key = a.Key, Value = a.Value }).ToList(),
                    Result = g.Result,
                }).ToList();
        }

        if (failure != null)
        {
            record.Status = "失败";
            record.Failure = failure;
            _steps.Add(record);
            _next++;
            throw new CaseFailureException($"{name}：{failure}");
        }

        if (assert != null)
        {
            try
            {
                assert(record);
            }
            catch (Exception ex)
            {
                record.Status = "失败";
                record.Failure = "断言失败：" + ex.Message;
                _steps.Add(record);
                _next++;
                throw new CaseFailureException($"{name}：断言失败：{ex.Message}");
            }
        }

        _steps.Add(record);
        _next++;
        return record;
    }

    public StepRecord Step(string name, string operation, Action action, Action<StepRecord>? assert = null)
        => Step(name, operation, () => { action(); return null; }, assert);

    public StepRecord StepResult<T>(string name, string operation, Func<T> action, Action<StepRecord>? assert = null)
        => Step(name, operation, () => (object?)action(), assert);

    public void End()
    {
        if (_next != _plan.Count)
        {
            var missing = _plan.Skip(_next);
            throw new CaseFailureException("预定步骤未全部执行：" + string.Join("；", missing));
        }
    }

    public CaseBusiness BuildBusiness()
    {
        StateSnapshot final;
        try { final = StateProbe.Snapshot(); }
        catch (Exception ex) { final = new StateSnapshot { Mode = "probe-failed:" + ex.Message }; }

        CaseBusiness business;
        lock (NavTestState.Sync)
        {
            business = new CaseBusiness
            {
                Id = Id,
                Title = Title,
                ExpectedSteps = _plan.ToList(),
                Steps = _steps.ToList(),
                FinalState = final,
                Speeches = NavTestState.Speeches.Select(s => new SpeechEntry
                {
                    Text = s.Text,
                    Interrupt = s.Interrupt,
                    BypassSuppress = s.BypassSuppress,
                    BypassBannerHold = s.BypassBannerHold,
                }).ToList(),
                Logs = NavTestState.Logs.Select(l => new LogEntry { Level = l.Level, Text = l.Text }).ToList(),
                RouteCalls = NavTestState.RouteCalls.Select(RouteDto).ToList(),
                TeleportCalls = NavTestState.TeleportCalls.Select(CloneTele).ToList(),
                GenericCalls = NavTestState.GenericCalls.Select(g => new GenericCallDto
                {
                    Kind = g.Kind,
                    Args = g.Args.Select(a => new KeyValue { Key = a.Key, Value = a.Value }).ToList(),
                    Result = g.Result,
                }).ToList(),
            };
        }
        return business;
    }

    static RouteCallDto RouteDto(RouteCall call) => new()
    {
        Kind = call.Kind,
        Name = call.Name,
        X = call.X,
        Y = call.Y,
        Z = call.Z,
        Owner = NavTestState.Label(call.Owner),
        Backup = call.Backup.HasValue
            ? $"({call.Backup.Value.X:F0},{call.Backup.Value.Y:F0},{call.Backup.Value.Z:F0})"
            : "null",
        ArriveRadius = call.ArriveRadius,
        WasFollowing = call.WasFollowing,
        Matched = call.Matched,
        Result = call.Result,
        Detail = call.Detail,
    };

    static TeleportBoundaryCall CloneTele(TeleportBoundaryCall call) => new()
    {
        Kind = call.Kind,
        Name = call.Name,
        Actor = call.Actor,
        X = call.X,
        Y = call.Y,
        Z = call.Z,
        Success = call.Success,
        LiveEnemy = call.LiveEnemy,
        Detail = call.Detail,
    };
}

public static class CaseRunner
{
    public static CaseReport Run(string id, IReadOnlyList<SourceFingerprint> sources, string startedAt, Stopwatch sw)
    {
        var spec = Scenarios.Get(id);
        var report = new CaseReport
        {
            Id = spec.Id,
            Title = spec.Title,
            StartedAt = startedAt,
            ProcessId = System.Environment.ProcessId,
            Sources = sources.ToList(),
        };

        var ctx = new ScenarioContext(spec.Id, spec.Title, spec.Plan);
        string? failure = null;
        try
        {
            spec.Body(ctx);
            ctx.End();
        }
        catch (Exception ex)
        {
            failure = ex.Message;
            if (ex is not CaseFailureException)
                failure = "场景异常：" + ex.Message + "\n" + ex;
        }

        report.Status = failure == null ? "通过" : "失败";
        report.Failure = failure;
        report.Business = ctx.BuildBusiness();
        report.BusinessFingerprint = JsonDefaults.Fingerprint(report.Business);
        report.FinishedAt = DateTime.UtcNow.ToString("O");
        report.DurationMs = sw.ElapsedMilliseconds;
        return report;
    }
}
