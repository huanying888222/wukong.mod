using WkAccess.BM;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;
// 仅隔离未参与本专项的宿主或业务端口。
namespace WkAccess.A11yMod
{
    internal static partial class BindingScene
    {
        internal static BindingContext Current()
        {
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
    static class BindingEditor { internal static bool IsOpen => false; }
    static class BindingEditorHost
    {
        internal static bool HandleKey(object key, bool down, bool shift, bool ctrl, bool alt, long now) => false;
        internal static bool HandleTriggers(bool left, bool right, long now) => false;
        internal static bool Heartbeat(long now) => false;
        internal static void FocusLost() { }
        internal static void GamepadDisconnected() { }
        internal static void Stop() { }
    }
    static class RightSideKeys { internal static bool IsSyntheticEcho(object key) => false; }
    static class BindingNative
    {
        internal static bool CanRun(string id, bool pad, BindingContext context) => false;
        internal static bool TryRun(string id, bool pad) => false;
        internal static bool UsesOriginalGesture(string id) => true;
        internal static void Reset() { }
    }

}
