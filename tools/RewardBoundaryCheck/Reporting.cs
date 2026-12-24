using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using WkAccess.A11y.PopupProbe;

namespace WkAccess.A11y;

public static partial class Program
{
    static void PrintRun(CaseRun run)
    {
        Console.WriteLine();
        Console.WriteLine($"==== 用例 {run.Def.Id}（检查点 {run.Def.Group}）{run.Def.Title} ====");
        if (run.CommandError.Length > 0) Console.WriteLine("无法执行：" + run.CommandError);
        Console.Write(run.StdOut);
        if (run.StdErr.Length > 0) Console.Write(run.StdErr);
        Console.WriteLine($"退出码：{run.ExitCode}，耗时：{run.ElapsedMs}ms");
    }

    static string DescribeQueueAndBlocks()
    {
        var parts = new List<string>();
        foreach (var e in Sim.Snapshot())
        {
            if (e.Kind is "tolk-held" or "tolk-suppressed" or "tolk-hold-begin" or "tolk-hold-end" or "tolk-hold-abandon")
            {
                parts.Add($"{e.Kind}" + (e.Text.Length > 0 ? $"={e.Text}" : "")
                          + (e.Detail.Length > 0 ? $"({e.Detail})" : ""));
            }
            else if (e.Kind == "log" && (e.Detail.Contains("静音闸挡下", StringComparison.Ordinal)
                                         || e.Detail.Contains("直连开口失败", StringComparison.Ordinal)
                                         || e.Detail.Contains("退回老路补念", StringComparison.Ordinal)
                                         || e.Detail.Contains("哨子通道停用", StringComparison.Ordinal)
                                         || e.Detail.Contains("按主动打断处理", StringComparison.Ordinal)
                                         || e.Detail.Contains("未登记的播报来源", StringComparison.Ordinal)))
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
        Console.WriteLine("  实际文字与顺序（成功送达）：" + JoinOrNone(DeliveryDetails()));
        Console.WriteLine("  复查调用：" + JoinOrNone(TextsOf("history-call")));
        Console.WriteLine("  复查保留：" + JoinOrNone(TextsOf("history-add")));
        Console.WriteLine("  事件发布/旁听：" + (_mode == RunMode.Migrated
            ? JoinOrNone(TextsOf("popup-event"))
            : "不适用（基线没有 OnPopupAnnounce）"));
        Console.WriteLine("  第二旁听：" + (_mode == RunMode.Migrated
            ? JoinOrNone(TextsOf("popup-bystander"))
            : "不适用（基线没有 OnPopupAnnounce）"));
        var routes = RouteDetails();
        Console.WriteLine("  模块处理/实际SpeechSource：" + JoinOrNone(routes)
            + (_mode == RunMode.Baseline ? "（基线没有 GeneralPopup 接线；若有记录仅来自旧三批实际提取片段）" : ""));
        Console.WriteLine("  排队/拦截：" + DescribeQueueAndBlocks());
        Console.WriteLine("  模拟直连开始：" + JoinOrNone(TextsOf("direct-enter")));
        Console.WriteLine("  模拟直连结果：" + JoinOrNone(Of("direct-result").Select(e =>
            $"{e.Text}={e.Result}（返回码 {e.Detail}）")));
        Console.WriteLine("  Tolk 实收：" + JoinOrNone(Of("tolk-receive").Select(e =>
            $"{e.Text}[interrupt={e.Interrupt},bypassSuppress={e.BypassSuppress},bypassBannerHold={e.BypassBannerHold}]")));
        Console.WriteLine("  静音与暂存次数："
            + $"tolk-suppressed={Of("tolk-suppressed").Count}，"
            + $"tolk-held={Of("tolk-held").Count}，"
            + $"tolk-hold-begin={Of("tolk-hold-begin").Count}，"
            + $"tolk-hold-end={Of("tolk-hold-end").Count}，"
            + $"tolk-hold-abandon={Of("tolk-hold-abandon").Count}");
        Console.WriteLine("  执行/排队证据："
            + $"game-queued={Of("game-queued").Count}，"
            + $"game-executed={Of("game-executed").Count}，"
            + "snapshot=" + JoinOrNone(Of("snapshot").Select(e => e.Detail)));
        Console.WriteLine("  时序：" + JoinOrNone(Timeline()));
        Console.WriteLine("  次数统计："
            + $"popup-event={Of("popup-event").Count}，"
            + $"popup-bystander={Of("popup-bystander").Count}，"
            + $"popup-route={Of("popup-route").Count}，"
            + $"history-call={Of("history-call").Count}，"
            + $"history-add={Of("history-add").Count}，"
            + $"direct-enter={Of("direct-enter").Count}，"
            + $"direct-result={Of("direct-result").Count}，"
            + $"tolk-receive={Of("tolk-receive").Count}，"
            + $"tolk-held={Of("tolk-held").Count}，"
            + $"tolk-suppressed={Of("tolk-suppressed").Count}，"
            + $"game-queued={Of("game-queued").Count}，"
            + $"game-executed={Of("game-executed").Count}，"
            + $"drop-publish={Of("drop-publish").Count}，"
            + $"progress-event={Of("progress-event").Count}，"
            + $"commtips-query={Of("commtips-query").Count}");
    }

    static void WriteReport(
        List<CaseRun> runs,
        List<string> sourceChecks,
        int normalPass,
        int normalTotal,
        int oldReproduced,
        int oldTotal,
        int newPass,
        int newTotal,
        int exitCode)
    {
        var sb = new StringBuilder();
        sb.AppendLine("通用弹窗统一播报检查报告");
        sb.AppendLine("第三阶段第 3 项第四批：" + (_mode == RunMode.Baseline ? "修改前行为基线" : "迁移后行为与新接线检查"));
        sb.AppendLine("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine("模式：" + _mode);
        sb.AppendLine("正式源码根：" + _root);
        sb.AppendLine("测试程序集：" + typeof(Program).Assembly.Location);
        sb.AppendLine("测试程序集 SHA-256：" + FileSha256(typeof(Program).Assembly.Location));
        sb.AppendLine("分支 / HEAD / 工作区状态：见同目录 git-state.txt。");
        sb.AppendLine($"说明：源集合 {_sourceSet}；直接编译正式 PopupSpeaker 文件：{string.Join("、", PopupSourceFilesForSet(_sourceSet))}；"
                      + "以及 GuidePopboxSpeaker、ReflectCache、SpeechRouter、PassiveSpeech、BannerHold；");
        sb.AppendLine("      ModMain 不整份运行，从传入根目录 ModMain.cs 提取字段、Init 接线和 DeInit 退订原句后编译执行。");
        sb.AppendLine("      UIManager、页面对象、控件树、游戏线程队列、Tolk/NVDA、CommTips 去重替身均为模拟环境。");
        sb.AppendLine("正式源码 SHA-256：");
        foreach (var line in FormalSourceHashes(_root)) sb.AppendLine("  " + line);
        sb.AppendLine();
        sb.AppendLine("一、用例结果（含回调、页面防重、控件和特殊卡片保护）");
        foreach (int g in runs.Where(r => !r.Def.IsOldPhenomenon).Select(r => r.Def.Group).Distinct().Order())
        {
            var groupRuns = runs.Where(r => r.Def.Group == g).ToList();
            if (groupRuns.Count == 0) continue;
            sb.AppendLine($"检查点 {g:00}：");
            foreach (var r in groupRuns)
            {
                string mark;
                if (!r.Def.Applicable) mark = "不适用（基线无本批接线）";
                else if (r.ExitCode == ExitOk) mark = "通过";
                else if (r.ExitCode == ExitKnownIssue) mark = "已复现旧现象";
                else mark = "失败";
                sb.AppendLine($"  用例 {r.Def.Id} [{mark}] {r.Def.Title}");
                if (r.ExitCode != ExitOk && r.ExitCode != ExitKnownIssue)
                    sb.AppendLine("      " + r.StdOut.Split('\n').FirstOrDefault(line => line.StartsWith("结果：失败"))?.Trim());
                if (r.CommandError.Length > 0) sb.AppendLine("      执行错误：" + r.CommandError);
            }
        }
        if (oldTotal > 0) sb.AppendLine("旧现象（固定输入，不计普通通过）：");
        foreach (var r in runs.Where(r => r.Def.IsOldPhenomenon))
        {
            var mark = r.ExitCode == ExitKnownIssue ? "已精确复现（退出2）" : r.ExitCode == ExitOk ? "未复现（需查原因）" : "异常";
            sb.AppendLine($"  用例 {r.Def.Id} [样例 {r.Def.Sample:00} {mark}] {r.Def.Title}");
            if (r.ExitCode != ExitKnownIssue)
                sb.AppendLine("      " + r.StdOut.Split('\n').FirstOrDefault(line => line.StartsWith("结果："))?.Trim());
        }
        sb.AppendLine();
        sb.AppendLine($"普通检查点用例：{normalPass}/{normalTotal} 通过（原用例）");
        if (newTotal > 0)
            sb.AppendLine($"新增用例：{newPass}/{newTotal} 通过（单列）");
        if (oldTotal > 0) sb.AppendLine($"已登记旧现象：{oldReproduced}/{oldTotal} 精确复现（单列）");
        sb.AppendLine($"综合退出码：{exitCode}"
            + (exitCode == ExitKnownIssue ? "（仅因已登记旧现象精确复现；正常检查点全部通过）" : ""));
        sb.AppendLine();
        sb.AppendLine("二、接线与源码检查");
        foreach (var line in sourceChecks) sb.AppendLine("  " + line);
        sb.AppendLine();
        sb.AppendLine("三、ModMain 实际提取片段");
        sb.AppendLine(ModMainPopupSnippet.ExtractedText());
        sb.AppendLine("四、每个用例的输入、预期、实际文字与各层次数");
        foreach (var r in runs)
        {
            sb.AppendLine();
            sb.AppendLine($"用例 {r.Def.Id}（检查点 {r.Def.Group}）：{r.Def.Title}");
            sb.AppendLine(r.StdOut);
            if (r.StdErr.Length > 0) sb.AppendLine("[stderr] " + r.StdErr);
            sb.AppendLine($"退出码：{r.ExitCode}，耗时：{r.ElapsedMs}ms");
        }
        File.WriteAllText(Path.Combine(_reportDir, "通用弹窗统一播报检查报告.txt"), sb.ToString(), new UTF8Encoding(false));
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
            sb.AppendLine("-- " + label + " --");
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
            @"BM\Features\Reward\RewardRules.cs",
            @"A11yMod\Features\Reward\AchievementSpeechPolicy.cs",
            @"A11yMod\Features\Reward\ChapterCardSpeechPolicy.cs",
            @"A11yMod\Features\Reward\DropSpeechPolicy.cs",
            @"A11yMod\Features\Reward\GourdReplyPolicy.cs",
            @"A11yMod\Features\Reward\GuideTipSpeechPolicy.cs",
            @"A11yMod\Features\Reward\PopupTextPolicy.cs",
            @"A11yMod\Features\Reward\ProgressRewardPolicy.cs",
            @"A11yMod\Features\Reward\RewardComposition.cs",
            @"BM\UI\GuideTipSpeaker.cs",
            @"BM\UI\AchievementAnnouncer.cs",
            @"BM\UI\AchievementNameFallback.cs",
            @"BM\UI\DescText.cs",
            @"BM\UI\ConfirmSpeaker.cs",
            @"BM\Features\Reward\GuideTipGroupReader.cs",
            "A11y\\ReflectCache.cs", "A11y\\PassiveSpeech.cs", "A11y\\BannerHold.cs",
            "A11y\\SpeechRouter.cs", "BM\\UI\\GuidePopboxSpeaker.cs",
            @"BM\Features\Page\PageGuidePopboxReader.cs",
            @"BM\Features\Page\PageContracts.cs",
            @"A11yMod\Features\Page\PageItemFocusPolicy.cs",
            @"BM\UI\BagItemTracker.cs",
            @"A11yMod\Features\Page\PageGuidePopboxPolicy.cs",
            @"A11yMod\Features\Page\PageGuidePopboxPresenter.cs",
            "BM\\UI\\CommTipsSpeaker.cs", "BM\\UI\\BenchMarkPage.cs", "A11yMod\\BenchMarkAnnouncer.cs", "A11yMod\\SettingsMenu.cs", "ModMain.cs",
        })
        {
            yield return rel + " | " + SourceFileSha256(root, rel);
        }
        foreach (var rel in PopupSourceRelativePaths())
        {
            yield return rel + " | " + SourceFileSha256(root, rel);
        }
    }
}
