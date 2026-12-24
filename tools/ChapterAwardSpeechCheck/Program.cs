using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using WkAccess.A11y;
using WkAccess.BM.UI;
using WkAccess.A11y.ChapterAwardProbe;

namespace WkAccess.A11y;

public static partial class Program
{
    const int ExitOk = 0;
    const int ExitRegression = 3;
    const int ExitToolError = 4;

    enum RunMode { Baseline, Migrated }

    sealed class CaseDef
    {
        public int Id { get; init; }
        public int Group { get; init; }
        public string Title { get; init; } = "";
        public bool MigratedOnly { get; init; }
        public bool Applicable => !MigratedOnly || _mode == RunMode.Migrated;
    }

    sealed class CaseRun
    {
        public CaseDef Def { get; init; } = new();
        public int ExitCode { get; set; }
        public string StdOut { get; set; } = "";
        public string StdErr { get; set; } = "";
        public string CommandError { get; set; } = "";
        public long ElapsedMs { get; set; }
    }

    static readonly CaseDef[] Cases =
    {
        new() { Id = 101, Group = 1, Title = "摘要延迟1.5秒后读最终值；1.5秒前不提前；重复激活和Poll不启第二场" },
        new() { Id = 102, Group = 2, Title = "延时期间关闭并立即重开：旧任务不落到新页，新任务只播新摘要" },
        new() { Id = 103, Group = 2, Title = "延时期间翻到奖励/结束页、切别页、页码异常：按原规则放弃或继续" },
        new() { Id = 104, Group = 2, Title = "空内容不发布；章节、等级数据优先、经验与灵光点/灵蕴格式" },
        new() { Id = 105, Group = 3, Title = "直连关闭奖励格立即播报：空名、空品质、全品质、A A、A B A、非第3页" },
        new() { Id = 106, Group = 4, Title = "Y键完整详情：名称、品质、数量、描述与空名保护" },
        new() { Id = 107, Group = 3, Title = "第3页摘要占用：挂起一次，真实OnIdle补一次，重复通知不重复" },
        new() { Id = 108, Group = 3, Title = "第3页挂起后玩家先翻格：立即读新焦点，OnIdle不补旧件" },
        new() { Id = 109, Group = 3, Title = "第3页挂起后离开、被盖或卸载：OnIdle不得补错页" },
        new() { Id = 110, Group = 5, Title = "第4页结束提示每场一次；重开下一场可再读；第3页不误触" },
        new() { Id = 111, Group = 5, Title = "共享OnIdle一次唤醒ChapterAward与BossRush两方，旁听保留" },
        new() { Id = 112, Group = 6, Title = "无直连摘要只走Tolk一次interrupt=true" },
        new() { Id = 113, Group = 6, Title = "NVDA直连可用摘要Marked一次，Tolk零，路由来源ChapterAward" },
        new() { Id = 114, Group = 6, Title = "直连1717失败补当前摘要并保持后续排队句顺序" },
        new() { Id = 115, Group = 6, Title = "设置菜单静音不补念，解静音后新场新句正常" },
        new() { Id = 116, Group = 6, Title = "击败横幅占用与页面24收起释放，摘要按原路径放闸补一次" },
        new() { Id = 117, Group = 6, Title = "主动按键打断旧摘要不强补，后续新句照常" },
        new() { Id = 118, Group = 7, MigratedOnly = true, Title = "提取Init两遍/DeInit两遍：不重复订阅、旁听保留、来源ChapterAward、奖励格仍立即" },
        new() { Id = 119, Group = 8, Title = "keep-alive隐藏恢复与Poll：不重复起场，新场可再读" },
    };

