using WkAccess.A11y;
using WkAccess.A11yMod;

namespace BindingEditorCheck;

internal static partial class Program
{
    static void RestoreChecks()
    {
        ResetCore(); BindingEditor.Open(BindingDevice.Keyboard);
        Store.Seed("other.setting", 7); Store.Seed("pad.kb.scan.interact", "Y:Tap"); ModBindingCore.Reload();
        Select("kb.scan.interact"); Tap("Enter"); ClearSaid(); Down("J"); Up("J");
        Check("R01-precondition", "准备：键盘已改 J，手柄显式值与无关设置还在", (string?)Store.Values["key.kb.scan.interact"] == "J" && (string?)Store.Values["pad.kb.scan.interact"] == "Y:Tap" && (int)Store.Values["other.setting"] == 7);
        while (!BindingEditor.OnRestoreRow) Tap("Up");
        ClearSaid(); Tap("Enter"); Check("R02-confirm-default-cancel", "恢复入口先确认且默认取消", BindingEditor.ConfirmingRestore && !BindingEditor.RestoreChoiceYes && Last.Contains("当前取消"));
        int commits = Store.Commits; ClearSaid(); Tap("Enter");
        Check("R03-default-enter-cancels", "确认框直接回车选默认取消，不写盘", !BindingEditor.ConfirmingRestore && BindingEditor.IsOpen && Last == "已取消恢复，保留原绑定。" && Store.Commits == commits && (string?)Store.Values["key.kb.scan.interact"] == "J");
        ClearSaid(); Tap("Enter"); ClearSaid(); Tap("Right"); Check("R04-toggle", "左/右切换为确认恢复", BindingEditor.ConfirmingRestore && BindingEditor.RestoreChoiceYes && Last == "确认恢复。");
        Store.FailCommit = true; ClearSaid(); Tap("Enter");
        Check("R05-restore-fail", "恢复存盘失败只报失败并保留状态", Last == "恢复默认失败，原绑定保留。" && !BindingEditor.ConfirmingRestore && (string?)Store.Values["key.kb.scan.interact"] == "J", Last);
        Check("R06-restore-fail-value", "恢复失败未动键盘/手柄任何原值", (string?)Store.Values["pad.kb.scan.interact"] == "Y:Tap" && ModBindingCore.GetLabel("kb.scan.interact", false) == "J键");
        Store.FailCommit = false; ClearSaid(); Tap("Enter"); Tap("Right"); ClearSaid(); Tap("Enter");
        Check("R07-restore-keyboard-ok", "确认后仅恢复本设备键盘默认并唯一播报", Last == "已恢复默认键盘绑定。" && ModBindingCore.GetLabel("kb.scan.interact", false) == "O键" && ModBindingCore.GetView("kb.scan.interact", BindingDevice.Keyboard)?.State == BindingValueState.Unset);
        Check("R08-isolation", "键盘恢复未动手柄显式值和无关设置，也未删除它们在磁盘的快照", (string?)Store.Values["pad.kb.scan.interact"] == "Y:Tap" && (int)Store.Values["other.setting"] == 7 && !Store.Values.ContainsKey("key.kb.scan.interact"));
        ModBindingCore.Reload(); Check("R09-restore-persists", "重载后默认仍生效，手柄显式 Y 仍生效", ModBindingCore.GetLabel("kb.scan.interact", false) == "O键" && ModBindingCore.GetLabel("kb.scan.interact", true) == "Y键，单次短按");
        ClearSaid(); Select("kb.scan.interact"); while (!BindingEditor.OnRestoreRow) Tap("Up"); Tap("Enter"); ClearSaid(); Tap("Escape");
        Check("R10-confirm-esc", "确认框 Esc 只取消确认，列表保留", BindingEditor.IsOpen && !BindingEditor.ConfirmingRestore && Last == "已取消恢复，保留原绑定。");
        ClearSaid(); Tap("Enter"); ClearSaid(); Tap("B", true); Check("R11-confirm-b", "确认框手柄 B 也只取消确认", BindingEditor.IsOpen && !BindingEditor.ConfirmingRestore && Last == "已取消恢复，保留原绑定。");
        // 手柄单设备恢复。
        ResetCore(); BindingEditor.Open(BindingDevice.Gamepad);
        Store.Seed("key.kb.scan.interact", "J"); Store.Seed("other.setting", 9); ModBindingCore.Reload();
        Select("kb.scan.interact"); Tap("A", true, now: 1000); ClearSaid(); Tap("Y", true, now: 1100); BindingEditor.Heartbeat(1510);
        Check("R12-pad-pre", "准备：手柄显式 Y，键盘显式 J 与无关设置", (string?)Store.Values["pad.kb.scan.interact"] == "Y:Tap" && (string?)Store.Values["key.kb.scan.interact"] == "J", Last);
        while (!BindingEditor.OnRestoreRow) Tap("Up");
        ClearSaid(); Tap("A", true, now: 2000); Check("R13-pad-restore-confirm", "手柄 A 进入恢复确认，默认取消", BindingEditor.ConfirmingRestore && !BindingEditor.RestoreChoiceYes && Last.Contains("当前取消"));
        ClearSaid(); Tap("X", true, now: 2010); Check("R14-pad-ignore-x", "确认框里的手柄 X 不误确认也不误取消", BindingEditor.ConfirmingRestore && !BindingEditor.RestoreChoiceYes && (string?)Store.Values["pad.kb.scan.interact"] == "Y:Tap");
        ClearSaid(); Tap("A", true, now: 2020); Check("R14b-pad-default-enter-cancels", "确认框直接 A 选默认取消并保留原值", !BindingEditor.ConfirmingRestore && BindingEditor.IsOpen && Last == "已取消恢复，保留原绑定。" && (string?)Store.Values["pad.kb.scan.interact"] == "Y:Tap");
        Tap("A", true, now: 2030); ClearSaid(); Tap("Left", true, now: 2040); Tap("A", true, now: 2050);
        Check("R15-pad-restore-ok", "手柄确认后只恢复手柄默认并播报", Last == "已恢复默认手柄绑定。" && ModBindingCore.GetView("kb.scan.interact", BindingDevice.Gamepad)?.State == BindingValueState.Unset && ModBindingCore.GetLabel("kb.scan.interact", true) == "十字键右，单次短按", Last);
        Check("R16-pad-isolation", "手柄恢复未动键盘显式 J 与无关设置", (string?)Store.Values["key.kb.scan.interact"] == "J" && (int)Store.Values["other.setting"] == 9 && !Store.Values.ContainsKey("pad.kb.scan.interact"));
        ModBindingCore.Reload(); Check("R17-pad-reload", "重载后手柄回到默认，键盘仍 J", ModBindingCore.GetLabel("kb.scan.interact", true) == "十字键右，单次短按" && ModBindingCore.GetLabel("kb.scan.interact", false) == "J键");
        Events.Add("restore-end");
    }

    static void Teardown()
    {
        try { BindingEditorHost.Stop(); } catch { }
        try { PadTableRuntime.Stop(); } catch { }
        try { H?.UnpatchAll(H.Id); } catch { }
        try { Fixtures.ResetStatics(); } catch { }
    }
}
