using WkAccess.BM.Navigation;

namespace WkAccess.A11yMod;

/// <summary>
/// 第 59 项的三个 F3 设置条目：只向已有“导航辅助”组追加，沿用 SettingKind.Cycle 的回车切换、
/// SettingRegistry 的落盘/启动回贴和原键鼠手柄分发。这里不订阅输入、不发起扫描，也不缓存读句。
/// 保存的是档位索引（建筑 0 = 自动），不是自动算出的米数。
/// </summary>
public static class ScanRadiusSettings
{
    public const string EnemyKey = "nav.scanRadiusEnemy";
    public const string InteractKey = "nav.scanRadiusInteract";
    public const string BuildingKey = "nav.scanRadiusBuilding";

    /// <summary>这三个键的旧配置只接受实际存在的档位；越界不按通用 Cycle 的取模规则猜一个档。</summary>
    public static bool RejectsOutOfRangeCycle(string key)
        => key == EnemyKey || key == InteractKey || key == BuildingKey;

    static readonly string[] EnemyValues = { "30米", "60米", "100米", "150米", "200米", "300米" };
    static readonly string[] InteractValues = { "50米", "100米", "150米", "200米", "300米" };
    static readonly string[] BuildingValues = { "自动", "100米", "150米", "200米", "300米", "400米", "500米" };

    /// <summary>
    /// 在 <see cref="SettingsRegistry.Build"/> 每次重建注册表时调用一次（加在导航辅助组尾，保持旧条目序号）。
    /// 先复位默认档位，随后 SettingsRegistry 把 WkConfig 里合法且显式保存的档位贴回；旧配置没有这些键就是默认值。
    /// </summary>
    public static void Register(SettingGroup group)
    {
        ScanRadiusPolicy.ResetToDefaults();
        group.Items.Add(Create(EnemyKey, "怪物扫描距离", EnemyValues,
            ScanRadiusPolicy.EnemyDefaultIndex,
            () => ScanRadiusPolicy.EnemyIndex,
            index => ScanRadiusPolicy.TrySetEnemyIndex(index),
            () => ScanRadiusPolicy.EnemyDisplayText));
        group.Items.Add(Create(InteractKey, "交互物扫描距离", InteractValues,
            ScanRadiusPolicy.InteractDefaultIndex,
            () => ScanRadiusPolicy.InteractIndex,
            index => ScanRadiusPolicy.TrySetInteractIndex(index),
            () => ScanRadiusPolicy.InteractDisplayText));
        group.Items.Add(Create(BuildingKey, "建筑扫描距离", BuildingValues,
            ScanRadiusPolicy.BuildingDefaultIndex,
            () => ScanRadiusPolicy.BuildingIndex,
            index => ScanRadiusPolicy.TrySetBuildingIndex(index),
            () => ScanRadiusPolicy.BuildingDisplayText));
    }

    static SettingDef Create(string key, string name, string[] values, int defaultIndex,
        Func<int> read, Func<int, bool> apply, Func<string> display)
    {
        return new SettingDef
        {
            Key = key,
            Name = name,
            Kind = SettingKind.Cycle,
            DefaultInt = defaultIndex,
            CycleValues = values,
            ReadCycle = read,
            // 只接受约定档位；非法值不改变当前索引，合法性在注册表的启动回贴处先筛一次。
            ApplyCycle = index => { apply(index); },
            ValueProvider = display,
        };
    }
}
