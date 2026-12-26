using System.Text;
using System.Text.Json;
using UnrealEngine.InputCore;
using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Features.Control;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;

namespace WkAccess.ReviewShortcutCheck;

internal sealed class CheckFailed : Exception { public CheckFailed(string m) : base(m) { } }

internal static class Check
{
    public static void True(bool ok, string what) { if (!ok) throw new CheckFailed(what); }
    public static void False(bool ok, string what) { if (ok) throw new CheckFailed(what); }
    public static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new CheckFailed($"{what}: 期望[{expected}] 实际[{actual}]");
    }
    public static void Sequence<T>(IEnumerable<T> expected, IEnumerable<T> actual, string what)
    {
        var e = expected.ToArray(); var a = actual.ToArray();
        if (!e.SequenceEqual(a))
            throw new CheckFailed($"{what}: 期望[{string.Join(" | ", e)}] 实际[{string.Join(" | ", a)}]");
    }
}

internal sealed record Outcome(string Id, bool Passed, string Detail);

internal static class Program
{
    static readonly List<Outcome> Outcomes = new();
    static readonly Dictionary<string, string> FailureTokens = new()
    {
        ["K01-TempBindingOpensReviewAtLatest"] = "SHORTCUT_OPENS_REVIEW_ONLY",
        ["K05-DoublePressAndModifiersNoToggle"] = "DOUBLE_SHORTCUT_NO_TOGGLE",
        ["K06-KeyboardPageAndEnterStayInReview"] = "PAGE_KEYS_REVIEW_ONLY_NO_POTION",
        ["P03-GamepadAConfirmBReturns"] = "PAD_A_REREAD_B_CLOSES",
        ["P10-PreHeldDirectionClearedOnShortcutOpen"] = "STALE_PREHELD_RELEASE_NO_SCAN",
        ["S03-RereadNeverWritesHistory"] = "REREAD_NOT_WRITTEN_TO_HISTORY",
    };
    public static string Work = "";
    static int _caseNo;

