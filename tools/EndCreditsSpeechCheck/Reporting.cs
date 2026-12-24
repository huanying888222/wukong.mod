using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using WkAccess.A11y.EndCreditsProbe;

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

    static string DescribeBlocks()
    {
        var parts = new List<string>();
        foreach (var e in Sim.Snapshot())
        {
            if (e.Kind is "tolk-held" or "tolk-suppressed" or "tolk-silence" or "tolk-hold-begin" or "tolk-hold-end" or "tolk-hold-abandon")
                parts.Add($"{e.Kind}" + (e.Text.Length > 0 ? $"={e.Text}" : "") + (e.Detail.Length > 0 ? $"({e.Detail})" : ""));
        }
        return string.Join("；", parts);
    }

    static void PrintCaseReport()
    {
        Console.WriteLine("  输入：" + JoinOrNone(Of("input").Select(e => e.Detail)));
        Console.WriteLine("  预期：" + (_expectationSet ? _expectation : "（未填写）"));
        Console.WriteLine("  实际文字与顺序（成功送达）：" + JoinOrNone(DeliveryDetails()));
        Console.WriteLine("  模块事件：" + JoinOrNone(TextsOf("endcredits-event")));
        Console.WriteLine("  第二旁听：" + JoinOrNone(TextsOf("endcredits-bystander")));
        Console.WriteLine("  路由/实际SpeechSource：" + JoinOrNone(RouteDetails())
            + (_mode == RunMode.Baseline ? "（基线没有 EndCredits 接线，预期为空）" : ""));
        Console.WriteLine("  模拟直连开始：" + JoinOrNone(TextsOf("direct-enter")));
        Console.WriteLine("  模拟直连结果：" + JoinOrNone(Of("direct-result").Select(e => $"{e.Text}={e.Result}（返回码 {e.Detail}）")));
        Console.WriteLine("  Tolk 实收：" + JoinOrNone(Of("tolk-receive").Select(e => $"{e.Text}[interrupt={e.Interrupt},bypassBannerHold={e.BypassBannerHold}]")));
        Console.WriteLine("  拦截/暂存/静音：" + DescribeBlocks());
        Console.WriteLine("  任务登记：注册 " + GameFrameTick.RegisterCount + "，注销 " + GameFrameTick.UnregisterCount + "，活动 " + GameFrameTick.ActiveCount);
        Console.WriteLine("  播放状态：started=" + Started + "，idx=" + Index + "，lastSent=" + LastSent + "，speechChars=" + SpeechChars);
        Console.WriteLine("  被动队列：" + JoinOrNone(PassiveQueue()));
        Console.WriteLine("  时序：" + JoinOrNone(Timeline()));
    }

    static void WriteReport(List<CaseRun> runs, List<string> sourceChecks, int normalPass, int normalTotal,
        int knownRepro, int knownTotal, int exitCode)
    {
        var sb = new StringBuilder();
        sb.AppendLine("片尾演职表统一播报检查报告");
        sb.AppendLine("第三阶段第 3 项第六批：" + (_mode == RunMode.Baseline ? "修改前行为基线" : "迁移后行为与新接线检查"));
        sb.AppendLine("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine("模式：" + _mode);
        sb.AppendLine("正式源码根：" + _root);
        sb.AppendLine("测试程序集：" + typeof(Program).Assembly.Location);
        sb.AppendLine("测试程序集 SHA-256：" + FileSha256(typeof(Program).Assembly.Location));
        sb.AppendLine("说明：直接编译正式 EndCreditsAnnouncer、EndCreditsCatalog、GSUIPagePropWatch、SpeechRouter、PassiveSpeech、BannerHold、ReflectCache；");
        sb.AppendLine("      ModMain 不整份运行，从传入根目录提取片尾接线与退订原句后编译执行；GameFrameTick、页面/目录、Tolk/NVDA 为模拟边界。");
        sb.AppendLine("正式源码 SHA-256：");
        foreach (var line in FormalSourceHashes(_root)) sb.AppendLine("  " + line);
        sb.AppendLine();
        sb.AppendLine("一、用例结果");
        foreach (int g in runs.Select(r => r.Def.Group).Distinct().Order())
        {
            sb.AppendLine($"检查点 {g:00}：");
            foreach (var r in runs.Where(r => r.Def.Group == g))
            {
                string mark = !r.Def.Applicable ? "不适用（基线无本批接线）"
                    : r.Def.KnownIssue && r.ExitCode == ExitKnownIssue ? "已复现旧现象（退出2单列）"
                    : r.ExitCode == ExitOk ? "通过" : "失败";
                sb.AppendLine($"  用例 {r.Def.Id} [{mark}] {r.Def.Title}");
                if (r.ExitCode != ExitOk && r.ExitCode != ExitKnownIssue)
                    sb.AppendLine("      " + r.StdOut.Split('\n').FirstOrDefault(line => line.StartsWith("结果："))?.Trim());
                if (r.CommandError.Length > 0) sb.AppendLine("      执行错误：" + r.CommandError);
            }
        }
        sb.AppendLine();
        sb.AppendLine($"普通检查点用例：{normalPass}/{normalTotal} 通过");
        if (knownTotal > 0) sb.AppendLine($"已登记旧现象：{knownRepro}/{knownTotal} 精确复现（单列）");
        sb.AppendLine($"综合退出码：{exitCode}" + (exitCode == ExitKnownIssue ? "（仅因已登记旧现象精确复现；正常检查点全部通过）" : ""));
        sb.AppendLine();
        sb.AppendLine("二、接线与源码检查");
        foreach (var line in sourceChecks) sb.AppendLine("  " + line);
        sb.AppendLine();
        sb.AppendLine("三、ModMain 实际提取片段");
        sb.AppendLine(ModMainEndCreditsSnippet.ExtractedText());
        sb.AppendLine("四、每个用例的输入、预期、实际文字与各层次数");
        foreach (var r in runs)
        {
            sb.AppendLine();
            sb.AppendLine($"用例 {r.Def.Id}（检查点 {r.Def.Group}）：{r.Def.Title}");
            sb.AppendLine(r.StdOut);
            if (r.StdErr.Length > 0) sb.AppendLine("[stderr] " + r.StdErr);
            sb.AppendLine($"退出码：{r.ExitCode}，耗时：{r.ElapsedMs}ms");
        }
        File.WriteAllText(Path.Combine(_reportDir, "片尾演职表统一播报检查报告.txt"), sb.ToString(), new UTF8Encoding(false));
    }

    static string CaptureGitState()
    {
        var repo = Path.GetFullPath(Path.Combine(_root, "..", ".."));
        var sb = new StringBuilder();
        sb.AppendLine("正式源码根：" + _root);
        sb.AppendLine("仓库查找位置：" + repo);
        if (!Directory.Exists(Path.Combine(repo, ".git")) && !File.Exists(Path.Combine(repo, ".git")))
        {
            sb.AppendLine("源码根不在独立 Git 仓库（快照或反向临时副本），跳过 git 状态采集。");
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
                    FileName = "git", WorkingDirectory = repo, RedirectStandardOutput = true,
                    RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
                };
                psi.ArgumentList.Add("--no-pager"); psi.ArgumentList.Add("-c"); psi.ArgumentList.Add("core.quotepath=false");
                foreach (var arg in args.Split(' ', StringSplitOptions.RemoveEmptyEntries)) psi.ArgumentList.Add(arg);
                using var p = Process.Start(psi) ?? throw new InvalidOperationException("git 未启动");
                var so = p.StandardOutput.ReadToEnd();
                var se = p.StandardError.ReadToEnd();
                p.WaitForExit(15000);
                sb.Append(so);
                if (se.Length > 0) sb.AppendLine("[stderr] " + se);
            }
            catch (Exception ex) { sb.AppendLine("无法取得：" + ex.GetType().Name + ": " + ex.Message); }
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
            "ModMain.cs", "A11y\\SpeechRouter.cs", "A11y\\PassiveSpeech.cs", "A11y\\BannerHold.cs",
            "BM\\UI\\EndCreditsAnnouncer.cs", "BM\\UI\\EndCreditsCatalog.cs",
            "A11yMod\\Patches\\GSUIPagePropWatch.cs", "A11yMod\\GameFrameTick.cs",
            "A11y\\A11yTolk.cs", "A11y\\NvdaDirect.cs",
        })
        {
            var path = Path.Combine(root, rel);
            yield return File.Exists(path) ? rel + " | " + FileSha256(path) : rel + " | 不存在";
        }
    }
}