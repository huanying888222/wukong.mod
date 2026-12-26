// 仅隔离未参与本专项的宿主或业务端口。
namespace WkAccess.A11yMod
{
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
    static class BindingActions
    {
        internal static void Install() { }
        internal static void Stop() { }
        internal static bool CanRun(string id, bool pad, BindingContext context) => !id.StartsWith("kb.teleport.",StringComparison.Ordinal);
    }

}
