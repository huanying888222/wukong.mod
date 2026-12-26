// 仅隔离未参与本专项的宿主或业务端口。
namespace WkAccess.A11yMod
{
    internal static partial class BindingScene
    {
        // 单独测试手势时保留底稿的动作范围，页面许可由场景和联合回放验证。
        internal static bool Allows(string id, bool gamepad, BindingContext context)
        {
            var action = ModBindingCore.Actions.FirstOrDefault(a => a.Id == id);
            if (action == null) return false;
            return ((gamepad ? action.GamepadScopes : action.KeyboardScopes) & context) != BindingContext.None;
        }

        internal static bool Overlaps(string firstId, string secondId, bool gamepad)
        {
            var a = ModBindingCore.Actions.FirstOrDefault(x => x.Id == firstId);
            var b = ModBindingCore.Actions.FirstOrDefault(x => x.Id == secondId);
            if (a == null || b == null) return false;
            return ((gamepad ? a.GamepadScopes : a.KeyboardScopes) & (gamepad ? b.GamepadScopes : b.KeyboardScopes)) != BindingContext.None;
        }

        internal static ModAction? ReservedConflict(ModAction target, ModKeyChord candidate) => null;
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
    static class BindingActions
    {
        internal static void Install() { }
        internal static void Stop() { }
        internal static bool CanRun(string id, bool pad, BindingContext context) => false;
    }

}
