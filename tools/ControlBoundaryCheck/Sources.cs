using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WkAccess.A11y;

public static partial class Program
{
    static string Src(string rel) => File.ReadAllText(Path.Combine(_root, rel)).Replace("\r\n", "\n");

    static int CountOf(string text, string needle)
    {
        int count = 0, idx = 0;
        while ((idx = text.IndexOf(needle, idx, StringComparison.Ordinal)) >= 0) { count++; idx += needle.Length; }
        return count;
    }

    static void CheckCount(List<string> results, string label, string text, string needle, int expected)
    {
        int actual = CountOf(text, needle);
        results.Add(actual == expected
            ? $"通过：{label}（{needle} = {actual}）"
            : $"失败：{label}：{needle} 实际 {actual} 次，预期 {expected} 次");
    }

    static void CheckContains(List<string> results, string label, string text, string needle)
    {
        bool ok = text.IndexOf(needle, StringComparison.Ordinal) >= 0;
        results.Add(ok ? $"通过：{label}" : $"失败：{label}：缺少 {needle}");
    }

    static void CheckOrder(List<string> results, string label, string text, params string[] needles)
    {
        int last = -1;
        foreach (var n in needles)
        {
            int i = text.IndexOf(n, StringComparison.Ordinal);
            if (i < 0) { results.Add($"失败：{label}：缺少 {n}"); return; }
            if (i <= last) { results.Add($"失败：{label}：顺序不符（{n} 出现在前一项之前）"); return; }
            last = i;
        }
        results.Add($"通过：{label}");
    }

    static string Section(string text, string startMarker, string endMarker)
    {
        int s = text.IndexOf(startMarker, StringComparison.Ordinal);
        if (s < 0) return "";
        int e = text.IndexOf(endMarker, s + startMarker.Length, StringComparison.Ordinal);
        return e < 0 ? text.Substring(s) : text.Substring(s, e - s);
    }

    // ───────── 交互与环境扫描 ─────────

    static List<string> CheckInteractSource()
    {
        var r = new List<string>();
        var monitor = Src("BM/InteractMonitor.cs");
        var speaker = Src("A11yMod/InteractSpeaker.cs");
        var scanner = Src("BM/Navigation/EnvironmentScanner.cs");
        var scanSpeaker = Src("A11yMod/EnvironmentScanSpeaker.cs");
        var typeNames = Src("BM/Features/Control/ControlInteractTypeNames.cs");

        CheckContains(r, "交互按引用去重", monitor, "if (newRef == _lastBestRef) return;");
        CheckOrder(r, "明确离开先于引用防重", Section(monitor, "public static void OnBestInteractChanged(", "static string? BuildSpeakText("), "if (newRef == null || !GameState.IsInGame)", "_reannouncePending = false;", "if (newRef == _lastBestRef) return;");
        CheckCount(r, "监控层不再直接输出", monitor, "A11yTolk.Speak(", 0);
        CheckCount(r, "补报事件单一出口", monitor, "OnReannounce?.Invoke(text!);", 1);
        CheckContains(r, "交互按 InteractiveUnitID 去重", monitor, "if (data.InteractiveUnitID == _lastUnitId) return;");
        CheckCount(r, "补报走追加通道且只一处", speaker, "A11yTolk.Speak(text, interrupt: false);", 1);
        CheckCount(r, "普通交互事件只一处", monitor, "OnInteractTextChanged?.Invoke(text!);", 1);
        var force = Section(monitor, "public static void ForceReannounce()", "static readonly");
        CheckOrder(r, "ForceReannounce：先置标记再清两个防重值", force,
            "_reannouncePending = true;", "_lastBestRef = null;", "_lastUnitId = -1;");
        CheckCount(r, "交互类型映射共用唯一一份（InteractMonitor）", monitor, "ControlInteractTypeNames.TryGet(", 1);
        CheckCount(r, "交互类型映射共用唯一一份（EnvironmentScanner）", scanner, "ControlInteractTypeNames.TryGet(", 1);
        CheckCount(r, "InteractMonitor 不再私存类型映射", monitor, "new Dictionary<EInteractType, string>", 0);
        CheckCount(r, "EnvironmentScanner 不再私存类型映射", scanner, "new Dictionary<EInteractType, string>", 0);
        CheckCount(r, "共享类型映射含 12 项", typeNames, "{ EInteractType.", 12);

        CheckCount(r, "InteractSpeaker 普通交互抢断", speaker, "A11yTolk.Speak(text, interrupt: true);", 1);
        CheckCount(r, "InteractSpeaker 订阅", speaker, "InteractMonitor.OnInteractTextChanged += OnInteractTextChanged;", 1);
        CheckCount(r, "InteractSpeaker 退订", speaker, "InteractMonitor.OnInteractTextChanged -= OnInteractTextChanged;", 1);

        CheckCount(r, "扫描代际/存活检查两处（叮声跟随与延迟念词）", scanSpeaker, "if (gen != SpeechGen || !_alive)", 2);
        CheckCount(r, "扫描取消递增代际", scanSpeaker, "SpeechGen++;          // 作废挂起的延迟语音", 1);
        CheckCount(r, "扫描播报代际自增", scanSpeaker, "int gen = ++SpeechGen;", 1);
        return r;
    }

