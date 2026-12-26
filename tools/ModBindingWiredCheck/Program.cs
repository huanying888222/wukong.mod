using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace WkAccess.A11y;

/// <summary>
/// 第 42 项专项回放。直接链接正式的新策略/闸门/事实/播报与真实 XInputPoller；外部游戏事件、
/// 原生动作体、时间、读屏只由工具内替身模拟。不启动游戏、不读真实手柄、不发键、不出声。
/// </summary>
public static partial class Program
{
    const int ExitOk = 0, ExitRegression = 3, ExitToolError = 4;
    internal static string _root = "", _reportRoot = "";
    static string _runDir = "";
    static bool _wired;
    static readonly List<CaseResult> _allResults = new();
    static CaseResult? _current;
    static int _checksThisCase;

    sealed class CaseDef
    {
        public string Id = "", Title = "";
        public Action Run = () => { };
        public bool WiredOnly;
    }

    sealed class CaseResult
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
        public string Code { get; }
        public CheckFailure(string code, string message) : base($"{code} {message}") { Code = code; }
    }

    static void Check(bool ok, string code, string message)
    {
        _checksThisCase++;
        if (!ok) throw new CheckFailure(code, message);
    }

    static void Eq<T>(T actual, T expected, string code, string message)
        => Check(EqualityComparer<T>.Default.Equals(actual, expected), code, $"{message}；实际={actual}，期望={expected}");

    static void Note(string text) => StanceReplay.Note(text);

    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        string? only = null;
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--root": _root = Path.GetFullPath(args[++i]); break;
                    case "--report-root": _reportRoot = Path.GetFullPath(args[++i]); break;
                    case "--case": only = args[++i]; break;
                    case "--list": break;
                    case "--bindings": break;
                    default: throw new ArgumentException("未知参数或缺少值: " + args[i]);
                }
            }
            if (_root.Length == 0) _root = FindModRoot();
            if (_reportRoot.Length == 0) _reportRoot = Path.Combine(_root, "..", "tools", "StanceGestureCheck", "reports");
            Directory.CreateDirectory(_reportRoot);
            _runDir = Path.Combine(_reportRoot, "run-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(_runDir);
            Directory.CreateDirectory(Path.Combine(_runDir, "cases"));

            _wired = DetectWiring();
            Notes($"root={_root}", $"wired={_wired.ToString().ToLowerInvariant()}", $"baseline_commit=no-git", $"runDir={_runDir}");
            var before = VerifyInputs();
            File.WriteAllText(Path.Combine(_runDir, "source-before.txt"), before, new UTF8Encoding(false));
            if (!before.StartsWith("OK", StringComparison.Ordinal))
            {
                Console.Error.WriteLine("源码指纹不符：" + before);
                return ExitToolError;
            }

            var cases = args.Contains("--stance") ? AllCases() : BindingOnlyCases();
            if (!_wired) cases = cases.Where(c => !c.WiredOnly).ToList();
            if (args.Contains("--list"))
            {
                foreach (var c in cases) Console.WriteLine($"{c.Id}\t{(c.WiredOnly ? "wired" : "core")}\t{c.Title}");
                return ExitOk;
            }
            if (only != null)
            {
                var hit = cases.FirstOrDefault(c => c.Id == only);
                if (hit == null) { Console.Error.WriteLine("无此用例: " + only); return ExitToolError; }
                if (hit.WiredOnly && !_wired) { Console.Error.WriteLine("该用例需完整接线镜像: " + only); return ExitToolError; }
                cases = new List<CaseDef> { hit };
            }

            RunCaseSet(cases);
            var after = VerifyInputs();
            File.WriteAllText(Path.Combine(_runDir, "source-after.txt"), after, new UTF8Encoding(false));
            bool sourceMismatch = !after.StartsWith("OK", StringComparison.Ordinal);
            bool errors = _allResults.Any(r => r.Status == "ERROR") || sourceMismatch;
            bool fails = _allResults.Any(r => r.Status == "FAIL");
            int exit = errors ? ExitToolError : fails ? ExitRegression : ExitOk;
            WriteSummary(exit, sourceMismatch);
            Console.WriteLine($"ModBindingWiredCheck: {(_wired ? "完整接线入口" : "主副本核心回放")}；用例 {_allResults.Count}；通过 {_allResults.Count(r => r.Status == "PASS")}；失败 {_allResults.Count(r => r.Status == "FAIL")}；工具错误 {_allResults.Count(r => r.Status == "ERROR") + (sourceMismatch ? 1 : 0)}；检查 {_allResults.Sum(r => r.Checks)}；exit={exit}");
            Console.WriteLine("报告: " + _runDir);
            return exit;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("StanceGestureCheck 工具异常: " + ex.GetType().Name + ": " + ex.Message);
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

    static void Notes(params string[] lines)
    {
        File.AppendAllLines(Path.Combine(_runDir, "run.log"), lines.Select(l => DateTime.Now.ToString("HH:mm:ss.fff") + " " + l), new UTF8Encoding(false));
    }

    static void RunCaseSet(List<CaseDef> cases)
    {
        Notes("case-count=" + cases.Count);
        foreach (var def in cases)
        {
            var r = new CaseResult { Id = def.Id, Title = def.Title, Kind = def.WiredOnly ? "wired" : "core" };
            _current = r;
            _checksThisCase = 0;
            var sw = Stopwatch.StartNew();
            ResetHarness();
            try
            {
                def.Run();
                r.Status = "PASS";
            }
            catch (CheckFailure ex)
            {
                r.Status = "FAIL";
                r.FailureCode = ex.Code;
                r.Message = ex.Message;
            }
            catch (Exception ex)
            {
                r.Status = "ERROR";
                r.Message = ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace;
            }
            finally
            {
                try { Teardown(); } catch (Exception ex) { r.Message = (r.Message ?? "") + "\nTEARDOWN:" + ex.Message; if (r.Status == "PASS") r.Status = "ERROR"; }
                sw.Stop();
                r.Ms = sw.ElapsedMilliseconds;
                r.Checks = _checksThisCase;
                _allResults.Add(r);
                string outcome = r.Status == "PASS" ? "PASS" : r.Status == "FAIL" ? "FAIL " + r.Message : "ERROR " + r.Message;
                Console.WriteLine($"{r.Status} {r.Id} checks={r.Checks} {r.Title}" + (r.Status == "PASS" ? "" : " :: " + r.Message));
                var sb = new StringBuilder();
                sb.AppendLine($"id={r.Id}"); sb.AppendLine($"title={r.Title}"); sb.AppendLine($"kind={r.Kind}"); sb.AppendLine($"status={r.Status}");
                sb.AppendLine($"checks={r.Checks}"); sb.AppendLine($"ms={r.Ms}");
                if (r.Message != null) sb.AppendLine("message=" + r.Message);
                sb.AppendLine("--- trace: <fake-ms>|<event> ---"); sb.AppendLine(StanceReplay.Dump());
                sb.AppendLine("--- speech ---");
                foreach (var s in Sim.Speech) sb.AppendLine($"{s.Interrupt}\t{s.Text}");
                sb.AppendLine("--- native original requests ---");
                sb.AppendLine(string.Join(" | ", NativeGame.Requests));
                sb.AppendLine("--- native original body entries ---");
                sb.AppendLine(string.Join(" | ", NativeGame.RawOriginalEntries));
                sb.AppendLine("--- warning log ---");
                foreach (var w in A11yLog.Warnings) sb.AppendLine(w);
                File.WriteAllText(Path.Combine(_runDir, "cases", r.Id + ".txt"), sb.ToString(), new UTF8Encoding(false));
            }
        }
    }

    static void WriteSummary(int exit, bool sourceMismatch)
    {
        var resultsObj = new
        {
            tool = "ModBindingWiredCheck",
            exit,
            wired = _wired,
            root = _root,
            caseCount = _allResults.Count,
            passed = _allResults.Count(r => r.Status == "PASS"),
            failed = _allResults.Count(r => r.Status == "FAIL"),
            toolErrors = _allResults.Count(r => r.Status == "ERROR") + (sourceMismatch ? 1 : 0),
            checks = _allResults.Sum(r => r.Checks),
            sourceMismatch,
            results = _allResults,
        };
        var opt = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        File.WriteAllText(Path.Combine(_runDir, "results.json"), JsonSerializer.Serialize(resultsObj, opt), new UTF8Encoding(false));
        var sb = new StringBuilder();
        sb.AppendLine("StanceGestureCheck 第42项 棍式成功播报与手柄三连按专项");
        sb.AppendLine($"运行目录: {_runDir}");
        sb.AppendLine($"接线检测: {(_wired ? "完整接线（实际 XInputPoller 入口已编译）" : "主副本核心（公共入口未接线，只驱动正式策略/闸门/事实/出口）")}");
        sb.AppendLine($"退出码: {exit}（0全部通过，3行为断言失败，4工具/构建/源码指纹失败）");
        sb.AppendLine($"用例: 总数={_allResults.Count} 通过={_allResults.Count(r => r.Status == "PASS")} 失败={_allResults.Count(r => r.Status == "FAIL")} 工具错误={_allResults.Count(r => r.Status == "ERROR") + (sourceMismatch ? 1 : 0)}");
        sb.AppendLine($"断言检查: {_allResults.Sum(r => r.Checks)}");
        if (sourceMismatch) sb.AppendLine("源码指纹: 前后不符");
        sb.AppendLine();
        foreach (var r in _allResults) sb.AppendLine($"{r.Status,-5} {r.Id,-5} {r.Kind,-5} checks={r.Checks,-3} {r.Title}" + (r.Status == "PASS" ? "" : " :: " + r.Message));
        File.WriteAllText(Path.Combine(_runDir, "summary.txt"), sb.ToString(), new UTF8Encoding(false));
    }

    static string Sha(string file)
    {
        using var h = SHA256.Create();
        return Convert.ToHexString(h.ComputeHash(File.ReadAllBytes(file)));
    }

    /// <summary>编译期生成了 25 个生产输入指纹（含 XInputPoller 接线后的实际源）；运行前后必须都一致。</summary>
    static string VerifyInputs()
    {
        var bad = new List<string>();
        foreach (var kv in Inputs)
        {
            string p = Path.Combine(_root, kv.Key.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(p)) { bad.Add("缺失 " + kv.Key); continue; }
            string got = Sha(p);
            if (!string.Equals(got, kv.Value, StringComparison.OrdinalIgnoreCase)) bad.Add($"不符 {kv.Key} 期望={kv.Value} 实际={got}");
        }
        var sb = new StringBuilder();
        sb.AppendLine((bad.Count == 0 ? "OK" : "FAIL") + $" inputs={Inputs.Count}");
        foreach (var kv in Inputs.OrderBy(k => k.Key, StringComparer.Ordinal)) sb.AppendLine(kv.Value.ToLowerInvariant() + "  " + kv.Key);
        foreach (var b in bad) sb.AppendLine(b);
        return sb.ToString();
    }

    /// <summary>完整接线镜像的 XInputPoller 有本项专用的上下文资格快照方法；主副本原件没有。
    /// 用同一份真实源的编译结果识别，主副本/镜像自动分流。</summary>
    static bool DetectWiring()
    {
        try
        {
            return typeof(XInputPoller).GetMethod("StanceGestureEligible", BindingFlags.Static | BindingFlags.NonPublic) != null
                && typeof(XInputPoller).GetMethod("NoteDirectionDownProbe", BindingFlags.Static | BindingFlags.NonPublic) == null;
        }
        catch { }
        return false;
    }
}
