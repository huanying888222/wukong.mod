namespace WkAccess.A11yMod
{
    // 仅让旧 SettingsRegistry.ApplyLoaded 的扫描半径白名单调用在 before 探针里可编译；本探针不测扫描半径。
    internal static class ScanRadiusSettings
    {
        internal static bool RejectsOutOfRangeCycle(string key) => false;
    }
}
