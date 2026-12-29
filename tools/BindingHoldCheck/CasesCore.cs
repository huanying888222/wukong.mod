using WkAccess.A11yMod;
using WkAccess.BM;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;
using UnrealEngine.InputCore;

namespace WkAccess.A11y;

public static partial class Program
{
    static IEnumerable<CaseDef> CoreCases()
    {
        yield return new CaseDef { Id = "C01", Title = "核心按住/重复/松开/迟到松开：鼠标左键只发一次按下和一次松开", Run = () => {
            Setup();
            Check(BindingHold.IsContinuous(BindingHold.MouseLeft), "C01.01", "左键持续动作");
            Check(BindingHold.Press(BindingHold.MouseLeft, false, "J"), "C01.02", "直接按契约按下 J");
            Eq(MouseOut.Count(x => x == "LD"), 1, "C01.03", "立即发一次左键按下");
            Check(BindingHold.IsHeld(BindingHold.MouseLeft), "C01.04", "归属已记");
            Check(BindingHold.Press(BindingHold.MouseLeft, false, "J"), "C01.05", "同设备重复按下仍已认领");
            Eq(MouseOut.Count(x => x == "LD"), 1, "C01.06", "重复不重发按下");
            Check(BindingHold.Release(false, "J"), "C01.07", "松开按原归属命中");
            Eq(MouseOut.Count(x => x == "LU"), 1, "C01.08", "松开只发一次抬起");
            Check(!BindingHold.IsHeld(BindingHold.MouseLeft), "C01.09", "松开后无残留");
            Check(!BindingHold.Release(false, "J"), "C01.10", "迟到再松开为空操作");
            Eq(MouseOut.Count(x => x == "LU"), 1, "C01.11", "迟到不重复抬起");
            Check(BindingHold.Press(BindingHold.MouseLeft, false, "J") && BindingHold.Release(false, "J"), "C01.12", "下一轮新按正常");
            Eq(MouseOut.Count(x => x == "LD") + "/" + MouseOut.Count(x => x == "LU"), "2/2", "C01.13", "两轮按下/松开数量配平");
        } };

        yield return new CaseDef { Id = "C02", Title = "两设备同按同一动作：引用计数只发一次输出，按明确归属次序释放", Run = () => {
            Setup();
            Check(SetPad(BindingHold.MouseLeft, BP("A")).Ok, "C02.01", "手柄 A 临时绑左键持续动作");
            Check(BindingHold.Press(BindingHold.MouseLeft, false, "J"), "C02.02", "键盘先按");
            Check(BindingHold.Press(BindingHold.MouseLeft, true, "A"), "C02.03", "手柄再按并入");
            Eq(BindingHold.ClaimCount(BindingHold.MouseLeft), 2, "C02.04", "两笔归属都在");
            Eq(MouseOut.Count(x => x == "LD"), 1, "C02.05", "两设备同按不重复按下");
            Check(BindingHold.Release(false, "J"), "C02.06", "先松键盘");
            Check(BindingHold.IsHeld(BindingHold.MouseLeft), "C02.07", "手柄仍按住，动作不断");
            Eq(MouseOut.Count(x => x == "LU"), 0, "C02.08", "非最后归属不抬起");
            Check(BindingHold.Release(true, "A"), "C02.09", "再松手柄");
            Check(!BindingHold.IsHeld(BindingHold.MouseLeft), "C02.10", "最后归属释放停");
            Eq(MouseOut.Count(x => x == "LU"), 1, "C02.11", "最后才抬一次");
            Check(BindingHold.Press(BindingHold.MouseLeft, true, "A"), "C02.12", "反向次序手柄先按");
            Check(BindingHold.Press(BindingHold.MouseLeft, false, "J"), "C02.13", "键盘再并入");
            Check(BindingHold.Release(true, "A") && BindingHold.IsHeld(BindingHold.MouseLeft), "C02.14", "先松手柄仍由键盘持有");
            Eq(MouseOut.Count(x => x == "LU"), 1, "C02.15", "仍不抬");
            Check(BindingHold.Release(false, "J") && !BindingHold.IsHeld(BindingHold.MouseLeft), "C02.16", "松键盘后停");
            Eq(MouseOut.Count(x => x == "LD") + "/" + MouseOut.Count(x => x == "LU"), "2/2", "C02.17", "两轮输出配平");
        } };

        yield return new CaseDef { Id = "C03", Title = "键盘组合 Ctrl+F7：先松修饰或先松主键都立即停，迟到沿无副作用", Run = () => {
            Setup();
            Check(SetKb(BindingHold.CameraLeft, BK("F7", ctrl: true)).Ok, "C03.01", "左转改绑 Ctrl+F7");
            Eq(Lbl(BindingHold.CameraLeft), "Ctrl+F7键", "C03.02", "标签显示精确组合");
            var parts = new[] { "F7", "LeftControl" };
            Check(BindingHold.Press(BindingHold.CameraLeft, false, "F7", parts), "C03.03", "主键按下即开始");
            TickAfter(); TickAfter();
            Check(Sim.YawInputs.Any(v => v < 0), "C03.04", "确实左转");
            Sim.YawInputs.Clear(); Sim.PitchInputs.Clear();
            Check(BindingHold.Release(false, "LeftControl"), "C03.05", "先松修饰键命中同一主键归属");
            Check(!BindingHold.IsHeld(BindingHold.CameraLeft), "C03.06", "先松修饰立即停转");
            TickAfter(35);
            Eq(Sim.YawInputs.Count, 0, "C03.07", "修饰先松后下一拍不再加镜头输入");
            Check(!BindingHold.Release(false, "F7"), "C03.08", "之后迟到松主键无副作用");
            Check(!BindingHold.Release(false, "LeftControl"), "C03.09", "重复松修饰也无副作用");

            Check(BindingHold.Press(BindingHold.CameraLeft, false, "F7", parts), "C03.10", "再按开始第二轮");
            TickAfter(); TickAfter();
            Check(Sim.YawInputs.Any(v => v < 0), "C03.11", "第二轮也左转");
            Sim.YawInputs.Clear(); Sim.PitchInputs.Clear();
            Check(BindingHold.Release(false, "F7"), "C03.12", "这次先松主键命中");
            Check(!BindingHold.IsHeld(BindingHold.CameraLeft), "C03.13", "先松主键同样立即停");
            TickAfter(35);
            Eq(Sim.YawInputs.Count, 0, "C03.14", "先松主键后不再转");
            Check(!BindingHold.Release(false, "LeftControl"), "C03.15", "之后迟到松修饰无副作用");
        } };

        yield return new CaseDef { Id = "C04", Title = "左+上两方向独立同按：同转发两轴，先松任意方向只停该方向", Run = () => {
            Setup();
            Check(BindingHold.Press(BindingHold.CameraLeft, false, "Left"), "C04.01", "左方向已按");
            Check(BindingHold.Press(BindingHold.CameraUp, false, "Up"), "C04.02", "上方向并入第二笔");
            Eq(BindingHold.ClaimCount(BindingHold.CameraLeft) + "/" + BindingHold.ClaimCount(BindingHold.CameraUp), "1/1", "C04.03", "两方向各有独立归属");
            TickAfter(); Sim.YawInputs.Clear(); Sim.PitchInputs.Clear(); TickAfter();
            Check(Sim.YawInputs.Any(v => v < 0), "C04.04", "斜向同拍有左转偏航");
            Check(Sim.PitchInputs.Any(v => v < 0), "C04.05", "斜向同拍有抬头俯仰（引擎负缩放，输入为负）");
            Check(BindingHold.Release(false, "Left"), "C04.06", "先松左方向");
            Sim.YawInputs.Clear(); Sim.PitchInputs.Clear(); TickAfter(35);
            Eq(Sim.YawInputs.Count, 0, "C04.07", "松左后不再偏航");
            Check(Sim.PitchInputs.Any(v => v < 0), "C04.08", "上方向仍持续俯仰");
            Check(BindingHold.Release(false, "Up"), "C04.09", "再松上");
            Sim.YawInputs.Clear(); Sim.PitchInputs.Clear(); TickAfter(35);
            Eq(Sim.YawInputs.Count + Sim.PitchInputs.Count, 0, "C04.10", "全部松开后完全停转");
        } };

        yield return new CaseDef { Id = "C05", Title = "闸门翻转与Cancel：设置菜单/失焦/按设备取消都立即释放一次", Run = () => {
            Setup();
            Check(BindingHold.Press(BindingHold.MouseLeft, false, "J"), "C05.01", "按 J 输出左键按下");
            Eq(MouseCount("LD"), 1, "C05.02", "按下一次");
            SettingsMenu.IsOpen = true;
            MouseHoldKeys.RecheckGates();
            Check(!BindingHold.IsHeld(BindingHold.MouseLeft), "C05.03", "菜单门翻转立即撤归属");
            Eq(MouseCount("LU"), 1, "C05.04", "立即补一次左键抬起");
            Check(!BindingHold.Release(false, "J"), "C05.05", "迟到物理松开无副作用");
            Eq(MouseCount("LU"), 1, "C05.06", "不重复抬");
            SettingsMenu.IsOpen = false;
            Check(BindingHold.Press(BindingHold.MouseLeft, false, "J"), "C05.07", "关门后重新按");
            GameWindow.Foreground = false;
            TickFrame();
            Check(!BindingHold.IsHeld(BindingHold.MouseLeft), "C05.08", "切窗失焦经既有帧复核立即释放");
            Eq(MouseCount("LU"), 2, "C05.09", "切窗补抬起一次");
            GameWindow.Foreground = true;
            Check(!BindingHold.Release(false, "J"), "C05.10", "恢复后迟到松开为空操作");

            Check(BindingHold.Press(BindingHold.MouseRight, false, "K"), "C05.11", "按 K 输出右键按下");
            BindingHold.Cancel(true);
            Check(BindingHold.IsHeld(BindingHold.MouseRight), "C05.12", "只撤手柄不影响键盘持续动作");
            Eq(MouseCount("RU"), 0, "C05.13", "未被错误抬起");
            BindingHold.Cancel();
            Check(!BindingHold.IsHeld(BindingHold.MouseRight), "C05.14", "Cancel null 撤两设备");
            Eq(MouseCount("RU"), 1, "C05.15", "右键抬起一次");
            Check(!BindingHold.Release(false, "K"), "C05.16", "取消后迟到松开无动作");
        } };

        yield return new CaseDef { Id = "C07", Title = "左修饰键在菜单中和失焦时不注入，打开菜单立即补松开", Run = () => {
            Setup();
            SettingsMenu.IsOpen = true;
            Check(!BindingHold.Press(BindingHold.LeftShift, false, "RightShift"), "C07.01", "菜单中不模拟 Shift");
            Eq(KeyOut.Count, 0, "C07.02", "菜单中零输出");
            SettingsMenu.IsOpen = false;
            Check(BindingHold.Press(BindingHold.LeftShift, false, "RightShift"), "C07.03", "关闭菜单后可模拟 Shift");
            Eq(string.Join(",", KeyOut), "ShiftDown", "C07.04", "立即送 LeftShift 按下一次");
            Check(BindingHold.Press(BindingHold.LeftShift, false, "RightShift"), "C07.05", "重复按仍认领");
            Eq(KeyCount("ShiftDown"), 1, "C07.06", "重复不重发");
            SettingsMenu.IsOpen = true;
            MouseHoldKeys.RecheckGates();
            Check(!BindingHold.IsHeld(BindingHold.LeftShift), "C07.07", "打开菜单立即撤归属");
            Eq(KeyCount("ShiftUp"), 1, "C07.08", "打开菜单补一次 LeftShift 抬起");
            Check(!BindingHold.Release(false, "RightShift"), "C07.09", "随后物理松开为空操作");
            Eq(KeyCount("ShiftUp"), 1, "C07.10", "不重复抬");
            SettingsMenu.IsOpen = false;
            GameWindow.Foreground = false;
            Check(!BindingHold.Press(BindingHold.LeftCtrl, false, "RightControl"), "C07.11", "切出游戏不模拟 Ctrl");
            GameWindow.Foreground = true;
            Check(BindingHold.Press(BindingHold.LeftCtrl, false, "RightControl"), "C07.12", "回到游戏可模拟 Ctrl");
            Eq(string.Join(",", KeyOut), "ShiftDown,ShiftUp,CtrlDown", "C07.13", "送 LeftCtrl 按下一次");
            BindingHold.Cancel();
            Eq(string.Join(",", KeyOut), "ShiftDown,ShiftUp,CtrlDown,CtrlUp", "C07.14", "取消补 LeftCtrl 抬起一次");
        } };

        yield return new CaseDef { Id = "C08", Title = "镜头总开关关闭：按住中的方向归属立刻撤回，下一拍不再转镜头", Run = () => {
            Setup();
            Check(BindingHold.Press(BindingHold.CameraLeft, false, "Left"), "C08.01", "左转开始");
            TickAfter(); TickAfter();
            Check(Sim.YawInputs.Any(v => v < 0), "C08.02", "正在左转");
            CameraTurnKeys.SetEnabled(false);
            Check(!BindingHold.IsHeld(BindingHold.CameraLeft), "C08.03", "关镜头开关立即撤归属");
            Sim.YawInputs.Clear(); Sim.PitchInputs.Clear(); TickAfter(35);
            Eq(Sim.YawInputs.Count + Sim.PitchInputs.Count, 0, "C08.04", "关闭后下一拍零输入");
            Check(!BindingHold.Release(false, "Left"), "C08.05", "物理松开无残留");
            Check(!BindingHold.Press(BindingHold.CameraRight, false, "Right"), "C08.06", "关闭后新按不开始");
            CameraTurnKeys.SetEnabled(true);
            Check(BindingHold.Press(BindingHold.CameraRight, false, "Right"), "C08.07", "重新打开后新按可开始");
            BindingHold.Cancel();
        } };

        yield return new CaseDef { Id = "C09", WiredOnly = true, Title = "独立候选/校验/显示辅助：修饰键主键、组合与旧枚举兼容", Run = () => {
            Setup();
            Check(BindingHoldRules.TryBuildKeyboardCandidate(BindingHold.CameraLeft, "RightShift", true, false, false, out var chord, out var why), "C09.01", "单独右Shift候选通过 " + why);
            Eq(chord!.Encode(), "RightShift|1,0,0", "C09.02", "候选编码包含自身Shift修饰位");
            Check(!BindingHoldRules.TryBuildKeyboardCandidate(BindingHold.CameraLeft, "NotAKey", false, false, false, out _, out var badWhy) && badWhy.Contains("暂不支持"), "C09.03", "未知键候选被拒");
            Check(!BindingHoldRules.TryBuildKeyboardCandidate("kb.scan.interact", "F7", false, false, false, out _, out var contWhy) && contWhy.Contains("不是持续动作"), "C09.04", "非持续动作不被本组录入辅助接受");
            Check(BindingHoldRules.TryBuildGamepadCandidate(new[] { "RT", "A" }, out var pad), "C09.05", "RT+A 手柄组合候选通过");
            Eq(pad!.Encode(), "RT+A:Continuous", "C09.06", "持续手势编码放末尾值");
            Eq(pad.Describe(), "RT扳机加A键，按住到松开", "C09.07", "组合显示不重复LB且说明按住到松开");
            Check(!BindingHoldRules.TryBuildGamepadCandidate(new[] { "A", "B", "X", "Y" }, out _), "C09.08", "超过两个修饰拒绝");
            Eq((int)BindingGesture.Tap + "," + (int)BindingGesture.Double + "," + (int)BindingGesture.Triple + "," + (int)BindingGesture.Hold + "," + (int)BindingHoldRules.ContinuousGesture, "0,1,2,3,4", "C09.09", "旧枚举值保持且新值只追加");
            Check(ModPadBinding.TryParse("A:Continuous", out var parsed) && parsed!.Gesture == BindingHoldRules.ContinuousGesture, "C09.10", "新值编码可读回");
        } };

        yield return new CaseDef { Id = "C10", Title = "未开始成功不伪造按下：闸门拒绝、输出失败均不记归属", Run = () => {
            Setup();
            GameState.IsInGame = false;
            Check(!BindingHold.Press(BindingHold.MouseLeft, false, "J"), "C10.01", "非游戏内开始返回false");
            Eq((BindingHold.ActiveClaimCount, MouseOut.Count), (0, 0), "C10.02", "不记按下也无输出");
            GameState.IsInGame = true;
            _deliver = false;
            Check(!BindingHold.Press(BindingHold.MouseLeft, false, "J"), "C10.03", "输出端拒绝时开始失败");
            Eq(BindingHold.ActiveClaimCount, 0, "C10.04", "失败不留下伪造的按住账");
            Check(!BindingHold.Release(false, "J"), "C10.05", "失败后无可释放归属");
            _deliver = true;
            Check(BindingHold.Press(BindingHold.MouseLeft, false, "J"), "C10.06", "输出恢复后可正常开始");
            Eq((BindingHold.ActiveClaimCount, MouseCount("LD")), (1, 2), "C10.07", "只把成功的那笔记账");
            BindingHold.Cancel();
        } };
    }
}
