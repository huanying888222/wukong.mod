using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using GSE.GSUI;
using UnrealEngine.InputCore;
using UnrealEngine.UMG;

namespace ControllerTableCheck;

/// <summary>
/// 修前对照：链接未修改的基线 BUI_Button.cs（H_FocusEnter），其余只提供外部引擎空桩。
/// 输入脚本与修后 ControllerTableCheck 的 RunReplayScript 相同：原生末行聚焦 → 下方向 → 确认。
/// 修前不存在本组三行入口/只读表，故只记录实际基线焦点链的输出、控件次数与原生激活。
/// </summary>
internal static class BeforeProbe
{
    static readonly string[] Labels = { "手柄类型一按键表", "手柄类型二按键表", "WK Access 手柄按键表" };

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        string? reportDir = null;
        for (int i = 0; i < args.Length; i++) if (args[i] == "--report-dir") reportDir = args[++i];
        reportDir = Path.GetFullPath(reportDir ?? Path.Combine(AppContext.BaseDirectory, "before-baseline"));
        Directory.CreateDirectory(reportDir);
        var trace = new List<string>();
        var result = new Dictionary<string, object?>();
        try
        {
            Fixtures.ResetStatics();
            var post = typeof(WkAccess.A11yMod.Patches.H_FocusEnter).GetMethod("Postfix", BindingFlags.Static | BindingFlags.NonPublic)
                ?? throw new MissingMethodException("基线 H_FocusEnter.Postfix");
            int focusHookCalls = 0;
            BUI_Button.FocusHook = button =>
            {
                focusHookCalls++;
                post.Invoke(null, new object[] { button });
                return true;
            };
            var tracker = new FInputSettingTracker();
            var data = new DSSettingInput { SettingConfigCount = 100 };
            var device = new DSConfigFixedItemData(1, "手柄类型", "Xbox", "PS5");
            var type = new DSConfigFixedItemData(100, "自定义输入类型", "类型一", "类型二");
            var swap = new DSConfigFixedItemData(101, "跳跃与闪避对换", "默认", "对换");
            var vibration = new DSConfigFixedItemData(50, "手柄振动", "关闭", "开启");
            data.KeyConfigDataList.Value = new List<DSConfigData> { device, type, swap, vibration };
            VISettingInput.NextData = data;
            VISettingInput.NextTracker = tracker;
            var page = new UISetting();
            var view = page.Input!;
            var native = view.NativeRows.Select(r => r.GetBUIButton()).ToList();
            var anchor = native[^1];
            // 原游戏通用提取链会读到界面文字“手柄振动，关闭。”；给原生末行替身设置同样的显示文字供真实 H_FocusEnter 提取。
            Inner(anchor).Children["TxtName"] = new UTextBlock { Text = "手柄振动，关闭。" };
            var entries = view.Panel.Children.OfType<BUI_Button>().Count(b => Labels.Contains(Fixtures.LabelOf(b)));
            A11yTolk.Said.Clear(); A11yLog.Infos.Clear(); A11yLog.Warnings.Clear(); A11yLog.Errors.Clear(); Probe.Clear();

            trace.Add($"setup: nativeRows={view.NativeRows.Count}; newEntryRows={entries}");
            anchor.SetFocusOn();
            trace.Add($"focusLastNative: said={A11yTolk.Said.Count}; text={string.Join(" | ", A11yTolk.Said)}");
            A11yTolk.Said.Clear();
            var beforeDown = BUI_Button.Focused!;
            var target = beforeDown.Navigate(UnrealEngine.SlateCore.EUINavigation.Down);
            if (!ReferenceEquals(target, beforeDown)) (target as BUI_Button)?.SetFocusOn();
            string focusKind = ReferenceEquals(BUI_Button.Focused, beforeDown) ? "nativeLast" : "newEntry";
            trace.Add($"afterDown: focus={focusKind}; reading=false; said={A11yTolk.Said.Count}; text={string.Join(" | ", A11yTolk.Said)}");
            A11yTolk.Said.Clear();
            int activationsBefore = anchor.Activations;
            BUI_Button.Focused!.Activate();
            trace.Add($"afterEnter: reading=false; pageBlocked={page.GetIsBlockInput()}; nativeLastActivationsDelta={anchor.Activations - activationsBefore}; said={A11yTolk.Said.Count}; text={string.Join(" | ", A11yTolk.Said)}");
            trace.Add($"sideEffects: trackerSaves={tracker.GamepadSetting.Saves}");

            result["mode"] = "before-baseline";
            result["timestamp"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            result["baselineSnapshotSha256"] = Sha(Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory, "..", "..", "..", "..", "BaselineSnapshot", "BUI_Button.cs")));
            result["newEntryRows"] = entries;
            result["focusHookCalls"] = focusHookCalls;
            result["nativeNavigationCalls"] = anchor.NativeNavCalls;
            result["nativeLastActivations"] = anchor.Activations;
            result["trackerSaves"] = tracker.GamepadSetting.Saves;
            result["pageBlocked"] = page.GetIsBlockInput();
            result["script"] = trace;
            result["errors"] = A11yLog.Errors;
            result["warnings"] = A11yLog.Warnings;
            result["passed"] = 1;
            result["failed"] = 0;
        }
        catch (Exception ex)
        {
            result["mode"] = "before-baseline";
            result["error"] = ex.GetType().Name + ": " + ex.Message;
            result["script"] = trace;
            result["passed"] = 0;
            result["failed"] = 1;
        }
        File.WriteAllText(Path.Combine(reportDir, "BeforeProbe.json"),
            JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }),
            new UTF8Encoding(false));
        foreach (var line in trace) Console.WriteLine(line);
        if (result.ContainsKey("error")) Console.WriteLine("ERROR " + result["error"]);
        Console.WriteLine($"SUMMARY group=BeforeProbe passed={result["passed"]} failed={result["failed"]} report={reportDir}");
        return (int)result["failed"]! == 0 ? 0 : 3;
    }

    static BUI_Button Inner(BUI_Button root) => (BUI_Button)root.Children["BI_Btn"];

    static string Sha(string path)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
    }
}