    static void Case(string id, Func<string> body)
    {
        try
        {
            string detail = body();
            Outcomes.Add(new Outcome(id, true, detail));
            Console.WriteLine($"[PASS] {id} | {detail}");
        }
        catch (Exception ex)
        {
            string detail = ex is CheckFailed ? ex.Message : $"{ex.GetType().Name}: {ex.Message}";
            if (FailureTokens.TryGetValue(id, out string? token)) detail = token + " | " + detail;
            Outcomes.Add(new Outcome(id, false, detail));
            Console.WriteLine($"[FAIL] {id} | {detail}");
            if (ex is not CheckFailed) Console.WriteLine("       " + (ex.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim());
        }
    }

    static int Main()
    {
        Work = Environment.GetEnvironmentVariable("REVIEW_SHORTCUT_WORK") ?? Path.Combine(AppContext.BaseDirectory, "manual-work");
        Directory.CreateDirectory(Work);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        RunCases();
        sw.Stop();
        int pass = Outcomes.Count(x => x.Passed), fail = Outcomes.Count - pass;
        string report = Environment.GetEnvironmentVariable("REVIEW_SHORTCUT_REPORT") ?? Path.Combine(AppContext.BaseDirectory, "results.txt");
        string json = Environment.GetEnvironmentVariable("REVIEW_SHORTCUT_JSON") ?? Path.ChangeExtension(report, ".json");
        var sb = new StringBuilder();
        sb.AppendLine("ReviewShortcutCheck · AD659-05 第23项语音复查独立快捷键");
        sb.AppendLine($"time_utc={DateTime.UtcNow:O}");
        sb.AppendLine($"runtime={System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");
        sb.AppendLine($"elapsed_ms={sw.ElapsedMilliseconds}");
        sb.AppendLine($"passed={pass}; failed={fail}; total={Outcomes.Count}");
        sb.AppendLine("---- cases ----");
        foreach (var o in Outcomes) sb.AppendLine($"[{(o.Passed ? "PASS" : "FAIL")}] {o.Id} | {o.Detail}");
        sb.AppendLine("---- end ----");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(report))!);
        File.WriteAllText(report, sb.ToString(), new UTF8Encoding(false));
        File.WriteAllText(json, JsonSerializer.Serialize(new
        {
            suite = "ReviewShortcutCheck", ad659 = "AD659-05", item = 23, passed = pass, failed = fail, total = Outcomes.Count,
            elapsedMs = sw.ElapsedMilliseconds, outcomes = Outcomes
        }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), new UTF8Encoding(false));
        Console.WriteLine($"SUMMARY pass={pass} fail={fail} total={Outcomes.Count}");
        Console.WriteLine($"REPORT {report}");
        return fail == 0 ? 0 : 1;
    }

    static void RunCases()
    {
        // ===== 键盘真实入口：真实 KeyboardPoller + KeyTable + ReviewShortcutAction =====
        Case("K01-TempBindingOpensReviewAtLatest", () =>
        {
            var h = new Harness(3);
            Check.False(ReviewMode.IsOpen, "初始门应关");
            h.Tap(EKeys.F9);
            Check.True(ReviewMode.IsOpen, "F9 临时绑定应打开复查");
            Check.Equal(0, NavMenu.StoryOpenCalls, "不得错开 F2 剧情菜单");
            Check.Sequence(new[] { "复查，共3条。条目003" }, A11yTolk.Calls.Select(x => x.Text), "应从同一份记录最新条直接开始");
            Check.True(A11yTolk.Calls[0].Interrupt, "沿用逐条打断式读屏出口");
            Check.Equal(1, h.KeyboardCallbacks, "一次输入一次回调");
            Check.True(h.KeyboardLastHandled, "命中动作已消费");
            Check.Equal(3, SpeechHistory.Count, "打开不写历史");
            return "SHORTCUT_OPENS_REVIEW_ONLY open=true story=0 speech='复查，共3条。条目003' callbacks=1 handled=true history=3";
        });

        Case("K02-EmptyThenNewRecord", () =>
        {
            var h = new Harness(0);
            h.Tap(EKeys.F9);
            Check.True(ReviewMode.IsOpen, "空表也进入原复查门");
            Check.Sequence(new[] { "复查，没有记录" }, A11yTolk.Calls.Select(x => x.Text), "空表原文");
            SpeechHistory.Add("迟到001");
            A11yTolk.ClearCalls();
            h.Tap(EKeys.F9);
            Check.True(ReviewMode.IsOpen, "空表重按快捷入口仍保持打开");
            Check.Equal(0, A11yTolk.Calls.Length, "已打开时不重放开场白、不关闭");
            h.Tap(EKeys.Enter); // 空游标 Enter 重读，原 HistoryCursor 会落到现有唯一/最新
            Check.True(A11yTolk.Calls.Length >= 1, "新记录进入后可重读");
            Check.True(A11yTolk.Calls[^1].Text.Contains("迟到001"), $"空游标重读应读到新记录，实际 {A11yTolk.Calls[^1].Text}");
            return $"empty open='复查，没有记录'; second F9 no speech; add then Enter -> '{A11yTolk.Calls[^1].Text}'";
        });

        Case("K03-Boundaries1_200_201", () =>
        {
            foreach (int n in new[] { 1, 200, 201 })
            {
                var h = new Harness(n);
                h.Tap(EKeys.F9);
                int stored = Math.Min(n, 200);
                Check.Equal(stored, SpeechHistory.Count, $"{n} 条输入后内存保留");
                Check.Equal($"复查，共{stored}条。条目{n:D3}", A11yTolk.Calls.Single().Text, $"{n} 条从最新开始");
                Check.True(ReviewMode.IsOpen, $"{n} 条门开");
            }
            return "1→'复查，共1条。条目001'; 200→latest 200; 201→stored200 latest 201";
        });

        Case("K04-BrowseNewInsertionAndEviction", () =>
        {
            var h = new Harness(200);
            h.Tap(EKeys.F9);
            h.Tap(EKeys.Up);
            Check.Equal("条目199", A11yTolk.Calls[^1].Text, "从最新200向旧一条");
            SpeechHistory.Add("条目201");
            Check.Equal(0, h.WheelUpActions + h.WheelDownActions + h.ScanActions + h.StoryActions, "新增记录本身不触发世界动作");
            h.Tap(EKeys.Up);
            Check.Equal("条目198", A11yTolk.Calls[^1].Text, "新记录进入后原游标不漂移");
            h.Tap(EKeys.Home);
            Check.Equal("条目002", A11yTolk.Calls[^1].Text, "201条后最早为002");
            SpeechHistory.Add("条目202");
            h.Tap(EKeys.Enter);
            Check.Equal("原消息已自动移除。条目003", A11yTolk.Calls[^1].Text, "当前条被淘汰的原文提示");
            Check.Equal(200, SpeechHistory.Count, "仍只留200条");
            Check.Equal(0, h.WheelUpActions + h.WheelDownActions + h.ScanActions + h.StoryActions, "整个复查过程不串世界动作");
            return "old→199; add201→old198(no drift); Home→002; add202 evicts current→'原消息已自动移除。条目003'; history200; worldActions0";
        });

        Case("K05-DoublePressAndModifiersNoToggle", () =>
        {
            var h = new Harness(3);
            h.Tap(EKeys.F9);
            Check.Equal(1, h.KeyboardCallbacks, "首次按下回调一次");
            A11yTolk.ClearCalls();
            h.Tap(EKeys.F9);
            Check.True(ReviewMode.IsOpen, "第二次独立按 F9 不得关闭");
            Check.Equal(2, h.KeyboardCallbacks, "第二次确实返回动作，但幂等");
            Check.Equal(0, A11yTolk.Calls.Length, "已开门再按不重播开场白、不说关闭");
            h.Down(EKeys.F9); h.Down(EKeys.F9);
            Check.Equal(3, h.KeyboardCallbacks, "按住自动重复只算第一次，第二下不回调");
            h.Up(EKeys.F9);
            h.Tap(EKeys.F9, ctrl: true);
            h.Tap(EKeys.F9, shift: true);
            h.Tap(EKeys.F9, alt: true);
            Check.True(ReviewMode.IsOpen, "Ctrl/Shift/Alt+F9 都不把复查切换成关闭");
            Check.Equal(0, A11yTolk.Calls.Length, "修饰键重复入口全程静默、仍留原层");
            h.Tap(EKeys.Enter, ctrl: true);
            Check.Equal(0, A11yTolk.Calls.Length, "Ctrl+Enter 门内旧清空不回，也不重读");
            h.Tap(EKeys.Up, shift: true);
            Check.Equal(0, A11yTolk.Calls.Length, "带修饰的翻阅键只吞不动作");
            h.Tap(EKeys.Enter);
            Check.Equal("条目003", A11yTolk.Calls[^1].Text, "随后裸回车重读当前最新");
            return $"F9×2 remains open, extra speech0; auto-repeat suppressed; Ctrl/Shift/Alt F9 no toggle; Ctrl+Enter silent; plain Enter rereads003; callbacks={h.KeyboardCallbacks}";
        });

        Case("K06-KeyboardPageAndEnterStayInReview", () =>
        {
            var h = new Harness(45);
            h.Tap(EKeys.F9);
            A11yTolk.ClearCalls();
            h.Tap(EKeys.PageUp);
            Check.Equal("条目025", A11yTolk.Calls.LastOrDefault()?.Text, "开门 PageUp 往旧20条");
            Check.Equal(0, h.WheelUpActions, "PageUp 不得进入丹药格往前");
            Check.Equal(0, h.WheelDownActions, "PageUp 不串另一格");
            h.Tap(EKeys.PageDown);
            Check.Equal("条目045", A11yTolk.Calls[^1].Text, "PageDown 往新20条回最新");
            h.Tap(EKeys.PageDown);
            Check.Equal("已经是最新一条。", A11yTolk.Calls[^1].Text, "最新再 PageDown 原文边界");
            h.Tap(EKeys.PageUp);
            Check.Equal("条目025", A11yTolk.Calls[^1].Text, "再次 PageUp 仍只翻历史");
            h.Tap(EKeys.Home);
            h.Tap(EKeys.Home);
            Check.Equal("条目001", A11yTolk.Calls[^1].Text, "Home 最早，重复仍001");
            h.Tap(EKeys.End);
            Check.Equal("条目045", A11yTolk.Calls[^1].Text, "End 到最新");
            A11yTolk.ClearCalls();
            h.Tap(EKeys.Enter);
            h.Tap(EKeys.Enter);
            Check.Sequence(new[] { "条目045", "条目045" }, A11yTolk.Calls.Select(c => c.Text), "Enter 连按两次只重读当前，不锁目标不确认游戏");
            Check.Equal(0, h.WheelUpActions + h.WheelDownActions, "两个翻页键全程未进入丹药滚轮");
            Check.Equal(45, SpeechHistory.Count, "翻页/重读不入历史");
            return "PAGE_KEYS_REVIEW_ONLY_NO_POTION PageUp→025 wheel0; PageDown→045→boundary; PageUp→025; Home001; End045; Enter×2 reread045; wheel0 history45";
        });

        Case("K07-TemporaryUnboundDoesNotOpen", () =>
        {
            var h = new Harness(3, bindKeyboard: false, bindGamepad: false);
            Check.True(KeyTable.Get("kb.menu.history") == null, "未绑定的主副本没有本项键位表临时行");
            h.Tap(EKeys.F9);
            Check.False(ReviewMode.IsOpen, "F9 未绑定时不打开、不抢键");
            Check.Equal(0, A11yTolk.Calls.Length + h.KeyboardCallbacks, "未绑定静默零回调");
            h.Tap(EKeys.F2);
            Check.Equal(1, h.StoryActions, "F2 原剧情入口照常");
            h.Pad.Tap(EKeys.Gamepad_Special_Left);
            Check.Equal(0, h.Pad.BindingAttempts, "手柄未绑定不分发快捷动作");
            Check.Equal(1, h.Pad.LegacyOther, "未绑定的手柄 Back 仍走原路");
            Check.False(ReviewMode.IsOpen, "未绑定手柄不开复查");
            return "NO_BINDING_DEFAULT_SILENT keyboard F9 no open/callback; F2 story1; pad Back legacy1 no dispatch/review";
        });

        Case("K08-ForegroundCaptureAndExceptionContainment", () =>
        {
            var h = new Harness(3);
            GameWindow.Foreground = false; h.Tap(EKeys.F9); GameWindow.Foreground = true;
            Check.False(ReviewMode.IsOpen, "游戏窗口不在前台不响应");
            Check.Equal(0, h.KeyboardCallbacks, "前台闸先挡住，回调未到");
            KeyCapture.Active = true;
            h.Tap(EKeys.F9);
            Check.False(ReviewMode.IsOpen, "改键态不打开复查");
            Check.True(KeyCapture.Captured >= 1, "这一下仍由真实 KeyCapture 收键桩吞下");
            Check.Equal(0, h.KeyboardCallbacks, "改键态不会进入复查回调");
            Check.False(ReviewShortcutAction.TryOpen(false), "即使被直接调用，改键态返回 false=不消费");
            Check.False(ReviewMode.IsOpen, "直接调用仍不开门");
            KeyCapture.Reset();
            h.Tap(EKeys.F9);
            Check.True(ReviewMode.IsOpen, "改键取消/前台恢复后正常开门");
            return "unfocused no callback; capture captured>=1 returns false; restored opens once";
        });

        Case("K09-IntermodalGatesConsumeWithoutChangingOthers", () =>
        {
            var h = new Harness(3);
            Check.True(ReviewShortcutAction.TryOpen(false), "无门禁时可打开");
            ReviewMode.Toggle(); // 关闭，下面逐项闸门从门关开始
            A11yTolk.ClearCalls();
            SettingsMenu.IsOpen = true;
            Check.True(ReviewShortcutAction.TryOpen(false), "设置菜单开着：匹配动作消费但不开关");
            Check.False(ReviewMode.IsOpen && !SettingsMenu.IsOpen, "不得替换设置菜单");
            Check.True(SettingsMenu.IsOpen, "F3 设置菜单保持原样");
            SettingsMenu.IsOpen = false;
            foreach (var mode in new[] { NavMenu.Mode.Selecting, NavMenu.Mode.TeleportConfirm })
            {
                NavMenu.CurrentMode = mode;
                Check.True(ReviewShortcutAction.TryOpen(false), $"{mode} 开着：消费不透传");
                Check.Equal(mode, NavMenu.CurrentMode, "F2 菜单/传送确认不被替换或关闭");
                Check.False(ReviewMode.IsOpen, "剧情菜单/传送确认开时不开复查");
            }
            NavMenu.CurrentMode = NavMenu.Mode.Idle;
            PlayerAttrMenu.IsOpen = true; Check.True(ReviewShortcutAction.TryOpen(false), "属性菜单开：消费");
            Check.True(PlayerAttrMenu.IsOpen && !ReviewMode.IsOpen, "属性菜单保持");
            PlayerAttrMenu.IsOpen = false;
            ConfirmSpeaker.IsHandling = true; Check.True(ReviewShortcutAction.TryOpen(false), "确认弹窗处理中：消费");
            Check.True(ConfirmSpeaker.IsHandling && !ReviewMode.IsOpen, "确认弹窗保持");
            ConfirmSpeaker.IsHandling = false;
            MenuGate.Allowed = false; MenuGate.BlockReason = "非战斗主界面";
            Check.True(ReviewShortcutAction.TryOpen(false), "场景闸门不允许：已匹配动作仍消费");
            Check.False(ReviewMode.IsOpen, "非战斗主界面/输入页不开复查");
            Check.Equal(0, A11yTolk.Calls.Length, "被闸挡下不朗读、不假装已打开");
            MenuGate.Allowed = true;
            Check.True(ReviewShortcutAction.TryOpen(false), "闸清空后允许开门");
            Check.True(ReviewMode.IsOpen, "最终正常打开");
            return "GATES_BLOCK_WITHOUT_REPLACING_MODALS settings/storySelect/teleportConfirm/attr/confirm/scene each stay; speech0 until allowed; then open";
        });

        Case("K10-F3AndF2OriginalRoutesPreserved", () =>
        {
            var h = new Harness(3);
            h.Tap(EKeys.F2);
            Check.Equal(1, h.StoryActions, "门外 F2 原剧情站点入口仍触发");
            Check.False(ReviewMode.IsOpen, "F2 不误开复查");
            h.Tap(EKeys.F9);
            h.Tap(EKeys.F2);
            Check.Equal(1, h.StoryActions, "复查门内 F2 原守卫仍优先，不叠开剧情");
            Check.True(ReviewMode.IsOpen, "F2 不关闭复查");
            h.Tap(EKeys.F3);
            Check.False(ReviewMode.IsOpen, "原 F3 关闭复查门的语义仍保留");
            Check.Equal(1, h.F3Closes, "关闭由原 F3 分支完成");
            Check.False(SettingsMenu.IsOpen, "关复查没有额外打开设置菜单");
            h.Tap(EKeys.F9);
            Check.Equal("复查，共3条。条目003", A11yTolk.Calls[^1].Text, "再用独立入口重开仍从最新");
            Check.True(ReviewMode.IsOpen, "重开成功");
            return "F2 story entrance1; inside review F2 guard keeps1; F3 closes review only; F9 reopens latest; F3/F2 not rebound";
        });

        Case("K11-HotReloadKeepsHistoryAndClosesDoor", () =>
        {
            var h = new Harness(4);
            h.Tap(EKeys.F9);
            h.Tap(EKeys.Up);
            Check.Equal("条目003", A11yTolk.Calls[^1].Text, "先离开最新条");
            ReviewMode.Start(); // 同程序集重复 Init：门复位，历史由既有 SpeechHistory 保留
            Check.False(ReviewMode.IsOpen, "Start 后旧门关闭");
            A11yTolk.ClearCalls();
            h.Tap(EKeys.F9);
            Check.True(ReviewMode.IsOpen, "新一轮可重新打开");
            Check.Equal("复查，共4条。条目004", A11yTolk.Calls.Single().Text, "保留历史并重新从最新开始");
            ReviewMode.Stop();
            A11yTolk.ClearCalls();
            h.Tap(EKeys.F9);
            Check.False(ReviewMode.IsOpen, "Stop 后旧入口静默");
            Check.Equal(0, A11yTolk.Calls.Length, "Stop 后不朗读");
            return "Start closes old door history4 latest004; Stop silent; history retained";
        });

        Case("K12-F3OpenedSameDoorShortcutNeverLayer", () =>
        {
            var h = new Harness(3);
            ReviewMode.Toggle(); // 既有的 F3「复查记录」进入方式
            Check.True(ReviewMode.IsOpen, "旧入口打开原复查");
            A11yTolk.ClearCalls();
            h.Tap(EKeys.F9);
            Check.True(ReviewMode.IsOpen, "旧门开着时按独立快捷键不新开第二层");
            Check.Equal(0, A11yTolk.Calls.Length, "不重读、不说关闭");
            h.Tap(EKeys.Up);
            Check.Equal("条目002", A11yTolk.Calls[^1].Text, "旧门内原键盘翻阅照常");
            ReviewMode.Toggle();
            Check.False(ReviewMode.IsOpen, "旧 F3/ESC 路径可关");
            return "F3-opened same door; F9 while open no-op/no speech; Up still browses; old toggle closes";
        });

        // ===== 共用同一份记录/游标/不写回 =====
        Case("S01-ShortcutAndOldEntryShareHistory", () =>
        {
            var h = new Harness(5);
            h.Tap(EKeys.F9);
            h.Tap(EKeys.Up);
            Check.Equal("条目004", A11yTolk.Calls[^1].Text, "新入口游标到004");
            ReviewMode.Toggle();
            Check.Equal("复查关闭", A11yTolk.Calls[^1].Text, "旧开关仍念原关闭句");
            SpeechHistory.Add("条目006");
            h.Tap(EKeys.F9);
            Check.Equal("复查，共6条。条目006", A11yTolk.Calls[^1].Text, "重开见同一容器的新记录006，不是第二份历史");
            h.Tap(EKeys.Up);
            Check.Equal("条目005", A11yTolk.Calls[^1].Text, "同一游标逻辑继续往旧");
            return "new F9→old004; Toggle close; add006; F9 reopen count6 latest006; Up→005; one SpeechHistory";
        });

        Case("S02-ShortcutSpeechNeverWritesHistory", () =>
        {
            var h = new Harness(45);
            var before = SpeechHistory.Snapshot().Select(x => (x.Id, x.Text)).ToArray();
            h.Tap(EKeys.F9);
            foreach (var key in new[] { EKeys.Up, EKeys.Left, EKeys.Down, EKeys.Right, EKeys.PageUp, EKeys.PageDown, EKeys.Home, EKeys.End, EKeys.Enter })
                h.Tap(key);
            h.Tap(EKeys.F9);
            ReviewMode.Toggle();
            var after = SpeechHistory.Snapshot().Select(x => (x.Id, x.Text)).ToArray();
            Check.Sequence(before, after, "大量复查朗读/重读/关门不得写回历史快照");
            Check.Equal(45, SpeechHistory.Count, "仍45条，不因复查自己增加");
            return $"{A11yTolk.Calls.Length} review speeches; history IDs/texts unchanged; count45";
        });

        Case("S03-RereadNeverWritesHistory", () =>
        {
            var h = new Harness(5);
            h.Tap(EKeys.F9);
            h.Tap(EKeys.Up);
            h.Tap(EKeys.Up); // 当前003
            A11yTolk.ClearCalls();
            var before = SpeechHistory.Snapshot().Select(x => (x.Id, x.Text)).ToArray();
            MonotonicClock.Advance(6000); // 越过旧同文5秒去重窗，任何回写都该成为新条，故障不能藏过去
            h.Tap(EKeys.Enter);
            h.Tap(EKeys.Enter);
            Check.Sequence(new[] { "条目003", "条目003" }, A11yTolk.Calls.Select(x => x.Text), "两次重读当前003");
            Check.Equal(5, SpeechHistory.Count, "重读不增加记录");
            var after = SpeechHistory.Snapshot().Select(x => (x.Id, x.Text)).ToArray();
            Check.Sequence(before, after, "重读不改ID/文本/顺序");
            return "REREAD_NOT_WRITTEN_TO_HISTORY current003 reread×2; count5 unchanged after 6000ms; IDs same";
        });

        // ===== 手柄独立入口：同签名绑定替身→真实 ReviewShortcutAction→真实门内适配 =====
        Case("P01-GamepadBindingOpensWithoutDoubleAction", () =>
        {
            var h = new Harness(3);
            h.Pad.Down(EKeys.Gamepad_Special_Left);
            Check.True(ReviewMode.IsOpen, "手柄临时绑定 Back 应直接打开复查");
            Check.Sequence(new[] { "复查，共3条。条目003" }, A11yTolk.Calls.Select(x => x.Text), "手柄也从同一记录最新开始");
            Check.Equal(1, h.Pad.BindingAttempts, "绑定分发一次");
            Check.Equal(0, h.Pad.LegacyOther + h.Pad.LegacyScan + h.Pad.LegacyConfirm + h.Pad.LegacyDown, "开门键不得另走旧路");
            h.Pad.Up(EKeys.Gamepad_Special_Left);
            A11yTolk.ClearCalls();
            h.Pad.Tap(EKeys.Gamepad_Special_Left);
            Check.True(ReviewMode.IsOpen, "已开后再次手柄快捷入口不得关闭");
            Check.Equal(0, A11yTolk.Calls.Length, "再次入口不重读、不说关闭");
            Check.Equal(0, h.Pad.LegacyOther + h.Pad.LegacyScan + h.Pad.LegacyConfirm + h.Pad.LegacyDown, "重复入口仍不串原手柄分支");
            return "PAD_OPENER_DOES_NOT_TOGGLE open=true speech1='复查，共3条。条目003'; release and second Back stay open no speech; legacy=0";
        });

        Case("P02-GamepadDirectionsBrowseAllFour", () =>
        {
            var h = new Harness(5);
            h.Pad.Tap(EKeys.Gamepad_Special_Left);
            A11yTolk.ClearCalls();
            foreach (var (key, expected) in new[]
            {
                (EKeys.Gamepad_DPad_Up, "条目004"), (EKeys.Gamepad_DPad_Left, "条目003"),
                (EKeys.Gamepad_DPad_Down, "条目004"), (EKeys.Gamepad_DPad_Right, "条目005"),
                (EKeys.Gamepad_DPad_Down, "已经是最新一条。")
            })
            {
                h.Pad.Tap(key);
                Check.Equal(expected, A11yTolk.Calls[^1].Text, $"{key.Name} 门内浏览结果");
            }
            Check.Equal(0, h.Pad.LegacyOther + h.Pad.LegacyScan + h.Pad.LegacyConfirm + h.Pad.LegacyDown, "四方向都未触发扫描/锁定/确认/选药");
            Check.Equal(5, SpeechHistory.Count, "方向浏览不写历史");
            return "Up→004, Left→003, Down→004, Right→005, Down→boundary; legacy=0 history5";
        });

        Case("P03-GamepadAConfirmBReturns", () =>
        {
            var h = new Harness(3);
            h.Pad.Tap(EKeys.Gamepad_Special_Left);
            A11yTolk.ClearCalls();
            h.Pad.Tap(EKeys.Gamepad_DPad_Up);
            h.Pad.Tap(EKeys.Gamepad_DPad_Up);
            Check.Equal("条目001", A11yTolk.Calls[^1].Text, "先翻到最早001");
            h.Pad.Tap(EKeys.Gamepad_FaceButton_Bottom);
            Check.Equal("条目001", A11yTolk.Calls[^1].Text, "A 重读当前001");
            Check.Equal(0, h.Pad.LegacyConfirm, "门内 A 不落到原确认/游戏");
            h.Pad.Down(EKeys.Gamepad_FaceButton_Right);
            Check.False(ReviewMode.IsOpen, "B 按下应返回并关闭复查");
            Check.Equal("复查关闭", A11yTolk.Calls[^1].Text, "B 沿用原复查关闭播报");
            h.Pad.Up(EKeys.Gamepad_FaceButton_Right);
            Check.Equal(0, h.Pad.LegacyOther + h.Pad.LegacyScan + h.Pad.LegacyConfirm + h.Pad.LegacyDown, "A/B 的按下松开不泄漏回原分支");
            Check.Sequence(new[] { "条目002", "条目001", "条目001", "复查关闭" }, A11yTolk.Calls.Select(x => x.Text), "两次向旧/A重读/B返回完整输出顺序");
            return "PAD_A_REREAD_B_CLOSES Up×2→001; A reread001 legacyConfirm0; B close speech='复查关闭' open=false; release drained";
        });

        Case("P04-GamepadOtherButtonsSwallowed", () =>
        {
            var h = new Harness(3);
            h.Pad.Tap(EKeys.Gamepad_Special_Left);
            A11yTolk.ClearCalls();
            foreach (var key in new[]
            {
                EKeys.Gamepad_FaceButton_Left, EKeys.Gamepad_FaceButton_Top, EKeys.Gamepad_RightShoulder,
                EKeys.Gamepad_RightThumbstick, EKeys.Gamepad_LeftThumbstick, EKeys.Gamepad_Special_Right
            })
                h.Pad.Tap(key);
            Check.True(ReviewMode.IsOpen, "X/Y/肩键/摇杆键/Start 不应退出复查");
            Check.Equal(0, A11yTolk.Calls.Length, "未映射的按钮门内静默，不触发状态/解锁/属性/扫描");
            Check.Equal(0, h.Pad.LegacyOther + h.Pad.LegacyScan + h.Pad.LegacyConfirm + h.Pad.LegacyDown, "全部由门内吞下");
            h.Pad.Tap(EKeys.Gamepad_DPad_Up);
            Check.Equal("条目002", A11yTolk.Calls[^1].Text, "吞下其它按钮后方向仍正常");
            h.Pad.Tap(EKeys.Gamepad_FaceButton_Right);
            Check.False(ReviewMode.IsOpen, "B 退出仍正常");
            return "X/Y/RB/R3/L3/Start swallowed silent legacy0; Up→002; B closes";
        });

        Case("P05-UnboundGamepadDoesNotStealClosedWorld", () =>
        {
            var h = new Harness(3, bindGamepad: false);
            h.Pad.Tap(EKeys.Gamepad_DPad_Down);
            Check.Equal(1, h.Pad.LegacyDown, "未绑定时方向原路仍执行");
            Check.Equal(1, h.Pad.LegacyScan, "关闭且未绑定：原下键松开扫描照常");
            h.Pad.Tap(EKeys.Gamepad_Special_Left);
            Check.Equal(0, h.Pad.BindingAttempts, "无绑定不调用快捷回调");
            Check.Equal(1, h.Pad.LegacyOther, "未绑定 Back 未被门内适配吞键");
            Check.False(ReviewMode.IsOpen, "未绑定 Back 不开复查");
            ReviewMode.Toggle(); // 旧 F3 方式开门后，门内手柄适配仍服务原复查
            h.Pad.Tap(EKeys.Gamepad_DPad_Up);
            Check.Equal("条目002", A11yTolk.Calls[^1].Text, "旧门打开时手柄方向仍归复查");
            Check.Equal(1, h.Pad.LegacyScan, "旧门内方向不新增扫描");
            return "unbound closed Down legacyScan1; Back bindingAttempts0 legacyOther1; F3 door open then pad Up→002, scan still1";
        });

        Case("P06-AnyOpenedDoorSameGamepadBrowseAndExit", () =>
        {
            var h = new Harness(4);
            h.Tap(EKeys.F9); // 键盘独立入口打开
            A11yTolk.ClearCalls();
            h.Pad.Tap(EKeys.Gamepad_DPad_Up);
            Check.Equal("条目003", A11yTolk.Calls[^1].Text, "键盘开门后手柄同样能向旧");
            h.Pad.Tap(EKeys.Gamepad_FaceButton_Bottom);
            Check.Equal("条目003", A11yTolk.Calls[^1].Text, "同一门 A 重读");
            h.Pad.Tap(EKeys.Gamepad_FaceButton_Right);
            Check.False(ReviewMode.IsOpen, "任何入口打开的门都能由 B 返回");
            Check.Equal("复查关闭", A11yTolk.Calls[^1].Text, "关闭播报沿用原句");
            Check.Equal(0, h.Pad.LegacyOther + h.Pad.LegacyScan + h.Pad.LegacyConfirm + h.Pad.LegacyDown, "门内手柄行为不串旧分支");
            // 原 F3 路径（旧 Toggle）打开后也应一样
            ReviewMode.Toggle();
            A11yTolk.ClearCalls();
            h.Pad.Tap(EKeys.Gamepad_DPad_Left);
            Check.Equal("条目003", A11yTolk.Calls[^1].Text, "旧 F3 门内左也向旧");
            h.Pad.Tap(EKeys.Gamepad_FaceButton_Right);
            Check.False(ReviewMode.IsOpen, "旧 F3 门也能由手柄 B 退出");
            return "keyboard-opened pad Up→003 A reread B close; F3-opened Left→003 B close; legacy0";
        });

        Case("P07-GamepadRepeatEdgesSingleAction", () =>
        {
            var h = new Harness(5);
            h.Pad.Down(EKeys.Gamepad_Special_Left);
            h.Pad.Down(EKeys.Gamepad_Special_Left); // 自动重复同一下：被门内按住账丢弃
            h.Pad.Up(EKeys.Gamepad_Special_Left);
            A11yTolk.ClearCalls();
            h.Pad.Down(EKeys.Gamepad_DPad_Up);
            h.Pad.Down(EKeys.Gamepad_DPad_Up);
            Check.Sequence(new[] { "条目004" }, A11yTolk.Calls.Select(x => x.Text), "重复 Down 的 DPadUp 只翻一次");
            h.Pad.Up(EKeys.Gamepad_DPad_Up);
            h.Pad.Down(EKeys.Gamepad_FaceButton_Bottom);
            h.Pad.Down(EKeys.Gamepad_FaceButton_Bottom);
            Check.Sequence(new[] { "条目004", "条目004" }, A11yTolk.Calls.Select(x => x.Text), "重复 A 只重读当前一次");
            h.Pad.Up(EKeys.Gamepad_FaceButton_Bottom);
            h.Pad.Down(EKeys.Gamepad_FaceButton_Right);
            h.Pad.Down(EKeys.Gamepad_FaceButton_Right);
            Check.False(ReviewMode.IsOpen, "B 返回关闭门");
            Check.Sequence(new[] { "条目004", "条目004", "复查关闭" }, A11yTolk.Calls.Select(x => x.Text), "重复 B 不重复播报或再开关");
            h.Pad.Up(EKeys.Gamepad_FaceButton_Right);
            return "repeated opener/Up/A/B each one edge: 004,004,'复查关闭'; open=false; history5";
        });

        Case("P08-GamepadCloseThenReopenLatest", () =>
        {
            var h = new Harness(5);
            h.Pad.Tap(EKeys.Gamepad_Special_Left);
            h.Pad.Tap(EKeys.Gamepad_DPad_Up);
            Check.Equal("条目004", A11yTolk.Calls[^1].Text, "先离开最新");
            SpeechHistory.Add("新006");
            h.Pad.Tap(EKeys.Gamepad_FaceButton_Right);
            Check.False(ReviewMode.IsOpen, "B 返回");
            h.Pad.Tap(EKeys.Gamepad_Special_Left);
            Check.True(ReviewMode.IsOpen, "手柄快捷入口再次打开");
            Check.Equal("复查，共6条。新006", A11yTolk.Calls[^1].Text, "重开同一历史最新006，不复用旧游标位置");
            return "open→Up004; add006; B close; Back reopen→'复查，共6条。新006'";
        });

        Case("P09-HeldDirectionTailAfterKeyboardClose", () =>
        {
            var h = new Harness(3);
            h.Tap(EKeys.F9);
            h.Pad.Down(EKeys.Gamepad_DPad_Down);
            Check.Equal(0, h.Pad.LegacyDown + h.Pad.LegacyScan, "门内按下的方向不进入旧 XInput 持股/扫描");
            h.Tap(EKeys.F3); // 原 F3 关闭门，此时方向仍按住
            Check.False(ReviewMode.IsOpen, "F3 已关复查");
            h.Pad.Up(EKeys.Gamepad_DPad_Down);
            Check.Equal(0, h.Pad.LegacyScan, "按键尾调：关门后松方向不得触发扫描");
            Check.Equal(0, h.Pad.LegacyDown, "旧按下沿也没被记过");
            h.Pad.Tap(EKeys.Gamepad_DPad_Up);
            Check.Equal(1, h.Pad.LegacyDown, "尾巴全部放开后原分发恢复");
            return "PAD_RELEASE_AFTER_CLOSE_NO_SCAN held Down in review then F3 close then Up scan0 legacyDown0; next Up restores legacyDown1";
        });

        Case("P10-PreHeldDirectionClearedOnShortcutOpen", () =>
        {
            var h = new Harness(3);
            h.Pad.Down(EKeys.Gamepad_DPad_Down); // 开门前已按住：旧 XInput 已记账
            Check.Equal(1, h.Pad.LegacyDown, "前置：旧方向已按下沿");
            h.Tap(EKeys.F9); // 通过快捷入口开门，应清旧手柄按住账/看门狗
            Check.True(ReviewMode.IsOpen, "快捷键开门");
            h.Tap(EKeys.F3);
            Check.False(ReviewMode.IsOpen, "先关门、方向仍物理按着");
            h.Pad.Up(EKeys.Gamepad_DPad_Down);
            Check.Equal(0, h.Pad.LegacyScan, "旧方向松开不得扫怪（复位后无脏账）");
            Check.Equal(1, h.Pad.LegacyDown, "复位后旧方向按下没有被重记");
            Check.True(h.Pad.LegacyResetCalls >= 1, "开门调用了公共接线装配的 ResetWorldInput");
            Check.False(h.Pad.LegacyIsHeld(EKeys.Gamepad_DPad_Down), "旧方向按住账已清");
            return "STALE_PREHELD_RELEASE_NO_SCAN preheld legacyDown1; F9 resetCalls>=1 clears; F3 close; release scan0 legacyDown1";
        });

        Case("P11-GamepadBTailDrainsWhileDirectionStillHeld", () =>
        {
            var h = new Harness(5);
            h.Pad.Tap(EKeys.Gamepad_Special_Left);
            h.Pad.Down(EKeys.Gamepad_DPad_Up);
            Check.Equal("条目004", A11yTolk.Calls[^1].Text, "方向按在中途");
            h.Pad.Down(EKeys.Gamepad_FaceButton_Right); // 不先松方向就返回
            Check.False(ReviewMode.IsOpen, "B 立即返回关闭");
            h.Pad.Up(EKeys.Gamepad_FaceButton_Right);
            h.Pad.Up(EKeys.Gamepad_DPad_Up);
            Check.Equal(0, h.Pad.LegacyScan + h.Pad.LegacyDown + h.Pad.LegacyOther, "B 与仍按着的方向松开都由尾巴账吞下");
            h.Pad.Tap(EKeys.Gamepad_DPad_Down);
            Check.Equal(1, h.Pad.LegacyDown, "门内所有已按键都松开后，原手柄分发恢复");
            Check.Equal(1, h.Pad.LegacyScan, "恢复后原下键短按松开走扫描（对照）");
            return "PAD_B_CLOSE_DRAINS_ALL_HELD Up held then B close; both releases legacy0; next Down legacyDown1 scan1 restored";
        });

        Case("P12-GamepadShortcutRespectsGates", () =>
        {
            var h = new Harness(3);
            SettingsMenu.IsOpen = true;
            h.Pad.Tap(EKeys.Gamepad_Special_Left);
            Check.Equal(1, h.Pad.BindingAttempts, "门禁时绑定仍命中并交回调");
            Check.True(SettingsMenu.IsOpen, "手柄快捷入口不替换设置菜单");
            Check.False(ReviewMode.IsOpen, "设置菜单开着不由手柄开复查");
            Check.Equal(0, A11yTolk.Calls.Length, "被闸挡不朗读");
            Check.Equal(0, h.Pad.LegacyOther + h.Pad.LegacyDown, "已匹配回调消费，未落到旧手柄动作");
            SettingsMenu.IsOpen = false;
            NavMenu.CurrentMode = NavMenu.Mode.TeleportConfirm;
            h.Pad.Tap(EKeys.Gamepad_Special_Left);
            Check.Equal(NavMenu.Mode.TeleportConfirm, NavMenu.CurrentMode, "不代关传送确认");
            Check.False(ReviewMode.IsOpen, "传送确认中手柄不开复查");
            NavMenu.CurrentMode = NavMenu.Mode.Idle;
            MenuGate.Allowed = false;
            h.Pad.Tap(EKeys.Gamepad_Special_Left);
            Check.False(ReviewMode.IsOpen, "场景不允许时手柄不开");
            Check.Equal(0, h.Pad.LegacyOther + h.Pad.LegacyDown + h.Pad.LegacyScan + h.Pad.LegacyConfirm, "三次被闸均未透传世界动作");
            MenuGate.Allowed = true;
            h.Pad.Tap(EKeys.Gamepad_Special_Left);
            Check.True(ReviewMode.IsOpen, "闸清后同一 Back 正常开门");
            Check.Equal(1, A11yTolk.Calls.Length, "只读一次开门句");
            return "PAD_SHORTCUT_GATES settings open/story teleportConfirm/gate blocked each consumed, no speech/legacy, other state unchanged; allowed opens once";
        });

        Case("P13-PadOnlyTailAfterGamepadCloseRestoresNextPress", () =>
        {
            var h = new Harness(3);
            h.Pad.Tap(EKeys.Gamepad_Special_Left);
            A11yTolk.ClearCalls();
            h.Pad.Down(EKeys.Gamepad_DPad_Up); // Held Up
            h.Pad.Down(EKeys.Gamepad_FaceButton_Bottom); // Held A: reread current
            Check.Equal("条目002", A11yTolk.Calls[^1].Text, "中途重读");
            h.Pad.Down(EKeys.Gamepad_FaceButton_Right); // Held Up,A,B then close
            Check.False(ReviewMode.IsOpen, "关");
            // 未松开任何键时，新按 X 也只吞；松开后仍有 Up/A/B 尾巴
            h.Pad.Down(EKeys.Gamepad_FaceButton_Left);
            Check.Equal(0, h.Pad.LegacyOther, "未全松开时新按只吞不入旧路");
            foreach (var k in new[] { EKeys.Gamepad_FaceButton_Left, EKeys.Gamepad_DPad_Up, EKeys.Gamepad_FaceButton_Bottom, EKeys.Gamepad_FaceButton_Right })
                h.Pad.Up(k);
            Check.Equal(0, h.Pad.LegacyOther + h.Pad.LegacyScan + h.Pad.LegacyConfirm + h.Pad.LegacyDown, "所有尾键都未落原路");
            h.Pad.Tap(EKeys.Gamepad_DPad_Down);
            Check.Equal(1, h.Pad.LegacyDown, "全松开后下一按恢复原分发");
            return "after B close held Up/A/B plus new X swallowed; release all legacy0; next Down legacyDown1";
        });
    }
}

