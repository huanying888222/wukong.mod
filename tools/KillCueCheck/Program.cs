using System.Text;

namespace WkAccess.KillCueCheck;

internal static partial class Program
{
    sealed record Case(string Id, string Description, Action Body);
    sealed record Result(string Id, string Description, bool Passed, string Detail);
    static readonly List<Case> AllCases = new();
    static readonly List<Result> Results = new();

    static void Add(string id, string description, Action body)
    {
        if (AllCases.Any(c => c.Id == id)) throw new InvalidOperationException("duplicate case " + id);
        AllCases.Add(new Case(id, description, body));
    }

    static int Main(string[] args)
    {
        string? output = null, filter = null, sourceRoot = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--out" && i + 1 < args.Length) output = args[++i];
            else if (args[i] == "--filter" && i + 1 < args.Length) filter = args[++i];
            else if (args[i] == "--source-root" && i + 1 < args.Length) sourceRoot = args[++i];
        }
        try
        {
            Harness.Initialize(sourceRoot);
            RegisterCoreCases();
            RegisterAttributionCases();
            RegisterDedupCases();
            RegisterDirectionCases();
            RegisterSettingsCases();
            RegisterLifecycleCases();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("HARNESS SETUP ERROR: " + ex);
            return 4;
        }
        var selected = filter == null
            ? AllCases
            : AllCases.Where(c => filter.Split(',').Any(f => f == "*" || c.Id == f || c.Id.StartsWith(f, StringComparison.Ordinal))).ToList();
        if (selected.Count == 0)
        {
            Console.Error.WriteLine("No cases matched filter " + filter);
            return 4;
        }
        foreach (var c in selected)
        {
            try
            {
                c.Body();
                Results.Add(new Result(c.Id, c.Description, true, "ok"));
                Console.WriteLine($"PASS {c.Id} {c.Description}");
            }
            catch (CheckFailed ex)
            {
                Results.Add(new Result(c.Id, c.Description, false, ex.Message));
                Console.WriteLine($"FAIL {c.Id} {c.Description}: {ex.Message}");
            }
            catch (Exception ex)
            {
                Results.Add(new Result(c.Id, c.Description, false, "UNEXPECTED " + ex.GetType().Name + ": " + ex.Message));
                Console.WriteLine($"FAIL {c.Id} {c.Description}: UNEXPECTED {ex.GetType().Name}: {ex.Message}");
            }
        }
        int passed = Results.Count(r => r.Passed), failed = Results.Count - passed;
        var report = new StringBuilder();
        report.AppendLine("KillCueCheck — AD659 第三批第 50 项击杀提示音效离线专项");
        report.AppendLine($"selected={selected.Count} passed={passed} failed={failed} exit={(failed == 0 ? 0 : 3)}");
        foreach (var r in Results)
            report.AppendLine($"{(r.Passed ? "PASS" : "FAIL")} {r.Id} | {r.Description} | {r.Detail}");
        report.AppendLine("真实入口：Evt_BGW_BeKilled → DefeatSpeaker 转交 → KillCueRuntime → KillCueFacts(归属/方位) → KillCuePolicy(场景+实体一次) → KillCueAudio(独立混音/HRIR)。");
        report.AppendLine("替身范围：游戏实体/控制器/世界与事件集、读屏日志、无关模块、声卡设备；NAudio 解码/混音与生产规则为真实代码。");
        Console.Write(report.ToString());
        if (!string.IsNullOrEmpty(output))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
            File.WriteAllText(output, report.ToString(), new UTF8Encoding(false));
        }
        return failed == 0 ? 0 : 3;
    }
}

internal sealed class CheckFailed : Exception { internal CheckFailed(string message) : base(message) { } }
internal static class Check
{
    internal static void True(bool value, string what) { if (!value) throw new CheckFailed(what); }
    internal static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new CheckFailed($"{what}: expected={expected} actual={actual}");
    }
    internal static void Near(double expected, double actual, double tolerance, string what)
    {
        if (double.IsNaN(actual) || Math.Abs(expected - actual) > tolerance)
            throw new CheckFailed($"{what}: expected={expected} actual={actual} tol={tolerance}");
    }
    internal static void Sequence<T>(IEnumerable<T> expected, IEnumerable<T> actual, string what)
    {
        var e = expected.ToList(); var a = actual.ToList();
        if (!e.SequenceEqual(a)) throw new CheckFailed($"{what}: expected=[{string.Join(",", e)}] actual=[{string.Join(",", a)}]");
    }
}
