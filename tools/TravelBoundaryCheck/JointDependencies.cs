// 仅隔离未参与本专项的宿主或业务端口。
namespace WkAccess.A11yMod
{
    static class BindingPrompts
    {
        internal static string LockWithoutScan(bool pad) => pad ? "请先短按选择目标" : "先按 I 扫一个怪";
        internal static string MissingBuildingTarget() => "先按 U 扫一个建筑";
        internal static string MissingInteractTarget() => "先按 O 扫一个可交互物";
        internal static string NoLockForTeleport() => "没有锁定的目标，先按回车键锁定";
    }
    static class BindingKeyText { internal static string Label(string id, bool pad) => "Shift+回车键"; }

}
