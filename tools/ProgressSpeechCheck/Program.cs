using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using WkAccess.A11y;
using WkAccess.BM.UI;

namespace WkAccess.A11y;

public static partial class Program
{
    const int ExitOk = 0;
    const int ExitKnownIssue = 2;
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
        public bool IsKnownIssue { get; init; }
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
        new() { Id = 1, Group = 1, Title = "P01 打坐三项逆序到达：真实 60ms 一次性定时器只提交一句" },
        new() { Id = 2, Group = 1, Title = "打坐另一种到达顺序仍按经验、灵光点、等级排列" },
        new() { Id = 3, Group = 1, Title = "只加经验、只加灵光点、只升等级：不拼空段、不多逗号" },
        new() { Id = 4, Group = 2, Title = "普通升级：灵光点+等级+普通经验，进度路径只交等级与灵光点" },
        new() { Id = 5, Group = 2, Title = "原因 105：等级升、灵光点升，只交等级提升" },
        new() { Id = 6, Group = 2, Title = "普通经验、206回填、不变/下降、未进游戏、失去实例令牌均不提交；前后有效对照" },
        new() { Id = 7, Group = 3, Title = "同来源两次经验同窗口只保留最后一笔；交出后再来同样20仍提交，复查可去重" },
        new() { Id = 8, Group = 3, Title = "P03 打坐切升级（旧回调未执行前）：先交经验，再交整句升级" },
        new() { Id = 9, Group = 3, Title = "升级切打坐（旧回调未执行前）：先交升级句，再交整句打坐" },
        new() { Id = 10, Group = 3, Title = "R01 旧延迟回调提前分句：理想两句，已知问题复现单列", IsKnownIssue = true },
        new() { Id = 11, Group = 4, Title = "启动数据暂缺→页面激活重订；重复激活不叠加" },
        new() { Id = 12, Group = 4, Title = "替换三个属性对象后重订：旧对象失效，新对象只播一次" },
        new() { Id = 13, Group = 4, Title = "ModMain 进度接线执行两遍：事件一次、模块处理一次、送达一次" },
        new() { Id = 14, Group = 4, MigratedOnly = true, Title = "单独执行进度退订后事件仍发布、语音零次；重复退订不误删旁人" },
        new() { Id = 15, Group = 5, Title = "掉落面板与进度奖励交错：事件、复查、文字、次数分别正确" },
        new() { Id = 16, Group = 5, Title = "交错后同种物品再次获得仍播，无效控件不误播；进度无掉落防重键" },
        new() { Id = 17, Group = 6, Title = "NVDA 直连可用：进度奖励只直连一次，不走 Tolk" },
        new() { Id = 18, Group = 6, Title = "NVDA 直连不可用：只送 Tolk 一次并保持 interrupt=true" },
        new() { Id = 19, Group = 6, Title = "1717 直连失败：当前奖励与后续队列按原顺序回退 Tolk" },
        new() { Id = 20, Group = 6, Title = "玩家主动打断已开始的奖励不补念，后续消息继续" },
        new() { Id = 21, Group = 7, Title = "正式 BannerHold 占用直连：奖励与无关被动消息等待，正常释放后顺序各一次" },
        new() { Id = 22, Group = 7, Title = "BannerHold 占用期间卸载：迟到释放不唤醒旧进度内容" },
        new() { Id = 23, Group = 8, Title = "提交时已经静音：复查保留，Tolk 留静音痕迹，解静音不补念，下一批正常" },
        new() { Id = 24, Group = 8, Title = "已入直连队列后静音：开口前拦下并留痕，解静音不补念，下一批正常" },
        new() { Id = 25, Group = 9, Title = "快速按键：无横幅时奖励在直连中阻塞，三个菜单焦点按参数立即进入主动通道" },
        new() { Id = 26, Group = 10, Title = "卸载：计时器尚未到期，旧奖励零复查、零事件、零送达" },
        new() { Id = 27, Group = 10, Title = "卸载：已投递到游戏线程但未执行，放出迟回调仍零送达" },
        new() { Id = 28, Group = 10, Title = "卸载：奖励已在被动队列，释放前一句后旧奖励零送达" },
        new() { Id = 29, Group = 10, Title = "卸载：1717 回退已投递但未执行，放出迟回调零送达" },
        new() { Id = 30, Group = 10, Title = "新进程新会话：重新初始化后仍可正常播报" },
        new() { Id = 31, Group = 11, MigratedOnly = true, Title = "R01 反方向：升级转打坐，旧升级任务不得提前交出经验30" },
        new() { Id = 32, Group = 11, MigratedOnly = true, Title = "R01 打坐、升级、再打坐：头尾同来源也不能只认来源名" },
        new() { Id = 33, Group = 11, MigratedOnly = true, Title = "R01 同一来源续期：每次有效变化都重新安排计时并作废旧任务" },
        new() { Id = 34, Group = 11, MigratedOnly = true, Title = "R01 同一进程停止再启动：旧任务不得取走重启后的新文字" },
        new() { Id = 35, Group = 11, MigratedOnly = true, Title = "R01 失去实例所有权：已投递旧任务零复查零发布零送达，重启后正常" },
        new() { Id = 36, Group = 11, MigratedOnly = true, Title = "R01 连续扣住两份旧任务逐个释放：不得产出或撤销最新任务" },
    };

    static RunMode _mode;
    static string _root = "";
    static string _reportRoot = "";
    static string _reportDir = "";
    static string _expectation = "";
    static bool _expectationSet;
    static bool _r01KnownIssue;

    public static int Main(string[] args)
    {
        WkAccess.A11yMod.Features.Reward.RewardComposition.Install();
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        try
        {
            int? caseId = ParseArgs(args);
            ValidatePopupSourceSet(_root);
            if (_mode == RunMode.Baseline && CanUseMigratedApi())
                throw new InvalidOperationException("基线模式要求修前源码（不能含 OnProgressAnnounce / SpeechSource.ProgressReward）。");
            if (_mode == RunMode.Migrated && !CanUseMigratedApi())
                throw new InvalidOperationException("migrated 模式要求源码含 OnProgressAnnounce、SpeechSource.ProgressReward 和可提取的 ModMain 进度接线。");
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
                if (!Enum.TryParse<RunMode>(args[++i], ignoreCase: true, out _mode))
                    throw new ArgumentException("--mode 只能是 baseline 或 migrated。");
            }
            else if (args[i] == "--source-set" && i + 1 < args.Length)
                _sourceSet = NormalizeSourceSet(args[++i]);
            else if (args[i] == "--case")
            {
                if (caseId.HasValue || i + 1 >= args.Length || !int.TryParse(args[++i], out int id))
                    throw new ArgumentException("--case 只能指定一次，后面需要一个场景编号。");
                caseId = id;
            }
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

        var runs = new List<CaseRun>();
        foreach (var def in Cases)
        {
            var run = RunChild(def);
            runs.Add(run);
            File.WriteAllText(Path.Combine(_reportDir, $"case-{def.Id:00}.txt"), run.StdOut + run.StdErr, new UTF8Encoding(false));
            PrintRun(run);
        }

        var sourceChecks = _mode == RunMode.Migrated
            ? CheckFormalSources(_root)
            : new List<string> { "基线模式：修前源码没有 OnProgressAnnounce 与 SpeechSource.ProgressReward，本段不适用；普通行为由场景对照验证。" };
        bool sourceOk = sourceChecks.All(l => !l.StartsWith("失败", StringComparison.Ordinal));

        var r01 = runs.First(r => r.Def.IsKnownIssue);
        if (_mode == RunMode.Baseline) Console.WriteLine("基线没有进度事件，场景 14、31 至 36 不适用，单列。");
        var normal = runs.Where(r => r.Def.Applicable && !r.Def.IsKnownIssue).ToList();
        int normalPass = normal.Count(r => r.ExitCode == ExitOk);
        bool toolError = runs.Any(r => r.ExitCode == ExitToolError || r.CommandError.Length > 0);
        bool hardFail = runs.Any(r => r.ExitCode != ExitOk && !(r.Def.IsKnownIssue && r.ExitCode == ExitKnownIssue)) || !sourceOk;
        int exitCode = toolError ? ExitToolError
                     : hardFail ? ExitRegression
                     : r01.ExitCode == ExitKnownIssue ? ExitKnownIssue
                     : ExitOk;

        WriteReport(runs, sourceChecks, normalPass, normal.Count, exitCode);
        Console.WriteLine();
        Console.WriteLine($"普通场景：{normalPass}/{normal.Count} 通过");
        Console.WriteLine(r01.ExitCode == ExitKnownIssue
            ? "R01：已知问题复现（三句），单列，不计普通通过"
            : r01.ExitCode == ExitOk
                ? "R01：已得到理想两句（退出 0）"
                : "R01：异常（需按新增问题排查）");
        Console.WriteLine($"接线/源码检查：{(_mode == RunMode.Baseline ? "不适用（基线）" : (sourceOk ? "通过" : "失败"))}");
        Console.WriteLine($"综合退出码：{exitCode}");
        Console.WriteLine($"报告：{Path.Combine(_reportDir, "打坐与升级奖励统一播报检查报告.txt")}");
        return exitCode;
    }

    static string CaptureGitState()
    {
        var repo = Path.GetFullPath(Path.Combine(_root, "..", ".."));
        var sb = new StringBuilder();
        sb.AppendLine("正式源码根：" + _root);
        sb.AppendLine("仓库查找位置：" + repo);
        var gitDir = Path.Combine(repo, ".git");
        if (!Directory.Exists(gitDir) && !File.Exists(gitDir))
        {
            sb.AppendLine("源码根不在独立 Git 仓库（通常是开工快照或反向验证临时副本），跳过 git 状态采集。");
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
        foreach (var arg in new[] { "--case", def.Id.ToString(), "--mode", _mode.ToString().ToLowerInvariant(), "--root", _root, "--source-set", _sourceSet })
            psi.ArgumentList.Add(arg);

        var run = new CaseRun { Def = def };
        try
        {
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("无法启动场景子进程。");
            var so = p.StandardOutput.ReadToEndAsync();
            var se = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(120000))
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

    static void WriteReport(List<CaseRun> runs, List<string> sourceChecks, int normalPass, int normalTotal, int exitCode)
    {
        var sb = new StringBuilder();
        sb.AppendLine("打坐与升级奖励统一播报检查报告");
        sb.AppendLine("第三阶段第 3 项第三批（含 R01 进度计时专项整改）：" + (_mode == RunMode.Baseline ? "修改前行为基线" : "迁移后行为与新接线检查"));
        sb.AppendLine("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine("模式：" + _mode);
        sb.AppendLine("正式源码根：" + _root);
        sb.AppendLine("测试程序集：" + typeof(Program).Assembly.Location);
        sb.AppendLine("测试程序集 SHA-256：" + FileSha256(typeof(Program).Assembly.Location));
        sb.AppendLine("分支 / HEAD / 工作区状态：见同目录 git-state.txt。");
        sb.AppendLine($"说明：源集合 {_sourceSet}；直接编译正式 PopupSpeaker 文件：{string.Join("、", PopupSourceFilesForSet(_sourceSet))}；"
                      + "以及 SpeechRouter、PassiveSpeech、BannerHold、GuidePopboxSpeaker、ReflectCache；");
        sb.AppendLine(_mode == RunMode.Baseline
            ? "      基线没有进度事件，未执行新接线。场景 14、31 至 36 不适用，单列。"
            : "      从 ModMain 提取进度字段、Init 接线和 DeInit 退订后编译执行。未运行完整 ModMain。");
        sb.AppendLine("正式源码 SHA-256：");
        foreach (var line in FormalSourceHashes(_root)) sb.AppendLine("  " + line);
        sb.AppendLine();
        sb.AppendLine("一、场景结果");
        foreach (var g in runs.GroupBy(r => r.Def.Group))
        {
            sb.AppendLine($"第 {g.Key} 组：");
            foreach (var r in g)
            {
                var mark = !r.Def.Applicable && r.ExitCode == ExitOk ? "不适用" : r.Def.IsKnownIssue
                    ? (r.ExitCode == ExitKnownIssue ? "已知问题复现" : r.ExitCode == ExitOk ? "本轮未复现" : "异常")
                    : (r.ExitCode == ExitOk ? "通过" : "失败");
                sb.AppendLine($"  场景 {r.Def.Id} [{mark}] {r.Def.Title}");
                if (r.ExitCode != ExitOk && !r.Def.IsKnownIssue)
                    sb.AppendLine("      " + r.StdOut.Split('\n').FirstOrDefault(line => line.StartsWith("结果：失败"))?.Trim());
                if (r.CommandError.Length > 0) sb.AppendLine("      执行错误：" + r.CommandError);
            }
        }
        sb.AppendLine();
        sb.AppendLine($"普通场景：{normalPass}/{normalTotal} 通过");
        var r01 = runs.First(r => r.Def.IsKnownIssue);
        sb.AppendLine(r01.ExitCode == ExitKnownIssue
            ? "R01：已知问题复现（三句），单列，不计普通通过。"
            : r01.ExitCode == ExitOk ? "R01：已得到理想两句（退出 0）。" : "R01：异常。");
        sb.AppendLine($"综合退出码：{exitCode}");
        sb.AppendLine();
        sb.AppendLine("二、接线与源码检查");
        foreach (var line in sourceChecks) sb.AppendLine("  " + line);
        sb.AppendLine();
        sb.AppendLine("三、每个场景的输入、预期、实际与事件计数");
        foreach (var r in runs)
        {
            sb.AppendLine();
            sb.AppendLine($"场景 {r.Def.Id}：{r.Def.Title}");
            sb.AppendLine(r.StdOut);
            if (r.StdErr.Length > 0) sb.AppendLine("[stderr] " + r.StdErr);
        }
        File.WriteAllText(Path.Combine(_reportDir, "打坐与升级奖励统一播报检查报告.txt"), sb.ToString(), new UTF8Encoding(false));
    }

    static string FileSha256(string path)
    {
        if (!File.Exists(path)) return "不存在";
        using var sha = SHA256.Create();
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(sha.ComputeHash(fs)).ToLowerInvariant();
    }

    static IEnumerable<string> FormalSourceHashes(string root)
    {
        foreach (var rel in new[]
        {
            "A11y\\ReflectCache.cs", "A11y\\PassiveSpeech.cs", "A11y\\BannerHold.cs",
            "A11y\\SpeechRouter.cs", "BM\\UI\\GuidePopboxSpeaker.cs",
            "BM\\UI\\BenchMarkPage.cs", "A11yMod\\BenchMarkAnnouncer.cs", "A11yMod\\SettingsMenu.cs", "ModMain.cs",
        })
        {
            yield return rel + " | " + SourceFileSha256(root, rel);
        }
        foreach (var rel in PopupSourceRelativePaths())
        {
            yield return rel + " | " + SourceFileSha256(root, rel);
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
                case 26: Case26(); break;
                case 27: Case27(); break;
                case 28: Case28(); break;
                case 29: Case29(); break;
                case 30: Case30(); break;
                case 31: Case31(); break;
                case 32: Case32(); break;
                case 33: Case33(); break;
                case 34: Case34(); break;
                case 35: Case35(); break;
                case 36: Case36(); break;
                default: throw new CaseFailure("没有为场景配置执行脚本。");
            }

            Need(Of("error").Count == 0, "替身或回调报告了错误");
            PrintCaseReport();
            if (def.IsKnownIssue && _r01KnownIssue)
            {
                Console.WriteLine("复现旧回调让升级提前分句。保留此记录，不能计为正常通过。");
                Console.WriteLine("结果：已知问题复现（理想两句；版本间如一致则为迁移未新增）");
                return ExitKnownIssue;
            }
            Console.WriteLine(def.Applicable ? "结果：通过" : "结果：不适用（未计入普通场景）");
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
            Console.WriteLine("结果：失败 - " + e.GetType().Name + ": " + e.Message);
            PrintCaseReport();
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
        GSG.GamePlayer = null;
        GameState.IsInGame = false;
        _env = null;
        _dropPage = null;
        _expectation = "";
        _expectationSet = false;
        _r01KnownIssue = false;
    }

    static void Expect(string text)
    {
        _expectation = text;
        _expectationSet = true;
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

    static string[] TextsOf(string kind) => Of(kind).Select(e => e.Text).ToArray();

    static string JoinOrNone(IEnumerable<string> items)
    {
        var arr = items.ToArray();
        return arr.Length == 0 ? "（无）" : string.Join(" | ", arr);
    }

    static string DescribeDeliveries()
    {
        var merged = Sim.Snapshot()
            .Where(e => ((e.Kind == "direct-result" && e.Result == "Marked") || e.Kind == "tolk-receive") && e.Text.Length > 0)
            .OrderBy(e => e.Seq)
            .Select(e => $"{e.Kind}:{e.Text}")
            .ToArray();
        return merged.Length == 0 ? "（无）" : string.Join(" | ", merged);
    }

    static string DescribeQueueAndBlocks()
    {
        var parts = new List<string>();
        foreach (var e in Sim.Snapshot())
        {
            if (e.Kind is "tolk-held" or "tolk-suppressed" or "disable" or "direct-cancel" or "tolk-hold-begin")
            {
                parts.Add($"{e.Kind}" + (e.Text.Length > 0 ? $"={e.Text}" : "")
                          + (e.Detail.Length > 0 ? $"({e.Detail})" : ""));
            }
            else if (e.Kind == "log" && (e.Detail.Contains("静音闸挡下", StringComparison.Ordinal)
                                         || e.Detail.Contains("直连开口失败", StringComparison.Ordinal)
                                         || e.Detail.Contains("退回老路补念", StringComparison.Ordinal)
                                         || e.Detail.Contains("哨子通道停用", StringComparison.Ordinal)))
            {
                parts.Add("log:" + e.Detail.Trim());
            }
        }
        var q = PassiveQueue();
        parts.Add($"当前被动队列={q.Count}" + (q.Count > 0 ? "：" + string.Join(" | ", q) : ""));
        return string.Join("；", parts);
    }

    static void PrintCaseReport()
    {
        Console.WriteLine("  输入：" + JoinOrNone(Of("input").Select(e => e.Detail)));
        Console.WriteLine("  预期：" + (_expectationSet ? _expectation : "（未填写）"));
        Console.WriteLine("  模拟直连正常完成或 Tolk 实收：" + DescribeDeliveries());
        Console.WriteLine("  复查调用：" + JoinOrNone(TextsOf("history-call")));
        Console.WriteLine("  复查保留：" + JoinOrNone(TextsOf("history-add")));
        Console.WriteLine("  事件发布：" + (_mode == RunMode.Baseline
            ? "不适用（基线没有 OnProgressAnnounce 事件）"
            : JoinOrNone(TextsOf("progress-event"))));
        Console.WriteLine("  模块处理：" + (_mode == RunMode.Baseline
            ? "不适用（基线没有本批 ModMain 进度接线）"
            : JoinOrNone(TextsOf("progress-route"))));
        Console.WriteLine("  排队/拦截：" + DescribeQueueAndBlocks());
        Console.WriteLine("  模拟直连开始：" + JoinOrNone(TextsOf("direct-enter")));
        Console.WriteLine("  模拟直连结果：" + JoinOrNone(Of("direct-result").Select(e => $"{e.Text}={e.Result}（返回码 {e.Detail}）")));
        Console.WriteLine("  Tolk 实收：" + JoinOrNone(Of("tolk-receive").Select(e =>
            $"{e.Text}[interrupt={e.Interrupt},bypassSuppress={e.BypassSuppress},bypassBannerHold={e.BypassBannerHold}]")));
        Console.WriteLine("  次数统计："
            + $"progress-event={Of("progress-event").Count}，"
            + $"progress-bystander={Of("progress-bystander").Count}，"
            + $"progress-route={Of("progress-route").Count}，"
            + $"history-call={Of("history-call").Count}，"
            + $"history-add={Of("history-add").Count}，"
            + $"direct-enter={Of("direct-enter").Count}，"
            + $"direct-result={Of("direct-result").Count}，"
            + $"tolk-receive={Of("tolk-receive").Count}，"
            + $"tolk-held={Of("tolk-held").Count}，"
            + $"tolk-suppressed={Of("tolk-suppressed").Count}，"
            + $"drop-publish={Of("drop-publish").Count}，"
            + $"drop-route={Of("drop-route").Count}，"
            + $"game-queued={Of("game-queued").Count}，"
            + $"game-executed={Of("game-executed").Count}");
    }

    sealed class CaseFailure : Exception
    {
        public CaseFailure(string message) : base(message) { }
    }
}
