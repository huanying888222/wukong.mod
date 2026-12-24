using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using WkAccess.A11y;
using WkAccess.BM.Battle;
using WkAccess.BM.Navigation;
using WkAccess.A11y.CombatTrackerProbe;

namespace WkAccess.A11y;

public static partial class Program
{
    const int ExitOk = 0;
    const int ExitKnownIssue = 2;
    const int ExitRegression = 3;
    const int ExitToolError = 4;

    enum RunMode { Baseline, Migrated }

    sealed class CaseDef
    {
        public int Id { get; init; }
        public int Group { get; init; }
        public string Title { get; init; } = "";
        public bool MigratedOnly { get; init; }
        public bool KnownIssue { get; init; }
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
        new() { Id = 301, Group = 1, Title = "开关/CG/未进游戏/战斗闸/玩家无效/无Boss/目标销毁/脱战再进：扫描与清场边界" },
        new() { Id = 302, Group = 2, Title = "目标选择：Boss优先、同档最近、暗条标志、环境单位、小妖/玩家条、尸体与交战前提" },
        new() { Id = 303, Group = 2, Title = "近期命中：4500ms保持、1200ms多目标伤害、过期回Boss、销毁与换目标、小怪不得绕过Boss前提" },
        new() { Id = 304, Group = 3, Title = "高差提示：厘米换算米，略低/等于/高于3米与正上方/正下方文案" },
        new() { Id = 305, Group = 3, Title = "模拟每3秒游戏线程投递、2000ms补扫边界、名称/血量/水平距离/方位与计数" },
        new() { Id = 306, Group = 4, Title = "六种忙/闸原因跳过该拍：导航菜单、输入页、静音、读屏忙、估计忙、被动忙；下一拍只报新位置" },
        new() { Id = 307, Group = 4, Title = "提交之后的真实通道：横幅占用/释放、直连1717回退与主动打断不强补" },
        new() { Id = 308, Group = 4, Title = "Stop前已投递Poll停止后不执行输出；重新启用后新Poll只播一次" },
        new() { Id = 309, Group = 5, MigratedOnly = true, Title = "提取Init两遍/DeInit两遍、旁听保留与重复订阅防重" },
        new() { Id = 310, Group = 6, Title = "旧表投递后Stop并新表启动：旧任务零扫描零播报，新表一次扫描一次提交" },
        new() { Id = 311, Group = 4, Title = "计数与收工：扫描/播报/命中计数、NotifyUnitKilled、死亡换目标、脱战清零" },
        new() { Id = 312, Group = 5, Title = "直连交付与路由来源：战斗追踪来源固定、直连Marked一次、无直连Tolk回退" },
        new() { Id = 313, Group = 4, Title = "主动按键打断不强补，下一拍直连1717当前句改走Tolk" },
        new() { Id = 314, Group = 6, Title = "310补充：捕获旧定时器回调本身，新表建立后旧回调零投递；重复TryInit不叠表" },
        new() { Id = 315, Group = 6, Title = "310补充：不停表只关开关再开，关前投递任务失效；多次切换与重复初始化不叠加" },
        new() { Id = 316, Group = 6, Title = "310补充：投递前与执行前分别撤销身份；正常直连只提交一次并核对计数与路由" },
    };

