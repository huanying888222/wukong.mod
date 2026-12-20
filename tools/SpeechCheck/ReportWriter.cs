using System.Text;

namespace WkAccess.A11y;

public sealed class ScenarioReport
{
    public ScenarioSpec Spec { get; set; } = new();
    public CheckResult Result { get; set; } = new();
    public List<EventRecord> Events { get; set; } = new();
    public bool Executed { get; set; } = true;
    public string Error { get; set; } = "";
    public string ChildKey { get; set; } = "";
    public int ChildExitCode { get; set; }
}

public sealed class ChildJobReport
{
    public ChildJob Job { get; set; } = new();
    public int ChildExitCode { get; set; }
    public bool ToolFailure { get; set; }
    public string Error { get; set; } = "";
    public string ConsoleText { get; set; } = "";
    public List<EventRecord> Events { get; set; } = new();
}

public sealed class ReportModel
{
    public string CheckTime { get; set; } = "";
    public RepoLayout Layout { get; set; } = new();
    public string SourcePath { get; set; } = "";
    public string SourceSha { get; set; } = "";
    public int ExitCode { get; set; }
    public List<ScenarioReport> Scenarios { get; set; } = new();
    public List<KnownIssueDef> KnownDefs { get; set; } = new();
    public List<ChildJobReport> Jobs { get; set; } = new();
}

