using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using WkAccess.A11y;
using WkAccess.BM.UI;
using WkAccess.A11y.PopupProbe;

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
        public bool IsOldPhenomenon { get; init; }
        public bool MigratedOnly { get; init; }
        public bool IsNew { get; init; }
        public int Sample { get; init; }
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
        new() { Id = 101, Group = 1, Title = "50号普通弹窗：富文本、重复字段、尾句号、多入口通知与换文" },
        new() { Id = 201, Group = 2, Title = "空、全占位、整段占位、部分占位混真实文字，随后写入真实内容" },
        new() { Id = 301, Group = 3, Title = "激活先空，晚填后只通过已排队的真实窗口任务读取，再通知不重复" },
        new() { Id = 401, Group = 4, Title = "84号基类私有字段与折叠旧按键不念" },
        new() { Id = 501, Group = 5, Title = "17号视图未绑定无输出，绑定后只交一次" },
        new() { Id = 601, Group = 6, Title = "65号当前引导条目与字典同文去重，控件树独有正文可读" },
        new() { Id = 701, Group = 7, Title = "40号WasJustAnnounced未命中、不同文本、命中与命中后同文防重" },
        new() { Id = 801, Group = 8, Title = "16号带诱饵文字被真实选中但不走通用路径" },
        new() { Id = 802, Group = 8, Title = "16号真实活动槽位掉落走ItemDrop一次，通用新增零次" },
        new() { Id = 901, Group = 9, Title = "常驻16/42与真实50同时存在、列表顺序与补发激活、AnimShowBlock与无关页不抢占" },
        new() { Id = 902, Group = 9, Title = "42号有内容/无内容与列表/栈顶兜底区分" },
        new() { Id = 1001, Group = 10, Title = "只显示67号通用零次；GuidePopbox、ProgressReward与GeneralPopup三来源不串线" },
        new() { Id = 1101, Group = 11, Title = "同页A→B→A三个变化按原顺序交出" },
        new() { Id = 1102, Group = 11, Title = "空页读取后重开同文：Tolk两次、history-call两次、history-add一次" },
        new() { Id = 1201, Group = 12, MigratedOnly = true, Title = "提取Init执行两遍、DeInit执行两遍与重新接线：旁听保留且模块不叠加" },
        new() { Id = 1301, Group = 13, Title = "NVDA直连可用只直连一次且Tolk零；直连不可用只Tolk一次interrupt=true" },
        new() { Id = 1401, Group = 14, Title = "直连1717失败：当前句补播一次，剩余消息合并后不乱序" },
        new() { Id = 1402, Group = 14, Title = "主动按键打断旧句不补播，后续新句仍正常" },
        new() { Id = 1501, Group = 15, Title = "BannerHold直连占用：弹窗与无关被动等待，按原路径放闸后顺序各一次" },
        new() { Id = 1502, Group = 15, Title = "BannerHold Tolk备用占用：压住、页面收起放闸与interrupt参数" },
        new() { Id = 1601, Group = 16, Title = "提交前静音：复查保留、不实际出声、解静音不补念、新内容正常" },
        new() { Id = 1602, Group = 16, Title = "直连排队后开口前静音：留痕、不补念、新内容正常" },
        new() { Id = 1701, Group = 17, Title = "无横幅直连占用期间三次焦点输出模拟走原主动通道，顺序和参数正确" },
        new() { Id = 1801, Group = 18, Title = "停止前已投递窗口任务：停止后真正放行，新增复查与语音零" },
        new() { Id = 1802, Group = 18, Title = "横幅占用中开始卸载：旧暂存不放闸、不补念" },
        new() { Id = 1803, Group = 18, Title = "已有被动排队时开始卸载：旧队列零送达" },
        new() { Id = 1804, Group = 18, Title = "1717回退任务已投递时开始卸载：迟到执行不补Tolk" },
        new() { Id = 1901, Group = 19, Title = "空字符串/未知来源不播报，原四来源编号与被动路线保持" },
        new() { Id = 1902, Group = 19, MigratedOnly = true, Title = "GeneralPopup固定为第5个来源值4并按被动路线送达，未知来源仍拒绝" },
        new() { Id = 2008, Group = 21, Title = "只通知关页后立即重开同文" },
        new() { Id = 2009, Group = 21, Title = "公开字段隐藏控件不读" },
        new() { Id = 2010, Group = 21, Title = "失效按键不读" },
        new() { Id = 2011, Group = 21, Title = "同页读空恢复不重播" },
        new() { Id = 2012, Group = 21, Title = "特殊卡片晚填不重复物品名" },
        new() { Id = 2201, Group = 21, Title = "无关页关闭、重复激活和占位恢复" },
        new() { Id = 2202, Group = 21, Title = "关闭时页面还在显示列表，随后重开" },
        new() { Id = 2203, Group = 21, Title = "同页号换实例同文" },
        new() { Id = 2204, Group = 21, Title = "可见但不可点击的按键与可见性读取异常" },
        new() { Id = 2205, Group = 21, Title = "隐藏父容器、失效子项和可见兄弟" },
        new() { Id = 2206, Group = 21, Title = "引导条目字典及当前条目排除隐藏内容" },
        new() { Id = 2207, Group = 21, Title = "特殊视图过滤失效说明与隐藏类型" },
        new() { Id = 2208, Group = 21, Title = "隐藏字段转为可见、父面板折叠" },
        new() { Id = 2209, Group = 21, Title = "只得到编号和数量时保证首句" },
        new() { Id = 2210, Group = 21, Title = "只填名称后分次补齐类型和详情" },
        new() { Id = 2211, Group = 21, Title = "名称不同、关页后重开均完整朗读" },
        new() { Id = 2212, Group = 21, Title = "编号改变且卡片说明相同" },
        new() { Id = 2213, Group = 21, Title = "包装字典与失效基类字段" },
        new() { Id = 2214, Group = 21, Title = "同一张卡片短暂回到占位再恢复" },
        new() { Id = 2215, Group = 21, Title = "多件编号兜底保留数量与其他物品" },
        new() { Id = 2216, Group = 21, Title = "静音时首句未出声，解静音后新详情保留物品名" },
        new() { Id = 2217, Group = 21, Title = "直接绑定卡片短暂变回占位" },
        new() { Id = 2218, Group = 21, Title = "首句后关页重开同一物品完整卡片" },
        new() { Id = 2219, Group = 21, Title = "编号相异但名称相同的卡片不能截短" },
        new() { Id = 2013, Group = 20, Title = "失去归属后执行已排队窗口任务，旧实例不再开口" },
        new() { Id = 2101, Group = 20, Title = "失去归属后激活页面，不开窗、不更新页面、不重订" },
        new() { Id = 2102, Group = 20, Title = "失去归属后晚显示，不读页、不订阅奖励列表" },
        new() { Id = 2103, Group = 20, Title = "失去归属后内容通知无效" },
        new() { Id = 2104, Group = 20, Title = "停止再启动后，旧窗口任务失效，新通知只交一次" },
        new() { Id = 2105, Group = 20, Title = "只停止后再执行旧窗口任务" },
        new() { Id = 2106, Group = 20, Title = "重复启动后，旧窗口任务失效，新通知只交一次" },
        new() { Id = 2107, Group = 20, Title = "新窗口合法续期和晚填不受旧任务影响" },
        new() { Id = 2108, Group = 20, Title = "失去归属后迟到的启动任务不能订阅" },
        new() { Id = 2109, Group = 20, Title = "重启后仅新一轮启动任务能订阅，停止后退订" },
        new() { Id = 2110, Group = 20, Title = "合法晚显示订阅及停止退订的正对照" },
        new() { Id = 3101, Group = 23, IsNew = true, MigratedOnly = true, Title = "旧合句任务不能提前截断三件掉落" },
        new() { Id = 3102, Group = 23, IsNew = true, MigratedOnly = true, Title = "旧保险不能越过下一批横幅" },
        new() { Id = 3103, Group = 23, IsNew = true, MigratedOnly = true, Title = "停止重启后旧合句任务失效" },
        new() { Id = 3104, Group = 23, IsNew = true, MigratedOnly = true, Title = "失去实例归属后不发布掉落" },
        new() { Id = 3105, Group = 23, IsNew = true, MigratedOnly = true, Title = "停止重启后旧保险不能抢跑" },
        new() { Id = 3001, Group = 22, IsNew = true, MigratedOnly = true, Title = "Reward-Mix 同进程混合回放：升级等合句、普通弹窗、掉落遇横幅、停止重启与菜单静音" },
        new() { Id = 4001, Group = 24, IsNew = true, Title = "Reward-R11 页65教学条两路同进程：同文/异文、先后交换、重复、非Normal组" },
        new() { Id = 4002, Group = 24, IsNew = true, Title = "Reward-A01 成就：名称/兜底/备注剥离、500ms合批、防重、停止与重启" },
        new() { Id = 4003, Group = 24, IsNew = true, Title = "Reward-P01 纯策略边界：1500ms整点、占位、掉落键、进度文案" },
        new() { Id = 4101, Group = 26, IsNew = true, Title = "Reward-4101 旧成就已经领取并投递，停止重开后新旧同 ID" },
        new() { Id = 4102, Group = 26, IsNew = true, Title = "Reward-4102 本轮已领取成就不被后一批续期吞掉" },
        new() { Id = 4103, Group = 26, IsNew = true, Title = "Reward-4103 确认框换题、单字段更新、同文与焦点" },
        new() { Id = 4104, Group = 26, IsNew = true, Title = "Reward-4104 关页及停止重开后旧题面计时任务失效" },
        new() { Id = 4105, Group = 26, IsNew = true, Title = "Reward-4105 页65两路异文、交换先后、空组与节点排序" },
        new() { Id = 4106, Group = 26, IsNew = true, Title = "Reward-4106 装配重复安装与进度来源、槽位释放和提交判断" },
        new() { Id = 4107, Group = 26, IsNew = true, Title = "M01 背包焦点与普通弹窗、确认框交错" },
        new() { Id = 4108, Group = 26, IsNew = true, Title = "M02 第67页、第65页和普通弹窗交错" },
        new() { Id = 4004, Group = 24, IsNew = true, Title = "Reward-C01 确认框：初次题面与选项切换反馈" },
        new() { Id = 5001, Group = 25, IsNew = true, Title = "Reward-R01 两次采集同物：退场后同槽再获得仍播报" },
        new() { Id = 5002, Group = 25, IsNew = true, Title = "Reward-R02 相邻空槽：原始槽位下标不错位" },
        new() { Id = 5003, Group = 25, IsNew = true, Title = "Reward-R03 状态暂失再恢复：不误判退场、不重复" },
        new() { Id = 5004, Group = 25, IsNew = true, Title = "Reward-R04 确定退场后同槽复用：清键后同物再播" },
        new() { Id = 5005, Group = 25, IsNew = true, Title = "Reward-R05 升级与打坐交替：来源切换先结上一句" },
        new() { Id = 5006, Group = 25, IsNew = true, Title = "Reward-R06 合句窗口前后：窗口内合并、窗口后分开" },
        new() { Id = 5007, Group = 25, IsNew = true, Title = "Reward-R07 旧回调已投递：停止重开后不得领取新批" },
        new() { Id = 5008, Group = 25, IsNew = true, Title = "Reward-R08 停止重开两轮：两轮各自正常播报" },
        new() { Id = 5009, Group = 25, IsNew = true, Title = "Reward-R09 横幅前后掉落：横幅期间留队、关闭后整批送达" },
        new() { Id = 5010, Group = 25, IsNew = true, Title = "Reward-R10 静音中途开始：记账与事件保留、静音不出声、解静音不补念" },
        new() { Id = 5012, Group = 25, IsNew = true, Title = "Reward-R12 葫芦与普通弹窗并发：两条输出互不误清" },
        new() { Id = 5013, Group = 25, IsNew = true, Title = "Reward-Mix2 横幅占用+普通弹窗+进度+掉落+战斗状态(页24)放行" },
    };

    static RunMode _mode;
    static string _root = "";
    static string _reportRoot = "";
    static string _reportDir = "";
    static string _expectation = "";
    static bool _expectationSet;

    public static int Main(string[] args)
    {
        WkAccess.A11yMod.Features.Reward.RewardComposition.Install();
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        try
        {
            int? caseId = ParseArgs(args);
            ValidatePopupSourceSet(_root);
            if (_mode == RunMode.Baseline && (ModMainPopupSnippet.Available_GeneralPopup
                || typeof(PopupSpeaker).GetEvent("OnPopupAnnounce", StaticAny) != null
                || Enum.GetNames<SpeechSource>().Contains("GeneralPopup")))
                throw new InvalidOperationException("基线模式要求修前源码（不能含 OnPopupAnnounce / SpeechSource.GeneralPopup / 本批 ModMain 接线）。");
            if (_mode == RunMode.Migrated && !CanUseMigratedApi())
                throw new InvalidOperationException("migrated 模式要求源码含 OnPopupAnnounce、SpeechSource.GeneralPopup 和可提取的 ModMain 通用弹窗接线。");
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
            else if (args[i] == "--source-set" && i + 1 < args.Length)
                _sourceSet = NormalizeSourceSet(args[++i]);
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
            "从 ModMain.cs 实际提取的接线原文（仅用于核对）：\n\n" + ModMainPopupSnippet.ExtractedText(),
            new UTF8Encoding(false));

        const string expected = "101,201,301,401,501,601,701,801,802,901,902,1001,1101,1102,1201,1301,1401,1402,1501,1502,1601,1602,1701,1801,1802,1803,1804,1901,1902,2008,2009,2010,2011,2012,2201,2202,2203,2204,2205,2206,2207,2208,2209,2210,2211,2212,2213,2214,2215,2216,2217,2218,2219,2013,2101,2102,2103,2104,2105,2106,2107,2108,2109,2110,3101,3102,3103,3104,3105,3001,4001,4002,4003,4101,4102,4103,4104,4105,4106,4107,4108,4004,5001,5002,5003,5004,5005,5006,5007,5008,5009,5010,5012,5013";
        if (string.Join(",", Cases.Select(c => c.Id)) != expected)
            throw new InvalidOperationException("场景编号缺失、重复或顺序变化");
        var initial = FormalSourceHashes(_root).ToArray();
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
            : new List<string> { "基线模式：修前源码没有 OnPopupAnnounce 与 SpeechSource.GeneralPopup，本段不适用；普通行为由场景对照验证。" };
        bool sourceOk = sourceChecks.All(l => !l.StartsWith("失败", StringComparison.Ordinal));

        var normal = runs.Where(r => r.Def.Applicable && !r.Def.IsOldPhenomenon).ToList();
        var old = runs.Where(r => r.Def.IsOldPhenomenon).ToList();
        var baselineRuns = normal.Where(r => !r.Def.IsNew).ToList();
        var newRuns = normal.Where(r => r.Def.IsNew).ToList();
        int baselinePass = baselineRuns.Count(r => r.ExitCode == ExitOk);
        int newPass = newRuns.Count(r => r.ExitCode == ExitOk);
        int oldReproduced = old.Count(r => r.ExitCode == ExitKnownIssue);
        bool toolError = runs.Any(r => r.ExitCode == ExitToolError || r.CommandError.Length > 0);
        var final = FormalSourceHashes(_root).ToArray();
        if (!initial.SequenceEqual(final) || runs.Any(r => !r.StdOut.Contains($"用例 {r.Def.Id}（") ||
            (r.ExitCode == ExitOk && !r.StdOut.Contains("结果：通过"))))
        {
            toolError = true;
            sourceChecks.Add("失败：运行期间输入发生变化或场景证据不完整");
            sourceOk = false;
        }
        bool hardFail = normal.Any(r => r.ExitCode != ExitOk)
                        || old.Any(r => r.ExitCode != ExitKnownIssue)
                        || !sourceOk;
        int exitCode = toolError ? ExitToolError
                     : hardFail ? ExitRegression
                     : old.Any() ? ExitKnownIssue
                     : ExitOk;

        var data = new {
            exitCode, sourceOk, initial, final, sourceChecks,
            cases = runs.Select(r => new {
                id = r.Def.Id, title = r.Def.Title, code = r.ExitCode,
                output = r.StdOut.Split('\n').Select(line => line.TrimEnd()).Where(line =>
                    !line.Contains("时序：") && !line.Contains("耗时：") && line.Length > 0),
                timeline = r.StdOut.Split('\n').Where(line => line.Contains("时序：")).Select(line => line.Trim()),
                error = r.CommandError + r.StdErr
            })
        };
        File.WriteAllText(Path.Combine(_reportDir, "results.json"),
            System.Text.Json.JsonSerializer.Serialize(data, new System.Text.Json.JsonSerializerOptions {
                WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            }), new UTF8Encoding(false));
        WriteReport(runs, sourceChecks, baselinePass, baselineRuns.Count, oldReproduced, old.Count,
            newPass, newRuns.Count, exitCode);
        Console.WriteLine();
        int baselineGroups = baselineRuns.Select(r => r.Def.Group).Distinct().Count();
        int allBaselineGroups = Cases.Where(c => !c.IsOldPhenomenon && !c.IsNew)
            .Select(c => c.Group).Distinct().Count();
        Console.WriteLine($"普通检查点用例：{baselinePass}/{baselineRuns.Count} 通过（原用例，适用 {baselineGroups}/{allBaselineGroups} 组）");
        if (newRuns.Count > 0)
            Console.WriteLine($"新增用例：{newPass}/{newRuns.Count} 通过（单列）");
        if (old.Count > 0) Console.WriteLine($"已登记旧现象：{oldReproduced}/{old.Count} 精确复现（单列）");
        Console.WriteLine($"接线/源码检查：{(_mode == RunMode.Baseline ? "不适用（基线）" : (sourceOk ? "通过" : "失败"))}");
        Console.WriteLine($"综合退出码：{exitCode}"
            + (exitCode == ExitKnownIssue ? "（仅因已登记旧现象精确复现，所有正常用例通过）" : ""));
        Console.WriteLine($"报告：{Path.Combine(_reportDir, "通用弹窗统一播报检查报告.txt")}");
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
        foreach (var arg in new[] { "--case", def.Id.ToString(), "--mode", _mode.ToString().ToLowerInvariant(), "--root", _root, "--source-set", _sourceSet })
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

    static int RunCase(int caseId)
    {
        var def = Cases.FirstOrDefault(c => c.Id == caseId);
        if (def == null)
        {
            Console.Error.WriteLine("未知用例：" + caseId);
            return ExitToolError;
        }

        Console.WriteLine($"用例 {def.Id}（检查点 {def.Group}）：{def.Title}");
        if (def.MigratedOnly && _mode == RunMode.Baseline)
        {
            Console.WriteLine("输入：本用例只在迁移后源码上检查 OnPopupAnnounce/GeneralPopup 新接线。");
            Console.WriteLine("预期：基线无这个事件和枚举项，单列不适用。");
            Console.WriteLine("结果：不适用（基线没有本批事件/接线）");
            return ExitOk;
        }

        try
        {
            ResetAll();
            switch (caseId)
            {
                case 101: Case101(); break;
                case 201: Case201(); break;
                case 301: Case301(); break;
                case 401: Case401(); break;
                case 501: Case501(); break;
                case 601: Case601(); break;
                case 701: Case701(); break;
                case 801: Case801(); break;
                case 802: Case802(); break;
                case 901: Case901(); break;
                case 902: Case902(); break;
                case 1001: Case1001(); break;
                case 1101: Case1101(); break;
                case 1102: Case1102(); break;
                case 1201: Case1201(); break;
                case 1301: Case1301(); break;
                case 1401: Case1401(); break;
                case 1402: Case1402(); break;
                case 1501: Case1501(); break;
                case 1502: Case1502(); break;
                case 1601: Case1601(); break;
                case 1602: Case1602(); break;
                case 1701: Case1701(); break;
                case 1801: Case1801(); break;
                case 1802: Case1802(); break;
                case 1803: Case1803(); break;
                case 1804: Case1804(); break;
                case 1901: Case1901(); break;
                case 1902: Case1902(); break;
                case 2008: Case2008(); break;
                case 2009: Case2009(); break;
                case 2010: Case2010(); break;
                case 2011: Case2011(); break;
                case 2012: Case2012(); break;
                case 2013: Case2013(); break;
                case 2101: case 2102: case 2103: case 2110: CheckPageOwner(caseId); break;
                case 2104: case 2105: case 2106: case 2107: CheckWindowRestart(caseId); break;
                case 2108: case 2109: CheckDelayedStart(caseId); break;
                case >= 2201 and <= 2219: CheckPopupDetails(caseId); break;
                case 3001: Case3001(); break;
                case 4001: Case4001(); break;
                case 4002: Case4002(); break;
                case 4003: Case4003(); break;
                case 4101: Case4101(); break;
                case 4102: Case4102(); break;
                case 4103: Case4103(); break;
                case 4104: Case4104(); break;
                case 4105: Case4105(); break;
                case 4106: Case4106(); break;
                case 4107: Case4107(); break;
                case 4108: Case4108(); break;
                case 4004: Case4004(); break;
                case 5001: Case5001(); break;
                case 5002: Case5002(); break;
                case 5003: Case5003(); break;
                case 5004: Case5004(); break;
                case 5005: Case5005(); break;
                case 5006: Case5006(); break;
                case 5007: Case5007(); break;
                case 5008: Case5008(); break;
                case 5009: Case5009(); break;
                case 5010: Case5010(); break;
                case 5012: Case5012(); break;
                case 5013: Case5013(); break;
                case >= 3101 and <= 3105: CheckLateDrop(caseId); break;
                default: throw new CaseFailure("没有为用例配置执行脚本。");
            }

            Need(Of("error").Count == 0, "替身或回调报告了错误");
            if (!_expectationSet) throw new InvalidOperationException("缺少用例预期");
            PrintCaseReport();
            if (def.IsOldPhenomenon)
            {
                Console.WriteLine($"结果：已复现登记待裁定现象（修前样例 {def.Sample:00}，退出2单列，不计普通通过）");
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
        CommTipsSpeaker.ResetForTest();
        WidgetTreeDumper.ResetForTest();
        _env = null;
        GameDBRuntime.ResetForTest();
        WkAccess.BM.UI.B1WidgetResolvers.ResetForTest();
        AchievementAnnouncer.Stop();
        WkUtils.ControlledPawn = null;
        WkUtils.World = null;
        BGU_DataUtil.Container = null;
        BGUFunctionLibraryCS.Hp = 0f;
        BGUFunctionLibraryCS.Mp = 0f;
        ConfirmSpeaker.Stop();
        _expectation = "";
        _expectationSet = false;
        _setupGameQueued = 0;
        _setupGameExecuted = 0;
    }
}
