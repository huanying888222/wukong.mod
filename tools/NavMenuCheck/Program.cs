using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace WkAccess.NavMenuCheck;

public static class Program
{
    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        try
        {
            return Run(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("NavMenuCheck 未处理异常：" + ex);
            return 4;
        }
    }

    static int Run(string[] args)
    {
        bool list = false, all = false, showSources = false, freshProcessProbe = false;
        string? scenario = null, outPath = null, outDir = null, startedMarker = null;
        string? compareOld = null, compareNew = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--list": list = true; break;
                case "--all": all = true; break;
                case "--sources": showSources = true; break;
                case "--fresh-process-probe": freshProcessProbe = true; break;
                case "--compare":
                    compareOld = ++i < args.Length ? args[i] : throw new ArgumentException("--compare 缺少旧目录");
                    compareNew = ++i < args.Length ? args[i] : throw new ArgumentException("--compare 缺少新目录");
                    break;
                case "--scenario": scenario = ++i < args.Length ? args[i] : throw new ArgumentException("--scenario 缺少参数"); break;
                case "--out": outPath = ++i < args.Length ? args[i] : throw new ArgumentException("--out 缺少参数"); break;
                case "--outdir": outDir = ++i < args.Length ? args[i] : throw new ArgumentException("--outdir 缺少参数"); break;
                case "--started-marker": startedMarker = ++i < args.Length ? args[i] : throw new ArgumentException("--started-marker 缺少参数"); break;
                default: throw new ArgumentException("未知参数：" + args[i]);
            }
        }

        if (list)
        {
            foreach (var s in Scenarios.All) Console.WriteLine(s.Id + "\t" + s.Title);
            return 0;
        }

        if (showSources)
        {
            for (int i = 0; i < GeneratedSourceInfo.Files.Length; i++)
                Console.WriteLine(GeneratedSourceInfo.Labels[i] + "\t" + GeneratedSourceInfo.Files[i] + "\t" + GeneratedSourceInfo.BuildSha256[i]);
            return 0;
        }

        if (freshProcessProbe)
        {
            // D10 用：这个分支不读报告、不共享父进程任何静态对象，只观察真正的新进程。
            var state = StateProbe.Snapshot();
            bool empty = state.Mode == "Idle" && state.LineMemory.Count == 0 && state.StationMemory.Count == 0;
            // 输出必须不含 PID 等每次运行变化的值，D10 的 ReturnValue/GenericCalls 会进入业务指纹。
            Console.WriteLine($"mode={state.Mode} lineMemory={state.LineMemory.Count} " +
                              $"stationMemory={state.StationMemory.Count}");
            return empty ? 0 : 3;
        }

        if (compareOld != null && compareNew != null)
            return Compare(compareOld, compareNew);

        var sources = SourceChecks.Capture();
        string? sourceError = SourceChecks.Validate(sources, againstBuild: true);
        if (sourceError != null)
        {
            Console.Error.WriteLine(sourceError);
            return 4;
        }

        if (scenario != null)
            return RunOne(scenario, outPath, sources, startedMarker);

        if (all)
            return RunAll(outDir, sources);

        Console.Error.WriteLine("用法：NavMenuCheck --list | --sources | --scenario <Sxx> [--out <json>] [--started-marker <file>] | --all [--outdir <dir>] | --compare <旧目录> <新目录>");
        return 4;
    }

    static int Compare(string oldDir, string newDir)
    {
        var oldCases = LoadCases(oldDir, out string? oldErr);
        var newCases = LoadCases(newDir, out string? newErr);
        if (oldErr != null || newErr != null)
        {
            Console.Error.WriteLine("compare 读取失败：" + (oldErr ?? newErr));
            return 4;
        }
        if (oldCases == null || newCases == null)
        {
            Console.Error.WriteLine("compare 读取失败。");
            return 4;
        }
        var oldIds = oldCases.Keys.OrderBy(x => x, StringComparer.Ordinal).ToList();
        var newIds = newCases.Keys.OrderBy(x => x, StringComparer.Ordinal).ToList();
        var missing = oldIds.Except(newIds).Concat(newIds.Except(oldIds)).ToList();
        if (missing.Count > 0)
        {
            Console.Error.WriteLine("compare 案例集合不一致：" + string.Join(", ", missing));
            return 4;
        }

        var lines = new List<string>();
        bool difference = false;
        foreach (var id in oldIds)
        {
            var a = oldCases[id];
            var b = newCases[id];
            string aBiz = a.BusinessFingerprint;
            string bBiz = b.BusinessFingerprint;
            bool same = aBiz == bBiz && a.Status == b.Status;
            if (!same) difference = true;
            string line = $"{id}\t{(same ? "SAME" : "DIFF")}\t旧={aBiz}\t新={bBiz}\t旧状态={a.Status}\t新状态={b.Status}";
            lines.Add(line);
            Console.WriteLine(line);
        }
        try
        {
            Directory.CreateDirectory(newDir);
            File.WriteAllLines(Path.Combine(newDir, "compare.txt"), lines, new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("compare 报告写入失败：" + ex.Message);
            return 4;
        }
        return difference ? 5 : 0;
    }

    static Dictionary<string, CaseReport>? LoadCases(string dir, out string? error)
    {
        error = null;
        if (!Directory.Exists(dir))
        {
            error = "目录不存在：" + dir;
            return null;
        }
        string casesDir = Path.Combine(dir, "cases");
        string search = Directory.Exists(casesDir) ? casesDir : dir;
        var files = Directory.GetFiles(search, "*.json");
        if (files.Length == 0)
        {
            error = "目录下没有案例 JSON：" + search;
            return null;
        }
        var result = new Dictionary<string, CaseReport>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            try
            {
                var report = JsonSerializer.Deserialize<CaseReport>(File.ReadAllText(file));
                if (report == null) { error = "案例报告为空：" + file; return null; }
                if (!result.TryAdd(report.Id, report))
                    throw new InvalidDataException("重复案例：" + report.Id);
                var spec = Scenarios.Get(report.Id);
                if (Path.GetFileNameWithoutExtension(file) != report.Id)
                    throw new InvalidDataException("案例文件名与编号不符");
                ValidateEvidence(report, spec);
            }
            catch (Exception ex)
            {
                error = "案例报告读取失败：" + file + "：" + ex.Message;
                return null;
            }
        }
        var missing = Scenarios.All.Where(s => !result.ContainsKey(s.Id)).Select(s => s.Id).ToArray();
        if (missing.Length != 0)
        {
            error = "缺少预定案例：" + string.Join(", ", missing);
            return null;
        }
        return result;
    }

    // 不信任报告里保存的指纹。即使两边恰好都漏掉同一例，也不能判为一致。
    static void ValidateEvidence(CaseReport report, ScenarioSpec spec)
    {
        var b = report.Business;
        if (report.Id != spec.Id || b.Id != spec.Id ||
            report.BusinessFingerprint != JsonDefaults.Fingerprint(b))
            throw new InvalidDataException("案例编号或业务指纹不符：" + spec.Id);
        if (report.Status is not ("通过" or "失败") ||
            !b.ExpectedSteps.SequenceEqual(spec.Plan) || b.Steps.Count != spec.Plan.Length ||
            b.Steps.Where((s, i) => s.Index != i || s.Name != spec.Plan[i]).Any() ||
            (report.Status == "通过" && (report.Failure != null ||
                b.Steps.Any(s => s.Status != "通过" || s.Failure != null))))
            throw new InvalidDataException("预定步骤不完整或状态不符：" + spec.Id);
    }

    static int RunOne(string id, string? outPath, List<SourceFingerprint> sources, string? startedMarker = null)
    {
        string jsonPath = outPath ?? Path.Combine(FindRepoRoot(), "tools", "NavMenuCheck", "reports", "last", id + ".json");
        string textPath = Path.ChangeExtension(jsonPath, ".txt");
        var sw = Stopwatch.StartNew();
        string startedAt = DateTime.UtcNow.ToString("O");
        if (startedMarker != null)
        {
            string? dir = Path.GetDirectoryName(startedMarker);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(startedMarker, "started\n", new System.Text.UTF8Encoding(false));
        }
        CaseReport report = CaseRunner.Run(id, sources, startedAt, sw);
        List<SourceFingerprint> end = SourceChecks.Capture();
        string? changed = SourceChecks.ValidateUnchanged(sources, end);
        if (changed != null)
        {
            report.Status = "工具失败";
            report.Failure = (report.Failure == null ? "" : report.Failure + "；") + changed;
            report.FinishedAt = DateTime.UtcNow.ToString("O");
            report.DurationMs = sw.ElapsedMilliseconds;
            ReportWriter.WriteCase(jsonPath, textPath, report);
            Console.Error.WriteLine(changed);
            return 4;
        }
        ReportWriter.WriteCase(jsonPath, textPath, report);
        Console.WriteLine($"{report.Id}：{report.Status}" + (report.Failure == null ? "" : "；" + report.Failure));
        Console.WriteLine("报告：" + jsonPath);
        return report.Status == "通过" ? 0 : 3;
    }

    static int RunAll(string? outDir, List<SourceFingerprint> sources)
    {
        string dir = outDir ?? Path.Combine(FindRepoRoot(), "tools", "NavMenuCheck", "reports",
            "run-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + System.Environment.ProcessId);
        if (Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any())
        {
            Console.Error.WriteLine("报告目录非空，请使用新目录：" + dir);
            return 4;
        }
        Directory.CreateDirectory(Path.Combine(dir, "cases"));
        Directory.CreateDirectory(Path.Combine(dir, "logs"));
        var sw = Stopwatch.StartNew();
        var report = new AllRunReport
        {
            StartedAt = DateTime.UtcNow.ToString("O"),
            ProcessId = System.Environment.ProcessId,
            Sources = sources.ToList(),
        };
        string dll = typeof(Program).Assembly.Location;
        bool toolFailure = false;
        foreach (var spec in Scenarios.All)
        {
            string json = Path.Combine(dir, "cases", spec.Id + ".json");
            string txt = Path.Combine(dir, "cases", spec.Id + ".txt");
            string stdout = Path.Combine(dir, "logs", spec.Id + ".stdout.txt");
            string stderr = Path.Combine(dir, "logs", spec.Id + ".stderr.txt");
            var psi = new ProcessStartInfo
            {
                FileName = "dotnet",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add(dll);
            psi.ArgumentList.Add("--scenario");
            psi.ArgumentList.Add(spec.Id);
            psi.ArgumentList.Add("--out");
            psi.ArgumentList.Add(json);
            int code;
            string outText, errText;
            try
            {
                using var p = Process.Start(psi) ?? throw new InvalidOperationException("无法启动子进程");
                outText = p.StandardOutput.ReadToEnd();
                errText = p.StandardError.ReadToEnd();
                p.WaitForExit();
                code = p.ExitCode;
            }
            catch (Exception ex)
            {
                outText = "";
                errText = "父进程启动子进程失败：" + ex;
                code = 4;
            }
            File.WriteAllText(stdout, outText, new UTF8Encoding(false));
            File.WriteAllText(stderr, errText, new UTF8Encoding(false));
            if (code == 4) toolFailure = true;
            CaseSummary summary;
            if (File.Exists(json))
            {
                try
                {
                    var child = JsonSerializer.Deserialize<CaseReport>(File.ReadAllText(json))!;
                    if (code == 0) ValidateEvidence(child, spec);
                    summary = new CaseSummary
                    {
                        Id = child.Id,
                        Title = child.Title,
                        Status = code == 0 ? child.Status : (child.Status == "通过" ? "运行失败" : child.Status),
                        Failure = child.Failure,
                        BusinessFingerprint = child.BusinessFingerprint,
                    };
                }
                catch (Exception ex)
                {
                    toolFailure = true;
                    summary = new CaseSummary { Id = spec.Id, Title = spec.Title, Status = "工具失败", Failure = "子报告无法读取：" + ex.Message };
                }
            }
            else
            {
                toolFailure = true;
                summary = new CaseSummary { Id = spec.Id, Title = spec.Title, Status = "工具失败", Failure = "子进程未产生报告" };
            }
            report.Cases.Add(summary);
            Console.WriteLine($"{summary.Id}：{summary.Status}" + (summary.Failure == null ? "" : "；" + summary.Failure));
            if (summary.Id == "S04-events" && summary.Status == "通过")
                Console.WriteLine(ReportWriter.QueuedArrivalNote);
        }

        List<SourceFingerprint> end = SourceChecks.Capture();
        string? changed = SourceChecks.ValidateUnchanged(sources, end);
        if (changed != null)
        {
            toolFailure = true;
            report.Failure = changed;
        }
        bool anyFail = report.Cases.Any(c => c.Status != "通过");
        report.Status = toolFailure ? "工具失败" : (anyFail ? "失败" : "通过");
        report.FinishedAt = DateTime.UtcNow.ToString("O");
        report.DurationMs = sw.ElapsedMilliseconds;
        report.AggregateBusinessFingerprint = Aggregate(report.Cases);
        ReportWriter.WriteAll(dir, report);
        Console.WriteLine("总报告：" + dir);
        return toolFailure ? 4 : (anyFail ? 3 : 0);
    }

    static string Aggregate(List<CaseSummary> cases)
    {
        var text = string.Join("\n", cases.Select(c => c.Id + ":" + c.BusinessFingerprint));
        var hash = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8 && dir != null; i++)
        {
            if (File.Exists(Path.Combine(dir, "csharp", "WkAccess", "BM", "Navigation", "NavMenu.cs")))
                return dir;
            dir = Directory.GetParent(dir)?.FullName;
        }
        return Directory.GetCurrentDirectory();
    }
}