internal sealed class Harness
{
    static int _serial;
    public int WheelUpActions, WheelDownActions, ScanActions, StoryActions, F3Closes;
#if MIRROR_WIRED
    readonly int _keyboardBase;
    public int KeyboardCallbacks => ModBindingCore.KeyboardInvoked - _keyboardBase;
    public bool KeyboardLastHandled => ModBindingCore.LastResult;
#else
    public int KeyboardCallbacks;
    public bool KeyboardLastHandled = true;
#endif
    public readonly PadDriver Pad;
    readonly string _dir;

    public Harness(int count = 3, bool bindKeyboard = true, bool bindGamepad = true)
    {
        try { KeyboardPoller.Stop(); } catch { }
        ReviewMode.Stop();
        SpeechHistory.Stop();
        ReviewShortcutGamepad.ResetWorldInput = null;
        ReviewShortcutGamepad.Reset();
        KeyCapture.Reset(); SettingsMenu.Reset(); PlayerAttrMenu.Reset(); ConfirmSpeaker.Reset(); MenuGate.Reset(); NavMenu.Reset();
        uObjectReset(); GameWindow.Foreground = true; ControlCameraInput.Reset();
        A11yTolk.ClearCalls(); A11yLog.Clear();
        int id = Interlocked.Increment(ref _serial);
        MonotonicClock.Set(100_000 + id * 1_000_000L);
        _dir = Path.Combine(Program.Work, $"{id:D3}-harness");
        Directory.CreateDirectory(_dir);
        SpeechHistory.Init(_dir);
        for (int i = 1; i <= count; i++) SpeechHistory.Add($"条目{i:D3}");
        ReviewMode.Start();

        KeyTable.Init();
        KeyTable.Add("kb.item.wheelUp", "丹药格往前", EKeys.PageUp, () => WheelUpActions++);
        KeyTable.Add("kb.item.wheelDown", "丹药格往后", EKeys.PageDown, () => WheelDownActions++);
        KeyTable.Add("kb.scan.enemy", "扫描怪物", EKeys.I, () => ScanActions++);
        KeyTable.Add("kb.menu.story", "剧情站点菜单", EKeys.F2, () => { if (!ReviewMode.IsOpen) StoryActions++; });
        KeyTable.Add("kb.menu.settings", "设置菜单", EKeys.F3, () => { if (ReviewMode.IsOpen) { F3Closes++; ReviewMode.Toggle(); } else SettingsMenu.Toggle(); });
        if (bindKeyboard)
            KeyTable.Add("kb.menu.history", "语音复查独立入口（临时绑定 F9）", EKeys.F9, () =>
            {
#if !MIRROR_WIRED
                KeyboardCallbacks++;
                KeyboardLastHandled = ReviewShortcutAction.TryOpen(false);
#endif
            });
        KeyTable.RebuildIndex();

        Pad = new PadDriver(this) { BindingEnabled = bindGamepad };
#if MIRROR_WIRED
        // 完整接线镜像才走这里：先清掉上一轮测试的同签名绑定替身，再让本组真实委托适配登记 handler。
        ModBindingCore.SetHandler("kb.menu.history", null);
        ModBindingCore.ResetCounters();
        _keyboardBase = ModBindingCore.KeyboardInvoked;
        if (bindKeyboard) ReviewShortcutBindingAdapter.Register();
#endif
        ReviewShortcutGamepad.ResetWorldInput = Pad.ResetLegacy;
        KeyboardPoller.Start();
        KeyboardPoller.TryInit(WkAccess.A11y.UE.WkUtils.World!);
        Check.Equal(1, BGW_EventCollection.Instance.KeyDownCount, "真实键盘收键口只订阅一份 KeyDown");
    }

