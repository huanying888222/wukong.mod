// 仅旧 ControlBoundaryCheck 在完整接线镜像里编译 XInputPoller 的停靠面。
// 旧 C01-C35 不验证第42项；真实省生产闸门由 StanceGestureCheck 完整回放。
namespace WkAccess.A11yMod.Features.Control
{
    internal enum StanceDirection { Left = 0, Up = 1, Right = 2 }
}
namespace WkAccess.A11yMod.Patches
{
    internal static class StanceGestureGate
    {
        internal static void Cancel(string reason) { }
        internal static void NoteNonGamepadKey() { }
        internal static void NoteOtherGamepadKey() { }
        internal static void NoteDirectionDown(WkAccess.A11yMod.Features.Control.StanceDirection direction, bool eligible) { }
        internal static void NoteDirectionUp(WkAccess.A11yMod.Features.Control.StanceDirection direction, bool shortPress, bool eligible, bool teleportRequested) { }
        internal static void NoteChordBlocked() { }
    }
}
