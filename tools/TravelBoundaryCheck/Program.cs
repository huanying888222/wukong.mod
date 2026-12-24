using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WkAccess.TravelBoundaryCheck;

public static class Program
{
    static readonly string[] Required = "T01 T02 T03 T04 T05 T06 T07 T08 T13 T14 T15 T16 T21 D01 T17 T18 T22 T23 T24 T25 T26 T27 T28 T29 T30 T31 T32 T33 T34 T35 T36".Split(' ');

    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        try
        {
            return Run(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("TravelBoundaryCheck 未处理异常：" + ex);
            return 4;
        }
    }

    static int Run(string[] args)
    {
        if (!Required.SequenceEqual(TravelScenarios.All.Select(c => c.Id)))
            throw new InvalidDataException("场景清单不完整或顺序异常");
        CaptureSources();
        bool list = false, all = false, sources = false;
        string? scenario = null, outPath = null, outDir = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--list": list = true; break;
                case "--all": all = true; break;
                case "--sources": sources = true; break;
                case "--scenario":
                    scenario = ++i < args.Length ? args[i] : throw new ArgumentException("--scenario 缺少参数");
                    break;
                case "--out":
                    outPath = ++i < args.Length ? args[i] : throw new ArgumentException("--out 缺少参数");
                    break;
                case "--outdir":
                    outDir = ++i < args.Length ? args[i] : throw new ArgumentException("--outdir 缺少参数");
                    break;
                default: throw new ArgumentException("未知参数：" + args[i]);
            }
        }

        if (list)
        {
            foreach (var spec in TravelScenarios.All)
                Console.WriteLine(spec.Id + "\t" + spec.Title);
            return 0;
        }

        if (sources)
        {
            foreach (var source in CaptureSources())
                Console.WriteLine(source.Path + "\t" + source.Sha256);
            return 0;
        }

        if (scenario != null) return RunOne(scenario, outPath);
        if (all) return RunAll(outDir);

        Console.Error.WriteLine("用法：TravelBoundaryCheck --list | --sources | --scenario <编号> [--out <json>] | --all [--outdir <目录>]");
        return 4;
    }

    static int RunOne(string id, string? outPath)
    {
        var spec = TravelScenarios.Find(id);
        if (spec == null)
        {
            Console.Error.WriteLine("未知场景：" + id);
            return 4;
        }

        if (outPath != null && (File.Exists(outPath) || File.Exists(Path.ChangeExtension(outPath, ".txt"))))
            throw new IOException("请使用新的报告路径");
        var sourcesBefore = CaptureSources();
        var sw = Stopwatch.StartNew();
        var result = new ScenarioResult
        {
            Id = spec.Id,
            Title = spec.Title,
            StartedAt = DateTime.UtcNow.ToString("O"),
            Sources = sourcesBefore,
        };
        try
        {
            NavTestState.Reset();
            spec.Run(result);
            if (result.Steps.Count == 0) throw new InvalidDataException("场景无执行记录");
            result.Status = "通过";
        }
        catch (InvalidOperationException ex)
        {
            result.Status = "失败";
            result.Failure = ex.Message;
        }

        result.FinishedAt = DateTime.UtcNow.ToString("O");
        result.DurationMs = sw.ElapsedMilliseconds;
        var sourcesAfter = CaptureSources();
        if (!SameSources(sourcesBefore, sourcesAfter))
        {
            result.Status = "工具失败";
            result.Failure = "运行期间正式源码发生变化";
            WriteResult(outPath, result);
            Console.Error.WriteLine(result.Failure);
            return 4;
        }

        outPath ??= DefaultReportPath(result.Id);
        WriteResult(outPath, result);
        foreach (var step in result.Steps) Console.WriteLine(step);
        Console.WriteLine($"{result.Id}：{result.Status}" + (result.Failure == null ? "" : "；" + result.Failure));
        Console.WriteLine("报告：" + (outPath ?? DefaultReportPath(result.Id)));
        return result.Status == "通过" ? 0 : 3;
    }

    static int RunAll(string? outDir)
    {
        string dir = outDir ?? Path.Combine(FindRepoRoot(), "tools", "TravelBoundaryCheck", "reports",
            "run-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + System.Environment.ProcessId);
        if (Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any())
        {
            Console.Error.WriteLine("报告目录非空，请使用新目录：" + dir);
            return 4;
        }
        Directory.CreateDirectory(Path.Combine(dir, "cases"));
        Directory.CreateDirectory(Path.Combine(dir, "logs"));
        var run = new AllRunResult
        {
            StartedAt = DateTime.UtcNow.ToString("O"),
            Sources = CaptureSources(),
        };
        bool toolFailure = false;
        string dll = typeof(Program).Assembly.Location;
        foreach (var spec in TravelScenarios.All)
        {
            string json = Path.Combine(dir, "cases", spec.Id + ".json");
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
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("无法启动子进程");
            var output = p.StandardOutput.ReadToEndAsync();
            var errors = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(65000))
            {
                p.Kill(entireProcessTree:true);
                throw new TimeoutException(spec.Id + " 子进程超时");
            }
            string outText = output.GetAwaiter().GetResult();
            string errText = errors.GetAwaiter().GetResult();
            File.WriteAllText(stdout, outText, new UTF8Encoding(false));
            File.WriteAllText(stderr, errText, new UTF8Encoding(false));
            if (p.ExitCode == 4) toolFailure = true;
            ScenarioResult? child = null;
            if (File.Exists(json))
            {
                try { child = JsonSerializer.Deserialize<ScenarioResult>(File.ReadAllText(json)); }
                catch { toolFailure = true; }
            }
            if (child == null)
            {
                toolFailure = true;
                child = new ScenarioResult { Id = spec.Id, Title = spec.Title, Status = "工具失败", Failure = "子报告缺失" };
            }
            if (child.Id != spec.Id || child.Title != spec.Title || !SameSources(run.Sources,child.Sources)
                || !(p.ExitCode == 3 && child.Status == "失败" && !string.IsNullOrEmpty(child.Failure)
                     || p.ExitCode == 0 && child.Status == "通过" && child.Steps.Count > 0 && child.Failure == null))
                toolFailure = true;
            run.Cases.Add(child);
            Console.WriteLine($"{child.Id}：{child.Status}" + (child.Failure == null ? "" : "；" + child.Failure));
        }
        run.FinishedAt = DateTime.UtcNow.ToString("O");
        if (!SameSources(run.Sources,CaptureSources()) || !Required.SequenceEqual(run.Cases.Select(c => c.Id))) toolFailure = true;
        bool anyFail = run.Cases.Any(c => c.Status != "通过");
        run.Status = toolFailure ? "工具失败" : (anyFail ? "失败" : "通过");
        File.WriteAllText(Path.Combine(dir, "summary.json"), JsonSerializer.Serialize(run, new JsonSerializerOptions { WriteIndented = true }));
        var text = new StringBuilder();
        text.AppendLine($"TravelBoundaryCheck {run.Status}");
        text.AppendLine("来源：" + string.Join(", ", run.Sources.Select(s => s.Path)));
        foreach (var c in run.Cases) text.AppendLine($"{c.Id}\t{c.Status}\t{c.Title}\t{c.Failure}");
        File.WriteAllText(Path.Combine(dir, "报告.txt"), text.ToString(), new UTF8Encoding(false));
        Console.WriteLine("总报告：" + dir);
        return toolFailure ? 4 : (anyFail ? 3 : 0);
    }

    static void WriteResult(string? outPath, ScenarioResult result)
    {
        string path = outPath ?? DefaultReportPath(result.Id);
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        File.WriteAllText(Path.ChangeExtension(path, ".txt"), string.Join(System.Environment.NewLine,
            new[] { $"{result.Id} {result.Title}", $"状态：{result.Status}", result.Failure == null ? "" : "失败：" + result.Failure }
                .Concat(result.Steps)), new UTF8Encoding(false));
    }

    static string DefaultReportPath(string id)
        => Path.Combine(FindRepoRoot(), "tools", "TravelBoundaryCheck", "reports", "single-" + System.Environment.ProcessId, id + ".json");

    static List<SourceHash> CaptureSources()
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream("TravelSources")!;
        var hashes = JsonSerializer.Deserialize<Dictionary<string,string>>(stream)!;
        var root = FindRepoRoot();
        return hashes.Select(pair =>
        {
            string current = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(root,pair.Key)))).ToLowerInvariant();
            if (current != pair.Value) throw new InvalidDataException("源码与本次构建不符 " + pair.Key);
            return new SourceHash { Path = pair.Key, Sha256 = current };
        }).ToList();
    }

    static bool SameSources(List<SourceHash> a, List<SourceHash> b)
        => a.Count == b.Count && a.Zip(b).All(x => x.First.Path == x.Second.Path && x.First.Sha256 == x.Second.Sha256);

    internal static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        for (int i = 0; i < 10 && dir != null; i++)
        {
            if (File.Exists(Path.Combine(dir, "csharp", "WkAccess", "BM", "Navigation", "NavMenu.cs")))
                return dir;
            dir = Directory.GetParent(dir)?.FullName;
        }
        return Directory.GetCurrentDirectory();
    }
}

public sealed class SourceHash
{
    public string Path { get; set; } = "";
    public string Sha256 { get; set; } = "";
}

public sealed class ScenarioSpec
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public Action<ScenarioResult> Run { get; init; } = _ => { };
}

public sealed class ScenarioResult
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Status { get; set; } = "";
    public string? Failure { get; set; }
    public string StartedAt { get; set; } = "";
    public string FinishedAt { get; set; } = "";
    public long DurationMs { get; set; }
    public List<SourceHash> Sources { get; set; } = new();
    public List<string> Steps { get; set; } = new();
}

public sealed class AllRunResult
{
    public string StartedAt { get; set; } = "";
    public string FinishedAt { get; set; } = "";
    public string Status { get; set; } = "";
    public List<SourceHash> Sources { get; set; } = new();
    public List<ScenarioResult> Cases { get; set; } = new();
}
