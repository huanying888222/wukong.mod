using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace WkAccess.A11y;

public static partial class Program
{
    // ───────────────────────── 通用工具 ─────────────────────────

    static string SpeechTexts() => string.Join(" | ", Sim.Speech.Select(s => (s.Interrupt ? "抢断:" : "追加:") + s.Text));
    static string SpeechPlain() => string.Join(" | ", Sim.Speech.Select(s => s.Text));

    static bool WaitUntil(Func<bool> cond, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (cond()) return true;
            Thread.Sleep(20);
        }
        return cond();
    }

    static void Print(string s) => Console.WriteLine("  " + s);

    // ───────────────────────── 第一步：交互与环境扫描 ─────────────────────────

    static void ResetInteract()
    {
        InteractSpeaker.Stop();
        InteractMonitor.Stop();
        Sim.Reset();
        EnvironmentScanner.ResetForTest();
        WorldEntityScanner.ResetForTest();
        A11yTolk.ResetForTest();
        InteractMonitor.Start();
        InteractSpeaker.Init();
    }

    static AActor MakeInteract(string name, int unitId, string action = "调查", EInteractType type = EInteractType.StandardObj)
    {
        var actor = new AActor { Name = name };
        var data = new BUC_InteractData
        {
            InteractiveUnitID = unitId,
            InteractiveUnitCommDesc = new FUStInteractiveUnitCommDesc { InteractType = type, Name = new FText(name) },
            ActionList = new List<FInteractAction> { new FInteractAction { InteractName = new FText(action) } },
        };
        actor.SetData(data);
        return actor;
    }

    static readonly FieldInfo ReannouncePendingField =
        typeof(InteractMonitor).GetField("_reannouncePending", BindingFlags.Static | BindingFlags.NonPublic)!;
    static bool ReannouncePending => (bool)ReannouncePendingField.GetValue(null)!;

    static void Case01()
    {
        ResetInteract();
        var a = MakeInteract("古树", 1);
        var refA = b1.ECS.EntitySharedRef.Of(a);
        InteractMonitor.OnBestInteractChanged(refA);
        Print("第1拍 目标A(unit=1) → " + SpeechTexts());
        Need(Sim.Speech.Count == 1 && Sim.Speech[0].Text == "古树，调查" && Sim.Speech[0].Interrupt,
            "同目标首次出现应以抢断通道播报名称+动作，实际：" + SpeechTexts());

        InteractMonitor.OnBestInteractChanged(refA);
        Print("第2拍 同一引用 → " + SpeechTexts());
        Need(Sim.Speech.Count == 1, "同一引用连续出现不得重复播报");

        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(a));
        Print("第3拍 新包装引用、同 Actor/同 UnitID → " + SpeechTexts());
        Need(Sim.Speech.Count == 1, "同 UnitID 的新包装引用不得重复播报");

        InteractMonitor.OnBestInteractChanged(null);
        Print("第4拍 离开目标(null) → 语音 " + Sim.Speech.Count + " 条");
        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(a));
        Print("第5拍 重新靠近 A → " + SpeechTexts());
        Need(Sim.Speech.Count == 2, "离开后重新靠近同一目标应再次播报");
        Need(SpeechTexts() == "抢断:古树，调查 | 抢断:古树，调查", "离开再回来的两条播报文字或通道不符：" + SpeechTexts());
    }

    static void Case02()
    {
        ResetInteract();
        var a = MakeInteract("古树", 1);
        var b = MakeInteract("古树", 2);
        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(a));
        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(b));
        Print("同名不同 UnitID 连续 → " + SpeechTexts());
        Need(Sim.Speech.Count == 2, "同名不同对象（UnitID 不同）必须各自播报，不能按名字去重");
        Need(Sim.Speech[0].Text == "古树，调查" && Sim.Speech[1].Text == "古树，调查", "两次文字应相同：" + SpeechTexts());

        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(a));
        Need(Sim.Speech.Count == 3, "从 B 切回 A 应按 UnitID 变化重新播报");

        var dead = MakeInteract("古树", 3);
        dead.IsDestroyed = true;
        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(dead));
        Print("切到已销毁目标 → " + SpeechTexts());
        Need(Sim.Speech.Count == 3, "已销毁目标不得播报");

        InteractMonitor.OnBestInteractChanged(null);
        b.IsDestroyed = true;
        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(b));
        Print("目标 B 消失后再次进入最佳目标 → " + SpeechTexts());
        Need(Sim.Speech.Count == 3, "已销毁目标不得播报（含离开后重入）");

        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(a));
        Print("再靠近存活 A → " + SpeechTexts());
        Need(Sim.Speech.Count == 4, "销毁目标之后的存活目标应恢复正常播报");
    }

    static void Case03()
    {
        ResetInteract();
        var a = MakeInteract("古树", 1);
        var b = MakeInteract("宝箱", 2, "开启", EInteractType.StandardObj);
        var c = MakeInteract("小张", 3, "对话", EInteractType.TaskNpc);
        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(a));
        Need(Sim.Speech.Count == 1 && Sim.Speech[0].Interrupt, "首条普通交互应走抢断");

        InteractMonitor.ForceReannounce();
        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(b));
        Print("传送补报 → " + SpeechTexts());
        Need(Sim.Speech.Count == 2, "补报应追加一条");
        Need(!Sim.Speech[1].Interrupt && Sim.Speech[1].Text == "宝箱，开启", "补报必须走追加通道，不得抢断到达提示");
        Need(!ReannouncePending, "补报成功后待补报标记应清除");

        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(c));
        Print("相邻下一拍切到普通交互 → " + SpeechTexts());
        Need(Sim.Speech.Count == 3, "补报之后的普通交互应正常送达");
        Need(Sim.Speech[2].Interrupt && Sim.Speech[2].Text == "小张，对话", "补报之后的下一条必须恢复抢断通道，不能沿用追加");
        Need(SpeechTexts() == "抢断:古树，调查 | 追加:宝箱，开启 | 抢断:小张，对话", "通道顺序不符：" + SpeechTexts());
    }

    static void Case04()
    {
        // 子例 1：明确离开交互范围，补报作废。
        ResetInteract();
        var a = MakeInteract("古树", 1);
        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(a));
        InteractMonitor.ForceReannounce();
        InteractMonitor.OnBestInteractChanged(null);
        Print("子例1 ForceReannounce → null 通知：待补报=" + ReannouncePending + "，语音=" + SpeechTexts());
        Need(!ReannouncePending, "空目标应清掉待补报标记");
        var b = MakeInteract("宝箱", 2, "开启");
        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(b));
        Print("子例1 随后有效目标 → " + SpeechTexts());
        Need(Sim.Speech.Count == 2 && Sim.Speech[1].Interrupt,
            "离开后的新目标应走普通通道");
        Need(!ReannouncePending, "消费后待补报标记应清除");

        // 子例 2：ForceReannounce 后先收到无 Actor 的无效引用
        ResetInteract();
        a = MakeInteract("古树", 1);
        InteractMonitor.ForceReannounce();
        InteractMonitor.OnBestInteractChanged(new b1.ECS.EntitySharedRef { Target = null });
        Print("子例2 ForceReannounce → 无效对象：待补报=" + ReannouncePending);
        Need(ReannouncePending, "无效对象通知不得清掉待补报标记（冻结行为）");
        b = MakeInteract("宝箱", 2, "开启");
        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(b));
        Need(Sim.Speech.Count == 1 && !Sim.Speech[0].Interrupt,
            "无效对象之后的有效提示仍走追加通道（冻结行为），实际：" + SpeechTexts());

        // 子例 3：ForceReannounce 后同名新对象
        ResetInteract();
        a = MakeInteract("古树", 1);
        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(a));
        InteractMonitor.ForceReannounce();
        b = MakeInteract("古树", 9);
        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(b));
        Print("子例3 ForceReannounce → 同名新对象 → " + SpeechTexts());
        Need(Sim.Speech.Count == 2 && !Sim.Speech[1].Interrupt, "同名新对象也按补报追加通道处理");

        // 子例 4：ForceReannounce 后退出（非游戏内），再回来
        ResetInteract();
        a = MakeInteract("古树", 1);
        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(a));
        InteractMonitor.ForceReannounce();
        GameState.IsInGame = false;
        b = MakeInteract("宝箱", 2, "开启");
        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(b));
        Print("子例4 非游戏内的通知：待补报=" + ReannouncePending + "，语音=" + SpeechTexts());
        Need(!ReannouncePending, "退出游戏后作废补报");
        GameState.IsInGame = true;
        var c = MakeInteract("小张", 3, "对话", EInteractType.TaskNpc);
        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(c));
        Print("子例4 回到游戏内后的有效目标 → " + SpeechTexts());
        Need(Sim.Speech.Count == 2 && Sim.Speech[1].Interrupt, "回到游戏内不再补旧提示");

        // 子例 5：Stop 必须清掉待补报标记
        InteractMonitor.Stop();
        InteractSpeaker.Stop();
        Need(!ReannouncePending, "Stop 后待补报标记必须清除");
        InteractMonitor.Start();
        InteractSpeaker.Init();
        var d = MakeInteract("古树", 4);
        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(d));
        Need(Sim.Speech[^1].Interrupt, "重启后的普通交互应走抢断通道");
    }

    static void Case05()
    {
        EnvironmentScanSpeaker.Stop();
        EnvironmentScanSpeaker.SetAlive();
        Sim.Reset();
        EnvironmentScanner.ResetForTest();
        GameState.IsInGame = true;

        var a = new ScanTarget { Name = "甲", Distance = 10, Azimuth = 90 };
        var b = new ScanTarget { Name = "乙", Distance = 10, Azimuth = 90 };
        EnvironmentScanner.InteractList = new List<ScanTarget> { a };
        EnvironmentScanner.NextInteractQueue.Enqueue(a);
        EnvironmentScanner.NextInteractQueue.Enqueue(b);

        EnvironmentScanSpeaker.OnInteractScanKey();
        EnvironmentScanSpeaker.OnInteractScanKey();
        bool spoke = WaitUntil(() => Sim.Speech.Count > 0, 2000);
        Thread.Sleep(500);
        Print("连续两次扫描（甲→乙）→ " + SpeechTexts());
        Need(spoke, "第二次扫描的延迟播报应到达");
        Need(Sim.Speech.Count == 1 && Sim.Speech[0].Text.StartsWith("乙", StringComparison.Ordinal),
            "旧扫描（甲）必须被新扫描代际作废，只允许乙播报，实际：" + SpeechTexts());

        Sim.Speech.Clear();
        EnvironmentScanner.NextInteractQueue.Enqueue(a);
        EnvironmentScanSpeaker.OnInteractScanKey();
        EnvironmentScanSpeaker.CancelCurrentScan();
        Thread.Sleep(600);
        Print("扫描后立即 CancelCurrentScan → 语音 " + Sim.Speech.Count + " 条");
        Need(Sim.Speech.Count == 0, "取消后挂起的延迟播报不得开口");

        Sim.Speech.Clear();
        EnvironmentScanner.NextInteractQueue.Enqueue(a);
        EnvironmentScanSpeaker.OnInteractScanKey();
        EnvironmentScanSpeaker.Stop();
        Thread.Sleep(600);
        Print("扫描后 Stop（卸载）→ 语音 " + Sim.Speech.Count + " 条");
        Need(Sim.Speech.Count == 0, "Stop 后残留任务不得开口");
        EnvironmentScanSpeaker.SetAlive();
    }

    // ───────────────────────── 第二步：战斗与预警 ─────────────────────────

    static void Case06()
    {
        var checks = CheckCombatTrackerBusySource();
        foreach (var c in checks) Print(c);
        Need(checks.All(c => !c.StartsWith("失败", StringComparison.Ordinal)),
            "战斗追踪忙时跳过源码规则被破坏");
        // 历史 16 例里 306 是「六种忙/闸原因跳过该拍」，由 CombatTrackerSpeechCheck 单独运行；
        // 这里只核对规则未变，行为证据见 delivery/Control 的测试索引。
        Print("跨工具引用：CombatTrackerSpeechCheck 用例 306（六种忙/闸原因跳过该拍，不延迟重放）");
    }

    static void Case07()
    {
        var checks = CheckCombatTrackerRestartSource();
        foreach (var c in checks) Print(c);
        Need(checks.All(c => !c.StartsWith("失败", StringComparison.Ordinal)),
            "战斗追踪旧任务失效源码规则被破坏");
        Print("跨工具引用：CombatTrackerSpeechCheck 用例 310/314/315（旧表投递后重启零扫描；旧定时器不投递）");
    }

    static void Case08()
    {
        long last = 1000;
        Need(!ControlAlertGate.PassGlobal(ref last, 1349, 350) && last == 1000, "距上次 349ms 应被全局闸吞掉且不更新时间");
        Need(ControlAlertGate.PassGlobal(ref last, 1350, 350) && last == 1350, "恰好 350ms 应放行并更新时间");
        Need(!ControlAlertGate.PassGlobal(ref last, 1699, 350), "放行后 349ms 应再次被吞");
        Need(ControlAlertGate.PassGlobal(ref last, 1700, 350), "放行后 350ms 应再次放行");
        Need(ControlAlertGate.PassGlobal(ref last, 2051, 350), "351ms 应放行");
        Print("全局响铃闸边界 349/350/351 通过");

        var rings = new Dictionary<long, (long Cast, int Count)>();
        for (int i = 0; i < 5; i++)
            Need(ControlAlertGate.PassCastCap(rings, 7, 100, 5), $"同一招第 {i + 1} 声应放行");
        Need(!ControlAlertGate.PassCastCap(rings, 7, 100, 5), "同一招第 6 声应被上限吞掉");
        Need(ControlAlertGate.PassCastCap(rings, 7, 101, 5), "新起手应重置本招计数");
        Need(ControlAlertGate.PassCastCap(rings, 8, 100, 5), "另一只怪应独立计数");
        Print("每招上限 5 声、新起手重置、按怪分账通过");

        SpatialBeep.IsReady = false;
        AttackAlertMonitor.DodgeAlert!(12, 3);
        Need(Sim.Speech.Count == 1 && Sim.Speech[0].Text == "躲" && Sim.Speech[0].Interrupt,
            "方向音未就绪必须当场念「躲」，实际：" + SpeechTexts());
        Sim.Speech.Clear();
        AttackAlertMonitor.MoveAlert!(12, 3);
        Need(Sim.Speech.Count == 1 && Sim.Speech[0].Text == "它动了" && Sim.Speech[0].Interrupt,
            "方向音未就绪必须当场念「它动了」");
        Sim.Speech.Clear();
        Sim.Beeps.Clear();
        SpatialBeep.IsReady = true;
        AttackAlertMonitor.DodgeAlert!(34, 5);
        Need(Sim.Speech.Count == 0 && Sim.Beeps.Count == 1 && Sim.Beeps[0].Kind == "dodge" && Sim.Beeps[0].Az == 34,
            "方向音就绪时应只走方向音，不得念兜底文字");
        Print("方向音失败文字兜底、就绪时走方向音通过");

        var checks = CheckAlertSource();
        foreach (var c in checks) Print(c);
        Need(checks.All(c => !c.StartsWith("失败", StringComparison.Ordinal)), "攻击预警规则/接线源码检查失败");
    }

    // ───────────────────────── 第三步：输入与手动镜头 ─────────────────────────

    static void Case09()
    {
        var checks = CheckInputSource();
        foreach (var c in checks) Print(c);
        Need(checks.All(c => !c.StartsWith("失败", StringComparison.Ordinal)), "输入识别/转交源码检查失败");
        Print("键位意图表与手柄路径见 delivery/Control/键盘与手柄功能对应表.md");
    }

    static void Case10()
    {
        Need(ControlGestureRules.IsShortTap(499, 500), "499ms 应为短按");
        Need(ControlGestureRules.IsShortTap(500, 500), "恰好 500ms 仍为短按（比较符为 <=）");
        Need(!ControlGestureRules.IsShortTap(501, 500), "501ms 不得算短按");
        Need(ControlGestureRules.IsShortTap(0, 500), "0ms 应为短按");
        Need(!ControlGestureRules.IsShortTap(-1, 500), "没记到按下沿（-1）不算短按");

        Need(!ControlGestureRules.IsLongHold(499, 500), "499ms 不算长按");
        Need(!ControlGestureRules.IsLongHold(500, 500), "恰好 500ms 不算长按（比较符为 >）");
        Need(ControlGestureRules.IsLongHold(501, 500), "501ms 才算长按");
        Need(ControlGestureRules.IsLongHold(-1, 500), "没记到按下沿按长按处理（不补短按）");

        Need(ControlGestureRules.IsDoublePress(1399, 1000, 400), "两次松开间隔 399ms 应为双击");
        Need(ControlGestureRules.IsDoublePress(1400, 1000, 400), "恰好 400ms 应为双击（含端点）");
        Need(!ControlGestureRules.IsDoublePress(1401, 1000, 400), "401ms 不得算双击");
        Need(!ControlGestureRules.IsDoublePress(1000, 0, 400), "没有前一按（0）不得算双击");

        Need(ControlGestureRules.IsTriplePress(1399, 1000, 600, 400), "三连：399ms 与 400ms 都在窗口内应成立");
        Need(ControlGestureRules.IsTriplePress(1400, 1000, 600, 400), "三连恰好两段都在 400ms 内应成立");
        Need(!ControlGestureRules.IsTriplePress(1401, 1000, 600, 400), "三连第一段 401ms 不得成立");
        Need(!ControlGestureRules.IsTriplePress(1400, 1000, 599, 400), "三连第二段 401ms 不得成立");
        Need(!ControlGestureRules.IsTriplePress(1400, 1000, 0, 400), "没有上上次（0）不得算三连");

        Need(ControlGestureRules.LongWatchRearmDelay(true, 500, 50) == 500, "输入页挡着应重挂整段长按时长");
        Need(ControlGestureRules.LongWatchRearmDelay(false, 500, 50) == 50, "其它守卫挡着应重挂复查间隔");
        Print("短按/长按/双击/三连/重挂间隔边界 全部通过");

        var checks = CheckInputSource();
        Need(checks.All(c => !c.StartsWith("失败", StringComparison.Ordinal)), "手势规则接入源码检查失败");
        foreach (var c in checks) Print(c);
    }

    static void Case11()
    {
        Need(!ControlGestureRules.IsStale(1999, 0, 2000), "最后一次事件后 1999ms 不得清账");
        Need(!ControlGestureRules.IsStale(2000, 0, 2000), "恰好 2000ms 仍不得清账（比较符为 >）");
        Need(ControlGestureRules.IsStale(2001, 0, 2000), "超过 2000ms 应清掉陈旧按着账");
        Print("失焦陈旧清账边界 1999/2000/2001 通过");
        var checks = CheckInputSource();
        Need(checks.All(c => !c.StartsWith("失败", StringComparison.Ordinal)), "陈旧判据接入源码检查失败");
        foreach (var c in checks) Print(c);
    }

    static void Case12()
    {
        var checks = CheckMenuSource();
        foreach (var c in checks) Print(c);
        Need(checks.All(c => !c.StartsWith("失败", StringComparison.Ordinal)), "F2/F3/手柄上键菜单拦截源码检查失败");
        Print("F2 与手柄上键长按同一入口 NavMenu.OnUpLongPress；F3 复查门优先，否则设置菜单");
    }

    // ───────────────────────── 手动镜头与战斗锁敌 ─────────────────────────

    const int VkLeft = 0x25, VkUp = 0x26, VkRight = 0x27, VkDown = 0x28;

    static void ResetCamera()
    {
        Sim.Reset();
        EnvironmentScanner.ResetForTest();
        WorldEntityScanner.ResetForTest();
        NavMenu.ResetForTest();
        ControlCameraInput.ResetForTest();
        var pawn = new APawn { Name = "玩家" };
        var pc = new APlayerController();
        WkUtils.ControlledPawn = pawn;
        WkUtils.PlayerController = pc;
        CameraTurnKeys.Stop();
        CameraTurnKeys.Start();
    }

    static AActor MakeTarget(string name, float x, float y = 0)
        => new AActor { Name = name, Location = new FVector(x, y, 0), Address = new IntPtr((int)Math.Abs(x) + 10) };

    static FRotator LookAt(APawn pawn, AActor target)
    {
        var me = pawn.GetActorLocation();
        var aim = target.GetActorLocation();
        double dx = aim.X - me.X, dy = aim.Y - me.Y, dz = aim.Z + 50 - me.Z;
        double flat = Math.Sqrt(dx * dx + dy * dy);
        float yaw = (float)(Math.Atan2(dy, dx) * 180.0 / Math.PI);
        float pitch = flat > 1.0 ? (float)(Math.Atan2(dz, flat) * 180.0 / Math.PI) : 0f;
        return new FRotator(yaw, pitch);
    }

    static void PumpCamera() => GameFrameTick.Last?.Callback?.Invoke();

    static readonly FieldInfo SeekTargetField =
        typeof(CameraTurnKeys).GetField("_seekTarget", BindingFlags.Static | BindingFlags.NonPublic)!;
    static readonly FieldInfo RecenterField =
        typeof(CameraTurnKeys).GetField("_recenter", BindingFlags.Static | BindingFlags.NonPublic)!;
    static AActor? SeekTarget => (AActor?)SeekTargetField.GetValue(null);
    static bool RecenterActive => (bool)RecenterField.GetValue(null)!;

    static void Case13()
    {
        // 1) AutoPath 待命 + 玩家按方向键 → 通知交还，并立刻按手动转向
        ResetCamera();
        AutoPath.Armed = true;
        AutoPath.StepResult = false;
        ControlCameraInput.Down.Add(VkLeft);
        PumpCamera();
        Thread.Sleep(40);
        PumpCamera();
        Print("导航中按左方向键：NotePlayerTurnedCamera=" + string.Join(",", AutoPath.PlayerTurnedCalls)
              + "；Step=" + AutoPath.StepCalls.Count + "；手动偏航输入=" + Sim.YawInputs.Count);
        Need(AutoPath.PlayerTurnedCalls.Contains("按了方向键"), "玩家按方向键必须通知 AutoPath 交还控制");
        Need(AutoPath.StepCalls.Count == 0, "玩家按方向键的这一拍不得再调用 AutoPath.Step");
        Need(Sim.YawInputs.Any(v => v < 0), "左方向键应产生负向手动偏航输入");

        // 2) AutoPath 待命、没按方向键、Step 返回 true → 本拍归导航，不得追加手动转动
        ResetCamera();
        AutoPath.Armed = true;
        AutoPath.StepResult = true;
        PumpCamera();
        Print("导航自动转向接管：Step=" + AutoPath.StepCalls.Count + "；手动偏航输入=" + Sim.YawInputs.Count);
        Need(AutoPath.StepCalls.Count == 1, "待命时应调用 AutoPath.Step");
        Need(Sim.YawInputs.Count == 0 && Sim.PitchInputs.Count == 0, "AutoPath.Step 返回 true 后不得追加手动转动");

        // 3) 锁敌 Seek 进行中按方向键 → Seek 把控制权交还（不回调），当拍不叠加手动转动
        ResetCamera();
        var target = MakeTarget("甲", 500);
        var callbacks = new List<bool>();
        CameraTurnKeys.SeekTo(target, ok => callbacks.Add(ok));
        ControlCameraInput.Down.Add(VkLeft);
        PumpCamera();
        Print("Seek 中按方向键：回调=" + callbacks.Count + "；手动偏航输入=" + Sim.YawInputs.Count + "；Seek 还在=" + (SeekTarget != null));
        Need(callbacks.Count == 0, "玩家接管时 Seek 不回调");
        Need(Sim.YawInputs.Count == 0, "Seek 当拍不得叠加手动转动");
        Need(SeekTarget == null, "玩家接管后 Seek 应结束");

        // 4) Seek 进行中请求回中 → 不回中（避免两个动作抢镜头）
        ResetCamera();
        target = MakeTarget("甲", 500);
        CameraTurnKeys.SeekTo(target, _ => { });
        CameraTurnKeys.RequestRecenter();
        Print("Seek 中请求回中：_recenter=" + RecenterActive + "；语音=" + SpeechTexts());
        Need(!RecenterActive, "Seek 未结束时不启动回中");
        Need(!SpeechPlain().Contains("视角回中"), "Seek 中请求回中不得播报『视角回中』");
        Need(SeekTarget == target, "请求回中不得顺带取消 Seek");
        CameraTurnKeys.CancelSeek("测试收尾");
    }

    static void Case14()
    {
        ResetCamera();
        var a = MakeTarget("同名", 1500);
        var b = MakeTarget("同名", 2000);
        EnvironmentScanner.LastSpokenEnemy = new ScanTarget { Actor = a, Name = "同名" };
        Sim.AcceptLock = false;

        GameTargetLock.LockScannedEnemy();
        Print("锁 A：SeekTarget=" + (SeekTarget?.Name) + "；语音=" + SpeechTexts());
        Need(SeekTarget == a, "A 游戏拒绝且 15 米外，应进入转向 A 的 Seek");
        Need(Sim.Speech.Any(s => s.Text == "强行锁定成功"), "应播报强行锁定成功");

        int lockCountBeforeB = Sim.LockActors.Count;
        EnvironmentScanner.LastSpokenEnemy = new ScanTarget { Actor = b, Name = "同名" };
        GameTargetLock.LockScannedEnemy();
        Print("切换同名 B：SeekTarget=" + (SeekTarget?.Name) + "；ForceLockActor=" + (NavMenu.ForcedLockActor == b ? "B" : "非B"));
        Need(SeekTarget == b, "新请求应把 Seek 目标换成 B");
        Need(NavMenu.ForcedLockActor == b, "强行锁定槽应换成 B");

        Sim.AcceptLock = true;
        ((APlayerController)WkUtils.PlayerController!).ControlRotation = LookAt((APawn)WkUtils.ControlledPawn!, b);
        PumpCamera();
        Print("B 转向完成：LockedActor=" + (Sim.LockedActor?.Name ?? "null") + "；锁调用=" + string.Join(",", Sim.LockCalls.Skip(lockCountBeforeB)));
        Need(Sim.LockedActor == b, "B 转向完成后应锁上 B");
        Need(!Sim.LockActors.Skip(lockCountBeforeB).Any(x => ReferenceEquals(x, a)),
            "切换 B 之后不得再有对旧目标 A 的锁/解锁调用");
        Need(SeekTarget == null, "Seek 完成后应清空目标");

        var token = new ControlLockAttemptToken();
        int t1 = token.Begin();
        int t2 = token.Begin();
        Need(!token.IsCurrent(t1) && token.IsCurrent(t2), "开新号后旧号应判废");
        token.Cancel();
        Need(!token.IsCurrent(t2), "Cancel 后当前号应判废");
        Print("旧请求号失效规则通过");
    }

    static void Case15()
    {
        ResetCamera();
        var dead = MakeTarget("甲", 800);
        var cb = new List<bool>();
        CameraTurnKeys.SeekTo(dead, ok => cb.Add(ok));
        dead.IsDestroyed = true;
        PumpCamera();
        Print("Seek 目标销毁：回调=" + string.Join(",", cb) + "；SeekTarget=" + (SeekTarget == null ? "null" : "仍在"));
        Need(cb.Count == 1 && !cb[0], "目标销毁应回调一次 false");
        Need(SeekTarget == null, "目标销毁后应停止 Seek");

        var b = MakeTarget("乙", 900);
        var cb2 = new List<bool>();
        CameraTurnKeys.SeekTo(b, ok => cb2.Add(ok));
        ((APlayerController)WkUtils.PlayerController!).ControlRotation = LookAt((APawn)WkUtils.ControlledPawn!, b);
        PumpCamera();
        Print("随后 Seek 新目标：回调=" + string.Join(",", cb2) + "；SeekTarget=" + (SeekTarget == null ? "null" : "仍在"));
        Need(cb2.Count == 1 && cb2[0], "新目标应正常对齐回调 true");

        // 锁敌：旧记录已死 → 重扫最近活怪并改锁它
        ResetCamera();
        dead = MakeTarget("甲", 800);
        b = MakeTarget("乙", 900);
        EnvironmentScanner.LastSpokenEnemy = new ScanTarget { Actor = dead, Name = "甲" };
        EnvironmentScanner.StaleResult = true;
        EnvironmentScanner.NearestEnemyResult = new ScanTarget { Actor = b, Name = "乙" };
        Sim.AcceptLock = true;
        GameTargetLock.LockScannedEnemy();
        Print("旧目标已死重扫：LockedActor=" + (Sim.LockedActor?.Name ?? "null") + "；锁目标=" + string.Join(",", Sim.LockActors.Select(x => x?.Name ?? "null")));
        Need(Sim.LockedActor == b, "旧记录作废时应锁最近活怪 B");
        Need(!Sim.LockActors.Any(x => ReferenceEquals(x, dead)), "不得再对已死的旧目标发锁调用");
        Need(Sim.Speech.Any(s => s.Text == "原生锁定成功"), "新目标原生锁定成功后应播报");
    }

    static void Case16()
    {
        // 1) CancelSeek 清掉待执行延时动作，不回调
        ResetCamera();
        var a = MakeTarget("同名", 1000);
        bool ran = false;
        CameraTurnKeys.SeekTo(a, _ => { });
        CameraTurnKeys.RunAfter(0, () => ran = true);
        ControlCameraInput.Down.Add(VkLeft);
        CameraTurnKeys.CancelSeek("旧解锁请求");
        PumpCamera();
        Print("CancelSeek：延时动作执行=" + ran + "；SeekTarget=" + (SeekTarget == null ? "null" : "仍在"));
        Need(!ran, "CancelSeek 必须清掉未到点的延时动作");
        Need(SeekTarget == null, "CancelSeek 必须结束 Seek");

        // 2) 旧解锁请求后，已排程的旧延迟重试不得把 A 重新锁上
        ResetCamera();
        a = MakeTarget("同名", 1500);
        EnvironmentScanner.LastSpokenEnemy = new ScanTarget { Actor = a, Name = "同名" };
        Sim.AcceptLock = false;
        GameTargetLock.LockScannedEnemy();
        ((APlayerController)WkUtils.PlayerController!).ControlRotation = LookAt((APawn)WkUtils.ControlledPawn!, a);
        PumpCamera();
        var capturedRetry = (Action?)typeof(CameraTurnKeys).GetField("_afterAction",BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null);
        Need(capturedRetry!=null, "重试尚未登记");
        int beforeRelease = Sim.LockActors.Count;
        Sim.AcceptLock = true;
        GameTargetLock.ReleaseNativeManualLock("旧解锁请求");
        capturedRetry!();
        Thread.Sleep(500);
        PumpCamera();
        Print("旧解锁后旧重试：LockedActor=" + (Sim.LockedActor?.Name ?? "null")
              + "；锁调用=" + string.Join(",", Sim.LockCalls.Skip(beforeRelease)));
        Need(Sim.LockedActor == null, "旧解锁请求之后，旧延迟重试不得重新锁上 A");
        Need(!Sim.LockActors.Skip(beforeRelease).Any(x => ReferenceEquals(x, a)), "解锁后不得再出现对 A 的锁调用");

        // 3) 旧 A 的迟到重试不得抢走新目标 B（B 已原生锁上并接管锁槽）
        ResetCamera();
        a = MakeTarget("同名", 1500);
        var b = MakeTarget("同名", 2000);
        EnvironmentScanner.LastSpokenEnemy = new ScanTarget { Actor = a, Name = "同名" };
        Sim.AcceptLock = false;
        GameTargetLock.LockScannedEnemy();
        ((APlayerController)WkUtils.PlayerController!).ControlRotation = LookAt((APawn)WkUtils.ControlledPawn!, a);
        PumpCamera();

        EnvironmentScanner.LastSpokenEnemy = new ScanTarget { Actor = b, Name = "同名" };
        Sim.AcceptLock = true;
        GameTargetLock.LockScannedEnemy();
        int beforeWait = Sim.LockActors.Count;
        Thread.Sleep(500);
        PumpCamera();
        Print("迟到的旧 A 重试：LockedActor=" + (Sim.LockedActor?.Name ?? "null")
              + "；强制槽=" + (NavMenu.ForcedLockActor == a ? "A" : "非A")
              + "；后续锁调用=" + string.Join(",", Sim.LockCalls.Skip(beforeWait)));
        Need(Sim.LockedActor == b && NavMenu.ForcedLockActor == b, "迟到的旧 A 重试不得抢走 B 的原生锁或锁位");
        Need(!Sim.LockActors.Skip(beforeWait).Any(x => ReferenceEquals(x, a)), "新目标 B 之后不得出现对 A 的锁/解锁调用");
    }

    // ───────────────────────── 第四步：攻击预警换图专项 ─────────────────────────

    static readonly FieldInfo LastUnitScanField =
        typeof(AttackAlertMonitor).GetField("_lastUnitScanMs", BindingFlags.Static | BindingFlags.NonPublic)!;
    static readonly FieldInfo UnitSubsField =
        typeof(AttackAlertMonitor).GetField("_unitSubs", BindingFlags.Static | BindingFlags.NonPublic)!;
    static readonly MethodInfo RefreshUnitSubsMethod =
        typeof(AttackAlertMonitor).GetMethod("RefreshUnitSubs", BindingFlags.Static | BindingFlags.NonPublic)!;
    static readonly FieldInfo LastBellField =
        typeof(AttackAlertMonitor).GetField("_lastBellMs", BindingFlags.Static | BindingFlags.NonPublic)!;
    static readonly FieldInfo SkeletonRingsField =
        typeof(AttackAlertMonitor).GetField("_skeletonRingsPerCast", BindingFlags.Static | BindingFlags.NonPublic)!;
    static readonly MethodInfo FireBellMethod =
        typeof(AttackAlertMonitor).GetMethod("FireSkeletonBell", BindingFlags.Static | BindingFlags.NonPublic)!;
    static readonly Type BellType =
        typeof(AttackAlertMonitor).GetNestedType("SkeletonBell", BindingFlags.NonPublic)!;

    static void SetLastUnitScan(long value) => LastUnitScanField.SetValue(null, value);
    static int UnitSubCount() => ((IDictionary)UnitSubsField.GetValue(null)!).Count;
    static void CallRefreshUnitSubs() => RefreshUnitSubsMethod.Invoke(null, null);

    static void ResetBellState()
    {
        LastBellField.SetValue(null, 0L);
        ((IDictionary)SkeletonRingsField.GetValue(null)!).Clear();
        Sim.Beeps.Clear();
        Sim.Speech.Clear();
    }

    static void FireBell(AActor actor)
    {
        var bell = Activator.CreateInstance(BellType, nonPublic: true)!;
        void Set(string name, object value) => BellType.GetField(name)!.SetValue(bell, value);
        Set("Key", 42L);
        Set("Actor", actor);
        Set("Name", "怪");
        Set("Skill", 1);
        Set("Cast", 1000L);
        Set("CastKey", "anim#1000");
        Set("Pos", 1.0f);
        Set("LeadMs", 400);
        FireBellMethod.Invoke(null, new[] { bell });
    }

    static void ResetAttack()
    {
        AttackAlertMonitor.Stop();
        Sim.Reset();
        EnvironmentScanner.ResetForTest();
        WorldEntityScanner.ResetForTest();
        A11yLog.Warnings.Clear();
    }

    static void Case17()
    {
        ResetAttack();
        var ctxA = new UObject();
        var ctxB = new UObject();
        var colA = new BGS_GSEventCollection();
        var colB = new BGS_GSEventCollection();
        Sim.UnitInBattleCollection = colA;

        // A：重复 TryInit 只订一份
        AttackAlertMonitor.TryInit(ctxA);
        Print("A 首次 TryInit：EventDriven=" + AttackAlertMonitor.EventDriven + "；A 处理器=" + colA.HandlerCount);
        Need(AttackAlertMonitor.EventDriven, "A 订阅成功后应接管");
        Need(colA.HandlerCount == 1, "A 事件集应恰好一份订阅");
        AttackAlertMonitor.TryInit(ctxA);
        Print("A 再次 TryInit：A 处理器=" + colA.HandlerCount);
        Need(colA.HandlerCount == 1, "同一事件集重复 TryInit 不得重复订阅");
        var capturedOld = colA.RawHandler;

        // 切 B：连续失败时两边都不接管
        Sim.UnitInBattleCollection = colB;
        colB.ThrowOnAdd = true;
        AttackAlertMonitor.TryInit(ctxB);
        AttackAlertMonitor.TryInit(ctxB);
        Print("B 连续失败：EventDriven=" + AttackAlertMonitor.EventDriven + "；A 处理器=" + colA.HandlerCount + "；B 处理器=" + colB.HandlerCount);
        Need(!AttackAlertMonitor.EventDriven, "B 订阅失败后不得保留『已接管』标志");
        Need(colA.HandlerCount == 0, "切走之后旧 A 事件集的处理器应释放");
        Need(colB.HandlerCount == 0, "B 订阅失败不应留下处理器");

        // 放行旧 A 回调：不得触发任何单位订阅
        var pawn = new APawn { Name = "玩家" };
        WkUtils.ControlledPawn = pawn;
        var enemy = new BGUCharacterCS { Name = "怪", ResId = 1, Address = new IntPtr(777) };
        GameState.IsInGame = true;
        int subsBefore = UnitSubCount();
        capturedOld?.Invoke(enemy, "guid", 0, false);
        Print("放行旧 A 回调：单位订阅数 " + subsBefore + " → " + UnitSubCount());
        Need(UnitSubCount() == subsBefore, "旧 A 回调放行后不得新增单位订阅");

        // 未到扫描间隔不扫描；满足间隔才进获取敌人列表分支
        SetLastUnitScan(AttackAlertMonitor.NowMs);
        WorldEntityScanner.ResetForTest();
        CallRefreshUnitSubs();
        Print("未到 3000ms：Fresh=" + WorldEntityScanner.FreshCalls + "；Cached=" + WorldEntityScanner.CachedCalls);
        Need(WorldEntityScanner.FreshCalls == 0 && WorldEntityScanner.CachedCalls == 0, "未到扫描间隔不得扫描");
        SetLastUnitScan(AttackAlertMonitor.NowMs - 3001);
        CallRefreshUnitSubs();
        Print("间隔满足：Fresh=" + WorldEntityScanner.FreshCalls + "；Cached=" + WorldEntityScanner.CachedCalls);
        Need(WorldEntityScanner.FreshCalls == 1, "间隔满足后应进入获取敌人列表的分支");

        // B 重试成功：接管后不重复全场扫描
        WorldEntityScanner.ResetForTest();
        WorldEntityScanner.CachedEnemies = new List<AActor> { enemy };
        colB.ThrowOnAdd = false;
        SetLastUnitScan(AttackAlertMonitor.NowMs - 3001);
        AttackAlertMonitor.TryInit(ctxB);
        Print("B 重试成功：EventDriven=" + AttackAlertMonitor.EventDriven + "；B 处理器=" + colB.HandlerCount
              + "；Fresh=" + WorldEntityScanner.FreshCalls + "；Cached=" + WorldEntityScanner.CachedCalls);
        Need(AttackAlertMonitor.EventDriven && colB.HandlerCount == 1, "B 重试成功后应接管并只有一份订阅");
        Need(WorldEntityScanner.FreshCalls == 0, "接管成功后不得再做全场枚举（缓存非空时只暖一次缓存读取）");
        Need(WorldEntityScanner.CachedCalls >= 1, "接管成功后应只走缓存暖场的读取");
        SetLastUnitScan(AttackAlertMonitor.NowMs - 3001);
        CallRefreshUnitSubs();
        Need(WorldEntityScanner.FreshCalls == 0, "接管后的后续节拍仍不得全场扫描");

        // Stop 两次再启动仍可工作
        AttackAlertMonitor.Stop();
        AttackAlertMonitor.Stop();
        Need(!AttackAlertMonitor.EventDriven && colB.HandlerCount == 0, "Stop 两次后应完全退订");
        AttackAlertMonitor.TryInit(ctxB);
        Print("停止两次后重启：EventDriven=" + AttackAlertMonitor.EventDriven + "；B 处理器=" + colB.HandlerCount);
        Need(AttackAlertMonitor.EventDriven && colB.HandlerCount == 1, "停止两次后重启仍应接管");
        AttackAlertMonitor.Stop();

        // 预警目标死亡 / 切敌 / 资源（HRTF）暂缺：只走已有守卫，不新增判定
        ResetBellState();
        var liveActor = new BGUCharacterCS { Name = "怪甲", ResId = 2, Address = new IntPtr(901) };
        Sim.LockedActor = null;   // 没有锁定其他目标（nil 表示无人可锁 → 该响）
        SpatialBeep.IsReady = true;
        FireBell(liveActor);
        Print("预警守卫-存活目标：Beep=" + Sim.Beeps.Count + "；语音=" + SpeechTexts());
        Need(Sim.Beeps.Count == 1 && Sim.Speech.Count == 0, "存活目标应走方向音");

        ResetBellState();
        var deadActor = new BGUCharacterCS { Name = "怪乙", ResId = 3, Address = new IntPtr(902), IsDestroyed = true };
        FireBell(deadActor);
        Print("预警守卫-目标死亡：Beep=" + Sim.Beeps.Count + "；语音=" + SpeechTexts());
        Need(Sim.Beeps.Count == 0 && Sim.Speech.Count == 0, "目标已销毁不得再响铃/播报");

        ResetBellState();
        Sim.LockedActor = new AActor { Name = "另一个目标" };
        FireBell(liveActor);
        Print("预警守卫-切敌（锁定目标不是玩家）：Beep=" + Sim.Beeps.Count + "；语音=" + SpeechTexts());
        Need(Sim.Beeps.Count == 0 && Sim.Speech.Count == 0, "敌人锁定的不是玩家时不得响铃");

        ResetBellState();
        Sim.LockedActor = null;
        SpatialBeep.IsReady = false;
        FireBell(liveActor);
        Print("预警守卫-资源暂缺（HRTF 未就绪）：Beep=" + Sim.Beeps.Count + "；语音=" + SpeechTexts());
        Need(Sim.Beeps.Count == 0 && Sim.Speech.Count == 1 && Sim.Speech[0].Text == "躲" && Sim.Speech[0].Interrupt,
            "HRTF 未就绪应退回当场念「躲」");
        SpatialBeep.IsReady = true;

        var checks = CheckAlertSource();
        Need(checks.All(c => !c.StartsWith("失败", StringComparison.Ordinal)), "预警换图源码规则被破坏");
        foreach (var c in checks) Print(c);
    }
}
