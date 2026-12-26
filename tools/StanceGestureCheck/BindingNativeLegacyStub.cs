// AD659-06 第五批旧 StanceGestureCheck 的最小新依赖替身，只为让旧 47 例默认路径回归可链接。
// 本文件不验证改绑/注入；这些由 tools\BindingNativeCheck 直接链接真实生产实现。镜像旧测试仍视为原生默认。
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
        internal static bool TryRun(string id, bool pad) => false;
        internal static void Reset() { }
    }
}
