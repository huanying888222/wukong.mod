using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace WkAccess.A11y;

public static partial class Program
{
    const int ExitOk = 0, ExitRegression = 3, ExitToolError = 4;
    static string _root = "", _reportRoot = "", _runDir = "";
    static readonly List<CaseResult> Results = new();
    static CaseResult? _current;
    static int _checks;
    sealed class CaseDef { internal string Id = "", Title = "", Kind = "main"; internal Action Run = () => { }; }
    sealed class CaseResult { public string Id { get; set; } = ""; public string Title { get; set; } = ""; public string Kind { get; set; } = ""; public string Status { get; set; } = ""; public int Checks { get; set; } public string? Message { get; set; } public long Ms { get; set; } }
    sealed class CheckFailure : Exception { internal string Code { get; } internal CheckFailure(string code, string message) : base(code + " " + message) { Code = code; } }
    static void Check(bool ok, string code, string message) { _checks++; if (!ok) throw new CheckFailure(code, message); }
    static void Eq<T>(T actual, T expected, string code, string message) => Check(EqualityComparer<T>.Default.Equals(actual, expected), code, $"{message}；实际={actual}，期望={expected}");

    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        string? only = null; bool list = false;
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--root": _root = Path.GetFullPath(args[++i]); break;
                    case "--report-root": _reportRoot = Path.GetFullPath(args[++i]); break;
                    case "--case": only = args[++i]; break;
                    case "--list": list = true; break;
                    default: throw new ArgumentException("未知参数: " + args[i]);
                }
            }
            if (_root.Length == 0) throw new ArgumentException("缺少 --root");
            if (_reportRoot.Length == 0) _reportRoot = Path.Combine(_root, "..", "..", "tools", "BindingNativeCheck", "reports");
            Directory.CreateDirectory(_reportRoot);
            _runDir = Path.Combine(_reportRoot, "run-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(Path.Combine(_runDir, "cases"));
            bool wired = DetectWiring();
            string before = Fingerprint();
            File.WriteAllText(Path.Combine(_runDir, "source-before.txt"), before, new UTF8Encoding(false));
            var cases = AllCases();
            if (only != null)
            {
                var hit = cases.FirstOrDefault(c => c.Id == only);
                if (hit == null) { Console.Error.WriteLine("无此用例: " + only); return ExitToolError; }
                cases = new List<CaseDef> { hit };
            }
            if (list) { foreach (var c in cases) Console.WriteLine(c.Id + "\t" + c.Kind + "\t" + c.Title); return ExitOk; }
            File.AppendAllText(Path.Combine(_runDir, "run.log"), $"root={_root}\nwired={wired}\n", new UTF8Encoding(false));
            Console.WriteLine($"BindingNativeCheck: mode={(wired ? "完整接线镜像（实际 XInputPoller）" : "主副本（正式核心/BindingNative/两闸门）")} cases={cases.Count}");
            foreach (var def in cases)
            {
                var r = new CaseResult { Id = def.Id, Title = def.Title, Kind = def.Kind };
                _current = r; _checks = 0;
                var sw = Stopwatch.StartNew();
                try
                {
                    ResetHarness();
                    def.Run();
                    r.Status = "PASS";
                }
                catch (CheckFailure ex) { r.Status = "FAIL"; r.Message = ex.Message; }
                catch (Exception ex) { r.Status = "ERROR"; r.Message = ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace; }
                finally
                {
                    try { Teardown(); } catch (Exception ex) { r.Message = (r.Message ?? "") + "\nTEARDOWN " + ex.Message; if (r.Status == "PASS") r.Status = "ERROR"; }
                    sw.Stop(); r.Ms = sw.ElapsedMilliseconds; r.Checks = _checks; Results.Add(r);
                    string line = $"{(r.Status == "PASS" ? "PASS" : r.Status == "FAIL" ? "FAIL" : "ERROR")} {r.Id} checks={r.Checks} {r.Title}" + (r.Status == "PASS" ? "" : " :: " + r.Message);
                    Console.WriteLine(line);
                    var sb = new StringBuilder();
                    sb.AppendLine("id=" + r.Id); sb.AppendLine("title=" + r.Title); sb.AppendLine("mode=" + r.Kind); sb.AppendLine("status=" + r.Status); sb.AppendLine("checks=" + r.Checks); sb.AppendLine("ms=" + r.Ms);
                    if (r.Message != null) sb.AppendLine("message=" + r.Message);
                    sb.AppendLine("--- trace ---"); sb.AppendLine(StanceReplay.Dump());
                    sb.AppendLine("--- speech ---"); foreach (var sp in Sim.Speech) sb.AppendLine(sp.Interrupt + "\t" + sp.Text);
                    sb.AppendLine("--- native original entries ---"); sb.AppendLine(string.Join(" | ", NativeGame.RawOriginalEntries));
                    sb.AppendLine("--- native original requests ---"); sb.AppendLine(string.Join(" | ", NativeGame.Requests));
                    sb.AppendLine("--- cloud native entries ---"); sb.AppendLine(string.Join(" | ", NativeGame.RawCloudEntries));
                    sb.AppendLine("--- fake processor injections ---"); sb.AppendLine(string.Join(" | ", Processor.Injections.Select(i => i.Action + "/" + i.Trigger)));
                    sb.AppendLine("--- fake processor callbacks ---"); sb.AppendLine(string.Join(" | ", Processor.CallbackReached.Select(i => i.Action + "/" + i.Trigger)));
                    sb.AppendLine("--- warning log ---"); foreach (var w in A11yLog.Warnings) sb.AppendLine(w);
                    sb.AppendLine("--- info log ---"); foreach (var inf in A11yLog.Infos) sb.AppendLine(inf);
                    File.WriteAllText(Path.Combine(_runDir, "cases", r.Id + ".txt"), sb.ToString(), new UTF8Encoding(false));
                }
            }
            string after = Fingerprint();
            File.WriteAllText(Path.Combine(_runDir, "source-after.txt"), after, new UTF8Encoding(false));
            bool mismatch = before != after;
            bool errors = Results.Any(r => r.Status == "ERROR") || mismatch;
            bool fails = Results.Any(r => r.Status == "FAIL");
            int exit = errors ? ExitToolError : fails ? ExitRegression : ExitOk;
            var summary = new { tool = "BindingNativeCheck", exit, wired, root = _root, caseCount = Results.Count, passed = Results.Count(r => r.Status == "PASS"), failed = Results.Count(r => r.Status == "FAIL"), toolErrors = Results.Count(r => r.Status == "ERROR") + (mismatch ? 1 : 0), checks = Results.Sum(r => r.Checks), results = Results };
            File.WriteAllText(Path.Combine(_runDir, "results.json"), JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), new UTF8Encoding(false));
            var s = new StringBuilder();
            s.AppendLine("BindingNativeCheck AD659-06 学生5 切棍与筋斗云原生改键专项"); s.AppendLine("运行目录: " + _runDir); s.AppendLine("模式: " + (wired ? "完整接线镜像" : "主副本")); s.AppendLine("退出码: " + exit);
            foreach (var r in Results) s.AppendLine($"{r.Status} {r.Id} {r.Kind} checks={r.Checks} {r.Title}" + (r.Status == "PASS" ? "" : " :: " + r.Message));
            s.AppendLine($"用例 总数={Results.Count} 通过={Results.Count(r => r.Status == "PASS")} 失败={Results.Count(r => r.Status == "FAIL")} 工具错误={Results.Count(r => r.Status == "ERROR") + (mismatch ? 1 : 0)} 检查={Results.Sum(r => r.Checks)}");
            File.WriteAllText(Path.Combine(_runDir, "summary.txt"), s.ToString(), new UTF8Encoding(false));
            Console.WriteLine($"BindingNativeCheck: 用例 {Results.Count}；通过 {Results.Count(r => r.Status == "PASS")}；失败 {Results.Count(r => r.Status == "FAIL")}；工具错误 {Results.Count(r => r.Status == "ERROR") + (mismatch ? 1 : 0)}；检查 {Results.Sum(r => r.Checks)}；exit={exit}");
            Console.WriteLine("报告: " + _runDir); return exit;
        }
        catch (Exception ex) { Console.Error.WriteLine("BindingNativeCheck 工具异常: " + ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace); return ExitToolError; }
    }

    static string Fingerprint()
    {
        var files = new[] { "A11yMod/BindingNative.cs", "A11yMod/Patches/StanceGestureGate.cs", "A11yMod/Patches/CloudMoveGate.cs" };
        var sb = new StringBuilder();
        foreach (var f in files)
        {
            string p = Path.Combine(_root, f.Replace('/', Path.DirectorySeparatorChar));
            using var h = SHA256.Create(); string hash = File.Exists(p) ? Convert.ToHexString(h.ComputeHash(File.ReadAllBytes(p))) : "MISSING";
            sb.AppendLine(hash + "  " + f);
        }
        return sb.ToString();
    }
    static bool DetectWiring()
    {
        try { return File.ReadAllText(Path.Combine(_root, "A11yMod", "BindingInput.cs")).Contains("BindingNative.TryRun(", StringComparison.Ordinal); }
        catch { return false; }
    }
}
