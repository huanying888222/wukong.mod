// AD659-06 第五批旧 ModBindingWiredCheck 的最小新依赖替身，只为旧 10 例改键回归可链接。
// 本文件不验证原生改绑/注入；这些由 tools\BindingNativeCheck 直接链接真实生产实现。镜像旧测试仍视为原生默认。
namespace b1
{
    public enum EInputActionType
    {
        None = 0, SwitchWeaponPoseHeavy = 101, SwitchWeaponPoseProp = 102,
        SwitchWeaponPosePoke = 103, ToggleCloudMove = 104,
    }
}

namespace WkAccess.A11yMod
{
    internal static class BindingNative
    {
        internal static bool IsInjectedCallback(b1.EInputActionType actionType, out bool allow) { allow = false; return false; }
        internal static bool UsesOriginalGesture(string id) => true;
        internal static bool CanRun(string id, bool pad, BindingContext context) => false;
        internal static bool TryRun(string id, bool pad) => false;
        internal static void Reset() { }
    }
}
