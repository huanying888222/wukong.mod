using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace WkAccess.TeleportCheck;

public static class Program
{
    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        try
        {
            if (args.Length > 0 && args[0] == "--self-test")
            {
                string? selfRoot = FindRepoRoot();
                if (selfRoot == null)
                {
                    Console.Error.WriteLine("无法定位仓库根目录。");
                    return ExitCodes.ToolFailure;
                }
                return SelfTests.Run(Path.Combine(selfRoot, "tools", "TeleportCheck"));
            }
            return RunFormal(args);
        }
        catch (Exception ex)
        {
            try { Console.Error.WriteLine("TeleportCheck 未处理异常：" + ex); } catch { }
            return ExitCodes.ToolFailure;
        }
    }

    static int RunFormal(string[] args)
    {
        string? outArg = null;
        var selectedIds = new List<string>();
        for (int i = 0; i < args.Length;)
        {
            if (args[i] == "--out" && i + 1 < args.Length) { outArg = args[++i]; i++; }
            else if (args[i] == "--scenario" && i + 1 < args.Length) { selectedIds.Add(args[++i]); i++; }
            else
            {
                Console.Error.WriteLine("无法识别的参数：" + args[i]);
                Console.Error.WriteLine("用法：TeleportCheck [--out <reports 下的报告路径>] [--scenario <S01>]...");
                return ExitCodes.ToolFailure;
            }
        }

        string? repoRoot = FindRepoRoot();
        if (repoRoot == null)
        {
            Console.Error.WriteLine("无法从可执行文件位置定位 tools\\TeleportCheck\\TeleportCheck.csproj。");
            return ExitCodes.ToolFailure;
        }
        string toolDir = Path.Combine(repoRoot, "tools", "TeleportCheck");
        string sourcePath = Path.Combine(repoRoot, "csharp", "WkAccess", "BM", "Navigation", "TeleportHelper.cs");
        if (!File.Exists(sourcePath))
        {
            Console.Error.WriteLine("找不到正式传送源码：" + sourcePath);
            return ExitCodes.ToolFailure;
        }
        string reportsRoot = Path.Combine(toolDir, "reports");
        string outPath = outArg == null
            ? Path.Combine(reportsRoot, "传送检查报告.txt")
            : Path.GetFullPath(outArg);
        if (!IsUnder(outPath, reportsRoot))
        {
            Console.Error.WriteLine("报告只能写到本工具的 reports 目录下：" + outPath);
            return ExitCodes.ToolFailure;
        }

        SampleFile? samples;
        try
        {
            samples = JsonSerializer.Deserialize<SampleFile>(
                File.ReadAllText(Path.Combine(toolDir, "samples.json")),
                JsonDefaults.Options);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("无法读取 samples.json：" + ex.Message);
            return ExitCodes.ToolFailure;
        }
        if (samples == null)
        {
            Console.Error.WriteLine("samples.json 反序列化结果为空。");
            return ExitCodes.ToolFailure;
        }

        List<ScenarioSpec> specs;
        if (selectedIds.Count == 0)
        {
            specs = Scenarios.All.ToList();
        }
        else
        {
            specs = new List<ScenarioSpec>();
            foreach (string id in selectedIds)
            {
                var spec = Scenarios.All.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
                if (spec == null)
                {
                    Console.Error.WriteLine("未知场景：" + id);
                    return ExitCodes.ToolFailure;
                }
                if (!specs.Contains(spec)) specs.Add(spec);
            }
        }

        var facts = ThresholdSamples.ReadFacts();
        var thresholdValidation = ThresholdSamples.Validate(facts, samples);
        var scenarios = new List<ScenarioObservation>();
        foreach (var spec in specs)
        {
            var result = Scenarios.Run(spec);
            scenarios.Add(result);
            Console.WriteLine($"{spec.Id}（{spec.Title}）：{result.Status}" +
                              (result.Problems.Count > 0 ? "；" + string.Join("；", result.Problems) : ""));
        }

        int exitCode;
        if (scenarios.Any(s => !s.Completed))
            exitCode = ExitCodes.ToolFailure;
        else if (scenarios.Any(s => s.Problems.Count > 0) || !thresholdValidation.Ok)
            exitCode = ExitCodes.NewIssues;
        else
            exitCode = ExitCodes.AllHealthy;

        var model = new ReportModel
        {
            CheckTime = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz"),
            RepoRoot = repoRoot,
            ToolDir = toolDir,
            Runtime = RuntimeInformation.FrameworkDescription,
            ProcessArchitecture = RuntimeInformation.ProcessArchitecture.ToString(),
            SourcePath = sourcePath,
            SourceSha256 = TextFormat.Sha256(sourcePath),
            Thresholds = new ThresholdMeasurement
            {
                Facts = facts,
                Validation = thresholdValidation,
                Samples = samples,
            },
            Scenarios = scenarios,
            ExitCode = exitCode,
            ToolState = selectedIds.Count == 0 ? "完整场景集" : $"命令行筛选 {scenarios.Count}/{Scenarios.All.Count} 个场景",
        };

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
            using var stream = new FileStream(outPath, FileMode.Create, FileAccess.Write, FileShare.Read);
            using var writer = new StreamWriter(stream, new UTF8Encoding(true));
            writer.Write(ReportWriter.Build(model));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("无法写出报告：" + ex.Message);
            return ExitCodes.ToolFailure;
        }

        Console.WriteLine($"TeleportCheck 退出码：{exitCode}（{ExitCodes.Meaning(exitCode)}）");
        Console.WriteLine("报告：" + outPath);
        return exitCode;
    }

    static bool IsUnder(string path, string root)
    {
        string fullPath = Path.GetFullPath(path);
        string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                          + Path.DirectorySeparatorChar;
        return fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase);
    }

    static string? FindRepoRoot()
    {
        string?[] starts =
        {
            AppContext.BaseDirectory,
            Directory.GetCurrentDirectory(),
        };
        foreach (string? start in starts)
        {
            if (string.IsNullOrEmpty(start)) continue;
            var dir = new DirectoryInfo(start);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "tools", "TeleportCheck", "TeleportCheck.csproj")))
                    return dir.FullName;
                dir = dir.Parent;
            }
        }
        return null;
    }
}
