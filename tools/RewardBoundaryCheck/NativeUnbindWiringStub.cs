// 奖励回放不加载原生改键页，关闭确认框只需提供相应通知接收端。
namespace WkAccess.A11yMod;
internal static class NativeKeySettings
{
    internal static void NotifyDialogClosed() { }
}
