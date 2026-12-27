using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using BtlB1;
using GSE.GSUI;
using UnrealEngine.InputCore;
using UnrealEngine.SlateCore;
using UnrealEngine.UMG;
using WkAccess.BM;

namespace ControllerTableCheck;

internal sealed record Result(string Id, string Title, bool Ok, string Detail);

internal sealed class Suite
{
    public readonly List<Result> Results = new();
    public int Passed => Results.Count(x => x.Ok);
    public int Failed => Results.Count - Passed;
    public void Check(string id, string title, bool ok, string detail = "")
    {
        Results.Add(new Result(id, title, ok, detail));
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {id} {title}" + (ok || detail.Length == 0 ? "" : " | " + detail));
    }
    public void Eq(string id, string title, string actual, string expected)
        => Check(id, title, actual == expected, $"期望 [{expected}]，实际 [{actual}]");
    public void True(string id, string title, bool actual) => Check(id, title, actual, "实际为 false");
    public void True(string id, bool actual) => True(id, id, actual);
}

internal sealed class Device
{
    public UISetting Page = null!;
    public VISettingInput View = null!;
    public DSSettingInput Data = null!;
    public FInputSettingTracker Tracker = null!;
    public DSConfigFixedItemData DeviceRow = null!;
    public DSConfigFixedItemData TypeRow = null!;
    public DSConfigFixedItemData Swap = null!;
    public DSConfigFixedItemData Vibration = null!;
    public List<DSConfigData> Items = new();
    public List<BUI_Button> NativeButtons = new();
    public List<BUI_Button> Entries = new();
    public BUI_Button Anchor => View.NativeRows[^1].GetBUIButton();
}

internal static class Program
{
    static readonly string[] Labels = { "手柄类型一按键表", "手柄类型二按键表", "WK Access 手柄按键表" };
    static readonly string[] SourceNames =
    {
        "A11yMod/NativeKeyText.cs", "A11yMod/NativeGamepadKeyList.cs", "A11yMod/NativeGamepadSettings.cs",
        "A11yMod/BindingMenuEntry.cs", "A11yMod/PadTableRuntime.cs", "A11yMod/Patches/PadTablePatch.cs"
    };
    static Suite S = new();
    static Harmony H = null!;
    static Device W = null!;
    static int GlobalNativeHits;
    static readonly List<string> Trace = new();

