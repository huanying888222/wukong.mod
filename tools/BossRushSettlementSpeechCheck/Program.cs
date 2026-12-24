using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using WkAccess.A11y;
using WkAccess.BM.UI;
using WkAccess.A11y.BossRushProbe;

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
        new() { Id = 401, Group = 1, Title = "摘要：复战/连战/失败/超时/新纪录/禁制/占位字段，一场只念一次且不早念" },
        new() { Id = 402, Group = 2, Title = "奖励格焦点：A A不重念、A B A保留、翻页再回、摘要先补、全部经统一被动入口" },
        new() { Id = 403, Group = 3, Title = "Y键详情：奖励阶段完整详情、数据页整页、其他阶段摘要" },
        new() { Id = 404, Group = 4, Title = "数据页等摘要：直连忙转空闲、无直连估时上下限、OnIdle与一次性延时同时到、两次空闲不重复" },
        new() { Id = 405, Group = 1, Title = "数据页文本：15项数据/百分比/法术法宝化身技；helper缺失时控件回退；占位值过滤" },
        new() { Id = 406, Group = 4, Title = "事件模式无定时器；备用模式500ms首延迟、200ms间隔、连续缺页3次退出；Poll不双读" },
        new() { Id = 407, Group = 4, Title = "共享OnIdle同时唤醒页53与页92各一次，旁听保留，重复空闲不重复" },
        new() { Id = 408, Group = 4, Title = "快速离页重开与旧场延时任务：不串页、每场只播该播内容" },
        new() { Id = 409, Group = 5, MigratedOnly = true, Title = "提取Init两遍/DeInit两遍：不重复订阅、旁听保留、摘要/奖励/数据页来源均BossRushSettlement" },
        new() { Id = 410, Group = 6, Title = "现状对照：奖励格并非独立立即通道；直连时排摘要后，无直连时Tolk打断" },
        new() { Id = 411, Group = 4, Title = "静音与击败横幅占用：静音不补、解静音新场正常；横幅暂存与放闸" },
        new() { Id = 412, Group = 5, Title = "顶层页判断与外部Poll兜底：页53/92切换更新，活动期间不双读" },
        new() { Id = 413, Group = 4, Title = "执行正式补丁挂载逻辑，五个回调齐全和逐个缺失时分别验证事件与轮询" },
        new() { Id = 414, Group = 4, Title = "摘要被按键打断不补，下一次奖励直连失败按序回退" },
        new() { Id = 415, Group = 4, Title = "摘要和奖励入队后打开菜单，模拟连续焦点即时反馈，关菜单不补旧句" },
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
            bool hasEnum = Enum.GetNames(typeof(SpeechSource)).Contains("BossRushSettlement", StringComparer.Ordinal);
            bool hasWiring = ModMainBossRushSnippet.Available_BossRush;
            if (_mode == RunMode.Baseline)
            {
                if (hasEnum || hasWiring)
                    throw new InvalidOperationException("baseline 模式要求修前源码：不能含 SpeechSource.BossRushSettlement 或本批 ModMain 接线。");
            }
            else if (!hasEnum || !hasWiring)
            {
                throw new InvalidOperationException("migrated 模式要求源码含 SpeechSource.BossRushSettlement 和可提取的 ModMain Boss 结算接线。");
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
            "从 ModMain.cs 实际提取的 Boss 挑战结算与共享空闲接线原文（仅用于核对）：\n\n" + ModMainBossRushSnippet.ExtractedText(),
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
            : new List<string> { "基线模式：修前源码没有 SpeechSource.BossRushSettlement 与本批 ModMain 接线，本段不适用；普通行为由场景对照验证。" };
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
        Console.WriteLine($"报告：{Path.Combine(_reportDir, "Boss挑战结算统一播报检查报告.txt")}");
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
            Console.WriteLine("输入：本用例只在迁移后源码上检查 Boss 挑战结算新接线与重复初始化。");
            Console.WriteLine("预期：基线没有本批接线，单列不适用。");
            Console.WriteLine("结果：不适用（基线没有本批接线）");
            return ExitOk;
        }
        try
        {
            ResetAll();
            switch (caseId)
            {
                case 401: Case401(); break;
                case 402: Case402(); break;
                case 403: Case403(); break;
                case 404: Case404(); break;
                case 405: Case405(); break;
                case 406: Case406(); break;
                case 407: Case407(); break;
                case 408: Case408(); break;
                case 409: Case409(); break;
                case 410: Case410(); break;
                case 411: Case411(); break;
                case 412: Case412(); break;
                case 413: Case413(); break;
                case 414: Case414(); break;
                case 415: Case415(); break;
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
        finally { CleanupCase(); }
    }

    static void ResetAll()
    {
        Sim.ResetAll();
        FThreading.ResetForTest();
        A11yTolk.ResetForTest();
        Sim.NvdaAvailable = false;
        Sim.DirectOn = false;
        Sim.DirectHandler = null;
        GSG.UIMgr = new UIManager();
        GSG.GSPageOP = new GSPageOP();
        GameDBRuntime.ResetForTest();
        BossRushSettlementAnnouncer.Stop();
        BossRushSettlementAnnouncer.SetEventHooks(false);
        ChapterAwardAnnouncer.Stop();
        RemoveTestObservers();
        _expectation = "";
        _expectationSet = false;
    }
}
