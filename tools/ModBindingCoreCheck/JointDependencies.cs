namespace WkAccess.A11yMod;
// 第五批独立核心实验用目录原始作用域，真实页面规则另在 BindingContextCheck 检查。
internal static class BindingScene
{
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
}
