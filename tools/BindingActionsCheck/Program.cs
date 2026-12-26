using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Features.Control;
using WkAccess.BM;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;
using UnrealEngine.InputCore;

namespace BindingActionsCheck;

/// <summary>
/// AD659 第六批学生 2 的离线专项。真实生产入口（BindingInput/KeyboardPoller/KeyTable/KeyBindings/
/// KeyboardHotkeys/BindingActions/ModBindingCore）全部是 ModRoot 下的源码；引擎、设备、读屏、
/// 页面与旧业务体只以 Stubs 的记录端点代替。从不发系统按键、不启动游戏、不写玩家目录。
/// </summary>
public static class Program
{
    sealed class MemoryBindingStore : IBindingStore
    {
        readonly Dictionary<string, object?> _values;
        public MemoryBindingStore(IDictionary<string, object?>? initial = null)
            => _values = initial == null ? new(StringComparer.Ordinal) : new(initial, StringComparer.Ordinal);
        public IDictionary<string, object?> Snapshot() => new Dictionary<string, object?>(_values, StringComparer.Ordinal);
        public bool Has(string key) => _values.ContainsKey(key);
        public bool TryGetString(string key, out string value)
        {
            if (_values.TryGetValue(key, out var v) && v is string s) { value = s; return true; }
            value = ""; return false;
        }
        public bool TryGetBool(string key, out bool value)
        {
            if (_values.TryGetValue(key, out var v) && v is bool b) { value = b; return true; }
            value = false; return false;
        }
        public bool Commit(IReadOnlyDictionary<string, object?> changes)
        {
            foreach (var change in changes)
            {
                if (change.Value == null) _values.Remove(change.Key);
                else _values[change.Key] = change.Value;
            }
            return true;
        }
    }

    sealed class CaseResult
    {
        public string Id { get; set; } = "";
        public string Group { get; set; } = "";
        public string Device { get; set; } = "";
        public string ActionId { get; set; } = "";
        public string Stage { get; set; } = "";
        public string Status { get; set; } = "";
        public int Checks { get; set; }
        public string Message { get; set; } = "";
        public string Calls { get; set; } = "";
        public string Speech { get; set; } = "";
    }

    sealed class CheckFailed : Exception { public CheckFailed(string m) : base(m) { } }

    static readonly List<CaseResult> Results = new();
    static string _mode = "after";
    static string _report = "";
    static bool _autoInstalled;
    static int _checks;
    static readonly List<string> _caseCallTrace = new();
    static readonly List<string> _caseSpeechTrace = new();
    static bool _expectAuto => _mode == "mirror";
    static bool _before => _mode == "before";

