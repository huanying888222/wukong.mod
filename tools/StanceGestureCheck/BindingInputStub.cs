// 本工具只驱动旧操作。组合分发由 ModBindingWiredCheck 链接正式源码验证。
using UnrealEngine.InputCore;
namespace WkAccess.A11yMod;
internal static class BindingInput
{
    internal static bool Editing => false;
    internal static void NotifyKeyboardStale() { }
    internal static bool Modal => false;
    internal static bool IsPad(FKey k) => false;
    internal static void Reset() { }
    internal static bool KeyDown(FKey k, bool s, bool c, bool a) => false;
    internal static bool KeyUp(FKey k) => false;
    internal static bool Pad(FKey k, bool down) => false;
    internal static bool Tick(bool l, bool r) => false;
    internal static void ClearGestures() { }
    internal static void Disconnect() { }
    // AD659-06: only needed to compile shared XInputPoller; stub BindingPad is never installed here.
    internal static BindingContext CurrentBindingContext() => BindingContext.World;
}
