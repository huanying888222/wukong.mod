using UnrealEngine.InputCore;
using UnrealEngine.UMG;
using UnrealEngine.SlateCore;
using WkAccess.A11y;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Patches;
using B1UI.GSUI;
using GSE.GSUI;
using b1;
using b1.UI.Comm;
using BtlB1;

namespace BindingEditorCheck;

internal static partial class Program
{
    sealed class KeyboardWorld
    {
        public UISetting Page = null!;
        public UPanelWidget Panel = null!;
        public BUI_Button Template = null!;
        public VISettingKeyboard Keyboard = null!;
        public BUI_Button Added = null!;
    }
    static KeyboardWorld NewKeyboardWorld()
    {
        Fixtures.ResetStatics();
        UISetting.AutoCreateInput = false;
        var w = new KeyboardWorld();
        w.Page = new UISetting();
        w.Panel = new UPanelWidget();
        w.Template = Fixtures.Template("自定义按键");
        w.Panel.AddChild(w.Template);
        w.Keyboard = new VISettingKeyboard(w.Template, w.Page);
        BUI_Button.FocusHook = b => NativeGamepadSettings.OnFocus(b) || PadTableRuntime.OnFocus(b) || BindingEditorHost.OnFocus(b);
        w.Added = w.Panel.Children.OfType<BUI_Button>().FirstOrDefault(b => b != w.Template && Fixtures.LabelOf(b) == "WK Access")!;
        return w;
    }

    static void CloseHostEditorByEscape(long now)
    {
        BindingEditorHost.HandleKey(EKeys.Escape, true, false, false, false, now);
        BindingEditorHost.HandleKey(EKeys.Escape, false, false, false, false, now + 10);
    }
    static void StartHostCapture(long now)
    {
        BindingEditorHost.HandleKey(EKeys.Enter, true, false, false, false, now);
        BindingEditorHost.HandleKey(EKeys.Enter, false, false, false, false, now + 10);
    }
    /// <summary>真实 FInputSettingTracker 读取、保存成功后才提醒、锁定/异常未知不虚报。</summary>
    static void NativeHintChecks(KeyboardWorld w)
    {
        var tracker = w.Keyboard.InputSettingTracker;
        var jumpId = new FName("Jump"); var jump = new FCustomizedKeyConfig { ActionName = "Jump", UIWordID = 1, UnlockCondition = ECustomizedKeyUnlockCondition.AlwaysShow };
        tracker.MappableCustomizedKeyConfigs[jumpId] = jump;
        tracker.KeyboardSetting.Bound[jumpId] = EKeys.O;
        StartHostCapture(1100); ClearSaid(); BindingEditorHost.HandleKey(EKeys.O, true, false, false, false, 1120);
        var said = A11yTolk.Said.ToArray(); var interrupts = A11yTolk.Interrupts.ToArray();
        Check("N01-native-hint", "MOD 真正保存成功后追加原生同键可能同时触发的提醒", said.Length == 2 && said[0] == "扫描交互物，O键" && said[1] == "此键同时用于游戏的跳跃，可能同时触发。可在自定义按键中调整。", string.Join(" | ", said));
        Check("N02-hint-after-success", "提醒不打断也不冒充成功：核心成功在前，提醒以非打断追加", interrupts.Length == 2 && interrupts[0] && !interrupts[1], string.Join(",", interrupts));
        Check("N03-native-untouched", "提醒只读真实跟踪器，不改原生绑定", tracker.KeyboardSetting.Bound[jumpId].Equals(EKeys.O) && tracker.MappableCustomizedKeyConfigs.Count == 1);
        BindingEditorHost.HandleKey(EKeys.O, false, false, false, false, 1130);
        CloseHostEditorByEscape(1140); w.Added.Activate(); True("N04-reopen1", "提醒后关闭并恢复入口可再次打开", BindingEditor.IsOpen);
        // 同键原生项尚未解锁 → 不算占用，保持安静，不误报“无冲突”。
        var cloud = new FName("Cloud"); var locked = new FCustomizedKeyConfig { ActionName = "Cloud", UIWordID = 1, UnlockCondition = ECustomizedKeyUnlockCondition.Cloud };
        tracker.MappableCustomizedKeyConfigs[cloud] = locked; tracker.KeyboardSetting.Bound[cloud] = EKeys.J; tracker.KeyboardSetting.Locked.Add(ECustomizedKeyUnlockCondition.Cloud);
        StartHostCapture(1200); ClearSaid(); BindingEditorHost.HandleKey(EKeys.J, true, false, false, false, 1220);
        Eq("N05-locked-no-hint", "未解锁原生项不提示为占用，也不额外播报无冲突", string.Join("|", A11yTolk.Said), "扫描交互物，J键");
        BindingEditorHost.HandleKey(EKeys.J, false, false, false, false, 1230);
        CloseHostEditorByEscape(1240); w.Added.Activate();
        // 读取抛异常 → 未知，不报无冲突。
        tracker.KeyboardSetting.ThrowRead = true; StartHostCapture(1300); ClearSaid(); BindingEditorHost.HandleKey(EKeys.K, true, false, false, false, 1320);
        Check("N06-unknown-silent", "原生追踪器读失败时保持沉默，不谎称无冲突", A11yTolk.Said.Count == 1 && Last == "扫描交互物，K键" && !Last.Contains("无冲突"), string.Join(" | ", A11yTolk.Said));
        BindingEditorHost.HandleKey(EKeys.K, false, false, false, false, 1330); tracker.KeyboardSetting.ThrowRead = false;
        // 留在仍打开的键盘表，供后续生命周期步骤继续。
    }

