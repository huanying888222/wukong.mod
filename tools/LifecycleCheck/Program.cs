using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using HarmonyLib;

namespace WkAccess.LifecycleCheck;

public static class Program
{
    const int ChildTimeoutMs = 40000;
    const string HarmonyVersionExpected = "2.3.3.0";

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
            try { Console.Error.WriteLine("LifecycleCheck 未处理异常：" + e); } catch { }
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
        var spec = ScenarioCatalog.Find(key);
        if (spec == null || spec.JobKey != key)
        {
            Console.Error.WriteLine("未配置场景：" + key);
            return 4;
        }
        string? resultPath = null, eventsPath = null;
        for (int i = 2; i < args.Length;)
        {
            if (args[i] == "--result" && i + 1 < args.Length) { resultPath = args[++i]; i++; }
            else if (args[i] == "--events" && i + 1 < args.Length) { eventsPath = args[++i]; i++; }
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
            Console.Error.WriteLine("无法从可执行文件位置找到 tools\\LifecycleCheck\\LifecycleCheck.csproj。");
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
        if (!SourceGuard.Validate(layout, out string sourceError, out _))
        {
            Console.Error.WriteLine(sourceError);
            return 4;
        }

        try
        {
            Thread.CurrentThread.Name = ScenarioRunner.MainThreadName;
        }
        catch { }

        int exitCode = 0;
        string error = "";
        bool completed = false;
        int eventCount = 0;
        try
        {
            using (var recorder = new EventRecorder(key, eventsPath))
            {
                try
                {
                    ScenarioRunner.Run(key, recorder);
                    eventCount = recorder.Complete();
                    completed = true;
                }
                catch (Exception e)
                {
                    error = e.GetType().Name + ": " + e.Message;
                    recorder.Record("error", text: error);
                    eventCount = recorder.EventCount;
                    exitCode = 4;
                }
            }
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("子进程执行失败：" + e);
            return 4;
        }

        var result = new ChildResult
        {
            ChildKey = key,
            Scenario = key,
            Completed = completed,
            Error = error,
            EventCount = eventCount,
        };
        try
        {
            WriteText(resultPath, JsonSerializer.Serialize(result, JsonDefaults.Options), false);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("无法写出子进程结果：" + e.Message);
            return 4;
        }
        return exitCode;
    }

    static int RunSelfTest()
    {
        var layout = RepoLayout.Resolve();
        if (layout == null)
        {
            Console.WriteLine("未通过：自测环境：无法定位 tools\\LifecycleCheck。");
            return 4;
        }
        if (!SourceGuard.Validate(layout, out string sourceError, out _))
        {
            Console.WriteLine("未通过：自测环境：" + sourceError);
            return 4;
        }
        List<KnownIssueDef> known;
        try { known = LoadKnownIssues(layout); }
        catch (Exception e)
        {
            Console.WriteLine("未通过：自测环境：无法读取 known-issues.json：" + e.Message);
            return 4;
        }
        if (!TryBuildRuntimeFacts(out RuntimeFacts facts, out string factError))
        {
            Console.WriteLine("未通过：自测环境：" + factError);
            return 4;
        }
        return SelfTests.Run(layout, known, facts, Console.Out);
    }

