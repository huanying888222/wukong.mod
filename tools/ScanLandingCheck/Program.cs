using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WkAccess.ScanLandingCheck;

public sealed class CheckContext
{
    public string Id = "";
    public string Title = "";
    public int Checks;
    public readonly List<string> Failures = new();
    public readonly List<string> Observations = new();
    public void Check(string name, bool ok, string detail = "")
    {
        Checks++;
        if (!ok) Failures.Add(name + (detail.Length > 0 ? "：" + detail : ""));
    }
    public void Eq<T>(string name, T actual, T expected)
        => Check(name, EqualityComparer<T>.Default.Equals(actual, expected), $"实际={actual} 预期={expected}");
    public void Near(string name, float actual, float expected, float tolerance)
        => Check(name, Math.Abs(actual - expected) <= tolerance, $"实际={actual:F2} 预期={expected:F2}±{tolerance:F2}");
    public void Obs(string note) => Observations.Add(note);
}

public sealed class CaseDef
{
    public string Id = "";
    public string Title = "";
    public bool WiredOnly;
    public Func<CheckContext, Task> Body = _ => Task.CompletedTask;
}

public static partial class Program
{
    static readonly List<CaseDef> Cases = new();
    static string _repo = "", _modRoot = "", _reportRoot = "", _mode = "";

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        List<string> selected = new();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--repo" when i + 1 < args.Length: _repo = Path.GetFullPath(args[++i]); break;
                case "--mod-root" when i + 1 < args.Length: _modRoot = Path.GetFullPath(args[++i]); break;
                case "--report-root" when i + 1 < args.Length: _reportRoot = Path.GetFullPath(args[++i]); break;
                case "--mode" when i + 1 < args.Length: _mode = args[++i]; break;
                case "--case" when i + 1 < args.Length: selected.Add(args[++i]); break;
                case "--list": selected.Add("--list"); break;
                default: Console.Error.WriteLine("Unknown argument: " + args[i]); return 4;
            }
        }
        if (_mode != "wired" && _mode != "core") { Console.Error.WriteLine("--mode core|wired required"); return 4; }
        if (_modRoot == "" || _repo == "") { Console.Error.WriteLine("--repo and --mod-root required"); return 4; }
        DefineCases();
        if (selected.Contains("--list"))
        {
            foreach (var c in Cases) Console.WriteLine(c.Id + "\t" + c.Title);
            return 0;
        }
        List<CaseDef> run;
        if (selected.Count == 0) run = Cases.Where(c => _mode == "wired" || !c.WiredOnly).ToList();
        else
        {
            run = new();
            foreach (var id in selected)
            {
                var def = Cases.FirstOrDefault(c => c.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
                if (def == null) { Console.Error.WriteLine("Unknown case " + id); return 4; }
                if (_mode == "core" && def.WiredOnly) { Console.Error.WriteLine("Wired-only case in core mode: " + id); return 4; }
                if (!run.Contains(def)) run.Add(def);
            }
        }

        DateTimeOffset started = DateTimeOffset.Now;
        var sw = Stopwatch.StartNew();
        var results = new List<object>();
        int totalChecks = 0, failedCases = 0;
        foreach (var def in run)
        {
            var c = new CheckContext { Id = def.Id, Title = def.Title };
            Exception? toolError = null;
            try { await def.Body(c); }
            catch (Exception ex) { toolError = ex; c.Check("用例未抛异常", false, ex.GetType().Name + ": " + ex.Message); }
            totalChecks += c.Checks;
            if (c.Failures.Count > 0) failedCases++;
            string status = c.Failures.Count == 0 ? "PASS" : "FAIL";
            Console.WriteLine($"{c.Id} [{status}] checks={c.Checks} {c.Title}" + (c.Failures.Count > 0 ? " | " + string.Join(" ; ", c.Failures) : ""));
            results.Add(new
            {
                id = c.Id, title = c.Title, status, checks = c.Checks,
                failures = c.Failures, observations = c.Observations,
                exception = toolError?.ToString()
            });
        }
        int exit = failedCases == 0 ? 0 : 3;
        string runId = "run-" + started.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..8];
        string outDir = Path.Combine(_reportRoot, runId);
        Directory.CreateDirectory(outDir);
        var files = new Dictionary<string,string>();
        foreach (var rel in new[] { "BM/Navigation/TeleportHelper.cs", "BM/Navigation/TeleportHelper.Scan.cs", "BM/Navigation/ScanLandingGeometry.cs",
                     "BM/Navigation/ScanTeleportIdentity.cs", "BM/Navigation/ScanTeleportLanding.cs", "BM/Navigation/ScanTeleport.cs",
                     "BM/Navigation/NavMenu.ScanTeleport.cs", "BM/Navigation/NavMenu.cs", "BM/Navigation/NavMenu.Teleport.cs", "BM/Navigation/InteractLanding.cs" })
        {
            string p = Path.Combine(_modRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(p)) files[rel] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))).ToLowerInvariant();
        }
        var report = new
        {
            tool = "ScanLandingCheck", mode = _mode, wired = _mode == "wired", runId,
            startedAt = started.ToString("o"), finishedAt = DateTimeOffset.Now.ToString("o"),
            elapsedMs = sw.ElapsedMilliseconds, repo = _repo, modRoot = _modRoot,
            cases = results, caseCount = run.Count, passedCases = run.Count - failedCases, failedCases, totalChecks,
            sourceSha256 = files, exitCode = exit,
            note = "Offline replay only. Engine traces, game data components, preloader tasks, clipboard-free speech, clock are stubs."
        };
        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        File.WriteAllText(Path.Combine(outDir, "report.json"), json, new UTF8Encoding(false));
        var summary = new StringBuilder();
        summary.AppendLine($"mode={_mode} cases={run.Count} passed={run.Count - failedCases} failed={failedCases} checks={totalChecks} exit={exit}");
        foreach (var c in results)
        {
            var s = JsonSerializer.Serialize(c);
            summary.AppendLine(s);
        }
        File.WriteAllText(Path.Combine(outDir, "summary.txt"), summary.ToString(), new UTF8Encoding(false));
        Console.WriteLine($"RESULT mode={_mode} cases={run.Count} passed={run.Count - failedCases} failed={failedCases} checks={totalChecks} exit={exit}");
        Console.WriteLine("REPORT=" + Path.Combine(outDir, "report.json"));
        return exit;
    }

    static void DefineCases()
    {
        Cases.Clear();
#if WIRED
        DefineWiredCases();
#endif
        DefineCoreCases();
    }
}
