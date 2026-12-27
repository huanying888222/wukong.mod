namespace WkAccess.A11y;

/// <summary>
/// AD659 第 41 项：原本只有音量、没有独立开关的提示音的状态。
/// 只保存管理页需要的真值，不持有设备、订阅、线程或缓存；旧开关与旧音量仍留在原模块。
/// </summary>
internal static class SoundCueState
{
    static bool _scanEnemy = true;
    static bool _scanBuilding = true;
    static bool _scanInteract = true;
    static bool _nearEnabled = true;
    internal const int DefaultNearVolume = 50;
    static int _nearVolume = DefaultNearVolume;

    internal static bool IsScanEnabled(ScanKind kind) => kind switch
    {
        ScanKind.Enemy => _scanEnemy,
        ScanKind.Building => _scanBuilding,
        _ => _scanInteract,
    };

    internal static void SetScanEnabled(ScanKind kind, bool enabled)
    {
        switch (kind)
        {
            case ScanKind.Enemy: _scanEnemy = enabled; break;
            case ScanKind.Building: _scanBuilding = enabled; break;
            default: _scanInteract = enabled; break;
        }
    }

    internal static bool NearEnabled => _nearEnabled;
    internal static void SetNearEnabled(bool enabled) => _nearEnabled = enabled;

    internal static int NearVolume => _nearVolume;
    internal static void SetNearVolume(int percent) => _nearVolume = Math.Max(0, Math.Min(100, percent));

    /// <summary>重新贴配置前恢复缺项默认；旧模块自己的开关/音量由管理页注册时一并复位。</summary>
    internal static void ResetForConfigLoad()
    {
        _scanEnemy = _scanBuilding = _scanInteract = true;
        _nearEnabled = true;
        _nearVolume = DefaultNearVolume;
    }
}
