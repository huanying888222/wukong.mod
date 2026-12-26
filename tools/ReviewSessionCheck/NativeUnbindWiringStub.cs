// 复查回放没有打开原生键盘改键页，实际清空由 NativeUnbindCheck 验证。
namespace WkAccess.A11yMod;
internal static class NativeKeySettings
{
    internal static bool SuppressModKey(UnrealEngine.InputCore.FKey key) => false;
    internal static void ReleaseKey(UnrealEngine.InputCore.FKey key) { }
}
