using b1.Plugins.GSInput;
using UnrealEngine.Plugins.EnhancedInput;
using WkAccess.A11y;
using WkAccess.BM;
using WkAccess.BM.Navigation;   // WaypointSonar（路标声呐，2026-10-09）
using WkAccess.BM.UI;   // ReviewMode（复查门）
#if !WKA_STABLE
using WkAccess.BM.Diag;   // 主线串链录制（F4 菜单，开发功能，稳定版整块不编译）
#endif

namespace WkAccess.A11yMod;

/// <summary>Route Backspace to the owner of the top layer. Never send a system mouse event.</summary>
internal static class UIActionBack
{
    private static int? _lastAt;

    public static void OnBackspace()
    {
        try
        {
#if !WKA_STABLE
            // ⓪ 串链菜单（开发功能，F4，2026-10-15）：开着时退格 = 取消这个菜单
            //    （规划 §4.4.1 的键位口径：回车开跑 / 退格取消 / ESC 关门 / Ctrl+Shift+F4 停止）。
            //    排在"mod 自己的门"之前：它一开门就整表归它，别的门这时本来也开不了（互斥）。
            if (MainLineChainRecorder.HandleBackspace()) return;
#endif
            // ① mod 自己的门
            if (ReviewMode.IsOpen) { A11yLog.Info("[返回键] 复查返回"); ReviewMode.Back(); return; }
            if (SettingsMenu.IsOpen) { SettingsMenu.OnBack(); return; }   // 设置菜单自己的"逐层退"，行为不变
            // ② 剧情站点菜单 / 传送确认框（2026-12-05 用户要求）：退格 = 返回上一级，
            //    与设置菜单同一套逐层退（站点表 → 线路表 → 退出菜单；传送确认 → 取消）。
            //    **必须排在路标声呐之前**：以前这一下落到声呐上——用户在站点表里按退格，
            //    菜单没退、声呐反而被打开了（用户实测报的就是这一条）。
            if (NavMenu.OnBackspace()) return;
            if (PlayerAttrMenu.IsOpen) { PlayerAttrMenu.Toggle(); return; }
            // ③ 世界里那一格：路标声呐（2026-10-09 用户需求）
            //    只在"总开关开着 + 此刻算战斗主页面"时归它（判据在 WaypointSonar 里），
            //    返回 true = 这一下它接管了，**不写日志、不播报**（用户口径）。
            //    其余一切情况返回 false，照旧往下走"返回上一层"——下面这条一个字不改。
            // AD659 第六批：世界退格由 kb.sonar.waypoint 的当前绑定接管后，旧固定分支不得再切一次。
            // 菜单/复查/设置仍在上面先返回；未接线或旧表仍拥有该项时保持原来的行为。
            if (!BindingActions.LegacyOwned("kb.sonar.waypoint")
                && WaypointSonar.HandleBackspace()) return;
            // ④ 游戏界面里：当手柄 B 用
            BackOneLayer();
        }
        catch (Exception ex) { A11yLog.Error($"[返回键] 退格 处理异常: {ex.Message}"); }
    }

    static void BackOneLayer()
    {
        if (!FThreading.IsInGameThread() || !GameWindow.IsForeground() || NativeKeySettings.Capturing
            || GSG.Context == null || GSG.Context.IsDestroyed) return;
        var page = GSG.UIMgr?.GetStackTopUIPage();
        if (page == null || !page.IsShowing.Value || !page.IsActiveShowing()
            || !page.IsCanInputUnderToping() || !page.CanInput.Value
            || !NativeUI.StartupWidgets.Visible(page.GetRootBUIWidget())
            || page.PageID is (int)EnPageID.AgreementPolicy or (int)EnPageID.StartGame
                or (int)EnPageID.LoginNotice or (int)EnPageID.AgeTips
                or (int)EnPageID.ChapterAward or (int)EnPageID.BattleMainCon) return;
        // Settings and save selection can be opened before a world exists.
        bool startup = page.PageID is (int)EnPageID.Setting or (int)EnPageID.InitSetting or (int)EnPageID.Archives;
        if (!startup && (!GameState.IsInGame ||
            (!MenuGate.UiInputMode() && !EnvironmentScanSpeaker.IsInputPageBlocked()))) return;
        int now = Environment.TickCount;
        if (_lastAt is int previous && unchecked((uint)(now - previous)) < 250) return;
        _lastAt = now;
        // Native menu trees reserve single-level return for gamepads even when the
        // keyboard invokes GSUI Back. Give the existing tree adapter first refusal.
        if (MenuTreeBack.TryBack(out _)) return;
        if (BGW_EnhancedInputMgrV2.Get(GSG.Context)?.InputWidgetTracker is not { } tracker) return;
        // GSUIView checks Value.GetValueType() before invoking Back. The game's
        // b1.FInputActionValue is a reference type, so default would pass null.
        tracker.InputActionTrigger(ActionNameFuncLib.GetName(GSUIActionEn.Back),
            ETriggerEvent.Started, b1.FInputActionValue.True, EInputActionTriggerReason.Inject);
    }
}
