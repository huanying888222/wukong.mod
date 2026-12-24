using System.Text;

namespace WkAccess.TeleportCheck;

public static class ReportWriter
{
    public static string Build(ReportModel model)
    {
        var sb = new StringBuilder();
        var scenarios = model.Scenarios;
        int toolFailures = scenarios.Count(s => !s.Completed);
        int failedScenarios = scenarios.Count(s => s.Completed && s.Problems.Count > 0);
        int healthy = scenarios.Count(s => s.Completed && s.Problems.Count == 0);
        var newIssues = new List<string>();
        foreach (string problem in model.Thresholds.Validation.Problems)
            newIssues.Add("阈值样本：" + problem);
        foreach (var s in scenarios.Where(s => s.Completed && s.Problems.Count > 0))
            foreach (string problem in s.Problems)
                newIssues.Add($"{s.Id}：{problem}");
        int findings = newIssues.Count;

        sb.AppendLine("TeleportCheck 传送结果离线检查报告");
        sb.AppendLine("检查时间：" + model.CheckTime);
        sb.AppendLine($"退出码：{model.ExitCode}（{ExitCodes.Meaning(model.ExitCode)}）");
        sb.AppendLine($"结论：场景 {scenarios.Count - toolFailures}/{scenarios.Count} 完成，健康 {healthy}，已知问题 0 项，新增问题 {findings} 项，未完成 {toolFailures} 项。");
        if (!string.IsNullOrEmpty(model.ToolState)) sb.AppendLine("工具状态：" + model.ToolState);
        sb.AppendLine();

        sb.AppendLine("场景结果：");
        foreach (var s in scenarios) sb.AppendLine($"{s.Id}：{s.Status}");
        sb.AppendLine();

        sb.AppendLine("已知问题（已复现）：");
        sb.AppendLine("  无");
        sb.AppendLine();

        sb.AppendLine("阈值样本核对：" + (model.Thresholds.Validation.Ok ? "通过" : "失败"));
        foreach (string line in model.Thresholds.Validation.Lines) sb.AppendLine("  " + line);
        foreach (string note in model.Thresholds.Samples.Notes) sb.AppendLine("  说明：" + note);
        sb.AppendLine();

        sb.AppendLine("新增问题：");
        if (newIssues.Count == 0) sb.AppendLine("  无");
        else foreach (string item in newIssues) sb.AppendLine("  " + item);
        sb.AppendLine();

        sb.AppendLine("未执行项：");
        var incomplete = scenarios.Where(s => !s.Completed).ToList();
        if (incomplete.Count == 0) sb.AppendLine("  无");
        else
            foreach (var s in incomplete)
                sb.AppendLine($"  {s.Id}（{s.Title}）：{s.CompletionError}");
        sb.AppendLine();

        sb.AppendLine("已知问题登记：");
        sb.AppendLine("  无");
        sb.AppendLine();

        sb.AppendLine("环境与来源：");
        sb.AppendLine("  仓库根目录：" + model.RepoRoot);
        sb.AppendLine("  工具目录：" + model.ToolDir);
        sb.AppendLine("  运行时：" + model.Runtime);
        sb.AppendLine("  进程架构：" + model.ProcessArchitecture);
        sb.AppendLine("  正式源码：" + model.SourcePath);
        sb.AppendLine("  正式源码 SHA256：" + model.SourceSha256);
        sb.AppendLine("  正式源码字段核对：");
        sb.AppendLine("    水平阈值字段：" + model.Thresholds.Facts.HorizontalField);
        sb.AppendLine("    高度差阈值字段：" + (model.Thresholds.Facts.HasVerticalLimit ? model.Thresholds.Facts.VerticalField : "无"));
        sb.AppendLine("    落空阈值字段：" + (model.Thresholds.Facts.HasFallLimit ? model.Thresholds.Facts.FallField : "无"));
        sb.AppendLine("    是否采用当前阈值字段：" + (model.Thresholds.Facts.UsesCurrentFields ? "是" : "否"));
        sb.AppendLine("  说明：本工具直接编译正式 TeleportHelper.cs；正式模组目标为 net472，本工具在 net8.0 离线进程运行，不能替代游戏内验证。");
        sb.AppendLine();

        sb.AppendLine("阈值样本明细：");
        sb.AppendLine("  正常样本：");
        foreach (var sample in model.Thresholds.Samples.NormalSamples)
        {
            sb.AppendLine(
                $"    {sample.Name}｜{sample.Category}｜水平 {sample.HorizontalM:F2} 米｜高度差 {(sample.VerticalM.HasValue ? sample.VerticalM.Value.ToString("F2") + " 米" : "未知")}｜{sample.Source}");
        }
        sb.AppendLine("  失败样本：");
        foreach (var sample in model.Thresholds.Samples.FailureSamples)
        {
            sb.AppendLine(
                $"    {sample.Name}｜水平 {sample.HorizontalM:F2} 米｜高度差 {(sample.VerticalM.HasValue ? sample.VerticalM.Value.ToString("F2") + " 米" : "未知")}｜{sample.Source}");
        }
        sb.AppendLine();

        sb.AppendLine("各场景明细：");
        foreach (var s in scenarios)
        {
            sb.AppendLine($"{s.Id}（{s.Title}）：{s.Status}");
            if (!s.Completed)
            {
                sb.AppendLine("  工具未完成：" + s.CompletionError);
                sb.AppendLine();
                continue;
            }
            sb.AppendLine("  预期结果：" + s.ExpectedOutcome);
            sb.AppendLine("  预期播报：" + (string.IsNullOrEmpty(s.ExpectedSpeech) ? "无" : s.ExpectedSpeech));
            sb.AppendLine("  原始目标：" + s.RawTargetText);
            sb.AppendLine("  实际落点：" + s.ActualLandingText);
            sb.AppendLine("  最终角色位置：" + s.FinalPositionText);
            sb.AppendLine("  水平距离（对最后一次实际落点）：" + TextFormat.Number(s.HorizontalToLandingM, " 米"));
            sb.AppendLine("  高度差（对最后一次实际落点）：" + TextFormat.Number(s.VerticalToLandingM, " 米"));
            sb.AppendLine("  播报文本：" + s.SpeechText + $"（共 {s.SpeechCount} 次）");
            sb.AppendLine("  到达播报次数：" + s.SuccessSpeechCount);
            sb.AppendLine("  失败/未确认提示次数：" + s.FailureSpeechCount);
            sb.AppendLine("  OnTeleportArrived() 调用次数：" + s.ArrivalCleanupCalls);
            sb.AppendLine("  导航是否保留：" + (s.NavigationRetained ? "是" : "否"));
            sb.AppendLine("  操作编号：" + s.OperationText);
            sb.AppendLine("  结果记录：" + s.ResultText);
            sb.AppendLine("  任务被丢弃次数：" + s.DiscardedCount);
            sb.AppendLine("  移动调用次数：" + s.MoveCount);
            sb.AppendLine("  预加载：Arm " + s.PreloadArmCalls + " 次；ReleaseAfterArrival " + s.PreloadReleaseCalls + " 次");
            sb.AppendLine("  交互点转向次数：" + s.FacingCalls);
            sb.AppendLine("  交互提示补播次数：" + s.ForceReannounceCalls);
            sb.AppendLine("  空间提示音次数：" + s.BeepCalls);
            sb.AppendLine("  从开始到最终播报/观察结束：" + s.DurationMs.ToString("F0") + "ms");
            if (s.Problems.Count > 0)
            {
                sb.AppendLine("  新增问题：");
                foreach (string problem in s.Problems) sb.AppendLine("    " + problem);
            }
            if (s.Logs.Count > 0 || s.Speeches.Count > 0)
            {
                sb.AppendLine("  原始事件：");
                foreach (var ev in MergeEvents(s).OrderBy(x => x.TimeMs).ThenBy(x => x.Kind))
                    sb.AppendLine($"    +{ev.TimeMs:F0}ms {ev.Kind} {ev.Text}");
            }
            sb.AppendLine();
        }

        sb.AppendLine("退出码说明：");
        sb.AppendLine("  0：全部场景通过，阈值样本核对通过。");
        sb.AppendLine("  3：出现场景失败或阈值样本未通过。");
        sb.AppendLine("  4：工具未完成、环境缺失或无法可信检查。");
        sb.AppendLine();
        sb.AppendLine("离线边界：");
        sb.AppendLine("  本工具执行正式 TeleportHelper.StartTeleport 的完整结果链，但引擎、线程、角色、预加载和导航清理由测试替身提供。");
        sb.AppendLine("  没有运行完整 ModMain.Init/DeInit，没有启动或部署游戏，没有访问存档、真实读屏、真实输入或 Mono/net472 运行时。");
        sb.AppendLine("  没有验证真实游戏内的卸载、热重载、多模组共存和实际导航菜单关闭效果。");
        return sb.ToString();
    }

    static IEnumerable<(double TimeMs, string Kind, string Text)> MergeEvents(ScenarioObservation o)
    {
        foreach (var log in o.Logs)
            yield return (log.ElapsedMs, "[" + log.Level + "]", log.Text);
        foreach (var speech in o.Speeches)
            yield return (speech.ElapsedMs, "[Speech]", speech.Text);
        foreach (var move in o.Moves)
            yield return (move.ElapsedMs, "[Move]", "请求落点 " + TextFormat.Vector(move.Target));
    }
}
