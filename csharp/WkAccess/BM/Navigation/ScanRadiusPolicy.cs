namespace WkAccess.BM.Navigation;

/// <summary>
/// 三类主动扫描的玩家范围选择（仅状态和取值，不枚举世界、不订阅、不安排刷新）。
/// 扫描器每次已有的主动扫描都从这里读同一个生效值；F3 菜单和持久化也只读写这里的档位索引。
/// 怪物、交互物是固定档；建筑第 0 档为“自动”，其数值由 <see cref="MapBoundsProvider"/> 按地图测得。
/// </summary>
public static class ScanRadiusPolicy
{
    public static readonly double[] EnemyChoicesMeters = { 30, 60, 100, 150, 200, 300 };
    public static readonly double[] InteractChoicesMeters = { 50, 100, 150, 200, 300 };
    /// <summary>建筑档位：索引 0 = 自动，1..6 = 固定 100/150/200/300/400/500 米。</summary>
    public static readonly double[] BuildingFixedChoicesMeters = { 100, 150, 200, 300, 400, 500 };
    public const int BuildingAutoIndex = 0;
    public const int BuildingChoiceCount = 7;

    public const int EnemyDefaultIndex = 1;       // 60 米
    public const int InteractDefaultIndex = 1;    // 100 米
    public const int BuildingDefaultIndex = 0;    // 自动

    static int _enemyIndex = EnemyDefaultIndex;
    static int _interactIndex = InteractDefaultIndex;
    static int _buildingIndex = BuildingDefaultIndex;

    public static int EnemyIndex => _enemyIndex;
    public static int InteractIndex => _interactIndex;
    /// <summary>已选档位索引（含自动档 0）；它只是设置，不是地图测得的半径。</summary>
    public static int BuildingIndex => _buildingIndex;

    public static bool IsValidEnemyIndex(int index) => index >= 0 && index < EnemyChoicesMeters.Length;
    public static bool IsValidInteractIndex(int index) => index >= 0 && index < InteractChoicesMeters.Length;
    public static bool IsValidBuildingIndex(int index) => index >= BuildingAutoIndex && index < BuildingChoiceCount;

    /// <summary>设置本次运行的选择。非法档位不改变当前状态，由调用方/设置校验决定如何回退。</summary>
    public static bool TrySetEnemyIndex(int index)
    {
        if (!IsValidEnemyIndex(index)) return false;
        _enemyIndex = index;
        return true;
    }

    public static bool TrySetInteractIndex(int index)
    {
        if (!IsValidInteractIndex(index)) return false;
        _interactIndex = index;
        return true;
    }

    public static bool TrySetBuildingIndex(int index)
    {
        if (!IsValidBuildingIndex(index)) return false;
        _buildingIndex = index;
        return true;
    }

    /// <summary>设置每次重建注册表时先回到默认；随后由已保存的合法档位覆盖。</summary>
    public static void ResetToDefaults()
    {
        _enemyIndex = EnemyDefaultIndex;
        _interactIndex = InteractDefaultIndex;
        _buildingIndex = BuildingDefaultIndex;
    }

    // ── 扫描实际使用的三个半径（米）。每类只读自己的档位，互不串值。 ──
    public static double EnemyRadiusMeters => EnemyChoicesMeters[_enemyIndex];
    public static double InteractRadiusMeters => InteractChoicesMeters[_interactIndex];
    public static bool IsBuildingAuto => _buildingIndex == BuildingAutoIndex;

    /// <summary>
    /// 建筑当前生效半径。自动档只在这里向地图尺寸缓存取测量值；固定档直接返回所选固定值，
    /// 不经过自动上限，也不读取/伪装成地图测量结果。
    /// </summary>
    public static double BuildingRadiusMeters => IsBuildingAuto
        ? MapBoundsProvider.AutomaticBuildingScanRadius
        : BuildingFixedChoicesMeters[_buildingIndex - 1];

    public static string EnemyDisplayText => $"当前{EnemyRadiusMeters:0}米";
    public static string InteractDisplayText => $"当前{InteractRadiusMeters:0}米";

    /// <summary>
    /// F3 浏览和切换共用的实时读句；不缓存地图数值，每次调用只取一次当前生效半径。
    /// 自动档明确念出模式及实际值；固定档明确念出固定模式及固定值。
    /// </summary>
    public static string BuildingDisplayText
    {
        get
        {
            double radius = BuildingRadiusMeters;
            return IsBuildingAuto ? $"自动，当前{radius:0}米" : $"固定，当前{radius:0}米";
        }
    }
}
