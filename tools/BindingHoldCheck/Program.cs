using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Features.Control;
using WkAccess.BM;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;
using UnrealEngine.InputCore;
using UnrealEngine.SlateCore;

namespace WkAccess.A11y;

/// <summary>AD659-06 学生3 持续转向与按住松开专项。只链接真实生产源；游戏对象、输入设备、时间、读屏、输出端全为内存替身。</summary>
public static partial class Program
{
    const int ExitOk = 0, ExitRegression = 3, ExitToolError = 4;
    internal static string _root = "", _reportRoot = "", _runDir = "";
    internal static bool _wired, _deliver = true, _echoSynthetic;
    internal static readonly List<string> Events = new(), MouseOut = new(), KeyOut = new();
    internal static MemoryBindingStore? Store;
    internal static readonly List<CaseResult> Results = new();
    static CaseResult? _cur;
    static int _checks;
    static CaseDef? _onlyDef;

    internal sealed class CaseDef
    {
        public string Id = "", Title = "";
        public Action Run = () => { };
        public bool WiredOnly;
    }

    public sealed class CaseResult
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string Kind { get; set; } = "core";
        public string Status { get; set; } = "PENDING";
        public int Checks { get; set; }
        public string? FailureCode { get; set; }
        public string? Message { get; set; }
        public long Ms { get; set; }
    }

    sealed class CheckFailure : Exception
    {
        internal string Code { get; }
        internal CheckFailure(string code, string message) : base($"{code} {message}") { Code = code; }
    }

    internal static void Check(bool ok, string code, string message)
    {
        _checks++;
        if (!ok) throw new CheckFailure(code, message);
    }

    internal static void Eq<T>(T actual, T expected, string code, string message)
        => Check(EqualityComparer<T>.Default.Equals(actual, expected), code, $"{message}；实际={actual}，期望={expected}");

    internal static void Note(string text) => Events.Add(DateTime.Now.ToString("HH:mm:ss.fff") + " " + text);

    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        try
        {
            string? only = null;
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--root": _root = Path.GetFullPath(args[++i]); break;
                    case "--report-root": _reportRoot = Path.GetFullPath(args[++i]); break;
                    case "--case": only = args[++i]; break;
                    case "--list": only = "__list__"; break;
                    default: throw new ArgumentException("未知参数: " + args[i]);
                }
            }
            if (_root.Length == 0) _root = FindModRoot();
            if (_reportRoot.Length == 0) _reportRoot = Path.Combine(_root, "..", "tools", "BindingHoldCheck", "reports");
            _wired = typeof(BindingPad).GetMethod("Install", BindingFlags.Static | BindingFlags.NonPublic) != null;
            Directory.CreateDirectory(_reportRoot);
            _runDir = Path.Combine(_reportRoot, "run-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(Path.Combine(_runDir, "cases"));
            var cases = AllCases();
            if (only == "__list__")
            {
                foreach (var c in cases.Where(c => _wired || !c.WiredOnly)) Console.WriteLine($"{c.Id}\t{(_wired ? "wire" : "main")}\t{c.Title}");
                return ExitOk;
            }
            var selected = cases.Where(c => _wired || !c.WiredOnly).ToList();
            if (!_wired) { /* 主副本只跑核心可独立驱动的用例；原始公共入口仍未接线。 */ }
            if (only != null)
            {
                var hit = AllCases().FirstOrDefault(c => c.Id == only);
                if (hit == null) { Console.Error.WriteLine("无此用例: " + only); return ExitToolError; }
                if (hit.WiredOnly && !_wired) { Console.Error.WriteLine("该用例需完整接线镜像: " + only); return ExitToolError; }
                selected = new List<CaseDef> { hit };
            }
            Note($"root={_root}"); Note($"mode={(_wired ? "full-wired-mirror" : "main-production-only")}");
            foreach (var def in selected) RunOne(def);
            int fails = Results.Count(r => r.Status == "FAIL");
            int errors = Results.Count(r => r.Status == "ERROR");
            int exit = errors != 0 ? ExitToolError : fails != 0 ? ExitRegression : ExitOk;
            WriteSummary(exit);
            Console.WriteLine($"BindingHoldCheck: {(_wired ? "完整接线镜像" : "主副本核心")}；用例 {Results.Count}；通过 {Results.Count(r => r.Status == "PASS")}；失败 {fails}；工具错误 {errors}；断言 {Results.Sum(r => r.Checks)}；exit={exit}");
            Console.WriteLine("报告: " + _runDir);
            return exit;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("BindingHoldCheck 工具异常: " + ex.GetType().Name + ": " + ex.Message);
            Console.Error.WriteLine(ex.StackTrace);
            return ExitToolError;
        }
    }

    static string FindModRoot()
    {
        var cur = new DirectoryInfo(AppContext.BaseDirectory);
        while (cur != null)
        {
            var candidate = Path.Combine(cur.FullName, "csharp", "WkAccess");
            if (Directory.Exists(candidate)) return candidate;
            cur = cur.Parent;
        }
        return "";
    }

    static void RunOne(CaseDef def)
    {
        var r = new CaseResult { Id = def.Id, Title = def.Title, Kind = def.WiredOnly ? "wired" : "core" };
        _cur = r; _checks = 0;
        var sw = Stopwatch.StartNew();
        try
        {
            def.Run();
            if (r.Status == "PENDING") r.Status = "PASS";
        }
        catch (CheckFailure ex) { r.Status = "FAIL"; r.FailureCode = ex.Code; r.Message = ex.Message; }
        catch (Exception ex) { r.Status = "ERROR"; r.Message = ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace; }
        finally
        {
            try { Teardown(); } catch (Exception ex) { r.Message = (r.Message ?? "") + "\nTEARDOWN:" + ex.Message; if (r.Status == "PASS" || r.Status == "PENDING") r.Status = "ERROR"; }
            sw.Stop(); r.Ms = sw.ElapsedMilliseconds; r.Checks = _checks; Results.Add(r);
            Console.WriteLine($"{r.Status} {r.Id} checks={r.Checks} {r.Title}" + (r.Status == "PASS" ? "" : " :: " + r.Message));
            var sb = new StringBuilder();
            sb.AppendLine("id=" + r.Id); sb.AppendLine("title=" + r.Title); sb.AppendLine("kind=" + r.Kind); sb.AppendLine("status=" + r.Status);
            sb.AppendLine("checks=" + r.Checks); sb.AppendLine("ms=" + r.Ms); if (r.Message != null) sb.AppendLine("message=" + r.Message); if (r.FailureCode != null) sb.AppendLine("failureCode=" + r.FailureCode);
            sb.AppendLine("--- events ---"); foreach (var e in Events) sb.AppendLine(e);
            sb.AppendLine("--- mouse output (fake) --- " + string.Join(" ", MouseOut));
            sb.AppendLine("--- keyboard output (fake) --- " + string.Join(" ", KeyOut));
            sb.AppendLine("--- info log ---"); foreach (var i in A11yLog.Infos) sb.AppendLine(i);
            sb.AppendLine("--- warnings ---"); foreach (var w in A11yLog.Warnings) sb.AppendLine(w);
            File.WriteAllText(Path.Combine(_runDir, "cases", r.Id + ".txt"), sb.ToString(), new UTF8Encoding(false));
        }
    }

    static void WriteSummary(int exit)
    {
        var obj = new { tool = "BindingHoldCheck", exit, wired = _wired, root = _root, caseCount = Results.Count,
            passed = Results.Count(r => r.Status == "PASS"), failed = Results.Count(r => r.Status == "FAIL"), toolErrors = Results.Count(r => r.Status == "ERROR"), checks = Results.Sum(r => r.Checks), results = Results };
        var opt = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        File.WriteAllText(Path.Combine(_runDir, "results.json"), JsonSerializer.Serialize(obj, opt), new UTF8Encoding(false));
        var sb = new StringBuilder();
        sb.AppendLine("BindingHoldCheck AD659-06 学生3 持续转向与按住松开专项");
        sb.AppendLine($"runDir={_runDir}"); sb.AppendLine($"root={_root}"); sb.AppendLine($"wired={_wired}");
        sb.AppendLine($"exit={exit}（0全通过，3行为断言失败，4工具/构建异常）");
        sb.AppendLine($"cases={Results.Count} passed={Results.Count(r => r.Status == "PASS")} failed={Results.Count(r => r.Status == "FAIL")} errors={Results.Count(r => r.Status == "ERROR")} checks={Results.Sum(r => r.Checks)}");
        foreach (var r in Results) sb.AppendLine($"{r.Status,-5} {r.Id,-4} {r.Kind,-5} checks={r.Checks,-3} {r.Title}" + (r.Status == "PASS" ? "" : " :: " + r.Message));
        File.WriteAllText(Path.Combine(_runDir, "summary.txt"), sb.ToString(), new UTF8Encoding(false));
    }
}
