// 仅隔离未参与本专项的宿主或业务端口。
namespace WkAccess.A11yMod
{
    internal static partial class BindingScene
    {
        internal static BindingContext? TestPage;
        internal static BindingContext Current()
        {
            if (TestPage.HasValue) return TestPage.Value;
            if (ConfirmSpeaker.IsHandling || KeyCapture.IsActive || PadTableRuntime.IsEditorActive) return BindingContext.None;
            if (ReviewMode.IsOpen) return BindingContext.Review;
            if (SettingsMenu.IsOpen) return BindingContext.ModSettings | (SettingsMenu.CanPreviewSound ? BindingContext.SoundPreviewReady : 0);
            if (PlayerAttrMenu.IsOpen) return BindingContext.PlayerAttrMenu;
            if (NavMenu.CurrentMode != NavMenu.Mode.Idle) return BindingContext.StoryMenu;
            return GameState.IsInGame && GameState.IsBattleMainShowing ? BindingContext.World : BindingContext.Inventory;
        }
        internal static string? Label(string id, bool pad) => ModBindingCore.GetLabel(id,pad);
        internal static void Observe(bool pad) { }
        internal static void ResetDevice() { }
    }
    static class BindingEditorHost
    {
        internal static bool HandleKey(object key, bool down, bool shift, bool ctrl, bool alt, long now) => false;
        internal static bool HandleTriggers(bool left, bool right, long now) => false;
        internal static bool Heartbeat(long now) => BindingEditor.Heartbeat(now);
        internal static void FocusLost() { }
        internal static void GamepadDisconnected() { }
        internal static void Stop() => BindingEditor.Close();
    }
    static class RightSideKeys { internal static bool IsSyntheticEcho(object key) => false; }

    static class NarrationFeedback { internal static void ExportFromUserAction(){} }
    static class KeyboardHotkeys
    {
        internal static void BuildingScan() { }
        internal static void BuildingScanBack() { }
        internal static void EnemyScan() { }
        internal static void EnemyScanBack() { }
        internal static void InteractScan() { }
        internal static void InteractScanBack() { }
        internal static void LockScannedTarget() { }
        internal static void RepathRoute() { }
        internal static void SpeakBeaconHeading() { }
        internal static void SpeakCoords() { }
        internal static void SpeakFps() { }
        internal static void SpeakLockVitals() { }
        internal static void SpeakNextNode() { }
        internal static void SpeakSelfStatus() { }
        internal static void SpeakStaminaEnergy() { }
        internal static void SpeakVigorFabao() { }
        internal static void TeleportToLockedTarget() { }
        internal static void ToggleBeacon() { }
        internal static void TogglePlayerAttrMenu() { }
        internal static void ToggleRealtimeFps() { }
        internal static void UnlockAllLocks() { }
    }
}
