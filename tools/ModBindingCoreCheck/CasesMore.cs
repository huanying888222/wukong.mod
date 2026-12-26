using System.Reflection;

namespace ModBindingCoreCheck;

internal static partial class Program
{
    static void RestartCurrent(bool typeA = false)
    {
        ModBindingCore.Stop();
        ModBindingCore.ConfigureStore(Store);
        ModBindingCore.SetGamepadTypeAProvider(() => typeA);
        ModBindingCore.Start();
    }

    static void Handler(string id, List<string> log, string token, bool gamepadSeen = true, bool result = true, bool checkNoGamepad = false)
    {
        ModBindingCore.SetHandler(id, g => {
            if (checkNoGamepad) Eq(g, false, id + " 仅键盘适配器");
            log.Add(token + (g ? ":pad" : ":kb"));
            return result;
        });
    }

    static IEnumerable<CaseDef> MoreCases()
    {
        yield return new("S04", "core", "旧 key.kb.* 往返：显式值、修饰位与旧 Any 语义", () => {
            Reset();
            Store.Seed("key.kb.scan.interact", "G");
            Store.Seed("key.kb.scan.interact.shift", false); Store.Seed("key.kb.scan.interact.ctrl", false); Store.Seed("key.kb.scan.interact.alt", false);
            Store.Seed("key.kb.speak.fps", "F7"); Store.Seed("key.kb.speak.fps.shift", true); Store.Seed("key.kb.speak.fps.ctrl", false); Store.Seed("key.kb.speak.fps.alt", false);
            RestartCurrent();
            Eq(ModBindingCore.GetLabel("kb.scan.interact", false), "G键", "读取旧绑定G");
            Eq(ModBindingCore.GetLabel("kb.speak.fps", false), "Shift+F7键", "读取旧绑定ShiftF7");
            var v = ModBindingCore.GetView("kb.scan.interact", BindingDevice.Keyboard)!;
            Eq(v.State, BindingValueState.Explicit, "显式状态");
            Check(v.StoredRaw == "G", "保留原文");
            Eq(Store.CommitCalls, 0, "仅加载不写盘");
        });
        yield return new("S05", "core", "缺省、明确清空、损坏三态分开", () => {
            Reset();
            Store.Seed("key.kb.ui.help", "");
            Store.Seed("pad.kb.ui.help", "");
            Store.Seed("key.kb.menu.history", 42);
            Store.Seed("pad.kb.menu.history", "Bad:Tap");
            Store.Seed("key.kb.speak.fps", "UnheardKey");
            RestartCurrent();
            var kh = ModBindingCore.GetView("kb.ui.help", BindingDevice.Keyboard)!;
            Eq(kh.State, BindingValueState.Cleared, "键帮助清空态"); Eq(kh.Label, null, "清空为空");
            var ph = ModBindingCore.GetView("kb.ui.help", BindingDevice.Gamepad)!;
            Eq(ph.State, BindingValueState.Cleared, "柄帮助清空态"); Eq(ph.Label, null, "柄帮助为空");
            var kr = ModBindingCore.GetView("kb.menu.history", BindingDevice.Keyboard)!;
            Eq(kr.State, BindingValueState.Corrupt, "键复查损坏态"); Check(kr.Diagnostic != null, "损坏诊断存在");
            var pr = ModBindingCore.GetView("kb.menu.history", BindingDevice.Gamepad)!;
            Eq(pr.State, BindingValueState.Corrupt, "柄复查损坏态"); Eq(pr.Label, null, "损坏手柄不猜默认");
            var fps = ModBindingCore.GetView("kb.speak.fps", BindingDevice.Keyboard)!;
            Eq(fps.State, BindingValueState.Corrupt, "旧键名损坏单列"); Eq(fps.Label, "F1键", "旧键盘坏值暂用默认");
            Eq(Store.Values["key.kb.menu.history"] is int, true, "加载不改原损坏值");
            Check(A11yLog.Lines.Any(l => l.StartsWith("WARN")), "损坏有警告");
        });
        yield return new("S06", "core", "新核心默认 Any 的旧裸键仍宽容，No 精确遮蔽", () => {
            Reset();
            Check(ModBindingCore.ClaimForDispatch("kb.speak.fps", BindingDevice.Keyboard), "登记旧键盘代表");
            var log = new List<string>(); Handler("kb.speak.fps", log, "fps", checkNoGamepad: true);
            Check(ModBindingCore.DispatchKeyboard("F1", false, false, false), "裸按匹配");
            Check(ModBindingCore.DispatchKeyboard("F1", true, false, false), "旧默认 Shift=Any，按着Shift仍匹配");
            Check(!ModBindingCore.DispatchKeyboard("F1", false, true, false), "Ctrl=No 排掉Ctrl");
            Eq(log.Count, 2, "每次真实匹配只回调一次");
            var def = ModBindingCore.Actions.Single(a => a.Id == "kb.speak.fps").DefaultKeyboard!;
            Eq(def.Shift, BindingModifier.Any, "出厂 Shift Any 保留");
            Eq(def.Ctrl, BindingModifier.No, "出厂 Ctrl No 保留");
            Eq(ModBindingCore.Actions.Single(a => a.Id == "kb.scan.interact").DefaultKeyboard!.Shift, BindingModifier.No, "裸O写死No");
        });
        yield return new("S07", "core", "改键提交与重载往返；恢复默认回到我方方案", () => {
            Reset();
            ModBindingCore.ClaimForDispatch("kb.speak.fps", BindingDevice.Keyboard);
            var r = ModBindingCore.SetKeyboardBinding("kb.speak.fps", Chord("F7", ctrl:true));
            Check(r.Ok, "改键成功"); Eq(ModBindingCore.GetLabel("kb.speak.fps", false), "Ctrl+F7键", "生效新键");
            Eq(Store.Values["key.kb.speak.fps"], "F7", "仍写 key.kb.*键名"); Eq(Store.Values["key.kb.speak.fps.shift"], false, "写shift否");
            Eq(Store.Values["key.kb.speak.fps.ctrl"], true, "写ctrl是"); Eq(Store.Values["key.kb.speak.fps.alt"], false, "写alt否");
            RestartCurrent();
            Eq(ModBindingCore.GetLabel("kb.speak.fps", false), "Ctrl+F7键", "重载保留新键");
            Check(ModBindingCore.ClaimForDispatch("kb.speak.fps", BindingDevice.Keyboard), "重启由组合根重新登记");
            var rr = ModBindingCore.RestoreKeyboardDefaults();
            Check(rr.Ok, "恢复成功"); Check(ModBindingCore.GetLabel("kb.speak.fps", false) == "F1键", "回我方F1", "actual="+ModBindingCore.GetLabel("kb.speak.fps",false)+" keys="+string.Join(",",Store.Values.Keys)+" log="+string.Join("|",Store.CommitLog.TakeLast(8)));
            Eq(Store.Values.ContainsKey("key.kb.speak.fps"), false, "恢复删除覆盖项");
            RestartCurrent(); Eq(ModBindingCore.GetLabel("kb.speak.fps", false), "F1键", "恢复后再启动仍F1");
        });
        yield return new("S08", "core", "键盘冲突按修饰交集：报占用名、保留旧值、继续等键", () => {
            Reset();
            ModBindingCore.ClaimForDispatch("kb.speak.fps", BindingDevice.Keyboard);
            int commits = Store.CommitCalls;
            var r = ModBindingCore.SetKeyboardBinding("kb.speak.fps", Chord("O"));
            Eq(r.Code, BindingResultCode.Conflict, "O撞扫描交互物"); Eq(r.ConflictActionId, "kb.scan.interact", "占用ID"); Check(r.Message.Contains("扫描交互物在用"), "念占用功能名");
            Eq(ModBindingCore.GetLabel("kb.speak.fps", false), "F1键", "冲突不改旧值"); Eq(Store.CommitCalls, commits, "冲突不写盘");
            var r2 = ModBindingCore.SetKeyboardBinding("kb.speak.fps", Chord("O", shift:true));
            Eq(r2.Code, BindingResultCode.Conflict, "ShiftO撞反向扫描"); Eq(r2.ConflictActionId, "kb.scan.interactBack", "反向占用ID");
            var r3 = ModBindingCore.SetKeyboardBinding("kb.speak.fps", Chord("F3"));
            Eq(r3.ConflictActionId, "kb.menu.settings", "裸键Any与F3相交");
        });
        yield return new("S09", "core", "互斥场景可复用同键，交叠场景仍拦", () => {
            Reset();
            Check(ModBindingCore.ClaimForDispatch("kb.ui.playerAttr", BindingDevice.Keyboard), "临时登记旧属性菜单代表");
            var ok = ModBindingCore.SetKeyboardBinding("kb.ui.playerAttr", Chord("O"));
            Check(ok.Ok, "披挂页属性菜单仅Inventory，可与World的扫描O复用");
            Eq(ModBindingCore.GetLabel("kb.ui.playerAttr", false), "O键", "生效复用键");
            var bad = ModBindingCore.SetKeyboardBinding("kb.ui.playerAttr", Chord("F1"));
            Eq(bad.Code, BindingResultCode.Conflict, "F1帧率全场景可触发，与Inventory交叠要拦"); Eq(bad.ConflictActionId, "kb.speak.fps", "占用名");
            var log = new List<string>(); Handler("kb.ui.playerAttr", log, "attr");
            Check(!ModBindingCore.DispatchKeyboard("O", false, false, false, BindingContext.World), "World不得触发Inventory属性菜单");
            Check(ModBindingCore.DispatchKeyboard("O", false, false, false, BindingContext.Inventory), "Inventory触发自身");
            Eq(string.Join(",", log), "attr:kb", "只回调一次");
        });
        yield return new("S10", "core", "键盘精确修饰匹配：Ctrl/Alt组合互不遮蔽", () => {
            Reset();
            var fps = "kb.speak.fps"; var help = "kb.ui.help";
            ModBindingCore.ClaimForDispatch(fps, BindingDevice.Keyboard);
            Check(ModBindingCore.SetKeyboardBinding(fps, Chord("F7", ctrl:true)).Ok, "CtrlF7设置");
            Check(ModBindingCore.SetKeyboardBinding(help, Chord("F7", alt:true)).Ok, "AltF7设置");
            var log = new List<string>(); Handler(fps, log, "fps"); Handler(help, log, "help");
            Check(!ModBindingCore.DispatchKeyboard("F7", false, false, false), "裸F7无动作");
            Check(ModBindingCore.DispatchKeyboard("F7", false, true, false), "CtrlF7命中fps");
            Check(ModBindingCore.DispatchKeyboard("F7", false, false, true), "AltF7命中help");
            Check(!ModBindingCore.DispatchKeyboard("F7", false, true, true), "多按修饰不误命中");
            Eq(string.Join("|", log), "fps:kb|help:kb", "每次仅一项一次");
        });
        yield return new("S11", "core", "六个约定动作实际绑定到回调，bool设备参数正确", () => {
            Reset();
            var ids = new[]{"kb.item.left","kb.item.up","kb.item.right","kb.item.down","kb.ui.help","kb.menu.history"};
            var keys = new[]{"One","Two","Three","Four","Five","Six"};
            var log = new List<string>();
            for (int i = 0; i < ids.Length; i++) {
                Handler(ids[i], log, ids[i], checkNoGamepad:true);
                Check(ModBindingCore.SetKeyboardBinding(ids[i], Chord(keys[i])).Ok, "设键 " + ids[i]);
            }
            for (int i = 0; i < ids.Length; i++) Check(ModBindingCore.DispatchKeyboard(keys[i], false, false, false), "分发 " + ids[i]);
            Eq(string.Join("|", log), string.Join("|", ids.Select(x => x + ":kb")), "六个回调各一次且不串动作");
            ModBindingCore.SetHandler("kb.ui.help", null);
            Check(!ModBindingCore.DispatchKeyboard("Five", false, false, false), "null解绑后不调用");
            Eq(log.Count, 6, "解绑后无新增");
        });
        yield return new("S12", "core", "回调 false 不当已消费，也不落到第二动作", () => {
            Reset();
            ModBindingCore.SetHandler("kb.item.left", g => false);
            Check(ModBindingCore.SetKeyboardBinding("kb.item.left", Chord("One")).Ok, "设临时键");
            Check(!ModBindingCore.DispatchKeyboard("One", false, false, false), "false原样返回未消费");
            ModBindingCore.SetHandler("kb.item.left", g => true);
            Check(ModBindingCore.DispatchKeyboard("One", false, false, false), "true已消费");
        });
        yield return new("S13", "core", "键盘录入：键+修饰、退格/Esc取消、修饰单按不结单", () => {
            Reset();
            var id = "kb.ui.help";
            Check(ModBindingCore.BeginCapture(id, BindingDevice.Keyboard).Ok, "开始录入");
            Check(ModBindingCore.OnKeyboardKey("LeftShift", true, true, false, false), "修饰按下被录入吞掉");
            Eq(ModBindingCore.CaptureInfo.Active, true, "修饰单按仍在录入");
            Check(ModBindingCore.OnKeyboardKey("Nine", true, false, false, false), "主键按下被吞");
            var done = ModBindingCore.CaptureInfo;
            Eq(done.Active, false, "成功后结束录入"); Eq(done.LastCode, BindingResultCode.Ok, "成功状态");
            Eq(ModBindingCore.GetLabel(id, false), "Shift+Nine键", "记录Shift组合");
            ModBindingCore.OnKeyboardKey("Nine", false, false, false, false); ModBindingCore.OnKeyboardKey("LeftShift", false, false, false, false);
            int commits = Store.CommitCalls;
            Check(ModBindingCore.BeginCapture(id, BindingDevice.Keyboard).Ok, "再次录入");
            Check(ModBindingCore.OnKeyboardKey("BackSpace", true, false, false, false), "退格取消");
            Eq(ModBindingCore.CaptureInfo.Active, false, "退格后退出"); Eq(ModBindingCore.GetLabel(id,false), "Shift+Nine键", "退格不写不改");
            Eq(Store.CommitCalls, commits, "退格无保存调用");
            Check(ModBindingCore.BeginCapture(id, BindingDevice.Keyboard).Ok, "第三次录入");
            Check(ModBindingCore.OnKeyboardKey("Escape", true, false, false, false), "Esc取消");
            Eq(ModBindingCore.GetLabel(id,false), "Shift+Nine键", "Esc不改"); Eq(Store.CommitCalls, commits, "Esc无保存");
        });
        yield return new("S14", "core", "键盘录入冲突保留旧值并继续等，换无冲突键才提交", () => {
            Reset();
            ModBindingCore.ClaimForDispatch("kb.speak.fps", BindingDevice.Keyboard);
            var id = "kb.speak.fps";
            Check(ModBindingCore.BeginCapture(id, BindingDevice.Keyboard).Ok, "开始录入FPS");
            int commits = Store.CommitCalls;
            Check(ModBindingCore.OnKeyboardKey("O", true, false, false, false), "冲突键被吞");
            var cap = ModBindingCore.CaptureInfo; Eq(cap.Active, true, "冲突仍在录入"); Eq(cap.LastCode, BindingResultCode.Conflict, "冲突状态");
            Check(cap.Message.Contains("扫描交互物在用"), "朗读占用名");
            Eq(ModBindingCore.GetLabel(id,false), "F1键", "冲突原值未覆盖"); Eq(Store.CommitCalls, commits, "冲突未提交");
            ModBindingCore.OnKeyboardKey("O", false, false, false, false);
            Check(ModBindingCore.OnKeyboardKey("P", true, false, false, false), "换无冲突P");
            Eq(ModBindingCore.GetLabel(id,false), "P键", "最终保存P"); Eq(ModBindingCore.CaptureInfo.Active, false, "成功退出录入");
        });
        yield return new("S15", "core", "键盘录入不支持键拒绝仍在录入；可录多修饰精确组合", () => {
            Reset();
            var id = "kb.menu.history";
            ModBindingCore.BeginCapture(id, BindingDevice.Keyboard);
            ModBindingCore.OnKeyboardKey("NotAKey", true, false, false, false);
            Eq(ModBindingCore.CaptureInfo.LastCode, BindingResultCode.InvalidBinding, "不支持键状态"); Eq(ModBindingCore.CaptureInfo.Active, true, "仍等新键");
            Eq(ModBindingCore.GetLabel(id,false), null, "不写"); ModBindingCore.OnKeyboardKey("NotAKey", false, false, false, false);
            ModBindingCore.OnKeyboardKey("LeftControl", true, false, false, false); ModBindingCore.OnKeyboardKey("RightShift", true, false, true, false);
            ModBindingCore.OnKeyboardKey("Seven", true, false, false, false);
            Eq(ModBindingCore.GetLabel(id,false), "Shift+Ctrl+Seven键", "录入两个修饰+主键");
            Eq(ModBindingCore.CaptureInfo.Active, false, "成功退出");
        });
        yield return new("S16", "core", "失焦取消键盘录入并清半截键账，重录正常", () => {
            Reset();
            var id = "kb.menu.history";
            ModBindingCore.BeginCapture(id, BindingDevice.Keyboard);
            ModBindingCore.OnKeyboardKey("LeftShift", true, true, false, false);
            ModBindingCore.NotifyFocusLost();
            Eq(ModBindingCore.CaptureInfo.Active, false, "失焦退出录入"); Check(ModBindingCore.CaptureInfo.Message.Contains("失焦"), "失焦消息");
            Check(ModBindingCore.BeginCapture(id, BindingDevice.Keyboard).Ok, "重录");
            ModBindingCore.OnKeyboardKey("Seven", true, false, false, false);
            Eq(ModBindingCore.GetLabel(id,false), "Seven键", "失焦后无残留Shift");
        });
        yield return new("S17", "core", "清空重载不复活；恢复键默认不碰手柄，手柄清空不回写键盘", () => {
            Reset();
            ModBindingCore.ClaimForDispatch("kb.speak.fps", BindingDevice.Keyboard);
            var kb = "kb.speak.fps"; var help = "kb.ui.help";
            Check(ModBindingCore.SetKeyboardBinding(kb, Chord("F7")).Ok, "FPS改F7");
            Check(ModBindingCore.SetGamepadBinding(help, Pad("R3", BindingGesture.Tap)).Ok, "帮助手柄临时R3短按");
            Check(ModBindingCore.ClearKeyboardBinding(kb).Ok, "清空FPS键");
            Eq(ModBindingCore.GetLabel(kb,false), null, "清空立即未绑定"); Eq(Store.Values["key.kb.speak.fps"], "", "写显式空串");
            Eq(ModBindingCore.GetLabel(help,true), "右摇杆按下R3，单次短按", "清键盘不影响手柄");
            RestartCurrent(); Eq(ModBindingCore.GetLabel(kb,false), null, "重载后仍空"); Eq(ModBindingCore.GetView(kb,BindingDevice.Keyboard)!.State, BindingValueState.Cleared, "清空态跨重载");
            Eq(ModBindingCore.GetLabel(help,true), "右摇杆按下R3，单次短按", "重载手柄仍在");
            Check(ModBindingCore.ClaimForDispatch(kb, BindingDevice.Keyboard), "重启重新登记FPS");
            Check(ModBindingCore.RestoreKeyboardDefaults().Ok, "恢复键盘默认");
            Eq(ModBindingCore.GetLabel(kb,false), "F1键", "FPS回F1"); Eq(ModBindingCore.GetLabel(help,true), "右摇杆按下R3，单次短按", "恢复键盘不动手柄");
            Check(ModBindingCore.ClearGamepadBinding(help).Ok, "清空帮助手柄");
            Eq(ModBindingCore.GetLabel(help,true), null, "帮助手柄未绑定"); Eq(ModBindingCore.GetLabel(kb,false), "F1键", "清手柄不动键盘");
            RestartCurrent(); Eq(ModBindingCore.GetLabel(help,true), null, "帮助清空重载仍空");
            Check(ModBindingCore.RestoreKeyboardDefaults().Ok, "再次恢复键默认"); Eq(ModBindingCore.GetLabel(help,true), null, "恢复键盘不抢帮助");
        });
        yield return new("S18", "core", "手柄录入自动识别短按，窗口到点才结单；取消/失焦/device reset不写", () => {
            Reset();
            var id = "kb.ui.help";
            Check(ModBindingCore.BeginCapture(id, BindingDevice.Gamepad).Ok, "开始录手柄");
            Check(ModBindingCore.OnGamepadButton("B", true, 1000), "录入吞按下"); Check(ModBindingCore.OnGamepadButton("B", false, 1050), "录入吞松开");
            Eq(ModBindingCore.CaptureInfo.Taps, 1, "记一次待判"); Eq(ModBindingCore.GetLabel(id,true), null, "窗口未到不猜短按");
            ModBindingCore.OnGamepadHeartbeat(1449); Eq(ModBindingCore.CaptureInfo.Active, true, "1449未到不结单");
            ModBindingCore.OnGamepadHeartbeat(1450);
            Eq(ModBindingCore.CaptureInfo.Active, false, "到窗口结单"); Eq(ModBindingCore.CaptureInfo.LastCode, BindingResultCode.Ok, "成功");
            Eq(ModBindingCore.GetLabel(id,true), "B键，单次短按", "B短按");
            int commits = Store.CommitCalls;
            ModBindingCore.BeginCapture(id, BindingDevice.Gamepad);
            ModBindingCore.OnGamepadButton("A", true, 2000); ModBindingCore.CancelCapture();
            Eq(ModBindingCore.GetLabel(id,true), "B键，单次短按", "取消不改"); Eq(Store.CommitCalls, commits, "取消无保存");
            ModBindingCore.BeginCapture(id, BindingDevice.Gamepad);
            ModBindingCore.OnGamepadButton("A", true, 3000); ModBindingCore.NotifyFocusLost();
            Eq(ModBindingCore.CaptureInfo.Active, false, "失焦退出手柄录入"); Eq(ModBindingCore.GetLabel(id,true), "B键，单次短按", "失焦不改");
            ModBindingCore.BeginCapture(id, BindingDevice.Gamepad);
            Check(ModBindingCore.OnGamepadButton("A", true, 4000), "柄录入时键盘输入也吞"); ModBindingCore.OnKeyboardKey("Escape", true, false, false, false);
            Eq(ModBindingCore.CaptureInfo.Active, false, "Esc取消柄录入"); Eq(ModBindingCore.GetLabel(id,true), "B键，单次短按", "仍不改");
        });
        yield return new("S19", "core", "手柄录入：双击、三连、长按到点、非LB修饰组合", () => {
            Reset();
            var h = "kb.ui.help"; var r = "kb.menu.history";
            ModBindingCore.BeginCapture(r, BindingDevice.Gamepad);
            ModBindingCore.OnGamepadButton("B",true,1000); ModBindingCore.OnGamepadButton("B",false,1050); ModBindingCore.OnGamepadHeartbeat(1200);
            ModBindingCore.OnGamepadButton("B",true,1250); ModBindingCore.OnGamepadButton("B",false,1300);
            Eq(ModBindingCore.CaptureInfo.Taps, 2, "记两下待判双击"); ModBindingCore.OnGamepadHeartbeat(1700);
            Eq(ModBindingCore.GetLabel(r,true), "B键，连续短按两次", "B双击落盘");
            RestartCurrent();
            ModBindingCore.BeginCapture(h, BindingDevice.Gamepad);
            ModBindingCore.OnGamepadButton("B",true,2000); ModBindingCore.OnGamepadButton("B",false,2030);
            ModBindingCore.OnGamepadButton("B",true,2130); ModBindingCore.OnGamepadButton("B",false,2160);
            ModBindingCore.OnGamepadButton("B",true,2260); ModBindingCore.OnGamepadButton("B",false,2290);
            Eq(ModBindingCore.GetLabel(h,true), "B键，连续短按三次", "B三连立即识别");
            Eq(ModBindingCore.GetLabel(r,true), "B键，连续短按两次", "双击项未受牵连");
            RestartCurrent();
            Check(ModBindingCore.ClearGamepadBinding(h).Ok, "清帮助；验其它手势");
            ModBindingCore.BeginCapture(h, BindingDevice.Gamepad);
            ModBindingCore.OnGamepadButton("Y",true,3000); ModBindingCore.OnGamepadHeartbeat(3499);
            Eq(ModBindingCore.CaptureInfo.Active, true, "499ms还在等长按");
            ModBindingCore.OnGamepadHeartbeat(3500);
            Eq(ModBindingCore.CaptureInfo.Active, false, "500ms到点立即结单不等松开"); Eq(ModBindingCore.GetLabel(h,true), "Y键，长按500毫秒", "Y长按");
            ModBindingCore.OnGamepadButton("Y",false,3700);
            Check(ModBindingCore.ClearGamepadBinding(h).Ok, "再清帮助");
            ModBindingCore.BeginCapture(h, BindingDevice.Gamepad);
            ModBindingCore.OnGamepadButton("RT",true,4000); ModBindingCore.OnGamepadButton("Y",true,4050);
            ModBindingCore.OnGamepadButton("Y",false,4100); ModBindingCore.OnGamepadButton("RT",false,4150); ModBindingCore.OnGamepadHeartbeat(4550);
            Eq(ModBindingCore.GetLabel(h,true), "RT扳机加Y键，单次短按", "RT是纯修饰，不强制LB");
        });
        yield return new("S20", "core", "手柄录入冲突念占用名并继续等；已有键冲突不写", () => {
            Reset();
            var id = "kb.ui.help";
            ModBindingCore.BeginCapture(id, BindingDevice.Gamepad);
            ModBindingCore.OnGamepadButton("R3",true,1000); ModBindingCore.OnGamepadButton("R3",false,1050);
            ModBindingCore.OnGamepadButton("R3",true,1200); ModBindingCore.OnGamepadButton("R3",false,1250);
            var before = Store.CommitCalls;
            ModBindingCore.OnGamepadHeartbeat(1650);
            var cap = ModBindingCore.CaptureInfo; Eq(cap.Active, true, "冲突后仍录"); Eq(cap.LastCode, BindingResultCode.Conflict, "冲突状态");
            Check(cap.Message.Contains("视角回中在用"), "念占用功能名");
            Eq(ModBindingCore.GetLabel(id,true), null, "帮助未被占用键覆盖"); Eq(Store.CommitCalls, before, "冲突没提交");
            ModBindingCore.OnGamepadButton("B",true,2000); ModBindingCore.OnGamepadButton("B",false,2050); ModBindingCore.OnGamepadHeartbeat(2450);
            Eq(ModBindingCore.GetLabel(id,true), "B键，单次短按", "换B成功");
            int again = Store.CommitCalls;
            var bad = ModBindingCore.SetGamepadBinding(id, Pad("X", BindingGesture.Tap));
            Eq(bad.Code, BindingResultCode.Conflict, "API直接设置同样拦"); Eq(bad.ConflictActionId,"kb.speak.status","占用者状态"); Eq(Store.CommitCalls,again,"直接冲突不写");
        });
        yield return new("S21", "core", "手柄冲突覆盖短长按双击三连各形，同键不同手势可共存", () => {
            Reset();
            var h = "kb.ui.help";
            var conflicts = new[] {
                (Pad("X", BindingGesture.Tap), "kb.speak.status"),
                (Pad("X", BindingGesture.Double), "kb.speak.staminaEnergy"),
                (Pad("X", BindingGesture.Triple), "kb.speak.vigorFabao"),
                (Pad("Down", BindingGesture.Tap), "kb.scan.enemy"),
                (Pad("Down", BindingGesture.Double), "kb.teleport.enemy"),
                (Pad("Down", BindingGesture.Triple), "kb.cloud.toggle"),
                (Pad("Down", BindingGesture.Hold), "kb.lock.enemy"),
                (Pad("Left", BindingGesture.Hold), "kb.lock.landmark"),
                (Pad("Right", BindingGesture.Tap), "kb.scan.interact"),
                (Pad("Up", BindingGesture.Tap), "kb.speak.heading"),
                (Pad("Up", BindingGesture.Hold), "kb.menu.story"),
                (Pad("R3", BindingGesture.Double), "kb.camera.recenter"),
                (Pad("R3", BindingGesture.Hold), "kb.lock.unlockAll"),
                (Pad("L3", BindingGesture.Tap), "kb.ui.playerAttr"),
                (Pad("L3", BindingGesture.Double), "kb.route.repath"),
                (Pad("LT", BindingGesture.Tap), "kb.sonar.waypoint"),
                (Pad("Y", BindingGesture.Tap), "kb.speak.itemDesc"),
            };
            foreach (var (p, who) in conflicts) {
                var r = ModBindingCore.SetGamepadBinding(h, p);
                Eq(r.Code, BindingResultCode.Conflict, p.Encode()+" 必冲突"); Eq(r.ConflictActionId, who, p.Encode()+" 占用者");
            }
            Eq(Store.CommitCalls,0,"全部冲突零提交");
            Check(ModBindingCore.SetGamepadBinding(h, Pad("R3", BindingGesture.Tap)).Ok, "R3短按没有默认占用可绑");
            var rt = Pad("Y", BindingGesture.Tap, "RT");
            Check(ModBindingCore.SetGamepadBinding(h, rt).Ok, "RT+Y与裸Y精确区分可共存");
            var dup2 = ModBindingCore.SetGamepadBinding("kb.menu.history", Pad("Y", BindingGesture.Tap, "RT"));
            Eq(dup2.Code, BindingResultCode.Conflict, "同RT+Y Tap再绑冲突"); Eq(dup2.ConflictActionId,h,"占用帮助");
            Check(ModBindingCore.GetLabel("kb.speak.itemDesc",true)=="Y键，单次短按", "裸Y旧默认还在");
        });
        yield return new("S22", "core", "手柄同键不同场景可复用；同场景同形仍冲突", () => {
            Reset();
            Check(ModBindingCore.ClaimForDispatch("kb.speak.itemDesc", BindingDevice.Gamepad), "仅临时登记物品描述柄端代表");
            var r = ModBindingCore.SetGamepadBinding("kb.speak.itemDesc", Pad("Down", BindingGesture.Tap));
            Check(r.Ok, "物品描述只在库存/原生设置，World的Down扫描互斥可复用");
            Eq(ModBindingCore.GetLabel("kb.speak.itemDesc",true), "十字键下，单次短按", "复用后显示同一有效值");
            var log = new List<string>(); Handler("kb.speak.itemDesc", log, "desc");
            ModBindingCore.OnGamepadButton("Down", true, 1000); Check(!ModBindingCore.OnGamepadButton("Down", false, 1050, BindingContext.World), "World不消费也不触发仅Inventory的描述");
            Eq(log.Count, 0, "跨场景World不调用描述");
            ModBindingCore.OnGamepadButton("Down", true, 1060, BindingContext.World);
            Check(!ModBindingCore.OnGamepadButton("Down", false, 1070, BindingContext.Inventory), "跨页松开不能触发描述");
            ModBindingCore.OnGamepadButton("Down", true, 1100, BindingContext.Inventory); Check(ModBindingCore.OnGamepadButton("Down", false, 1150, BindingContext.Inventory), "Inventory内实际触发描述");
            Eq(log.Count, 1, "场景选中后才回调");
            var bad = ModBindingCore.SetGamepadBinding("kb.speak.itemDesc", Pad("L3", BindingGesture.Tap));
            Eq(bad.Code, BindingResultCode.Conflict, "L3短按属性菜单也在Inventory，需拦"); Eq(bad.ConflictActionId,"kb.ui.playerAttr","属性菜单占用");
        });
        yield return new("S23", "core", "设备独立：恢复手柄不占帮助、不清键盘不碰旧F3数据", () => {
            Reset();
            Store.Seed("key.kb.scan.interact", "G"); Store.Seed("key.kb.scan.interact.shift", false); Store.Seed("key.kb.scan.interact.ctrl", false); Store.Seed("key.kb.scan.interact.alt", false);
            RestartCurrent();
            var h = "kb.ui.help"; var r = "kb.menu.history";
            Check(ModBindingCore.SetKeyboardBinding(h, Chord("Seven")).Ok, "键帮助设Seven");
            Check(ModBindingCore.SetGamepadBinding(h, Pad("B", BindingGesture.Tap)).Ok, "柄帮助设B短按");
            Check(ModBindingCore.SetGamepadBinding(r, Pad("B", BindingGesture.Double)).Ok, "柄复查设B双击");
            int commits = Store.CommitCalls; int logStart = Store.CommitLog.Count;
            Check(ModBindingCore.RestoreGamepadDefaults().Ok, "恢复手柄默认");
            Eq(ModBindingCore.GetLabel(h,true), null, "帮助回未绑定"); Eq(ModBindingCore.GetLabel(r,true), null, "复查回未分配");
            Eq(ModBindingCore.GetLabel(h,false), "Seven键", "键帮助不受手柄重置影响");
            Eq(ModBindingCore.GetLabel("kb.camera.recenter",true), "右摇杆按下R3，连续短按两次", "旧柄默认保留我方R3双击");
            Eq(ModBindingCore.GetLabel("kb.ui.playerAttr",true), "左摇杆按下L3，单次短按", "旧柄属性菜单保留L3");
            Eq(ModBindingCore.GetLabel("kb.speak.vigorFabao",true), "X键，连续短按三次", "旧柄元气保留三连X");
            Eq(ModBindingCore.GetLabel("kb.scan.interact",false), "G键", "旧F3键未迁移的配置不被核心重置清掉");
            Eq(Store.Values.ContainsKey("key.kb.scan.interact"), true, "旧键记录仍在");
            Eq(Store.CommitLog.Skip(logStart).All(s => s.Contains("pad.")), true, "恢复手柄只动pad.*");
            Check(ModBindingCore.RestoreKeyboardDefaults().Ok, "恢复键盘默认");
            Eq(ModBindingCore.GetLabel(h,false), null, "键帮助回未分配"); Eq(ModBindingCore.GetLabel("kb.scan.interact",false), "G键", "未迁移旧配置不归核心恢复");
            Eq(Store.Values.ContainsKey("key.kb.scan.interact"), true, "旧键仍保留");
        });
        yield return new("S24", "core", "读写失败不假报成功，生效值/磁盘不变且仍可重试", () => {
            Reset();
            var kb = "kb.ui.help"; var pad = "kb.menu.history";
            Check(ModBindingCore.SetKeyboardBinding(kb, Chord("Seven")).Ok, "先成功Seven");
            Store.FailCommit = true;
            var r1 = ModBindingCore.SetKeyboardBinding(kb, Chord("Eight")); Eq(r1.Code, BindingResultCode.SaveFailed, "键改失败码"); Eq(ModBindingCore.GetLabel(kb,false), "Seven键", "键改失败保留旧值");
            var r2 = ModBindingCore.ClearKeyboardBinding(kb); Eq(r2.Code, BindingResultCode.SaveFailed, "键清失败"); Eq(ModBindingCore.GetLabel(kb,false), "Seven键", "清失败未复活/清空");
            var r3 = ModBindingCore.SetGamepadBinding(pad, Pad("B", BindingGesture.Tap)); Eq(r3.Code, BindingResultCode.SaveFailed, "柄改失败"); Eq(ModBindingCore.GetLabel(pad,true), null, "柄新值未生效");
            var r4 = ModBindingCore.RestoreKeyboardDefaults(); Eq(r4.Code, BindingResultCode.SaveFailed, "恢复失败"); Eq(ModBindingCore.GetLabel(kb,false), "Seven键", "恢复失败旧值仍");
            ModBindingCore.BeginCapture(kb, BindingDevice.Keyboard); ModBindingCore.OnKeyboardKey("LeftShift",true,false,false,false); ModBindingCore.OnKeyboardKey("Nine",true,false,false,false);
            Eq(ModBindingCore.CaptureInfo.Active, true, "保存失败录入还在");
            Eq(ModBindingCore.GetLabel(kb,false), "Seven键", "失败录入不生效");
            ModBindingCore.CancelCapture();
            Store.FailCommit = false;
            Check(ModBindingCore.SetKeyboardBinding(kb, Chord("Nine")).Ok, "IO恢复后重试成功"); Eq(ModBindingCore.GetLabel(kb,false), "Nine键", "重试生效");
        });
        yield return new("S25", "core", "显式覆盖跨重启往返；恢复默认仍回我方键位", () => {
            Reset();
            var ids = new[]{"kb.item.left","kb.item.up","kb.item.right","kb.item.down","kb.ui.help","kb.menu.history"};
            var keys = new[]{"One","Two","Three","Four","Five","Six"};
            for(int i=0;i<ids.Length;i++) Check(ModBindingCore.SetKeyboardBinding(ids[i], Chord(keys[i])).Ok, "设 "+ids[i]);
            ModBindingCore.ClaimForDispatch("kb.speak.itemDesc", BindingDevice.Gamepad);
            Check(ModBindingCore.SetGamepadBinding(ids[4], Pad("B", BindingGesture.Tap)).Ok, "帮助设Btap");
            Check(ModBindingCore.SetGamepadBinding("kb.speak.itemDesc", Pad("B", BindingGesture.Tap, "RT")).Ok, "描述设RT+B tap");
            RestartCurrent();
            for(int i=0;i<ids.Length;i++) Eq(ModBindingCore.GetLabel(ids[i],false), keys[i]+"键", "重启保留 "+ids[i]);
            Eq(ModBindingCore.GetLabel(ids[4],true), "B键，单次短按", "重启保留柄帮助");
            Eq(ModBindingCore.GetLabel("kb.speak.itemDesc",true), "RT扳机加B键，单次短按", "重启保留修饰组合");
            Check(ModBindingCore.ClaimForDispatch("kb.speak.itemDesc", BindingDevice.Gamepad), "重启重新登记描述柄端");
            Check(ModBindingCore.RestoreGamepadDefaults().Ok, "恢复全部已交接柄项");
            Eq(ModBindingCore.GetLabel("kb.speak.itemDesc",true), "Y键，单次短按", "物品描述回旧Y");
            Eq(ModBindingCore.GetLabel(ids[4],true), null, "帮助回空");
            Eq(ModBindingCore.GetLabel(ids[4],false), "Five键", "手柄恢复不动键盘Five");
            Check(ModBindingCore.RestoreKeyboardDefaults().Ok, "恢复全部已交接键项");
            for(int i=0;i<ids.Length;i++) Eq(ModBindingCore.GetLabel(ids[i],false), null, "六项回未分配 "+ids[i]);
        });
        yield return new("S26", "core", "损坏修饰位/类型不改盘；合法手写键名可读；损坏后新保存能恢复", () => {
            Reset();
            Store.Seed("key.kb.ui.help", "Seven"); Store.Seed("key.kb.ui.help.shift", "yes");
            Store.Seed("pad.kb.ui.help", "RT+Y:Double");
            RestartCurrent();
            var k = ModBindingCore.GetView("kb.ui.help", BindingDevice.Keyboard)!;
            Eq(k.State, BindingValueState.Corrupt, "修饰位类型错算损坏"); Eq(k.Label,null,"损坏不部分采用");
            Eq(Store.Values["key.kb.ui.help"],"Seven","不改原文"); Eq(Store.Values["key.kb.ui.help.shift"],"yes","不改坏值");
            Eq(ModBindingCore.GetLabel("kb.ui.help",true), "RT扳机加Y键，连续短按两次", "修饰组合解码");
            Check(ModBindingCore.SetKeyboardBinding("kb.ui.help", Chord("Eight", ctrl:true)).Ok, "显式重存修复");
            Eq(Store.Values["key.kb.ui.help.shift"],false,"修复写合法布尔"); Eq(ModBindingCore.GetView("kb.ui.help",BindingDevice.Keyboard)!.State,BindingValueState.Explicit,"修复状态");
        });
        yield return new("S27", "core", "手柄编码拒绝LB、无效手势、重复修饰与超限组合", () => {
            Check(ModPadBinding.Create("LB", null, BindingGesture.Tap)==null, "LB不可作为主键/修饰");
            Check(!ModPadBinding.TryParse("LB+B:Tap", out _), "协作版LB前缀不兼容也不接受");
            foreach(var bad in new[]{"B:Tapp","B:0","B","B:Tap:x","B:+Tap","RT+RT+Y:Tap","A+B+C+Y:Tap","RT+RT:Tap","LFT:Tap","B:Tap ", ""}) {
                Check(!ModPadBinding.TryParse(bad, out _), "拒绝 " + bad);
            }
            Check(!ModPadBinding.TryParse("LB:Tap",out _), "拒绝LB主键");
            Check(ModPadBinding.TryParse("RT+Y:Double",out var ok), "非LB双键可编码"); Eq(ok!.Encode(),"RT+Y:Double","规范编码");
            Check(ModPadBinding.Create("Y", new[]{"RT"}, BindingGesture.Tap) != null, "RT修饰合法");
        });
        yield return new("S28", "core", "LB永不被新基础拦截；默认表无LB；LB仅损坏值", () => {
            Reset();
            var log = new List<string>(); Handler("kb.ui.help", log, "help");
            Check(ModBindingCore.SetGamepadBinding("kb.ui.help", Pad("B", BindingGesture.Tap)).Ok, "帮助可写");
            Check(!ModBindingCore.OnGamepadButton("LB", true, 100), "LB按下不消费");
            Check(!ModBindingCore.OnGamepadButton("LB", false, 150), "LB松开不消费");
            ModBindingCore.OnGamepadHeartbeat(600); Eq(log.Count,0,"LB不触发任何帮助");
            foreach (var a in ModBindingCore.Actions) {
                var kb = ModBindingCore.GetLabel(a.Id,true);
                if (kb != null) Check(!kb.Contains("LB") && !kb.Contains("肩键LB"), "默认不含LB "+a.Id);
            }
            Store.Seed("pad.kb.ui.help","LB+B:Tap"); RestartCurrent();
            Eq(ModBindingCore.GetView("kb.ui.help",BindingDevice.Gamepad)!.State,BindingValueState.Corrupt,"手改LB值按损坏不生效");
            Eq(ModBindingCore.GetLabel("kb.ui.help",true),null,"损坏LB不启用");
        });
        yield return new("S29", "core", "重复Start/Stop与热重载：不叠处理器，Stop后无回调、清旧capture与半截账", () => {
            Reset();
            var log = new List<string>();
            ModBindingCore.SetHandler("kb.ui.help", g => { log.Add("x"); return true; });
            Check(ModBindingCore.SetKeyboardBinding("kb.ui.help", Chord("Seven")).Ok, "设键");
            ModBindingCore.Start(); ModBindingCore.Start();
            Check(ModBindingCore.DispatchKeyboard("Seven", false,false,false), "仍分发");
            Eq(log.Count,1,"重复Start不叠回调");
            ModBindingCore.ClaimForDispatch("kb.speak.fps", BindingDevice.Keyboard);
            ModBindingCore.BeginCapture("kb.menu.history", BindingDevice.Keyboard);
            ModBindingCore.NotifyFocusLost(); ModBindingCore.Stop();
            Check(!ModBindingCore.IsStarted, "Stop置停");
            Check(!ModBindingCore.DispatchKeyboard("Seven", false,false,false), "Stop后不分发"); Eq(log.Count,1,"Stop后无迟到");
            Eq(ModBindingCore.CaptureInfo.Active,false,"Stop取消录入");
            Check(!ModBindingCore.ClaimForDispatch("", BindingDevice.Keyboard),"空ID不能登记");
            ModBindingCore.Start();
            Check(!ModBindingCore.DispatchKeyboard("Seven", false,false,false), "Handler需重新登记");
            Check(!ModBindingCore.SetKeyboardBinding("kb.speak.fps", Chord("F6")).Ok, "旧登记Stop后失效，新核心不越权");
            ModBindingCore.SetHandler("kb.ui.help", g => { log.Add("y"); return true; });
            Check(ModBindingCore.DispatchKeyboard("Seven", false,false,false), "新轮登记生效"); Eq(log.Count,2,"每轮只一次");
        });
        yield return new("S30", "core", "旧手柄R3双击/长按经核心分发并保留到点、松手不补触；改清恢复有效", () => {
            Reset();
            var log = new List<string>();
            Check(ModBindingCore.ClaimForDispatch("kb.camera.recenter", BindingDevice.Gamepad), "登记旧R3视角代表");
            Check(ModBindingCore.ClaimForDispatch("kb.lock.unlockAll", BindingDevice.Gamepad), "登记旧R3解锁代表");
            ModBindingCore.SetHandler("kb.camera.recenter", g => { log.Add("recenter:"+(g?"pad":"kb")); return true; });
            ModBindingCore.SetHandler("kb.lock.unlockAll", g => { log.Add("unlock:"+(g?"pad":"kb")); return true; });
            Check(!ModBindingCore.DispatchKeyboard("Semicolon",false,false,false), "仅登记柄端不抢旧键盘分号");
            Check(!ModBindingCore.OnGamepadButton("R3",true,1000), "按下不即刻双击");
            Check(!ModBindingCore.OnGamepadButton("R3",false,1050), "第一下松开只记账");
            Check(!ModBindingCore.OnGamepadButton("R3",true,1200), "第二下按下不消费");
            Check(ModBindingCore.OnGamepadButton("R3",false,1250), "第二次松开关联即时recenter");
            Eq(string.Join(",",log),"recenter:pad","默认R3双击一次");
            log.Clear(); ModBindingCore.OnGamepadButton("R3",true,2000); ModBindingCore.OnGamepadButton("R3",false,2100);
            Eq(log.Count,0,"单击R3无mod动作"); log.Clear();
            ModBindingCore.OnGamepadButton("R3",true,3000); ModBindingCore.OnGamepadHeartbeat(3499); Eq(log.Count,0,"499未到");
            Check(ModBindingCore.OnGamepadHeartbeat(3500),"500到点触发"); Eq(string.Join(",",log),"unlock:pad","长按解锁");
            log.Clear(); Check(ModBindingCore.OnGamepadButton("R3",false,3600),"长按松手仍消费尾沿"); Eq(log.Count,0,"松手不补recenter/double");
            Check(ModBindingCore.SetGamepadBinding("kb.camera.recenter", Pad("Y", BindingGesture.Double)).Ok, "把视角改到Y双击");
            log.Clear(); ModBindingCore.OnGamepadButton("R3",true,4000); ModBindingCore.OnGamepadButton("R3",false,4050); ModBindingCore.OnGamepadButton("R3",true,4150); ModBindingCore.OnGamepadButton("R3",false,4200);
            Eq(log.Count,0,"R3双击旧路径已让位，不双发"); log.Clear();
            ModBindingCore.OnGamepadButton("Y",true,5000); ModBindingCore.OnGamepadButton("Y",false,5030); Eq(log.Count,0,"Y第一下只记账");
            Check(!ModBindingCore.OnGamepadButton("Y",true,5100),"Y第二次按下不消费"); Check(ModBindingCore.OnGamepadButton("Y",false,5130),"Y第二下松开触发");
            Eq(string.Join(",",log),"recenter:pad","Y双击改绑生效一次");
            Check(ModBindingCore.ClearGamepadBinding("kb.camera.recenter").Ok,"清视角");
            log.Clear(); ModBindingCore.OnGamepadButton("Y",true,6000); ModBindingCore.OnGamepadButton("Y",false,6030); ModBindingCore.OnGamepadButton("Y",true,6100); ModBindingCore.OnGamepadButton("Y",false,6130);
            Eq(log.Count,0,"清空后仍无recenter"); Eq(ModBindingCore.GetLabel("kb.camera.recenter",true),null,"清空显示未绑定");
            Check(ModBindingCore.RestoreGamepadDefaults().Ok,"恢复手柄默认");
            Eq(ModBindingCore.GetLabel("kb.camera.recenter",true),"右摇杆按下R3，连续短按两次","恢复我方案R3双击");
            log.Clear(); ModBindingCore.OnGamepadButton("R3",true,7000); ModBindingCore.OnGamepadButton("R3",false,7050); ModBindingCore.OnGamepadButton("R3",true,7150); Check(ModBindingCore.OnGamepadButton("R3",false,7200),"恢复后R3双击再次触发");
            Eq(string.Join(",",log),"recenter:pad","恢复后仅一次");
        });
        yield return new("S31", "core", "短按、双击、三连响应时机：首下立刻，第二次立刻询问，第三次三连不拖前两次", () => {
            Reset();
            var h = "kb.ui.help"; var d = "kb.menu.history"; var t = "kb.speak.vigorFabao";
            Check(ModBindingCore.ClaimForDispatch(t, BindingDevice.Gamepad), "临时登记旧柄元气三连代表");
            Check(ModBindingCore.ClearGamepadBinding(t).Ok, "释放旧X三连以便测同键三层");
            Check(ModBindingCore.SetGamepadBinding(h, Pad("B", BindingGesture.Tap)).Ok, "B短按帮助");
            Check(ModBindingCore.SetGamepadBinding(d, Pad("B", BindingGesture.Double)).Ok, "B双击复查");
            Check(ModBindingCore.SetGamepadBinding(t, Pad("B", BindingGesture.Triple)).Ok, "B三连元气");
            var log = new List<(string Id,int At)>();
            ModBindingCore.SetHandler(h,g=>{log.Add(("tap",1000));return true;});
            ModBindingCore.SetHandler(d,g=>{log.Add(("double",1250));return true;});
            ModBindingCore.SetHandler(t,g=>{log.Add(("triple",1450));return true;});
            ModBindingCore.OnGamepadButton("B",true,1000); Check(ModBindingCore.OnGamepadButton("B",false,1050),"首下松开立即被短按消费");
            Eq(string.Join(",",log.Select(x=>x.Id)),"tap","第一下不等待未来");
            ModBindingCore.OnGamepadButton("B",true,1200); Check(ModBindingCore.OnGamepadButton("B",false,1250),"第二下松开立即双击");
            Eq(string.Join(",",log.Select(x=>x.Id)),"tap,double","第二下是询问不是再短按");
            ModBindingCore.OnGamepadButton("B",true,1400); Check(ModBindingCore.OnGamepadButton("B",false,1450),"第三下松开立即三连");
            Eq(string.Join(",",log.Select(x=>x.Id)),"tap,double,triple","三连只在第三下取代前两下");
            ModBindingCore.OnGamepadButton("B",true,1600); Check(ModBindingCore.OnGamepadButton("B",false,1650),"第四下重新从短按");
            Eq(string.Join(",",log.Select(x=>x.Id)),"tap,double,triple,tap","三连后从新组");
        });
        yield return new("S32", "core", "手柄修饰精确匹配：裸Y与RT+Y不互抢；不延迟扫描", () => {
            Reset();
            var h = "kb.ui.help"; var d = "kb.menu.history";
            Check(ModBindingCore.SetGamepadBinding(h, Pad("Y", BindingGesture.Tap, "RT")).Ok, "RT+Y Tap帮助");
            Check(ModBindingCore.SetGamepadBinding(d, Pad("Y", BindingGesture.Double)).Ok, "裸Y Double复查");
            var log = new List<string>(); ModBindingCore.SetHandler(h,g=>{log.Add("help");return true;}); ModBindingCore.SetHandler(d,g=>{log.Add("hist");return true;});
            ModBindingCore.OnGamepadButton("RT",true,100); ModBindingCore.OnGamepadButton("Y",true,130); Check(ModBindingCore.OnGamepadButton("Y",false,180),"带RT修饰的Y触发帮助");
            Eq(string.Join(",",log),"help","修饰命中帮助");
            ModBindingCore.OnGamepadButton("RT",false,220);
            log.Clear(); ModBindingCore.OnGamepadButton("Y",true,1000); ModBindingCore.OnGamepadButton("Y",false,1030); ModBindingCore.OnGamepadButton("Y",true,1100); ModBindingCore.OnGamepadButton("Y",false,1130);
            Eq(string.Join(",",log),"hist","裸Y双击只命中复查，不误触带修饰帮助");
            log.Clear(); ModBindingCore.OnGamepadButton("RT",true,2000); ModBindingCore.OnGamepadButton("Y",true,2030); ModBindingCore.OnGamepadButton("Y",false,2080); ModBindingCore.OnGamepadButton("RT",false,2100);
            Eq(string.Join(",",log),"help","RT+Y只命中帮助，不影响其它");
        });
        yield return new("S33", "core", "半截三连/长按遇失焦、设备重置、重复Down和松开尾沿全部清账", () => {
            Reset(); var h="kb.ui.help"; var d="kb.menu.history";
            Check(ModBindingCore.SetGamepadBinding(h,Pad("B",BindingGesture.Tap)).Ok,"tap"); Check(ModBindingCore.SetGamepadBinding(d,Pad("B",BindingGesture.Double)).Ok,"dbl");
            var log=new List<string>(); ModBindingCore.SetHandler(h,g=>{log.Add("tap");return true;}); ModBindingCore.SetHandler(d,g=>{log.Add("dbl");return true;});
            ModBindingCore.OnGamepadButton("B",true,1000); Check(ModBindingCore.OnGamepadButton("B",false,1050),"首下tap"); Eq(log.Count,1,"一次");
            ModBindingCore.NotifyFocusLost(); log.Clear();
            ModBindingCore.OnGamepadButton("B",false,1100); Eq(log.Count,0,"失焦后迟到松开不动作");
            ModBindingCore.OnGamepadButton("B",true,1200); ModBindingCore.OnGamepadButton("B",true,1210); ModBindingCore.OnGamepadButton("B",false,1250); Eq(string.Join(",",log),"tap","重复Down被去重；失焦清账后不凑双击");
            log.Clear(); ModBindingCore.OnGamepadButton("B",true,1300); ModBindingCore.NotifyGamepadReset("拔线"); ModBindingCore.OnGamepadButton("B",false,1350); ModBindingCore.OnGamepadButton("B",true,1400); ModBindingCore.OnGamepadButton("B",false,1450);
            Eq(string.Join(",",log),"tap","设备重置清历史，不凑双击");
            log.Clear(); ModBindingCore.OnGamepadButton("B",true,2000); ModBindingCore.OnGamepadButton("B",true,2010); ModBindingCore.OnGamepadButton("B",true,2020);
            Eq(log.Count,0,"重复Down不触发");
            Check(ModBindingCore.OnGamepadButton("B",false,2100),"首下仍触发一次"); Eq(string.Join(",",log),"tap","重复只算一次");
        });
        yield return new("S34", "core", "处理器异常按已消费不落到后续；未登记旧动作即使设Handler也不分发", () => {
            Reset(); var log=new List<string>();
            Check(ModBindingCore.SetKeyboardBinding("kb.ui.help",Chord("Seven")).Ok,"设键");
            ModBindingCore.SetHandler("kb.ui.help",g=>throw new InvalidOperationException("adapter boom"));
            Check(ModBindingCore.DispatchKeyboard("Seven",false,false,false),"异常仍已消费"); Eq(log.Count,0,"无其它回调");
            ModBindingCore.ClaimForDispatch("kb.speak.fps",BindingDevice.Keyboard); ModBindingCore.SetHandler("kb.speak.fps",g=>{log.Add("fps");return true;});
            ModBindingCore.Stop(); ModBindingCore.ConfigureStore(Store); ModBindingCore.Start();
            ModBindingCore.SetHandler("kb.speak.fps",g=>{log.Add("fps");return true;});
            Check(!ModBindingCore.DispatchKeyboard("F1",false,false,false),"未Claim旧fps仍由旧路径，不在新核心里分发");
            Eq(log.Count,0,"无重复回调");
            Check(ModBindingCore.ClaimForDispatch("kb.speak.fps",BindingDevice.Keyboard),"登记后");
            Check(ModBindingCore.DispatchKeyboard("F1",false,false,false),"旧键盘代表改走核心"); Eq(log.Count,1,"只一次");
        });
        yield return new("S35", "core", "实际WkConfig事务：旧键往返、保留其它设置、失败不加假成功", () => {
            var path = WkConfig.FilePath;
            string dir = Path.GetDirectoryName(path)!;
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            ModBindingCore.Stop();
            WkConfig.Load();
            WkConfig.SetString("other.note", "保留\"反斜杠\\值"); WkConfig.SetBool("other.flag", true); WkConfig.SetInt("other.int", 37);
            WkConfig.SetString("key.kb.speak.fps", "F8"); WkConfig.SetBool("key.kb.speak.fps.shift", true); WkConfig.SetBool("key.kb.speak.fps.ctrl", false); WkConfig.SetBool("key.kb.speak.fps.alt", false);
            ModBindingCore.ConfigureStore(new WkConfigBindingStore()); ModBindingCore.SetGamepadTypeAProvider(()=>false); ModBindingCore.Start();
            Eq(ModBindingCore.GetLabel("kb.speak.fps",false),"Shift+F8键","真实WkConfig读旧绑定");
            Check(ModBindingCore.ClaimForDispatch("kb.speak.fps",BindingDevice.Keyboard),"登记");
            var r = ModBindingCore.SetKeyboardBinding("kb.speak.fps",Chord("G",ctrl:true)); Check(r.Ok,"真实事务保存成功: "+r.Message);
            Eq(WkConfig.TryGetString("other.note",out var note) ? note : "", "保留\"反斜杠\\值", "其它字符串保留");
            Check(WkConfig.TryGetBool("other.flag",out var flag)&&flag,"其它布尔保留"); Eq(WkConfig.TryGetInt("other.int",0),37,"其它整数保留");
            ModBindingCore.Stop(); WkConfig.Load(); ModBindingCore.ConfigureStore(new WkConfigBindingStore()); ModBindingCore.Start();
            Eq(ModBindingCore.GetLabel("kb.speak.fps",false),"Ctrl+G键","真实WkConfig重载新键");
            Check(ModBindingCore.ClaimForDispatch("kb.speak.fps",BindingDevice.Keyboard),"重设后重新登记");
            Check(ModBindingCore.SetGamepadBinding("kb.ui.help",Pad("B",BindingGesture.Tap)).Ok,"保存手柄");
            string raw = File.ReadAllText(path);
            using (var lockStream = new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)) {
                var fail = ModBindingCore.SetKeyboardBinding("kb.speak.fps",Chord("K"));
                Eq(fail.Code,BindingResultCode.SaveFailed,"文件锁定时必须报失败");
                Eq(ModBindingCore.GetLabel("kb.speak.fps",false),"Ctrl+G键","失败仍然生效值不变");
            }
            Eq(File.ReadAllText(path),raw,"失败后文件字节原样");
            Eq(ModBindingCore.GetLabel("kb.ui.help",true),"B键，单次短按","另一设备绑定仍在");
            ModBindingCore.Stop();
        });
        yield return new("S36", "core", "固定退出键不被新基础吞掉：未录入时Esc/退格/E原样放行", () => {
            Reset();
            var log = new List<string>(); Handler("kb.ui.help", log, "help");
            Check(!ModBindingCore.OnKeyboardKey("Escape", true, false, false, false), "无录入时Esc必须放行旧门");
            Check(!ModBindingCore.OnKeyboardKey("BackSpace", true, false, false, false), "无录入时退格必须放行旧菜单");
            Check(!ModBindingCore.OnKeyboardKey("E", true, false, false, false), "E菜单确认放行");
            Eq(log.Count, 0, "固定键不触发改键动作");
            Eq(ModBindingCore.CaptureInfo.Active, false, "非录入态不会误开");
            ModBindingCore.OnKeyboardKey("Escape", false, false, false, false);
            ModBindingCore.OnKeyboardKey("BackSpace", false, false, false, false);
            ModBindingCore.OnKeyboardKey("E", false, false, false, false);
            // 录入态的Esc/退格取消在S13已验；放行只属于非录入，二者不矛盾。
            Check(ModBindingCore.BeginCapture("kb.ui.help", BindingDevice.Keyboard).Ok, "开记录后Esc才是取消");
            Check(ModBindingCore.OnKeyboardKey("Escape", true, false, false, false), "录入中Esc被取消消费");
            Eq(ModBindingCore.CaptureInfo.Active, false, "录入取消");
        });
    }
}
