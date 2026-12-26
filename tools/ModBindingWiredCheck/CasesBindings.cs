using ArchiveB1;
using WkAccess.BM.UI;
using WkAccess.BM;
using UnrealEngine.InputCore;
using WkAccess.A11yMod;
using WkAccess.A11yMod.Features.Control;

namespace WkAccess.A11y;

/// <summary>
/// AD659-05 的真实接线入口回放。沿用本组既有输入工具的内存 FKey/手柄事件替身，
/// 但链接的是已经接线的 KeyboardPoller/XInputPoller 与正式 ModBindingCore；
/// 六个跨组动作只由本文件的委托适配器顶替，不是生产实现。
/// </summary>
public static partial class Program
{
    sealed class MemoryBindingStore : IBindingStore
    {
        internal readonly Dictionary<string, object> Values = new(StringComparer.Ordinal);
        public bool FailCommit;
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
            if (FailCommit) return false;
            foreach (var kv in changes)
            {
                if (kv.Value == null) Values.Remove(kv.Key);
                else Values[kv.Key] = kv.Value;
            }
            return true;
        }
    }

    static readonly List<(string Id, bool Gamepad)> BindingEvents = new();
    static MemoryBindingStore? BindingStore;

    static CaseDef BindingCore(string id, string title, Action run)
        => new() { Id = id, Title = title, Run = run, WiredOnly = true };

    static void SetupBindingCore(bool typeA = false)
    {
        BindingInput.Stop();
        BindingStore = new MemoryBindingStore();
        ModBindingCore.ConfigureStore(BindingStore);
        ModBindingCore.SetGamepadTypeAProvider(() => typeA);
        BindingEvents.Clear();
    }

    static void BindHandlers()
    {
        foreach (var id in new[] { "kb.item.left", "kb.item.up", "kb.item.right", "kb.item.down", "kb.ui.help", "kb.menu.history" })
            ModBindingCore.SetHandler(id, gamepad => { BindingEvents.Add((id, gamepad)); return true; });
    }

    static ModKeyChord BK(string key, bool shift = false, bool ctrl = false, bool alt = false)
        => new(key, shift ? BindingModifier.Yes : BindingModifier.No, ctrl ? BindingModifier.Yes : BindingModifier.No, alt ? BindingModifier.Yes : BindingModifier.No);
    static ModPadBinding BP(string control, BindingGesture gesture = BindingGesture.Tap, params string[] modifiers)
        => ModPadBinding.Create(control, modifiers, gesture)!;

    static void WireKeysAndPad()
    {
        // 与 ModMain 一样只启动一次。仅测试镜像认领 R3，生产继续由旧入口负责。
        PrepareWired(Stance.Heavy);
        BindingInput.Start();
        ModBindingCore.ClaimForDispatch("kb.camera.recenter", BindingDevice.Gamepad);
        KeyboardPoller.Stop();
        KeyboardPoller.Start();
        Check(KeyboardPoller.Subscribed, "B00", "键盘真实入口必须已订阅同一内存事件集");
        Check(XInputPoller.Subscribed, "B01", "手柄真实入口必须已订阅同一内存事件集");
    }

    static List<CaseDef> BindingOnlyCases() => new()
    {
        BindingCore("W01", "真实键盘入口：旧F1迁移到核心，改F7/清空/恢复各只回调一次", () => {
            SetupBindingCore();
            WireKeysAndPad();
            var log = new List<string>();
            Check(ModBindingCore.ClaimForDispatch("kb.speak.fps", BindingDevice.Keyboard), "W01.01", "组合根登记旧键盘代表");
            ModBindingCore.SetHandler("kb.speak.fps", gamepad => { log.Add("fps:" + (gamepad ? "pad" : "kb")); return true; });
            RawKeyDown(EKeys.F1, 10); RawKeyUp(EKeys.F1, 20);
            Eq(string.Join(",", log), "fps:kb", "W01.02", "改前F1到回调一次");
            Eq(KeyTable.LegacyF1Calls, 0, "W01.02a", "同一下不得落给旧F1旁路");
            Check(ModBindingCore.SetKeyboardBinding("kb.speak.fps", BK("F7")).Ok, "W01.03", "改到F7");
            log.Clear(); RawKeyDown(EKeys.F1, 100); RawKeyUp(EKeys.F1, 110);
            Eq(log.Count, 0, "W01.04", "改后旧F1不得还由旧路径触发");
            RawKeyDown(EKeys.F7, 200); RawKeyUp(EKeys.F7, 210);
            Eq(string.Join(",", log), "fps:kb", "W01.05", "改后F7经核心一次");
            Check(ModBindingCore.ClearKeyboardBinding("kb.speak.fps").Ok, "W01.06", "清空");
            log.Clear(); RawKeyDown(EKeys.F7, 300); RawKeyUp(EKeys.F7, 310);
            Eq(log.Count, 0, "W01.07", "清空后原新键不复活");
            KeyTable.LegacyF1Calls = 0;   // 改键期间测试替身无条件挂着旧F1，重绑到F7的旧F1读数不冒充恢复路径
            Check(ModBindingCore.RestoreKeyboardDefaults().Ok, "W01.08", "恢复默认");
            RawKeyDown(EKeys.F1, 400); RawKeyUp(EKeys.F1, 410);
            Eq(string.Join(",", log), "fps:kb", "W01.09", "恢复后仅F1一次");
            Eq(KeyTable.LegacyF1Calls, 0, "W01.09a", "恢复后核心消费不再落旧路径");
        }),
        BindingCore("W02", "真实键盘入口：六个跨组动作绑定到回调，键盘参数为false且清空不再触发", () => {
            SetupBindingCore();
            WireKeysAndPad();
            BindHandlers();
            var ids = new[] { "kb.item.left", "kb.item.up", "kb.item.right", "kb.item.down", "kb.ui.help", "kb.menu.history" };
            var keys = new[] { EKeys.One, EKeys.Two, EKeys.Three, EKeys.Four, EKeys.Five, EKeys.Six };
            for (int i = 0; i < ids.Length; i++) Check(ModBindingCore.SetKeyboardBinding(ids[i], BK(keys[i].Name)).Ok, "W02.01." + i, "绑定 " + ids[i]);
            for (int i = 0; i < keys.Length; i++) { RawKeyDown(keys[i], 100 + i * 100); RawKeyUp(keys[i], 110 + i * 100); }
            Eq(string.Join("|", BindingEvents.Select(e => e.Id + ":" + e.Gamepad)), string.Join("|", ids.Select(id => id + ":False")), "W02.02", "六个回调按实际键盘路由各一次");
            Check(ModBindingCore.ClearKeyboardBinding("kb.ui.help").Ok, "W02.03", "清帮助");
            BindingEvents.Clear(); RawKeyDown(EKeys.Five, 900); RawKeyUp(EKeys.Five, 910);
            Eq(BindingEvents.Count, 0, "W02.04", "清空后无回调");
            ModBindingCore.SetHandler("kb.item.left", null);
            RawKeyDown(EKeys.One, 1000); RawKeyUp(EKeys.One, 1010);
            Eq(BindingEvents.Count, 0, "W02.05", "解绑处理器后不调用");
        }),
        BindingCore("W03", "真实键盘录入：经入口绑新键、冲突留住原值、失焦取消", () => {
            SetupBindingCore();
            WireKeysAndPad();
            BindHandlers();
            Check(ModBindingCore.BeginCapture("kb.ui.help", BindingDevice.Keyboard).Ok, "W03.01", "进键盘录入");
            RawKeyDown(EKeys.Five, 100); RawKeyUp(EKeys.Five, 110);
            Eq(ModBindingCore.GetLabel("kb.ui.help", false), "Five键", "W03.02", "入口录入保存");
            BindingEvents.Clear(); RawKeyDown(EKeys.Five, 200); RawKeyUp(EKeys.Five, 210);
            Eq(string.Join("|", BindingEvents.Select(e => e.Id + ":" + e.Gamepad)), "kb.ui.help:False", "W03.03", "录入后即时生效一次");
            Check(ModBindingCore.BeginCapture("kb.menu.history", BindingDevice.Keyboard).Ok, "W03.04", "第二次录入");
            RawKeyDown(EKeys.Five, 300); RawKeyUp(EKeys.Five, 310);
            Eq(ModBindingCore.CaptureInfo.LastCode, BindingResultCode.Conflict, "W03.05", "旧键占用冲突");
            Eq(ModBindingCore.CaptureInfo.Active, true, "W03.06", "冲突仍等新键");
            Eq(ModBindingCore.GetLabel("kb.ui.help", false), "Five键", "W03.07", "原绑定保留");
            WkAccess.A11yMod.Patches.StanceGestureGate.AfterApplicationActivationChanged(false);
            Eq(ModBindingCore.CaptureInfo.Active, false, "W03.08", "失焦取消");
        }),
        BindingCore("W04", "真实手柄入口：旧R3双击经核心一次、改键后旧触发为空、恢复只回我方R3", () => {
            SetupBindingCore();
            WireKeysAndPad();
            Check(ModBindingCore.IsClaimedForDispatch("kb.camera.recenter", BindingDevice.Gamepad), "W04.00", "镜像入口已登记旧R3代表");
            // 覆写观察适配器，只记录核心真实回调；原厂入口登记先于本次覆写，见 IsClaimed 校验。
            ModBindingCore.SetHandler("kb.camera.recenter", gamepad => { BindingEvents.Add(("recenter", gamepad)); return true; });
            // 下面直接发 R3 的 FKey；旧入口用它自己的真实 TickCount 时序，两次相隔很短。
            RawKeyDown(EKeys.Gamepad_RightThumbstick, 100); RawKeyUp(EKeys.Gamepad_RightThumbstick, 110);
            Eq(BindingEvents.Count, 0, "W04.01", "第一次R3松开只记时间");
            RawKeyDown(EKeys.Gamepad_RightThumbstick, 150); RawKeyUp(EKeys.Gamepad_RightThumbstick, 170);
            Eq(string.Join("|", BindingEvents.Select(e => e.Id + ":" + e.Gamepad)), "recenter:True", "W04.02", "R3双击默认经核心一次");
            BindingEvents.Clear();
            Check(ModBindingCore.SetGamepadBinding("kb.camera.recenter", BP("Y", BindingGesture.Double)).Ok, "W04.03", "改视角回中到Y双击");
            RawKeyDown(EKeys.Gamepad_RightThumbstick, 200); RawKeyUp(EKeys.Gamepad_RightThumbstick, 210);
            RawKeyDown(EKeys.Gamepad_RightThumbstick, 250); RawKeyUp(EKeys.Gamepad_RightThumbstick, 270);
            Eq(BindingEvents.Count, 0, "W04.04", "改后旧R3不再触发recenter");
            RawKeyDown(EKeys.Gamepad_FaceButton_Top, 300); RawKeyUp(EKeys.Gamepad_FaceButton_Top, 310);
            RawKeyDown(EKeys.Gamepad_FaceButton_Top, 350); RawKeyUp(EKeys.Gamepad_FaceButton_Top, 370);
            Eq(string.Join("|", BindingEvents.Select(e => e.Id + ":" + e.Gamepad)), "recenter:True", "W04.05", "改后Y双击只触发一次");
            BindingEvents.Clear();
            Check(ModBindingCore.ClearGamepadBinding("kb.camera.recenter").Ok, "W04.06", "清空");
            RawKeyDown(EKeys.Gamepad_FaceButton_Top, 400); RawKeyUp(EKeys.Gamepad_FaceButton_Top, 410);
            RawKeyDown(EKeys.Gamepad_FaceButton_Top, 450); RawKeyUp(EKeys.Gamepad_FaceButton_Top, 470);
            Eq(BindingEvents.Count, 0, "W04.07", "清空后Y双击不再recenter");
            Check(ModBindingCore.RestoreGamepadDefaults().Ok, "W04.08", "恢复默认");
            Eq(ModBindingCore.GetLabel("kb.camera.recenter", true), "右摇杆按下R3，连续短按两次", "W04.09", "恢复我方R3双击标签");
            RawKeyDown(EKeys.Gamepad_RightThumbstick, 500); RawKeyUp(EKeys.Gamepad_RightThumbstick, 510);
            RawKeyDown(EKeys.Gamepad_RightThumbstick, 550); RawKeyUp(EKeys.Gamepad_RightThumbstick, 570);
            Eq(string.Join("|", BindingEvents.Select(e => e.Id + ":" + e.Gamepad)), "recenter:True", "W04.10", "恢复后仅一次");
        }),
        BindingCore("W05", "真实手柄数字入口：新动作临时绑B，改清恢复与旧R3互不双发", () => {
            SetupBindingCore();
            WireKeysAndPad();
            BindHandlers();
            Check(ModBindingCore.SetGamepadBinding("kb.ui.help", BP("B", BindingGesture.Tap)).Ok, "W05.01", "帮助临时绑B短按");
            RawKeyDown(EKeys.Gamepad_FaceButton_Right, 100); RawKeyUp(EKeys.Gamepad_FaceButton_Right, 110);
            Eq(string.Join("|", BindingEvents.Select(e => e.Id + ":" + e.Gamepad)), "kb.ui.help:True", "W05.02", "B短按回调一次且参数为手柄");
            RawKeyDown(EKeys.Gamepad_RightThumbstick, 150); RawKeyUp(EKeys.Gamepad_RightThumbstick, 160);
            RawKeyDown(EKeys.Gamepad_RightThumbstick, 180); RawKeyUp(EKeys.Gamepad_RightThumbstick, 190);
            Eq(BindingEvents.Count(e => e.Id == "kb.ui.help"), 1, "W05.03", "旧R3双击不误触帮助");
            BindingEvents.Clear();
            Check(ModBindingCore.ClearGamepadBinding("kb.ui.help").Ok, "W05.04", "清空帮助");
            RawKeyDown(EKeys.Gamepad_FaceButton_Right, 200); RawKeyUp(EKeys.Gamepad_FaceButton_Right, 210);
            Eq(BindingEvents.Count, 0, "W05.05", "清空后B无帮助");
            Check(ModBindingCore.RestoreGamepadDefaults().Ok, "W05.06", "恢复手柄默认");
            Eq(ModBindingCore.GetLabel("kb.ui.help", true), null, "W05.07", "恢复后帮助仍未绑定");
            RawKeyDown(EKeys.Gamepad_FaceButton_Right, 300); RawKeyUp(EKeys.Gamepad_FaceButton_Right, 310);
            Eq(BindingEvents.Count, 0, "W05.08", "恢复后B不抢任何新动作");
        }),
        BindingCore("W06", "真实手柄入口拒绝：恢复默认不抢占L3属性；录入冲突仍留旧值", () => {
            SetupBindingCore();
            WireKeysAndPad();
            BindHandlers();
            var bad = ModBindingCore.SetGamepadBinding("kb.ui.help", BP("L3", BindingGesture.Tap));
            Eq(bad.Code, BindingResultCode.Conflict, "W06.01", "L3短按被属性菜单占用");
            Eq(bad.ConflictActionId, "kb.ui.playerAttr", "W06.02", "念出占用功能ID");
            Eq(ModBindingCore.GetLabel("kb.ui.playerAttr", true), "左摇杆按下L3，单次短按", "W06.03", "原属性菜单体验不变");
            Check(ModBindingCore.SetGamepadBinding("kb.ui.help", BP("B", BindingGesture.Tap)).Ok, "W06.04", "先绑B");
            Check(ModBindingCore.BeginCapture("kb.menu.history", BindingDevice.Gamepad).Ok, "W06.05", "录第二项");
            RawKeyDown(EKeys.Gamepad_FaceButton_Right, 100); RawKeyUp(EKeys.Gamepad_FaceButton_Right, 110);
            ModBindingCore.OnGamepadHeartbeat(MonotonicClock.Now + 1000);
            Eq(ModBindingCore.CaptureInfo.LastCode, BindingResultCode.Conflict, "W06.06", "B冲突");
            Eq(ModBindingCore.CaptureInfo.Active, true, "W06.07", "冲突仍继续等");
            Eq(ModBindingCore.GetLabel("kb.ui.help", true), "B键，单次短按", "W06.08", "旧值保留");
            ModBindingCore.CancelCapture();
        }),
        BindingCore("W07", "真实开门和首条浏览，关闭不穿透", () => {
            SetupBindingCore(); WireKeysAndPad();
            Check(ModBindingCore.SetGamepadBinding("kb.menu.history", BP("B")).Ok, "W07.01","测试临时分配");
            var b = EKeys.Gamepad_FaceButton_Right; var down = EKeys.Gamepad_DPad_Down;
            RawKeyDown(b,10); RawKeyUp(b,20);
            Check(ReviewMode.IsOpen, "W07.02", "松开时开门");
            RawKeyDown(down,30); RawKeyDown(down,31); RawKeyUp(down,40);
            Eq(ReviewMode.Steps,1,"W07.03","第一下有效，自动重复无效");
            RawKeyDown(b,50); RawKeyUp(b,60);
            Check(!ReviewMode.IsOpen, "W07.04","关门尾沿不得重新打开");
            RawKeyDown(b,70); RawKeyUp(b,80);
            Check(ReviewMode.IsOpen, "W07.05","下一次可重开");
            ReviewMode.Toggle();
        }),
        BindingCore("W08","帮助只报首项，翻阅按下沿单次，表内不抢键", () => {
            SetupBindingCore(); WireKeysAndPad();
            var rows = new[] {new PageHelpOffer{Id="a", Key="E", Action="更换"},new PageHelpOffer{Id="b",Key="N",Action="详情"},new PageHelpOffer{Id="c",Key="F",Action="查看"}};
            PageHelpAction.Start(()=>new PageHelpSnapshot{Eligible=true, Context="test", Keyboard=rows, Gamepad=rows});
            Check(ModBindingCore.SetKeyboardBinding("kb.ui.help", BK("Five")).Ok,"W08.01","临时键盘帮助");
            Sim.Speech.Clear(); RawKeyDown(EKeys.Five,10); RawKeyUp(EKeys.Five,20);
            Eq(string.Join("|", Sim.Speech.Select(e=>e.Text)),"E 更换","W08.02","只报首项");
            var down = EKeys.Gamepad_DPad_Down; var back = EKeys.Gamepad_FaceButton_Right;
            RawKeyDown(down,30);RawKeyDown(down,31);RawKeyUp(down,40);
            Eq(string.Join("|", Sim.Speech.Select(e=>e.Text)),"E 更换|N 详情","W08.03","仅向前一次");
            RawKeyDown(back,50);RawKeyUp(back,60);Check(!PageHelpAction.IsOpen,"W08.04","B关闭");
            PadTableRuntime.IsReading=true;PadTableRuntime.Steps=0;
            RawKeyDown(down,70);RawKeyUp(down,80);RawKeyDown(EKeys.Five,90);RawKeyUp(EKeys.Five,100);
            Eq(PadTableRuntime.Steps,2,"W08.05","两次不同设备按键各一次");
            Check(!PageHelpAction.IsOpen,"W08.06","不能在表内开帮助");
            PadTableRuntime.IsReading=false;RawKeyDown(EKeys.Five,110);RawKeyUp(EKeys.Five,120);
            Check(PageHelpAction.IsOpen,"W08.07","表关闭后键盘恢复");
            PageHelpAction.Close();
        }),
        BindingCore("W09","槽位一次、松开复位、按下后换页、确认框守卫", () => {
            SetupBindingCore(); WireKeysAndPad(); QuickSlotAction.Used=0;
            Check(ModBindingCore.SetKeyboardBinding("kb.item.left", BK("One")).Ok,"W09.01","临时槽位");
            RawKeyDown(EKeys.One,10); RawKeyDown(EKeys.One,11); RawKeyUp(EKeys.One,20);
            Eq(QuickSlotAction.Used,1,"W09.02","世界按一次只触发一次");
            Check(!QuickSlotAction.Probe!("kb.item.left").HasValue,"W09.03","松开清账");
            ConfirmSpeaker.IsHandling=true;RawKeyDown(EKeys.One,30);RawKeyUp(EKeys.One,40);ConfirmSpeaker.IsHandling=false;
            Eq(QuickSlotAction.Used,1,"W09.04","确认框不触发");
            Check(ModBindingCore.SetGamepadBinding("kb.menu.history", BP("B")).Ok,"W09.05","临时手柄复查");
            RawKeyDown(EKeys.Gamepad_FaceButton_Right,50); GameState.IsBattleMainShowing=false;
            RawKeyUp(EKeys.Gamepad_FaceButton_Right,60); GameState.IsBattleMainShowing=true;
            Check(!ReviewMode.IsOpen,"W09.06","跨页不得开门");
        }),
        BindingCore("W10","组合顺序、跨布局占用、长短按边界", () => {
            SetupBindingCore(); WireKeysAndPad();BindHandlers();
            Check(ModBindingCore.SetGamepadBinding("kb.ui.help",BP("A",BindingGesture.Tap,"Y")).Ok,"W10.01","Y加A");
            var y=EKeys.Gamepad_FaceButton_Top;var a=EKeys.Gamepad_FaceButton_Bottom;
            GameState.IsBattleMainShowing=false;
            RawKeyDown(y,10);RawKeyDown(a,20);RawKeyUp(y,30);RawKeyUp(a,40);
            RawKeyDown(y,50);RawKeyDown(a,60);RawKeyUp(a,70);RawKeyUp(y,80);
            Eq(string.Join("|", BindingEvents.Select(e=>e.Id)),"kb.ui.help|kb.ui.help","W10.02","任意松开顺序一次");
            GameState.IsBattleMainShowing=true;
            Eq(ModBindingCore.SetGamepadBinding("kb.ui.help",BP("RB")).Code,BindingResultCode.Conflict,"W10.03","预防另一种布局的状态键重叠");
            foreach (string id in new[]{"kb.scan.interact","kb.route.repath","kb.scan.building","kb.teleport.landmark","kb.stance.heavy"}) {
                ModBindingCore.ClaimForDispatch(id,BindingDevice.Gamepad);
                ModBindingCore.SetHandler(id,pad=>{if(id=="kb.teleport.landmark")return false;BindingEvents.Add((id,pad));return true;});
            }
            BindingEvents.Clear();
            void Press(string s,long t,long d){ModBindingCore.OnGamepadButton(s,true,t);ModBindingCore.OnGamepadButton(s,false,t+d);}
            Press("Right",1000,401);Press("Right",2000,499);Press("Right",3000,500);
            Press("L3",4000,20);Press("L3",4450,20);Press("Left",5000,20);Press("Up",5050,20);Press("Left",5100,20);Press("Left",5200,20);
            Eq(string.Join("|",BindingEvents.Select(e=>e.Id)),"kb.scan.interact|kb.scan.interact|kb.route.repath|kb.scan.building|kb.scan.building|kb.scan.building","W10.04","方向不串，未锁双击继续扫");
        }),
    };
}
