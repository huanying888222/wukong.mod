using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using HarmonyLib;
using UnrealEngine.InputCore;
using UnrealEngine.UMG;
using UnrealEngine.SlateCore;
using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Patches;
using WkAccess.BM.Navigation;
using B1UI.GSUI;
using GSE.GSUI;
using b1;
using b1.UI.Comm;
using BtlB1;

namespace BindingEditorCheck;

internal sealed record Result(string Id, string Title, bool Ok, string Detail);

internal sealed class MemoryBindingStore : IBindingStore
{
    internal readonly Dictionary<string, object> Values = new(StringComparer.Ordinal);
    internal bool FailCommit;
    internal int Commits;
    public bool Has(string key) => Values.ContainsKey(key);
    public bool TryGetString(string key, out string value)
    {
        if (Values.TryGetValue(key, out var v) && v is string s) { value = s; return true; }
        value = ""; return false;
    }
    public bool TryGetBool(string key, out bool value)
    {
        if (Values.TryGetValue(key, out var v) && v is bool b) { value = b; return true; }
        value = false; return false;
    }
    public bool Commit(IReadOnlyDictionary<string, object?> changes)
    {
        Commits++;
        if (FailCommit) return false;
        foreach (var pair in changes)
            if (pair.Value == null) Values.Remove(pair.Key); else Values[pair.Key] = pair.Value;
        return true;
    }
    internal void Seed(string key, object value) => Values[key] = value;
}

internal static partial class Program
{
    static readonly List<Result> Results = new();
    static readonly List<string> Events = new();
    static MemoryBindingStore Store = new();
    static Harmony H = null!;
    static int Global;
    static string Mode = "main";
    static string ModRoot = "";
    static string ReportDir = "";
    static string Assembly = "";
    static bool HostMounted;
    static readonly string[] PadLabels = { "手柄类型一按键表", "手柄类型二按键表", "WK Access 手柄按键表" };

