using System;
using System.IO;
using System.Text;

namespace RouteCheck;

internal sealed class Options
{
    public string? Data;
    public string? Out;
    public string? Known;
    public string? Timestamp;
    public bool NoReport;
    public bool Help;
}

internal static class Program
{
    const string Usage =
        "WkAccess 路线自动化检查工具\n" +
        "\n" +
        "用法：\n" +
        "  run.bat\n" +
        "  dotnet run --project tools\\RouteCheck\\RouteCheck.csproj -- [参数]\n" +
        "\n" +
        "参数：\n" +
        "  --data <文件>       指定路线数据文件（默认 csharp\\WkAccess\\bundled-paths.json）\n" +
        "  --known <文件>      指定已知问题清单（默认 tools\\RouteCheck\\known-issues.json）\n" +
        "  --out <文件>        指定检查报告输出位置（默认 tools\\RouteCheck\\reports\\路线检查报告.txt）\n" +
        "  --timestamp <文本>  固定报告里的“检查时间”，便于对比两次运行结果一致\n" +
        "  --no-report         只输出到控制台，不写报告文件\n" +
        "  --help, -h          显示本帮助\n" +
        "\n" +
        "退出状态：\n" +
        "  0  通过（没有失败和警告）\n" +
        "  2  仅有已知异常或警告（没有新增失败）\n" +
        "  3  发现新增异常（存在不在已知清单中的失败）\n" +
        "  4  工具执行失败（数据无法解析、源码提取/编译失败、文件缺失等）\n";

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        Options opt;
        try
        {
            opt = ParseArgs(args);
        }
        catch (ToolException ex)
        {
            Console.Error.WriteLine("工具执行失败：" + ex.Message);
            return 4;
        }

        if (opt.Help)
        {
            Console.WriteLine(Usage);
            return 0;
        }

        string? outPath = null;
        bool outputValidated = false;
        try
        {
            string repoRoot = RepoPaths.FindRepoRoot();
            string dataPath = opt.Data != null ? Path.GetFullPath(opt.Data) : RepoPaths.DefaultDataFile(repoRoot);
            string knownPath = opt.Known != null ? Path.GetFullPath(opt.Known) : RepoPaths.DefaultKnownIssuesFile(repoRoot);
            outPath = opt.Out != null ? Path.GetFullPath(opt.Out) : RepoPaths.DefaultReportFile(repoRoot);

            if (!opt.NoReport)
            {
                string? conflict = RepoPaths.FindOutputConflict(repoRoot, dataPath, knownPath, outPath);
                if (conflict != null)
                {
                    // 冲突时只在控制台说明原因并直接退出 4，绝不尝试写入冲突路径（包括失败报告）。
                    Console.Error.WriteLine("工具执行失败：" + conflict);
                    return 4;
                }
                outputValidated = true;
            }

            var a = new Analysis
            {
                RepoRoot = repoRoot,
                DataPath = dataPath,
                CheckTime = DateTimeOffset.Now,
                CheckTimeText = opt.Timestamp ?? "",
                GitVersion = RepoPaths.Git(repoRoot, "rev-parse --short HEAD"),
                GitDirty = RepoPaths.Git(repoRoot, "status --porcelain").Length > 0 ? "工作区有未提交改动" : "工作区干净",
                RouteFollowerPath = Path.Combine(repoRoot, "csharp", "WkAccess", "BM", "Navigation", "RouteFollower.cs"),
                MatchingPath = Path.Combine(repoRoot, "csharp", "WkAccess", "BM", "Navigation", "RouteFollower.Matching.cs"),
                AreasDataPath = Path.Combine(repoRoot, "csharp", "WkAccess", "BM", "Navigation", "AreasData.cs"),
                BundledPathReaderPath = Path.Combine(repoRoot, "csharp", "WkAccess", "BM", "Navigation", "BundledPathReader.cs"),
                ExtractionManifest = Path.Combine(repoRoot, "tools", "RouteCheck", "generated", "extraction-manifest.txt"),
            };
            if (File.Exists(a.RouteFollowerPath)) a.RouteFollowerSha256 = RepoPaths.Sha256(a.RouteFollowerPath);
            if (File.Exists(a.MatchingPath)) a.MatchingSha256 = RepoPaths.Sha256(a.MatchingPath);
            if (File.Exists(a.AreasDataPath)) a.AreasDataSha256 = RepoPaths.Sha256(a.AreasDataPath);
            if (File.Exists(a.BundledPathReaderPath)) a.BundledPathReaderSha256 = RepoPaths.Sha256(a.BundledPathReaderPath);
            a.ExtractionManifest = RepoPaths.RelativeToRepo(repoRoot, a.ExtractionManifest);

            DataLoader.LoadFormalData(a, dataPath, knownPath);
            Checker.Run(a);
            ReportResult result = ReportWriter.Build(a);

            if (!opt.NoReport)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
                File.WriteAllText(outPath, result.Text, new UTF8Encoding(false));
            }

            Console.WriteLine(result.ConsoleSummary);
            if (!opt.NoReport) Console.WriteLine("检查报告：" + outPath);
            if (result.ExitCode == 3)
            {
                Console.WriteLine("存在新增异常，详情见报告或控制台报告文件。");
            }
            return result.ExitCode;
        }
        catch (Exception ex)
        {
            string message = ex is ToolException ? ex.Message : $"{ex.GetType().Name}：{ex.Message}";
            Console.Error.WriteLine("工具执行失败：" + message);
            if (!opt.NoReport && outputValidated && !string.IsNullOrEmpty(outPath))
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
                    var sb = new StringBuilder();
                    sb.AppendLine("WkAccess 路线自动化检查报告");
                    sb.AppendLine();
                    sb.AppendLine($"检查时间：{(string.IsNullOrEmpty(opt.Timestamp) ? DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz") : opt.Timestamp)}");
                    sb.AppendLine("结果：工具执行失败");
                    sb.AppendLine();
                    sb.AppendLine("失败原因：");
                    sb.AppendLine(message);
                    File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(false));
                    Console.Error.WriteLine("失败报告已写入：" + outPath);
                }
                catch
                {
                    // 输出路径不可写时不再掩盖原始失败原因。
                }
            }
            return 4;
        }
    }

    static Options ParseArgs(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "--help":
                case "-h":
                    o.Help = true;
                    break;
                case "--no-report":
                    o.NoReport = true;
                    break;
                case "--data":
                    o.Data = NextValue(args, ref i, arg);
                    break;
                case "--out":
                    o.Out = NextValue(args, ref i, arg);
                    break;
                case "--known":
                    o.Known = NextValue(args, ref i, arg);
                    break;
                case "--timestamp":
                    o.Timestamp = NextValue(args, ref i, arg);
                    break;
                default:
                    throw new ToolException($"未知参数：{arg}。可用 --help 查看用法。");
            }
        }
        return o;
    }

    static string NextValue(string[] args, ref int i, string arg)
    {
        if (i + 1 >= args.Length) throw new ToolException($"参数 {arg} 后缺少值。");
        i++;
        return args[i];
    }
}
