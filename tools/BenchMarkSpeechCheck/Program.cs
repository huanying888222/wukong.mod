using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using WkAccess.A11y;

namespace WkAccess.A11y;

public static partial class Program
{
    const int ExitOk = 0;
    const int ExitRegression = 3;
    const int ExitToolError = 4;

    enum RunMode
    {
        Baseline,
        Migrated,
    }

    sealed class CaseDef
    {
        public int Id { get; init; }
        public int Group { get; init; }
        public string Title { get; init; } = "";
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
        new() { Id = 1, Group = 1, Title = "占位页超过 20 秒反复 Poll 零提交；填入真数据后只交一次，500/300/1000ms 节奏正确" },
        new() { Id = 2, Group = 1, Title = "空标题不读；填入真标题后整段只提交一次" },
        new() { Id = 3, Group = 1, Title = "空平均帧率不读；填入真值后整段只提交一次" },
        new() { Id = 4, Group = 1, Title = "真实标题配真实 24 帧不误拦；重复激活和反复 Poll 不重播" },
        new() { Id = 5, Group = 2, Title = "最小样例整句逐字比对，空格和句号一致" },
        new() { Id = 6, Group = 2, Title = "完整样例：顺序、兜底标题、提示、画质 0/15、系统 0/6、空行与占位行、嵌套控件" },
        new() { Id = 7, Group = 3, Title = "未填好就关页，随后进入有效页只读真正结果，零迟报" },
        new() { Id = 8, Group = 3, Title = "未填好就切走，栈顶同步更换，零迟报" },
        new() { Id = 9, Group = 3, Title = "已读后同页不重读；明确关页重入，同值结果可再读一次" },
        new() { Id = 10, Group = 3, Title = "没有激活通知、页已在栈顶时，Poll 可以补读" },
        new() { Id = 11, Group = 3, Title = "根控件缺失或失效不报，恢复后正常读" },
        new() { Id = 12, Group = 3, Title = "普通关页不清被动队列，已提交结果仍能送达" },
        new() { Id = 13, Group = 4, Title = "NVDA 直连可用：只直连一次，不重复走 Tolk" },
        new() { Id = 14, Group = 4, Title = "Direct 不可用：Tolk 只接一次" },
        new() { Id = 15, Group = 4, Title = "直连开口前返回 1717：当前结果与后续无关消息按顺序回退，不丢不重" },
        new() { Id = 16, Group = 4, Title = "玩家主动打断在念结果不补读，下一条正常" },
        new() { Id = 17, Group = 5, Title = "真实 BannerHold 占用时结果和无关被动都不抢话，正常放行后顺序各一次" },
        new() { Id = 18, Group = 5, Title = "BannerHold 占用时模拟模块卸载，释放旧回调后旧结果不得被唤醒" },
        new() { Id = 19, Group = 6, Title = "提交时已静音：事件发布但被拦，不补念；同页不重读，新一轮可播" },
        new() { Id = 20, Group = 6, Title = "结果在直连队列等待时静音，BannerHold 正常放行也丢弃；解静音不补念" },
        new() { Id = 21, Group = 7, Title = "无横幅：被动结果在念时连续三个菜单焦点即时进入主动通道，结果仍受控在飞" },
        new() { Id = 22, Group = 8, Title = "同一轮接线执行两遍：旧版记录额外播报，新版只留一份模块处理函数；观察订阅保留" },
        new() { Id = 23, Group = 8, Title = "BeginStop 后释放旧队列：结果零送达" },
        new() { Id = 24, Group = 8, Title = "已投递的 Tolk 回调在停止后执行：旧内容零出声" },
        new() { Id = 25, Group = 8, Title = "新进程新会话：重新初始化后仍可正常播报" },
        new() { Id = 26, Group = 9, Title = "时间已过 500ms 但下个检查机会前关页，不补念" },
        new() { Id = 27, Group = 9, Title = "同一程序集连续三次卸载重接，页面已打开且没有激活通知" },
        new() { Id = 28, Group = 9, Title = "重复启动、旁听保留、旧页面委托延迟到新轮" },
        new() { Id = 29, Group = 9, Title = "旧直连卡住，新轮开口后旧失败返回，不能清新状态或降级" },
        new() { Id = 30, Group = 9, Title = "已投递的旧备用与空闲通知在重启后执行，均失效" },
        new() { Id = 31, Group = 9, Title = "停止期全部拒绝，重启后九种来源各送达一次" },
        new() { Id = 32, Group = 9, Title = "旧横幅念完不得放开新横幅，旧队列不复活" },
        new() { Id = 33, Group = 9, Title = "仅重接结果页不影响其他来源和同轮队列" },
    };