    // ───────── 战斗追踪（跨工具规则核对） ─────────

    static List<string> CheckCombatTrackerBusySource()
    {
        var r = new List<string>();
        var t = Src("BM/Battle/CombatTracker.cs");
        CheckCount(r, "忙时跳过入口唯一", t, "if (!QuietEnough())", 1);
        var quiet = Section(t, "if (!QuietEnough())", "OnAnnounce?.Invoke(text);");
        CheckContains(r, "忙时跳过直接 return（不延迟重放）", quiet, "return;");
        CheckCount(r, "追踪文本只经 OnAnnounce 发布", t, "OnAnnounce?.Invoke(text);", 1);
        CheckCount(r, "CombatTracker 仍直接调用 PassiveSpeech", t, "PassiveSpeech.Announce(text", 0);
        CheckContains(r, "忙时还含导航菜单/输入页闸", t, "if (NavMenu.CurrentMode != NavMenu.Mode.Idle || EnvironmentScanSpeaker.IsInputPageBlocked())");
        CheckContains(r, "3000ms 追踪节奏未变", t, "const int INTERVAL_MS = 3000;");
        CheckContains(r, "4500ms 命中保持未变", t, "const int HIT_HOLD_MS = 4500;");
        CheckContains(r, "1200ms 多目标伤害窗未变", t, "const int HIT_SPLASH_MS = 1200;");
        return r;
    }

    static List<string> CheckCombatTrackerRestartSource()
    {
        var r = new List<string>();
        var t = Src("BM/Battle/CombatTracker.cs");
        CheckCount(r, "定时器投递前和执行前各校验一次身份", t, "if (!TimerStillCurrent(state, round)) return;", 2);
        CheckContains(r, "Stop/关闭递增开关轮次", t, "Interlocked.Increment(ref _switchRound);");
        CheckCount(r, "2000ms 补扫窗口未变", t, "const int FRESH_SCAN_MIN_MS = 2000;", 1);
        return r;
    }

    // ───────── 攻击预警 ─────────

