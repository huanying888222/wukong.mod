using WkAccess.A11y;
namespace WkAccess.BM.Navigation;

// Configuration is shared with the original sound menu and its preview.
internal static class NavigationBeacon
{
    public static bool IsEnabled { get; private set; } = true;
    public static int BeaconIntervalMs { get; private set; } = 500;
    public static int BeaconTone => SpatialBeep.BeaconTone;
    public static int BeaconVolume => SpatialBeep.BeaconVolume;
    public static void SetBeaconTone(int value) => SpatialBeep.SetBeaconTone(value);
    public static void SetBeaconVolume(int value) => SpatialBeep.SetBeaconVolume(value);
    public static void SetBeaconIntervalMs(int value) => BeaconIntervalMs = Math.Min(2000, Math.Max(100,value));
    public static void SetEnabled(bool on)
    {
        IsEnabled = on;
        if (!on) SpatialBeep.StopDedicated();
    }
    public static void Stop() => SetEnabled(false);
}