    static RunMode _mode;
    static string _root = "";
    static string _reportRoot = "";
    static string _reportDir = "";
    static string _expectation = "";
    static bool _expectationSet;
    static bool _sourceOnly;
    const BindingFlags StaticAny = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        try
        {
            int? caseId = ParseArgs(args);
            bool hasEnum = Enum.GetNames(typeof(SpeechSource)).Contains("ChapterAward", StringComparer.Ordinal);
            bool hasWiring = ModMainChapterSnippet.Available_ChapterAward;
            if (_mode == RunMode.Baseline)
            {
                if (hasEnum || hasWiring)
                    throw new InvalidOperationException("baseline 模式要求修前源码：不能含 SpeechSource.ChapterAward 或本批 ModMain 接线。");
            }
            else if (!hasEnum || !hasWiring)
            {
                throw new InvalidOperationException("migrated 模式要求源码含 SpeechSource.ChapterAward 和可提取的 ModMain 通关结算接线。");
            }
            if (_sourceOnly)
            {
                if (_mode != RunMode.Migrated) throw new ArgumentException("--source-only 只用于 migrated 模式。");
                Console.WriteLine("模式：Migrated（仅源码检查）");
                Console.WriteLine("正式源码根：" + _root);
                var checks = CheckFormalSources(_root);
                foreach (var line in checks) Console.WriteLine(line);
                bool ok = checks.All(l => !l.StartsWith("失败", StringComparison.Ordinal));
                return ok ? ExitOk : ExitRegression;
            }
            if (caseId.HasValue) return RunCase(caseId.Value);
            return RunAll();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("工具错误：" + ex.GetType().Name + ": " + ex.Message);
            return ExitToolError;
        }
    }

    static int? ParseArgs(string[] args)
    {
        int? caseId = null;
        _root = FindRepoRoot();
        _mode = RunMode.Migrated;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--root" && i + 1 < args.Length) _root = Path.GetFullPath(args[++i]);
            else if (args[i] == "--report-root" && i + 1 < args.Length) _reportRoot = Path.GetFullPath(args[++i]);
            else if (args[i] == "--mode" && i + 1 < args.Length)
            {
                string mode = args[++i];
                if (!Enum.TryParse<RunMode>(mode, ignoreCase: true, out _mode)
                    || !string.Equals(_mode.ToString(), mode, StringComparison.OrdinalIgnoreCase)
                    || !Enum.IsDefined(_mode))
                    throw new ArgumentException("--mode 只能是 baseline 或 migrated。");
            }
            else if (args[i] == "--source-only") _sourceOnly = true;
            else if (args[i] == "--case")
            {
                if (caseId.HasValue || i + 1 >= args.Length || !int.TryParse(args[++i], out int id))
                    throw new ArgumentException("--case 只能指定一次，后面需要一个用例编号。");
                caseId = id;
            }
            else throw new ArgumentException($"无法识别的参数或缺少参数值：{args[i]}");
        }
        return caseId;
    }

    static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "csharp", "WkAccess", "ModMain.cs"))) return dir.FullName;
            dir = dir.Parent;
        }
        return Directory.GetCurrentDirectory();
    }

    static int RunAll()
    {
        var reportBase = string.IsNullOrWhiteSpace(_reportRoot)
            ? Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(Program).Assembly.Location)!, "..", "..", "..", "reports"))
            : _reportRoot;
        _reportDir = Path.Combine(reportBase, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_reportDir);

        Console.WriteLine($"模式：{_mode}");
        Console.WriteLine($"正式源码根：{_root}");
        Console.WriteLine($"报告目录：{_reportDir}");
        File.WriteAllText(Path.Combine(_reportDir, "git-state.txt"), CaptureGitState(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(_reportDir, "modmain-extracted.txt"),
            "从 ModMain.cs 实际提取的通关结算与共享空闲接线原文（仅用于核对）：\n\n" + ModMainChapterSnippet.ExtractedText(),
            new UTF8Encoding(false));

        var runs = new List<CaseRun>();
        foreach (var def in Cases)
        {
            var run = RunChild(def);
            runs.Add(run);
            File.WriteAllText(Path.Combine(_reportDir, $"case-{def.Id}.txt"), run.StdOut + run.StdErr, new UTF8Encoding(false));
            PrintRun(run);
        }

        var sourceChecks = _mode == RunMode.Migrated
            ? CheckFormalSources(_root)
            : new List<string> { "基线模式：修前源码没有 SpeechSource.ChapterAward 与本批 ModMain 接线，本段不适用；普通行为由场景对照验证。" };
        bool sourceOk = sourceChecks.All(l => !l.StartsWith("失败", StringComparison.Ordinal));

        var normal = runs.Where(r => r.Def.Applicable).ToList();
        int normalPass = normal.Count(r => r.ExitCode == ExitOk);
        bool toolError = runs.Any(r => r.ExitCode == ExitToolError || r.CommandError.Length > 0);
        bool hardFail = normal.Any(r => r.ExitCode != ExitOk) || !sourceOk;
        int exitCode = toolError ? ExitToolError : hardFail ? ExitRegression : ExitOk;

        WriteReport(runs, sourceChecks, normalPass, normal.Count, exitCode);
        Console.WriteLine();
        Console.WriteLine($"普通检查点用例：{normalPass}/{normal.Count} 通过（适用 {normal.Select(r => r.Def.Group).Distinct().Count()}/{Cases.Select(c => c.Group).Distinct().Count()} 组）");
        Console.WriteLine($"接线/源码检查：{(_mode == RunMode.Baseline ? "不适用（基线）" : (sourceOk ? "通过" : "失败"))}");
        Console.WriteLine($"综合退出码：{exitCode}");
        Console.WriteLine($"报告：{Path.Combine(_reportDir, "通关结算统一播报检查报告.txt")}");
        return exitCode;
    }

    static CaseRun RunChild(CaseDef def)
    {
        var sw = Stopwatch.StartNew();
        var self = Assembly.GetExecutingAssembly().Location;
        var psi = new ProcessStartInfo
        {
            FileName = Environment.ProcessPath ?? "dotnet",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        if (string.Equals(Path.GetFileNameWithoutExtension(psi.FileName), "dotnet", StringComparison.OrdinalIgnoreCase))
            psi.ArgumentList.Add(self);
        foreach (var arg in new[] { "--case", def.Id.ToString(), "--mode", _mode.ToString().ToLowerInvariant(), "--root", _root })
            psi.ArgumentList.Add(arg);

        var run = new CaseRun { Def = def };
        try
        {
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("无法启动场景子进程。");
            var so = p.StandardOutput.ReadToEndAsync();
            var se = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(180000))
            {
                try { p.Kill(entireProcessTree: true); } catch { }
                run.ExitCode = ExitToolError;
                run.CommandError = "用例进程超时。";
            }
            else run.ExitCode = p.ExitCode;
            run.StdOut = so.GetAwaiter().GetResult();
            run.StdErr = se.GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            run.ExitCode = ExitToolError;
            run.CommandError = ex.GetType().Name + ": " + ex.Message;
        }
        run.ElapsedMs = sw.ElapsedMilliseconds;
        return run;
    }

    static int RunCase(int caseId)
    {
        var def = Cases.FirstOrDefault(c => c.Id == caseId);
        if (def == null) { Console.Error.WriteLine("未知用例：" + caseId); return ExitToolError; }
        Console.WriteLine($"用例 {def.Id}（检查点 {def.Group}）：{def.Title}");
        if (def.MigratedOnly && _mode == RunMode.Baseline)
        {
            Console.WriteLine("输入：本用例只在迁移后源码上检查 ChapterAward 新接线与重复初始化。");
            Console.WriteLine("预期：基线没有本批事件/接线，单列不适用。");
            Console.WriteLine("结果：不适用（基线没有本批接线）");
            return ExitOk;
        }
        try
        {
            ResetAll();
            switch (caseId)
            {
                case 101: Case101(); break;
                case 102: Case102(); break;
                case 103: Case103(); break;
                case 104: Case104(); break;
                case 105: Case105(); break;
                case 106: Case106(); break;
                case 107: Case107(); break;
                case 108: Case108(); break;
                case 109: Case109(); break;
                case 110: Case110(); break;
                case 111: Case111(); break;
                case 112: Case112(); break;
                case 113: Case113(); break;
                case 114: Case114(); break;
                case 115: Case115(); break;
                case 116: Case116(); break;
                case 117: Case117(); break;
                case 118: Case118(); break;
                case 119: Case119(); break;
                default: throw new CaseFailure("没有为用例配置执行脚本。");
            }
            Need(Of("error").Count == 0, "替身或回调报告了错误");
            if (!_expectationSet) throw new InvalidOperationException("缺少用例预期");
            PrintCaseReport();
            Console.WriteLine("结果：通过");
            return ExitOk;
        }
        catch (CaseFailure e)
        {
            Console.WriteLine("结果：失败 - " + e.Message);
            PrintCaseReport();
            return ExitRegression;
        }
        catch (Exception e)
        {
            Console.WriteLine("执行错误：" + e.GetType().Name + ": " + e.Message);
            PrintCaseReport();
            return ExitToolError;
        }
        finally
        {
            CleanupCase();
        }
    }

    static void ResetAll()
    {
        Sim.ResetAll();
        FThreading.ResetForTest();
        A11yTolk.ResetForTest();
        Sim.NvdaAvailable = false;
        Sim.DirectOn = false;
        Sim.DirectHandler = null;
        Sim.BeforeRelease = null;
        Sim.ReadDirect = null;
        Sim.ReadSuppressed = null;
        Sim.DisposeWatchdog = null;
        GSG.UIMgr = new UIManager();
        GSG.GamePlayer = null;
        GameState.IsInGame = false;
        BossRushSettlementAnnouncer.ResetForTest();
        ChapterAwardAnnouncer.Stop();
        RemoveTestObservers();
        _expectation = "";
        _expectationSet = false;
    }
}