    static List<string> CheckAlertSource()
    {
        var r = new List<string>();
        var t = Src("BM/Battle/AttackAlertMonitor.cs");
        var gate = Src("BM/Features/Control/ControlAlertGate.cs");
        CheckCount(r, "场景轮询驱动预警", Src("BM/SceneMonitor.Polling.cs"), "PollAttackAlert(world, AttackAlertMonitor.NowMs);", 1);
        var sound = Src("A11yMod/Features/Control/ControlAlertSound.cs");

        CheckCount(r, "全局响铃闸唯一接入", t, "ControlAlertGate.PassGlobal(ref _lastBellMs, NowMs, BELL_GATE_MS)", 1);
        CheckCount(r, "每招响铃上限唯一接入", t, "ControlAlertGate.PassCastCap(_skeletonRingsPerCast, b.Key, b.Cast, MAX_SKELETON_RING_PER_CAST)", 1);
        CheckCount(r, "总入口安装预警出口", Src("ModMain.cs"), "global::WkAccess.A11yMod.Features.Control.ControlAlertSound.Install();", 1);
        CheckCount(r, "AttackAlertMonitor 不再直接 PlayDodge", t, "SpatialBeep.PlayDodge(az", 0);
        CheckCount(r, "AttackAlertMonitor 不再直接念兜底文字", t, "A11yTolk.Speak(\"躲\"", 0);
        CheckCount(r, "方向音/兜底入口：Dodge 两处", sound, "public static void Dodge", 1);
        CheckCount(r, "方向音/兜底入口：Move 一处", sound, "public static void Move", 1);
        CheckCount(r, "AttackAlertMonitor 调 Dodge 两次", t, "DodgeAlert?.Invoke(az, dist);", 2);
        CheckCount(r, "AttackAlertMonitor 调 Move 一次", t, "MoveAlert?.Invoke(az, dist);", 1);
        CheckCount(r, "兜底文字仍为「躲」", sound, "A11yTolk.Speak(\"躲\", interrupt: true);", 1);
        CheckCount(r, "兜底文字仍为「它动了」", sound, "A11yTolk.Speak(\"它动了\", interrupt: true);", 1);
        CheckCount(r, "响铃闸比较符仍为 <", gate, "if (nowMs - lastMs < gateMs) return false;", 1);
        CheckCount(r, "每招上限比较符仍为 >=", gate, "if (e.Count >= max) return false;", 1);

        CheckContains(r, "350ms 全局闸常量未变", t, "const int BELL_GATE_MS = 350;");
        CheckContains(r, "每招 5 声上限未变", t, "const int MAX_SKELETON_RING_PER_CAST = 5;");
        CheckContains(r, "3000ms 订阅扫描间隔未变", t, "const int UNIT_SCAN_INTERVAL_MS = 3000;");
        CheckContains(r, "400ms 预警提前量未变", t, "const int WARN_LEAD_MS = 400;");
        CheckContains(r, "弹波同怪 600ms 间隔未变", t, "const int WAVE_BELL_MIN_GAP_MS = 600;");
        CheckContains(r, "弹波每招 2 声上限未变", t, "const int MAX_WAVE_BELLS_PER_CAST = 2;");
        CheckContains(r, "位移窗同怪 800ms 间隔未变", t, "const int MOVE_BELL_MIN_GAP_MS = 800;");

        // 2026-12 老师修复的换图订阅：顺序与标志语义
        var tryInit = Section(t, "public static void TryInit(UObject context)", "public static void Stop()");
        CheckOrder(r, "TryInit 先订阅单位进战斗再 RefreshUnitSubs（失败后由扫描兜底）", tryInit,
            "SubscribeUnitInBattle(context);", "RefreshUnitSubs();");
        CheckContains(r, "TryInit 仍调用 EnsureBellTimer", tryInit, "EnsureBellTimer();");
        CheckOrder(r, "订阅成功才置 EventDriven（+= 之后）", t,
            "col.Evt_BGS_UnitInBattle += handler;", "_eventDriven = true;");
        CheckOrder(r, "退订先恢复为未接管再解绑旧事件集", t,
            "_eventDriven = false;", "var previous = _battleEvents;");
        CheckContains(r, "订阅失败 catch 走统一退订", t,
            "catch (Exception ex)\n        {\n            UnsubscribeUnitInBattle();");
        CheckContains(r, "事件驱动时早退且保留缓存暖场", t, "if (_eventDriven) { WarmSceneCacheOnce(); return; }");
        CheckContains(r, "未到扫描间隔直接返回", t, "if (now - _lastUnitScanMs < UNIT_SCAN_INTERVAL_MS) return;");
        CheckCount(r, "RefreshUnitSubs 只有一个入口方法", t, "static void RefreshUnitSubs()", 1);
        return r;
    }

    // ───────── 输入识别 / 菜单拦截 ─────────

