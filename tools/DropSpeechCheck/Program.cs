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
        new() { Id = 1, Group = 1, Title = "空面板不报，同一奖励多次敲门只提交和播报一次，数量不重复乘号" },
        new() { Id = 2, Group = 2, Title = "小件/中件/精魄同批逐字、顺序、分隔符和数量" },
        new() { Id = 3, Group = 2, Title = "前一批提交后再来一批，窗口触发也能交" },
        new() { Id = 4, Group = 2, Title = "面板在 80ms 攒稿前消失，已攒内容仍只交一次" },
        new() { Id = 5, Group = 3, Title = "同种物品：槽位隐藏时其他槽仍活动，复用后仍能再报" },
        new() { Id = 6, Group = 3, Title = "同种物品：全部槽位空过后复用原槽" },
        new() { Id = 7, Group = 4, Title = "教学横幅在屏时未提交，关闭后整批只交一次" },
        new() { Id = 8, Group = 4, Title = "20 秒保险到点提交并警告，随后关页不重复" },
        new() { Id = 9, Group = 5, Title = "击败横幅占用时掉落和无关消息都不抢话，放行按顺序" },
        new() { Id = 10, Group = 5, Title = "上层保险先提交、下层横幅仍占用；卸载取代放行时旧消息零次" },
        new() { Id = 11, Group = 6, Title = "提交前已静音：丢弃并留复查调用，解静音不补念、新消息可播" },
        new() { Id = 12, Group = 6, Title = "已入被动队列后静音：开口前拦下，静音期间放行不出声" },
        new() { Id = 13, Group = 6, Title = "内容还在页面层等待时静音：不提交，解静音后关页才播" },
        new() { Id = 14, Group = 7, Title = "被动占用时模拟连续三个菜单选项，末项及时进入主动通道" },
        new() { Id = 15, Group = 7, Title = "玩家主动打断当前掉落不补播，后续消息继续" },
        new() { Id = 16, Group = 8, Title = "NVDA 直连可用：整批直连一次，不重复走 Tolk" },
        new() { Id = 17, Group = 8, Title = "NVDA 直连不可用：Tolk 只接一次" },
        new() { Id = 18, Group = 8, Title = "1717 直连失败：当前句与剩余队列按原顺序合并回退" },
        new() { Id = 19, Group = 9, Title = "按 ModMain 写法重复接线两遍：一批只收到一次" },
        new() { Id = 20, Group = 9, Title = "卸载后 80ms 合并计时回调恢复：不得提交旧内容" },
        new() { Id = 21, Group = 9, Title = "卸载后已排队被动消息恢复：不得直连或转 Tolk" },
        new() { Id = 22, Group = 9, Title = "卸载后已投递的 Tolk 备用回调恢复：不得出声" },
        new() { Id = 23, Group = 9, Title = "新进程新会话：重新初始化后仍可正常播报" },
        new() { Id = 24, Group = 10, Title = "小件 HideComplete 后全空复用原槽，再次获得仍播报" },
        new() { Id = 25, Group = 10, Title = "小件 Min 后全空复用原槽，再次获得仍播报" },
        new() { Id = 26, Group = 10, Title = "同一份物品多次通知只播一次；连续空通知不误清、不重复" },
        new() { Id = 27, Group = 10, Title = "其他槽仍活动时只清退场槽，不误清其他槽的防重键" },
        new() { Id = 28, Group = 10, Title = "中件灵蕴在 Min 与 HideComplete 后复用，各再播报一次" },
        new() { Id = 29, Group = 10, Title = "精魄 CurItemID 明确复位 0 后再获得，仍能播报" },
        new() { Id = 30, Group = 10, Title = "小件状态暂时读空后恢复，不重播（含其他槽活动）" },
        new() { Id = 31, Group = 10, Title = "中件状态暂时读空后恢复，不重播（含其他槽活动）" },
        new() { Id = 32, Group = 10, Title = "精魄 ID 读取失败保留防重；明确读到 0 才允许再报" },
        new() { Id = 33, Group = 10, Title = "空槽位不导致索引错位；无效控件及缺页不盲目清键" },
        new() { Id = 34, Group = 10, Title = "横幅占用时两份相同龙胆之间确认全空，关闭后两份都保留" },
        new() { Id = 35, Group = 10, Title = "NVDA 直连通道：同种物品两次获得各播报一次" },
        new() { Id = 36, Group = 10, Title = "Tolk 备用通道：同种物品两次获得各播报一次" },
        new() { Id = 37, Group = 11, Title = "无效中件残留 HideComplete，恢复同份灵蕴不重播" },
        new() { Id = 38, Group = 11, Title = "无效精魄残留 ID 0，恢复同份精魄不重播" },
        new() { Id = 39, Group = 11, Title = "其他槽活动时无效中件不清键，不妨碍人参直连" },
        new() { Id = 40, Group = 11, Title = "其他槽活动时无效精魄不清键，不妨碍人参直连" },
        new() { Id = 41, Group = 11, Title = "无效中件残留显示状态与错误数量，不得播报" },
        new() { Id = 42, Group = 11, Title = "无效精魄残留有效 ID 与错误数量，不得播报" },
    };

    static RunMode _mode;
    static string _root = "";
    static string _reportDir = "";
    static Action<string>? _dropHandler;

    public static int Main(string[] args)
    {
        WkAccess.A11yMod.Features.Reward.RewardComposition.Install();
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        try
        {
            ParseArgs(args);
            ValidatePopupSourceSet(_root);
            if (_mode == RunMode.Baseline && !CanUseMigratedApi())
                Console.WriteLine("基线模式：当前源码没有 ItemDrop/OnDropAnnounce，新路由与正式接线检查不适用。");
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
            else if (args[i] == "--source-set" && i + 1 < args.Length)
                _sourceSet = NormalizeSourceSet(args[++i]);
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

    static bool CanUseMigratedApi()
        => typeof(SpeechSource).GetEnumNames().Contains("ItemDrop")
           && typeof(PopupSpeaker).GetEvent("OnDropAnnounce", BindingFlags.Public | BindingFlags.Static) != null;

    // ───────────────────────── 主进程：逐个场景 ─────────────────────────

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
        var gitState = CaptureGitState();
        File.WriteAllText(Path.Combine(_reportDir, "git-state.txt"), gitState, new UTF8Encoding(false));
        if (_mode == RunMode.Migrated && !CanUseMigratedApi())
            throw new InvalidOperationException("migrated 模式要求当前源码已有 SpeechSource.ItemDrop 和 PopupSpeaker.OnDropAnnounce。");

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
            : new List<string> { "基线模式：旧版没有 ItemDrop 路由和 OnDropAnnounce 接线，本段不适用。" };

        bool sourceOk = sourceChecks.All(l => !l.StartsWith("失败", StringComparison.Ordinal));
        WriteReport(runs, sourceChecks);
        Console.WriteLine();
        Console.WriteLine($"原 23 项：{runs.Count(r => r.Def.Id <= 23 && r.ExitCode == 0)}/{runs.Count(r => r.Def.Id <= 23)} 通过");
        Console.WriteLine($"新增专项：{runs.Count(r => r.Def.Group == 10 && r.ExitCode == 0)}/{runs.Count(r => r.Def.Group == 10)} 通过");
        Console.WriteLine($"无效控件：{runs.Count(r => r.Def.Group == 11 && r.ExitCode == 0)}/{runs.Count(r => r.Def.Group == 11)} 通过");
        Console.WriteLine($"场景：{runs.Count(r => r.ExitCode == 0)}/{runs.Count} 通过");
        Console.WriteLine($"接线/源码检查：{(sourceOk ? "通过" : "失败")}");
        Console.WriteLine($"报告：{Path.Combine(_reportDir, "物品掉落播报检查报告.txt")}");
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
        foreach (var arg in new[] { "--case", def.Id.ToString(), "--mode", _mode.ToString().ToLowerInvariant(), "--root", _root, "--source-set", _sourceSet })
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
        sb.AppendLine("物品掉落、开箱、采集统一播报检查报告");
        sb.AppendLine("第三阶段第 3 项第一批：" + (_mode == RunMode.Baseline ? "修改前行为基线" : "迁移后行为与新接线检查"));
        sb.AppendLine("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine("分支 / HEAD / 工作区状态：见同目录 git-state.txt。");
        sb.AppendLine("正式源码根：" + _root);
        sb.AppendLine($"检查工具：tools\\DropSpeechCheck；源集合：{_sourceSet}；"
                      + $"直接编译正式 PopupSpeaker 文件：{string.Join("、", PopupSourceFilesForSet(_sourceSet))}；"
                      + "以及 SpeechRouter、PassiveSpeech、BannerHold、GuidePopboxSpeaker、ReflectCache。");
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
        sb.AppendLine($"原 23 项：{runs.Count(r => r.Def.Id <= 23 && r.ExitCode == 0)}/{runs.Count(r => r.Def.Id <= 23)} 通过");
        sb.AppendLine($"新增专项：{runs.Count(r => r.Def.Group == 10 && r.ExitCode == 0)}/{runs.Count(r => r.Def.Group == 10)} 通过");
        sb.AppendLine($"无效控件：{runs.Count(r => r.Def.Group == 11 && r.ExitCode == 0)}/{runs.Count(r => r.Def.Group == 11)} 通过");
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
        File.WriteAllText(Path.Combine(_reportDir, "物品掉落播报检查报告.txt"), sb.ToString(), new UTF8Encoding(false));
    }

    static IEnumerable<string> FormalSourceHashes(string root)
    {
        foreach (var rel in new[]
        {
            "A11y\\PassiveSpeech.cs", "A11y\\BannerHold.cs", "A11y\\SpeechRouter.cs",
            "A11y\\ReflectCache.cs", "A11yMod\\SettingsMenu.cs",
            "BM\\UI\\GuidePopboxSpeaker.cs", "A11yMod\\Patches\\DropWidgets.cs",
            "ModMain.cs",
        })
        {
            yield return rel + " | " + SourceFileSha256(root, rel);
        }
        foreach (var rel in PopupSourceRelativePaths())
        {
            yield return rel + " | " + SourceFileSha256(root, rel);
        }
    }

    // ───────────────────────── 单场景公共环境 ─────────────────────────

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
                case 37: CheckInvalidRewardWidget(spirit: false, otherActive: false, staleAmount: false); break;
                case 38: CheckInvalidRewardWidget(spirit: true, otherActive: false, staleAmount: false); break;
                case 39: CheckInvalidRewardWidget(spirit: false, otherActive: true, staleAmount: false); break;
                case 40: CheckInvalidRewardWidget(spirit: true, otherActive: true, staleAmount: false); break;
                case 41: CheckInvalidRewardWidget(spirit: false, otherActive: false, staleAmount: true); break;
                case 42: CheckInvalidRewardWidget(spirit: true, otherActive: false, staleAmount: true); break;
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
            CleanupAfterCase();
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
        GSG.UIMgr = new UIManager();
        GSG.GamePlayer = null;
        _dropHandler = null;
    }

    static void CleanupAfterCase()
    {
        try { FThreading.ThrowOnRunOnGameThread = false; } catch { }
        try { PassiveSpeech.BeginStop(); } catch { }
        try { UnwireLikeModMain(); } catch { }
        try { BannerHold.Stop(); } catch { }
        try { PopupSpeaker.Stop(); } catch { }
        try { Sim.ReleaseAllGates(); } catch { }
        try { PassiveSpeech.Stop(); } catch { }
        try { FThreading.PumpAll(); } catch { }
    }

    static void WireLikeModMain()
    {
        var ev = typeof(PopupSpeaker).GetEvent("OnDropAnnounce", BindingFlags.Public | BindingFlags.Static);
        if (ev == null) return;   // 修改前源码没有新事件，行为基线不检查新接线
        var handler = _dropHandler ??= text =>
        {
            Sim.Record("drop-publish", text: text, channel: "DropEvent");
            SubmitAsItemDrop(text);
        };
        ev.RemoveEventHandler(null, handler);
        ev.AddEventHandler(null, handler);
    }

    static void UnwireLikeModMain()
    {
        var ev = typeof(PopupSpeaker).GetEvent("OnDropAnnounce", BindingFlags.Public | BindingFlags.Static);
        if (ev != null && _dropHandler != null) ev.RemoveEventHandler(null, _dropHandler);
        _dropHandler = null;
    }

    static void SubmitAsItemDrop(string text)
    {
        var source = Enum.Parse(typeof(SpeechSource), "ItemDrop");
        var submit = typeof(SpeechRouter).GetMethods(BindingFlags.Public | BindingFlags.Static)
                     .SingleOrDefault(m => m.Name == "Submit" && m.GetParameters().Length == 2)
                     ?? throw new InvalidOperationException("找不到 SpeechRouter.Submit。");
        submit.Invoke(null, new[] { source, text });
    }

    static int DropPublishCount() => Of("drop-publish").Count;
    static int HistoryCallCount() => Of("history-call").Count;
    static int HistoryDisplayCount() => Of("history-add").Count;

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

    static void PrintEventsAndCounts()
    {
        var events = Sim.Snapshot();
        Console.WriteLine("  关键事件（按顺序）：");
        foreach (var e in events)
        {
            if (e.Kind == "log") continue;
            var sb = new StringBuilder();
            sb.Append("    ").Append(e.Seq).Append(": ").Append(e.Kind);
            if (e.Text.Length > 0) sb.Append(" | text=").Append(e.Text);
            if (e.Channel.Length > 0) sb.Append(" | channel=").Append(e.Channel);
            if (e.Result.Length > 0) sb.Append(" | result=").Append(e.Result);
            if (e.Interrupt) sb.Append(" | interrupt=true");
            if (e.Suppressed) sb.Append(" | suppressed=true");
            if (e.Held) sb.Append(" | held=true");
            if (e.Detail.Length > 0) sb.Append(" | detail=").Append(e.Detail);
            Console.WriteLine(sb.ToString());
        }

        Console.WriteLine("  次数统计："
            + $"drop-publish={Of("drop-publish").Count}，"
            + $"history-call={Of("history-call").Count}，"
            + $"history-display={Of("history-add").Count}，"
            + $"direct-enter={Of("direct-enter").Count}，"
            + $"direct-result={Of("direct-result").Count}，"
            + $"tolk-receive={Of("tolk-receive").Count}，"
            + $"tolk-suppressed={Of("tolk-suppressed").Count}，"
            + $"tolk-held={Of("tolk-held").Count}");
    }

    sealed class CaseFailure : Exception
    {
        public CaseFailure(string message) : base(message) { }
    }
}