    static void uObjectReset() { WkAccess.A11y.UE.WkUtils.World = new UObject(); }

    public void Tap(FKey key, bool shift = false, bool ctrl = false, bool alt = false) { Down(key, shift, ctrl, alt); Up(key); }
    public void Down(FKey key, bool shift = false, bool ctrl = false, bool alt = false)
    {
        ControlCameraInput.Reset();
        if (shift) ControlCameraInput.Set(0x10, true);
        if (ctrl) ControlCameraInput.Set(0x11, true);
        if (alt) ControlCameraInput.Set(0x12, true);
        BGW_EventCollection.Instance.RaiseKeyDown(key);
        ControlCameraInput.Reset();
    }
    public void Up(FKey key) => BGW_EventCollection.Instance.RaiseKeyUp(key);
}

/// <summary>
/// 手柄事件入口替身：完全照隔离镜像 XInputPoller 的先后次序调用
/// “临时统一绑定替身 → 真实 ReviewShortcutGamepad.HandleKey → 未接管才落旧世界分支”。
/// 旧世界部分只记结果（原 XInput 的方向扫描/确认等），不复制其实现。FKey/EKeys/设备事件均外部替身。
/// </summary>
internal sealed class PadDriver
{
    readonly Harness _harness;
    readonly HashSet<FKey> LegacyHeld = new();
    public bool BindingEnabled = true;
    public int BindingAttempts, LegacyDown, LegacyScan, LegacyConfirm, LegacyOther, LegacyResetCalls;

