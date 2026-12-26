// 第26项测试适配：旧 ControlBoundaryCheck 只链接 KeyboardPoller 等控制层文件，不含游戏原生
// 改键对象、真实 Harmony 挂载和第26项生产适配。这里仅补上接线后的两个调用签名，让原
// 35 条控制回归按“当前无原生改键页、适配器不接管”的原行为运行。删除功能的真实判定由
// tools/NativeUnbindCheck 直接链接五份生产文件验证；本文件不是生产代码，也不参与交付功能。
namespace WkAccess.A11yMod;

internal static class NativeKeySettings
{
    internal static bool SuppressModKey(UnrealEngine.InputCore.FKey key) => false;
    internal static void ReleaseKey(UnrealEngine.InputCore.FKey key) { }
}