    static void LifecycleChecks()
    {
        ResetCore();
        var w = NewKeyboardWorld();
        True("H01-entry-created", "原生键盘页构造后新增独立 WK Access 入口", w.Added != null && BindingEditorHost.HostedEntryCount == 1 && w.Panel.Children.Count == 2);
        var oldInner = (BUI_Button)w.Template.Children["BI_Btn"];
        var oldText = (UTextBlock)oldInner.Children["TxtName"];
        var newInner = w.Added == null ? null : (BUI_Button)w.Added.Children["BI_Btn"];
        var newText = newInner == null ? null : (UTextBlock)newInner.Children["TxtName"];
        Check("H02-independent-controls", "新按钮、内层按钮和文本地址均独立于模板和原主按钮",
            w.Added != null && new[] { w.Added.Address, newInner!.Address, newText!.Address, w.Template.Address, oldInner.Address, oldText.Address }.Distinct().Count() == 6 && w.Added.NavigationInitialized && newInner!.NavigationInitialized && newText!.Text == "WK Access" && oldText.Text == "自定义按键");
        True("H03-no-template-remove", "新控件没有移走或改写原生模板", ReferenceEquals(w.Template.Parent, w.Panel) && !w.Template.Removed && oldInner.Children.ContainsKey("TxtName") && oldInner.Children["TxtName"] == oldText);
        var downTarget = w.Keyboard.MainBtn.Navigate(EUINavigation.Down);
        Check("H04-native-down-to-entry", "原生自定义按键向下进入 WK Access", ReferenceEquals(downTarget, w.Added));
        Check("H04b-outer", "游戏实际聚焦的外层按钮向下也能进入 WK Access",
            ReferenceEquals(w.Template.Navigate(EUINavigation.Down), w.Added));
        Check("H04b-return", "从外层原生按钮进入，向上回到同一个可聚焦控件",
            ReferenceEquals(w.Added!.Navigate(EUINavigation.Up), w.Template));
        Check("H04c-layout", "复制位置后新按钮单独向下排，原按钮不动",
            w.Added!.Translation.Y == 80 && w.Template.Translation.Y == 0);
        ClearSaid(); w.Added!.SetFocusOn();
        Eq("H05-focus-name-only", "焦点落在新入口时只念名称", string.Join("|", A11yTolk.Said), "WK Access");
        ClearSaid(); w.Keyboard.MainBtn.SetFocusOn();
        Check("H06-original-focus", "原生按钮的内外层焦点只念一次，接管后不再重复提取",
            BindingEditorHost.OnFocus(w.Template) && A11yTolk.Said.SequenceEqual(new[] { "自定义按键" }));
        ClearSaid();
        for (int round = 0; round < 3; round++)
        {
            w.Added.SetFocusOn();
            newInner!.SetFocusOn();
            w.Template.SetFocusOn();
            w.Keyboard.MainBtn.SetFocusOn();
        }
        Eq("H06b-roundtrip", "连续三次往返，每次回到原生行均重新朗读且不重复",
            string.Join("|", A11yTolk.Said), "WK Access|自定义按键|WK Access|自定义按键|WK Access|自定义按键");
        ClearSaid();
        w.Added.SetFocusOn();
        oldText.Text = "";
        w.Keyboard.MainBtn.SetFocusOn();
        Eq("H06c-empty-label", "原生文本为空时也能识别按钮", Last, "自定义键位设置");
        oldText.Text = "自定义按键";
        Check("H06d-foreign", "其他同名按钮仍由原生焦点处理", !BindingEditorHost.OnFocus(Fixtures.Template("自定义按键")));
        ClearSaid(); var upTarget = w.Added.Navigate(EUINavigation.Up); Check("H07-entry-up-returns", "新入口向上回原自定义按键", ReferenceEquals(upTarget, w.Keyboard.MainBtn));
        var stay = w.Added.Navigate(EUINavigation.Down); True("H08-entry-down-stays", "新入口已是最下，向下原地不离开", ReferenceEquals(stay, w.Added));
        w.Keyboard.MainBtn.Activate(); Check("H09-native-activation", "原生自定义按键仍由游戏原流程激活，不改锁与清空", w.Keyboard.NativeActivations == 1 && !BindingEditor.IsOpen);
        ClearSaid(); w.Added.SetFocusOn(); ClearSaid(); w.Added.Activate();
        Check("H10-open-keyboard", "回车/激活新入口打开同一 BindingEditor 键鼠表并屏蔽原页", BindingEditor.IsOpen && BindingEditor.CurrentDevice == BindingDevice.Keyboard && BindingEditorHost.KeyboardHostOpen && w.Page.GetIsBlockInput() && Last.Contains("WK Access 键盘按键表"));
        Check("H10b-caption", "独立入口同步显示列表当前行，原生按钮文字不变",
            Fixtures.LabelOf(w.Added).Contains(BindingEditor.DescribeCurrent()) && oldText.Text == "自定义按键");
        NativeHintChecks(w);
        ClearSaid(); True("H11-host-route", "宿主转交真实原始键到编辑器", BindingEditorHost.HandleKey(EKeys.Down, true, false, false, false, 1000) && BindingEditor.Index == 1);
        Check("H11b-caption", "浏览下一行也更新显示", Fixtures.LabelOf(w.Added).Contains(BindingEditor.DescribeCurrent()));
        True("H12-host-up", "宿主转交松开并独占", BindingEditorHost.HandleKey(EKeys.Down, false, false, false, false, 1010));
        int backs = w.Page.BackCalls; ClearSaid(); True("H13-raw-back", "原始 Esc 一层返回并关闭键盘表", BindingEditorHost.HandleKey(EKeys.Escape, true, false, false, false, 1000) && !BindingEditor.IsOpen);
        Check("H14-raw-back-clean", "关闭后释放屏幕屏蔽并恢复入口焦点", !w.Page.GetIsBlockInput() && !BindingEditorHost.KeyboardHostOpen && ReferenceEquals(BUI_Button.Focused, w.Added) && Last == "WK Access", Last);
        Check("H14b-caption", "关闭列表还原入口文字", Fixtures.LabelOf(w.Added) == "WK Access");
        True("H15-late-up-swallow", "触发关闭的 Esc 松开被吞掉", BindingEditorHost.HandleKey(EKeys.Escape, false, false, false, false, 1010));
        w.Page.Back();
        Check("H16-native-back-duplicate", "原始返回后同次原生返回只退一层，不再退出父页", w.Page.BackCalls == backs);
        MonotonicClock.Now += 300; w.Page.Back();
        Check("H17-back-restored", "消抖窗口过后原生返回恢复", w.Page.BackCalls == backs + 1);
        MonotonicClock.Now = 2000; ClearSaid(); w.Added.Activate();
        int b1 = w.Page.BackCalls; w.Page.Back();
        Check("H18-native-first", "原生返回先到：只关闭本表一次", !BindingEditor.IsOpen && w.Page.BackCalls == b1 && !w.Page.GetIsBlockInput() && ReferenceEquals(BUI_Button.Focused, w.Added), Last);
        True("H19-late-down-swallow", "原生返回后迟到的原始 Esc 按下被消抖吞掉", BindingEditorHost.HandleKey(EKeys.Escape, true, false, false, false, 2001));
        True("H20-late-downup", "迟到松开同样被吞", BindingEditorHost.HandleKey(EKeys.Escape, false, false, false, false, 2002));
        Check("H21-still-one-layer", "原生返回和原始键同时到达没有关闭父页", w.Page.BackCalls == b1 && !BindingEditor.IsOpen);
        ClearSaid(); w.Added.Activate(); BindingEditorHost.HandleKey(EKeys.Enter, true, false, false, false, 2100);
        True("H22-capture-before-native", "准备：键盘表已开始录入", BindingEditor.Capturing);
        w.Page.Back();
        Check("H23-native-cancels-capture", "原生返回先到：取消录入则保留列表，不触发第二次返回", Last == "已取消修改" && BindingEditor.IsOpen && !BindingEditor.Capturing && w.Page.BackCalls == b1 && w.Page.GetIsBlockInput(), Last);
        True("H24-capture-late-raw", "取消录入后的迟到原始 Esc 不误关列表", BindingEditorHost.HandleKey(EKeys.Escape, true, false, false, false, 2001));
        BindingEditorHost.HandleKey(EKeys.Escape, false, false, false, false, 2002);
        True("H25-still-open", "列表仍在录入取消后保持", BindingEditor.IsOpen);
        ClearSaid(); BindingEditorHost.HandleKey(EKeys.Escape, true, false, false, false, 2400);
        Check("H26-close-after-cancel", "下一次真正按下 Esc 才一级返回", !BindingEditor.IsOpen && w.Page.BackCalls == b1);
        BindingEditorHost.HandleKey(EKeys.Escape, false, false, false, false, 2410);
        MonotonicClock.Now = 3000; ClearSaid(); w.Added.Activate(); BindingEditorHost.HandleKey(EKeys.Enter, true, false, false, false, 3000);
        BindingEditorHost.HandleKey(EKeys.Escape, true, false, false, false, 3000);
        Check("H27-raw-cancels", "原始 Esc 在录入中只取消录入", BindingEditor.IsOpen && !BindingEditor.Capturing && Last.Contains("已取消修改"), Last);
        w.Page.Back();
        Check("H28-raw-then-native", "原始 Esc 取消后同次原生返回不关闭列表", BindingEditor.IsOpen && w.Page.BackCalls == b1);
        BindingEditorHost.HandleKey(EKeys.Escape, false, false, false, false, 3010);
        MonotonicClock.Now += 300; w.Page.Back();
        Check("H29-next-native-closes", "消抖后下一次原生返回只关闭列表这一层", !BindingEditor.IsOpen && w.Page.BackCalls == b1, $"open={BindingEditor.IsOpen} backs={w.Page.BackCalls} expected={b1} now={MonotonicClock.Now}");
        MonotonicClock.Now += 300; w.Page.Back();
        Check("H29b-native-next", "列表已关后的下一次原生返回才回父页", w.Page.BackCalls == b1 + 1);
        MonotonicClock.Now = 5000; ClearSaid(); w.Added.Activate(); BindingEditorHost.HandleKey(EKeys.Enter, true, false, false, false, 5000);
        int commits = Store.Commits; w.Page.Hide();
        Check("H30-hide", "页面隐藏：取消录入、关闭本表、释放屏蔽", !BindingEditor.IsOpen && !BindingEditor.Capturing && !w.Page.GetIsBlockInput() && BindingEditorHost.Armed);
        bool leak = BindingEditorHost.HandleKey(EKeys.Enter, true, false, false, false, 5001); BindingEditorHost.HandleKey(EKeys.Enter, false, false, false, false, 5002);
        Check("H31-hidden-no-edit", "隐藏后迟到原始键不能再改键", !leak && Store.Commits == commits && !BindingEditor.IsOpen);
        w.Page.Destroy();
        Check("H32-destroy-clean", "页面销毁：只撤本组新控件和入口映射，原模板仍在容器中", w.Added!.Removed && w.Added.Parent == null && !w.Template.Removed && ReferenceEquals(w.Template.Parent, w.Panel) && BindingEditorHost.HostedEntryCount == 0 && !w.Page.GetIsBlockInput());
        Fixtures.ResetStatics(); UISetting.AutoCreateInput = false; var p2 = new UISetting(); var panel2 = new UPanelWidget(); var template2 = Fixtures.Template("自定义按键"); panel2.AddChild(template2);
        var oldInner2 = (BUI_Button)template2.Children["BI_Btn"]; var oldText2 = (UTextBlock)oldInner2.Children["TxtName"];
        UGSE_UMGFuncLib.Factory = () => template2;
        var k2 = new VISettingKeyboard(template2, p2);
        Check("H33-create-failure", "共享控件时拒绝创建：原控件未移除/未改名，入口数为0", panel2.Children.Count == 1 && !template2.Removed && ReferenceEquals(template2.Parent, panel2) && oldText2.Text == "自定义按键" && !oldInner2.Removed && BindingEditorHost.HostedEntryCount == 0);
        Check("H34-failure-hook-alive", "单个入口创建失败不撤其他组/本组已有钩子", BindingEditorPatch.Mounted && PadTablePatch.Mounted && BindingEditorHost.Armed);
        Fixtures.ResetStatics();
        ResetCore(); var pad = SetupPadWorld();
        Check("P01-three-entries", "控制器页仍只有第五批原有三行，无重复Harmony入口", pad.Entries.Count == 3);
        var keyboard = pad.View.KeyboardPanel.Children.OfType<BUI_Button>().Single(b => Fixtures.LabelOf(b) == "WK Access");
        var original = (BUI_Button)pad.View.Keyboard.BIKeyboradEnter;
        Check("P01a-detached", "固定行模板从未挂载，手柄仍能通过真实末行进入，键鼠按钮已隐藏",
            pad.View.Template.Parent == null && !keyboard.Visible &&
            ReferenceEquals(pad.View.NativeRows[^1].GetBUIButton().Navigate(EUINavigation.Down), pad.Entries[0]));
        pad.View.SwitchDevice(ESettingInputStat.Keyboard);
        Check("P01b-keyboard", "切到键盘页，原生焦点向下可达独立按钮，三项手柄入口隐藏",
            keyboard.Visible && ReferenceEquals(original.Navigate(EUINavigation.Down), keyboard) && pad.Entries.All(b => !b.Visible));
        keyboard.Activate();
        Check("P01c-open", "同一设置页打开键盘表", BindingEditor.IsOpen && BindingEditor.CurrentDevice == BindingDevice.Keyboard);
        pad.View.SwitchDevice(ESettingInputStat.Gamepad);
        Check("P01d-switch", "切手柄页时退出键盘编辑，释放原页面，恢复三项手柄入口",
            !BindingEditor.IsOpen && !pad.Page.GetIsBlockInput() && !keyboard.Visible && pad.Entries.All(b => b.Visible));
        var third = pad.Entries[2];
        third.Activate();
        pad.View.SwitchDevice(ESettingInputStat.Keyboard);
        Check("P01e-switch", "切键鼠时退出手柄编辑，隐藏入口不可继续操作",
            !BindingEditor.IsOpen && !PadTableRuntime.IsEditorActive && !pad.Page.GetIsBlockInput() && !third.Visible);
        pad.View.SwitchDevice(ESettingInputStat.Gamepad);
        third.SetFocusOn(); ClearSaid(); third.Activate();
        Check("P02-pad-host-open", "第三项经 PadTableEditor.Bind 打开真实 BindingEditor 手柄表", PadTableRuntime.IsEditorActive && BindingEditor.IsOpen && BindingEditor.CurrentDevice == BindingDevice.Gamepad && pad.Page.GetIsBlockInput() && Last.Contains("WK Access 手柄按键表"), $"editor={PadTableRuntime.IsEditorActive} open={BindingEditor.IsOpen} last={Last}");
        ClearSaid(); BindingEditorHost.HandleKey(EKeys.Gamepad_DPad_Down, true, false, false, false, 1000); BindingEditorHost.HandleKey(EKeys.Gamepad_DPad_Down, false, false, false, false, 1010);
        Check("P02b-caption", "第三项显示手柄表当前操作", Fixtures.LabelOf(third).Contains(BindingEditor.DescribeCurrent()));
        Check("P03-pad-route", "控制器打开后原始手柄方向也转给真实编辑器", BindingEditor.Index == 1);
        MonotonicClock.Now = 1000; int pb = pad.Page.BackCalls; ClearSaid();
        BindingEditorHost.HandleKey(EKeys.Gamepad_FaceButton_Right, true, false, false, false, 1000);
        Check("P04b-caption", "B 返回时恢复手柄按键表名称", Fixtures.LabelOf(third) == PadLabels[2]);
        Check("P04-return-once", "单独 B 返回：关闭编辑器、释放接管、焦点回第三项", !BindingEditor.IsOpen && !PadTableRuntime.IsEditorActive && !pad.Page.GetIsBlockInput() && ReferenceEquals(BUI_Button.Focused, third), $"editor={PadTableRuntime.IsEditorActive} open={BindingEditor.IsOpen} focus={BUI_Button.Focused?.Tag} last={Last}");
        pad.Page.Back();
        Check("P05-pad-no-double", "同次 B 触发的原生返回不再穿到设置页", pad.Page.BackCalls == pb && !BindingEditor.IsOpen);
        BindingEditorHost.HandleKey(EKeys.Gamepad_FaceButton_Right, false, false, false, false, 1010);
        MonotonicClock.Now += 300; pad.Page.Back();
        Check("P06-pad-back-restored", "窗口过后原控制器页正常返回", pad.Page.BackCalls == pb + 1);
        third.Activate(); Check("P07-pad-reopen", "回第三项可再次打开同一编辑器", PadTableRuntime.IsEditorActive && BindingEditor.IsOpen && BindingEditor.CurrentDevice == BindingDevice.Gamepad);
        BindingEditorHost.GamepadDisconnected();
        Check("P07b-disconnect", "手柄断开取消当前手柄表并归还控制器宿主，屏闭与焦点恢复", !BindingEditor.IsOpen && !PadTableRuntime.IsEditorActive && !pad.Page.GetIsBlockInput() && ReferenceEquals(BUI_Button.Focused, third));
        third.Activate(); BindingEditorHost.GamepadDisconnected(); // 重新打开进入隐藏路径的同一活动态
        third.Activate();
        pad.Page.Hide();
        Check("P08-pad-hide", "控制器页隐藏也清理本组编辑器、解除所有临时屏蔽", !BindingEditor.IsOpen && !PadTableRuntime.IsEditorActive && !pad.Page.GetIsBlockInput());
        pad.Page.ShowTop(); pad.Entries[2].Activate(); pad.Page.Destroy();
        Check("P09-pad-destroy", "控制器页销毁清理编辑器并保留原三行钩子可再挂", !BindingEditor.IsOpen && !PadTableRuntime.IsEditorActive && !pad.Page.GetIsBlockInput());
        PadTableRuntime.Stop(); Fixtures.ResetStatics();
        Events.Add("lifecycle-end");
    }