    static void Check(bool ok, string message)
    {
        _checks++;
        if (!ok) throw new CheckFailed(message);
    }
    static void Eq<T>(T actual, T expected, string message)
        => Check(EqualityComparer<T>.Default.Equals(actual, expected), $"{message}；实际={actual} 期望={expected}");

    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--mode") _mode = args[++i];
                else if (args[i] == "--report") _report = Path.GetFullPath(args[++i]);
                else throw new ArgumentException("未知参数: " + args[i]);
            }
            if (_mode is not ("before" or "after" or "mirror")) throw new ArgumentException("mode 必须是 before/after/mirror");
            if (_report.Length == 0) throw new ArgumentException("缺少 --report");
            Directory.CreateDirectory(Path.GetDirectoryName(_report)!);
            var catalog = ModBindingCatalog.Build();
            var owned = BindingActions.ActionIds;
            var ordinary = catalog.Where(a => owned.Contains(a.Id)).ToList();
            if (_before)
            {
                Run("W01-before-wiring", "接线", "-", "-", "开工旧所有权", () =>
                {
                    var store = Boot(false);
                    Eq(_autoInstalled, false, "改前无自动安装");
                    Eq(OwnedCount(BindingDevice.Keyboard), 0, "改前无普通键盘认领");
                    Eq(OwnedCount(BindingDevice.Gamepad), 0, "改前无普通手柄认领");
                    Eq(catalog.Count, 46, "底稿目录45条+本组试听1条；学生3的8项尚不属本组");
                });
                foreach (var a in ordinary.Where(x => x.SupportsKeyboard))
                {
                    string id = a.Id;
                    Run($"K-before-{id}", "普通动作·改前", "keyboard", id, "旧所有权", () =>
                    {
                        var store = Boot(false);
                        Eq(_autoInstalled, false, "未安装新端点");
                        ConfigureKeyboardEnv(a);
                        ClearObserved();
                        PressDefault(a);
                        Expect(id, false, 1, true);
                    });
                }
            }
            else
            {
                Run("W02-wiring", "接线", "-", "-", "认领与自动安装", () =>
                {
                    var store = Boot(true);
                    Eq(_autoInstalled, _expectAuto, "镜像由 BindingInput.Start 自动安装；主副本仅直接测试时显式安装");
                    Eq(OwnedCount(BindingDevice.Keyboard), 30, "30个普通键盘动作已认领");
                    Eq(OwnedCount(BindingDevice.Gamepad), 36, "36个普通手柄动作已认领");
                    Eq(BindingActions.ActionIds.Count, 36, "普通动作共36项，不含四槽/帮助/复查/六项原生手势");
                    Eq(catalog.Count, 46, "底稿目录45条+本组试听1条；学生3的8项尚不属本组");
                    Eq(Utils.GamePadBindCount, 0, "旧加载器 Y 独立详情注册已移除");
                    // 重复安装只覆盖同一 Handler，不增加认领或另一条键盘路径。
                    BindingActions.Install();
                    Eq(OwnedCount(BindingDevice.Keyboard), 30, "重复安装认领数不变");
                    Eq(OwnedCount(BindingDevice.Gamepad), 36, "重复安装手柄认领数不变");
                });
                foreach (var a in ordinary.Where(x => x.SupportsKeyboard))
                {
                    string id = a.Id;
                    Action defaultCase = () =>
                    {
                        Boot(true);
                        ConfigureKeyboardEnv(a);
                        ClearObserved();
                        Eq(ModBindingCore.GetLabel(id, false), ModBindingCore.DescribeKeyboard(a.DefaultKeyboard), "默认标签");
                        PressDefault(a);
                        Expect(id, false, 1, true);
                    };
                    if (id == "kb.sound.preview") RunWired($"K-default-{id}", "普通动作·键盘默认", "keyboard", id, "改后未编辑", defaultCase);
                    else Run($"K-default-{id}", "普通动作·键盘默认", "keyboard", id, "改后未编辑", defaultCase);
                    Run($"K-rebound-{id}", "普通动作·键盘改键", "keyboard", id, "改后新键/旧键", () =>
                    {
                        Boot(true);
                        ConfigureKeyboardEnv(a);
                        var set = ModBindingCore.SetKeyboardBinding(id, KeyChord("F12"));
                        Check(set.Ok, "改键保存: " + set.Message);
                        Eq(ModBindingCore.GetLabel(id, false), "F12键", "改后标签");
                        ClearObserved();
                        PressDefault(a);
                        Expect(id, false, 0, true);
                        PressKey(EKeys.F12);
                        Expect(id, false, 1, true);
                    });
                    Run($"K-cleared-{id}", "普通动作·键盘清空", "keyboard", id, "清空后重载", () =>
                    {
                        var store = Boot(true);
                        ConfigureKeyboardEnv(a);
                        Check(ModBindingCore.SetKeyboardBinding(id, KeyChord("F12")).Ok, "先改为F12");
                        Check(ModBindingCore.ClearKeyboardBinding(id).Ok, "清空键盘绑定");
                        var snap = store.Snapshot();
                        var reloaded = Boot(true, snap);
                        ConfigureKeyboardEnv(a);
                        Check(ModBindingCore.GetLabel(id, false) == null, "重载后仍未绑定");
                        ClearObserved();
                        PressDefault(a);
                        PressKey(EKeys.F12);
                        Expect(id, false, 0, true);
                    });
                    Action restoredCase = () =>
                    {
                        var store = Boot(true);
                        ConfigureKeyboardEnv(a);
                        Check(ModBindingCore.SetKeyboardBinding(id, KeyChord("F12")).Ok, "先改为F12");
                        Check(ModBindingCore.RestoreKeyboardDefaults().Ok, "恢复本设备默认");
                        var snap = store.Snapshot();
                        Boot(true, snap);
                        ConfigureKeyboardEnv(a);
                        Eq(ModBindingCore.GetLabel(id, false), ModBindingCore.DescribeKeyboard(a.DefaultKeyboard), "恢复默认标签");
                        ClearObserved();
                        PressDefault(a);
                        Expect(id, false, 1, true);
                        ClearObserved();
                        PressKey(EKeys.F12);
                        Expect(id, false, 0, true);
                    };
                    if (id == "kb.sound.preview") RunWired($"K-restored-{id}", "普通动作·键盘恢复", "keyboard", id, "恢复后重载", restoredCase);
                    else Run($"K-restored-{id}", "普通动作·键盘恢复", "keyboard", id, "恢复后重载", restoredCase);
                }
                foreach (var a in ordinary.Where(x => x.SupportsGamepad))
                {
                    string id = a.Id;
                    var context = PadContext(a);
                    Run($"P-initial-{id}", "普通动作·手柄初值", "gamepad", id, "改前(显式Back)", () =>
                    {
                        Boot(true);
                        ConfigurePadEnv(a);
                        Check(ModBindingCore.SetGamepadBinding(id, Pad("Back", BindingGesture.Tap)).Ok, "设置显式Back短按");
                        Eq(ModBindingCore.GetLabel(id, true), Pad("Back", BindingGesture.Tap).Describe(), "改前手柄标签");
                        ClearObserved();
                        SendPadGesture("Back", BindingGesture.Tap, context);
                        Expect(id, true, 1, true);
                        if (id is "kb.speak.status" or "kb.speak.staminaEnergy" or "kb.speak.vigorFabao")
                            Eq(BattleSpeaker.LastInteract, false, "手柄改绑到非交互键后状态查询不套交互静默");
                    });
                    Run($"P-rebound-{id}", "普通动作·手柄改键", "gamepad", id, "改后新键/旧键", () =>
                    {
                        Boot(true);
                        ConfigurePadEnv(a);
                        Check(ModBindingCore.SetGamepadBinding(id, Pad("Back", BindingGesture.Tap)).Ok, "设置Back短按");
                        Check(ModBindingCore.SetGamepadBinding(id, Pad("Start", BindingGesture.Tap)).Ok, "改绑Start短按");
                        Eq(ModBindingCore.GetLabel(id, true), Pad("Start", BindingGesture.Tap).Describe(), "改后手柄标签");
                        ClearObserved();
                        SendPadGesture("Back", BindingGesture.Tap, context);
                        Expect(id, true, 0, true);
                        SendPadGesture("Start", BindingGesture.Tap, context);
                        Expect(id, true, 1, true);
                    });
                    Run($"P-cleared-{id}", "普通动作·手柄清空", "gamepad", id, "清空后重载", () =>
                    {
                        var store = Boot(true);
                        ConfigurePadEnv(a);
                        Check(ModBindingCore.SetGamepadBinding(id, Pad("Back", BindingGesture.Tap)).Ok, "设置Back短按");
                        Check(ModBindingCore.ClearGamepadBinding(id).Ok, "清空手柄绑定");
                        var snap = store.Snapshot();
                        Boot(true, snap);
                        ConfigurePadEnv(a);
                        Check(ModBindingCore.GetLabel(id, true) == null, "重载后仍未绑定");
                        ClearObserved();
                        SendPadGesture("Back", BindingGesture.Tap, context);
                        SendPadGesture("Start", BindingGesture.Tap, context);
                        Expect(id, true, 0, true);
                        if (a.DefaultGamepad(false) is ModPadBinding def0)
                        {
                            ClearObserved();
                            SendPadGesture(def0.Control, def0.Gesture, context);
                            // 同控的其它默认动作仍可按自己的时机反馈；已清空的这一项绝不调用。
                            Eq(TargetCount(id), 0, "清空后旧默认手势不再触发该项");
                        }
                    });
                    Run($"P-restored-{id}", "普通动作·手柄恢复", "gamepad", id, "恢复后重载", () =>
                    {
                        var store = Boot(true);
                        ConfigurePadEnv(a);
                        Check(ModBindingCore.SetGamepadBinding(id, Pad("Start", BindingGesture.Tap)).Ok, "先改Start短按");
                        Check(ModBindingCore.RestoreGamepadDefaults().Ok, "恢复本设备默认");
                        var snap = store.Snapshot();
                        Boot(true, snap);
                        ConfigurePadEnv(a);
                        var def = a.DefaultGamepad(false);
                        Eq(ModBindingCore.GetLabel(id, true), def?.Describe(), "恢复默认手柄标签");
                        ClearObserved();
                        if (def != null)
                        {
                            SendPadGesture(def.Control, def.Gesture, context);
                            int got = TargetCount(id);
                            Eq(got, 1, "恢复后默认手势目标调用一次（连按的逐次反馈可调用同控其它动作）");
                            if (id is "kb.speak.status" or "kb.speak.staminaEnergy" or "kb.speak.vigorFabao")
                                Eq(BattleSpeaker.LastInteract, true, "布局二X恢复后仍按交互键处理状态查询");
                        }
                        else
                        {
                            Eq(TargetCount(id), 0, "默认仍未绑定时不调用");
                            Eq(RecorderTotal(), 0, "默认仍未绑定时无调用");
                        }
                        ClearObserved();
                        SendPadGesture("Start", BindingGesture.Tap, context);
                        Expect(id, true, 0, true);
                    });
                }
                Run("F01-legacy-file", "兼容与持久化", "keyboard", "kb.scan.enemy", "旧配置临时文件/编辑/重载", TestLegacyFile);
                Run("S01-colon-default", "别名", "keyboard", "kb.camera.recenter", "默认", () =>
                {
                    Boot(true); ConfigureWorld();
                    ClearObserved(); PressKey(EKeys.Colon, shift: true);
                    Expect("kb.camera.recenter", false, 1, true);
                });
                Run("S02-colon-rebound", "别名", "keyboard", "kb.camera.recenter", "改绑后旧冒号失效", () =>
                {
                    Boot(true); ConfigureWorld();
                    Check(ModBindingCore.SetKeyboardBinding("kb.camera.recenter", KeyChord("F12")).Ok, "改绑F12");
                    ClearObserved(); PressKey(EKeys.Colon, shift: true);
                    Expect("kb.camera.recenter", false, 0, true);
                    PressKey(EKeys.F12);
                    Expect("kb.camera.recenter", false, 1, true);
                });
                Run("S03-colon-cleared", "别名", "keyboard", "kb.camera.recenter", "清空后旧冒号失效", () =>
                {
                    Boot(true); ConfigureWorld();
                    Check(ModBindingCore.ClearKeyboardBinding("kb.camera.recenter").Ok, "清空");
                    ClearObserved(); PressKey(EKeys.Colon, shift: true); PressKey(EKeys.Semicolon);
                    Expect("kb.camera.recenter", false, 0, true);
                });
                Run("S04-colon-restored", "别名", "keyboard", "kb.camera.recenter", "恢复默认匹配时有效", () =>
                {
                    Boot(true); ConfigureWorld();
                    Check(ModBindingCore.SetKeyboardBinding("kb.camera.recenter", KeyChord("F12")).Ok, "改绑F12");
                    Check(ModBindingCore.RestoreKeyboardDefaults().Ok, "恢复默认");
                    ClearObserved(); PressKey(EKeys.Colon, shift: true);
                    Expect("kb.camera.recenter", false, 1, true);
                });
                RunWired("M01-fixed-menu", "固定菜单", "keyboard", "-", "设置内方向确认返回", () =>
                {
                    Boot(true); ConfigureWorld();
                    PressKey(EKeys.F3);
                    Check(SettingsMenu.IsOpen, "F3默认打开设置");
                    ClearObserved();
                    PressKey(EKeys.Up); PressKey(EKeys.Down); PressKey(EKeys.Left); PressKey(EKeys.Right); PressKey(EKeys.Enter);
                    Check(ActionRecorder.Count("fixed.settings.nav") == 5, "方向/确认仍走原设置菜单");
                    Eq(RecorderTotal(), 5, "菜单按键没有落成普通动作");
                    ClearObserved(); PressKey(EKeys.BackSpace);
                    Check(ActionRecorder.Count("fixed.settings.back") == 1, "退格仍交给设置菜单返回");
                    Eq(TargetCount("kb.sonar.waypoint"), 0, "设置内退格不切路标声呐");
                    ClearObserved(); PressKey(EKeys.F3);
                    Check(!SettingsMenu.IsOpen, "认领后的F3仍能关设置");
                    Expect("kb.menu.settings", false, 1, true);
                    PressKey(EKeys.F3);
                    Check(SettingsMenu.IsOpen, "F3再开设置供Esc反例");
                    ClearObserved(); PressKey(EKeys.Escape);
                    Check(ActionRecorder.Count("fixed.settings.escape") == 1, "Esc仍走原关闭");
                    Check(!SettingsMenu.IsOpen, "Esc关闭设置");
                });
                RunWired("M02-review-fixed", "固定菜单", "keyboard", "-", "复查/录入优先", () =>
                {
                    Boot(true); ConfigureWorld();
                    ReviewMode.IsOpen = true;
                    ClearObserved(); PressKey(EKeys.PageUp);
                    Check(ActionRecorder.Count("fixed.review.pageup") == 1, "复查PageUp先归复查");
                    Eq(TargetCount("kb.item.wheelUp"), 0, "复查翻页不同时滚轮选药");
                    ClearObserved(); PressKey(EKeys.F3);
                    Check(!ReviewMode.IsOpen, "认领后的F3仍先关复查");
                    Expect("kb.menu.settings", false, 1, true);
                    ReviewMode.IsOpen = false;
                    KeyCapture.IsActive = true;
                    ClearObserved(); PressKey(EKeys.O);
                    Eq(TargetCount("kb.scan.interact"), 0, "录入时扫描不执行");
                    Eq(RecorderTotal(), 0, "录入键被收键口截住");
                    KeyCapture.IsActive = false;
                });
                Run("M03-repeat-and-release", "按键沿", "keyboard", "kb.scan.interact", "按住重复/松开", () =>
                {
                    Boot(true); ConfigureWorld();
                    ClearObserved();
                    BGW_EventCollection.Instance.Down(EKeys.O);
                    BGW_EventCollection.Instance.Down(EKeys.O);
                    BGW_EventCollection.Instance.Down(EKeys.O);
                    BGW_EventCollection.Instance.Up(EKeys.O);
                    BGW_EventCollection.Instance.Up(EKeys.O);
                    Expect("kb.scan.interact", false, 1, true);
                });
                Run("M04-keyup-after-rebind", "按键沿", "keyboard", "kb.scan.interact", "换页松开不补执行", () =>
                {
                    Boot(true); ConfigureKeyboardEnv(Action("kb.scan.interact"));
                    Check(ModBindingCore.SetKeyboardBinding("kb.scan.interact", KeyChord("F12")).Ok, "改绑F12");
                    ClearObserved();
                    BGW_EventCollection.Instance.Down(EKeys.O);
                    GameState.IsBattleMainShowing = false;       // 松开时已跨到 Inventory
                    BGW_EventCollection.Instance.Up(EKeys.O);
                    Eq(RecorderTotal(), 0, "旧键按下未触发，松开也不补执行");
                });
                Run("M05-unavailable-consumed", "消费语义", "keyboard", "kb.scan.interact", "无资格也不兜底", () =>
                {
                    Boot(true); ConfigureKeyboardEnv(Action("kb.scan.interact"));
                    Check(ModBindingCore.SetKeyboardBinding("kb.scan.interact", KeyChord("F12")).Ok, "改绑F12");
                    EnvironmentScanSpeaker.InputBlocked = true;
                    ClearObserved(); PressKey(EKeys.F12);
                    Expect("kb.scan.interact", false, 0, true);
                });
                RunWired("M06-v-sonar-scenes", "补全场景", "keyboard", "kb.sound.preview", "V/退格/信标分场景", () =>
                {
                    Boot(true); ConfigureWorld();
                    ClearObserved(); PressKey(EKeys.V);
                    Expect("kb.sound.preview", false, 0, true);
                    SettingsMenu.IsOpen = true; SettingsMenu.CanPreviewSound = false;
                    ClearObserved(); PressKey(EKeys.V);
                    Expect("kb.sound.preview", false, 0, true);
                    SettingsMenu.CanPreviewSound = true;
                    ClearObserved(); PressKey(EKeys.V);
                    Expect("kb.sound.preview", false, 1, true);
                    SettingsMenu.IsOpen = false; SettingsMenu.CanPreviewSound = false;
                    ClearObserved(); PressKey(EKeys.V);
                    Expect("kb.sound.preview", false, 0, true);

                    ClearObserved(); PressKey(EKeys.BackSpace);
                    Expect("kb.sonar.waypoint", false, 1, true);
                    ClearObserved(); PressKey(EKeys.BackSpace);
                    Expect("kb.sonar.waypoint", false, 1, true);
                    SettingsMenu.IsOpen = true;
                    ClearObserved(); PressKey(EKeys.BackSpace);
                    Eq(ActionRecorder.Count("fixed.settings.back"), 1, "设置内退格返回菜单");
                    Eq(TargetCount("kb.sonar.waypoint"), 0, "设置内退格不切声呐");
                    SettingsMenu.IsOpen = false;

                    ClearObserved(); PressKey(EKeys.Backslash, alt: true);
                    Expect("kb.beacon.toggle", false, 1, true);
                    ClearObserved(); PressKey(EKeys.Backslash);
                    Expect("kb.speak.heading", false, 1, true);
                    Eq(TargetCount("kb.beacon.toggle"), 0, "反斜杠与Alt反斜杠分开");
                });
                Run("M07-n-y-once", "统一描述", "both", "kb.speak.itemDesc", "N/Y/modifiers", () =>
                {
                    Boot(true); ConfigureKeyboardEnv(Action("kb.speak.itemDesc"));
                    ClearObserved(); PressKey(EKeys.N);
                    Expect("kb.speak.itemDesc", false, 1, true);
                    ClearObserved(); PressKey(EKeys.N, ctrl: true);
                    Expect("kb.speak.itemDesc", false, 1, true);
                    GameState.IsBattleMainShowing = true; ConfigureWorld();
                    ClearObserved(); PressKey(EKeys.Y);
                    Eq(TargetCount("kb.speak.itemDesc"), 0, "键盘Y仍只报锁定血量，不读物品详情");
                    Expect("kb.speak.vitals", false, 1, true);

                    Boot(true); ConfigurePadEnv(Action("kb.speak.itemDesc"));
                    ClearObserved(); SendPadGesture("Y", BindingGesture.Tap, BindingContext.Inventory);
                    Expect("kb.speak.itemDesc", true, 1, true);
                });
                Run("M08-pad-status-layout", "设备差异", "gamepad", "kb.speak.status", "布局一RB/布局二X", () =>
                {
                    Boot(true); ConfigureWorld();
                    GamepadScheme.IsTypeA = true;
                    ClearObserved(); SendPadGesture("RB", BindingGesture.Tap, BindingContext.World);
                    Expect("kb.speak.status", true, 1, true);
                    Eq(BattleSpeaker.LastInteract, false, "布局一RB不是交互键");
                    GamepadScheme.IsTypeA = false;
                    ModBindingCore.ResetPadEdges();
                    ClearObserved(); SendPadGesture("X", BindingGesture.Tap, BindingContext.World);
                    Expect("kb.speak.status", true, 1, true);
                    Eq(BattleSpeaker.LastInteract, true, "布局二X是交互键");
                });
                Run("M09-pad-no-lock-fallback", "锁种与询问", "gamepad", "kb.teleport.enemy", "无对应有效锁不抢第二扫", () =>
                {
                    Boot(true); ConfigurePadEnv(Action("kb.teleport.enemy"));
                    NavMenu.IsLandmarkLocked = NavMenu.IsInteractLocked = NavMenu.EnemyLockUsable = false;
                    NavMenu.HasEnemyLockOrNative = false;
                    ClearObserved(); SendPadGesture("Down", BindingGesture.Double, BindingContext.World);
                    Eq(TargetCount("kb.teleport.enemy"), 0, "无有效怪锁不调用询问传送");
                    Eq(TargetCount("kb.scan.enemy"), 2, "两次都仍归原短按扫描");
                    Eq(TargetCount("kb.lock.enemy"), 0, "双击不误触长按锁");
                });
                Run("M10-pad-direct-vs-ask", "锁种与询问", "gamepad", "kb.lock.teleport", "手柄显式直传与三类询问分开", () =>
                {
                    Boot(true); ConfigurePadEnv(Action("kb.lock.teleport"));
                    Check(ModBindingCore.SetGamepadBinding("kb.lock.teleport", Pad("Back", BindingGesture.Tap)).Ok, "显式绑定直传");
                    ClearObserved(); SendPadGesture("Back", BindingGesture.Tap, BindingContext.World);
                    Expect("kb.lock.teleport", true, 1, true);
                    Eq(TargetCount("kb.teleport.enemy") + TargetCount("kb.teleport.landmark") + TargetCount("kb.teleport.interact"), 0, "直传不冒充三类询问");
                    Boot(true); ConfigurePadEnv(Action("kb.teleport.enemy"));
                    NavMenu.EnemyLockUsable = true;
                    ClearObserved(); SendPadGesture("Down", BindingGesture.Double, BindingContext.World);
                    Eq(TargetCount("kb.teleport.enemy"), 1, "有有效对应锁时双击走询问入口");
                    Eq(TargetCount("kb.lock.teleport"), 0, "默认双击不走直传");
                });
                Run("M11-pad-three-asks", "锁种与询问", "gamepad", "kb.teleport.*", "三类各自对应有效锁", () =>
                {
                    Boot(true); ConfigurePadEnv(Action("kb.teleport.landmark")); NavMenu.IsLandmarkLocked = true;
                    ClearObserved(); SendPadGesture("Left", BindingGesture.Double, BindingContext.World);
                    Eq(TargetCount("kb.teleport.landmark"), 1, "建筑锁只问建筑传送");
                    Eq(TargetCount("kb.teleport.interact") + TargetCount("kb.teleport.enemy"), 0, "不误问其它锁");
                    Boot(true); ConfigurePadEnv(Action("kb.teleport.interact")); NavMenu.IsInteractLocked = true;
                    ClearObserved(); SendPadGesture("Right", BindingGesture.Double, BindingContext.World);
                    Eq(TargetCount("kb.teleport.interact"), 1, "交互锁只问交互传送");
                    Eq(TargetCount("kb.teleport.landmark") + TargetCount("kb.teleport.enemy"), 0, "不误问其它锁");
                    Boot(true); ConfigurePadEnv(Action("kb.teleport.enemy")); NavMenu.EnemyLockUsable = true;
                    ClearObserved(); SendPadGesture("Down", BindingGesture.Double, BindingContext.World);
                    Eq(TargetCount("kb.teleport.enemy"), 1, "有效怪锁只问怪物传送");
                    Eq(TargetCount("kb.teleport.landmark") + TargetCount("kb.teleport.interact"), 0, "不误问其它锁");
                });
                Run("M12-lifecycle", "生命周期", "keyboard", "kb.scan.enemy", "上下沿/卸载/再启", () =>
                {
                    Boot(true); ConfigureKeyboardEnv(Action("kb.scan.enemy"));
                    ClearObserved(); PressKey(EKeys.I);
                    Expect("kb.scan.enemy", false, 1, true);
                    BindingInput.Stop();
                    ClearObserved(); PressKey(EKeys.I);
                    Eq(RecorderTotal(), 0, "Stop后旧键盘入口不再执行业务");
                    ModBindingCore.ConfigureStore(new MemoryBindingStore());
                    BindingInput.Start(); if (!_autoInstalled) BindingActions.Install();
                    KeyboardPoller.Stop(); KeyboardPoller.Start();
                    ConfigureKeyboardEnv(Action("kb.scan.enemy"));
                    ClearObserved(); PressKey(EKeys.I);
                    Expect("kb.scan.enemy", false, 1, true);
                });
                Run("M13-sync-edge-cross-page", "按键沿", "keyboard", "kb.scan.interact", "按下同步/换页松开不补执行", () =>
                {
                    Boot(true); ConfigureKeyboardEnv(Action("kb.scan.interact"));
                    ClearObserved();
                    BGW_EventCollection.Instance.Down(EKeys.O);
                    Eq(TargetCount("kb.scan.interact"), 1, "有效按键在按下沿立即执行一次，不跨页延迟");
                    Eq(ActionRecorder.Total, 1, "按下时只有目标一次");
                    GameState.IsBattleMainShowing = false;       // 松开之前切到另一页面
                    BGW_EventCollection.Instance.Up(EKeys.O);
                    Expect("kb.scan.interact", false, 1, true);
                });
                Run("M14-slots-once", "跨组入口保护", "keyboard", "kb.item.*", "四槽仍各一次", () =>
                {
                    Boot(true); ConfigureWorld();
                    var slots = new (string Id, FKey Key)[]
                    {
                        ("kb.item.left", EKeys.F9), ("kb.item.up", EKeys.F10),
                        ("kb.item.right", EKeys.F11), ("kb.item.down", EKeys.F12),
                    };
                    foreach (var slot in slots)
                        Check(ModBindingCore.SetKeyboardBinding(slot.Id, KeyChord(slot.Key.Name)).Ok, "四槽分别绑定 " + slot.Id);
                    ClearObserved();
                    foreach (var slot in slots) PressKey(slot.Key);
                    foreach (var slot in slots) Eq(TargetCount(slot.Id), 1, "每槽只使用一次 " + slot.Id);
                    Eq(ActionRecorder.Total, 4, "四槽没有双耗或串槽");
                });
            }

            int passed = Results.Count(r => r.Status == "PASS");
            int failed = Results.Count(r => r.Status is "FAIL" or "ERROR");
            int skipped = Results.Count(r => r.Status == "SKIP");
            var summary = new
            {
                tool = "BindingActionsCheck", mode = _mode, exit = failed == 0 ? 0 : 3,
                passed, failed, skipped, checks = Results.Sum(r => r.Checks), autoInstalled = _autoInstalled,
                generatedAt = DateTimeOffset.Now.ToString("o"), results = Results,
            };
            var options = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
            File.WriteAllText(_report, JsonSerializer.Serialize(summary, options), new UTF8Encoding(false));
            Console.WriteLine($"BindingActionsCheck[{_mode}]: cases={Results.Count} passed={passed} failed={failed} skipped={skipped} checks={Results.Sum(r => r.Checks)} autoInstalled={_autoInstalled} exit={(failed == 0 ? 0 : 3)}");
            Console.WriteLine("report=" + _report);
            return failed == 0 ? 0 : 3;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("BindingActionsCheck 工具异常: " + ex.GetType().Name + ": " + ex.Message);
            Console.Error.WriteLine(ex.StackTrace);
            return 4;
        }
    }

    static ModAction Action(string id) => ModBindingCatalog.Build().First(a => a.Id == id);
    static ModKeyChord KeyChord(string key) => new(key, BindingModifier.No, BindingModifier.No, BindingModifier.No);
    static ModPadBinding Pad(string control, BindingGesture gesture) => ModPadBinding.Create(control, null, gesture)!;

    static void Run(string id, string group, string device, string action, string stage, Action body)
    {
        _checks = 0;
        _caseCallTrace.Clear();
        _caseSpeechTrace.Clear();
        var result = new CaseResult { Id = id, Group = group, Device = device, ActionId = action, Stage = stage };
        try
        {
            body();
            result.Status = "PASS";
        }
        catch (CheckFailed ex) { result.Status = "FAIL"; result.Message = ex.Message; }
        catch (Exception ex) { result.Status = "ERROR"; result.Message = ex.GetType().Name + ": " + ex.Message; }
        result.Checks = _checks;
        result.Calls = string.Join("|", _caseCallTrace.Concat(ActionRecorder.Calls));
        result.Speech = string.Join("|", _caseSpeechTrace.Concat(A11yTolk.Calls.Select(s => s.Text)));
        Results.Add(result);
        Console.WriteLine($"{result.Status,-5} {id} checks={result.Checks}" + (result.Status == "PASS" ? "" : " :: " + result.Message));
    }

    static void ClearObserved()
    {
        _caseCallTrace.AddRange(ActionRecorder.Calls);
        _caseSpeechTrace.AddRange(A11yTolk.Calls.Select(s => s.Text));
        ActionRecorder.Clear(); A11yTolk.Clear();
    }
    static void RunWired(string id, string group, string device, string action, string stage, Action body)
    {
        if (_expectAuto) { Run(id, group, device, action, stage, body); return; }
        Results.Add(new CaseResult
        {
            Id = id, Group = group, Device = device, ActionId = action, Stage = stage, Status = "SKIP",
            Message = "需共用 BindingInput 入口补丁；仅在完整接线镜像执行，主副本不冒充已验证",
        });
        Console.WriteLine($"SKIP  {id} :: 仅在完整接线镜像执行");
    }
    static int RecorderTotal() => ActionRecorder.Total;
    static int TargetCount(string id) => id switch
    {
        "kb.speak.coords" => A11yTolk.Calls.Count(c => c.Text.StartsWith("坐标 ", StringComparison.Ordinal)),
        "kb.speak.itemDesc" => A11yTolk.Calls.Count(c => c.Text == "夹具详情"),
        _ => ActionRecorder.Count(id),
    };

    static void Expect(string id, bool pad, int target, bool exact)
    {
        int got = TargetCount(id);
        Eq(got, target, $"目标调用 {id}");
        if (!exact) return;
        int expectedRec = target == 0 ? 0 : id is "kb.speak.coords" or "kb.speak.itemDesc" ? 0
            : pad && id.StartsWith("kb.teleport.", StringComparison.Ordinal) ? 2 : 1;
        Eq(ActionRecorder.Total, expectedRec, "记录端点总调用数（防止旧表双发/串到别项）");
        if (target > 0 && pad && id.StartsWith("kb.teleport.", StringComparison.Ordinal))
            Eq(ActionRecorder.Count("$cancelScan"), 1, "询问前取消上一次扫描播报");
    }

    static int OwnedCount(BindingDevice device)
    {
        int n = 0;
        foreach (var id in BindingActions.ActionIds)
            if (ModBindingCore.IsClaimedForDispatch(id, device)) n++;
        return n;
    }

    static void ResetEnv()
    {
        KeyboardPoller.Stop();
        BindingInput.Stop();
        BGW_EventCollection.Instance.Reset();
        try { FpsSpeaker.Realtime = false; } catch { }
        WkUtils.World = new UObject();
        WkUtils.Pawn = new PawnStub();
        GameState.IsInGame = true;
        GameState.IsTutorialMap = false;
        GameState.IsBattleMainShowing = true;
        GameState.VisiblePages = Array.Empty<int>();
        GameWindow.Foreground = true;
        EnvironmentScanSpeaker.InputBlocked = false;
        SettingsMenu.IsOpen = false; SettingsMenu.CanPreviewSound = false;
        PlayerAttrMenu.IsOpen = false;
        ReviewMode.IsOpen = false;
        ConfirmSpeaker.IsHandling = false;
        KeyCapture.IsActive = false;
        PadRuntimeReset();
        CgSpeaker.IsInCg = false;
        RouteFollower.IsFollowing = false;
        MenuGate.Allowed = true;
        WaypointSonar.Enabled = true;
        NavigationBeacon.IsEnabled = false;
        EnvironmentScanner.LastSpokenKind = ScanKind.Enemy;
        BattleSpeaker.LastInteract = false;
        SettingDescriptionReader.Active = false;
        GamepadScheme.IsTypeA = false;
        ControlCameraInput.Reset();
        ActionRecorder.Clear(); A11yTolk.Clear(); A11yLog.Clear();
    }

    static void PadRuntimeReset()
    {
        NavMenu.CurrentMode = NavMenu.Mode.Idle;
        NavMenu.IsLandmarkLocked = false;
        NavMenu.IsInteractLocked = false;
        NavMenu.EnemyLockUsable = false;
        NavMenu.HasEnemyLockOrNative = false;
    }

    static MemoryBindingStore Boot(bool install, IDictionary<string, object?>? initial = null)
    {
        KeyboardPoller.Stop();
        BindingInput.Stop();
        BGW_EventCollection.Instance.Reset();
        ResetEnv();
        var store = new MemoryBindingStore(initial);
        ModBindingCore.ConfigureStore(store);
        KeyTable.Init();
        BindingInput.Start();
        _autoInstalled = ModBindingCore.IsClaimedForDispatch("kb.scan.enemy", BindingDevice.Keyboard);
        if (install && !_autoInstalled) BindingActions.Install();
        KeyboardPoller.Start();
        return store;
    }

    static void ConfigureWorld()
    {
        NavMenu.CurrentMode = NavMenu.Mode.Idle;
        MenuGate.Allowed = true;
    }

    static void ConfigureKeyboardEnv(ModAction action)
    {
        ConfigureWorld();
        string id = action.Id;
        if (id is "kb.ui.playerAttr" or "kb.speak.itemDesc")
            GameState.IsBattleMainShowing = false;        // Context.Inventory（游戏普通界面）
        if (id == "kb.route.repath") RouteFollower.IsFollowing = true;
        if (id == "kb.sound.preview")
        {
            SettingsMenu.IsOpen = true;
            SettingsMenu.CanPreviewSound = true;
        }
        if (id == "kb.speak.itemDesc") SettingDescriptionReader.Active = true;
        if (id == "kb.menu.settings")
        {
            SettingsMenu.IsOpen = false;
            ReviewMode.IsOpen = false;
        }
    }

    static BindingContext PadContext(ModAction action)
    {
        return action.Id switch
        {
            "kb.sound.preview" => BindingContext.ModSettings | BindingContext.SoundPreviewReady,
            "kb.ui.playerAttr" or "kb.speak.itemDesc" => BindingContext.Inventory,
            _ => BindingContext.World,
        };
    }

    static void ConfigurePadEnv(ModAction action)
    {
        ConfigureWorld();
        string id = action.Id;
        if (id is "kb.ui.playerAttr" or "kb.speak.itemDesc") GameState.IsBattleMainShowing = false;
        if (id == "kb.route.repath") RouteFollower.IsFollowing = true;
        if (id == "kb.sound.preview")
        {
            SettingsMenu.IsOpen = true;
            SettingsMenu.CanPreviewSound = true;
        }
        if (id == "kb.speak.itemDesc") SettingDescriptionReader.Active = true;
        if (id == "kb.teleport.landmark") NavMenu.IsLandmarkLocked = true;
        if (id == "kb.teleport.interact") NavMenu.IsInteractLocked = true;
        if (id == "kb.teleport.enemy") NavMenu.EnemyLockUsable = true;
        // pad 的 lock.* 测试只要求世界条件；若同一动作测试需要锁则仅传送项设置。
        if (id == "kb.scan.interact") NavMenu.IsInteractLocked = false;
        if (id == "kb.scan.enemy") NavMenu.HasEnemyLockOrNative = false;
    }

    static void PressDefault(ModAction action)
    {
        var chord = action.DefaultKeyboard ?? throw new CheckFailed("无默认键盘");
        var key = KeyTable.KeyFromName(chord.Key) ?? throw new CheckFailed("默认键不在KeyTable: " + chord.Key);
        PressKey(key,
            chord.Shift == BindingModifier.Yes,
            chord.Ctrl == BindingModifier.Yes,
            chord.Alt == BindingModifier.Yes);
    }

    static void PressKey(FKey key, bool shift = false, bool ctrl = false, bool alt = false)
    {
        ControlCameraInput.Shift = shift; ControlCameraInput.Ctrl = ctrl; ControlCameraInput.Alt = alt;
        BGW_EventCollection.Instance.Down(key);
        BGW_EventCollection.Instance.Up(key);
        ControlCameraInput.Reset();
    }

    static void SendPadGesture(string control, BindingGesture gesture, BindingContext context, long start = 1000)
    {
        ModBindingCore.ResetPadEdges();
        if (gesture == BindingGesture.Hold)
        {
            ModBindingCore.OnGamepadButton(control, true, start, context);
            ModBindingCore.OnGamepadHeartbeat(start + 500, context);
            ModBindingCore.OnGamepadButton(control, false, start + 550, context);
            return;
        }
        int taps = gesture == BindingGesture.Tap ? 1 : gesture == BindingGesture.Double ? 2 : 3;
        for (int i = 0; i < taps; i++)
        {
            long down = start + i * 100;
            ModBindingCore.OnGamepadButton(control, true, down, context);
            ModBindingCore.OnGamepadButton(control, false, down + 50, context);
        }
    }

    static void TestLegacyFile()
    {
        const string relative = @"CSharpLoader\Mods\WkAccess\WkConfig.json";
        string expected = Path.Combine(AppContext.BaseDirectory, relative);
        Eq(Path.GetFullPath(WkConfig.FilePath), Path.GetFullPath(expected), "配置文件只在工具输出临时目录");
        string path = WkConfig.FilePath;
        string? dir = Path.GetDirectoryName(path);
        try
        {
            if (dir != null) Directory.CreateDirectory(dir);
            var config = new Dictionary<string, object?>
            {
                ["key.kb.scan.enemy"] = "F9",
                ["key.kb.scan.enemy.shift"] = false,
                ["key.kb.scan.enemy.ctrl"] = false,
                ["key.kb.scan.enemy.alt"] = false,
                ["key.kb.scan.interact"] = "F10",
                ["unrelated.keep"] = "keep-value",
            };
            File.WriteAllText(path, JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));

            KeyboardPoller.Stop(); BindingInput.Stop(); BGW_EventCollection.Instance.Reset(); ResetEnv();
            WkConfig.Load();
            var store = new WkConfigBindingStore();
            ModBindingCore.ConfigureStore(store);
            KeyTable.Init();
            BindingInput.Start();
            bool auto = ModBindingCore.IsClaimedForDispatch("kb.scan.enemy", BindingDevice.Keyboard);
            if (!auto) BindingActions.Install();
            KeyboardPoller.Start();
            ConfigureKeyboardEnv(Action("kb.scan.enemy"));
            Eq(ModBindingCore.GetLabel("kb.scan.enemy", false), "F9键", "旧配置生效F9");
            Eq(ModBindingCore.GetLabel("kb.scan.interact", false), "F10键", "旧配置另一项保留F10");
            ClearObserved(); PressKey(EKeys.I); PressKey(EKeys.F9);
            Expect("kb.scan.enemy", false, 1, true);
            Eq(TargetCount("kb.scan.interact"), 0, "只按扫怪新旧键，不误触交互扫描");

            Check(ModBindingCore.SetKeyboardBinding("kb.scan.enemy", KeyChord("F11")).Ok, "从旧配置编辑为F11");
            string written = File.ReadAllText(path, Encoding.UTF8);
            Check(written.Contains("\"key.kb.scan.enemy\": \"F11\"", StringComparison.Ordinal), "原子提交已写入临时文件");
            Check(written.Contains("\"unrelated.keep\": \"keep-value\"", StringComparison.Ordinal), "提交保留无关设置");
            WkConfig.Load();
            ModBindingCore.Reload();
            ConfigureKeyboardEnv(Action("kb.scan.enemy"));
            ClearObserved(); PressKey(EKeys.F9); PressKey(EKeys.F11);
            Expect("kb.scan.enemy", false, 1, true);
            Eq(TargetCount("kb.scan.interact"), 0, "重载后编辑只作用于扫怪");
        }
        finally
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
            try { if (dir != null && Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); } catch { }
        }
    }
}