    static RunMode _mode;
    static string _root = "";
    static string _reportDir = "";

    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        try
        {
            ParseArgs(args);
            if (_mode == RunMode.Migrated && !CanUseMigratedApi())
                throw new InvalidOperationException("migrated 模式要求 SpeechRouter 已登记 SpeechSource.BenchMarkResult。");
            if (args.Length >= 2 && args[0] == "--case" && int.TryParse(args[1], out int caseId))
                return RunCase(caseId);
            return RunAll();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("工具错误：" + ex.GetType().Name + ": " + ex.Message);
            return ExitToolError;
        }
    }

    static void ParseArgs(string[] args)
    {
        _root = FindRepoRoot();
        _mode = RunMode.Migrated;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--root" && i + 1 < args.Length) _root = Path.GetFullPath(args[++i]);
            else if (args[i] == "--mode" && i + 1 < args.Length)
            {
                if (!Enum.TryParse<RunMode>(args[++i], ignoreCase: true, out _mode))
                    throw new ArgumentException("--mode 只能是 baseline 或 migrated。");
            }
            else if (args[i] == "--case" && i + 1 < args.Length) i++;
        }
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
        _reportDir = Path.Combine(
            Path.GetDirectoryName(typeof(Program).Assembly.Location)!,
            "..", "..", "..", "reports",
            DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..8]);
        _reportDir = Path.GetFullPath(_reportDir);
        Directory.CreateDirectory(_reportDir);

        Console.WriteLine($"模式：{_mode}");
        Console.WriteLine($"正式源码根：{_root}");
        Console.WriteLine($"报告目录：{_reportDir}");
        File.WriteAllText(Path.Combine(_reportDir, "git-state.txt"), CaptureGitState(), new UTF8Encoding(false));

        var runs = new List<CaseRun>();
        foreach (var def in Cases)
        {
            if (_mode == RunMode.Baseline && def.Id > 25) continue;
            var run = RunChild(def);
            runs.Add(run);
            File.WriteAllText(Path.Combine(_reportDir, $"case-{def.Id:00}.txt"),
                              run.StdOut + run.StdErr, new UTF8Encoding(false));
            PrintRun(run);
        }

        var sourceChecks = _mode == RunMode.Migrated
            ? CheckFormalSources(_root)
            : new List<string> { "基线模式：旧版没有 SpeechSource.BenchMarkResult 和新接线，正式接线检查不适用。" };
        bool sourceOk = sourceChecks.All(l => !l.StartsWith("失败", StringComparison.Ordinal));

        WriteReport(runs, sourceChecks);
        Console.WriteLine();
        Console.WriteLine($"场景：{runs.Count(r => r.ExitCode == 0)}/{runs.Count} 通过");
        Console.WriteLine($"接线/源码检查：{(_mode == RunMode.Baseline ? "不适用（基线）" : (sourceOk ? "通过" : "失败"))}");
        Console.WriteLine($"报告：{Path.Combine(_reportDir, "性能测试结果页播报检查报告.txt")}");
        if (runs.Any(r => r.ExitCode == ExitToolError || r.CommandError.Length > 0)) return ExitToolError;
        return runs.All(r => r.ExitCode == 0) && sourceOk ? ExitOk : ExitRegression;
    }

    static string CaptureGitState()
    {
        var repo = Path.GetFullPath(Path.Combine(_root, "..", ".."));
        var sb = new StringBuilder();
        sb.AppendLine("仓库：" + repo);
        var gitDir = Path.Combine(repo, ".git");
        if (!Directory.Exists(gitDir) && !File.Exists(gitDir))
        {
            sb.AppendLine("这里不是独立 Git 仓库（通常是反向验证临时副本），跳过 git 状态采集。");
            return sb.ToString();
        }
        foreach (var (label, args) in new[]
                 {
                     ("分支", "rev-parse --abbrev-ref HEAD"),
                     ("HEAD", "rev-parse HEAD"),
                     ("status --short", "status --short"),
                     ("diff --stat", "diff --stat"),
                 })
        {
            sb.AppendLine("── " + label + " ──");
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "git",
                    WorkingDirectory = repo,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                };
                psi.ArgumentList.Add("--no-pager");
                psi.ArgumentList.Add("-c");
                psi.ArgumentList.Add("core.quotepath=false");
                foreach (var arg in args.Split(' ', StringSplitOptions.RemoveEmptyEntries)) psi.ArgumentList.Add(arg);
                using var p = Process.Start(psi) ?? throw new InvalidOperationException("git 未启动");
                var so = p.StandardOutput.ReadToEnd();
                var se = p.StandardError.ReadToEnd();
                p.WaitForExit(15000);
                sb.Append(so);
                if (se.Length > 0) sb.AppendLine("[stderr] " + se);
            }
            catch (Exception ex)
            {
                sb.AppendLine("无法取得：" + ex.GetType().Name + ": " + ex.Message);
            }
        }
        return sb.ToString();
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
            if (!p.WaitForExit(90000))
            {
                try { p.Kill(entireProcessTree: true); } catch { }
                run.ExitCode = ExitToolError;
                run.CommandError = "场景进程超时。";
            }
            else
            {
                run.ExitCode = p.ExitCode;
            }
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

    static void PrintRun(CaseRun run)
    {
        Console.WriteLine();
        Console.WriteLine($"==== 场景 {run.Def.Id}（第 {run.Def.Group} 组）{run.Def.Title} ====");
        if (run.CommandError.Length > 0) Console.WriteLine("无法执行：" + run.CommandError);
        Console.Write(run.StdOut);
        if (run.StdErr.Length > 0) Console.Write(run.StdErr);
        Console.WriteLine($"退出码：{run.ExitCode}，耗时：{run.ElapsedMs}ms");
    }

    static void WriteReport(List<CaseRun> runs, List<string> sourceChecks)
    {
        var sb = new StringBuilder();
        sb.AppendLine("性能测试结果页统一播报检查报告");
        sb.AppendLine("第五阶段第 2 项：" + (_mode == RunMode.Baseline ? "修改前行为基线" : "迁移后行为与新接线检查"));
        sb.AppendLine("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine("分支 / HEAD / 工作区状态：见同目录 git-state.txt。");
        sb.AppendLine("正式源码根：" + _root);
#if HISTORICAL_BENCH
        sb.AppendLine("历史快照直接编译原 BM 结果页、SpeechRouter、PassiveSpeech、BannerHold。");
#else
        sb.AppendLine("检查工具：tools\\BenchMarkSpeechCheck；直接编译正式 BenchMarkPage、BenchMarkAnnouncer、SpeechRouter、PassiveSpeech、BannerHold。");
#endif
        sb.AppendLine("正式源码 SHA-256：");
        foreach (var line in FormalSourceHashes(_root)) sb.AppendLine("  " + line);
        sb.AppendLine();
        sb.AppendLine("一、场景结果");
        foreach (var g in runs.GroupBy(r => r.Def.Group))
        {
            sb.AppendLine($"第 {g.Key} 组：");
            foreach (var r in g)
            {
                var mark = r.ExitCode == 0 ? "通过" : "失败";
                sb.AppendLine($"  场景 {r.Def.Id} [{mark}] {r.Def.Title}");
                if (r.ExitCode != 0)
                    sb.AppendLine("      " + r.StdOut.Split('\n').FirstOrDefault(line => line.StartsWith("结果：失败"))?.Trim());
                if (r.CommandError.Length > 0) sb.AppendLine("      执行错误：" + r.CommandError);
            }
        }
        sb.AppendLine();
        sb.AppendLine($"场景合计：{runs.Count(r => r.ExitCode == 0)}/{runs.Count} 通过");
        sb.AppendLine();
        sb.AppendLine("二、接线与源码检查");
        foreach (var line in sourceChecks) sb.AppendLine("  " + line);
        sb.AppendLine();
        sb.AppendLine("三、每个场景的事件和计数");
        foreach (var r in runs)
        {
            sb.AppendLine();
            sb.AppendLine($"场景 {r.Def.Id}：{r.Def.Title}");
            sb.AppendLine(r.StdOut);
            if (r.StdErr.Length > 0) sb.AppendLine("[stderr] " + r.StdErr);
        }
        File.WriteAllText(Path.Combine(_reportDir, "性能测试结果页播报检查报告.txt"),
                          sb.ToString(), new UTF8Encoding(false));
    }

    static IEnumerable<string> FormalSourceHashes(string root)
    {
        foreach (var rel in new[]
                 {
#if HISTORICAL_BENCH
                     "BM\\UI\\BenchMarkAnnouncer.cs",
#else
                     "BM\\UI\\BenchMarkPage.cs", "A11yMod\\BenchMarkAnnouncer.cs",
#endif
                     "A11y\\SpeechRouter.cs", "A11y\\PassiveSpeech.cs",
                     "A11y\\BannerHold.cs", "A11yMod\\SettingsMenu.cs", "ModMain.cs",
                     "BM\\SceneMonitor.cs", "BM\\SceneMonitor.Polling.cs",
                 })
        {
            var path = Path.Combine(root, rel);
            if (!File.Exists(path)) { yield return rel + " | 不存在"; continue; }
            using var sha = SHA256.Create();
            using var fs = File.OpenRead(path);
            yield return rel + " | " + Convert.ToHexString(sha.ComputeHash(fs)).ToLowerInvariant();
        }
    }

    static int RunCase(int caseId)
    {
        var def = Cases.FirstOrDefault(c => c.Id == caseId);
        if (def == null)
        {
            Console.Error.WriteLine("未知场景：" + caseId);
            return ExitToolError;
        }

        Console.WriteLine($"场景 {def.Id}：{def.Title}");
        try
        {
            ResetAll();
            switch (caseId)
            {
                case 1: Case1(); break;
                case 2: Case2(); break;
                case 3: Case3(); break;
                case 4: Case4(); break;
                case 5: Case5(); break;
                case 6: Case6(); break;
                case 7: Case7(); break;
                case 8: Case8(); break;
                case 9: Case9(); break;
                case 10: Case10(); break;
                case 11: Case11(); break;
                case 12: Case12(); break;
                case 13: Case13(); break;
                case 14: Case14(); break;
                case 15: Case15(); break;
                case 16: Case16(); break;
                case 17: Case17(); break;
                case 18: Case18(); break;
                case 19: Case19(); break;
                case 20: Case20(); break;
                case 21: Case21(); break;
                case 22: Case22(); break;
                case 23: Case23(); break;
                case 24: Case24(); break;
                case 25: Case25(); break;
#if !HISTORICAL_BENCH
                case 26: Case26(); break;
                case 27: Case27(); break;
                case 28: Case28(); break;
                case 29: Case29(); break;
                case 30: Case30(); break;
                case 31: Case31(); break;
                case 32: Case32(); break;
                case 33: Case33(); break;
#endif
                default: throw new CaseFailure("没有为场景配置执行脚本。");
            }

            Need(Of("error").Count == 0, "替身或回调报告了错误");
            PrintEventsAndCounts();
            Console.WriteLine("结果：通过");
            return ExitOk;
        }
        catch (CaseFailure e)
        {
            Console.WriteLine("结果：失败 - " + e.Message);
            PrintEventsAndCounts();
            return ExitRegression;
        }
        catch (Exception e)
        {
            Console.WriteLine("结果：失败 - " + e.GetType().Name + ": " + e.Message);
            PrintEventsAndCounts();
            return ExitRegression;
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
        _page = null;
        _observer = null;
        _handler = null;
    }

    static void AttachToPage(BenchModel model, bool wire = true)
    {
        _page = model;
        AttachObserver();
        if (wire) WireLikeModMain();
    }

    static void Need(bool condition, string message)
    {
        if (!condition) throw new CaseFailure(message);
    }

    static List<Ev> Of(string kind) => Sim.Snapshot().Where(e => e.Kind == kind).ToList();

    static void WaitOrFail(Func<bool> condition, int timeoutMs, string what)
    {
        if (!Sim.WaitFor(condition, timeoutMs))
            throw new CaseFailure($"等待超时（{timeoutMs}ms）：{what}");
    }

    static void WaitNoPump(Func<bool> condition, int timeoutMs, string what)
    {
        if (!SpinWait.SpinUntil(condition, timeoutMs))
            throw new CaseFailure($"等待超时（{timeoutMs}ms，未执行游戏线程队列）：{what}");
    }

    static void PumpFor(int ms)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms)
        {
            FThreading.PumpAll();
            Thread.Sleep(10);
        }
    }

    static string[] TextsOf(string kind) => Of(kind).Select(e => e.Text).ToArray();

    static void PrintEventsAndCounts()
    {
        var events = Sim.Snapshot();
        Console.WriteLine("  关键事件（按顺序）：");
        foreach (var e in events)
        {
            if (e.Kind == "log")
            {
                if (e.Detail.Contains("20 秒仍是占位", StringComparison.Ordinal)
                    || e.Detail.Contains("静音闸挡下", StringComparison.Ordinal)
                    || e.Detail.Contains("直连开口失败", StringComparison.Ordinal)
                    || e.Detail.Contains("哨子通道停用", StringComparison.Ordinal)
                    || e.Detail.Contains("退回老路补念", StringComparison.Ordinal))
                {
                    Console.WriteLine($"    {e.Seq}: log | {e.Detail}");
                }
                continue;
            }
            var sb = new StringBuilder();
            sb.Append("    ").Append(e.Seq).Append(": ").Append(e.Kind);
            if (e.Text.Length > 0) sb.Append(" | text=").Append(e.Text);
            if (e.Channel.Length > 0) sb.Append(" | channel=").Append(e.Channel);
            if (e.Result.Length > 0) sb.Append(" | result=").Append(e.Result);
            if (e.Interrupt) sb.Append(" | interrupt=true");
            if (e.Suppressed) sb.Append(" | suppressed=true");
            if (e.Held) sb.Append(" | held=true");
            if (e.BypassSuppress) sb.Append(" | bypassSuppress=true");
            if (e.BypassBannerHold) sb.Append(" | bypassBannerHold=true");
            if (e.Detail.Length > 0) sb.Append(" | detail=").Append(e.Detail);
            Console.WriteLine(sb.ToString());
        }
        Console.WriteLine("  次数统计："
            + $"bench-event={Of("bench-event").Count}，"
            + $"bench-route={Of("bench-route").Count}，"
            + $"direct-enter={Of("direct-enter").Count}，"
            + $"direct-result={Of("direct-result").Count}，"
            + $"tolk-receive={Of("tolk-receive").Count}，"
            + $"tolk-suppressed={Of("tolk-suppressed").Count}，"
            + $"tolk-held={Of("tolk-held").Count}，"
            + $"probe={Of("probe").Count}");
    }

    sealed class CaseFailure : Exception
    {
        public CaseFailure(string message) : base(message) { }
    }
}
