using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using WkAccess.A11y;

internal static class Program
{
    static readonly List<string> Lines = new();
    static int _failures;

    static int Main(string[] args)
    {
        string? outPath = null, repo = null, source = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--out" && i + 1 < args.Length) outPath = args[++i];
            else if (args[i] == "--repo" && i + 1 < args.Length) repo = args[++i];
            else if (args[i] == "--source" && i + 1 < args.Length) source = args[++i];
        }
        try
        {
            RunGroup("F01 同一错误连续 100 次：只写首条，窗口过后汇总", FirstAndSuppressed);
            RunGroup("F02 不同功能/阶段互不吞并", DifferentKeys);
            RunGroup("F03 恢复后再次出错可重新写首条", RecoverThenFail);
            RunGroup("F04 并发 100 次只写首条", Concurrent);
            RunGroup("F05 负 TickCount 与回绕窗口", NegativeClock);
            RunGroup("F06 日志自身抛错不递归、不拖住调用方", LogThrows);
            RunGroup("F07 容量上限下不无限增长、不抛异常", BoundedCapacity);
            RunGroup("F08 不把异常消息/路径写进日志", NoSecrets);
            RunGroup("F09 交错故障不丢汇总", Interleaved);
            RunGroup("F10 并发采样与窗口更新顺序一致", SerializedClock);
            RunGroup("F11 满容量时淘汰最旧记录并保留汇总", Eviction);
            RunGroup("F12 真实明细和文本分支失败后可重试与退出", MenuProbe.Run);
            SourceChecks(repo, source);
            Lines.Add("");
            Lines.Add("检查结论：" + (_failures == 0 ? "通过" : "失败"));
            Lines.Add("失败项：" + _failures);
            string text = string.Join(Environment.NewLine, Lines) + Environment.NewLine;
            Console.Write(text);
            if (outPath != null)
            {
                string? dir = Path.GetDirectoryName(Path.GetFullPath(outPath));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(outPath, text, new UTF8Encoding(false));
            }
            return _failures == 0 ? 0 : 3;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("工具失败：" + ex.GetType().Name + ": " + ex.Message);
            return 4;
        }
    }

    static void RunGroup(string title, Action body)
    {
        Lines.Add(""); Lines.Add("## " + title);
        int before = _failures;
        try { body(); Lines.Add((_failures == before ? "PASS " : "FAIL ") + title); }
        catch (Exception ex) { Fail(title + " 异常：" + ex.GetType().Name + ": " + ex.Message); }
    }

    static void Reset(int now = 10000)
    {
        FailureLog.ResetForTests();
        FailureLog.SetClockForTests(() => 0);
        A11yLog.Clear();
        A11yLog.Throw = false;
        FailureLog.SetClockForTests(() => now);
    }

    static void Report(int n, string stage = "到达确认", string kind = "Unconfirmed")
    {
        for (int i = 0; i < n; i++)
            FailureLog.ReportCode("传送", "传送", stage, kind, "保留导航");
    }

    static void FirstAndSuppressed()
    {
        Reset();
        int now = 10000;
        FailureLog.SetClockForTests(() => now);
        Report(100);
        var logs = A11yLog.Lines;
        Check(logs.Length == 1, "100 次同类只产生 1 条首记");
        now += 30001;
        Report(1);
        logs = A11yLog.Lines;
        Check(logs.Length == 3, "下一窗口先汇总再写新首条");
        Check(logs.Any(x => x.Contains("另有=99次", StringComparison.Ordinal)), "汇总包含期间次数");
        Check(logs.Count(x => x.Contains("[故障] 模块=传送", StringComparison.Ordinal)) == 2, "首条在新窗口重新出现");
        Lines.Add("  日志=" + string.Join(" | ", logs));
    }

    static void DifferentKeys()
    {
        Reset();
        FailureLog.ReportCode("传送", "传送", "到达确认", "Unconfirmed", "保留导航");
        FailureLog.ReportCode("传送", "传送", "读取玩家", "missing-player", "保留路线");
        FailureLog.ReportCode("设置菜单", "读取条目", "条目文本", "NullReferenceException", "空文本");
        FailureLog.ReportCode("导航", "路线跟随", "读取玩家", "missing-player", "跳过本拍");
        Check(A11yLog.Lines.Length == 4, "四个不同键各自留有首条");
    }

    static void RecoverThenFail()
    {
        Reset();
        Report(10);
        FailureLog.Recover("传送", "传送", "到达确认", "已到达");
        var after = A11yLog.Lines;
        Check(after.Length == 3, "恢复写汇总与恢复记录");
        Check(after.Any(x => x.Contains("[故障汇总]", StringComparison.Ordinal) && x.Contains("另有=9次", StringComparison.Ordinal)), "恢复汇总计数");
        FailureLog.ReportCode("传送", "传送", "到达确认", "Failed", "保留导航");
        Check(A11yLog.Lines.Length == 4, "恢复后再次故障重新写首条");
    }

    static void Concurrent()
    {
        Reset();
        Parallel.For(0, 8, _ =>
        {
            for (int i = 0; i < 100; i++)
                FailureLog.ReportCode("导航", "路线跟随", "读取玩家", "missing-player", "跳过本拍");
        });
        Check(A11yLog.Lines.Length == 1, "8 线程各 100 次仍只有 1 条首记");
    }

    static void NegativeClock()
    {
        FailureLog.ResetForTests();
        A11yLog.Clear();
        int start = int.MaxValue - 100;
        int now = start;
        FailureLog.SetClockForTests(() => now);
        FailureLog.ReportCode("传送", "传送", "到达确认", "Unconfirmed", "保留导航");
        now = unchecked(int.MaxValue + 1000);
        FailureLog.ReportCode("传送", "传送", "到达确认", "Unconfirmed", "保留导航");
        Check(A11yLog.Lines.Length == 1, "负 TickCount 跨零仍按单调窗口抑制");
        now = unchecked(start + 30001);
        FailureLog.ReportCode("传送", "传送", "到达确认", "Unconfirmed", "保留导航");
        Check(A11yLog.Lines.Length == 3, "跨零超过窗口后汇总并重新首记");
    }

    static void LogThrows()
    {
        Reset();
        A11yLog.Throw = true;
        try
        {
            Report(1000);
            A11yLog.Throw = false;
            Lines.Add("  PASS 日志异常未抛到调用方");
        }
        catch (Exception ex)
        {
            A11yLog.Throw = false;
            Fail("日志异常被抛到调用方：" + ex.GetType().Name);
        }
    }

    static void BoundedCapacity()
    {
        Reset();
        for (int i = 0; i < 300; i++)
            FailureLog.ReportCode("模块" + i, "动作", "阶段", "类型", "备用");
        Check(A11yLog.Lines.Length == 300, "300 个不同键不抛异常");
        Report(100);
        Check(A11yLog.Lines.Length == 301, "容量挤压后仍只写一次新首条");
    }

    static void Interleaved()
    {
        Reset();
        int now = 0;
        FailureLog.SetClockForTests(() => now);
        Report(100);
        now = 30000;
        Report(1, "其他阶段");
        now++;
        Report(1);
        Check(A11yLog.Lines.Count(x => x.Contains("另有=99次")) == 1, "另一类错误跨窗不丢前一类汇总");
        Check(A11yLog.Lines.Count(x => x.Contains("[故障]")) == 3, "两个窗口加另一类共三条首记");
    }

    static void SerializedClock()
    {
        Reset();
        // 旧实现若在锁外取时间，暂停先取样的线程，让晚 1ms 的线程先入账。
        var gate = typeof(FailureLog).GetField("Lock",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        using var sampled = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        int calls = 0;
        FailureLog.SetClockForTests(() =>
        {
            if (Interlocked.Increment(ref calls) != 1) return 101;
            bool locked = Monitor.IsEntered(gate);
            sampled.Set();
            if (!locked && !resume.Wait(3000)) throw new TimeoutException();
            return 100;
        });
        var first = Task.Run(() => Report(1));
        try
        {
            if (!sampled.Wait(3000)) throw new TimeoutException();
            Report(1);
        }
        finally { resume.Set(); first.GetAwaiter().GetResult(); }
        Check(calls == 2 && A11yLog.Lines.Length == 1, "相隔一毫秒的并发错误只记一次");
    }

    static void Eviction()
    {
        foreach (int start in new[] { 0, int.MaxValue - 60 })
        {
            Reset();
            int now = start;
            FailureLog.SetClockForTests(() => now);
            for (int i = 0; i < 128; i++, now = unchecked(now + 1))
                Report(i == 0 ? 3 : 1, "k" + i);
            A11yLog.Clear();
            Report(1, "overflow");
            Report(1, "k127");
            Report(1, "k0");
            string[] lines = A11yLog.Lines;
            Check(lines.Count(x => x.Contains("阶段=k0 ") && x.Contains("另有=2次")) == 1,
                "容量淘汰前保留被压制次数");
            Check(lines.Count(x => x.Contains("[故障]") && x.Contains("阶段=k0 ")) == 1
                && !lines.Any(x => x.Contains("阶段=k127 ")), "满容量淘汰最旧键而非最新键");
        }
    }

    static void NoSecrets()
    {
        Reset();
        var ex = new InvalidOperationException(@"C:\Users\someone\存档.sav 读屏全文 机密路径");
        FailureLog.Report("传送", "传送", "到达确认", ex, "保留导航");
        var text = string.Join("\n", A11yLog.Lines);
        Check(!text.Contains("someone", StringComparison.Ordinal) && !text.Contains("机密", StringComparison.Ordinal), "异常消息未进入日志");
        Check(text.Contains("InvalidOperationException", StringComparison.Ordinal), "只记录异常类型");
    }

    static void SourceChecks(string? repo, string? source)
    {
        Lines.Add(""); Lines.Add("## 实际调用链源码检查");
        if (string.IsNullOrEmpty(repo)) { Fail("缺少 --repo"); return; }
        string w = Path.Combine(repo, "csharp", "WkAccess");
        string teleport = File.ReadAllText(Path.Combine(w, "BM", "Navigation", "TeleportHelper.cs"));
        string route = File.ReadAllText(Path.Combine(w, "BM", "Navigation", "RouteFollower.cs"));
        string menu = File.ReadAllText(Path.Combine(w, "A11yMod", "SettingsMenu.cs"));
        Check(teleport.Contains("FailureLog.ReportCode(\"传送\"", StringComparison.Ordinal)
              && teleport.Contains("FailureLog.Recover(\"传送\"", StringComparison.Ordinal),
            "传送链：失败首记 + 确认到达恢复");
        Check(route.Contains("FailureLog.ReportCode(\"导航\"", StringComparison.Ordinal)
              && route.Contains("FailureLog.Recover(\"导航\"", StringComparison.Ordinal),
            "导航链：读取角色失败首记 + 恢复");
        Check(menu.Contains("FailureLog.Report(\"设置菜单\"", StringComparison.Ordinal)
              && menu.Contains("FailureLog.Recover(\"设置菜单\"", StringComparison.Ordinal),
            "菜单链：条目文本异常首记 + 恢复");
        string speech = File.ReadAllText(Path.Combine(w, "A11y", "PassiveSpeech.cs"));
        string nvda = File.ReadAllText(Path.Combine(w, "A11y", "NvdaDirect.cs"));
        Check(speech.Contains("1717", StringComparison.Ordinal)
              && speech.Contains("1223", StringComparison.Ordinal)
              && nvda.Contains("1717", StringComparison.Ordinal)
              && nvda.Contains("1223", StringComparison.Ordinal),
            "读屏链沿用现有 1717/1223 分因日志与备用通道");
        if (!string.IsNullOrEmpty(source) && File.Exists(source))
        {
            string text = File.ReadAllText(source);
            Check(text.Contains("A11yLog.Warning($\"[故障]", StringComparison.Ordinal),
                "编译所用 FailureLog 保留首条日志");
        }
        Lines.Add("  源码根=" + w);
    }

    static void Check(bool condition, string name)
    {
        if (condition) Lines.Add("  PASS " + name);
        else Fail(name);
    }

    static void Fail(string name)
    {
        _failures++;
        Lines.Add("  FAIL " + name);
    }
}