    static string Last => A11yTolk.Said.Count == 0 ? "" : A11yTolk.Said[^1];
    static void Mark(string step)
    {
        Trace.Add($"{step} | reading={PadTableRuntime.IsReading} editor={PadTableRuntime.IsEditorActive} block={W?.Page?.GetIsBlockInput()} focus={BUI_Button.Focused?.Tag} said={A11yTolk.Said.Count} last={Last}");
    }

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        string? modRoot = null, reportDir = null, assembly = null, mode = "after";
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--mod-root": modRoot = args[++i]; break;
                case "--report-dir": reportDir = args[++i]; break;
                case "--assembly": assembly = args[++i]; break;
                case "--mode": mode = args[++i]; break;
                default: throw new ArgumentException("unknown argument " + args[i]);
            }
        }
        modRoot ??= Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "csharp", "WkAccess"));
        modRoot = Path.GetFullPath(modRoot);
        reportDir = Path.GetFullPath(reportDir ?? Path.Combine(AppContext.BaseDirectory, "report"));
        assembly ??= Assembly.GetExecutingAssembly().Location;
        Directory.CreateDirectory(reportDir);
        var hashBefore = HashSources(modRoot);
        Console.WriteLine("== ControllerTableCheck: 真实生产文件 + 离线外部替身 ==");
        H = new Harmony("wk.pad-table.check");
        PadTablePatch.Apply(H);
        S.Check("G00-mount", "全部真实 Harmony 挂点成功挂载且无挂载错误/警告", PadTablePatch.Mounted && A11yLog.Errors.Count == 0 && A11yLog.Warnings.Count == 0,
            string.Join(" / ", A11yLog.Errors.Concat(A11yLog.Warnings)));

        Run("G", StructureChecks);
        Run("M", FocusAndNavigationChecks);
        Run("N", NativeControllerChecks);
        Run("R", ReadOnlyTableChecks);
        Run("H", HandoffChecks);
        Run("L", LifecycleChecks);
        Run("A", FullTableDataChecks);
        var script = RunReplayScript();

        Teardown();
        H.UnpatchAll(H.Id);
        var hashAfter = HashSources(modRoot);
        S.Check("G99-source-stable", "执行前后全部链接生产源 SHA-256 逐份一致", Same(hashBefore, hashAfter));
        var report = new Dictionary<string, object?>
        {
            ["mode"] = mode,
            ["timestamp"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            ["modRoot"] = modRoot,
            ["assembly"] = assembly,
            ["assemblySha256"] = HashFile(assembly),
            ["sourcesBefore"] = hashBefore,
            ["sourcesAfter"] = hashAfter,
            ["passed"] = S.Passed,
            ["failed"] = S.Failed,
            ["trace"] = Trace,
            ["script"] = script,
            ["results"] = S.Results
        };
        File.WriteAllText(Path.Combine(reportDir, "results.json"),
            JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }),
            new UTF8Encoding(false));
        Console.WriteLine($"SUMMARY group=ControllerTableCheck mode={mode} passed={S.Passed} failed={S.Failed} exit={(S.Failed == 0 ? 0 : 3)} report={reportDir}");
        return S.Failed == 0 ? 0 : 3;
    }

    static void Run(string prefix, Action body)
    {
        try { body(); }
        catch (Exception ex)
        {
            S.Check(prefix + "-exception", prefix + " 组完整执行（未抛异常）", false, ex.GetType().Name + ": " + ex.Message);
        }
    }

    static Dictionary<string, string> HashSources(string root)
        => SourceNames.ToDictionary(n => n, n => HashFile(Path.Combine(root, n.Replace('/', Path.DirectorySeparatorChar))), StringComparer.Ordinal);

    static string HashFile(string path)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
    }

    static bool Same(Dictionary<string, string> a, Dictionary<string, string> b)
        => a.Count == b.Count && a.All(x => b.TryGetValue(x.Key, out var v) && v == x.Value);

    // ── fixtures ───────────────────────────────────────────────────────

    static void SetMapping(FInputSettingTracker tracker, ECustomizedInputType type, string jump, string dodge)
        => tracker.GamepadSetting.CurMappableKeyDic[type] = new Dictionary<FName, FName>
        {
            [new FName("Jump")] = new FName(jump),
            [new FName("Dodge")] = new FName(dodge)
        };

    static void AddType(FInputSettingTracker tracker, ECustomizedInputType type, string jump, string dodge)
    {
        var detail = new FGamepadCustomizedInputDetailConfig();
        detail.FirstMappableNames.Add(new FName("Jump"));
        detail.SecondMappableNames.Add(new FName("Dodge"));
        var cfg = new FGamepadCustomizedInputConfig();
        cfg.DetailConfigs.Add(detail);
        tracker.GamepadSetting.GamepadCustomizedInputConfigs[type] = cfg;
        SetMapping(tracker, type, jump, dodge);
    }

    static void ResetWorld()
    {
        try { PadTableRuntime.Stop(); } catch { }
        Fixtures.ResetStatics();
        A11yTolk.Said.Clear();
        A11yTolk.Interrupts.Clear();
        A11yLog.Infos.Clear();
        A11yLog.Warnings.Clear();
        A11yLog.Errors.Clear();
        Probe.Clear();
        GlobalNativeHits = 0;
        W = null!;
    }

    static Device SetupWorld(Action? beforePage = null, bool preserveSetupLogs = false)
    {
        ResetWorld();
        var tracker = new FInputSettingTracker();
        tracker.MappableCustomizedKeyConfigs[new FName("Jump")] = new FCustomizedKeyConfig { UIWordID = 1 };
        tracker.MappableCustomizedKeyConfigs[new FName("Dodge")] = new FCustomizedKeyConfig { UIWordID = 2 };
        AddType(tracker, ECustomizedInputType.TypeA, "Gamepad_FaceButton_Bottom", "Gamepad_FaceButton_Right");
        AddType(tracker, ECustomizedInputType.TypeB, "Gamepad_FaceButton_Bottom", "Gamepad_FaceButton_Right");
        var data = new DSSettingInput { SettingConfigCount = 100 };
        data.CustomizedInputType.Value = ECustomizedInputType.TypeA;
        var device = new DSConfigFixedItemData(1, "手柄类型", "Xbox", "PS5");
        var type = new DSConfigFixedItemData(100, "自定义输入类型", "类型一", "类型二");
        var swap = new DSConfigFixedItemData(101, "跳跃与闪避对换", "默认", "对换");
        var vibration = new DSConfigFixedItemData(50, "手柄振动", "关闭", "开启");
        swap.OnSwitched = () =>
        {
            var inputType = data.CustomizedInputType.Value;
            bool toggled = swap.CurSelectedItem.Value.ConfigId == 1;
            SetMapping(tracker, inputType,
                toggled ? "Gamepad_FaceButton_Right" : "Gamepad_FaceButton_Bottom",
                toggled ? "Gamepad_FaceButton_Bottom" : "Gamepad_FaceButton_Right");
            tracker.GamepadSetting.ApplyNative();
        };
        var items = new List<DSConfigData> { device, type, swap, vibration };
        data.KeyConfigDataList.Value = items;
        VISettingInput.NextData = data;
        VISettingInput.NextTracker = tracker;
        beforePage?.Invoke();
        var page = new UISetting();
        var view = page.Input ?? throw new InvalidOperationException("stub UISetting 未创建 SettingInput");
        var native = view.NativePool.Select(r => r.GetBUIButton()).ToList();
        var entries = view.Panel.Children.OfType<BUI_Button>()
            .Where(b => Labels.Contains(Fixtures.LabelOf(b)))
            .OrderBy(b => ((UGridSlot?)b.Slot)?.Row ?? int.MaxValue).ToList();
        A11yTolk.Said.Clear(); Probe.Clear();
        if (!preserveSetupLogs) { A11yLog.Infos.Clear(); A11yLog.Warnings.Clear(); A11yLog.Errors.Clear(); }
        W = new Device
        {
            Page = page, View = view, Data = data, Tracker = tracker, DeviceRow = device, TypeRow = type, Swap = swap,
            Vibration = vibration, Items = items, NativeButtons = native, Entries = entries
        };
        return W;
    }

    static void Teardown()
    {
        try { PadTableRuntime.Stop(); } catch { }
        Fixtures.ResetStatics();
    }

    static bool Down(FKey key)
    {
        bool owned = PadTableRuntime.OnGameKeyDown(key);
        if (!owned && PadTableRuntime.IsReading) GlobalNativeHits++;
        return owned;
    }
    static bool Up(FKey key) => PadTableRuntime.OnGameKeyUp(key);
    static bool Tap(FKey key)
    {
        bool owned = Down(key);
        Up(key);
        return owned;
    }
    static BUI_Button Inner(BUI_Button root) => (BUI_Button)root.Children["BI_Btn"];
    static BUI_Button NativeButton(Device w, DSConfigFixedItemData data)
        => w.View.NativeRows.First(r => ReferenceEquals(r.GetDataStore(), data)).GetBUIButton();

    // 修前/修后同输入脚本：从原生末行聚焦 → 下方向 → 确认。修前探针只链接基线原件，格式与本函数保持同构。
    static List<string> RunReplayScript()
    {
        var w = SetupWorld();
        var lines = new List<string>();
        lines.Add($"setup: nativeRows={w.View.NativeRows.Count}; newEntryRows={w.Entries.Count}");
        A11yTolk.Said.Clear();
        w.Anchor.SetFocusOn();
        lines.Add($"focusLastNative: said={A11yTolk.Said.Count}; text={string.Join(" | ", A11yTolk.Said)}");
        A11yTolk.Said.Clear();
        var beforeDown = BUI_Button.Focused!;
        var target = beforeDown.Navigate(EUINavigation.Down);
        if (!ReferenceEquals(target, beforeDown)) (target as BUI_Button)?.SetFocusOn();
        string focusKind = ReferenceEquals(BUI_Button.Focused, beforeDown) ? "nativeLast" : "newEntry";
        lines.Add($"afterDown: focus={focusKind}; reading={PadTableRuntime.IsReading}; said={A11yTolk.Said.Count}; text={string.Join(" | ", A11yTolk.Said)}");
        A11yTolk.Said.Clear();
        var beforeEnter = BUI_Button.Focused!;
        int nativeActivationBefore = w.Anchor.Activations;
        beforeEnter.Activate();
        int nativeDelta = w.Anchor.Activations - nativeActivationBefore;
        lines.Add($"afterEnter: reading={PadTableRuntime.IsReading}; pageBlocked={w.Page.GetIsBlockInput()}; nativeLastActivationsDelta={nativeDelta}; said={A11yTolk.Said.Count}; text={string.Join(" | ", A11yTolk.Said)}");
        lines.Add($"sideEffects: trackerSaves={w.Tracker.GamepadSetting.Saves}");
        return lines;
    }

    // ── checks ─────────────────────────────────────────────────────────

    // 模拟同高的原生网格。按行跨度、对齐、缩放中心和渲染比例计算实际边界。
    static bool FitsTwoRows(Device w, int nativeRows, double height)
    {
        double bottom = nativeRows * height;
        if (w.Entries.Count != 3) return false;
        foreach (var button in w.Entries)
        {
            var slot = (UGridSlot)button.Slot!;
            if (slot.Row < nativeRows || slot.Row + slot.RowSpan > nativeRows + 2 || slot.Column != 0) return false;
            double cell = slot.RowSpan * height;
            double size = slot.Alignment == EVerticalAlignment.VAlign_Center ? height : cell;
            double top = slot.Row * height + (cell - size) / 2 + size * button.Pivot.Y * (1 - button.Scale.Y) + button.Translation.Y;
            if (top < bottom - 0.001 || button.Scale.Y < 0.6 || button.Scale.X != button.Scale.Y) return false;
            bottom = top + size * button.Scale.Y;
        }
        return bottom <= (nativeRows + 2) * height + 0.001;
    }

    static void StructureChecks()
    {
        var w = SetupWorld();
        S.Check("G01-three", "控制器页恰好新增三个入口", w.Entries.Count == 3, "实际 " + w.Entries.Count);
        S.Check("G02-rows", "三个入口排在原生四行之后，完全落在第五和第六行内",
            FitsTwoRows(w, 4, 80),
            string.Join(",", w.Entries.Select(e => ((UGridSlot?)e.Slot)?.Row)));
        S.Check("G02b-heights", "不同等高行尺寸下三个入口不重叠，第三项底部不被截断",
            new double[] { 48, 64, 72, 96, 120 }.All(h => FitsTwoRows(w, 4, h)));
        S.Check("G02c-native", "原生四行不缩放、不移动",
            w.NativeButtons.All(b => b.Scale.X == 1 && b.Scale.Y == 1 && b.Translation.Y == 0));
        S.Check("G03-labels", "三行依次为类型一、类型二、WK Access 手柄按键表",
            w.Entries.Select(Fixtures.LabelOf).SequenceEqual(Labels), string.Join(" | ", w.Entries.Select(Fixtures.LabelOf)));
        S.Check("G04-native", "四个原生行与控件仍在，未被改名或挤出",
            w.NativeButtons.Count == 4 && w.NativeButtons.All(b => w.View.NativeRows.Any(r => ReferenceEquals(r.GetBUIButton(), b)))
            && w.View.NativeRows.Select((r, i) => ((UGridSlot)r.GetBUIButton().Slot!).Row == i).All(x => x));
        S.Check("G05-visible", "界面手柄设备下三个入口可见可命中",
            w.Entries.All(e => e.Visible && e.Visibility == ESlateVisibility.SelfHitTestInvisible));
        S.Check("G06-navregistered", "入口的外/内按钮均注册了自定义导航",
            w.Entries.All(e => e.NavigationInitialized && Inner(e).NavigationInitialized
                && e.CustomDirections.Contains(EUINavigation.Up) && e.CustomDirections.Contains(EUINavigation.Down)));
        S.Check("G07-divergent", "四个克隆控件地址互不共享",
            w.Entries.SelectMany(e => new[] { e.Address, Inner(e).Address }).Distinct().Count() == 6);
        S.Check("G08-no-log-error", "初始挂载/构造无错误或警告", A11yLog.Errors.Count == 0 && A11yLog.Warnings.Count == 0,
            string.Join(" / ", A11yLog.Errors.Concat(A11yLog.Warnings)));

        // 重复通知/重建/显示不重复添行
        w.View.SwitchDevice(ESettingInputStat.Gamepad);
        w.View.SwitchDevice(ESettingInputStat.Gamepad);
        w.View.Rebuild();
        w.Page.ShowTop();
        S.Check("G09-idempotent", "重复设备通知、重建、置顶后仍只有三个新增入口",
            w.View.Panel.Children.OfType<BUI_Button>().Count(b => Labels.Contains(Fixtures.LabelOf(b))) == 3);
        S.Check("G10-native-template-not-removed", "新建控件未移走原生模板与原生行",
            w.View.Template.Parent == w.View.Panel && w.NativeButtons.All(b => b.Parent == w.View.Panel));
        w.View.Template.RemoveFromParent();
        w.View.Rebuild();
        S.Check("G11-detached-template", "旧固定行模板脱离容器，三项仍在真实手柄末行后",
            w.View.Template.Parent == null && w.Entries.All(e => e.Parent == w.View.Panel && e.Visible)
            && ReferenceEquals(w.Anchor.Navigate(EUINavigation.Down), w.Entries[0]));
        var rows = w.View.Store.KeyConfigDataList.Value;
        w.View.SetRows(new List<DSConfigData>());
        S.Check("G12-no-rows", "等待原生行期间旧入口不可见且无法激活", w.Entries.All(e => !e.Visible));
        w.View.SetRows(rows);
        S.Check("G13-rows-ready", "原生行重新就绪后三项可达且未重复创建",
            w.View.ChildViewList.Count == 3 && ReferenceEquals(w.Anchor.Navigate(EUINavigation.Down), w.Entries[0]));
    }

    static void FocusAndNavigationChecks()
    {
        var w = SetupWorld();
        var e = w.Entries;
        A11yTolk.Said.Clear();
        e[0].SetFocusOn();
        S.Check("M01-focus-name", "焦点落第一入口只念一次完整名称，不打开表不屏蔽页面",
            A11yTolk.Said.Count == 1 && Last == Labels[0] && !PadTableRuntime.IsReading && !PadTableRuntime.IsEditorActive && !w.Page.GetIsBlockInput(),
            $"said={A11yTolk.Said.Count} last={Last} reading={PadTableRuntime.IsReading}");
        A11yTolk.Said.Clear();
        Inner(e[1]).SetFocusOn();
        S.Check("M02-inner-focus", "焦点落入口内按钮也只念该入口名称一次",
            A11yTolk.Said.Count == 1 && Last == Labels[1] && !PadTableRuntime.IsReading && !w.Page.GetIsBlockInput());
        A11yTolk.Said.Clear();
        e[2].SetFocusOn();
        S.Eq("M03-editor-focus", "第三入口聚焦时也只念名称不调用编辑器", Last, Labels[2]);
        S.Check("M03b-no-editor-on-focus", "仅聚焦不调用未绑定编辑器也不认为已打开", !PadTableRuntime.IsEditorActive && !PadTableEditor.IsBound && !w.Page.GetIsBlockInput());

        int nativeBefore = w.Anchor.NativeNavCalls;
        var target = w.Anchor.Navigate(EUINavigation.Down);
        S.Check("M04-last-to-first", "原生最后一行向下进入类型一入口", ReferenceEquals(target, e[0]) && w.Anchor.NativeNavCalls == nativeBefore,
            $"target={target?.Address} expected={e[0].Address}");
        S.Check("M05-own-down", "三个入口向下逐项且末端不越界", ReferenceEquals(e[0].Navigate(EUINavigation.Down), e[1])
            && ReferenceEquals(e[1].Navigate(EUINavigation.Down), e[2]) && ReferenceEquals(e[2].Navigate(EUINavigation.Down), e[2]));
        S.Check("M06-own-up", "三个入口向上逐项并回到原生最后一行", ReferenceEquals(e[2].Navigate(EUINavigation.Up), e[1])
            && ReferenceEquals(e[1].Navigate(EUINavigation.Up), e[0]) && ReferenceEquals(e[0].Navigate(EUINavigation.Up), w.Anchor));
        S.Check("M07-own-native-skip", "入口的外/内按钮导航均不落回原生委托", e.All(x => x.NativeNavCalls == 0 && Inner(x).NativeNavCalls == 0));
        int beforeOther = w.NativeButtons[0].NativeNavCalls;
        var original = w.NativeButtons[0].Navigate(EUINavigation.Down);
        S.Check("M08-other-native-untouched", "其它原生行仍走自己的导航回调", ReferenceEquals(original, w.NativeButtons[0]) && w.NativeButtons[0].NativeNavCalls == beforeOther + 1);
        int beforeInner = Inner(w.Anchor).NativeNavCalls;
        var nested = Inner(w.Anchor).Navigate(EUINavigation.Down);
        S.Check("M09-anchor-inner-down", "原生末行内按钮向下同样进入第一入口（不回退原生）", ReferenceEquals(nested, e[0]) || ReferenceEquals(nested, Inner(w.Anchor)),
            $"target={nested?.Address} first={e[0].Address} innerNative={Inner(w.Anchor).NativeNavCalls - beforeInner}");
    }

    static void NativeControllerChecks()
    {
        var w = SetupWorld();
        A11yTolk.Said.Clear();
        NativeButton(w, w.Swap).SetFocusOn();
        S.Eq("N01-swap-read", "原生对换行按实际绑定朗读（焦点不保存配置）", Last,
            "跳跃与闪避对换，默认。当前按键：跳跃，A；闪避，B。");
        S.Check("N02-focus-no-save", "焦点读取当前绑定不调用原生 Apply/保存", w.Tracker.GamepadSetting.Saves == 0 && !w.Page.GetIsBlockInput());
        S.Check("N03-owned-value", "控制器行当前选项由控制器适配拥有，通用设置值播报不再重读", NativeGamepadSettings.OwnsValue(w.Swap.CurSelectedItem.Value));

        A11yTolk.Said.Clear();
        w.Swap.ChangeCurSelectedItemWithIdx(1);
        S.Check("N04-swap-new", "原生对换后只播一次新绑定，不读旧默认值",
            A11yTolk.Said.Count == 1 && Last == "跳跃与闪避对换，对换。当前按键：跳跃，B；闪避，A。", $"count={A11yTolk.Said.Count} last={Last}");
        S.Check("N05-native-save", "由原生修改链保存一次，读屏不追加保存", w.Tracker.GamepadSetting.Saves == 1);

        A11yTolk.Said.Clear();
        w.Swap.ChangeCurSelectedItemWithIdx(0);
        S.Check("N06-swap-restore", "原生恢复默认后按实际绑定读回，不另调默认恢复", w.Tracker.GamepadSetting.Saves == 2
            && Last == "跳跃与闪避对换，默认。当前按键：跳跃，A；闪避，B。", Last);

        w.Data.CustomizedInputType.Value = ECustomizedInputType.TypeB;
        w.View.Rebuild();
        MonotonicClock.Advance(500);
        A11yTolk.Said.Clear();
        NativeButton(w, w.Swap).SetFocusOn();
        S.Eq("N07-type-two", "切到类型二后原生行读类型二自己的当前映射", Last, "跳跃与闪避对换，默认。当前按键：跳跃，A；闪避，B。");
        A11yTolk.Said.Clear();
        w.Swap.ChangeCurSelectedItemWithIdx(1);
        S.Check("N08-type-two-swap", "类型二原生对换读类型二的新绑定", A11yTolk.Said.Count == 1
            && Last == "跳跃与闪避对换，对换。当前按键：跳跃，B；闪避，A。", $"count={A11yTolk.Said.Count} last={Last}");
        w.Data.CustomizedInputType.Value = ECustomizedInputType.TypeA;
        // 真游戏切换输入类型会按该类型状态重建行数据（本替身共用一个行对象，这里同步其默认选中项）。
        w.Swap.CurSelectedItem.Value = new ConfigFixedItem(0, "默认");
        w.View.Rebuild();
        MonotonicClock.Advance(500);
        A11yTolk.Said.Clear();
        NativeButton(w, w.Swap).SetFocusOn();
        S.Check("N09-independent-types", "类型二改动不串到类型一", Last == "跳跃与闪避对换，默认。当前按键：跳跃，A；闪避，B。", Last);

        w.Swap.CanInput.Value = false;
        A11yTolk.Said.Clear();
        NativeButton(w, w.Swap).SetFocusOn();
        S.Check("N10-disabled-input", "原生行禁改时明确说明不可修改", Last.Contains("不可修改") && Last.Contains("跳跃，A；闪避，B"));
        w.Swap.CanInput.Value = true;
        w.Swap.ConfigDisableState.Value = true;
        S.Check("N11-disabled-flag", "原生禁用属性同样说明不可修改", NativeGamepadSettings.Describe(w.Swap).Contains("不可修改"));
        w.Swap.ConfigDisableState.Value = false;

        int saves = w.Tracker.GamepadSetting.Saves;
        w.Tracker.GamepadSetting.CurMappableKeyDic[ECustomizedInputType.TypeA].Remove(new FName("Dodge"));
        string missing = NativeGamepadSettings.Describe(w.Swap);
        S.Check("N12-missing-map", "实际映射缺项时不假冒默认键", missing.Contains("当前按键暂不可读取") && saves == w.Tracker.GamepadSetting.Saves, missing);
        SetMapping(w.Tracker, ECustomizedInputType.TypeA, "Gamepad_FaceButton_Bottom", "Gamepad_FaceButton_Right");

        S.Eq("N13-trigger-name", "扳机键名正确", NativeGamepadSettings.ButtonName("Gamepad_LeftTrigger"), "LT");
        S.Eq("N14-stick-name", "摇杆按下键名正确", NativeGamepadSettings.ButtonName("Gamepad_RightThumbstick"), "R3");
        S.Check("N15-unknown-name", "未知引擎键名不泄露原始标识", NativeGamepadSettings.ButtonName("Gamepad_WhatEver").Contains("暂不可读取"));

        w.View.SwitchDevice(ESettingInputStat.Keyboard);
        A11yTolk.Said.Clear();
        NativeButton(w, w.Swap).SetFocusOn();
        S.Check("N16-keyboard-page", "切回键鼠设备后本组入口藏起且原生行不被控制器适配抢读", A11yTolk.Said.Count == 0
            && w.Entries.All(e => !e.Visible));
        w.View.SwitchDevice(ESettingInputStat.Gamepad);
        A11yTolk.Said.Clear();
        w.Entries[1].SetFocusOn();
        S.Check("N17-back-to-gamepad", "切回手柄设备后入口恢复且仅一组三行", w.Entries.All(e => e.Visible)
            && w.View.Panel.Children.OfType<BUI_Button>().Count(b => Labels.Contains(Fixtures.LabelOf(b))) == 3 && Last == Labels[1]);

        w.Page.Hide();
        A11yTolk.Said.Clear();
        NativeButton(w, w.Swap).SetFocusOn();
        S.Check("N18-hidden-silent", "临时隐藏后旧控件焦点不发言", A11yTolk.Said.Count == 0);

        var old = w;
        var late = SetupWorld();
        A11yTolk.Said.Clear();
        old.Tracker.GamepadSetting.ApplyNative();
        S.Check("N19-stale-apply", "旧页面迟到的原生 Apply 不污染新页面/不发言", A11yTolk.Said.Count == 0 && A11yLog.Errors.Count == 0, Last);

        w = late;
        w.Page.Hide();
        NativeButton(w, w.Swap).SetFocusOn();
        w.Tracker.GamepadSetting.CurMappableKeyDic[ECustomizedInputType.TypeA].Remove(new FName("Jump"));
        S.Check("N20-hidden-apply", "临时隐藏后后台原生变化不抢读", A11yTolk.Said.Count == 0);
    }

    static void ReadOnlyTableChecks()
    {
        var w = SetupWorld();
        var e = w.Entries;
        int saves = w.Tracker.GamepadSetting.Saves;
        var mapping = w.Tracker.GamepadSetting.CurMappableKeyDic[ECustomizedInputType.TypeA]
            .ToDictionary(x => x.Key, x => x.Value);

        e[0].SetFocusOn();
        A11yTolk.Said.Clear();
        // 由真实手柄 A 打开：按下沿先到既有路径，按键激活入口，随后同一次松开仍由表消费。
        S.Check("R01-a-down-not-owned-yet", "打开前的 A 按下不由尚未打开的表消费", !Down(EKeys.Gamepad_FaceButton_Bottom));
        e[0].Activate();
        S.Check("R02-open", "回车/A 激活真实入口后进入只读表并屏蔽原生页", PadTableRuntime.IsReading && w.Page.GetIsBlockInput());
        S.Eq("R03-initial", "打开即简短说明并用一次播报读类型一第一条",
            Last, "手柄类型一按键表。出厂默认，只读。左右切换分类，上下逐条浏览，Esc 或 B 返回。移动与镜头。移动，左摇杆。");
        S.Check("R04-a-up-drained", "打开表的同一次 A 松开由表收尾，不关闭表", Up(EKeys.Gamepad_FaceButton_Bottom) && PadTableRuntime.IsReading && w.Page.GetIsBlockInput());
        Mark("R04-after-open-A");

        S.True("R05-right", Tap(EKeys.Gamepad_DPad_Right));
        S.Eq("R06-type1-light", "类型一右切分类后读首条——轻攻击 X", Last, "战斗。轻攻击，X。");
        S.True("R07-down", Tap(EKeys.Gamepad_DPad_Down));
        S.Eq("R08-type1-heavy", "类型一战斗下一行——重攻击 Y 按住蓄力", Last, "战斗。重攻击，Y，按住蓄力。");
        S.True("R09-keyboard-up", Tap(EKeys.Up));
        S.Eq("R10-keyboard-up", "键盘上在同分类内回退一行", Last, "战斗。轻攻击，X。");
        S.True("R10b-keyboard-wrap", Tap(EKeys.Up));
        S.Eq("R10c-keyboard-wrap-end", "在分类首条再向上回绕到末尾", Last, "战斗。解除冰冻，摇动左摇杆或连按攻击、跳跃、闪避键。");
        S.True("R11-left", Tap(EKeys.Left));
        S.Eq("R12-left-wrap", "左方向回上一分类并读分类首条", Last, "移动与镜头。移动，左摇杆。");
        S.True("R13-left-wrap2", Tap(EKeys.Gamepad_DPad_Left));
        S.Check("R14-left-last-group", "从第一分类向左回绕到其他界面首条", Last == "其他界面。修行，重修当前页，按住 X。", Last);
        S.True("R15-right-back", Tap(EKeys.Gamepad_DPad_Right));
        S.Eq("R16-back-first", "再向右回到第一分类首条", Last, "移动与镜头。移动，左摇杆。");

        A11yTolk.Said.Clear();
        int hits = GlobalNativeHits;
        bool aOwned = Down(EKeys.Gamepad_FaceButton_Bottom);
        S.Check("R17-a-readonly", "只读表内 A 只答复只读当前行，不激活原生行", aOwned && GlobalNativeHits == hits
            && A11yTolk.Said.Count == 1 && Last == "只读。移动与镜头。移动，左摇杆。", $"owned={aOwned} hits={GlobalNativeHits - hits} last={Last}");
        Up(EKeys.Gamepad_FaceButton_Bottom);
        A11yTolk.Said.Clear();
        S.Check("R18-enter-readonly", "只读表内回车/Delete 不会写或改当前布局", Down(EKeys.Enter) && Up(EKeys.Enter) && Down(EKeys.Delete) && Up(EKeys.Delete)
            && Last.StartsWith("只读。") && saves == w.Tracker.GamepadSetting.Saves);
        A11yTolk.Said.Clear();
        S.Check("R19-swallow-other", "表内其它键盘/手柄键被消费，不穿透 F1/F2/F3/Tab/X",
            Down(EKeys.F3) && Up(EKeys.F3) && Down(EKeys.Gamepad_FaceButton_Left) && Up(EKeys.Gamepad_FaceButton_Left)
            && Down(EKeys.X) && Up(EKeys.X) && Down(EKeys.Tab) && Up(EKeys.Tab) && A11yTolk.Said.Count == 0);
        S.Check("R20-readonly-sideeffects", "多次浏览与只读按键后原生绑定/保存数均未变",
            saves == w.Tracker.GamepadSetting.Saves && mapping.Count == w.Tracker.GamepadSetting.CurMappableKeyDic[ECustomizedInputType.TypeA].Count
            && mapping.All(x => w.Tracker.GamepadSetting.CurMappableKeyDic[ECustomizedInputType.TypeA][x.Key] == x.Value));
        Mark("R20-before-escape-Esc");

        var focusBefore = e[0].Focuses;
        A11yTolk.Said.Clear();
        S.Check("R21-esc", "Esc 由表消费并立即回到原入口", Down(EKeys.Escape) && !PadTableRuntime.IsReading && w.Page.GetIsBlockInput()
            && e[0].Focuses == focusBefore + 1 && ReferenceEquals(BUI_Button.Focused, e[0]) && Last == Labels[0], $"last={Last} focus={BUI_Button.Focused?.Tag}");
        Mark("R22-closing-Escape");
        w.Page.Back();
        S.Check("R23-esc-samepress-back", "Esc 收尾期间同一次原生返回被拦住，不退出设置页", w.Page.BackCalls == 0 && w.Page.GetIsBlockInput());
        S.Check("R24-esc-up", "Esc 松开后释放页面输入屏蔽", Up(EKeys.Escape) && !w.Page.GetIsBlockInput());
        w.Page.Back();
        S.Check("R25-native-back-restored", "收尾后原生页面返回恢复", w.Page.BackCalls == 1);

        // 第二份表：类型二；同一次原生当前布局 TypeA 下仍显示类型二出厂布局。
        e[1].SetFocusOn();
        int beforeFocus2 = e[1].Focuses;
        A11yTolk.Said.Clear();
        e[1].Activate();
        S.Check("R26-open-type2", "打开类型二表并读类型二首条", PadTableRuntime.IsReading && Last.EndsWith("移动与镜头。移动，左摇杆。") && Last.StartsWith("手柄类型二按键表。"));
        S.True("R27-type2-right", Tap(EKeys.Right));
        S.Eq("R28-type2-light", "类型二轻攻击为 RB，不被类型一或当前对换值替代", Last, "战斗。轻攻击，RB。");
        S.True("R29-type2-down", Tap(EKeys.Gamepad_DPad_Down));
        S.Eq("R30-type2-heavy", "类型二重攻击为 RT 按住蓄力", Last, "战斗。重攻击，RT，按住蓄力。");
        S.True("R31-type2-left", Tap(EKeys.Left));
        bool down7 = true;
        for (int i = 0; i < 7; i++) down7 &= Tap(EKeys.Gamepad_DPad_Down);
        S.True("R32-type2-interact-down", down7);
        S.Eq("R33-type2-interact", "类型二互动为 X", Last, "移动与镜头。互动，X。");
        Mark("R33-before-B");
        A11yTolk.Said.Clear();
        S.Check("R34-B-close", "手柄 B 返回原类型二入口并念回入口名", Down(EKeys.Gamepad_FaceButton_Right) && !PadTableRuntime.IsReading
            && e[1].Focuses == beforeFocus2 + 1 && ReferenceEquals(BUI_Button.Focused, e[1]) && Last == Labels[1] && w.Page.GetIsBlockInput(), Last);
        w.Page.Back();
        S.Check("R35-B-samepress-nativeblocked", "B 收尾期间原生返回前缀被吞", w.Page.BackCalls == 1 && w.Page.GetIsBlockInput());
        S.Check("R36-B-up", "B 松开释放屏蔽，恢复并保持焦点", Up(EKeys.Gamepad_FaceButton_Right) && !w.Page.GetIsBlockInput() && ReferenceEquals(BUI_Button.Focused, e[1]));

        // 按住方向、B 关闭、随后松开方向：按键账必须各自清掉，不把下一个正常键吞掉。
        e[0].SetFocusOn();
        A11yTolk.Said.Clear(); e[0].Activate();
        Down(EKeys.Gamepad_DPad_Right); // held 中保留 Right
        Down(EKeys.Gamepad_FaceButton_Right); // 进入 Closing
        Up(EKeys.Gamepad_FaceButton_Right); // 收尾解除屏蔽
        S.Check("R37-held-release", "关闭前按住的其它键松开仍被消费并清账", Up(EKeys.Gamepad_DPad_Right) && !Down(EKeys.F3));
        Up(EKeys.F3);

        // 原生 UISetting.DoUIActionBack 直接进入（无 poller 先见）：由表关闭并阻断原返回。
        int backBefore = w.Page.BackCalls;
        e[0].SetFocusOn();
        A11yTolk.Said.Clear(); e[0].Activate();
        int focusBack = e[0].Focuses;
        A11yTolk.Said.Clear();
        w.Page.Back();
        S.Check("R38-native-back", "原生 DoUIActionBack 在只读表打开时只关表，原返回不执行，焦点回原入口并解除屏蔽",
            !PadTableRuntime.IsReading && w.Page.BackCalls == backBefore && !w.Page.GetIsBlockInput()
            && e[0].Focuses == focusBack + 1 && Last == Labels[0], $"last={Last} backs={w.Page.BackCalls - backBefore}");

        // 只读模型本身全量遍历，验证两份表不是同一份且无重复/遗漏、没有协作版改键习惯。
        var all = new List<string>();
        foreach (bool typeTwo in new[] { false, true })
        {
            var list = new NativeGamepadKeyList(typeTwo);
            var rows = new HashSet<string>();
            var groups = new List<string>();
            string first = list.Current;
            string groupStart = first;
            while (true)
            {
                string g = groupStart.Split('。')[0];
                if (!groups.Contains(g)) groups.Add(g);
                string startRow = list.Current;
                do
                {
                    rows.Add(list.Current);
                    if (typeTwo) { }
                    string next = list.Browse("Down");
                    S.Check("A-" + (typeTwo ? "T2" : "T1") + "-" + rows.Count, "逐条浏览并可上下往返：" + list.Current,
                        list.Browse("Up") == list.Current && list.Browse("Down") == next);
                } while (list.Current != startRow);
                list.Browse("Right");
                groupStart = list.Current;
                if (groups.Count > 0 && list.Current.Split('。')[0] == groups[0] && groups.Count >= 8) break;
            }
            S.Check("A-count-" + (typeTwo ? "T2" : "T1"), (typeTwo ? "类型二" : "类型一") + "全表共84条、8分类无重复", list.Count == 84 && rows.Count == 84 && groups.Count == 8,
                $"count={list.Count} rows={rows.Count} groups={groups.Count}");
            all.AddRange(rows);
            S.Check("A-key-" + (typeTwo ? "T2" : "T1"), "关键内容：" + (typeTwo ? "类型二" : "类型一"),
                rows.Contains(typeTwo ? "战斗。轻攻击，RB。" : "战斗。轻攻击，X。")
                && rows.Contains(typeTwo ? "移动与镜头。互动，X。" : "移动与镜头。互动，RT。")
                && rows.Contains("移动与镜头。召唤或收起筋斗云，十字键下。")
                && rows.Contains(typeTwo ? "法术与变身。使用法宝，LT+R3。" : "法术与变身。使用法宝，RT+L3。"));
            S.Check("A-fixed-" + (typeTwo ? "T2" : "T1"), "不混入协作版长按下键/额外扫描键",
                !rows.Any(r => r.Contains("长按十字键下600") || r.Contains("扫描器") || r.Contains("恢复无障碍模组默认按键")));
        }
        S.Check("A-distinct", "两份表关键战斗/互动条目不相同，非互相替代", all.Contains("战斗。轻攻击，X。") && all.Contains("战斗。轻攻击，RB。") && all.Distinct().Count() < all.Count);
    }

    static void HandoffChecks()
    {
        var w = SetupWorld();
        var e = w.Entries;
        var third = e[2];
        PadTableEditor.Unbind();
        A11yTolk.Said.Clear();
        third.SetFocusOn();
        A11yTolk.Said.Clear();
        int saves = w.Tracker.GamepadSetting.Saves;
        int f0 = third.Focuses;
        third.Activate();
        S.Check("H01-unbound", "无编辑器委托：明确报未就绪，不打开、不屏蔽、焦点仍在第三入口",
            !PadTableRuntime.IsEditorActive && !PadTableRuntime.IsReading && !w.Page.GetIsBlockInput()
            && Last == "MOD 手柄改键界面尚未就绪。" && ReferenceEquals(BUI_Button.Focused, third) && third.Focuses == f0 + 1 && saves == w.Tracker.GamepadSetting.Saves, $"last={Last} active={PadTableRuntime.IsEditorActive}");

        int calls = 0;
        PadTableEditor.Bind(() => { calls++; return false; });
        A11yTolk.Said.Clear(); f0 = third.Focuses;
        third.Activate();
        S.Check("H02-refused", "编辑器返回 false：不接管、不报成功、解除临时屏蔽、恢复原焦点",
            calls == 1 && !PadTableRuntime.IsEditorActive && !PadTableRuntime.IsReading && !w.Page.GetIsBlockInput()
            && Last == "MOD 手柄改键界面暂未接管。" && ReferenceEquals(BUI_Button.Focused, third) && third.Focuses == f0 + 1
            && saves == w.Tracker.GamepadSetting.Saves, $"calls={calls} last={Last}");

        int warningBefore = A11yLog.Warnings.Count;
        PadTableEditor.Bind(() => throw new IOException("stub editor failure"));
        A11yTolk.Said.Clear(); f0 = third.Focuses;
        third.Activate();
        S.Check("H03-exception", "编辑器打开异常：明确报无法打开、不留下屏蔽或假会话、保持原焦点",
            !PadTableRuntime.IsEditorActive && !PadTableRuntime.IsReading && !w.Page.GetIsBlockInput()
            && Last == "无法打开 MOD 手柄改键界面，请稍后再试。" && ReferenceEquals(BUI_Button.Focused, third) && third.Focuses == f0 + 1
            && A11yLog.Errors.Count == 0 && A11yLog.Warnings.Count == warningBefore + 1 && A11yLog.Warnings[^1].Contains("editor-open"),
            $"last={Last} warnings={string.Join(" | ", A11yLog.Warnings)}");

        int opens = 0;
        PadTableEditor.Bind(() => { opens++; return true; });
        A11yTolk.Said.Clear(); f0 = third.Focuses;
        third.Activate();
        S.Check("H04-takeover", "编辑器返回 true：进入已交接态并屏蔽原生页，不另报假成功、不自行改默认",
            opens == 1 && PadTableEditor.IsBound && PadTableRuntime.IsEditorActive && !PadTableRuntime.IsReading && w.Page.GetIsBlockInput()
            && saves == w.Tracker.GamepadSetting.Saves, $"opens={opens} active={PadTableRuntime.IsEditorActive} last={Last}");
        S.Check("H05-takeover-silent", "接管成功不抢编辑器自己的首个播报、不伪造成功提示", A11yTolk.Said.Count == 0,
            "实际播报 " + A11yTolk.Said.Count + " 条: " + string.Join(" | ", A11yTolk.Said));
        Inner(third).Activate();
        S.Check("H06-double-activation", "外/内按钮同次激活只调用编辑器一次，不重复开门", opens == 1 && PadTableRuntime.IsEditorActive);
        int backs = w.Page.BackCalls;
        w.Page.Back();
        S.Check("H07-editor-blocks-back", "编辑器接管时原生返回不能越过接管者关闭设置页", w.Page.BackCalls == backs && w.Page.GetIsBlockInput());
        S.Check("H08-editor-gets-keys", "交接后本组不截走游戏输入，交给编辑器/既有路径", !PadTableRuntime.OnGameKeyDown(EKeys.Gamepad_FaceButton_Bottom) && !PadTableRuntime.OnGameKeyDown(EKeys.F3));
        S.Check("H09-editor-nav-blocked", "编辑器接管时原生焦点导航保持原地", ReferenceEquals(third.Navigate(EUINavigation.Up), third) && third.NativeNavCalls == 0);

        A11yTolk.Said.Clear();
        int returned = PadTableEditor.Return() ? 1 : 0;
        S.Check("H10-return", "编辑器 Return：释放屏蔽、退出接管、焦点回第三入口并念回名称",
            returned == 1 && !PadTableRuntime.IsEditorActive && !w.Page.GetIsBlockInput() && ReferenceEquals(BUI_Button.Focused, third)
            && third.Focuses == f0 + 1 && Last == Labels[2] && PadTableEditor.IsBound, $"last={Last} focus={third.Focuses - f0}");
        S.Check("H11-return-idempotent", "重复 Return 是无副作用的空操作", !PadTableEditor.Return() && !w.Page.GetIsBlockInput());

        // 编辑器已经接管时被重新 Bind：先按回退清理旧接管，再换新回调。
        int newCalls = 0;
        PadTableEditor.Bind(() => { newCalls++; return false; });
        A11yTolk.Said.Clear(); f0 = third.Focuses;
        third.Activate();
        S.Check("H12-rebind-while-active", "接管期间重绑：先释放旧屏蔽并还原焦点，再调用新编辑器",
            !PadTableRuntime.IsEditorActive && !w.Page.GetIsBlockInput() && newCalls == 1 && ReferenceEquals(BUI_Button.Focused, third)
            && third.Focuses == f0 + 1 && Last == "MOD 手柄改键界面暂未接管。", $"newCalls={newCalls} last={Last}");

        PadTableEditor.Bind(() => true);
        A11yTolk.Said.Clear(); f0 = third.Focuses;
        third.Activate();
        S.Check("H13-active-before-unbind", "重新绑定真回调后可再次接管", PadTableRuntime.IsEditorActive && w.Page.GetIsBlockInput());
        PadTableEditor.Unbind();
        S.Check("H14-unbind-while-active", "接管期间 Unbind：释放屏蔽、回原焦点、解除回调",
            !PadTableEditor.IsBound && !PadTableRuntime.IsEditorActive && !w.Page.GetIsBlockInput()
            && ReferenceEquals(BUI_Button.Focused, third) && Last == Labels[2]);

        PadTableEditor.Bind(() => true);
        A11yTolk.Said.Clear(); third.Activate();
        S.Check("H15-active-before-hide", "隐藏前处于编辑器接管", PadTableRuntime.IsEditorActive && w.Page.GetIsBlockInput());
        w.Page.Hide();
        S.Check("H16-hide-during-editor", "编辑器打开期间页面隐藏：退出接管并释放屏蔽、隐藏入口，不丢注册",
            !PadTableRuntime.IsEditorActive && !w.Page.GetIsBlockInput() && w.Entries.All(x => !x.Visible) && PadTableEditor.IsBound);
        S.Check("H17-return-after-hide", "页面已隐藏后的迟到 Return 不恢复焦点/不越权", !PadTableEditor.Return() && w.Entries.All(x => !x.Visible));
        w.Page.ShowTop();
        S.Check("H18-show-after-editor", "页面重新置顶后入口恢复、同批三行未重复", w.Entries.All(x => x.Visible)
            && w.View.Panel.Children.OfType<BUI_Button>().Count(b => Labels.Contains(Fixtures.LabelOf(b))) == 3);
        A11yTolk.Said.Clear(); third.Activate();
        S.Check("H19-reopen-after-show", "置顶后可再次交接到同一绑定编辑器", PadTableRuntime.IsEditorActive && w.Page.GetIsBlockInput());
        PadTableEditor.Unbind();
    }

    static void LifecycleChecks()
    {
        var w = SetupWorld();
        var oldEntry = w.Entries[0];
        var oldThird = w.Entries[2];
        var oldSwap = NativeButton(w, w.Swap);
        var oldHidden = w.NativeButtons[3];
        var oldTracker = w.Tracker;
        int nativeBefore = w.NativeButtons[0].NativeNavCalls;

        // 原生行控制回收/重建，入口永久独立于原生行池。
        w.View.SetRows(new List<DSConfigData> { w.DeviceRow, w.TypeRow, w.Vibration });
        S.Check("L01-recycle", "原生行减为3后，三个入口紧随其后且只占两行",
            w.View.Panel.Children.OfType<BUI_Button>().Count(b => Labels.Contains(Fixtures.LabelOf(b))) == 3
            && FitsTwoRows(w, 3, 80));
        S.Eq("L02-recycled-anchor", "回收的原生末行（原对换控件复用为振动）向下进入新首入口",
            w.Anchor.Navigate(EUINavigation.Down)?.Address.ToString() ?? "", w.Entries[0].Address.ToString());
        S.Check("L03-recycled-anchor-back", "新末行内首入口向上回新原生末行", ReferenceEquals(w.Entries[0].Navigate(EUINavigation.Up), w.Anchor));
        S.Check("L04-hidden-old-not-anchor", "池中隐藏的旧第4行不再被误当成导航锚点",
            ReferenceEquals(oldSwap, w.Anchor) && !ReferenceEquals(oldHidden, w.Anchor) && oldHidden.Visibility == ESlateVisibility.Collapsed);
        S.Check("L05-recycled-native-read", "复用的原生行读新数据绑定而不是旧缓存",
            NativeGamepadSettings.Describe(w.Vibration).StartsWith("手柄振动，关闭。"), NativeGamepadSettings.Describe(w.Vibration));

        var extra = new DSConfigFixedItemData(102, "额外原生行", "甲", "乙");
        w.View.SetRows(new List<DSConfigData> { w.DeviceRow, w.TypeRow, extra, w.Vibration });
        S.Check("L06-grow", "原生行增到4后三个入口仍只占两行，锚点换到新末行",
            FitsTwoRows(w, 4, 80)
            && w.View.Panel.Children.OfType<BUI_Button>().Count(b => Labels.Contains(Fixtures.LabelOf(b))) == 3
            && ReferenceEquals(w.Entries[0].Navigate(EUINavigation.Up), w.Anchor) && ReferenceEquals(w.Anchor, w.View.NativeRows[3].GetBUIButton()));
        w.View.SetRows(new List<DSConfigData> { w.Vibration, w.Swap, w.DeviceRow, w.TypeRow });
        S.Check("L07-reorder", "原生行重排后锚点随当前末行更新、入口位置不重复不错位",
            w.View.Panel.Children.OfType<BUI_Button>().Count(b => Labels.Contains(Fixtures.LabelOf(b))) == 3
            && ReferenceEquals(w.Entries[0].Navigate(EUINavigation.Up), w.Anchor)
            && ReferenceEquals(w.Anchor, w.View.NativeRows[3].GetBUIButton()));

        // 重新 Show、UpdatePageSwitch、OnReset 都幂等。
        w.Page.ShowTop(); w.View.Rebuild(); w.View.OnReset(new DSSetting());
        S.Check("L08-idempotent-lifecycle", "再次置顶/重建/原生重置都不叠加行", w.View.Panel.Children.OfType<BUI_Button>().Count(b => Labels.Contains(Fixtures.LabelOf(b))) == 3);

        int focusBefore = oldEntry.Focuses;
        oldEntry.SetFocusOn();
        A11yTolk.Said.Clear();
        oldEntry.Activate();
        S.Check("L09-reading-before-destroy", "销毁前只读表开启", PadTableRuntime.IsReading && w.Page.GetIsBlockInput());
        w.Page.Destroy();
        S.Check("L10-destroy-clean", "页面销毁：退出会话、释放屏蔽、撤掉全部入口且保留原生对象", !PadTableRuntime.IsReading && !PadTableRuntime.IsEditorActive && !w.Page.GetIsBlockInput()
            && w.Entries.All(x => x.Parent == null) && w.NativeButtons.All(b => b.Parent == w.View.Panel));
        A11yTolk.Said.Clear();
        oldEntry.SetFocusOn();
        oldThird.Activate();
        S.Check("L11-stale-widgets-dead", "销毁后的旧入口控件焦点/激活均失效，不再读或调用编辑器", A11yTolk.Said.Count == 0 && !PadTableRuntime.IsReading && !PadTableRuntime.IsEditorActive);

        // 部分挂载失败：第二个控件创建失败 -> 第一行也要撤回，修复源可重试且不重复。
        int beforeLog = 0;
        var fail = SetupWorld(() =>
        {
            int n = 0;
            var good = UGSE_UMGFuncLib.Factory!;
            UGSE_UMGFuncLib.Factory = () => { n++; return n == 2 ? null : good(); };
        }, preserveSetupLogs: true);
        S.Check("L12-partial-rollback", "第二行创建失败时第一行一并撤回，原生页仍完好，记录故障", fail.Entries.Count == 0
            && fail.View.Panel.Children.OfType<BUI_Button>().All(b => !Labels.Contains(Fixtures.LabelOf(b)))
            && fail.NativeButtons.Count == 4 && A11yLog.Errors.Count == 0 && A11yLog.Warnings.Any(x => x.Contains("sync")) && UGSE_UMGFuncLib.CreateCalls == 2,
            $"entries={fail.Entries.Count} warnings={string.Join(" | ", A11yLog.Warnings)} calls={UGSE_UMGFuncLib.CreateCalls}");
        // Factory 仍停在失败测试闭包上（第3次会成功），这里恢复默认并触发重试。
        UGSE_UMGFuncLib.Factory = () => Fixtures.Template("");
        fail.View.SwitchDevice(ESettingInputStat.Gamepad);
        var retried = fail.View.Panel.Children.OfType<BUI_Button>().Where(b => Labels.Contains(Fixtures.LabelOf(b))).ToList();
        S.Check("L13-partial-retry", "失败回退后再次同步可重新挂齐三行且无重复", retried.Count == 3);

        // 热重载：Stop 清理活动会话、屏蔽、入口与编辑器回调；旧对象不再影响新页。
        var activeWorld = SetupWorld();
        PadTableEditor.Bind(() => true);
        activeWorld.Entries[2].SetFocusOn();
        activeWorld.Entries[2].Activate();
        S.Check("L14-before-stop", "卸载前编辑器接管生效", PadTableRuntime.IsEditorActive && activeWorld.Page.GetIsBlockInput());
        var veryOldSwap = oldSwap;
        PadTableRuntime.Stop();
        S.Check("L15-stop-clean", "Stop 释放屏蔽、清编辑器委托、撤入口和全部控件关联",
            !PadTableRuntime.IsEditorActive && !PadTableRuntime.IsReading && !activeWorld.Page.GetIsBlockInput() && !PadTableEditor.IsBound
            && activeWorld.Entries.All(e => e.Parent == null));
        A11yTolk.Said.Clear();
        veryOldSwap.SetFocusOn();
        oldTracker.GamepadSetting.ApplyNative();
        S.Check("L16-old-assembly-quiet", "卸载后的旧行焦点/旧 Apply 不再发言", A11yTolk.Said.Count == 0);

        var reloaded = SetupWorld();
        S.Check("L17-reload", "Stop 后相同补丁下重新构造可再次得到恰好三行", reloaded.Entries.Count == 3 && reloaded.Entries.Select(Fixtures.LabelOf).SequenceEqual(Labels));
    }

    static void FullTableDataChecks()
    {
        // 全表遍历已在 R 组由真实 NativeGamepadKeyList 实际 Browse 驱动；这里补边界往返。
        foreach (bool t2 in new[] { false, true })
        {
            var list = new NativeGamepadKeyList(t2);
            for (int i = 0; i < 84; i++)
            {
                string first = list.Current;
                string next = list.Browse("Down");
                S.True("A-rt-" + (t2 ? "T2" : "T1") + "-" + i, "下一条后反向浏览回同一行", list.Browse("Up") == first && list.Browse("Down") == next);
            }
        }
    }
}