    static List<string> CheckInputSource()
    {
        var r = new List<string>();
        var x = Src("BM/Navigation/XInputPoller.cs");
        var kb = Src("A11yMod/KeyboardPoller.cs");
        var menu = Src("A11yMod/KeyBindings.cs");
        var capture = Src("A11yMod/KeyCapture.cs");

        CheckCount(r, "双击判据接入 6 处", x, "ControlGestureRules.IsDoublePress", 6);
        CheckCount(r, "长按判定接入 1 处", x, "ControlGestureRules.IsLongHold", 1);
        CheckCount(r, "短按判据接入 3 处", x, "ControlGestureRules.IsShortTap", 3);
        CheckCount(r, "三连判据接入 1 处", x, "ControlGestureRules.IsTriplePress", 1);
        CheckCount(r, "陈旧账判据（手柄）接入 1 处", x, "ControlGestureRules.IsStale(now, _lastKeyEventAt, StaleClearMs)", 1);
        CheckCount(r, "陈旧账判据（键盘）接入 1 处", kb, "ControlGestureRules.IsStale(now, _lastEventAt, StaleClearMs)", 1);
        CheckCount(r, "长按看门狗重挂间隔接入 1 处", x, "ControlGestureRules.LongWatchRearmDelay(blockedByUi, LONG_PRESS_MS, LONG_RECHECK_MS)", 1);

        CheckContains(r, "长按阈值 500ms 未变", x, "const long LONG_PRESS_MS = 500;");
        CheckContains(r, "十字双击阈值 400ms 未变", x, "const long DOUBLE_PRESS_MS = 400;");
        CheckContains(r, "L3 双击阈值 500ms 未变", x, "const long L3_DOUBLE_MS = 500;");
        CheckContains(r, "RB 短按上限 400ms 未变", x, "const long RB_TAP_MS = 400;");
        CheckContains(r, "状态键双击阈值 500ms 未变", x, "const long STATUS_DOUBLE_MS = 500;");
        CheckContains(r, "LT 短按上限 400ms 未变", x, "const long LT_TAP_MS = 400;");
        CheckContains(r, "长按复查间隔 50ms 未变", x, "const long LONG_RECHECK_MS = 50;");
        CheckContains(r, "陈旧清账阈值 2000ms 未变（手柄）", x, "const int StaleClearMs = 2000;");
        CheckContains(r, "陈旧清账阈值 2000ms 未变（键盘）", kb, "const int StaleClearMs = 2000;");

        CheckCount(r, "手柄上键长按挂表唯一", x, "_upWatch.Arm(UpLongTry, LONG_PRESS_MS);", 1);
        CheckContains(r, "手柄上键长按走同一入口", x, "_upWatch.Ready(NavMenu.OnUpLongPress);");
        CheckContains(r, "手柄上键长按守卫", x, "if (_chordGate || EnvironmentScanSpeaker.IsInputPageBlocked() || PlayerAttrMenu.IsOpen)");
        CheckContains(r, "键盘失焦保护仍在", kb, "if (!GameWindow.IsForeground())");
        CheckContains(r, "改键态优先拦截（键盘按下）", kb, "if (KeyCapture.TryKeyDown(key)) return;");
        CheckContains(r, "改键态拦截（手柄按下）", x, "if (KeyCapture.IsActive)");
        CheckCount(r, "改键态取消键唯一", capture, "public static void Cancel()", 1);
        CheckContains(r, "菜单拦截 F2 入口存在", menu, "KeyTable.Add(\"kb.menu.story\", \"剧情站点菜单\", EKeys.F2, OnStoryMenuKey);");
        return r;
    }

    static List<string> CheckMenuSource()
    {
        var r = new List<string>();
        var menu = Src("A11yMod/KeyBindings.cs");
        CheckContains(r, "全解意图仍转交原入口", menu, "KeyTable.Add(\"kb.lock.unlockAll\", \"解锁全部目标\", EKeys.Enter, KeyboardHotkeys.UnlockAllLocks,");
        CheckCount(r, "F2 意图登记唯一", menu, "KeyTable.Add(\"kb.menu.story\"", 1);
        CheckCount(r, "F3 意图登记唯一", menu, "KeyTable.Add(\"kb.menu.settings\"", 1);
        CheckContains(r, "F2 默认键为 F2", menu, "KeyTable.Add(\"kb.menu.story\", \"剧情站点菜单\", EKeys.F2, OnStoryMenuKey);");
        CheckContains(r, "F3 默认键为 F3", menu, "KeyTable.Add(\"kb.menu.settings\", \"设置菜单\", EKeys.F3, OnMenuKey);");

        var story = Section(menu, "static void OnStoryMenuKey()", "static void OnConfirmKey()");
        CheckOrder(r, "F2：复查门先返回 → 仅 Idle 过战斗主界面闸 → 交 NavMenu.OnUpLongPress", story,
            "if (ReviewMode.IsOpen) return;",
            "if (NavMenu.CurrentMode == NavMenu.Mode.Idle && !MenuGate.CanOpenInBattle(out string why))",
            "NavMenu.OnUpLongPress();");

        var key = Section(menu, "static void OnMenuKey()", "static void OnEscapeKey()");
        CheckOrder(r, "F3：复查门开着先关闭 → 否则切换设置菜单", key,
            "if (ReviewMode.IsOpen) { ReviewMode.Toggle(); return; }",
            "SettingsMenu.Toggle();");

        var esc = Section(menu, "static void OnEscapeKey()", "static void OnUpKey()");
        CheckOrder(r, "ESC：改键取消 → 复查关闭 → 设置关闭", esc,
            "if (KeyCapture.IsActive)", "if (ReviewMode.IsOpen)", "if (SettingsMenu.IsOpen)");
        return r;
    }

    // ───────── 手动镜头与战斗锁敌 ─────────

