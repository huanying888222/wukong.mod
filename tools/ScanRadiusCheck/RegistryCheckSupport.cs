using WkAccess.BM.Navigation;

namespace WkAccess.A11yMod;

/// <summary>
/// 只供离线回放：真实 SettingsRegistry 的 Build()/Init() 牵涉全部其它设置模块与游戏 API，测试不链接整套工程。
/// 这里补 Groups 容器和调用真实私有 ApplyLoaded 的入口；ValueText/CycleNext/ApplyLoaded 本身
/// 全部由 run.ps1 从接线镜像的正式 SettingsRegistry.cs 原样抽取，不重写算法。
/// </summary>
public static partial class SettingsRegistry
{
    static List<SettingGroup> _checkGroups = new();
    public static IReadOnlyList<SettingGroup> Groups => _checkGroups;

    public static void ResetGroupsForCheck()
    {
        _checkGroups = new List<SettingGroup>();
    }

    public static SettingGroup AddGroupForCheck(string name)
    {
        var g = new SettingGroup { Name = name };
        _checkGroups.Add(g);
        return g;
    }

    public static void ApplyLoadedForCheck(SettingDef d) => ApplyLoaded(d);
}