    public PadDriver(Harness h) { _harness = h; }

    public bool LegacyIsHeld(FKey key) => LegacyHeld.Contains(key);
    public void ResetLegacy()
    {
        LegacyResetCalls++;
        LegacyHeld.Clear();
    }

    public void Down(FKey key)
    {
        bool bound = false;
        if (BindingEnabled && key.Equals(EKeys.Gamepad_Special_Left))
        {
            BindingAttempts++;
#if MIRROR_WIRED
            // 镜像真实接线：同签名的第5组替身按 label 找到已登记 handler，再回调本组 TryOpen。
            bound = ModBindingCore.TryDispatchGamepad(key);
#else
            bound = ReviewShortcutAction.TryOpen(true);
#endif
        }
        if (ReviewShortcutGamepad.HandleKey(key, true)) return;
        if (bound) return;
        LegacyKeyDown(key);
    }

    public void Up(FKey key)
    {
        if (ReviewShortcutGamepad.HandleKey(key, false)) return;
        LegacyKeyUp(key);
    }

    public void Tap(FKey key) { Down(key); Up(key); }

    void LegacyKeyDown(FKey key)
    {
        if (!LegacyHeld.Add(key)) return;
        if (IsDpad(key)) LegacyDown++;
        else if (key.Equals(EKeys.Gamepad_FaceButton_Bottom)) LegacyConfirm++;
        else LegacyOther++;
    }

    void LegacyKeyUp(FKey key)
    {
        if (!LegacyHeld.Remove(key)) return;
        if (IsDpad(key)) LegacyScan++;
    }

    static bool IsDpad(FKey k)
        => k.Equals(EKeys.Gamepad_DPad_Up) || k.Equals(EKeys.Gamepad_DPad_Down)
           || k.Equals(EKeys.Gamepad_DPad_Left) || k.Equals(EKeys.Gamepad_DPad_Right);
}
