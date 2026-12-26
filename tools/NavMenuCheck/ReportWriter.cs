using System.Text;
using System.Text.Json;

namespace WkAccess.NavMenuCheck;

public static class ReportWriter
{
    public const string QueuedArrivalNote = "S04 延迟到达　旧通知仅解剧情锁，新建筑锁及其导航保留。线程排队由工具模拟。";

    public static void WriteCase(string jsonPath, string textPath, CaseReport report)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(jsonPath)!);
        Directory.CreateDirectory(Path.GetDirectoryName(textPath)!);
        File.WriteAllText(jsonPath, JsonSerializer.Serialize(report, JsonDefaults.Indented), new UTF8Encoding(false));
        File.WriteAllText(textPath, CaseText(report), new UTF8Encoding(false));
    }

    public static void WriteAll(string dir, AllRunReport report)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "NavMenuCheck.json"), JsonSerializer.Serialize(report, JsonDefaults.Indented), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "NavMenuCheck-report.txt"), AllText(report), new UTF8Encoding(false));
    }

    public static string CaseText(CaseReport r)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"案例：{r.Id}　{r.Title}");
        sb.AppendLine($"结果：{r.Status}" + (r.Failure == null ? "" : "；" + r.Failure));
        sb.AppendLine($"业务指纹：{r.BusinessFingerprint}");
        if (r.Id == "S04-events" && r.Status == "通过") sb.AppendLine(QueuedArrivalNote);
        sb.AppendLine($"源码：");
        foreach (var s in r.Sources)
            sb.AppendLine($"  {s.Label}　build={s.BuildSha256}　run={s.RunSha256}　匹配={s.MatchesBuild}");
        sb.AppendLine($"计划步骤：{string.Join(" → ", r.Business.ExpectedSteps)}");
        sb.AppendLine($"最终状态：{StateText(r.Business.FinalState)}");
        sb.AppendLine("步骤：");
        foreach (var step in r.Business.Steps)
        {
            sb.AppendLine($"  [{step.Index}] {step.Name}　{step.Status}　返回值={step.ReturnValue ?? "void"}　模式 {step.ModeBefore}→{step.ModeAfter}");
            if (!string.IsNullOrEmpty(step.Failure)) sb.AppendLine("    失败：" + step.Failure);
            sb.AppendLine("    状态：" + StateText(step.StateAfter));
            if (step.NewSpeeches.Count > 0)
                foreach (var s in step.NewSpeeches) sb.AppendLine("    播报：" + s);
            if (step.NewRouteCalls.Count > 0)
                foreach (var c in step.NewRouteCalls) sb.AppendLine("    导航：" + RouteText(c));
            if (step.NewTeleportCalls.Count > 0)
                foreach (var c in step.NewTeleportCalls) sb.AppendLine("    传送边界：" + TeleText(c));
            if (step.NewGenericCalls.Count > 0)
                foreach (var c in step.NewGenericCalls) sb.AppendLine("    调用：" + GenericText(c));
        }
        sb.AppendLine($"全部播报（{r.Business.Speeches.Count} 条）：");
        int i = 0;
        foreach (var s in r.Business.Speeches)
            sb.AppendLine($"  {++i}. {(s.Interrupt ? "[打断]" : "[排队]")} {s.Text}");
        sb.AppendLine($"全部日志（{r.Business.Logs.Count} 条）：");
        foreach (var l in r.Business.Logs) sb.AppendLine($"  [{l.Level}] {l.Text}");
        return sb.ToString();
    }

    public static string AllText(AllRunReport r)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"NavMenuCheck 总报告　{r.Status}");
        if (r.Cases.Any(c => c.Id == "S04-events" && c.Status == "通过")) sb.AppendLine(QueuedArrivalNote);
        sb.AppendLine($"开始：{r.StartedAt}　结束：{r.FinishedAt}　耗时：{r.DurationMs}ms　进程：{r.ProcessId}");
        sb.AppendLine($"聚合业务指纹：{r.AggregateBusinessFingerprint}");
        if (r.Failure != null) sb.AppendLine("失败：" + r.Failure);
        sb.AppendLine("案例：");
        foreach (var c in r.Cases)
            sb.AppendLine($"  {c.Id}　{c.Status}　{c.Title}" + (c.Failure == null ? "" : "；" + c.Failure) + $"　指纹={c.BusinessFingerprint}");
        sb.AppendLine("源码：");
        foreach (var s in r.Sources)
            sb.AppendLine($"  {s.Label}　build={s.BuildSha256}　run={s.RunSha256}　匹配={s.MatchesBuild}");
        return sb.ToString();
    }

    static string StateText(StateSnapshot s)
    {
        string lines = s.LineMemory.Count == 0
            ? "{}"
            : "{" + string.Join(", ", s.LineMemory.Select(e => $"{e.Chapter}:{e.Line}")) + "}";
        string stations = s.StationMemory.Count == 0
            ? "{}"
            : "{" + string.Join(", ", s.StationMemory.Select(e => $"{e.Chapter}/{e.Line}:{e.Station}")) + "}";
        return $"mode={s.Mode} menuCount={s.MenuCount} sel={s.Sel} lineSel={s.LineSel} inStations={s.InStations} " +
               $"lineMemory={lines} stationMemory={stations} chapter={s.ChapterId} lastBackAt={s.LastBackAt} " +
               $"pending={s.TeleportPending} pendingFar={s.TeleportPendingFar} choice={s.TeleportChoice} " +
               $"landmark={s.LandmarkLock} enemy={s.EnemyLock} interact={s.InteractLock} story={s.StoryLock} lastLock={s.LastLock}";
    }

    static string RouteText(RouteCallDto c)
        => $"{c.Kind} name={c.Name} owner={c.Owner} matched={c.Matched} wasFollowing={c.WasFollowing} " +
           $"pos=({c.X:F0},{c.Y:F0},{c.Z:F0}) backup={c.Backup} radius={c.ArriveRadius} result={c.Result}";

    static string TeleText(TeleportBoundaryCall c)
        => $"{c.Kind} name={c.Name} actor={c.Actor} pos=({c.X},{c.Y},{c.Z}) success={c.Success} liveEnemy={c.LiveEnemy} {c.Detail}";

    static string GenericText(GenericCallDto c)
        => $"{c.Kind} [{string.Join(", ", c.Args.Select(a => a.Key + "=" + a.Value))}] => {c.Result}";
}
