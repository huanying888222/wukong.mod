using System.Diagnostics;
using System.Reflection;
using System.Text;

namespace WkAccess.A11y;

public static class Program
{
    const int ChildTimeoutMs = 30000;

    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        try
        {
            if (args.Length > 0 && args[0] == "--child") return RunChild(args);
            if (args.Length > 0 && args[0] == "--self-test") return RunSelfTest();
            return RunFormal(args);
        }
        catch (Exception e)
        {
            try { Console.Error.WriteLine("SpeechCheck 未处理异常：" + e); } catch { }
            return 4;
        }
    }

    public static string GetDotnetPath()
    {
        string? host = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");
        if (!string.IsNullOrEmpty(host) && File.Exists(host)) return host;
        string? process = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(process)
            && Path.GetFileNameWithoutExtension(process).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            return process;
        return "dotnet";
    }

    static void WriteText(string path, string text, bool bom)
    {
        using var stream = RepoLayout.CreateOutput(path);
        using var writer = new StreamWriter(stream, new UTF8Encoding(bom));
        writer.Write(text);
    }

    static int RunChild(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("缺少子进程场景名称。");
            return 4;
        }
        string key = args[1];
        if (key == "__incomplete__")
        {
            // 仅供工具自身回归测试：故意不写结果文件，验证父进程把未完成子进程判为工具执行失败。
            return 0;
        }
        if (!ScenarioCatalog.HasJob(key))
        {
            Console.Error.WriteLine("未配置场景：" + key);
            return 4;
        }

        string? resultPath = null, eventsPath = null;
        for (int i = 2; i < args.Length;)
        {
            if (args[i] == "--result" && i + 1 < args.Length)
            {
                resultPath = args[++i];
                i++;
            }
            else if (args[i] == "--events" && i + 1 < args.Length)
            {
                eventsPath = args[++i];
                i++;
            }
            else
            {
                Console.Error.WriteLine("子进程参数无法识别：" + args[i]);
                return 4;
            }
        }
        if (string.IsNullOrEmpty(resultPath) || string.IsNullOrEmpty(eventsPath))
        {
            Console.Error.WriteLine("子进程缺少 --result 或 --events 参数。");
            return 4;
        }

        var layout = RepoLayout.Resolve();
        if (layout == null)
        {
            Console.Error.WriteLine("无法从可执行文件位置找到 tools\\SpeechCheck\\SpeechCheck.csproj。");
            return 4;
        }
        resultPath = Path.GetFullPath(resultPath);
        eventsPath = Path.GetFullPath(eventsPath);
        if (string.Equals(resultPath, eventsPath, StringComparison.OrdinalIgnoreCase)
            || !RepoLayout.IsUnderReports(resultPath, layout) || !RepoLayout.IsUnderReports(eventsPath, layout))
        {
            Console.Error.WriteLine("子进程只允许把结果和事件写入本工具的 reports 目录。");
            return 4;
        }
        if (!SourceGuard.Validate(layout, out string error, out _, out _))
        {
            Console.Error.WriteLine(error);
            return 4;
        }
        return ScenarioRunner.RunChild(key, resultPath, eventsPath);
    }

    static int RunSelfTest()
    {
        var layout = RepoLayout.Resolve();
        if (layout == null)
        {
            Console.WriteLine("未通过：自测环境：无法定位 tools\\SpeechCheck。");
            return 4;
        }
        if (!SourceGuard.Validate(layout, out string sourceError, out _, out _))
        {
            Console.WriteLine("未通过：自测环境：" + sourceError);
            return 4;
        }
        List<KnownIssueDef> known;
        try
        {
            known = Checker.LoadKnownIssues(layout.KnownIssuesPath);
        }
        catch (Exception e)
        {
            Console.WriteLine("未通过：自测环境：无法读取 known-issues.json：" + e.Message);
            return 4;
        }
        if (!RepoLayout.IsUnderReports(Path.Combine(layout.ReportsDir, "verification", "selftest", "check"), layout))
            throw new IOException("自测目录不能使用链接。");
        return SelfTests.Run(layout, known, Console.Out);
    }

    static int RunFormal(string[] args)
    {
        string? outArg = null, eventsDirArg = null;
        for (int i = 0; i < args.Length;)
        {
            if (args[i] == "--out" && i + 1 < args.Length)
            {
                outArg = args[++i];
                i++;
            }
            else if (args[i] == "--events-dir" && i + 1 < args.Length)
            {
                eventsDirArg = args[++i];
                i++;
            }
            else
            {
                Console.Error.WriteLine("无法识别的参数：" + args[i]);
                Console.Error.WriteLine("用法：SpeechCheck [--out <reports 下的报告路径>] [--events-dir <reports 下的事件目录>]");
                return 4;
            }
        }

        var layout = RepoLayout.Resolve();
        if (layout == null)
        {
            Console.Error.WriteLine("无法从可执行文件位置找到 tools\\SpeechCheck\\SpeechCheck.csproj，无法确定报告目录。");
            return 4;
        }

        string outPath = outArg == null
            ? Path.Combine(layout.ReportsDir, "语音检查报告.txt")
            : Path.GetFullPath(outArg);
        string eventsDir = eventsDirArg == null
            ? Path.Combine(layout.ReportsDir, "events")
            : Path.GetFullPath(eventsDirArg);
        if (!RepoLayout.IsUnderReports(outPath, layout))
        {
            Console.Error.WriteLine("报告只能写到本工具的 reports 目录下：" + outPath);
            return 4;
        }
        if (!RepoLayout.IsUnderReports(eventsDir + Path.DirectorySeparatorChar + "x", layout))
        {
            Console.Error.WriteLine("事件目录只能位于本工具的 reports 目录下：" + eventsDir);
            return 4;
        }

        if (ScenarioCatalog.All.Count == 0 || ScenarioCatalog.Jobs.Count == 0
            || !ScenarioCatalog.All.Select(s => s.Id).Order()
                .SequenceEqual(ScenarioCatalog.Jobs.SelectMany(j => j.Scenarios).Order()))
        {
            Console.Error.WriteLine("没有配置场景或场景与子进程任务不一致。");
            return 4;
        }
        foreach (var job in ScenarioCatalog.Jobs)
        foreach (string suffix in new[] { ".events.jsonl", ".result.json", ".console.txt" })
        {
            string path = Path.Combine(eventsDir, job.Key + suffix);
            if (string.Equals(outPath, path, StringComparison.OrdinalIgnoreCase)
                || !RepoLayout.IsUnderReports(path, layout))
            {
                Console.Error.WriteLine("事件文件路径不安全或与报告冲突：" + path);
                return 4;
            }
        }

        if (!SourceGuard.Validate(layout, out string sourceError, out string sourceHash, out string sourcePath))
        {
            string report = FatalReport("工具无法完成验证：", sourceError);
            try
            {
                WriteText(outPath, report, true);
                Console.Write(report);
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("写失败报告也失败：" + e.Message);
            }
            return 4;
        }

        List<KnownIssueDef> known;
        try
        {
            known = Checker.LoadKnownIssues(layout.KnownIssuesPath);
        }
        catch (Exception e)
        {
            string report = FatalReport("工具无法完成验证：", "无法读取 known-issues.json：" + e.Message);
            try { WriteText(outPath, report, true); Console.Write(report); } catch { }
            return 4;
        }

        Directory.CreateDirectory(eventsDir);
        var jobReports = new List<ChildJobReport>();
        foreach (var job in ScenarioCatalog.Jobs)
            jobReports.Add(RunChildJob(job, layout, eventsDir));

        var scenarioReports = new List<ScenarioReport>();
        foreach (var spec in ScenarioCatalog.All)
        {
            var job = ScenarioCatalog.Jobs.First(j => j.Scenarios.Contains(spec.Id));
            var jobReport = jobReports.First(j => j.Job.Key == job.Key);
            var events = jobReport.Events.Where(e => e.Scenario == spec.Id).OrderBy(e => e.Seq).ToList();
            var report = new ScenarioReport
            {
                Spec = spec,
                Events = events,
                ChildKey = job.Key,
                ChildExitCode = jobReport.ChildExitCode,
            };
            if (jobReport.ToolFailure)
            {
                report.Executed = false;
                report.Error = jobReport.Error;
                report.Result = new CheckResult
                {
                    ScenarioId = spec.Id,
                    Title = spec.Title,
                    ToolFailure = true,
                    Error = jobReport.Error,
                    ExitCode = 4,
                };
            }
            else
            {
                report.Executed = true;
                report.Result = Checker.Check(spec, jobReport.Events, known);
                if (report.Result.ToolFailure)
                    report.Error = report.Result.Error;
            }
            scenarioReports.Add(report);
        }

        var codes = new List<int>();
        foreach (var report in scenarioReports)
        {
            if (!report.Executed || report.Result.ToolFailure) codes.Add(4);
            else codes.Add(report.Result.ExitCode);
        }
        int exitCode = ExitCodes.Aggregate(codes);

        var model = new ReportModel
        {
            CheckTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Layout = layout,
            SourcePath = sourcePath,
            SourceSha = sourceHash,
            ExitCode = exitCode,
            Scenarios = scenarioReports,
            KnownDefs = known,
            Jobs = jobReports,
        };
        string text = ReportWriter.Build(model);
        try
        {
            WriteText(outPath, text, true);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("无法写入报告：" + e.Message);
            return 4;
        }
        Console.Write(text);
        return exitCode;
    }

    static string FatalReport(string title, string error)
    {
        var sb = new StringBuilder();
        sb.AppendLine("SpeechCheck 语音播报离线检查报告");
        sb.AppendLine("检查时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine("退出码：4（工具无法完成验证）");
        sb.AppendLine(title);
        sb.AppendLine(error);
        return sb.ToString();
    }

    static ChildJobReport RunChildJob(ChildJob job, RepoLayout layout, string eventsDir)
    {
        string eventsPath = Path.Combine(eventsDir, job.Key + ".events.jsonl");
        string resultPath = Path.Combine(eventsDir, job.Key + ".result.json");
        string consolePath = Path.Combine(eventsDir, job.Key + ".console.txt");
        foreach (string path in new[] { eventsPath, resultPath, consolePath })
        {
            File.Delete(path);
        }

        var report = new ChildJobReport { Job = job, ChildExitCode = 4 };
        string dotnet = GetDotnetPath();
        string dll = Assembly.GetExecutingAssembly().Location;
        var psi = new ProcessStartInfo
        {
            FileName = dotnet,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = layout.RepoRoot,
        };
        psi.ArgumentList.Add(dll);
        psi.ArgumentList.Add("--child");
        psi.ArgumentList.Add(job.Key);
        psi.ArgumentList.Add("--result");
        psi.ArgumentList.Add(resultPath);
        psi.ArgumentList.Add("--events");
        psi.ArgumentList.Add(eventsPath);

        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        var outputLock = new object();
        bool timedOut = false;
        int exitCode;
        try
        {
            using var process = new Process { StartInfo = psi };
            process.OutputDataReceived += (_, e) =>
                { if (e.Data != null) lock (outputLock) stdout.AppendLine(e.Data); };
            process.ErrorDataReceived += (_, e) =>
                { if (e.Data != null) lock (outputLock) stderr.AppendLine(e.Data); };
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            if (!process.WaitForExit(ChildTimeoutMs))
            {
                timedOut = true;
                try { process.Kill(entireProcessTree: true); } catch { }
                process.WaitForExit(5000);
            }
            else
            {
                process.WaitForExit();
            }
            exitCode = process.HasExited ? process.ExitCode : 4;
        }
        catch (Exception e)
        {
            report.ToolFailure = true;
            report.Error = "启动子进程失败：" + e.GetType().Name + ": " + e.Message;
            report.ConsoleText = report.Error;
            return report;
        }
        report.ChildExitCode = exitCode;

        var events = new List<EventRecord>();
        string eventsError = "";
        if (File.Exists(eventsPath))
        {
            foreach (string line in File.ReadLines(eventsPath))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                try
                {
                    var ev = System.Text.Json.JsonSerializer.Deserialize<EventRecord>(line, JsonDefaults.Options);
                    if (ev != null) events.Add(ev);
                }
                catch (Exception e)
                {
                    eventsError = e.GetType().Name + ": " + e.Message;
                }
            }
        }
        report.Events = events;

        string outText, errText;
        lock (outputLock)
        {
            outText = stdout.ToString();
            errText = stderr.ToString();
        }
        report.ConsoleText = $"退出码={exitCode}\n标准输出：\n{outText}\n标准错误：\n{errText}";
        WriteText(consolePath, report.ConsoleText, false);

        if (timedOut)
        {
            report.ToolFailure = true;
            report.Error = $"子进程超时（{ChildTimeoutMs}ms）并已终止；保留最后事件 {events.Count} 条。";
            return report;
        }

        var result = ChildResultReader.TryLoad(resultPath);
        if (result == null)
        {
            report.ToolFailure = true;
            report.Error = "子进程未写出结果文件或结果无法解析，按工具执行失败处理。"
                           + (string.IsNullOrEmpty(eventsError) ? "" : " 事件读取错误：" + eventsError);
            return report;
        }
        if (exitCode != 0)
        {
            report.ToolFailure = true;
            report.Error = $"子进程退出码 {exitCode}：{(string.IsNullOrEmpty(result.Error) ? "未提供错误说明" : result.Error)}";
            return report;
        }
        if (!result.Completed)
        {
            report.ToolFailure = true;
            report.Error = "子进程未完成：" + (string.IsNullOrEmpty(result.Error) ? "未提供错误说明" : result.Error);
            return report;
        }
        if (result.Child != job.Key || !result.Scenarios.SequenceEqual(job.Scenarios, StringComparer.Ordinal))
        {
            report.ToolFailure = true;
            report.Error = "子进程报告的完成场景与父进程安排不一致。";
            return report;
        }
        if (events.Count == 0 || events.Count != result.EventCount
            || events.Where((e, i) => e.Seq != i + 1 || !job.Scenarios.Contains(e.Scenario)).Any()
            || events.Any(e => e.Kind == "error"))
        {
            report.ToolFailure = true;
            report.Error = $"原始事件不完整或含错误，声明 {result.EventCount} 条，读取 {events.Count} 条。";
            return report;
        }
        if (!string.IsNullOrEmpty(eventsError))
        {
            report.ToolFailure = true;
            report.Error = "原始事件记录解析失败：" + eventsError;
            return report;
        }
        return report;
    }
}
