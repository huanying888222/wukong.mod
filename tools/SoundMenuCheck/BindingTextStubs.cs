namespace WkAccess.A11yMod
{
    // AD659-06 依赖替身：本专项只链接声音管理/设置菜单，不链接改键核心；默认绑定文本保持第五批验收值。
    internal static class BindingKeyText
    {
        internal static string? Label(string id, bool gamepad) => id switch
        {
            "kb.sound.preview" => gamepad ? "LT扳机，单次短按" : "V键",
            "kb.sonar.waypoint" => gamepad ? "LT扳机，单次短按" : "退格键",
            "kb.menu.settings" => "F3键",
            _ => null,
        };

        internal static string? Short(string id, bool gamepad) => id switch
        {
            "kb.sound.preview" => gamepad ? "LT" : "V",
            "kb.sonar.waypoint" => gamepad ? "LT" : "退格",
            "kb.menu.settings" => "F3",
            _ => null,
        };
    }
}