    static List<string> CheckCameraSource()
    {
        var r = new List<string>();
        var cam = Src("A11yMod/CameraTurnKeys.cs");
        var lockSrc = Src("A11yMod/GameTargetLock.cs");
        var tick = Section(cam, "static void Tick()", "static void EndBurst()");

        CheckOrder(r, "Tick 顺序：回中 → Seek → AutoPath → 方向键", tick,
            "if (_recenter) { StepRecenter(); return; }",
            "if (_seekTarget != null) { StepSeek(); return; }",
            "bool left = KeyDown(VK_LEFT), right = KeyDown(VK_RIGHT);",
            "bool manual = left || right || up || down;",
            "if (!manual && AutoPath.Armed && Allowed(out _, CameraUser.AutoPath))",
            "if (apPc != null && apPawn != null && AutoPath.Step(apPc, apPawn)) return;");
        CheckOrder(r, "方向键门禁通过且控制器可用才交还控制", tick,
            "if (!Allowed(out string why))", "if (pc == null)",
            "AutoPath.NotePlayerTurnedCamera(\"按了方向键\");",
            "if (left) pc.AddYawInput(");
        CheckOrder(r, "回中确认有效再接管", Section(cam, "public static void RequestRecenter()", "static void StepRecenter()"),
            "if (!RecenterEnabled)", "if (!Allowed(out string why, CameraUser.Recenter))",
            "if (locked != null)", "AutoPath.NotePlayerTurnedCamera(\"按了视角回中\");", "_recenter = true;");
        CheckCount(r, "AutoPath.Step 返回 true 后立即 return", tick, "if (apPc != null && apPawn != null && AutoPath.Step(apPc, apPawn)) return;", 1);
        CheckCount(r, "相机设备读取唯一入口", cam, "return ControlCameraInput.IsKeyDown(vk);", 1);
        CheckCount(r, "CameraTurnKeys 不再自留 GetAsyncKeyState", cam, "GetAsyncKeyState", 0);
        CheckCount(r, "启停都通知 AutoPath.ResetRuntime", cam, "AutoPath.ResetRuntime();", 2);
        var cancel = Section(cam, "public static void CancelSeek(string why)", "public static void RequestRecenter()");
        CheckContains(r, "CancelSeek 清掉待执行完成回调", cancel, "_seekDone = null;");
        CheckContains(r, "CancelSeek 清掉延时动作", cancel, "_afterAction = null;");
        CheckCount(r, "CancelSeek 不重新发起转向/锁敌", cancel, "SeekTo(", 0);

        CheckContains(r, "引擎输入缩放未变", cam, "internal const float EngineInputScale = 2.5f;");
        CheckContains(r, "自动转向速度常量未变", cam, "internal const float AutoSpeedDegPerSec = YawDegPerSec * EngineInputScale;");
        CheckContains(r, "NativeLockName 签名未变", cam, "internal static string? NativeLockName(AActor pawn)");
        CheckContains(r, "SeekTo 签名未变", cam, "public static void SeekTo(AActor target, Action<bool> onDone)");
        CheckContains(r, "CancelSeek 签名未变", cam, "public static void CancelSeek(string why)");

        CheckContains(r, "锁敌入口签名未变", lockSrc, "public static void LockScannedEnemy(bool alwaysForceSlot = false)");
        CheckCount(r, "锁敌新请求开新号", lockSrc, "_attempt.Begin()", 1);
        CheckCount(r, "解锁请求作废旧号", lockSrc, "_attempt.Cancel()", 1);
        CheckCount(r, "锁敌回调与重试两处核对序号", lockSrc, "_attempt.IsCurrent", 2);
        CheckCount(r, "两处解锁及新锁请求取消旧转向", lockSrc, "CameraTurnKeys.CancelSeek(", 3);
        CheckCount(r, "强行锁定前落闸", lockSrc, "AutoPath.NoteMonsterForcedLock()", 1);
        CheckCount(r, "装锁失败时撤回闸", lockSrc, "AutoPath.ReleaseMonsterForcedLock()", 1);
        CheckCount(r, "ReleaseNativeManualLock 返回值枚举保留", lockSrc, "public enum NativeUnlock", 1);
        foreach (var name in new[] { "Nothing", "Released", "NotManual", "Failed" })
            CheckContains(r, "NativeUnlock 保留 " + name, lockSrc, name + ",");
        return r;
    }

    static List<string> CheckSources()
    {
        var all = new List<string>();
        all.AddRange(CheckInteractSource());
        all.AddRange(CheckCombatTrackerBusySource());
        all.AddRange(CheckCombatTrackerRestartSource());
        all.AddRange(CheckAlertSource());
        all.AddRange(CheckInputSource());
        all.AddRange(CheckMenuSource());
        all.AddRange(CheckCameraSource());
        return all;
    }
}
