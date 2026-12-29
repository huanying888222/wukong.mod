using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using WkAccess.BM;
using Timer = WkAccess.BM.Timer;

namespace WkAccess.SceneClockCheck;

internal static partial class Program
{
    const string K = "keyboard", M = "mouse", X = "xinput", S = "scene";
    static readonly string[] InputNames = { K, M, X };
    static readonly string[] SceneNames =
        { "battleDamage", "soundHint", "cg", "chapterCard", "tipsSpeaker", "loadingAnnouncer", "defeat", "defeatBanner", "scene" };
    // 失败次数 1..8 对应的下一次等待：1/2/4/8/16/30/30/30 秒。
    static readonly long[] Waits = { 0, 1000, 2000, 4000, 8000, 16000, 30000, 30000, 30000 };

    static readonly List<string> Lines = new();
    static readonly List<string> Current = new();
    static int _pass, _fail, _scenarioPass, _scenarioFail, _scenarioSkip, _scenarioCount;
    static bool _currentSkipped;
    static string _modRoot = "";
    static string _runId = "";
    static DateTime _started;

    static int Main(string[] args)
    {
        string reportRoot = "";
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--report-root": reportRoot = args[++i]; break;
                case "--mod-root": _modRoot = args[++i]; break;
                case "--run-id": _runId = args[++i]; break;
                case "--has-real-clock": i++; break;
                default: break;
            }
        }
        _started = DateTime.UtcNow;
        if (string.IsNullOrEmpty(reportRoot)) reportRoot = Path.Combine(Directory.GetCurrentDirectory(), "SceneClockCheck-report");
        Directory.CreateDirectory(reportRoot);
        if (string.IsNullOrEmpty(_modRoot)) _modRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "csharp", "WkAccess"));

        Lines.Add("SceneClockCheck 场景计时兼容性专项报告");
        Lines.Add("运行编号：" + (_runId.Length > 0 ? _runId : "(none)"));
        Lines.Add("开始时间(UTC)：" + _started.ToString("yyyy-MM-dd HH:mm:ss"));
        Lines.Add("正式源码根：" + _modRoot);
        Lines.Add("链接的正式源码（整份直接编译）：BM/GameplayReadiness.cs、BM/SceneMonitor.Gameplay.cs、BM/SceneMonitor.Polling.cs、A11y/Runtime/MonotonicClock.cs（若存在）");
        Lines.Add("原样抽取：BM/SceneMonitor.cs 的 Start/Stop、场景切换、玩家就绪、暂停 → 临时 SceneLifecycle.g.cs");
        Lines.Add("时钟注入：WkAccess.BM.Environment.TickCount=SimEnv.TickCountValue；WkAccess.BM.MonotonicClock.Now=SimEnv.MonoMs；AttackAlertMonitor.NowMs=SimEnv.AlertMs");
        Lines.Add("");

        RunAll();
        EntryScenarios();

        Lines.Add("");
        Lines.Add($"TOTAL scenarios={_scenarioCount} pass={_scenarioPass} fail={_scenarioFail} skip={_scenarioSkip} assertions_pass={_pass} assertions_fail={_fail}");
        Lines.Add(_fail == 0 ? "RESULT: PASS" : "RESULT: FAIL");
        Lines.Add("结束时间(UTC)：" + DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss") + "，真实耗时(ms)=" + (long)(DateTime.UtcNow - _started).TotalMilliseconds);
        var report = Path.Combine(reportRoot, "SceneClockCheck-报告.txt");
        File.WriteAllText(report, string.Join("\n", Lines) + "\n", new UTF8Encoding(false));
        Console.WriteLine(string.Join("\n", Lines.Skip(Math.Max(0, Lines.Count - 4))));
        return _fail == 0 ? 0 : 3;
    }

    static void RunAll()
    {
        // ── A 首次初始化与系统计时边界回放 ────────────────────────────────
        Scenario("A01", "开机第24天（正数 TickCount）首次初始化：三个输入组 + 场景组全部订阅", () =>
        {
            SimEnv.TickCountValue = Day(24);
            SceneMonitor.Start();
            FireActive(5000);
            CheckInitialAll("第24天正数");
            Note($"TickCount={SimEnv.TickCountValue} MonoMs=5000");
        });
        Scenario("A02", "开机第25天（负数 TickCount）首次初始化：三个输入组", () =>
        {
            SimEnv.TickCountValue = Day(25);
            SceneMonitor.Start();
            FireActive(5000);
            foreach (var n in InputNames)
                Check(Probe.Count(n) == 1, $"day25 负数：输入订阅组 {n} 应在首次心跳执行一次（实际 {Probe.Count(n)}）");
            Note($"TickCount={SimEnv.TickCountValue} MonoMs=5000");
        });
        Scenario("A03", "开机第25天（负数 TickCount）首次初始化：场景订阅组 + 攻击预警", () =>
        {
            SimEnv.TickCountValue = Day(25);
            SceneMonitor.Start();
            FireActive(5000);
            foreach (var n in SceneNames)
                Check(Probe.Count(n) == 1, $"day25 负数：场景订阅组 {n} 应在首次心跳执行一次（实际 {Probe.Count(n)}）");
            Check(Probe.Count("attackAlert") == 1, $"day25 负数：攻击预警初始订阅应执行一次（实际 {Probe.Count("attackAlert")}）");
            Note($"TickCount={SimEnv.TickCountValue} MonoMs=5000");
        });
        Scenario("A04", "开机第30天（负数 TickCount）首次初始化：输入 + 场景", () =>
        {
            SimEnv.TickCountValue = Day(30); SceneMonitor.Start(); FireActive(5000);
            CheckInitialAll("第30天负数");
            Note($"TickCount={SimEnv.TickCountValue}");
        });
        Scenario("A05", "开机第49天（负数 TickCount）首次初始化：输入 + 场景", () =>
        {
            SimEnv.TickCountValue = Day(49); SceneMonitor.Start(); FireActive(5000);
            CheckInitialAll("第49天负数");
            Note($"TickCount={SimEnv.TickCountValue}");
        });
        Scenario("A06", "开机第50天（回绕后正数 TickCount）首次初始化：输入 + 场景", () =>
        {
            SimEnv.TickCountValue = Day(50); SceneMonitor.Start(); FireActive(5000);
            CheckInitialAll("第50天回绕后正数");
            Note($"TickCount={SimEnv.TickCountValue}");
        });
        Scenario("A07", "int.MaxValue 正边界首次初始化：输入 + 场景", () =>
        {
            SimEnv.TickCountValue = int.MaxValue; SceneMonitor.Start(); FireActive(5000);
            CheckInitialAll("int.MaxValue");
        });
        Scenario("A08", "运行期间 int.MaxValue→int.MinValue 回绕后，失败重试仍按单调时钟到期", () =>
        {
            SimEnv.TickCountValue = int.MaxValue;
            Probe.SetSubscribed(K, false);
            SimEnv.MonoMs = 5000;
            SceneMonitor.Start();
            FireActive(5000);
            Check(Probe.Count(K) == 1, $"int.MaxValue 首次心跳：键盘应第 1 次尝试（实际 {Probe.Count(K)}）");
            SimEnv.TickCountValue = unchecked(int.MaxValue + 1000); // 有符号回绕后的真实值
            FireActive(6000);
            Check(Probe.Count(K) == 2, $"int.MaxValue→int.MinValue 回绕后的 1000ms 到期：键盘应第 2 次尝试（实际 {Probe.Count(K)}）");
            SimEnv.TickCountValue = unchecked(int.MaxValue + 3000);
            FireActive(8000);
            Check(Probe.Count(K) == 3, $"回绕后第 2 档 2000ms 到期：键盘应第 3 次尝试（实际 {Probe.Count(K)}）");
            Note($"回绕后 TickCount={unchecked(int.MaxValue + 1000)} MonoMs=6000");
        });
        Scenario("A09", "int.MinValue 附近（负数 TickCount）首次初始化：输入 + 场景", () =>
        {
            SimEnv.TickCountValue = unchecked(int.MinValue + 500);
            SceneMonitor.Start(); FireActive(5000);
            CheckInitialAll("int.MinValue 附近");
            Note($"TickCount={SimEnv.TickCountValue}");
        });
        Scenario("A10", "系统计时从 -1 回到 0：回绕期间失败重试正常到期", () =>
        {
            SimEnv.TickCountValue = -1;
            Probe.SetSubscribed(K, false);
            SceneMonitor.Start();
            FireActive(5000);
            Check(Probe.Count(K) == 1, $"TickCount=-1 首次心跳：键盘应第 1 次尝试（实际 {Probe.Count(K)}）");
            SimEnv.TickCountValue = 0; // 系统计时从 -1 回到 0
            FireActive(6000);
            Check(Probe.Count(K) == 2, $"TickCount 0 且单调 6000：1000ms 档到期应第 2 次尝试（实际 {Probe.Count(K)}）");
            SimEnv.TickCountValue = 2998;
            FireActive(7999);
            Check(Probe.Count(K) == 2, $"2000ms 档到期前 1ms 不得重试（实际 {Probe.Count(K)}）");
            SimEnv.TickCountValue = 2999;
            FireActive(8000);
            Check(Probe.Count(K) == 3, $"2000ms 档恰好到期应第 3 次尝试（实际 {Probe.Count(K)}）");
        });
        Scenario("A11", "首次延迟 5 秒、2 秒心跳：Start 不立刻执行，第一次心跳才订阅", () =>
        {
            SimEnv.TickCountValue = Day(25);
            SimEnv.MonoMs = 1000;
            SceneMonitor.Start();
            Check(Timer.All.Count == 1, $"Start 应只创建一个后备定时器（实际 {Timer.All.Count}）");
            var t = Timer.All[^1];
            Check(t.DueTime == 5000, $"首次延迟必须是 5000ms（实际 {t.DueTime}）");
            Check(t.Period == 2000, $"心跳周期必须是 2000ms（实际 {t.Period}）");
            Check(Probe.Count(K) == 0 && Probe.Count(S) == 0, "Start 刚返回、首次心跳尚未到：不得立即订阅");
            FireActive(6000); // 1000 + 5000
            CheckInitialAll("首次心跳(5000ms 后)");
        });
        Scenario("A12", "世界对象暂时不存在：不订阅也不消耗首次放行，世界恢复后正常订阅", () =>
        {
            SimEnv.TickCountValue = Day(25);
            SimEnv.WorldAvailable = false;
            SceneMonitor.Start();
            FireActive(5000);
            Check(InputNames.All(n => Probe.Count(n) == 0) && SceneNames.All(n => Probe.Count(n) == 0),
                "世界为空时所有订阅组都不得调用 TryInit");
            SimEnv.WorldAvailable = true;
            FireActive(7000);
            CheckInitialAll("世界恢复后");
        });

        // ── B 失败重试：每档边界 + 实际心跳 ────────────────────────────────
        for (int level = 1; level <= 8; level++)
        {
            long wait = Waits[level];
            Scenario($"B{level:00}", $"输入组退避 {wait}ms 档：到期前1ms / 恰好到期 / 到期后1ms", () =>
            {
                InputBoundaryAt(level, -1);
                InputBoundaryAt(level, 0);
                InputBoundaryAt(level, +1);
            });
            Scenario($"B{level + 8:00}", $"场景组退避 {wait}ms 档：到期前1ms / 恰好到期 / 到期后1ms", () =>
            {
                SceneBoundaryAt(level, -1);
                SceneBoundaryAt(level, 0);
                SceneBoundaryAt(level, +1);
            });
        }
        Scenario("B17", "实际心跳（5000 后每 2000ms）驱动输入组：退避只在到期的拍执行", () =>
        {
            SimEnv.TickCountValue = Day(25);
            Probe.SetSubscribed(K, false);
            SimEnv.MonoMs = 0;
            SceneMonitor.Start();
            var beats = new List<long>();
            for (long t = 5000; t <= 105000; t += 2000) beats.Add(t);
            var attempted = new List<long>();
            foreach (var t in beats)
            {
                int before = Probe.Count(K);
                FireActive(t);
                if (Probe.Count(K) > before) attempted.Add(t);
            }
            var expected = new long[] { 5000, 7000, 9000, 13000, 21000, 37000, 67000, 97000 };
            Check(attempted.SequenceEqual(expected),
                "实际心跳驱动的输入组失败尝试时刻必须为 5000/7000/9000/13000/21000/37000/67000/97000（30s 封顶）");
            Note("attempted=" + string.Join(",", attempted));
        });
        Scenario("B18", "实际心跳驱动场景组：退避只在到期的拍执行", () =>
        {
            SimEnv.TickCountValue = Day(25);
            Probe.SetSubscribed(S, false);
            SimEnv.MonoMs = 0;
            var attempted = new List<long>();
            for (long t = 5000; t <= 105000; t += 2000)
            {
                int before = Probe.Count(S);
                SimEnv.MonoMs = t;
                SceneMonitor.OnTick(1.0f, SimEnv.WorldObject);
                if (Probe.Count(S) > before) attempted.Add(t);
            }
            var expected = new long[] { 5000, 7000, 9000, 13000, 21000, 37000, 67000, 97000 };
            Check(attempted.SequenceEqual(expected),
                "实际心跳驱动的场景组失败尝试时刻必须为 5000/7000/9000/13000/21000/37000/67000/97000（30s 封顶）");
            Note("attempted=" + string.Join(",", attempted));
        });
        Scenario("B19", "输入组：世界为空不消耗重试，恢复后仍按原到期点执行", () =>
        {
            SimEnv.TickCountValue = Day(25);
            Probe.SetSubscribed(K, false);
            SceneMonitor.Start();
            FireActive(5000);
            Check(Probe.Count(K) == 1, $"首次失败尝试应为 1（实际 {Probe.Count(K)}）");
            SimEnv.WorldAvailable = false;
            FireActive(6500);
            Check(Probe.Count(K) == 1, "世界为空时不得调用 TryInit（不得消耗重试）");
            SimEnv.WorldAvailable = true;
            FireActive(6600);
            Check(Probe.Count(K) == 2, $"世界恢复后原到期点仍应放行（实际 {Probe.Count(K)}）");
            FireActive(8599);
            Check(Probe.Count(K) == 2, "下一档 2000ms 到期前 1ms 不得重试");
            FireActive(8600);
            Check(Probe.Count(K) == 3, "下一档 2000ms 恰好到期应重试（世界为空那次没有把 _fails 推高）");
        });
        Scenario("B20", "场景组：世界为空不消耗重试，恢复后仍按原到期点执行", () =>
        {
            SimEnv.TickCountValue = Day(25);
            Probe.SetSubscribed(S, false);
            SimEnv.MonoMs = 5000;
            SceneMonitor.OnTick(1.0f, SimEnv.WorldObject);
            Check(Probe.Count(S) == 1, $"首次失败尝试应为 1（实际 {Probe.Count(S)}）");
            SimEnv.MonoMs = 6500;
            SceneMonitor.OnTick(1.0f, null);
            Check(Probe.Count(S) == 1, "世界为空时不得调用场景 TryInit");
            SimEnv.MonoMs = 6600;
            SceneMonitor.OnTick(1.0f, SimEnv.WorldObject);
            Check(Probe.Count(S) == 2, $"世界恢复后原到期点仍应放行（实际 {Probe.Count(S)}）");
            SimEnv.MonoMs = 8599;
            SceneMonitor.OnTick(1.0f, SimEnv.WorldObject);
            Check(Probe.Count(S) == 2, "下一档 2000ms 到期前 1ms 不得重试");
            SimEnv.MonoMs = 8600;
            SceneMonitor.OnTick(1.0f, SimEnv.WorldObject);
            Check(Probe.Count(S) == 3, "下一档 2000ms 恰好到期应重试");
        });

        // ── C 订阅成功后停表与换图重新核对 ────────────────────────────────
        Scenario("C01", "输入组订阅成功后连续多拍不重复订阅", () =>
        {
            SimEnv.TickCountValue = Day(25);
            SceneMonitor.Start();
            FireActive(5000);
            foreach (var n in InputNames) Check(Probe.Count(n) == 1, $"第一次心跳 {n} 应订阅一次");
            for (long t = 7000; t <= 25000; t += 2000) FireActive(t);
            foreach (var n in InputNames)
                Check(Probe.Count(n) == 1, $"成功后连续 10 拍三个输入组 {n} 不得再调用 TryInit（实际 {Probe.Count(n)}）");
        });
        Scenario("C02", "场景组订阅成功后连续多拍不重复订阅", () =>
        {
            SimEnv.TickCountValue = Day(25);
            SimEnv.MonoMs = 5000;
            SceneMonitor.OnTick(1.0f, SimEnv.WorldObject);
            foreach (var n in SceneNames) Check(Probe.Count(n) == 1, $"第一次心跳 {n} 应订阅一次（实际 {Probe.Count(n)}）");
            for (long t = 7000; t <= 25000; t += 2000)
            {
                SimEnv.MonoMs = t;
                SceneMonitor.OnTick(1.0f, SimEnv.WorldObject);
            }
            foreach (var n in SceneNames)
                Check(Probe.Count(n) == 1, $"成功后连续 10 拍场景组 {n} 不得再调用 TryInit（实际 {Probe.Count(n)}）");
            Check(Probe.Count("attackAlert") == 1, $"攻击预警成功后也不得再调用 TryInit（实际 {Probe.Count("attackAlert")}）");
        });
        Scenario("C03", "输入组换图后重新放行一次：新世界对象传入、成功后再次停表", () =>
        {
            SimEnv.TickCountValue = Day(25);
            SceneMonitor.Start();
            FireActive(5000);
            foreach (var n in InputNames) Check(Probe.Count(n) == 1, $"换图前 {n} 应已订阅一次");
            SimEnv.WorldObject = new UObject("world-B");
            SceneMonitor.ResetSubscribeGates();
            FireActive(7000);
            foreach (var n in InputNames)
            {
                Check(Probe.Count(n) == 2, $"输入组 {n} 换图后应重新核对一次（实际 {Probe.Count(n)}）");
                Check(Probe.LastWorld.TryGetValue(n, out var w) && w?.GetName() == "world-B", $"输入组 {n} 换图后 TryInit 应收到新世界对象 world-B");
            }
            FireActive(9000);
            foreach (var n in InputNames) Check(Probe.Count(n) == 2, $"换图重新核对成功后 {n} 应再次停表（实际 {Probe.Count(n)}）");
        });
        Scenario("C04", "场景组换图后重新放行一次：新世界对象传入、成功后再次停表", () =>
        {
            SimEnv.TickCountValue = Day(25);
            SimEnv.MonoMs = 5000;
            SceneMonitor.OnTick(1.0f, SimEnv.WorldObject);
            foreach (var n in SceneNames) Check(Probe.Count(n) == 1, $"换图前 {n} 应已订阅一次");
            SimEnv.WorldObject = new UObject("world-B");
            SceneMonitor.ResetSubscribeGates();
            SimEnv.MonoMs = 7000;
            SceneMonitor.OnTick(1.0f, SimEnv.WorldObject);
            foreach (var n in SceneNames)
            {
                Check(Probe.Count(n) == 2, $"场景订阅组 {n} 换图后应重新核对一次（实际 {Probe.Count(n)}）");
                Check(Probe.LastWorld.TryGetValue(n, out var w) && w?.GetName() == "world-B", $"场景订阅组 {n} 换图后 TryInit 应收到新世界对象 world-B");
            }
            SimEnv.MonoMs = 9000;
            SceneMonitor.OnTick(1.0f, SimEnv.WorldObject);
            foreach (var n in SceneNames) Check(Probe.Count(n) == 2, $"换图重新核对成功后场景组 {n} 应再次停表（实际 {Probe.Count(n)}）");
        });

        // ── D 生命周期：卸载 / 重新初始化 / 旧回调迟到 ──────────────────────
        Scenario("D01", "正常卸载 Stop：释放定时器、作废 _fallbackRun、清理状态", () =>
        {
            SimEnv.TickCountValue = Day(25);
            SceneMonitor.Start();
            FireActive(5000);
            var t = Timer.All[^1];
            SceneMonitor.Stop();
            Check(t.Disposed, "Stop 必须释放后备定时器");
            Check(SceneMonitor.TestFallbackRunNull, "Stop 必须把 _fallbackRun 清空，作废旧回调");
            Check(SceneMonitor.TestFallbackTimerNull, "Stop 必须把 _fallbackTimer 清空");
            Check(Probe.PopupStops == 1, $"Stop 应调用 PopupSpeaker.Stop()（实际 {Probe.PopupStops}）");
            Check(Probe.GameStateClearCount == 1, $"Stop 应调用 GameState.Clear()（实际 {Probe.GameStateClearCount}）");
        });
        Scenario("D02", "同进程重新初始化（模拟程序集重载后的全新静态）：重新完成全部必要订阅", () =>
        {
            SimEnv.TickCountValue = Day(25);
            SceneMonitor.Start();
            FireActive(5000);
            CheckInitialAll("第一轮");
            SceneMonitor.Stop();
            SceneMonitor.TestReset(); // 新程序集的静态字段是全新的
            SimEnv.TickCountValue = Day(25);
            SceneMonitor.Start();
            FireActive(5000);
            CheckInitialAll("重新初始化后");
        });
        Scenario("D03", "旧回调迟到：Stop 前已排队的旧任务不得影响新一轮运行", () =>
        {
            SimEnv.TickCountValue = Day(25);
            SimEnv.MonoMs = 0;
            SceneMonitor.Start();
            var oldTimer = Timer.All[^1];
            oldTimer.Fire(); // 只投递到游戏线程队列，还没执行
            Check(FThreading.Pending.Count == 1, $"旧定时器应投递一个待执行任务（实际 {FThreading.Pending.Count}）");
            var oldAction = FThreading.Pending.Dequeue();
            SceneMonitor.Stop();
            SceneMonitor.TestReset();
            SimEnv.TickCountValue = Day(25);
            SimEnv.MonoMs = 5000;
            SceneMonitor.Start();
            oldAction(); // 旧回调此时才执行
            Check(InputNames.All(n => Probe.Count(n) == 0) && SceneNames.All(n => Probe.Count(n) == 0),
                "Stop/重启后旧队列里的回调不得再执行任何订阅");
            FireActive(5000);
            foreach (var n in InputNames) Check(Probe.Count(n) == 1, $"新的一轮首次心跳仍应正常订阅 {n}");
        });
        Scenario("D04", "新旧初始化交接：新轮已启动后旧定时器才投递，旧轮不得执行订阅", () =>
        {
            SimEnv.TickCountValue = Day(25);
            SimEnv.MonoMs = 0;
            SceneMonitor.Start();
            var oldTimer = Timer.All[^1];
            SceneMonitor.Stop();
            SceneMonitor.TestReset();
            SimEnv.TickCountValue = Day(25);
            SimEnv.MonoMs = 5000;
            SceneMonitor.Start();
            oldTimer.Fire(); // 旧定时器在新轮启动后才回调
            FThreading.Flush();
            Check(InputNames.All(n => Probe.Count(n) == 0) && SceneNames.All(n => Probe.Count(n) == 0),
                "新初始化后旧定时器迟到回调不得执行任何订阅");
            FireActive(5000);
            CheckInitialAll("新轮首次心跳");
        });
        Scenario("D05", "同进程重复 Start 不叠加定时器；Stop 后可重新建立 5000/2000 定时器", () =>
        {
            SimEnv.TickCountValue = Day(25);
            SceneMonitor.Start();
            SceneMonitor.Start();
            SceneMonitor.StartFallbackTimer();
            Check(Timer.All.Count == 1, $"重复 Start/StartFallbackTimer 不得叠加定时器（实际 {Timer.All.Count}）");
            var first = Timer.All[0];
            SceneMonitor.Stop();
            Check(first.Disposed, "Stop 应释放第一个定时器");
            SimEnv.MonoMs = 5000;
            SceneMonitor.Start();
            SceneMonitor.PrepareHotReload();
            Check(Timer.All.Count == 2, $"Stop 后重新 Start 应建立新定时器（实际总数 {Timer.All.Count}）");
            var second = Timer.All[^1];
            Check(!second.Disposed && second.DueTime == 5000 && second.Period == 2000,
                "重建的定时器仍应为首次 5000ms、之后每 2000ms");
            FireActive(5000);
            CheckInitialAll("Stop 后同一进程重新 Start");
        });

        Scenario("D06", "原程序集已订阅后停止再启动，不换图也不手动清空闸", () =>
        {
            SimEnv.TickCountValue = Day(25);
            SceneMonitor.Start();
            FireActive(5000);
            CheckInitialAll("旧轮首次心跳");
            var names = InputNames.Concat(SceneNames).Append("attackAlert").ToArray();
            Timer.All[^1].Fire();
            SimEnv.AlertFullySubscribed = false; // ModMain 在停用 SceneMonitor 前先退订攻击预警。
            SceneMonitor.Stop();
            SceneMonitor.Start();
            SceneMonitor.PrepareHotReload();
            FThreading.Flush();
            Check(names.All(n => Probe.Count(n) == 1), "重启前已排队的旧回调不能订阅");
            FireActive(10000);
            foreach (var n in names)
                Check(Probe.Count(n) == 2, $"同实例重启 {n} 应重新订阅一次，累计实际 {Probe.Count(n)}");
            FireActive(12000);
            Check(names.All(n => Probe.Count(n) == 2), "重新订阅成功后仍要停表");
        });
        Scenario("D07", "上一轮处在最长退避时重启，首拍重新尝试，失败从一秒开始", () =>
        {
            SimEnv.TickCountValue = Day(30);
            Probe.SetSubscribed(K, false);
            Probe.SetSubscribed(S, false);
            SceneMonitor.Start();
            foreach (long t in new long[] {5000,7000,9000,13000,21000,37000}) FireActive(t);
            Check(Probe.Count(K) == 6 && Probe.Count(S) == 6, "两组进入三十秒退避");
            SceneMonitor.Stop();
            SceneMonitor.Start();
            FireActive(42000);
            foreach (var n in new[] { K, S })
            {
                Check(Probe.Count(n) == 7, $"重启首拍 {n} 不继承旧退避");
                Check(!SceneMonitor.TestGateDue(n, 42999) && SceneMonitor.TestGateDue(n, 43000),
                      $"重启失败后 {n} 重新从一秒起算");
                Probe.SetSubscribed(n, true);
            }
            FireActive(44000);
            FireActive(46000);
            Check(Probe.Count(K) == 8 && Probe.Count(S) == 8, "下一拍成功后停止重试");
        });
        Scenario("D08", "未停止时重复启动，不重置已订阅和失败等待中的闸", () =>
        {
            SimEnv.TickCountValue = Day(24);
            Probe.SetSubscribed(K, false);
            SceneMonitor.Start();
            FireActive(5000);
            FireActive(7000);
            FireActive(9000);
            SceneMonitor.Start();
            SceneMonitor.StartFallbackTimer();
            FireActive(11000);
            Check(Timer.All.Count == 1, "重复启动只有一个定时器");
            Check(Probe.Count(K) == 3, "重复启动不提前打断退避");
            Check(Probe.Count(S) == 1 && Probe.Count(M) == 1, "重复启动不重开已订阅闸");
            FireActive(13000);
            Check(Probe.Count(K) == 4, "原退避到期正常重试");
        });

        // ── E 原有功能保护（离线） ─────────────────────────────────────────
        Scenario("E01", "输入三闸独立：键盘连续失败不拖累鼠标/手柄", () =>
        {
            SimEnv.TickCountValue = Day(25);
            Probe.SetSubscribed(K, false);
            SceneMonitor.Start();
            FireActive(5000);
            foreach (var n in InputNames) Check(Probe.Count(n) == 1, $"首次心跳三个输入组都应尝试一次：{n}（实际 {Probe.Count(n)}）");
            FireActive(5999);
            Check(Probe.Count(K) == 1, "键盘 1000ms 档到期前 1ms 不得重试");
            FireActive(6000);
            Check(Probe.Count(K) == 2, "键盘 1000ms 档到期应重试第二次");
            foreach (var n in new[] { M, X }) Check(Probe.Count(n) == 1, $"键盘失败不得拖累已成功的 {n}（实际 {Probe.Count(n)}）");
            FireActive(8000);
            Check(Probe.Count(K) == 3, "键盘 2000ms 档到期应重试第三次");
            foreach (var n in new[] { M, X }) Check(Probe.Count(n) == 1, $"键盘继续失败时 {n} 仍保持已订阅停表（实际 {Probe.Count(n)}）");
        });
        Scenario("E02", "场景识别映射未变：MainMenu/InGame/Startup/LogIn/Loading", () =>
        {
            SimEnv.TickCountValue = Day(25);
            SimEnv.MonoMs = 5000;
            SceneMonitor.OnTick(1.0f, SimEnv.WorldObject); // 场景总事件集成功 → _lifeTime 就绪
            Check(Probe.Count(S) == 1, "场景总事件集应先订阅成功一次");
            var cases = new (int State, bool Travel, GameState.GameScene Expected, string Name)[]
            {
                (SGI_Global.MainMenu, false, GameState.GameScene.MainMenu, "MainMenu"),
                (SGI_Global.InBattleStandAlone, false, GameState.GameScene.InGame, "InGame"),
                (SGI_Global.WaitGameStart, false, GameState.GameScene.Startup, "Startup"),
                (SGI_Global.WXLogin, false, GameState.GameScene.LogIn, "LogIn"),
                (SGI_Global.None, true, GameState.GameScene.Loading, "Loading"),
            };
            foreach (var c in cases)
            {
                SimEnv.FsmState = c.State; SimEnv.TravelLevel = c.Travel;
                SceneMonitor.NotifyFsmStateChanged();
                Check(GameState.LastScene == c.Expected, $"状态机映射 {c.Name} 仍应得到 {c.Expected}（实际 {GameState.LastScene}）");
            }
        });
        Scenario("E03", "攻击预警继续使用自己的 NowMs：失败排期与到期不混用 MonoMs/TickCount", () =>
        {
            SimEnv.TickCountValue = Day(25);
            SimEnv.MonoMs = 5000;
            SimEnv.AlertMs = 1000;
            SimEnv.AlertCanSubscribe = false;
            SimEnv.AlertEventDriven = true;
            SimEnv.AlertFullySubscribed = false;
            SceneMonitor.OnTick(1.0f, SimEnv.WorldObject);
            Check(Probe.Count("attackAlert") == 1, $"预警初始应以 AlertNowMs=1000 到期并尝试（实际 {Probe.Count("attackAlert")}）");
            SimEnv.MonoMs = 1_000_000; // 新时钟跳很大，但预警自己的时钟还没到期
            SimEnv.AlertMs = 1999;
            SceneMonitor.OnTick(1.0f, SimEnv.WorldObject);
            Check(Probe.Count("attackAlert") == 1, "预警重试只看自己的 NowMs：AlertMs=1999 不得因 MonoMs 跳变而放行");
            SimEnv.AlertMs = 2000;
            SceneMonitor.OnTick(1.0f, SimEnv.WorldObject);
            Check(Probe.Count("attackAlert") == 2, "预警在自身时钟 NowMs 恰好到期（2000）应放行第二次尝试");
        });
        Scenario("E04", "攻击预警未接管单位事件时，原有每拍补扫不得因统一计时而取消", () =>
        {
            SimEnv.TickCountValue = Day(25);
            SimEnv.MonoMs = 0;
            SimEnv.AlertMs = 5000;
            SimEnv.AlertEventDriven = true;
            SimEnv.AlertFullySubscribed = true;
            SceneMonitor.OnTick(1.0f, SimEnv.WorldObject);
            Check(Probe.Count("attackAlert") == 0, "已订阅全部预警事件时不重复初始化");
            SimEnv.AlertFullySubscribed = false;
            SceneMonitor.OnTick(1.0f, SimEnv.WorldObject);
            Check(Probe.Count("attackAlert") == 1 && SimEnv.AlertFullySubscribed, "首次补订成功后停表");
            SimEnv.AlertEventDriven = false;
            SimEnv.AlertFullySubscribed = false;
            SimEnv.MonoMs = 2000;
            SceneMonitor.OnTick(1.0f, SimEnv.WorldObject);
            Check(Probe.Count("attackAlert") == 2, "EventDriven=false 时即使闸已停表也必须补扫（第 1 拍）");
            SimEnv.MonoMs = 4000;
            SceneMonitor.OnTick(1.0f, SimEnv.WorldObject);
            Check(Probe.Count("attackAlert") == 3, "EventDriven=false 时下一拍仍必须补扫（第 2 拍）");
        });
        Scenario("E05", "菜单开启条件、战斗/剧情状态限制源码表达式未变", () =>
        {
            var menu = Read("A11yMod/MenuGate.cs");
            Check(menu.Contains("if (!GameState.IsInGame)"), "MenuGate：非游戏内不得开门");
            Check(menu.Contains("if (!GameState.IsBattleMainShowing)"), "MenuGate：战斗主界面不在台上不得开门");
            Check(menu.Contains("if (EnvironmentScanSpeaker.IsInputPageBlocked())"), "MenuGate：输入型页面开着不得开门");
            Check(menu.Contains("if (UiInputMode())"), "MenuGate：游戏界面输入态不得开门");
            Check(menu.Contains("if (CgSpeaker.IsInCg)"), "MenuGate.OffBattleMain：剧情 CG 中受限");
            Check(menu.Contains("if (NavMenu.CurrentMode != NavMenu.Mode.Idle)"), "MenuGate.OffBattleMain：剧情站点菜单/传送确认中受限");
            var keys = Read("A11yMod/KeyBindings.cs");
            Check(keys.Contains("if (ReviewMode.IsOpen) return;"), "F2：复查门开着先返回");
            Check(keys.Contains("if (NavMenu.CurrentMode == NavMenu.Mode.Idle && !MenuGate.CanOpenInBattle(out string why))"),
                "F2：只在 Idle 时过战斗主界面闸");
            Check(keys.Contains("if (ReviewMode.IsOpen) { ReviewMode.Toggle(); return; }"), "F3：复查门开着先关闭");
            Check(keys.Contains("SettingsMenu.Toggle();"), "F3：否则交给设置菜单");
        });

        // ── F 真实单调时钟与正式源码契约 ───────────────────────────────────
        Scenario("F01", "真实 A11y MonotonicClock（Stopwatch）：非负、不回退、随真实时间前进、不受模拟时钟影响", () =>
        {
            var type = Type.GetType("WkAccess.A11y.MonotonicClock");
            if (type == null) { Skip("修前基线尚无 A11y/Runtime/MonotonicClock.cs，本场景跳过"); return; }
            var prop = type.GetProperty("Now", BindingFlags.Public | BindingFlags.Static);
            Check(prop != null && prop.PropertyType == typeof(long), "MonotonicClock.Now 必须是 public static long");
            if (prop == null) return;
            long a = (long)prop.GetValue(null)!;
            Check(a >= 0, $"真实 MonotonicClock.Now 必须非负（实际 {a}）");
            long simBefore = SimEnv.MonoMs;
            SimEnv.MonoMs = 123_456_789_012L; // 只改模拟时钟
            long b = (long)prop.GetValue(null)!;
            Check(b >= a, $"真实 MonotonicClock 不受模拟时钟影响且不回退（{a} -> {b}）");
            SimEnv.MonoMs = simBefore;
            System.Threading.Thread.Sleep(40);
            long c = (long)prop.GetValue(null)!;
            Check(c >= b, $"Sleep 后真实时钟不回退（{b} -> {c}）");
            Check(c - b >= 20 && c - b <= 5000, $"Sleep(40ms) 后真实单调时钟应前进约 40ms（实际 {c - b}ms）");
        });
        Scenario("F02", "正式源码契约：两个单调取时入口、真实时钟实现、退避表与旧回调保护表达式", () =>
        {
            var poll = Read("BM/SceneMonitor.Polling.cs");
            Check(Count(poll, "MonotonicClock.Now") == 2, $"SceneMonitor.Polling.cs 恰有两个 MonotonicClock.Now（实际 {Count(poll, "MonotonicClock.Now")}）");
            Check(Count(poll, "Environment.TickCount") == 0, $"SceneMonitor.Polling.cs 不再出现 Environment.TickCount（实际 {Count(poll, "Environment.TickCount")}）");
            Check(Count(poll, "long gateMs = MonotonicClock.Now;") == 1, "StartFallbackTimer 的 gateMs 必须来自 MonotonicClock.Now");
            Check(Count(poll, "long gateNowMs = MonotonicClock.Now;") == 1, "OnTick 的 gateNowMs 必须来自 MonotonicClock.Now");
            Check(Count(poll, "PollAttackAlert(world, AttackAlertMonitor.NowMs);") == 1, "攻击预警必须继续传 AttackAlertMonitor.NowMs");
            Check(Count(poll, "if (run != _fallbackRun) return;") == 1, "旧回调保护 if (run != _fallbackRun) return; 仍存在");
            Check(Count(poll, "if (run == _fallbackRun) OnTick(1.0f, world);") == 1, "OnTick 前仍核对 run == _fallbackRun");
            Check(Count(poll, "}, null, 5000, 2000);") == 1, "后备定时器仍为首次 5000ms、周期 2000ms");
            Check(Count(poll, "const int BaseMs = 1000, MaxMs = 30000;") == 1, "退避表基准/上限常量仍为 1000/30000");
            Check(Count(poll, "public bool Due(long nowMs) => nowMs - _nextMs >= 0;") == 1, "RetryGate.Due 仍是 signed 差值判断");
            Check(Count(poll, "public void Ok() { _fails = 0; _nextMs = long.MaxValue / 2; }") == 1, "RetryGate.Ok 仍停表");
            Check(Count(poll, "_nextMs = nowMs + Math.Min(BaseMs << (_fails - 1), MaxMs);") == 1, "RetryGate.Fail 仍按 1/2/4/8/16/30 秒排期");
            Check(Count(poll, "public void Reset() { _fails = 0; _nextMs = 0; }") == 1, "RetryGate.Reset 仍回到放行状态");
            Check(Count(poll, "TrySubscribe(_gateKeyboard, gateMs,") == 1 && Count(poll, "TrySubscribe(_gateMouse, gateMs,") == 1
                  && Count(poll, "TrySubscribe(_gateXInput, gateMs,") == 1 && !poll.Contains("_gateRightKeys"),
                "三个输入订阅组仍共用 StartFallbackTimer 的 gateMs");
            Check(Count(poll, "TrySubscribe(_gateMonitor, gateNowMs,") == 1, "场景总事件集仍用 OnTick 的 gateNowMs");

            var clock = Read("A11y/Runtime/MonotonicClock.cs");
            Check(clock.Contains("namespace WkAccess.A11y;"), "MonotonicClock 必须在 WkAccess.A11y 命名空间");
            Check(clock.Contains("static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();"),
                "MonotonicClock 必须用 Stopwatch.StartNew() 的进程内单调时钟");
            Check(clock.Contains("public static long Now => Clock.ElapsedMilliseconds;"), "MonotonicClock.Now 必须是 long 毫秒");
        });
    }

    // ── 场景辅助 ───────────────────────────────────────────────────────────
    static void Scenario(string id, string title, Action body)
    {
        _scenarioCount++;
        _currentSkipped = false;
        Current.Clear();
        int failBefore = _fail;
        try
        {
            SceneMonitor.TestReset();
            body();
        }
        catch (Exception ex)
        {
            Current.Add("    ASSERT_FAIL - 未处理异常 " + ex.GetType().Name + ": " + ex.Message);
            _fail++;
        }
        bool failed = _fail != failBefore;
        if (failed) { _scenarioFail++; Lines.Add("FAIL " + id + " " + title); }
        else if (_currentSkipped) { _scenarioSkip++; Lines.Add("SKIP " + id + " " + title); }
        else { _scenarioPass++; Lines.Add("PASS " + id + " " + title); }
        Lines.AddRange(Current);
    }

    static void Check(bool ok, string assertion)
    {
        if (ok) { _pass++; Current.Add("    ok - " + assertion); }
        else { _fail++; Current.Add("    ASSERT_FAIL - " + assertion); }
    }

    static void Note(string text) => Current.Add("    note - " + text);
    static void Skip(string reason) { _currentSkipped = true; Current.Add("    SKIP - " + reason); }

    static int Day(int day) => unchecked((int)((long)day * 86_400_000L));

    static void FireActive(long mono)
    {
        SimEnv.MonoMs = mono;
        Timer.All[^1].Fire();
        FThreading.Flush();
    }

    static void CheckInitialAll(string label)
    {
        foreach (var n in InputNames) Check(Probe.Count(n) == 1, $"{label}：输入订阅组 {n} 应在首次心跳执行一次（实际 {Probe.Count(n)}）");
        foreach (var n in SceneNames) Check(Probe.Count(n) == 1, $"{label}：场景订阅组 {n} 应在首次心跳执行一次（实际 {Probe.Count(n)}）");
        Check(Probe.Count("attackAlert") == 1, $"{label}：攻击预警初始订阅应执行一次（实际 {Probe.Count("attackAlert")}）");
    }

    static void InputBoundaryAt(int level, long offset)
    {
        SceneMonitor.TestReset();
        SimEnv.TickCountValue = Day(25);
        Probe.SetSubscribed(K, false);
        SceneMonitor.Start();
        FireActive(5000);
        long due = 5000 + Waits[1];
        for (int j = 2; j <= level; j++) { FireActive(due); due += Waits[j]; }
        int before = Probe.Count(K);
        Check(before == level, $"输入组退避第 {level} 档：到达本档前失败次数应为 {level}（实际 {before}）");
        long wait = Waits[level];
        FireActive(due + offset);
        int after = Probe.Count(K);
        if (offset < 0) Check(after == before, $"输入组 {wait}ms 档：到期前 1ms 不得重试（实际 {before}->{after}）");
        else if (offset == 0) Check(after == before + 1, $"输入组 {wait}ms 档：恰好到期应放行一次（实际 {before}->{after}）");
        else Check(after == before + 1, $"输入组 {wait}ms 档：到期后 1ms 应放行一次（实际 {before}->{after}）");
    }

    static void SceneBoundaryAt(int level, long offset)
    {
        SceneMonitor.TestReset();
        SimEnv.TickCountValue = Day(25);
        Probe.SetSubscribed(S, false);
        SimEnv.MonoMs = 5000;
        SceneMonitor.OnTick(1.0f, SimEnv.WorldObject);
        long due = 5000 + Waits[1];
        for (int j = 2; j <= level; j++)
        {
            SimEnv.MonoMs = due;
            SceneMonitor.OnTick(1.0f, SimEnv.WorldObject);
            due += Waits[j];
        }
        int before = Probe.Count(S);
        Check(before == level, $"场景组退避第 {level} 档：到达本档前失败次数应为 {level}（实际 {before}）");
        long wait = Waits[level];
        SimEnv.MonoMs = due + offset;
        SceneMonitor.OnTick(1.0f, SimEnv.WorldObject);
        int after = Probe.Count(S);
        if (offset < 0) Check(after == before, $"场景组 {wait}ms 档：到期前 1ms 不得重试（实际 {before}->{after}）");
        else if (offset == 0) Check(after == before + 1, $"场景组 {wait}ms 档：恰好到期应放行一次（实际 {before}->{after}）");
        else Check(after == before + 1, $"场景组 {wait}ms 档：到期后 1ms 应放行一次（实际 {before}->{after}）");
    }

    static string Read(string relative)
    {
        var path = Path.Combine(_modRoot, relative.Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : "";
    }

    static int Count(string text, string needle)
    {
        int n = 0, i = 0;
        while ((i = text.IndexOf(needle, i, StringComparison.Ordinal)) >= 0) { n++; i += needle.Length; }
        return n;
    }
}
