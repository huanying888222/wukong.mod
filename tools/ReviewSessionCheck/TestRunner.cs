using System.Diagnostics;
using System.Reflection;
using System.Text;
using WkAccess.A11y;

namespace WkAccess.ReviewSessionCheck;

internal sealed class CheckFailed : Exception
{
    public CheckFailed(string message) : base(message) { }
}

internal sealed record TestOutcome(string Id, bool Passed, string Detail);

internal static class Check
{
    public static void True(bool condition, string message)
    {
        if (!condition) throw new CheckFailed(message);
    }

    public static void False(bool condition, string message) => True(!condition, message);

    public static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new CheckFailed($"{what}: 期望 [{Show(expected)}], 实际 [{Show(actual)}]");
    }

    public static void Sequence<T>(IEnumerable<T> expected, IEnumerable<T> actual, string what)
    {
        var e = expected.ToArray();
        var a = actual.ToArray();
        if (!e.SequenceEqual(a))
            throw new CheckFailed($"{what}: 期望 [{string.Join(" | ", e.Select(Show))}], 实际 [{string.Join(" | ", a.Select(Show))}]");
    }

    public static T Throws<T>(Action action, string what) where T : Exception
    {
        try { action(); }
        catch (T ex) { return ex; }
        catch (Exception ex) { throw new CheckFailed($"{what}: 期望 {typeof(T).Name}, 实得 {ex.GetType().Name}: {ex.Message}"); }
        throw new CheckFailed($"{what}: 期望抛出 {typeof(T).Name}，实际没有异常");
    }

    static string Show<T>(T value) => value switch
    {
        null => "<null>",
        string s => s.Replace("\r", "\\r").Replace("\n", "\\n"),
        _ => value.ToString() ?? ""
    };
}

internal static class TestEnv
{
    public static string Root = "";
    public static int _dirCounter;

    public static void Init()
    {
        Root = Environment.GetEnvironmentVariable("REVIEW_SESSION_WORK")
               ?? Path.Combine(AppContext.BaseDirectory, "manual-work");
        Directory.CreateDirectory(Root);
    }

    public static string Dir(string name)
    {
        string safe = new(name.Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_').ToArray());
        string dir = Path.Combine(Root, $"{Interlocked.Increment(ref _dirCounter):D3}-{safe}");
        Directory.CreateDirectory(dir);
        return dir;
    }
}

internal static partial class Program
{
    static readonly List<TestOutcome> _outcomes = new();

    static void Case(string id, Func<string> body)
    {
        try
        {
            string detail = body();
            _outcomes.Add(new TestOutcome(id, true, detail));
            Console.WriteLine($"[PASS] {id} | {detail}");
        }
        catch (Exception ex)
        {
            string detail = ex is CheckFailed ? ex.Message : $"{ex.GetType().Name}: {ex.Message}";
            _outcomes.Add(new TestOutcome(id, false, detail));
            Console.WriteLine($"[FAIL] {id} | {detail}");
            if (ex is not CheckFailed)
                Console.WriteLine("       " + (ex.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim());
        }
    }

    static int SummarizeAndWrite(string reportPath)
    {
        int pass = _outcomes.Count(x => x.Passed);
        int fail = _outcomes.Count - pass;
        var sb = new StringBuilder();
        sb.AppendLine("ReviewSessionCheck · AD659 第 21、22 项语音复查专项");
        sb.AppendLine($"time_utc={DateTime.UtcNow:O}");
        sb.AppendLine($"runtime={System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");
        sb.AppendLine($"process_id={Environment.ProcessId}");
        sb.AppendLine($"passed={pass}; failed={fail}; total={_outcomes.Count}");
        sb.AppendLine("---- cases ----");
        foreach (var o in _outcomes)
            sb.AppendLine($"[{(o.Passed ? "PASS" : "FAIL")}] {o.Id} | {o.Detail}");
        sb.AppendLine("---- end ----");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath))!);
        File.WriteAllText(reportPath, sb.ToString(), new UTF8Encoding(false));
        Console.WriteLine($"SUMMARY pass={pass} fail={fail} total={_outcomes.Count}");
        Console.WriteLine($"REPORT {Path.GetFullPath(reportPath)}");
        return fail == 0 ? 0 : 1;
    }

    static string ExePath => Assembly.GetExecutingAssembly().Location;
}