    /// <summary>修前只运行原底稿的实际键盘页（本组新增源尚未挂任何钩子）；同一输入脚本对照修后。</summary>
    static void BeforeChecks()
    {
        var w = NewKeyboardWorld();
        Events.Add("before: panelChildren=" + w.Panel.Children.Count + "; added=" + (w.Added == null ? "none" : "unexpected"));
        Check("B01-before-no-entry", "修前原生键盘页只有原自定义按键，无 WK Access", w.Panel.Children.Count == 1 && w.Added == null);
        var target = w.Keyboard.MainBtn.Navigate(EUINavigation.Down);
        Events.Add("before: Down from native = " + (ReferenceEquals(target, w.Keyboard.MainBtn) ? "nativeOriginal" : "other") + "; beforeOpen=" + BindingEditor.IsOpen);
        Check("B02-before-down", "修前从自定义按键向下没有新入口，核心编辑器未打开", ReferenceEquals(target, w.Keyboard.MainBtn) && !BindingEditor.IsOpen && BindingEditorHost.HostedEntryCount == 0);
        w.Keyboard.MainBtn.Activate();
        Events.Add("before: activate original => NativeActivations=" + w.Keyboard.NativeActivations + "; afterOpen=" + BindingEditor.IsOpen);
        Check("B03-before-native-flow", "修前激活原自定义按键走游戏原回调", w.Keyboard.NativeActivations == 1 && !BindingEditor.IsOpen);
    }