    static RunMode _mode;
    static string _root = "";
    static string _reportRoot = "";
    static string _reportDir = "";
    static string _expectation = "";
    static bool _expectationSet;
    static bool _sourceOnly;

    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        try
        {
            int? caseId = ParseArgs(args);
            bool hasEnum = Enum.GetNames(typeof(SpeechSource)).Contains("CombatTracker", StringComparer.Ordinal);
            bool hasEvent = typeof(CombatTracker).GetEvent("OnAnnounce", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) != null;
            bool hasWiring = ModMainCombatTrackerSnippet.Available_CombatTracker;
            if (_mode == RunMode.Baseline)
            {
                if (hasEnum || hasEvent || hasWiring)
                    throw new InvalidOperationException("baseline 模式要求修前源码：不能含 SpeechSource.CombatTracker、CombatTracker.OnAnnounce 或本批 ModMain 接线。");
            }
            else if (!hasEnum || !hasEvent || !hasWiring)
            {
                throw new InvalidOperationException("migrated 模式要求源码含 SpeechSource.CombatTracker、CombatTracker.OnAnnounce 和可提取的 ModMain 战斗追踪接线。");
            }
            if (_sourceOnly)
            {
                if (_mode != RunMode.Migrated) throw new ArgumentException("--source-only 只用于 migrated 模式。");
                Console.WriteLine("模式：Migrated（仅源码检查）");
                Console.WriteLine("正式源码根：" + _root);
                var checks = CheckFormalSources(_root);
                foreach (var line in checks) Console.WriteLine(line);
                return checks.All(l => !l.StartsWith("失败", StringComparison.Ordinal)) ? ExitOk : ExitRegression;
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
            else if (args[i] == "--source-only") _sourceOnly = true;
            else if (args[i] == "--mode" && i + 1 < args.Length)
            {
                string mode = args[++i];
                if (!Enum.TryParse<RunMode>(mode, ignoreCase: true, out _mode)
                    || !string.Equals(_mode.ToString(), mode, StringComparison.OrdinalIgnoreCase)
                    || !Enum.IsDefined(_mode))
                    throw new ArgumentException("--mode 只能是 baseline 或 migrated。");
            }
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
            "从 ModMain.cs 实际提取的战斗追踪接线原文（仅用于核对）：\n\n" + ModMainCombatTrackerSnippet.ExtractedText(),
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
            : new List<string> { "基线模式：修前源码没有 SpeechSource.CombatTracker、CombatTracker.OnAnnounce 与本批 ModMain 接线，本段不适用；普通行为由场景对照验证。" };
        bool sourceOk = sourceChecks.All(l => !l.StartsWith("失败", StringComparison.Ordinal));
        var normal = runs.Where(r => r.Def.Applicable && !r.Def.KnownIssue).ToList();
        var known = runs.Where(r => r.Def.KnownIssue).ToList();
        int normalPass = normal.Count(r => r.ExitCode == ExitOk);
        int knownRepro = known.Count(r => r.ExitCode == ExitKnownIssue);
        bool toolError = runs.Any(r => r.ExitCode == ExitToolError || r.CommandError.Length > 0);
        bool hardFail = normal.Any(r => r.ExitCode != ExitOk)
                        || known.Any(r => r.ExitCode != ExitKnownIssue)
                        || !sourceOk;
        int exitCode = toolError ? ExitToolError
                     : hardFail ? ExitRegression
                     : known.Any() ? ExitKnownIssue
                     : ExitOk;
        WriteReport(runs, sourceChecks, normalPass, normal.Count, knownRepro, known.Count, exitCode);
        Console.WriteLine();
        Console.WriteLine($"普通检查点用例：{normalPass}/{normal.Count} 通过（适用 {normal.Select(r => r.Def.Group).Distinct().Count()}/{Cases.Select(c => c.Group).Distinct().Count()} 组）");
        if (known.Any()) Console.WriteLine($"已登记旧现象：{knownRepro}/{known.Count} 精确复现（单列）");
        Console.WriteLine($"接线/源码检查：{(_mode == RunMode.Baseline ? "不适用（基线）" : (sourceOk ? "通过" : "失败"))}");
        Console.WriteLine($"综合退出码：{exitCode}" + (exitCode == ExitKnownIssue ? "（仅因已登记旧现象精确复现，所有正常用例通过）" : ""));
        Console.WriteLine($"报告：{Path.Combine(_reportDir, "战斗追踪统一播报检查报告.txt")}");
        return exitCode;
    }

    static CaseRun RunChild(CaseDef def)
    {
        var sw = Stopwatch.StartNew();
        var self = Assembly.GetExecutingAssembly().Location;
        var psi = new ProcessStartInfo
        {
            FileName = Environment.ProcessPath ?? "dotnet",
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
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
            Console.WriteLine("输入：本用例只在迁移后源码上检查 CombatTracker 新接线与重复初始化。");
            Console.WriteLine("预期：基线没有本批事件/接线，单列不适用。");
            Console.WriteLine("结果：不适用（基线没有本批接线）");
            return ExitOk;
        }
        try
        {
            ResetAll();
            switch (caseId)
            {
                case 301: Case301(); break;
                case 302: Case302(); break;
                case 303: Case303(); break;
                case 304: Case304(); break;
                case 305: Case305(); break;
                case 306: Case306(); break;
                case 307: Case307(); break;
                case 308: Case308(); break;
                case 309: Case309(); break;
                case 310: Case310(); break;
                case 311: Case311(); break;
                case 312: Case312(); break;
                case 313: Case313(); break;
                case 314: Case314(); break;
                case 315: Case315(); break;
                case 316: Case316(); break;
                default: throw new CaseFailure("没有为用例配置执行脚本。");
            }
            Need(Of("error").Count == 0, "替身或回调报告了错误");
            if (!_expectationSet) throw new InvalidOperationException("缺少用例预期");
            PrintCaseReport();
            if (def.KnownIssue)
            {
                Console.WriteLine("结果：已复现登记待裁定现象（退出2单列，不计普通通过）");
                return ExitKnownIssue;
            }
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
        finally { CleanupCase(); }
    }

    static void ResetAll()
    {
        Sim.ResetAll();
        FThreading.ResetForTest();
        A11yTolk.ResetForTest();
        WkUtils.ControlledPawn = null;
        GameState.IsInGame = false;
        CombatGate.IsActive = false;
        NavMenu.CurrentMode = NavMenu.Mode.Idle;
        EnvironmentScanSpeaker.IsInputBlocked = false;
        WorldEntityScanner.ResetForTest();
        EnvironmentScanner.ResetForTest();
        CombatTracker.Stop();
        CombatTracker.SetCgMuted(false);
        RemoveCombatObservers();
        _expectation = "";
        _expectationSet = false;
    }
}
