using WkAccess.A11yMod;
using WkAccess.BM;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;
using UnrealEngine.InputCore;

namespace WkAccess.A11y;

public static partial class Program
{
    static IEnumerable<CaseDef> WiredCases()
    {
        yield return new CaseDef { Id = "H01", WiredOnly = true, Title = "改键目录增量：八个稳定ID、默认键盘沿用、手柄默认空、标签可读", Run = () => {
            Setup();
            var ids = BindingHold.AllIds;
            Eq(ids.Length, 8, "H01.01", "分组约定八个稳定 ID");
            foreach (var id in ids)
            {
                var a = ModBindingCore.Actions.SingleOrDefault(x => x.Id == id);
                Check(a != null, "H01.02", "目录存在 " + id);
                Eq((a!.SupportsKeyboard, a.SupportsGamepad, a.DefaultGamepadA, a.DefaultGamepadB), (true, true, null, null), "H01.03", id + " 两设备可录入且手柄默认空");
                Check(BindingHold.IsContinuous(id), "H01.04", "IsContinuous " + id);
                Eq(Lbl(id, true), null, "H01.05", id + " 手柄标签未绑定");
            }
            Check(!BindingHold.IsContinuous("kb.camera.recenter") && !BindingHold.IsContinuous("kb.menu.history"), "H01.06", "回中/历史等非持续动作不误标");
            Eq(Lbl(BindingHold.CameraLeft), "方向左键", "H01.07", "左转默认沿用方向左键");
            Eq(Lbl(BindingHold.CameraRight), "方向右键", "H01.08", "右转默认沿用方向右键");
            Eq(Lbl(BindingHold.CameraUp), "方向上键", "H01.09", "上转默认沿用方向上键");
            Eq(Lbl(BindingHold.CameraDown), "方向下键", "H01.10", "下转默认沿用方向下键");
            Eq(Lbl(BindingHold.MouseLeft), "J键", "H01.11", "左键默认沿用 J");
            Eq(Lbl(BindingHold.MouseRight), "K键", "H01.12", "右键默认沿用 K");
            Eq(Lbl(BindingHold.LeftShift), null, "H01.13", "模拟左 Shift 默认空");
            Eq(Lbl(BindingHold.LeftCtrl), null, "H01.14", "模拟左 Ctrl 默认空");
            Eq(ModBindingCore.Actions.Count(a => a.SupportsKeyboard && a.DefaultKeyboard != null), 36, "H01.15", "28个原默认、路标与试听、6个持续动作");
        } };

        yield return new CaseDef { Id = "H02", WiredOnly = true, Title = "真实键盘入口四向：按下即开始、按住连续帧转、松开当拍停且无残留", Run = () => {
            Setup();
            var dirs = new[] {
                (Key: EKeys.Left, Id: BindingHold.CameraLeft, Pitch: false, Positive: false),
                (Key: EKeys.Right, Id: BindingHold.CameraRight, Pitch: false, Positive: true),
                (Key: EKeys.Up, Id: BindingHold.CameraUp, Pitch: true, Positive: false),
                (Key: EKeys.Down, Id: BindingHold.CameraDown, Pitch: true, Positive: true),
            };
            int n = 0;
            foreach (var d in dirs)
            {
                n++;
                Sim.YawInputs.Clear(); Sim.PitchInputs.Clear();
                RawDown(d.Key);
                Check(BindingHold.IsHeld(d.Id), $"H02.{n}.1", d.Id + " 按下沿立即有归属");
                TickAfter(); TickAfter();
                var list = d.Pitch ? Sim.PitchInputs : Sim.YawInputs;
                Check(list.Count > 0 && list.Any(v => d.Positive ? v > 0 : v < 0) && list.All(v => d.Positive ? v >= 0 : v <= 0), $"H02.{n}.2", d.Id + " 按住时实际连续向正确方向加输入；got=[" + string.Join(",", list) + "]");
                RawUp(d.Key);
                Check(!BindingHold.IsHeld(d.Id), $"H02.{n}.3", d.Id + " 松开沿立即撤归属");
                var after = (d.Pitch ? Sim.PitchInputs : Sim.YawInputs).Count;
                TickAfter(35);
                Eq((d.Pitch ? Sim.PitchInputs : Sim.YawInputs).Count, after, $"H02.{n}.4", d.Id + " 松开后的下一拍不再加输入");
            }
            Eq(BindingHold.ActiveClaimCount, 0, "H02.99", "四向全部松开无残留");
        } };

        yield return new CaseDef { Id = "H03", WiredOnly = true, Title = "真实键盘 J/K：只保留一条来源，按下一次/重复无重发/独立松开不互停/不落旧J旁路", Run = () => {
            Setup();
            RawDown(EKeys.J);
            Check(BindingHold.IsHeld(BindingHold.MouseLeft), "H03.01", "J 映射到左键持续动作");
            Eq(MouseCount("LD"), 1, "H03.02", "ONE_MOUSE_DOWN_PER_PHYSICAL：物理 J 只发一次左键按下");
            Eq(KeyTable.Downs, 0, "H03.03", "新核心已消费，不落到旧 J 路径");
            RawDown(EKeys.J);
            Eq(MouseCount("LD"), 1, "H03.04", "系统重复按下不重发");
            RawDown(EKeys.K);
            Check(BindingHold.IsHeld(BindingHold.MouseRight), "H03.05", "K 独立开始右键");
            Eq(MouseCount("RD"), 1, "H03.06", "右键按下一次");
            RawUp(EKeys.J);
            Check(!BindingHold.IsHeld(BindingHold.MouseLeft) && BindingHold.IsHeld(BindingHold.MouseRight), "H03.07", "松 J 只停左键，K 仍按");
            Eq(MouseCount("LU") + "/" + MouseCount("RU"), "1/0", "H03.08", "只发左键抬起，不误动右键");
            RawUp(EKeys.K);
            Eq(MouseCount("RU"), 1, "H03.09", "松 K 发右键抬起一次");
            Check(!BindingHold.Release(false, "J") && !BindingHold.Release(false, "K"), "H03.10", "迟到尾沿不再命中");
            Eq(MouseCount("LD") + MouseCount("RD") + MouseCount("LU") + MouseCount("RU"), 4, "H03.11", "全程恰两次按下两次松开");
        } };

        yield return new CaseDef { Id = "H04", WiredOnly = true, Title = "真实键盘右Shift/右Ctrl：旧配置关闭时按新绑定模拟左修饰", Run = () => {
            Setup();
            Store.Values["battle.rightSideKeys"] = false;
            ModBindingCore.Reload();
            SetModifierVk(VK_SHIFT, true); RawDown(EKeys.RightShift);
            SetModifierVk(VK_SHIFT, false); RawUp(EKeys.RightShift);
            SetModifierVk(VK_CONTROL, true); RawDown(EKeys.RightControl);
            SetModifierVk(VK_CONTROL, false); RawUp(EKeys.RightControl);
            Eq(KeyOut.Count, 0, "H04.empty", "未绑定时右 Shift 和右 Ctrl 均不模拟");
            Check(SetKb(BindingHold.LeftShift, BK("RightShift", shift: true)).Ok, "H04.bindShift", "手动绑定右 Shift");
            Check(SetKb(BindingHold.LeftCtrl, BK("RightControl", ctrl: true)).Ok, "H04.bindCtrl", "手动绑定右 Ctrl");
            SetModifierVk(VK_SHIFT, true); RawDown(EKeys.RightShift);
            Check(BindingHold.IsHeld(BindingHold.LeftShift), "H04.03", "绑定后右Shift开始");
            Eq(string.Join(",", KeyOut), "ShiftDown", "H04.04", "发一次LeftShift按下");
            RawDown(EKeys.RightShift);
            Eq(KeyCount("ShiftDown"), 1, "H04.05", "系统重复不重发");
            SetModifierVk(VK_SHIFT, false); RawUp(EKeys.RightShift);
            Check(!BindingHold.IsHeld(BindingHold.LeftShift) && !BindingHold.IsHeld(BindingHold.LeftCtrl), "H04.06", "松开右 Shift 不误触右 Ctrl");
            Eq(KeyCount("ShiftUp") + "/" + KeyCount("CtrlUp"), "1/0", "H04.07", "只抬LeftShift");
            SetModifierVk(VK_CONTROL, true); RawDown(EKeys.RightControl);
            Check(BindingHold.IsHeld(BindingHold.LeftCtrl), "H04.08", "右Ctrl独立开始");
            Eq(KeyCount("CtrlDown"), 1, "H04.09", "发一次LeftCtrl按下");
            SetModifierVk(VK_CONTROL, false); RawUp(EKeys.RightControl);
            Check(!BindingHold.IsHeld(BindingHold.LeftCtrl), "H04.10", "松右Ctrl停");
            Eq(string.Join(",", KeyOut), "ShiftDown,ShiftUp,CtrlDown,CtrlUp", "H04.11", "左右修饰输出严格配平");
            var letter = new FKey("L");
            Check(SetKb(BindingHold.LeftCtrl, BK("L")).Ok, "H04.L1", "改绑到 L");
            ModBindingCore.Reload();
            SetModifierVk(VK_CONTROL, true); RawDown(EKeys.RightControl);
            SetModifierVk(VK_CONTROL, false); RawUp(EKeys.RightControl);
            Eq(KeyOut.Count, 4, "H04.L2", "重载后旧键已失效");
            RawDown(letter); RawUp(letter);
            Eq(string.Join(",", KeyOut), "ShiftDown,ShiftUp,CtrlDown,CtrlUp,CtrlDown,CtrlUp", "H04.L3", "L 按下和松开各发一次");
            RawDown(letter);
            Check(ClearKb(BindingHold.LeftCtrl).Ok, "H04.L4", "按住 L 时清空绑定");
            Eq((KeyCount("CtrlDown"), KeyCount("CtrlUp")), (3, 3), "H04.L5", "清空立即释放左 Ctrl");
            RawUp(letter); RawDown(letter); RawUp(letter);
            Eq(KeyOut.Count, 8, "H04.L6", "清空后不触发，迟到松开不重复释放");
            Check(SetKb(BindingHold.LeftCtrl, BK("L")).Ok, "H04.L7", "重新绑定 L");
            RawDown(letter);
            GameWindow.Foreground = false; TickFrame();
            Eq((KeyCount("CtrlDown"), KeyCount("CtrlUp")), (4, 4), "H04.L8", "失焦释放左 Ctrl");
            GameWindow.Foreground = true; RawUp(letter);
            Check(RestoreKb().Ok, "H04.12", "恢复键盘默认");
            Eq(Lbl(BindingHold.LeftShift), null, "H04.13", "恢复后模拟左 Shift 未绑定");
            Eq(Lbl(BindingHold.LeftCtrl), null, "H04.14", "恢复后模拟左 Ctrl 未绑定");
        } };

        yield return new CaseDef { Id = "H06", WiredOnly = true, Title = "真实手柄入口：A临时绑左转，按下即转、松开停；录入前默认全空", Run = () => {
            Setup();
            Check(SetPad(BindingHold.CameraLeft, BP("A")).Ok, "H06.01", "A临时绑左转，连续且无冲突");
            Eq(Lbl(BindingHold.CameraLeft, true), "A键，按住到松开", "H06.02", "手柄标签显示按住到松开");
            RawDown(EKeys.Gamepad_FaceButton_Bottom);
            Check(BindingHold.IsHeld(BindingHold.CameraLeft), "H06.03", "手柄A按下沿立即开始");
            TickAfter(); TickAfter();
            Check(Sim.YawInputs.Count > 0 && Sim.YawInputs.Any(v => v < 0) && Sim.YawInputs.All(v => v <= 0), "H06.04", "按住帧泵实际左转；got=[" + string.Join(",", Sim.YawInputs) + "]");
            RawUp(EKeys.Gamepad_FaceButton_Bottom);
            Check(!BindingHold.IsHeld(BindingHold.CameraLeft), "H06.05", "手柄A松开沿立即停");
            Sim.YawInputs.Clear(); TickAfter(35);
            Eq(Sim.YawInputs.Count, 0, "H06.06", "手柄松开后下一拍零输入");
            Check(KeyOut.Count == 0 && MouseOut.Count == 0, "H06.07", "不误触鼠标/右修饰输出");
        } };

        yield return new CaseDef { Id = "H07", WiredOnly = true, Title = "手柄持续键不是500毫秒一次性：按下立即有效，按住跨过长按阈值仍持续", Run = () => {
            Setup();
            Check(SetPad(BindingHold.CameraRight, BP("B")).Ok, "H07.01", "B临时绑右转");
            Eq(Lbl(BindingHold.CameraRight, true), "B键，按住到松开", "H07.02", "CONTINUOUS_NOT_500MS_HOLD：标签不是长按500毫秒");
            RawDown(EKeys.Gamepad_FaceButton_Right);
            Check(BindingHold.IsHeld(BindingHold.CameraRight), "H07.03", "CONTINUOUS_NOT_500MS_HOLD：按下沿立即开始，不等500ms");
            TickAfter(); TickAfter();
            Check(Sim.YawInputs.Count > 0 && Sim.YawInputs.Any(v => v > 0) && Sim.YawInputs.All(v => v >= 0), "H07.04", "按住立即右转");
            long at = MonotonicClock.Now;
            ModBindingCore.OnGamepadHeartbeat(at + 900, BindingContext.World);
            Check(BindingHold.IsHeld(BindingHold.CameraRight), "H07.05", "跨过500/900毫秒心跳仍保持同一笔持续归属");
            Sim.YawInputs.Clear(); TickAfter(35);
            Check(Sim.YawInputs.Count > 0 && Sim.YawInputs.Any(v => v > 0) && Sim.YawInputs.All(v => v >= 0), "H07.06", "跨阈值后仍持续转，不变成一次性");
            RawUp(EKeys.Gamepad_FaceButton_Right);
            Check(!BindingHold.IsHeld(BindingHold.CameraRight), "H07.07", "真正松手才停");
            Sim.YawInputs.Clear(); TickAfter(35);
            Eq(Sim.YawInputs.Count, 0, "H07.08", "松开后不再转");
        } };

        yield return new CaseDef { Id = "H08", WiredOnly = true, Title = "手柄 RT+A 组合：按住真实两边沿；先松修饰或主键都停，重复/迟到沿无残留", Run = () => {
            Setup();
            Check(SetPad(BindingHold.CameraLeft, BPG("A", BindingHoldRules.ContinuousGesture, "RT")).Ok, "H08.01", "RT+A 绑左转");
            Check(BindingHold.IsContinuous(BindingHold.CameraLeft), "H08.02", "动作仍为持续");
            BindingInput.Tick(false, true);
            Eq(BindingHold.ActiveClaimCount, 0, "H08.03", "只按修饰RT不启动");
            RawDown(EKeys.Gamepad_FaceButton_Bottom);
            Check(BindingHold.IsHeld(BindingHold.CameraLeft), "H08.04", "RT已按后再按A开始");
            TickAfter(); TickAfter();
            Check(Sim.YawInputs.Count > 0 && Sim.YawInputs.Any(v => v < 0) && Sim.YawInputs.All(v => v <= 0), "H08.05", "组合按住左转");
            BindingInput.Tick(false, false);
            Check(!BindingHold.IsHeld(BindingHold.CameraLeft), "H08.06", "先松修饰RT立即停");
            Sim.YawInputs.Clear(); TickAfter(35);
            Eq(Sim.YawInputs.Count, 0, "H08.07", "修饰先松后零输入");
            RawUp(EKeys.Gamepad_FaceButton_Bottom);
            Check(!BindingHold.Release(true, "A") && !BindingHold.Release(true, "RT"), "H08.08", "迟到尾沿无归属");
            BindingInput.Tick(false, true);
            RawDown(EKeys.Gamepad_FaceButton_Bottom);
            Check(BindingHold.IsHeld(BindingHold.CameraLeft), "H08.09", "第二轮组合开始");
            RawUp(EKeys.Gamepad_FaceButton_Bottom);
            Check(!BindingHold.IsHeld(BindingHold.CameraLeft), "H08.10", "先松主键A立即停");
            BindingInput.Tick(false, false);
            Check(BindingHold.ActiveClaimCount == 0, "H08.11", "之后松修饰不残留");
            Eq(MouseOut.Count + KeyOut.Count, 0, "H08.12", "无额外输出");
        } };

        yield return new CaseDef { Id = "H09", WiredOnly = true, Title = "真实手柄两方向同按独立：A左+B右，先松一边另一边继续转", Run = () => {
            Setup();
            Check(SetPad(BindingHold.CameraLeft, BP("A")).Ok && SetPad(BindingHold.CameraRight, BP("B")).Ok, "H09.01", "A左、B右分别绑定");
            RawDown(EKeys.Gamepad_FaceButton_Bottom);
            RawDown(EKeys.Gamepad_FaceButton_Right);
            Eq(BindingHold.ClaimCount(BindingHold.CameraLeft) + "/" + BindingHold.ClaimCount(BindingHold.CameraRight), "1/1", "H09.02", "两方向独立归属");
            TickAfter(); TickAfter();
            Check(Sim.YawInputs.Any(v => v < 0) && Sim.YawInputs.Any(v => v > 0), "H09.03", "同拍同时有左转和右转输入");
            RawUp(EKeys.Gamepad_FaceButton_Bottom);
            Check(!BindingHold.IsHeld(BindingHold.CameraLeft) && BindingHold.IsHeld(BindingHold.CameraRight), "H09.04", "松A只停左，右仍按");
            Sim.YawInputs.Clear(); TickAfter(35);
            Check(Sim.YawInputs.Count > 0 && Sim.YawInputs.All(v => v > 0), "H09.05", "松左后下一拍仅右转");
            RawUp(EKeys.Gamepad_FaceButton_Right);
            Sim.YawInputs.Clear(); TickAfter(35);
            Eq(Sim.YawInputs.Count + BindingHold.ActiveClaimCount, 0, "H09.06", "全松后停转且零残留");
        } };

        yield return new CaseDef { Id = "H10", WiredOnly = true, Title = "真实两设备同按左键动作：J与手柄A只发一次左键，释放顺序保持引用", Run = () => {
            Setup();
            Check(SetPad(BindingHold.MouseLeft, BP("A")).Ok, "H10.01", "手柄 A 同绑左键动作");
            RawDown(EKeys.J);
            RawDown(EKeys.Gamepad_FaceButton_Bottom);
            Eq((BindingHold.ClaimCount(BindingHold.MouseLeft), MouseCount("LD")), (2, 1), "H10.02", "两设备归属2笔，输出按下仅1次");
            RawUp(EKeys.J);
            Check(BindingHold.IsHeld(BindingHold.MouseLeft), "H10.03", "先松键盘仍保持");
            Eq(MouseCount("LU"), 0, "H10.04", "非最后释放不抬起");
            RawUp(EKeys.Gamepad_FaceButton_Bottom);
            Check(!BindingHold.IsHeld(BindingHold.MouseLeft), "H10.05", "再松手柄才停");
            Eq(MouseCount("LU"), 1, "H10.06", "只抬起一次");
            RawDown(EKeys.Gamepad_FaceButton_Bottom); RawDown(EKeys.J);
            Check(BindingHold.ClaimCount(BindingHold.MouseLeft)==2, "H10.07", "反向手柄先按键盘并入");
            RawUp(EKeys.Gamepad_FaceButton_Bottom);
            Check(BindingHold.IsHeld(BindingHold.MouseLeft), "H10.08", "松手柄仍由J保持");
            RawUp(EKeys.J);
            Eq((BindingHold.ActiveClaimCount, MouseCount("LD"), MouseCount("LU")), (0, 2, 2), "H10.09", "反向也精确配平");
        } };

        yield return new CaseDef { Id = "H11", WiredOnly = true, Title = "手柄RT扳机转接：键盘左键动作临时绑RT，按下立即、重复不重发、松开即停", Run = () => {
            Setup();
            Check(SetPad(BindingHold.MouseLeft, BP("RT")).Ok, "H11.01", "RT 临时绑鼠标左键持续动作");
            BindingInput.Tick(false, true);
            Eq((BindingHold.ClaimCount(BindingHold.MouseLeft), MouseCount("LD")), (1, 1), "H11.02", "RT按下沿立即开始并输出一次");
            BindingInput.Tick(false, true);
            Eq(MouseCount("LD"), 1, "H11.03", "同一RT保持不重发");
            BindingInput.Tick(false, false);
            Eq((BindingHold.ActiveClaimCount, MouseCount("LU")), (0, 1), "H11.04", "RT松开沿立即停止并抬一次");
            BindingInput.Tick(false, false);
            Eq(MouseCount("LU"), 1, "H11.05", "重复松开空操作");
        } };

        yield return new CaseDef { Id = "H12", WiredOnly = true, Title = "真实键盘录入持续动作：F7单击确定；Ctrl+F7组合确定；录入那一下不启动动作", Run = () => {
            Setup();
            Check(ModBindingCore.BeginCapture(BindingHold.CameraLeft, BindingDevice.Keyboard).Ok, "H12.01", "进入左转键盘录入");
            RawDown(EKeys.F7);
            Check(!ModBindingCore.CaptureInfo.Active, "H12.02", "按主键F7即完成录入");
            Eq(Lbl(BindingHold.CameraLeft), "F7键", "H12.03", "左转改键为F7");
            Check(!BindingHold.IsHeld(BindingHold.CameraLeft), "H12.04", "录入这一下不启动持续动作");
            RawUp(EKeys.F7);
            RawDown(EKeys.F7);
            Check(BindingHold.IsHeld(BindingHold.CameraLeft), "H12.05", "改好后再次按F7才开始");
            RawUp(EKeys.F7);
            Check(!BindingHold.IsHeld(BindingHold.CameraLeft), "H12.06", "F7松开停止");

            Check(ModBindingCore.BeginCapture(BindingHold.CameraUp, BindingDevice.Keyboard).Ok, "H12.07", "进入上转录入");
            SetModifierVk(VK_CONTROL, true); RawDown(EKeys.LeftControl);
            Check(ModBindingCore.CaptureInfo.Active, "H12.08", "单按Ctrl仍等主键");
            RawDown(EKeys.F7);
            Check(!ModBindingCore.CaptureInfo.Active, "H12.09", "Ctrl+F7组合完成");
            Eq(Lbl(BindingHold.CameraUp), "Ctrl+F7键", "H12.10", "上转改键 Ctrl+F7");
            RawUp(EKeys.F7); SetModifierVk(VK_CONTROL, false); RawUp(EKeys.LeftControl);
            Check(BindingHold.ActiveClaimCount == 0, "H12.11", "录入流程未启动任何持续动作");
        } };

        yield return new CaseDef { Id = "H13", WiredOnly = true, Title = "真实录入冲突保留旧值并继续等；换自由组合才提交", Run = () => {
            Setup();
            Check(ModBindingCore.BeginCapture(BindingHold.CameraUp, BindingDevice.Keyboard).Ok, "H13.01", "进入上转录入");
            RawDown(EKeys.Left);
            Check(ModBindingCore.CaptureInfo.Active, "H13.02", "占用方向左被拒后仍在录入");
            Eq(ModBindingCore.CaptureInfo.LastCode, BindingResultCode.Conflict, "H13.03", "返回冲突");
            Eq(Lbl(BindingHold.CameraUp), "方向上键", "H13.04", "旧绑定未被覆盖");
            RawUp(EKeys.Left);
            RawDown(EKeys.F7);
            Check(!ModBindingCore.CaptureInfo.Active, "H13.05", "改装空闲F7后提交");
            Eq(Lbl(BindingHold.CameraUp), "F7键", "H13.06", "新绑定生效");
            RawUp(EKeys.F7);
        } };

        yield return new CaseDef { Id = "H14", WiredOnly = true, Title = "真实键盘录入单独右Shift：先松开才提交，标签不重复Shift前缀，随后该键可按住左转", Run = () => {
            Setup();
            Eq(Lbl(BindingHold.LeftShift), null, "H14.01", "右 Shift 未被默认占用");
            Check(ModBindingCore.BeginCapture(BindingHold.CameraLeft, BindingDevice.Keyboard).Ok, "H14.02", "进入左转录入");
            SetModifierVk(VK_SHIFT, true); RawDown(EKeys.RightShift);
            Check(ModBindingCore.CaptureInfo.Active, "H14.03", "右Shift按下暂不结单，等确认单独修饰或组合");
            RawUp(EKeys.RightShift); SetModifierVk(VK_SHIFT, false);
            Check(!ModBindingCore.CaptureInfo.Active, "H14.04", "松开右Shift且未按主键，提交单独修饰键");
            Eq(Lbl(BindingHold.CameraLeft), "右Shift键", "H14.05", "标签为右Shift键而非Shift+右Shift");
            SetModifierVk(VK_SHIFT, true); RawDown(EKeys.RightShift);
            Check(BindingHold.IsHeld(BindingHold.CameraLeft), "H14.06", "改后单独右Shift真正开始左转");
            TickAfter(); TickAfter();
            Check(Sim.YawInputs.Any(v => v < 0), "H14.07", "右Shift持续左转有效");
            RawUp(EKeys.RightShift); SetModifierVk(VK_SHIFT, false);
            Check(!BindingHold.IsHeld(BindingHold.CameraLeft), "H14.08", "松开右Shift停止");
        } };

        yield return new CaseDef { Id = "H16", WiredOnly = true, Title = "真实手柄录入持续键：A单击松开提交；RT+B组合释放得B主RT修饰；跨500ms不自动结单", Run = () => {
            Setup();
            Check(ModBindingCore.BeginCapture(BindingHold.CameraLeft, BindingDevice.Gamepad).Ok, "H16.01", "进入左转手柄录入");
            RawDown(EKeys.Gamepad_FaceButton_Bottom);
            Check(ModBindingCore.CaptureInfo.Active, "H16.02", "按下A仍等松开");
            ModBindingCore.OnGamepadHeartbeat(MonotonicClock.Now + 900, BindingContext.World);
            Check(ModBindingCore.CaptureInfo.Active, "H16.03", "按住A跨过500/900ms不当作一次性长按而结单");
            RawUp(EKeys.Gamepad_FaceButton_Bottom);
            Check(!ModBindingCore.CaptureInfo.Active, "H16.04", "松开A提交");
            Eq(Lbl(BindingHold.CameraLeft, true), "A键，按住到松开", "H16.05", "手柄标签按住到松开");
            Check(!BindingHold.IsHeld(BindingHold.CameraLeft), "H16.06", "录入的按下松开未启动动作");

            Check(ModBindingCore.BeginCapture(BindingHold.CameraUp, BindingDevice.Gamepad).Ok, "H16.07", "进入上转手柄组合录入");
            BindingInput.Tick(false, true);
            Check(ModBindingCore.CaptureInfo.Active, "H16.08", "仅按RT作修饰仍等主键");
            RawDown(EKeys.Gamepad_FaceButton_Right);
            Check(ModBindingCore.CaptureInfo.Active, "H16.09", "RT+B同时按住未全松尚不结单");
            RawUp(EKeys.Gamepad_FaceButton_Right);
            Check(ModBindingCore.CaptureInfo.Active, "H16.10", "先松B仍等最后RT松开");
            BindingInput.Tick(false, false);
            Check(!ModBindingCore.CaptureInfo.Active, "H16.11", "全释放提交组合");
            Eq(Lbl(BindingHold.CameraUp, true), "RT扳机加B键，按住到松开", "H16.12", "组合主键B、修饰RT、持续手势显示正确");
            Check(BindingHold.ActiveClaimCount == 0, "H16.13", "整个录入流程无持续动作被误启动");
        } };

        yield return new CaseDef { Id = "H17", WiredOnly = true, Title = "手柄冲突规则：持续键拒绝同主控普通手势及其它持续项；清空后可再用", Run = () => {
            Setup();
            var c1 = SetPad(BindingHold.CameraLeft, BP("Left"));
            Eq(c1.Code, BindingResultCode.Conflict, "H17.01", "持续左转绑十字键左被原同键手势占用拒绝");
            Eq(Lbl(BindingHold.CameraLeft, true), null, "H17.02", "冲突不改原绑定");
            Check(SetPad(BindingHold.CameraLeft, BP("A")).Ok, "H17.03", "改装空闲A成功");
            var c2 = SetPad("kb.ui.help", BPG("A", BindingGesture.Tap));
            Eq(c2.Code, BindingResultCode.Conflict, "H17.04", "旧普通动作改绑同主键A被持续键占用拒绝");
            Eq(c2.ConflictActionId, BindingHold.CameraLeft, "H17.05", "提示占用功能为手动左转");
            Check(Lbl("kb.ui.help", true) == null, "H17.06", "帮助原值未覆盖");
            Eq(SetPad(BindingHold.CameraRight, BP("A")).Code, BindingResultCode.Conflict, "H17.07", "另一持续动作同主键也被拒");
            Eq(SetPad(BindingHold.CameraRight, BPG("A", BindingHoldRules.ContinuousGesture, "RT")).Code, BindingResultCode.Conflict, "H17.08", "同主键不同修饰持续项也不可共存");
            Check(ClearPad(BindingHold.CameraLeft).Ok, "H17.09", "清空占用项");
            Check(SetPad("kb.ui.help", BPG("A", BindingGesture.Tap)).Ok, "H17.10", "清空后旧普通手势可正常使用A");
        } };

        yield return new CaseDef { Id = "H18", WiredOnly = true, Title = "真实键盘按住期间改绑：立即补释放旧动作一次，旧键不再触发，新键可用", Run = () => {
            Setup();
            RawDown(EKeys.J);
            Check(BindingHold.IsHeld(BindingHold.MouseLeft), "H18.01", "J 已开始左键");
            Check(SetKb(BindingHold.MouseLeft, BK("F7")).Ok, "H18.02", "按住期间改绑到F7成功");
            Check(!BindingHold.IsHeld(BindingHold.MouseLeft), "H18.03", "REBIND_RELEASES_OLD_CLAIM：改绑立即撤旧归属");
            Eq(MouseCount("LU"), 1, "H18.04", "REBIND_RELEASES_OLD_CLAIM：立即补旧动作抬起一次");
            RawUp(EKeys.J);
            Eq(MouseCount("LU"), 1, "H18.05", "迟到松旧键不重复抬");
            RawDown(EKeys.J);
            Check(!BindingHold.IsHeld(BindingHold.MouseLeft), "H18.06", "旧J此后不得再开始");
            Eq(MouseCount("LD"), 1, "H18.07", "旧键零新按下");
            RawUp(EKeys.J);
            RawDown(EKeys.F7);
            Check(BindingHold.IsHeld(BindingHold.MouseLeft), "H18.08", "新F7按下开始");
            RawUp(EKeys.F7);
            Check(!BindingHold.IsHeld(BindingHold.MouseLeft) && MouseCount("LD") == 2 && MouseCount("LU") == 2, "H18.09", "新键完整一轮且全局配平");
        } };

        yield return new CaseDef { Id = "H19", WiredOnly = true, Title = "清空/恢复只影响本设备；同一动作两设备归属按各自旧绑定独立释放", Run = () => {
            Setup();
            Check(SetPad(BindingHold.CameraLeft, BP("A")).Ok, "H19.01", "手柄A临时绑左转");
            RawDown(EKeys.Left); RawDown(EKeys.Gamepad_FaceButton_Bottom);
            Eq(BindingHold.ClaimCount(BindingHold.CameraLeft), 2, "H19.02", "键盘Left和手柄A同动作两笔归属");
            Check(ClearPad(BindingHold.CameraLeft).Ok, "H19.03", "只清手柄绑定");
            Check(BindingHold.IsHeld(BindingHold.CameraLeft) && BindingHold.ClaimCount(BindingHold.CameraLeft) == 1, "H19.04", "仅撤手柄归属，键盘仍按");
            Check(Lbl(BindingHold.CameraLeft, true) == null && Lbl(BindingHold.CameraLeft) == "方向左键", "H19.05", "手柄清空，键盘默认未动");
            RawUp(EKeys.Gamepad_FaceButton_Bottom);
            Eq(BindingHold.ClaimCount(BindingHold.CameraLeft), 1, "H19.06", "迟到松已清手柄键不撤键盘");
            RawDown(EKeys.Gamepad_FaceButton_Bottom); RawUp(EKeys.Gamepad_FaceButton_Bottom);
            Eq(BindingHold.ClaimCount(BindingHold.CameraLeft), 1, "H19.07", "旧手柄A不再开始");
            Check(SetPad(BindingHold.CameraLeft, BP("A")).Ok, "H19.08", "重新绑手柄A");
            RawDown(EKeys.Gamepad_FaceButton_Bottom);
            Eq(BindingHold.ClaimCount(BindingHold.CameraLeft), 2, "H19.09", "两设备再次同时按住");
            Check(ClearKb(BindingHold.CameraLeft).Ok, "H19.10", "只清键盘绑定");
            Check(BindingHold.IsHeld(BindingHold.CameraLeft) && BindingHold.ClaimCount(BindingHold.CameraLeft) == 1, "H19.11", "只撤键盘那笔，手柄仍保持");
            Check(Lbl(BindingHold.CameraLeft) == null && Lbl(BindingHold.CameraLeft, true) == "A键，按住到松开", "H19.12", "键盘清空不动手柄绑定");
            RawUp(EKeys.Left); RawUp(EKeys.Gamepad_FaceButton_Bottom);
            Check(BindingHold.ActiveClaimCount == 0, "H19.13", "全部松开清账");
            Check(RestoreKb().Ok, "H19.14", "恢复键盘默认");
            Eq(Lbl(BindingHold.CameraLeft), "方向左键", "H19.15", "键盘恢复Left");
            Eq(Lbl(BindingHold.CameraLeft, true), "A键，按住到松开", "H19.16", "手柄自定义A不受键盘恢复影响");
            Check(RestorePad().Ok, "H19.17", "恢复手柄默认");
            Eq(Lbl(BindingHold.CameraLeft, true), null, "H19.18", "手柄回到默认空");
            Eq(Lbl(BindingHold.CameraLeft), "方向左键", "H19.19", "键盘默认仍Left");
        } };

        yield return new CaseDef { Id = "H20", WiredOnly = true, Title = "切窗/失焦由既有30ms帧泵复核：键盘与手柄持续动作立即释放，恢复后迟到沿无效", Run = () => {
            Setup();
            Check(SetPad(BindingHold.MouseLeft, BP("A")).Ok, "H20.01", "手柄A同绑左键用于同按");
            RawDown(EKeys.J); RawDown(EKeys.Gamepad_FaceButton_Bottom);
            Eq(BindingHold.ClaimCount(BindingHold.MouseLeft), 2, "H20.02", "两设备同按两笔归属");
            GameWindow.Foreground = false;
            TickFrame();
            Eq((BindingHold.ActiveClaimCount, BindingHold.ClaimCount(BindingHold.MouseLeft)), (0, 0), "H20.03", "切窗后全部立即撤");
            Eq(MouseCount("LU"), 1, "H20.04", "同动作两设备一起停只补抬起一次");
            GameWindow.Foreground = true;
            RawUp(EKeys.J); RawUp(EKeys.Gamepad_FaceButton_Bottom);
            Eq((MouseCount("LU"), BindingHold.ActiveClaimCount), (1, 0), "H20.05", "恢复后的迟到松开不重复动作");
        } };

        yield return new CaseDef { Id = "H21", WiredOnly = true, Title = "手柄断连只撤手柄持续归属：键盘同按仍保持，迟到手柄松开不误伤", Run = () => {
            Setup();
            Check(SetPad(BindingHold.CameraLeft, BP("A")).Ok, "H21.01", "手柄A同绑左转");
            RawDown(EKeys.Left); RawDown(EKeys.Gamepad_FaceButton_Bottom);
            Eq(BindingHold.ClaimCount(BindingHold.CameraLeft), 2, "H21.02", "两设备同按同动作两笔归属");
            BindingInput.Disconnect();
            Check(BindingHold.IsHeld(BindingHold.CameraLeft), "H21.03", "DISCONNECT_RELEASES_GAMEPAD：断连不应拖掉键盘归属");
            Eq(BindingHold.ClaimCount(BindingHold.CameraLeft), 1, "H21.04", "DISCONNECT_RELEASES_GAMEPAD：只撤手柄那一笔");
            TickAfter(); TickAfter();
            Check(Sim.YawInputs.Any(v => v < 0), "H21.05", "断连后键盘左方向仍有效");
            RawUp(EKeys.Gamepad_FaceButton_Bottom);
            Check(BindingHold.IsHeld(BindingHold.CameraLeft) && BindingHold.ClaimCount(BindingHold.CameraLeft) == 1, "H21.06", "迟到手柄松开不误伤键盘");
            RawUp(EKeys.Left);
            Check(!BindingHold.IsHeld(BindingHold.CameraLeft), "H21.07", "键盘真正松开才停");
        } };

        yield return new CaseDef { Id = "H22", WiredOnly = true, Title = "卸载/Stop全撤两设备并逐动作补一次释放，卸载后的迟到事件无副作用", Run = () => {
            Setup();
            RawDown(EKeys.J); RawDown(EKeys.Left);
            Check(BindingHold.ActiveClaimCount == 2 && MouseCount("LD") == 1, "H22.01", "卸载前鼠标与镜头两笔按住都有效");
            BindingInput.Stop();
            Eq((BindingHold.ActiveClaimCount, MouseCount("LU"), MouseCount("LD")), (0, 1, 1), "H22.02", "Stop立即释放左键一次且清零全部归属");
            RawUp(EKeys.J); RawUp(EKeys.Left);
            Eq((MouseCount("LU"), BindingHold.ActiveClaimCount), (1, 0), "H22.03", "卸载后的松开事件不再触发任何输出");
            Check(ModBindingCore.Actions.Count(a => BindingHold.IsContinuous(a.Id)) == 8, "H22.04", "停止不清目录元数据");
        } };

        yield return new CaseDef { Id = "H23", WiredOnly = true, Title = "键盘丢KeyUp陈旧账：下一条键盘事件触发清理即撤已开始持续归属，不卡鼠标左键", Run = () => {
            Setup();
            RawDown(EKeys.J);
            Check(BindingHold.IsHeld(BindingHold.MouseLeft), "H23.01", "J已开始左键");
            SetStatic("WkAccess.A11yMod.KeyboardPoller", "_lastEventAt", (long)Environment.TickCount - 5000);
            RawDown(EKeys.F7);
            Check(!BindingHold.IsHeld(BindingHold.MouseLeft), "H23.02", "陈旧账清理撤销键盘持续归属");
            Eq(MouseCount("LU"), 1, "H23.03", "补发一次左键抬起，不永久卡住");
            RawUp(EKeys.F7); RawUp(EKeys.J);
            Eq((MouseCount("LU"), BindingHold.ActiveClaimCount), (1, 0), "H23.04", "旧键迟到松开无额外副作用");
        } };

        yield return new CaseDef { Id = "H25", WiredOnly = true, Title = "模拟左修饰回送不递归触发自己/其它快捷：镜头绑LeftShift遇RightShift注入仍保持停止", Run = () => {
            Setup();
            Check(SetKb(BindingHold.LeftShift, BK("RightShift", shift: true)).Ok, "H25.bind", "手动绑定右 Shift");
            Check(SetKb(BindingHold.CameraLeft, BK("LeftShift", shift: true)).Ok, "H25.01", "把左转临时绑到LeftShift（含其物理Shift位）这个模拟输出去向");
            Eq(Lbl(BindingHold.CameraLeft), "左Shift键", "H25.02", "标签为左Shift键");
            _echoSynthetic = true;
            SetModifierVk(VK_SHIFT, true); RawDown(EKeys.RightShift); SetModifierVk(VK_SHIFT, false);
            Check(BindingHold.IsHeld(BindingHold.LeftShift), "H25.03", "RightShift正常启动右侧注入动作");
            Check(!BindingHold.IsHeld(BindingHold.CameraLeft), "H25.04", "SYNTHETIC_ECHO_DOES_NOT_TRIGGER_OTHER：注入LeftShift回送不启动绑定到LeftShift的左转");
            Eq(MouseCount("LD") + MouseCount("RD"), 0, "H25.05", "不误触鼠标/别的快捷");
            Sim.YawInputs.Clear(); TickAfter(); TickAfter();
            Eq(Sim.YawInputs.Count, 0, "H25.06", "回送后既有帧泵实测仍无镜头输入");
            RawUp(EKeys.RightShift);
            Check(!BindingHold.IsHeld(BindingHold.LeftShift) && !BindingHold.IsHeld(BindingHold.CameraLeft), "H25.07", "松开后两个归属都为空");
            Eq(string.Join(",", KeyOut), "ShiftDown,ShiftUp", "H25.08", "只有一次原生目标左Shift按下抬起");
            _echoSynthetic = false;
        } };

        yield return new CaseDef { Id = "H27", WiredOnly = true, Title = "按住期间改绑手柄：旧归属立即停，旧键松开无效，新键下一按才启动", Run = () => {
            Setup();
            Check(SetPad(BindingHold.CameraLeft, BP("A")).Ok, "H27.01", "A临时绑左转");
            RawDown(EKeys.Gamepad_FaceButton_Bottom);
            Check(BindingHold.IsHeld(BindingHold.CameraLeft), "H27.02", "A按住中");
            Check(SetPad(BindingHold.CameraLeft, BP("B")).Ok, "H27.03", "按住中改绑B");
            Check(!BindingHold.IsHeld(BindingHold.CameraLeft), "H27.04", "改绑立即撤旧手柄归属");
            RawUp(EKeys.Gamepad_FaceButton_Bottom);
            RawDown(EKeys.Gamepad_FaceButton_Bottom); RawUp(EKeys.Gamepad_FaceButton_Bottom);
            Check(!BindingHold.IsHeld(BindingHold.CameraLeft), "H27.05", "旧A不再启动");
            RawDown(EKeys.Gamepad_FaceButton_Right);
            Check(BindingHold.IsHeld(BindingHold.CameraLeft), "H27.06", "新B按下才启动");
            RawUp(EKeys.Gamepad_FaceButton_Right);
            Check(!BindingHold.IsHeld(BindingHold.CameraLeft), "H27.07", "B松开停止");
        } };

        yield return new CaseDef { Id = "H29", WiredOnly = true, Title = "方向迁移后不再读物理旧方向键：旧Left留在底层按下也不启动/不转；改的新键才有效", Run = () => {
            Setup();
            Check(SetKb(BindingHold.CameraLeft, BK("F7")).Ok, "H29.01", "左转改绑F7，旧Left失去绑定");
            // 模拟底层物理 Left 仍为按下（旧 GetAsyncKeyState 轮询会看到），但本轮没有任何新绑定归属。
            ControlCameraInput.Down.Add(VK_LEFT);
            RawDown(EKeys.Left);
            Check(!BindingHold.IsHeld(BindingHold.CameraLeft), "H29.02", "旧Left事件没有持续归属");
            Sim.YawInputs.Clear(); TickAfter(); TickAfter();
            Eq(Sim.YawInputs.Count, 0, "H29.03", "OLD_PHYSICAL_ARROW_IGNORED：任何旧物理方向状态都不再驱动镜头");
            RawUp(EKeys.Left); ControlCameraInput.Down.Remove(VK_LEFT);
            RawDown(EKeys.F7);
            Check(BindingHold.IsHeld(BindingHold.CameraLeft), "H29.04", "新F7正常开始");
            TickAfter(); TickAfter();
            Check(Sim.YawInputs.Any(v => v < 0), "H29.05", "新绑定确实能左转");
            RawUp(EKeys.F7);
            Check(!BindingHold.IsHeld(BindingHold.CameraLeft), "H29.06", "新键松开停止");
        } };
    }
}
