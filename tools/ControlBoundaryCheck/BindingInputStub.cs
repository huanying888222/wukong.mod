// 本工具只驱动旧操作。组合分发由 ModBindingWiredCheck 链接正式源码验证。
using UnrealEngine.InputCore;
namespace WkAccess.A11yMod;
internal static class BindingInput
{
    internal static bool Editing => false;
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
    // AD659-06 持续键最小链接依赖：边界工具只驱动旧操作，不接持续状态机。
    internal static void NotifyKeyboardStale() { }
    // 完整接线镜像里 XInputPoller 会询问这两个持续键转接点；旧边界工具本身不驱动它们。
    internal static bool LastPadWasContinuous { get; set; }
}
