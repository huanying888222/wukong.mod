namespace WkAccess.A11yMod
{
    // AD659-06 旧回归的依赖替身：本工具不是场景专项。主副本核心尚未接场景，不会调用到这里；
    // 接线镜像的 ModBindingCore/ModBindingRuntime/BindingInput 会调用，按第五批原始scope位与旧Context
    // 逐字回放，避免把新场景/新文本专项的断言混进旧回归。新策略由 BindingContextCheck 实测。
    internal static class BindingScene
    {
        internal static BindingContext Current()
        {
            if (ConfirmSpeaker.IsHandling || KeyCapture.IsActive || PadTableRuntime.IsEditorActive) return BindingContext.None;
            if (ReviewMode.IsOpen) return BindingContext.Review;
            if (SettingsMenu.IsOpen) return BindingContext.ModSettings;
            if (PlayerAttrMenu.IsOpen) return BindingContext.PlayerAttrMenu;
            if (NavMenu.CurrentMode != NavMenu.Mode.Idle) return BindingContext.StoryMenu;
            return GameState.IsInGame && GameState.IsBattleMainShowing ? BindingContext.World : BindingContext.Inventory;
        }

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
        internal static string? Label(string id, bool gamepad) => BindingKeyText.Label(id, gamepad);
        internal static void Observe(bool gamepad) { }
        internal static void ResetDevice() { }
    }
}
