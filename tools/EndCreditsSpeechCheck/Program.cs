using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using WkAccess.A11y;
using WkAccess.BM.UI;
using WkAccess.A11y.EndCreditsProbe;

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
        new() { Id = 201, Group = 1, Title = "默认关闭/打开开关/非片尾页/同页重复构造/首拍数据就绪，开场只一次，Apply两遍不叠加" },
        new() { Id = 202, Group = 1, Title = "数据晚到：首拍不开口，补齐数据后启动一次，后续不重播开场" },
        new() { Id = 203, Group = 1, Title = "正式目录生成：多段多行、连续同名不去重、空标题跳过、年份前置、标题去装饰短横" },
        new() { Id = 204, Group = 1, Title = "空表/空段：不播开场、注销任务并重置状态" },
        new() { Id = 205, Group = 2, Title = "直连排队模式逐行：开场Tolk打断一次，每行经EndCredits路由直连Marked，末行后正常收尾" },
        new() { Id = 206, Group = 2, Title = "直连忙与Tolk估计忙：索引不动不偷行，转空闲后每拍最多送一行" },
        new() { Id = 207, Group = 3, Title = "无直连节奏：首句估时、799/800边界、每行Tolk interrupt=false、末行完成后收尾" },
        new() { Id = 208, Group = 3, Title = "播放中切换直连能力：不双送、不重头念、顺序与通道按当下能力连续推进" },
        new() { Id = 209, Group = 4, Title = "播放中隐藏/跳过：撤末句、记主动打断、Silence、注销任务与状态复位；重开新场首行正常" },
        new() { Id = 210, Group = 4, Title = "播放中关开关：立即收工；重新打开并进新页可再次启动" },
        new() { Id = 211, Group = 4, MigratedOnly = true, Title = "卸载先断输出：DeInit退订事件后旧Tick不再产生新路由送达，随后Stop清理" },
        new() { Id = 212, Group = 4, Title = "停止不得清空整个被动队列：无关消息保留并在放行后正常送达" },
        new() { Id = 213, Group = 5, MigratedOnly = true, Title = "提取Init两遍/DeInit两遍与Apply两遍：不重复订阅、每行只提交一次" },
        new() { Id = 214, Group = 6, Title = "Apply两遍后Stop两遍：退订自身且旁听保留，迟到页面构造不注册、不开场；重新Apply可恢复" },
        new() { Id = 215, Group = 6, Title = "215订正：末句已念完后再Stop，同文旁听与前后邻居一条不删并按原顺序送达" },
        new() { Id = 216, Group = 2, Title = "直连1717开口前失败：当前行由Tolk补播，下一拍按当前能力继续不重排" },
        new() { Id = 217, Group = 4, Title = "设置菜单静音：开场与行均挡下，解静音不补旧行，后续新行仍正常" },
        new() { Id = 218, Group = 4, Title = "击败横幅占用与释放：占用的行等待，页面24收起后按原顺序补播" },
        new() { Id = 219, Group = 4, Title = "主动按键打断直连当前行：旧行不强补，后续新行继续" },
        new() { Id = 220, Group = 6, Title = "214补充：有页面但数据未就绪与播放中Stop都注销任务，连续Stop不重复清理" },
        new() { Id = 221, Group = 6, Title = "214补充：Stop→Apply→新场前后放行旧页面/旧帧回调，新场索引、任务与开场不受影响" },
        new() { Id = 222, Group = 6, Title = "214补充：连续进入两个不同片尾页，旧帧回调不推进新场，新场只启动一次" },
        new() { Id = 223, Group = 6, Title = "215补充：真实Tick发布的本场行仍在队列且前后有同文，Stop只根凭据移除本行" },
        new() { Id = 224, Group = 6, Title = "215补充：本场行正在直连朗读时Stop，不得按同文误删待播旁听消息" },
        new() { Id = 225, Group = 6, Title = "215补充：无直连备用逐行不产生撤回项；随后同文旁听排队并在Stop后保留" },
        new() { Id = 226, Group = 6, Title = "215补充：入队前静音未进队列的本场行，Stop不得删掉后来排队的同文旁听" },
        new() { Id = 227, Group = 6, Title = "215补充：同场连续同文用不同凭据，跨场旧凭据不删新行；先撤再出队与先出队再撤均安全" },
        new() { Id = 228, Group = 6, Title = "215补充：开场后尚未逐行时Stop，不撤队列里的同文旁听" },
        new() { Id = 229, Group = 6, Title = "215补充：直连1717临时降级后，另一来源同文仍照常送达且Stop不误删" },
        new() { Id = 230, Group = 6, Title = "切换备用后关闭片尾，只撤回自己的直连待播行" },
        new() { Id = 231, Group = 6, Title = "横幅期间切换备用再关闭，放行后没有片尾旧句" },
        new() { Id = 232, Group = 6, Title = "切换备用后继续播放，先等自己上一行出队再按原节拍续播" },
        new() { Id = 233, Group = 6, Title = "只有其他来源排队时，片尾备用行仍按时送达" },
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
            bool hasEnum = Enum.GetNames(typeof(SpeechSource)).Contains("EndCredits", StringComparer.Ordinal);
            bool hasEvent = typeof(EndCreditsAnnouncer).GetEvent("OnAnnounce", StaticAny) != null;
            bool hasWiring = ModMainEndCreditsSnippet.Available_EndCredits;
            if (_mode == RunMode.Baseline)
            {
                if (hasEnum || hasEvent || hasWiring)
                    throw new InvalidOperationException("baseline 模式要求修前源码：不能含 SpeechSource.EndCredits、EndCreditsAnnouncer.OnAnnounce 或本批 ModMain 接线。");
            }
            else if (!hasEnum || !hasEvent || !hasWiring)
            {
                throw new InvalidOperationException("migrated 模式要求源码含 SpeechSource.EndCredits、EndCreditsAnnouncer.OnAnnounce 和可提取的 ModMain 片尾接线。");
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
            "从 ModMain.cs 实际提取的片尾接线原文（仅用于核对）：\n\n" + ModMainEndCreditsSnippet.ExtractedText(),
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
            : new List<string> { "基线模式：修前源码没有 SpeechSource.EndCredits、EndCreditsAnnouncer.OnAnnounce 与本批 ModMain 接线，本段不适用；普通行为由场景对照验证。" };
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
        Console.WriteLine($"报告：{Path.Combine(_reportDir, "片尾演职表统一播报检查报告.txt")}");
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
            Console.WriteLine("输入：本用例只在迁移后源码上检查 EndCredits 新接线与重复初始化。");
            Console.WriteLine("预期：基线没有本批事件/接线，单列不适用。");
            Console.WriteLine("结果：不适用（基线没有本批接线）");
            return ExitOk;
        }
        try
        {
            ResetAll();
            switch (caseId)
            {
                case 201: Case201(); break;
                case 202: Case202(); break;
                case 203: Case203(); break;
                case 204: Case204(); break;
                case 205: Case205(); break;
                case 206: Case206(); break;
                case 207: Case207(); break;
                case 208: Case208(); break;
                case 209: Case209(); break;
                case 210: Case210(); break;
                case 211: Case211(); break;
                case 212: Case212(); break;
                case 213: Case213(); break;
                case 214: Case214(); break;
                case 215: Case215(); break;
                case 216: Case216(); break;
                case 217: Case217(); break;
                case 218: Case218(); break;
                case 219: Case219(); break;
                case 220: Case220(); break;
                case 221: Case221(); break;
                case 222: Case222(); break;
                case 223: Case223(); break;
                case 224: Case224(); break;
                case 225: Case225(); break;
                case 226: Case226(); break;
                case 227: Case227(); break;
                case 228: Case228(); break;
                case 229: Case229(); break;
                case 230: Case230(); break;
                case 231: Case231(); break;
                case 232: Case232(); break;
                case 233: Case233(); break;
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
        Sim.NvdaAvailable = false;
        Sim.DirectOn = false;
        Sim.DirectHandler = null;
        Sim.BeforeRelease = null;
        Sim.ReadDirect = null;
        Sim.ReadSuppressed = null;
        Sim.DisposeWatchdog = null;
        GSG.UIMgr = new UIManager();
        GSB1UIUtil.EndingStat = EEndingCreditsStat.Playing;
        GameFrameTick.ResetForTest();
        EndCreditsAnnouncer.SetEnabled(false);
        EndCreditsAnnouncer.Stop();
        RemoveTestObservers();
        _expectation = "";
        _expectationSet = false;
    }
}