public static class ReportWriter
{
    static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        return text.Replace("\r", " ").Replace("\n", " ");
    }

    public static string ExitText(int code) => code switch
    {
        0 => "0（所有健康目标满足）",
        2 => "2（只有已登记异常或警告，仍列出已知失败）",
        3 => "3（有任何新增的行为异常）",
        4 => "4（工具无法完成验证）",
        _ => $"{code}（未知退出码）",
    };

    static string Status(ScenarioReport report)
    {
        if (!report.Executed) return "未执行";
        if (report.Result.ToolFailure) return "执行失败";
        if (report.Result.New.Count > 0) return "新增异常";
        if (report.Result.Known.Count > 0) return "已知问题";
        return "通过";
    }

    static string IssueText(Issue issue)
    {
        string known = issue.Known ? $"[已知 {issue.KnownId}]" : "[新增]";
        string who = string.IsNullOrEmpty(issue.Message) ? "" : $" 文本={issue.Message}";
        string role = string.IsNullOrEmpty(issue.Role) ? "" : $" 角色={issue.Role}";
        return $"{known} {issue.Category}{role}{who}：{issue.Detail}";
    }

    public static string Build(ReportModel model)
    {
        var sb = new StringBuilder();
        int total = model.Scenarios.Count;
        int completed = model.Scenarios.Count(s => s.Executed && !s.Result.ToolFailure);
        var reproduced = new List<(KnownIssueDef Def, Issue Issue)>();
        foreach (var def in model.KnownDefs)
        {
            foreach (var sc in model.Scenarios)
            {
                var match = sc.Result.Known.FirstOrDefault(i => i.KnownId == def.Id);
                if (match != null) reproduced.Add((def, match));
            }
        }
        var notReproduced = model.KnownDefs.Where(d => reproduced.All(r => r.Def.Id != d.Id)).ToList();
        var unexecuted = model.Scenarios.Where(s => !s.Executed || s.Result.ToolFailure).ToList();
        var allNew = model.Scenarios.SelectMany(s => s.Result.New).ToList();

        sb.AppendLine("SpeechCheck 语音播报离线检查报告");
        sb.AppendLine("检查时间：" + model.CheckTime);
        sb.AppendLine("仓库根目录：" + model.Layout.RepoRoot);
        sb.AppendLine("工具目录：" + model.Layout.ToolDir);
        sb.AppendLine("正式编译源码：" + model.SourcePath);
        sb.AppendLine("源码 SHA256：" + model.SourceSha + "（已与编译时记录的哈希核对一致）");
        sb.AppendLine();
        sb.AppendLine("结论：");
        sb.AppendLine("退出码：" + ExitText(model.ExitCode));
        sb.AppendLine($"场景执行：{completed}/{total} 已完成");
        sb.AppendLine($"已知问题复现：{reproduced.Count} 项");
        sb.AppendLine($"新增问题：{allNew.Count} 项");
        sb.AppendLine($"未执行项：{(unexecuted.Count == 0 ? "无" : unexecuted.Count.ToString())}");
        sb.AppendLine();
        sb.AppendLine("场景结果：");
        foreach (var sc in model.Scenarios)
            sb.AppendLine($"{sc.Spec.Id}：{Status(sc)}");
        sb.AppendLine();

        sb.AppendLine("已知问题（已复现）：");
        if (reproduced.Count == 0) sb.AppendLine("  无");
        else
        {
            foreach (var (def, issue) in reproduced)
                sb.AppendLine($"  {def.Id}（{def.Title}）：{issue.Scenario} {issue.Category} 角色={issue.Role}：{issue.Detail}");
        }
        sb.AppendLine();
        sb.AppendLine("已知问题（未复现）：");
        if (notReproduced.Count == 0) sb.AppendLine("  无");
        else
        {
            foreach (var def in notReproduced)
            {
                var sc = model.Scenarios.FirstOrDefault(s => s.Spec.Id == def.Scenario);
                string state = sc == null || !sc.Executed || sc.Result.ToolFailure ? "场景未完成，无法判断"
                    : sc.Result.New.Count > 0 ? "未匹配已知问题，场景有新增异常" : "未复现，当前行为健康";
                sb.AppendLine($"  {def.Id}（{def.Title}）：{state}");
            }
        }
        sb.AppendLine();
        sb.AppendLine("新增问题：");
        if (allNew.Count == 0) sb.AppendLine("  无");
        else
        {
            foreach (var issue in allNew)
                sb.AppendLine($"  {issue.Scenario} {IssueText(issue)}");
        }
        sb.AppendLine();
        sb.AppendLine("未执行项：");
        if (unexecuted.Count == 0) sb.AppendLine("  无");
        else
        {
            foreach (var sc in unexecuted)
                sb.AppendLine($"  {sc.Spec.Id}：{sc.ChildKey}：{sc.Error}");
        }
        sb.AppendLine();

        sb.AppendLine("已知问题判定规则（来自 known-issues.json）：");
        foreach (var def in model.KnownDefs)
        {
            sb.AppendLine($"  {def.Id}：场景={def.Scenario}，问题={def.Problem}，角色={def.Role}，"
                          + $"条件={def.Condition}，错误码={def.ErrorCode}");
            sb.AppendLine($"    说明：{def.Description}");
        }
        sb.AppendLine();

        sb.AppendLine("真实源码与替身的边界：");
        sb.AppendLine("  真实编译并运行：csharp\\WkAccess\\A11y\\PassiveSpeech.cs（完整链接编译，不复制逻辑）。");
        sb.AppendLine("  替身：NvdaDirect（按剧本返回 SpeakWithEndMark 结果与 StillSpeaking）、"
                      + "A11yTolk（记录文本和 interrupt，并调用真实 NotifyActiveInterrupt）、"
                      + "FThreading（入队后由测试主线程执行）、A11yLog（捕获日志）。");
        sb.AppendLine("  仅验证 PassiveSpeech 对替身返回值的处理，不验证原生 NVDA DLL、NVDA 内部三次重试、"
                      + "真实 Tolk 语音、真实读屏或游戏线程时序。Tolk 替身收到消息只证明程序把文本交给了备用通道。");
        sb.AppendLine("  主动打断场景验证的是已经收到打断通知后的处理；直连故障场景模拟的是 SpeakWithEndMark 返回结果。");
        sb.AppendLine("  需要实机验证的项目：真实 NVDA 直连、真实 Tolk 输出、真实朗读完成、游戏线程时序。");
        sb.AppendLine();

        sb.AppendLine("子进程执行情况（控制台日志与原始事件默认在 reports/events，自测时在对应的事件目录）：");
        foreach (var job in model.Jobs)
        {
            sb.AppendLine($"  {job.Job.Key}：退出码 {job.ChildExitCode}"
                          + (job.ToolFailure ? $"，执行失败：{job.Error}" : "，完成"));
            if (!string.IsNullOrEmpty(job.ConsoleText))
                sb.AppendLine("    控制台输出：" + Clean(job.ConsoleText));
        }
        sb.AppendLine();

        sb.AppendLine("各场景明细：");
        foreach (var sc in model.Scenarios)
        {
            sb.AppendLine();
            sb.AppendLine($"================ {sc.Spec.Id} {sc.Spec.Title}（{Status(sc)}） ================");
            sb.AppendLine("预期：");
            foreach (var m in sc.Spec.Messages)
            {
                string extra = m.ExpectedCount == 0 ? "（被主动打断的当前句，不应送达）" : "";
                sb.AppendLine($"  [{m.Index}] 角色={m.Role}，通道={m.ExpectedChannel}，预期 {m.ExpectedCount} 次{extra}：{m.Text}");
            }
            if (!sc.Executed || sc.Result.ToolFailure)
            {
                sb.AppendLine("执行状态："
                              + (!sc.Executed ? "未执行" : "执行失败")
                              + (string.IsNullOrEmpty(sc.Error ?? "") ? "" : "：" + Clean(sc.Error)));
            }

            var analysis = sc.Result.Delivery;
            sb.AppendLine("实际输出顺序："
                          + (analysis.Actual.Count == 0
                              ? "无"
                              : string.Join(" → ", analysis.Actual.Select(d => d.Text))));
            sb.AppendLine("实际送达（按事件序号）：");
            if (analysis.Actual.Count == 0) sb.AppendLine("  无");
            else
            {
                int i = 0;
                foreach (var d in analysis.Actual)
                {
                    i++;
                    string raw = d.Channel == "Tolk" && !string.Equals(d.RawText, d.Text, StringComparison.Ordinal)
                        ? $"（Tolk 原样：{d.RawText}）" : "";
                    sb.AppendLine($"  {i}. 序号={d.Seq}，通道={d.Channel}，角色={d.Role}：{d.Text}{raw}");
                }
            }

            sb.AppendLine("非 Marked 的直连结果（未送达原因）：");
            var nonMarked = sc.Events.Where(e => e.Kind == "direct-result" && e.Result != "Marked").ToList();
            if (nonMarked.Count == 0) sb.AppendLine("  无");
            else
            {
                foreach (var e in nonMarked)
                {
                    string why;
                    if (e.Result == "Failed")
                        why = $"直连开口前失败（错误码 {e.ErrorCode}，尝试 {e.Attempts} 次，主动打断={e.Interrupted}）";
                    else if (e.Result == "Cancelled")
                        why = $"开口前被取消（错误码 {e.ErrorCode}，尝试 {e.Attempts} 次；若另有 Tolk 接收记录则不丢失）";
                    else if (e.Result == "NoMark")
                        why = e.Interrupted
                            ? "已开口后被主动打断（哨子没响，期间有抢断）"
                            : "没有结束标记且未记录主动打断（原因不明）";
                    else
                        why = e.Result;
                    sb.AppendLine($"  序号={e.Seq}，文本={Clean(e.Text)}：{why}");
                }
            }

            sb.AppendLine("缺失：");
            if (analysis.Missing.Count == 0) sb.AppendLine("  无");
            else
            {
                foreach (var m in analysis.Missing)
                {
                    string detail = $"预期 {m.Expected} 次，实际 {m.Actual} 次";
                    var issue = sc.Result.Known.Concat(sc.Result.New).FirstOrDefault(
                        x => x.Category == "Missing" && x.InputIndex == m.Spec.Index);
                    if (issue != null) detail = issue.Detail;
                    sb.AppendLine($"  [{m.Spec.Index}] 角色={m.Spec.Role}：{m.Spec.Text}（{detail}）");
                }
            }

            sb.AppendLine("重复或多余：");
            if (analysis.Extra.Count == 0) sb.AppendLine("  无");
            else
            {
                foreach (var x in analysis.Extra)
                    sb.AppendLine($"  [{x.Spec.Index}] 角色={x.Spec.Role}：{x.Spec.Text}（预期 {x.Expected} 次，实际 {x.Actual} 次）");
            }

            sb.AppendLine("乱序：");
            if (analysis.OutOfOrder.Count == 0) sb.AppendLine("  无");
            else foreach (var o in analysis.OutOfOrder) sb.AppendLine("  " + o);

            sb.AppendLine("未知输出：");
            if (analysis.UnknownOutputs.Count == 0) sb.AppendLine("  无");
            else
            {
                foreach (var u in analysis.UnknownOutputs)
                    sb.AppendLine($"  序号={u.Seq}，通道={u.Channel}，原文={u.Raw}");
            }

            var activeNotifies = sc.Events.Where(e => e.Kind == "active-notify").ToList();
            var activeReceives = sc.Events.Where(e => e.Kind == "tolk-receive" && e.Role == "active").ToList();
            var interruptedResults = sc.Events.Where(e => e.Kind == "direct-result" && e.Interrupted).ToList();
            sb.AppendLine("主动打断/打断通知：");
            if (activeNotifies.Count == 0 && activeReceives.Count == 0 && interruptedResults.Count == 0)
                sb.AppendLine("  无");
            else
            {
                foreach (var e in activeNotifies)
                    sb.AppendLine($"  NotifyActiveInterrupt 调用：序号={e.Seq}，直连在途={e.Interrupted}，文本={Clean(e.Text)}");
                foreach (var e in activeReceives)
                    sb.AppendLine($"  主动查询交给 Tolk：序号={e.Seq}，文本={Clean(e.Text)}，interrupt={e.Interrupt}");
                foreach (var e in interruptedResults)
                    sb.AppendLine($"  被打断的直连结果：序号={e.Seq}，文本={Clean(e.Text)}，结果={e.Result}");
            }

            sb.AppendLine("降级/直连停用：");
            var disables = sc.Events.Where(e => e.Kind == "disable").ToList();
            if (disables.Count == 0) sb.AppendLine("  无");
            else foreach (var e in disables)
                sb.AppendLine($"  序号={e.Seq}，结果={e.Result}，原因：{Clean(e.Detail)}");

            sb.AppendLine("关键计数：");
            sb.AppendLine($"  直连探测={Count(sc.Events, "probe")}，直连进入={Count(sc.Events, "direct-enter")}，"
                          + $"直连结果={Count(sc.Events, "direct-result")}，"
                          + $"Tolk被动接收={Count(sc.Events, "tolk-receive", e => e.Role == "passive")}，"
                          + $"Tolk主动接收={Count(sc.Events, "tolk-receive", e => e.Role == "active")}，"
                          + $"停用={disables.Count}，StillSpeaking调用={Count(sc.Events, "still-speaking-called")}");

            sb.AppendLine("问题明细：");
            var allIssues = sc.Result.Known.Concat(sc.Result.New).ToList();
            if (allIssues.Count == 0) sb.AppendLine("  无");
            else foreach (var issue in allIssues) sb.AppendLine("  " + IssueText(issue));

            sb.AppendLine($"原始事件（共 {sc.Events.Count} 条）：");
            if (sc.Events.Count == 0) sb.AppendLine("  无");
            foreach (var e in sc.Events.OrderBy(e => e.Seq))
            {
                sb.AppendLine($"  #{e.Seq} 类型={e.Kind} 场景={e.Scenario} 输入序号={e.InputIndex} "
                              + $"文本={Clean(e.Text)} 通道={e.Channel} 结果={e.Result} 错误码={e.ErrorCode} "
                              + $"尝试={e.Attempts} interrupt参数={e.Interrupt} 被打断={e.Interrupted} "
                              + $"角色={e.Role} 说明={Clean(e.Detail)}");
            }
        }
        return sb.ToString();
    }

    static int Count(List<EventRecord> events, string kind, Func<EventRecord, bool>? predicate = null)
        => events.Count(e => e.Kind == kind && (predicate == null || predicate(e)));
}