    static string Last => A11yTolk.Said.Count == 0 ? "" : A11yTolk.Said[^1];
    static void Check(string id, string title, bool ok, string detail = "")
    {
        Results.Add(new Result(id, title, ok, detail));
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {id} {title}" + (ok || detail.Length == 0 ? "" : " | " + detail));
    }
    static void Eq(string id, string title, string actual, string expected)
        => Check(id, title, actual == expected, $"期望 [{expected}]，实际 [{actual}]");
    static void True(string id, string title, bool ok, string detail = "") => Check(id, title, ok, detail);
    static void Mark(string step) { Events.Add(step + " | open=" + BindingEditor.IsOpen + " capturing=" + BindingEditor.Capturing + " index=" + BindingEditor.Index + " last=" + Last); }
    static void ClearSaid() { A11yTolk.Said.Clear(); A11yTolk.Interrupts.Clear(); }
    static bool Down(string c, bool pad = false, bool shift = false, bool ctrl = false, bool alt = false, long now = 1000)
        => BindingEditor.Handle(c, pad, true, shift, ctrl, alt, now);
    static bool Up(string c, bool pad = false, long now = 1010)
        => BindingEditor.Handle(c, pad, false, false, false, false, now);
    static void Tap(string c, bool pad = false, long now = 1000) { Down(c, pad, now: now); Up(c, pad, now: now + 10); }
    static void Tap(string c, bool pad, bool shift, bool ctrl, bool alt, long now) { Down(c, pad, shift, ctrl, alt, now); Up(c, pad, now: now + 10); }
    static void Select(string id)
    {
        for (int guard = 0; guard < 80; guard++)
        {
            if (BindingEditor.Index < BindingEditor.Count && BindingEditor.CurrentRows[BindingEditor.Index].ActionId == id) return;
            Tap("Down");
        }
        throw new InvalidOperationException("找不到行 " + id);
    }
    static void ResetCore(bool claimAll = true)
    {
        BindingEditor.Close();
        Store = new MemoryBindingStore(); ModBindingCore.ConfigureStore(Store);
        ModBindingCore.SetGamepadTypeAProvider(() => true);
        ModBindingCore.Start();
        if (claimAll) foreach (var a in ModBindingCore.Actions)
        {
            if (a.SupportsKeyboard) ModBindingCore.ClaimForDispatch(a.Id, BindingDevice.Keyboard);
            if (a.SupportsGamepad) ModBindingCore.ClaimForDispatch(a.Id, BindingDevice.Gamepad);
        }
        A11yTolk.Said.Clear(); A11yLog.Infos.Clear(); A11yLog.Warnings.Clear(); A11yLog.Errors.Clear(); Probe.Clear();
        Global++;
    }
    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--mod-root") ModRoot = args[++i];
            else if (args[i] == "--report-dir") ReportDir = args[++i];
            else if (args[i] == "--mode") Mode = args[++i];
        }
        ModRoot = Path.GetFullPath(ModRoot == "" ? Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "csharp", "WkAccess") : ModRoot);
        ReportDir = Path.GetFullPath(ReportDir == "" ? Path.Combine(AppContext.BaseDirectory, "report") : ReportDir);
        Assembly = System.Reflection.Assembly.GetExecutingAssembly().Location;
        Directory.CreateDirectory(ReportDir);
        var hashBefore = HashSources();
        Intro();
        if (Mode == "before") Run("B", BeforeChecks);
        else
        {
            Run("K", KeyboardChecks);
            Run("G", GamepadChecks);
            Run("L", LifecycleChecks);
            Run("R", RestoreChecks);
        }
        Teardown();
        var hashAfter = HashSources();
        Check("Z99-source-stable", "执行前后生产文件哈希一致", hashBefore.Count == hashAfter.Count && hashBefore.All(p => hashAfter.TryGetValue(p.Key, out var v) && v == p.Value));
        var report = new Dictionary<string, object?>
        {
            ["mode"] = Mode, ["timestamp"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), ["modRoot"] = ModRoot,
            ["assembly"] = Assembly, ["assemblySha256"] = HashFile(Assembly), ["sources"] = hashAfter,
            ["passed"] = Results.Count(r => r.Ok), ["failed"] = Results.Count(r => !r.Ok), ["events"] = Events, ["results"] = Results,
        };
        File.WriteAllText(Path.Combine(ReportDir, "results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), new UTF8Encoding(false));
        int exit = Results.Any(r => !r.Ok) ? 3 : 0;
        Console.WriteLine($"SUMMARY suite=BindingEditorCheck mode={Mode} passed={Results.Count(r => r.Ok)} failed={Results.Count(r => !r.Ok)} exit={exit} report={ReportDir}");
        return exit;
    }
    static void Run(string prefix, Action body)
    {
        try { body(); }
        catch (Exception ex) { Check(prefix + "-exception", prefix + " 组完整执行", false, ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()); }
    }
    static readonly string[] SourceNames =
    {
        "ModMain.cs", "A11yMod/BindingInput.cs", "A11yMod/ModBindingModel.cs", "A11yMod/ModBindingCatalog.cs",
        "A11yMod/ModBindingCore.cs", "A11yMod/ModBindingRuntime.cs", "A11yMod/BindingEditor.cs", "A11yMod/BindingEditorCore.cs",
        "A11yMod/BindingEditorHost.cs", "A11yMod/Patches/BindingEditorPatch.cs", "A11yMod/Patches/BUI_Button.cs",
        "A11yMod/BindingMenuEntry.cs", "A11yMod/PadTableRuntime.cs", "A11yMod/Patches/PadTablePatch.cs", "A11yMod/SettingsRegistry.cs"
    };
    static Dictionary<string, string> HashSources() => SourceNames.ToDictionary(n => n, n => HashFile(Path.Combine(ModRoot, n.Replace('/', Path.DirectorySeparatorChar))), StringComparer.Ordinal);
    static string HashFile(string path)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(sha.ComputeHash(fs)).ToLowerInvariant();
    }
    static void Intro()
    {
        H = new Harmony("wk.binding-editor.check");
        if (Mode == "before") return;
        PadTablePatch.Apply(H);
        BindingEditorPatch.Apply(H);
        HostMounted = BindingEditorPatch.Mounted;
        Check("S01-mount", "真实宿主补丁与既有控制器补丁可同时挂载", PadTablePatch.Mounted && BindingEditorPatch.Mounted && PadTableEditor.IsBound,
            $"pad={PadTablePatch.Mounted} editor={BindingEditorPatch.Mounted} bound={PadTableEditor.IsBound}");
        Check("S02-mount-clean", "挂载后无错误/警告", A11yLog.Errors.Count == 0 && A11yLog.Warnings.Count == 0, string.Join(" / ", A11yLog.Warnings.Concat(A11yLog.Errors)));
        ResetCore();
        var views = BindingEditor.GetViews(BindingDevice.Keyboard);
        Check("S03-enum-real", "目录由真实 GetViews 枚举；显式 Claim 的接收端才可编辑", views.Count > 10 && BindingEditor.GetViews(BindingDevice.Gamepad).Count > 0 && views.All(v => v.Editable));
        string[] expected = { "kb.scan.interact", "kb.menu.story", "kb.ui.help", "kb.menu.history" };
        Check("S04-coverage-sample", "样例键盘动作来自真实目录（扫描/菜单/帮助/复查）", expected.All(id => views.Any(v => v.ActionId == id)));
        True("S05-no-record-on-enum", "枚举和打开本身不写存储", Store.Commits == 0 && Store.Values.Count == 0, "commits=" + Store.Commits);
    }

    static void KeyboardChecks()
    {
        ResetCore();
        True("K01-open", "打开真实键盘表", BindingEditor.Open(BindingDevice.Keyboard));
        True("K02-first-row", "开场一次朗读标题、简明操作和首行", Last.Contains("WK Access 键盘按键表") && Last.Contains("扫描交互物，O键。") && Last.Contains("Delete清空"), Last);
        Check("K03-view-no-write", "只查看不改盘", Store.Commits == 0);
        ClearSaid(); Tap("Down"); Eq("K04-down", "下一条只读功能与当前键", Last, "反向扫描交互物，Shift+O键。");
        ClearSaid(); Tap("Up"); Eq("K05-up", "上一条回到首行", Last, "扫描交互物，O键。");
        ClearSaid(); Tap("Up"); Eq("K06-tail-restore", "首行向上到末项恢复默认", Last, "恢复本设备默认。");
        ClearSaid(); Tap("Down"); Eq("K07-wrap", "末项向下回卷首行", Last, "扫描交互物，O键。");
        ClearSaid(); Tap("Right"); string afterRight = BindingEditor.CurrentRows[BindingEditor.Index].ActionId;
        Check("K08-group-right", "右方向换组", afterRight != "kb.scan.interact" && afterRight.StartsWith("kb.speak."), afterRight + " / " + Last);
        ClearSaid(); Tap("Left"); Eq("K09-group-left", "左方向回到原组首行", BindingEditor.CurrentRows[BindingEditor.Index].ActionId, "kb.scan.interact");
        ClearSaid(); Down("Enter"); True("K10-capture", "回车进入真实核心录入并等待松开开门键", BindingEditor.Capturing && BindingEditor.WaitingForRelease && ModBindingCore.IsCapturing && Last.Contains("请按下新键"));
        Down("J"); Up("J"); Check("K11-open-key-held", "开门回车未松开前 J 不写入", Store.Commits == 0 && BindingEditor.Capturing && BindingEditor.WaitingForRelease);
        Up("Enter"); Down("J"); Eq("K12-save-success", "松开后按 J 保存成功唯一播报", Last, "扫描交互物，J键"); Up("J");
        Check("K13-save-value", "实际落盘 key.kb.scan.interact=J 且修饰位全 false", Store.Values.TryGetValue("key.kb.scan.interact", out var raw) && (string?)raw == "J" && (bool?)Store.Values["key.kb.scan.interact.shift"] == false && (bool?)Store.Values["key.kb.scan.interact.ctrl"] == false && (bool?)Store.Values["key.kb.scan.interact.alt"] == false);
        ModBindingCore.Reload(); Check("K14-reload", "核心重载后仍读 J，其他动作仍默认", ModBindingCore.GetLabel("kb.scan.interact", false) == "J键" && ModBindingCore.GetLabel("kb.scan.building", false) == "U键");
        // 用真实核心的手柄数字输入操作键盘表：A 进入录入，但目标设备只收键盘。
        ClearSaid(); Tap("Down"); ModBindingCore.Reload(); // J only affected row 0; select row 1
        int commits = Store.Commits;
        ClearSaid(); Down("A", true, now: 2000); Check("K15-pad-operates", "手柄 A 也能在键盘表进入录入", BindingEditor.Capturing && BindingEditor.WaitingForRelease); Up("A", true, now: 2010);
        ClearSaid(); Down("X", true, now: 2020); Up("X", true, now: 2030);
        Check("K16-pad-not-target", "目标为键盘时手柄 X 不成为绑定且核心只报目标设备", BindingEditor.Capturing && Store.Commits == commits && Last.Contains("正在录入键盘") && !Store.Values.ContainsKey("key.kb.scan.interactBack"));
        ClearSaid(); Tap("Escape", now: 2040); Eq("K17-cancel", "Esc 只取消录入并保持列表", Last, "已取消修改"); Check("K18-cancel-state", "取消不写、列表仍开", BoundStill("kb.scan.interactBack") && BindingEditor.IsOpen && !BindingEditor.Capturing);
        ClearSaid(); Down("Enter"); Up("Enter"); ClearSaid(); Tap("BackSpace"); Check("K19-backspace-cancel-guide", "退格按原习惯取消，并明确给出可操作的退格录入办法", Last == "要绑定退格键，请重新进入修改，按Insert，再按退格键。" && !BindingEditor.Capturing && BindingEditor.IsOpen, Last);
        Tap("Enter"); Tap("Insert"); Tap("BackSpace");
        Check("K19a-reserved", "退格保留给固定返回和世界路标", BindingEditor.Capturing && Last.Contains("固定返回键"));
        Tap("Escape"); Select("kb.sonar.waypoint");
        // 重试后用 Insert 特殊录入绑定退格。
        Tap("Enter"); ClearSaid(); Tap("Insert"); Check("K20-literal-guide", "Insert 特殊录入已启用并朗读", BindingEditor.Capturing && BindingEditor.LiteralKeyboardMode && Last.Contains("可按退格键"));
        ClearSaid(); Down("BackSpace"); Eq("K21-bind-backspace", "退格可在特殊录入中真实保存", Last, "路标声呐开关，退格键"); Up("BackSpace");
        Check("K22-backspace-value", "key.kb.sonar.waypoint 已为 BackSpace 且可重载", (string?)Store.Values["key.kb.sonar.waypoint"] == "BackSpace" && BindingEditor.Pretty(ModBindingCore.GetLabel("kb.sonar.waypoint", false) ?? "") == "退格键", (string?)Store.Values["key.kb.sonar.waypoint"] ?? "缺失");
        ModBindingCore.Reload(); Check("K23-backspace-reload", "BackSpace 重载仍生效而不是损坏回默认", ModBindingCore.GetLabel("kb.sonar.waypoint", false) == "退格键" && ModBindingCore.GetView("kb.sonar.waypoint", BindingDevice.Keyboard)?.State == BindingValueState.Explicit);
        // Insert 自身：第一次是特殊模式，第二次按 Insert 才是要绑定的键。
        Select("kb.scan.building"); ClearSaid(); Tap("Enter"); ClearSaid(); Tap("Insert"); Tap("Insert"); Eq("K24-bind-insert", "特殊录入也能绑定 Insert 自身", Last, "扫描建筑，Insert键");
        Check("K25-insert-value", "Insert 已落盘", (string?)Store.Values["key.kb.scan.building"] == "Insert");
        // 冲突后继续等待，原值不动；退格取消后再按空闲键。
        Select("kb.scan.interact"); ClearSaid(); Tap("Enter"); ClearSaid(); Tap("O"); // 当前该动作已是 BackSpace，O 已空闲
        // 选一个确被别的世界动作占用的键：F1 是 kb.speak.fps（全场景）。
        // 上一步 O 会直接成功绑定，给它回报并重新进入冲突场景。
        Check("K26-rebind-free", "改绑到空闲键成功并替换自身旧值", Last == "扫描交互物，O键" && (string?)Store.Values["key.kb.scan.interact"] == "O");
        Select("kb.scan.buildingBack"); ClearSaid(); Tap("Enter"); int beforeConflict = Store.Commits; ClearSaid(); Tap("O");
        Check("K27-conflict", "与同场景占用冲突：只念占用功能，保持录入与原值", Last == "O键，扫描交互物在用，换个键" && BindingEditor.Capturing && Store.Commits == beforeConflict && !Store.Values.ContainsKey("key.kb.scan.buildingBack"), Last);
        ClearSaid(); Down("J"); Eq("K28-conflict-retry", "冲突后直接在原行继续等待，新键成功", Last, "反向扫描建筑，J键"); Up("J");
        // 保存失败保留旧值，留在录入。
        Select("kb.scan.interact"); ClearSaid(); Tap("Enter"); Store.FailCommit = true; ClearSaid(); Down("K");
        Check("K29-save-fail", "存盘失败只报失败与原值保留，仍在录入", Last == "保存失败，原绑定保留" && BindingEditor.Capturing && BindingEditor.Index == 0, Last);
        Up("K"); Store.FailCommit = false; ClearSaid(); Down("Q"); Eq("K30-save-retry", "存盘恢复后重试成功", Last, "扫描交互物，Q键"); Up("Q");
        // 单项清空：键盘 Delete，保存失败与成功分开。
        Select("kb.scan.building"); int c0 = Store.Commits; Store.FailCommit = true; ClearSaid(); Tap("Delete");
        Check("K31-clear-fail", "Delete 清空存盘失败保留原 Insert", Last == "保存失败，原绑定保留。" && (string?)Store.Values["key.kb.scan.building"] == "Insert", Last);
        Store.FailCommit = false; ClearSaid(); Tap("Delete"); Eq("K32-clear-ok", "Delete 清空成功唯一播报", Last, "扫描建筑，已清空。");
        Check("K33-clear-state", "清空后核心为显式清空、朗读未绑定、其他动作不变", ModBindingCore.GetView("kb.scan.building", BindingDevice.Keyboard)?.State == BindingValueState.Cleared && Last.Contains("已清空") && (string?)Store.Values["key.kb.scan.building"] == "" && (string?)Store.Values["key.kb.scan.interact"] == "Q");
        ClearSaid(); Tap("Enter"); ClearSaid(); Tap("Escape");
        ModBindingCore.Reload(); Select("kb.scan.building"); ClearSaid(); Tap("Down"); Tap("Up"); Check("K34-cleared-reload-read", "重载后该行仍读未绑定", Last == "扫描建筑，未绑定。", Last);
        ClearSaid(); Tap("Enter"); ClearSaid(); Tap("Insert"); Tap("RightShift", false, true, false, false, 3000);
        Check("K35-rightshift", "右 Shift 专用录入可作持续键主键，保存后展示去自身修饰", Last == "扫描建筑，右Shift键" && (string?)Store.Values["key.kb.scan.building"] == "RightShift");
        ModBindingCore.Reload(); Check("K36-rightshift-reload", "右 Shift 已保存可冷读：显式状态且中文化", ModBindingCore.GetView("kb.scan.building", BindingDevice.Keyboard)?.State == BindingValueState.Explicit && BindingEditor.Pretty(ModBindingCore.GetLabel("kb.scan.building", false) ?? "") == "右Shift键");
        Select("kb.scan.buildingBack"); ClearSaid(); Tap("Enter"); ClearSaid(); Tap("Insert"); Tap("RightControl", false, false, true, false, 3100);
        Check("K37-rightctrl", "右 Ctrl 专用录入保存并中文化", Last == "反向扫描建筑，右Ctrl键" && (string?)Store.Values["key.kb.scan.buildingBack"] == "RightControl", Last);
        Events.Add("keyboard-end");
    }
    static bool BoundStill(string id) => !Store.Values.ContainsKey("key." + id);

    static void GamepadChecks()
    {
        ResetCore(); True("G01-open", "打开真实手柄表", BindingEditor.Open(BindingDevice.Gamepad));
        Check("G02-open-text", "手柄表开场读名称、手柄帮助与首行", Last.Contains("WK Access 手柄按键表") && Last.Contains("A修改") && Last.Contains("十字键右，单次短按。"), Last);
        ClearSaid(); Tap("Down"); Eq("G03-row", "下一条读功能与当前手势", Last, "反向扫描交互物，未绑定。");
        ClearSaid(); Tap("Up"); Down("A", true, now: 1000); Check("G04-armA", "A 进入录入后等待第一下 A 松开", BindingEditor.Capturing && BindingEditor.WaitingForRelease && Store.Commits == 0);
        Up("A", true, now: 1010); Down("Y", true, now: 1020); Up("Y", true, now: 1080);
        Check("G05-early", "短按松开后等待旧心跳窗口，不提前保存", BindingEditor.Capturing && Store.Commits == 0);
        ClearSaid(); BindingEditor.Heartbeat(1479); Check("G06-window-boundary", "399ms 尚不够 400ms 窗口", BindingEditor.Capturing && Store.Commits == 0);
        ClearSaid(); BindingEditor.Heartbeat(1480); Eq("G07-tap", "旧心跳到 400ms 一次提交 Tap 并只播一句", Last, "扫描交互物，Y键，单次短按"); Check("G08-tap-state", "Tap 已真实落盘且结束录入", (string?)Store.Values["pad.kb.scan.interact"] == "Y:Tap" && !BindingEditor.Capturing);
        Up("Y", true, now: 1490);
        // 单 B 取消，包括长按 500ms 不能误存 Hold。
        Tap("A", true, now: 2000); Down("B", true, now: 2020); ClearSaid(); BindingEditor.Heartbeat(2600);
        Check("G09-b-lone-hold", "B 单独按住不成为绑定也不取消到中途", BindingEditor.Capturing && Store.Commits == 1 && !Store.Values.ContainsKey("pad.kb.scan.buildingBack"));
        ClearSaid(); Up("B", true, now: 2620); Eq("G10-b-cancel", "B 单独松开取消，沿用核心的唯一取消播报", Last, "已取消修改"); Check("G11-b-state", "取消保留旧绑定与列表", BindingEditor.IsOpen && !BindingEditor.Capturing && (string?)Store.Values["pad.kb.scan.interact"] == "Y:Tap" && !Store.Values.ContainsKey("pad.kb.scan.buildingBack"));
        BindingEditor.Heartbeat(3200); Check("G12-b-no-late-save", "取消后旧心跳不再补存", !Store.Values.ContainsKey("pad.kb.scan.buildingBack") && BindingEditor.IsOpen);
        // B 组合：先 B 后 X，组合允许保存。
        Tap("A", true, now: 4000); Down("B", true, now: 4020); Down("X", true, now: 4040); Up("X", true, now: 4090); Up("B", true, now: 4100);
        BindingEditor.Heartbeat(4520); Eq("G13-b-combo", "B 与另一键组合可录入并保存", Last, "扫描交互物，B键加X键，单次短按"); Check("G14-b-combo-value", "B+X:Tap 落盘", (string?)Store.Values["pad.kb.scan.interact"] == "B+X:Tap", (string?)Store.Values["pad.kb.scan.interact"] ?? "缺失");
        // 另一种顺序：先 X 后 B，B 是最后按下的主键。
        Select("kb.speak.nextnode"); Tap("A", true, now: 5000); Down("X", true, now: 5020); Down("B", true, now: 5040); Up("B", true, now: 5090); Up("X", true, now: 5100);
        BindingEditor.Heartbeat(5520); Check("G15-b-primary-combo", "先按别键再按 B，B 作为主键的组合也保存", Last == "报节点方位，X键加B键，单次短按" && (string?)Store.Values["pad.kb.speak.nextnode"] == "X+B:Tap", Last);
        // 长按 500ms 到点由心跳保存。
        Select("kb.speak.vitals"); Tap("A", true, now: 6000); Down("RT", true, now: 6020); ClearSaid(); BindingEditor.Heartbeat(6519);
        Check("G16-hold-boundary", "持续按住 499ms 不提前保存", BindingEditor.Capturing && !Store.Values.ContainsKey("pad.kb.speak.vitals"));
        ClearSaid(); BindingEditor.Heartbeat(6520); Eq("G17-hold", "到 500ms 只由旧心跳提交 Hold", Last, "报锁定目标血量，RT扳机，长按500毫秒"); Check("G18-hold-state", "RT:Hold 已保存", (string?)Store.Values["pad.kb.speak.vitals"] == "RT:Hold" && !BindingEditor.Capturing);
        Up("RT", true, now: 6530);
        // 两次短按双击。
        Select("kb.speak.nextnode"); Tap("A", true, now: 7000); Down("Start", true, now: 7020); Up("Start", true, now: 7060); Down("Start", true, now: 7100); Up("Start", true, now: 7140);
        BindingEditor.Heartbeat(7539); Check("G19-double-wait", "双击在窗口边界前仍等待，不报成功", BindingEditor.Capturing); BindingEditor.Heartbeat(7540); Eq("G20-double", "到窗口由旧心跳提交双击", Last, "报节点方位，Start键，连续短按两次");
        Check("G21-double-state", "Start:Double 已落盘", (string?)Store.Values["pad.kb.speak.nextnode"] == "Start:Double");
        // 三次短按 Triple，第三下直接完成。
        Select("kb.speak.nextnode"); Tap("A", true, now: 8000);
        long[] times = { 8020, 8120, 8220 };
        foreach (var t in times) { Down("Back", true, now: t); Up("Back", true, now: t + 40); }
        Eq("G22-triple", "三连短按第三下即时完成 Triple", Last, "报节点方位，Back键，连续短按三次"); Check("G23-triple-state", "Back:Triple 已落盘", (string?)Store.Values["pad.kb.speak.nextnode"] == "Back:Triple" && !BindingEditor.Capturing);
        // 键盘操作手柄表，目标设备仍是手柄；Esc/退格可取消。
        ClearSaid(); Down("Enter"); Check("G24-keyboard-operates", "键盘回车可操作手柄表并进入录入", BindingEditor.Capturing && BindingEditor.WaitingForRelease && BindingEditor.CurrentDevice == BindingDevice.Gamepad); Up("Enter");
        ClearSaid(); Tap("F1"); Check("G25-key-not-target", "手录态下键盘普通键不写，核心只报目标设备", BindingEditor.Capturing && Last.Contains("正在录入手柄") && (string?)Store.Values["pad.kb.speak.nextnode"] == "Back:Triple");
        ClearSaid(); Tap("Escape"); Eq("G26-esc-cancel", "Esc 在键盘操作手柄表时只取消录入", Last, "已取消修改"); Check("G27-esc-state", "取消后列表未关", BindingEditor.IsOpen && !BindingEditor.Capturing);
        // 手柄 X 清空（非录入）。
        Select("kb.scan.interact"); ClearSaid(); Tap("X", true, now: 9000); Eq("G28-clear", "手柄 X 单项清空唯一播报", Last, "扫描交互物，已清空。"); Check("G29-clear-state", "手柄清空只写 pad.* 的显式空值", (string?)Store.Values["pad.kb.scan.interact"] == "" && ModBindingCore.GetView("kb.scan.interact", BindingDevice.Gamepad)?.State == BindingValueState.Cleared);
        Events.Add("gamepad-end");
    }
}