    sealed class PadWorld
    {
        public UISetting Page = null!;
        public VISettingInput View = null!;
        public DSSettingInput Data = null!;
        public FInputSettingTracker Tracker = null!;
        public List<VISettingFixedItem> NativeRows = new();
        public List<BUI_Button> Entries = new();
    }
    static void AddMapping(FInputSettingTracker tracker, ECustomizedInputType type)
    {
        var detail = new FGamepadCustomizedInputDetailConfig(); detail.FirstMappableNames.Add(new FName("Jump")); detail.SecondMappableNames.Add(new FName("Dodge"));
        var cfg = new FGamepadCustomizedInputConfig(); cfg.DetailConfigs.Add(detail);
        tracker.GamepadSetting.GamepadCustomizedInputConfigs[type] = cfg;
        tracker.GamepadSetting.CurMappableKeyDic[type] = new Dictionary<FName, FName>
        { [new FName("Jump")] = new FName("Gamepad_FaceButton_Bottom"), [new FName("Dodge")] = new FName("Gamepad_FaceButton_Right") };
    }
    static PadWorld SetupPadWorld()
    {
        try { PadTableRuntime.Stop(); } catch { }
        Fixtures.ResetStatics();
        BindingEditorHost.Stop(); BindingEditorHost.Start();
        var tracker = new FInputSettingTracker();
        tracker.MappableCustomizedKeyConfigs[new FName("Jump")] = new FCustomizedKeyConfig { UIWordID = 1 };
        tracker.MappableCustomizedKeyConfigs[new FName("Dodge")] = new FCustomizedKeyConfig { UIWordID = 2 };
        AddMapping(tracker, ECustomizedInputType.TypeA); AddMapping(tracker, ECustomizedInputType.TypeB);
        var data = new DSSettingInput { SettingConfigCount = 100 };
        data.CustomizedInputType.Value = ECustomizedInputType.TypeA;
        var device = new DSConfigFixedItemData(1, "手柄类型", "Xbox", "PS5");
        var type = new DSConfigFixedItemData(100, "自定义输入类型", "类型一", "类型二");
        var swap = new DSConfigFixedItemData(101, "跳跃与闪避对换", "默认", "对换");
        var vibration = new DSConfigFixedItemData(50, "手柄振动", "关闭", "开启");
        data.KeyConfigDataList.Value = new List<DSConfigData> { device, type, swap, vibration };
        VISettingInput.NextData = data; VISettingInput.NextTracker = tracker;
        var page = new UISetting(); var view = page.Input ?? throw new InvalidOperationException("stub UISetting 未创建 SettingInput");
        var entries = view.Panel.Children.OfType<BUI_Button>().Where(b => PadLabels.Contains(Fixtures.LabelOf(b))).OrderBy(b => ((UGridSlot?)b.Slot)?.Row ?? int.MaxValue).ToList();
        A11yTolk.Said.Clear(); Probe.Clear();
        return new PadWorld { Page = page, View = view, Data = data, Tracker = tracker, NativeRows = view.NativeRows.ToList(), Entries = entries };
    }
}
