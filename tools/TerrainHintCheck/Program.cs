using System.Diagnostics;
using System.Security.Cryptography;

namespace WkAccess.TerrainHintCheck;

internal static class Program
{
    const int Pass = 0, Failed = 3, ToolFailure = 4;

    public static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        try
        {
            RepoPaths.FindRoot();
            Directory.SetCurrentDirectory(RepoPaths.Root);
            if (args.Length >= 2 && args[0] == "--case") return RunChild(args[1]);
            if (args.Length == 1 && args[0] == "--list")
            {
                foreach (var c in TestCatalog.All()) Console.WriteLine(c.Id + "\t" + c.Title);
                return Pass;
            }
            return RunMaster();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("TerrainHintCheck 工具失败: " + ex.GetType().Name + ": " + ex.Message);
            return ToolFailure;
        }
    }

    static int RunChild(string id)
    {
        var test = TestCatalog.All().FirstOrDefault(c => c.Id == id);
        if (test == null) return ToolFailure;
        Harness.Initialize();
        var checks = new Checks(id);
        try
        {
            test.Run(checks);
        }
        catch (Exception ex)
        {
            checks.Failure("顶层执行", "不抛异常", ex.ToString());
        }
        finally
        {
            try { ReplayRuntime.Current = null; } catch { }
        }
        checks.Print();
        return checks.Failed > 0 ? Failed : Pass;
    }

    static int RunMaster()
    {
        var tests = TestCatalog.All();
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string runId = Guid.NewGuid().ToString("N").Substring(0, 8);
        string dir = Path.Combine(RepoPaths.ToolDir, "reports", "run-" + stamp + "-" + runId);
        Directory.CreateDirectory(dir);
        File.WriteAllLines(Path.Combine(dir, "source-hashes.txt"),
            GeneratedSourceInfo.Files.Select((file, i) => GeneratedSourceInfo.BuildSha256[i] + "  " + file),
            new UTF8Encoding(false));
        var lines = new List<string>();
        int totalChecks = 0, totalPass = 0, totalFail = 0, toolErrors = 0;
        lines.Add("TerrainHintCheck 专项离线回放");
        lines.Add("说明：每个用例是独立子进程；只驱动生产 RouteFollower/TerrainHint/TerrainHintPolicy/RouteMarks 与替身引擎，不启动游戏或读屏。");
        lines.Add("源码指纹与逐文件哈希见 source-hashes.txt；每个用例的直播记录见 case-<id>.log。");
        lines.Add("");

        foreach (var test in tests)
        {
            var output = new List<string>();
            int code = SpawnChild(test.Id, output, out string err);
            File.WriteAllLines(Path.Combine(dir, "case-" + test.Id + ".log"), output, new UTF8Encoding(false));
            lines.Add($"===== {test.Id} {test.Title} =====");
            lines.AddRange(output);
            foreach (string s in output)
            {
                if (s.Contains(" [PASS] ", StringComparison.Ordinal)) totalPass++;
                else if (s.Contains(" [FAIL] ", StringComparison.Ordinal)) totalFail++;
            }
            int last = output.LastIndexOf(output.FirstOrDefault(x => x.StartsWith("CHECKS ", StringComparison.Ordinal)) ?? "");
            if (last >= 0)
            {
                string tail = output[last].Replace("CHECKS ", "", StringComparison.Ordinal);
                int.TryParse(tail.Split(' ')[0], out int n);
                totalChecks += n;
            }
            if (!string.IsNullOrWhiteSpace(err)) lines.Add("STDERR: " + err.Trim());
            if (code == ToolFailure || code != Pass && code != Failed)
            {
                toolErrors++;
                lines.Add($"CASE_RESULT {test.Id} TOOL_FAILURE exit={code}");
            }
            else if (code == Failed)
            {
                lines.Add($"CASE_RESULT {test.Id} FAIL exit=3");
            }
            else
            {
                lines.Add($"CASE_RESULT {test.Id} PASS exit=0");
            }
            lines.Add("");
        }

        // 源码在整批运行后重新计算一次：构建时清单只证明链接时的内容，这里确认没有被中途替换。
        bool sourceStable = SourceMatchesDisk(out string sourceDetail);
        lines.Add("SOURCE_RECHECK " + (sourceStable ? "PASS" : "FAIL") + " " + sourceDetail);
        lines.Add("");
        int exit = toolErrors > 0 || !sourceStable ? ToolFailure : totalFail > 0 ? Failed : Pass;
        lines.Add($"汇总：用例 {tests.Count}，检查 {totalChecks}，通过 {totalPass}，失败 {totalFail}，工具错误 {toolErrors}；退出码 {exit}");
        string report = Path.Combine(dir, "report.txt");
        File.WriteAllLines(report, lines, new UTF8Encoding(false));
        File.WriteAllLines(Path.Combine(RepoPaths.ToolDir, "reports", "latest.txt"), new[] { report }, new UTF8Encoding(false));
        Console.WriteLine("报告目录：" + dir);
        Console.WriteLine(lines[^1]);
        return exit;
    }

    static bool SourceMatchesDisk(out string detail)
    {
        var files = GeneratedSourceInfo.Files;
        var expected = GeneratedSourceInfo.BuildSha256;
        if (files.Length == 0 || files.Length != expected.Length) { detail = "构建哈希清单为空或长度不符"; return false; }
        var suffix = new string[files.Length];
        using var sha = SHA256.Create();
        for (int i = 0; i < files.Length; i++)
        {
            if (!File.Exists(files[i])) { detail = "缺源码 " + files[i]; return false; }
            string actual = Convert.ToHexString(sha.ComputeHash(File.ReadAllBytes(files[i]))).ToLowerInvariant();
            if (actual != expected[i]) { detail = "构建后发生变化 " + files[i]; return false; }
            int c = files[i].IndexOf("\\csharp\\WkAccess\\", StringComparison.OrdinalIgnoreCase);
            suffix[i] = c >= 0 ? files[i].Substring(c + "\\csharp\\WkAccess\\".Length) : Path.GetFileName(files[i]);
        }
        detail = files.Length + " 个文件逐字节一致";
        return true;
    }

    static int SpawnChild(string id, List<string> output, out string error)
    {
        string processPath = System.Environment.ProcessPath ?? throw new InvalidOperationException("无法取得当前进程");
        string entry = System.Reflection.Assembly.GetEntryAssembly()?.Location ?? throw new InvalidOperationException("无法取得入口程序集");
        var psi = new ProcessStartInfo
        {
            FileName = processPath,
            WorkingDirectory = RepoPaths.Root,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };
        if (string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase))
            psi.ArgumentList.Add(entry);
        psi.ArgumentList.Add("--case");
        psi.ArgumentList.Add(id);
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("无法启动子进程");
        string stdout = p.StandardOutput.ReadToEnd();
        error = p.StandardError.ReadToEnd();
        if (!p.WaitForExit(120000))
        {
            try { p.Kill(true); } catch { }
            try { p.WaitForExit(5000); } catch { }
            error += " 子进程超时";
            return ToolFailure;
        }
        output.AddRange(stdout.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'));
        if (output.Count > 0 && output[^1].Length == 0) output.RemoveAt(output.Count - 1);
        return p.ExitCode;
    }
}

internal sealed class Checks
{
    readonly string _id;
    public int Passed, Failed;
    public Checks(string id) => _id = id;

    public void True(string name, bool condition, string detail = "")
    {
        if (condition) { Passed++; Console.WriteLine(_id + " [PASS] " + name); }
        else { Failed++; Console.WriteLine(_id + " [FAIL] " + name + " :: " + detail); }
    }

    public void Equal(string name, object? expected, object? actual)
    {
        bool ok = Equals(expected, actual);
        True(name, ok, "expected=" + Show(expected) + " actual=" + Show(actual));
    }

    public void Failure(string name, string expected, string actual)
    {
        Failed++;
        Console.WriteLine(_id + " [FAIL] " + name + " :: expected=" + expected + " actual=" + actual);
    }

    static string Show(object? value) => value == null ? "<null>" : value.ToString() ?? "";
    public void Print() => Console.WriteLine($"CHECKS {Passed + Failed} {Passed} {Failed}");
}