    static int RunFormal(string[] args)
    {
        string? outArg = null, eventsDirArg = null;
        for (int i = 0; i < args.Length;)
        {
            if (args[i] == "--out" && i + 1 < args.Length) { outArg = args[++i]; i++; }
            else if (args[i] == "--events-dir" && i + 1 < args.Length) { eventsDirArg = args[++i]; i++; }
            else
            {
                Console.Error.WriteLine("无法识别的参数：" + args[i]);
                Console.Error.WriteLine("用法：LifecycleCheck [--out <reports 下的报告路径>] [--events-dir <reports 下的事件目录>]");
                return 4;
            }
        }
        var layout = RepoLayout.Resolve();
        if (layout == null)
        {
            Console.Error.WriteLine("无法从可执行文件位置找到 tools\\LifecycleCheck\\LifecycleCheck.csproj，无法确定报告目录。");
            return 4;
        }
        string outPath = outArg == null ? layout.DefaultReportPath : Path.GetFullPath(outArg);
        string eventsDir = eventsDirArg == null ? layout.DefaultEventsDir : Path.GetFullPath(eventsDirArg);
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
        foreach (var job in ScenarioCatalog.Jobs)
        {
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
        }

        if (!ValidateCatalog(out string catalogError))
        {
            var fatal = ReportWriter.BuildFatal(layout, "工具无法完成验证：", catalogError, new List<SourceFileState>());
            TryWriteFatal(outPath, fatal);
            return 4;
        }
        if (!SourceGuard.Validate(layout, out string sourceError, out var sourceStates))
        {
            var fatal = ReportWriter.BuildFatal(layout, "工具无法完成验证：", sourceError, sourceStates);
            TryWriteFatal(outPath, fatal);
            return 4;
        }
        List<KnownIssueDef> known;
        try { known = LoadKnownIssues(layout); }
        catch (Exception e)
        {
            var fatal = ReportWriter.BuildFatal(layout, "工具无法完成验证：", "无法读取 known-issues.json：" + e.Message, sourceStates);
            TryWriteFatal(outPath, fatal);
            return 4;
        }
        if (!TryBuildRuntimeFacts(out RuntimeFacts facts, out string factError))
        {
            var fatal = ReportWriter.BuildFatal(layout, "工具无法完成验证：", factError, sourceStates);
            TryWriteFatal(outPath, fatal);
            return 4;
        }

        Directory.CreateDirectory(eventsDir);
        var tasks = ScenarioCatalog.Jobs
            .Select(job => Task.Run(() =>
            {
                try { return RunChildJob(job, layout, eventsDir); }
                catch (Exception e)
                {
                    return new ChildJobReport
                    {
                        Job = job,
                        ToolFailure = true,
                        Error = "父进程运行子任务异常：" + e.GetType().Name + ": " + e.Message,
                    };
                }
            }))
            .ToArray();
        Task.WaitAll(tasks);
        var jobReports = tasks.Select(t => t.Result).ToList();

        var scenarioReports = new List<ScenarioResult>();
        foreach (var spec in ScenarioCatalog.All)
        {
            var job = ScenarioCatalog.Jobs.First(j => j.Scenarios.Contains(spec.Id));
            var jobReport = jobReports.First(j => j.Job.Key == job.Key);
            ScenarioResult result;
            if (jobReport.ToolFailure)
            {
                result = ScenarioResult.ToolFailed(spec, jobReport.Error);
                result.ChildExitCode = jobReport.ChildExitCode;
                result.Events = jobReport.Events.Where(e => e.Scenario == spec.Id).OrderBy(e => e.Seq).ToList();
                result.EventCount = result.Events.Count;
            }
            else
            {
                var events = jobReport.Events.Where(e => e.Scenario == spec.Id).OrderBy(e => e.Seq).ToList();
                try
                {
                    result = Checker.Check(spec, events, known, facts);
                }
                catch (Exception e)
                {
                    result = ScenarioResult.ToolFailed(spec, "判定器异常：" + e.GetType().Name + ": " + e.Message);
                }
                result.ChildExitCode = jobReport.ChildExitCode;
                result.Events = events;
                result.EventCount = events.Count;
            }
            scenarioReports.Add(result);
        }

        int exitCode = ExitCodes.Aggregate(scenarioReports.Select(s => s.ExitCode));
        var model = new ReportModel
        {
            CheckTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Layout = layout,
            SourceStates = sourceStates,
            Facts = facts,
            KnownDefs = known,
            Scenarios = scenarioReports,
            ExitCode = exitCode,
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

    static bool ValidateCatalog(out string error)
    {
        error = "";
        var allIds = ScenarioCatalog.All.Select(s => s.Id).ToList();
        if (allIds.Count != 6)
            error = $"应配置 6 个场景，实际 {allIds.Count} 个。";
        else if (allIds.Distinct(StringComparer.Ordinal).Count() != allIds.Count)
            error = "场景编号有重复。";
        else
        {
            var jobIds = ScenarioCatalog.Jobs.SelectMany(j => j.Scenarios).ToList();
            if (!allIds.OrderBy(x => x, StringComparer.Ordinal)
                    .SequenceEqual(jobIds.OrderBy(x => x, StringComparer.Ordinal), StringComparer.Ordinal))
                error = "场景配置与子进程任务不一致：六个验收点必须全部由独立子进程执行。";
            else if (ScenarioCatalog.Jobs.Any(j => j.Scenarios.Count != 1))
                error = "每个子进程任务应只包含一个场景。";
            else if (ScenarioCatalog.Jobs.Any(j => j.Scenarios.Any(s => ScenarioCatalog.Find(s) == null)))
                error = "子进程任务引用了不存在的场景。";
        }
        return error.Length == 0;
    }

    static List<KnownIssueDef> LoadKnownIssues(RepoLayout layout)
    {
        if (!File.Exists(layout.KnownIssuesPath))
            throw new FileNotFoundException("找不到 known-issues.json：" + layout.KnownIssuesPath);
        var list = JsonSerializer.Deserialize<List<KnownIssueDef>>(
            File.ReadAllText(layout.KnownIssuesPath, Encoding.UTF8), JsonDefaults.Options) ?? new();
        foreach (var required in new[] { ("LC-UNPATCH-OTHER", "H01"), ("LC-PUMP-AFTER-STOP", "T03") })
        {
            var def = list.FirstOrDefault(d => d.Id == required.Item1);
            if (def == null) throw new InvalidDataException("known-issues.json 缺少 " + required.Item1);
            if (def.Scenario != required.Item2)
                throw new InvalidDataException($"{required.Item1} 的场景应为 {required.Item2}，实际 {def.Scenario}");
        }
        return list;
    }

    static bool TryBuildRuntimeFacts(out RuntimeFacts facts, out string error)
    {
        facts = new RuntimeFacts();
        error = "";
        try
        {
            var harmonyAssembly = typeof(Harmony).Assembly;
            string version = harmonyAssembly.GetName().Version?.ToString() ?? "";
            if (version != HarmonyVersionExpected)
            {
                error = $"加载到的 Lib.Harmony 版本为 {version}，要求 {HarmonyVersionExpected}；程序集路径 {harmonyAssembly.Location}。";
                return false;
            }
            facts.HarmonyVersion = version;
            facts.HarmonyLocation = harmonyAssembly.Location;
            facts.Runtime = RuntimeInformation.FrameworkDescription;
            facts.ProcessArchitecture = RuntimeInformation.ProcessArchitecture.ToString();
            facts.SilentThresholdMs = ScenarioRunner.SilentThresholdMs;
            facts.FallbackPumpMs = ScenarioRunner.FallbackPumpMs;
            facts.WkAccessHarmonyId = LifecycleBridge.TestHarmonyId;
            facts.LegacyHarmonyIds = string.Join("|", LifecycleBridge.TestLegacyHarmonyIds);
        }
        catch (Exception e)
        {
            error = "无法取得运行时或调度器常量：" + e.GetType().Name + ": " + e.Message;
            return false;
        }
        return true;
    }

    static void TryWriteFatal(string outPath, string text)
    {
        try
        {
            WriteText(outPath, text, true);
            Console.Write(text);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("写失败报告也失败：" + e.Message);
        }
    }

    static ChildJobReport RunChildJob(ChildJob job, RepoLayout layout, string eventsDir)
    {
        string eventsPath = Path.Combine(eventsDir, job.Key + ".events.jsonl");
        string resultPath = Path.Combine(eventsDir, job.Key + ".result.json");
        string consolePath = Path.Combine(eventsDir, job.Key + ".console.txt");
        var report = new ChildJobReport { Job = job, ChildExitCode = 4 };
        foreach (string path in new[] { eventsPath, resultPath, consolePath })
        {
            if (!RepoLayout.IsUnderReports(path, layout))
            {
                report.ToolFailure = true;
                report.Error = "子进程事件路径不安全：" + path;
                return report;
            }
            if (File.Exists(path)) File.Delete(path);
        }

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
                    var ev = JsonSerializer.Deserialize<EventRecord>(line, JsonDefaults.Options);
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
        try
        {
            WriteText(consolePath, report.ConsoleText, false);
        }
        catch (Exception e)
        {
            report.ToolFailure = true;
            report.Error = "无法写出子进程控制台日志：" + e.Message;
            return report;
        }

        if (timedOut)
        {
            report.ToolFailure = true;
            report.Error = $"子进程超时（{ChildTimeoutMs}ms）并已终止；保留最后事件 {events.Count} 条。";
            return report;
        }
        ChildResult? result = TryLoadResult(resultPath);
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
        if (result.ChildKey != job.Key || result.Scenario != job.Key
            || !job.Scenarios.SequenceEqual(new[] { result.Scenario }, StringComparer.Ordinal))
        {
            report.ToolFailure = true;
            report.Error = "子进程报告的完成场景与父进程安排不一致。";
            return report;
        }
        if (events.Count == 0 || events.Count != result.EventCount
            || events.Where((e, i) => e.Seq != i + 1 || e.Scenario != job.Key).Any()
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

    static ChildResult? TryLoadResult(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<ChildResult>(File.ReadAllText(path, Encoding.UTF8), JsonDefaults.Options);
        }
        catch
        {
            return null;
        }
    }
}
