using System.Text.Encodings.Web;
using System.Text.Json;

namespace CraftFocusCheck;

public sealed class AssertionRecord
{
    public string Label { get; set; } = "";
    public string Expected { get; set; } = "";
    public string Actual { get; set; } = "";
    public bool Pass { get; set; }
}

public sealed class CheckList
{
    public readonly List<AssertionRecord> Checks = new();
    public string Input { get; set; } = "";
    public string Expected { get; set; } = "";
    public string Actual { get; set; } = "";

    public void Same(string label, string? expected, string? actual)
    {
        Checks.Add(new AssertionRecord
        {
            Label = label,
            Expected = expected ?? "<null>",
            Actual = actual ?? "<null>",
            Pass = string.Equals(expected, actual, StringComparison.Ordinal),
        });
    }

    public void True(string label, bool condition, string? detail = null)
    {
        Checks.Add(new AssertionRecord
        {
            Label = label,
            Expected = "true",
            Actual = (condition ? "true" : "false") + (detail == null ? "" : "；" + detail),
            Pass = condition,
        });
    }

    public void Seq(string label, IEnumerable<string> expected, IEnumerable<string> actual)
    {
        var e = expected.ToList();
        var a = actual.ToList();
        Checks.Add(new AssertionRecord
        {
            Label = label,
            Expected = "[" + string.Join(" | ", e) + "]",
            Actual = "[" + string.Join(" | ", a) + "]",
            Pass = e.SequenceEqual(a, StringComparer.Ordinal),
        });
    }
}

public sealed class TestCase
{
    public string Id { get; init; } = "";
    public string Group { get; init; } = "";
    public string Title { get; init; } = "";
    public Action<CheckList, string> Body { get; init; } = (_, _) => { };
}

public sealed class CaseResult
{
    public string Id { get; set; } = "";
    public string Group { get; set; } = "";
    public string Title { get; set; } = "";
    public string Input { get; set; } = "";
    public string Expected { get; set; } = "";
    public string Actual { get; set; } = "";
    public bool Pass { get; set; }
    public List<AssertionRecord> Checks { get; set; } = new();
    public string? Error { get; set; }
}

public sealed class Report
{
    public string Tool { get; set; } = "CraftFocusCheck";
    public string Timestamp { get; set; } = "";
    public int Executed { get; set; }
    public int Passed { get; set; }
    public int Failed { get; set; }
    public List<CaseResult> Cases { get; set; } = new();
}

internal static class Program
{
    static int Main(string[] args)
    {
        string? output = null;
        string repo = "";
        var filter = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--repo" && i + 1 < args.Length) repo = args[++i];
                else if (args[i] == "--out" && i + 1 < args.Length) output = args[++i];
                else if (args[i] == "--case" && i + 1 < args.Length)
                    foreach (var id in args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        filter.Add(id);
                else throw new ArgumentException("未知参数: " + args[i]);
            }
            if (string.IsNullOrWhiteSpace(repo)) repo = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".."));
            repo = Path.GetFullPath(repo);
            var all = new List<TestCase>();
            all.AddRange(TransformCases.Create());
            all.AddRange(EquipCases.Create());
            all.AddRange(WeaponCases.Create());
            all.AddRange(WiringCases.Create());
            all.AddRange(TeacherCases.Create());
            all.AddRange(ShopCases.Create());
            var ids = all.Select(c => c.Id).ToList();
            if (ids.Distinct(StringComparer.OrdinalIgnoreCase).Count() != ids.Count) throw new InvalidOperationException("用例编号重复");
            if (filter.Count > 0 && filter.Any(id => !ids.Contains(id, StringComparer.OrdinalIgnoreCase)))
                throw new ArgumentException("包含未知场景");
            var selected = filter.Count == 0 ? all : all.Where(c => filter.Contains(c.Id)).ToList();
            var report = new Report
            {
                Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                Executed = selected.Count,
            };
            foreach (var test in selected)
            {
                var checklist = new CheckList();
                CaseResult result;
                try
                {
                    test.Body(checklist, repo);
                    bool passed = checklist.Checks.Count > 0 && checklist.Checks.All(c => c.Pass);
                    result = new CaseResult
                    {
                        Id = test.Id,
                        Group = test.Group,
                        Title = test.Title,
                        Input = checklist.Input,
                        Expected = checklist.Expected,
                        Actual = checklist.Actual,
                        Pass = passed,
                        Checks = checklist.Checks,
                    };
                }
                catch (Exception ex)
                {
                    result = new CaseResult
                    {
                        Id = test.Id,
                        Group = test.Group,
                        Title = test.Title,
                        Input = checklist.Input,
                        Expected = checklist.Expected,
                        Actual = checklist.Actual,
                        Pass = false,
                        Checks = checklist.Checks,
                        Error = ex.GetType().Name + ": " + ex.Message,
                    };
                }
                report.Cases.Add(result);
                Console.WriteLine($"[{result.Id}] {(result.Pass ? "通过" : "失败")} {result.Title}");
                if (!result.Pass)
                {
                    if (result.Error != null) Console.WriteLine("  异常: " + result.Error);
                    foreach (var check in result.Checks.Where(c => !c.Pass))
                    {
                        Console.WriteLine($"  断言: {check.Label}");
                        Console.WriteLine($"    期望: {check.Expected}");
                        Console.WriteLine($"    实际: {check.Actual}");
                    }
                }
                else if (result.Expected.Length + result.Actual.Length > 0)
                {
                    Console.WriteLine("  期望: " + result.Expected);
                    Console.WriteLine("  实际: " + result.Actual);
                }
            }
            report.Passed = report.Cases.Count(c => c.Pass);
            report.Failed = report.Executed - report.Passed;
            if (output != null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
                var options = new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                };
                File.WriteAllText(output, JsonSerializer.Serialize(report, options), new System.Text.UTF8Encoding(false));
            }
            Console.WriteLine($"CraftFocusCheck：执行 {report.Executed}，通过 {report.Passed}，失败 {report.Failed}");
            if (output != null) Console.WriteLine("报告：" + Path.GetFullPath(output));
            return report.Failed == 0 ? 0 : 3;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("工具失败: " + ex.GetType().Name + ": " + ex.Message);
            return 4;
        }
    }
}
