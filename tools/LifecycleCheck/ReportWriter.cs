using System.Text;
using System.Text.Json;

namespace WkAccess.LifecycleCheck;

public sealed class ReportModel
{
    public string CheckTime { get; set; } = "";
    public RepoLayout Layout { get; set; } = new();
    public IReadOnlyList<SourceFileState> SourceStates { get; set; } = Array.Empty<SourceFileState>();
    public RuntimeFacts Facts { get; set; } = new();
    public IReadOnlyList<KnownIssueDef> KnownDefs { get; set; } = Array.Empty<KnownIssueDef>();
    public IReadOnlyList<ScenarioResult> Scenarios { get; set; } = Array.Empty<ScenarioResult>();
    public int ExitCode { get; set; }
}

public static class ReportWriter
{
    public static string Build(ReportModel model)
    {
        var sb = new StringBuilder();
        sb.AppendLine("LifecycleCheck 卸载隔离与调度器停止离线检查报告");
        sb.AppendLine("检查时间：" + model.CheckTime);
        sb.AppendLine($"退出码：{model.ExitCode}（{ExitCodes.Meaning(model.ExitCode)}）");
        int toolFailed = model.Scenarios.Count(s => s.ToolFailure);
        int knownScenarios = model.Scenarios.Count(s => s.KnownIssues.Count > 0);
        int newScenarios = model.Scenarios.Count(s => s.NewIssues.Count > 0);
        int healthy = model.Scenarios.Count(s => !s.ToolFailure && s.KnownIssues.Count == 0 && s.NewIssues.Count == 0);
        int knownFindings = model.Scenarios.Sum(s => s.KnownIssues.Count);
        int newFindings = model.Scenarios.Sum(s => s.NewIssues.Count);
        sb.AppendLine(
            $"结论：六个场景执行 {model.Scenarios.Count - toolFailed}/{model.Scenarios.Count}，健康 {healthy}，"
            + $"已知问题 {knownFindings} 项（{knownScenarios} 个场景），新增问题 {newFindings} 项（{newScenarios} 个场景），"
            + $"未完成 {toolFailed} 项。");
        sb.AppendLine("");
        sb.AppendLine("场景结果：");
        foreach (var s in model.Scenarios)
            sb.AppendLine($"{s.Scenario}：{s.Status}");
        sb.AppendLine("");

        sb.AppendLine("已知问题（已复现）：");
        var knownFindingsList = model.Scenarios.SelectMany(s => s.KnownIssues.Select(k => (Scenario: s.Scenario, Finding: k))).ToList();
        if (knownFindingsList.Count == 0)
        {
            sb.AppendLine("  无");
        }
        else
        {
            foreach (var item in knownFindingsList)
            {
                sb.AppendLine($"  {item.Finding.Code}（{item.Scenario}）：{item.Finding.Message}");
                foreach (string evidence in item.Finding.Evidence)
                    sb.AppendLine("    " + evidence);
            }
        }
        sb.AppendLine("");

        sb.AppendLine("新增问题：");
        var newFindingsList = model.Scenarios.SelectMany(s => s.NewIssues.Select(n => (Scenario: s.Scenario, Finding: n))).ToList();
        if (newFindingsList.Count == 0)
        {
            sb.AppendLine("  无");
        }
        else
        {
            foreach (var item in newFindingsList)
            {
                sb.AppendLine($"  {item.Scenario} [新增 {item.Finding.Code}]：{item.Finding.Message}");
                foreach (string evidence in item.Finding.Evidence)
                    sb.AppendLine("    证据：" + evidence);
            }
        }
        sb.AppendLine("");

        sb.AppendLine("未执行项：");
        if (toolFailed == 0)
        {
            sb.AppendLine("  无");
        }
        else
        {
            foreach (var s in model.Scenarios.Where(s => s.ToolFailure))
                sb.AppendLine($"  {s.Scenario}：未完成。{s.Error}");
        }
        sb.AppendLine("");

        sb.AppendLine("已知问题登记：");
        foreach (var def in model.KnownDefs)
            sb.AppendLine($"  {def.Id}（{def.Scenario}）：{def.Title}。{def.Definition}");
        sb.AppendLine("");

        sb.AppendLine("环境与来源：");
        sb.AppendLine("  仓库根目录：" + model.Layout.RepoRoot);
        sb.AppendLine("  工具目录：" + model.Layout.ToolDir);
        sb.AppendLine("  检测运行时：" + model.Facts.Runtime);
        sb.AppendLine("  进程架构：" + model.Facts.ProcessArchitecture);
        sb.AppendLine("  Harmony 程序集版本：" + model.Facts.HarmonyVersion);
        sb.AppendLine("  Harmony 程序集路径：" + model.Facts.HarmonyLocation);
        sb.AppendLine("  正式 WkAccess HarmonyId：" + model.Facts.WkAccessHarmonyId);
        sb.AppendLine("  历史 HarmonyId：" + (string.IsNullOrEmpty(model.Facts.LegacyHarmonyIds) ? "无" : model.Facts.LegacyHarmonyIds.Replace("|", "、")));
        sb.AppendLine("  正式静默阈值：" + model.Facts.SilentThresholdMs + "ms；备用线程节拍：" + model.Facts.FallbackPumpMs + "ms");
        sb.AppendLine("  说明：正式模组目标为 net472；本工具在 net8.0 离线进程运行，不能替代游戏内验证。");
        sb.AppendLine("");
        sb.AppendLine("构建时记录的源码与提取语句：");
        foreach (var state in model.SourceStates)
        {
            sb.AppendLine(
                $"  {state.RelativePath}：SHA256={state.ActualSha256}；构建时={state.ExpectedSha256}；一致={state.Matches.ToString().ToLowerInvariant()}");
        }
        sb.AppendLine($"  HarmonyId 字段（ModMain 行 {LifecycleSourceInfo.HarmonyIdLine}）：{LifecycleSourceInfo.HarmonyIdDeclaration}");
        if (!string.IsNullOrEmpty(LifecycleSourceInfo.LegacyHarmonyIdsDeclaration))
            sb.AppendLine($"  LegacyHarmonyIds 字段（行 {LifecycleSourceInfo.LegacyHarmonyIdsLine}）：{LifecycleSourceInfo.LegacyHarmonyIdsDeclaration}");
        sb.AppendLine($"  _harmony 字段（行 {LifecycleSourceInfo.HarmonyFieldLine}）：{LifecycleSourceInfo.HarmonyFieldDeclaration}");
        sb.AppendLine($"  Init 的 Reset（行 {LifecycleSourceInfo.InitResetLine}）：{LifecycleSourceInfo.InitResetStatement}");
        sb.AppendLine($"  Init 的 StartDriver（行 {LifecycleSourceInfo.InitStartDriverLine}）：{LifecycleSourceInfo.InitStartDriverStatement}");
        sb.AppendLine($"  DeInit 的 StopPump（行 {LifecycleSourceInfo.DeInitStopPumpLine}）：{LifecycleSourceInfo.DeInitStopPumpStatement}");
        sb.AppendLine($"  DeInit 的卸载语句（行 {LifecycleSourceInfo.DeInitUnpatchLine}）：{LifecycleSourceInfo.DeInitUnpatchStatement}");
        sb.AppendLine("");

        sb.AppendLine("各场景明细：");
        foreach (var s in model.Scenarios)
        {
            sb.AppendLine($"{s.Scenario}（{s.Title}）：{s.Status}");
            if (s.ToolFailure)
                sb.AppendLine("  工具未完成：" + s.Error);
            if (s.StableLines.Count > 0)
            {
                sb.AppendLine("  稳定判定：");
                foreach (string line in s.StableLines)
                    sb.AppendLine("    " + line);
            }
            foreach (var issue in s.NewIssues)
            {
                sb.AppendLine($"  新增 [{issue.Code}]：{issue.Message}");
                foreach (string evidence in issue.Evidence)
                    sb.AppendLine("    证据：" + evidence);
            }
            foreach (var issue in s.KnownIssues)
            {
                sb.AppendLine($"  已知 [{issue.Code}]：{issue.Message}");
                foreach (string evidence in issue.Evidence)
                    sb.AppendLine("    证据：" + evidence);
            }
            if (s.DynamicLines.Count > 0)
            {
                sb.AppendLine("  动态记录：");
                foreach (string line in s.DynamicLines)
                    sb.AppendLine("    " + (line.StartsWith("动态：", StringComparison.Ordinal) ? line : "动态：" + line));
            }
            if (s.Events.Count > 0)
            {
                sb.AppendLine("  原始事件：");
                foreach (var ev in s.Events)
                {
                    var data = ev.Data == null || ev.Data.Count == 0
                        ? ""
                        : " 数据=" + string.Join(";", ev.Data.OrderBy(kv => kv.Key, StringComparer.Ordinal)
                            .Select(kv => kv.Key + ":" + kv.Value));
                    string text = string.IsNullOrEmpty(ev.Text) ? "" : " 文本=" + ev.Text;
                    sb.AppendLine(
                        $"    动态：  #{ev.Seq} 类型={ev.Kind} 名称={ev.Name} 轮次={ev.Round} "
                        + $"时间={ev.Ms.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}ms "
                        + $"线程={ev.ThreadId}/{ev.ThreadName}{text}{data}");
                }
            }
            sb.AppendLine("");
        }

        sb.AppendLine("真实源码与替身的边界：");
        sb.AppendLine("  直接编译：csharp\\WkAccess\\A11yMod\\GameFrameTick.cs 的正式线程、计时、锁、登记表、所有权、启动与停止逻辑；");
        sb.AppendLine("  直接编译：csharp\\WkAccess\\BuildInfo.cs；通过语法树提取并编译：ModMain 的 HarmonyId/_harmony 字段定义与 Init/DeInit 的实际入口语句。");
        sb.AppendLine("  使用真实 Lib.Harmony 2.3.3；A 使用从 ModMain 字段构造的正式 Harmony 实例，B 使用独立 ID；Harmony 只给本工具定义的测试方法打补丁。");
        sb.AppendLine("  替身/测试输入：A11yLog 只记录日志；GameFrameTickPatch 未编译，HookMounted 由测试按挂接成功显式置位；帧输入由测试主线程调用 OnFrame 模拟；没有执行整套 ModMain.Init/DeInit。");
        sb.AppendLine("  未验证：游戏内真实补丁挂接、Mono/net472 运行环境、热重载与多程序集交接、真实读屏/音频、用户实际按键与帧时序；这些需要实机确认。");
        sb.AppendLine("");
        sb.AppendLine("退出码说明：0=全部健康，2=只有已登记异常，3=出现任何新增行为异常，4=无法完成可信验证（含证据不足、前置条件不成立、超时、崩溃和报告失败）。");
        return sb.ToString();
    }

    public static string BuildFatal(
        RepoLayout layout, string title, string error, IReadOnlyList<SourceFileState> sourceStates)
    {
        var sb = new StringBuilder();
        sb.AppendLine("LifecycleCheck 卸载隔离与调度器停止离线检查报告");
        sb.AppendLine("检查时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine("退出码：4（无法完成可信验证）");
        sb.AppendLine(title);
        sb.AppendLine(error);
        sb.AppendLine("仓库根目录：" + layout.RepoRoot);
        if (sourceStates.Count > 0)
        {
            sb.AppendLine("源码状态：");
            foreach (var state in sourceStates)
            {
                sb.AppendLine(
                    $"  {state.RelativePath}：存在={state.Exists.ToString().ToLowerInvariant()}，"
                    + $"当前 SHA256={state.ActualSha256}，构建时={state.ExpectedSha256}，一致={state.Matches.ToString().ToLowerInvariant()}");
            }
        }
        return sb.ToString();
    }
}
