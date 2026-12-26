using WkAccess.TravelBoundaryCheck;

namespace WkAccess.A11y;

public static class A11yLog
{
    public static void Debug(string message) => NavTestState.RecordLog("Debug", message);
    public static void Info(string message) => NavTestState.RecordLog("Info", message);
    public static void Warning(string message) => NavTestState.RecordLog("Warning", message);
    public static void Error(string message) => NavTestState.RecordLog("Error", message);
}

public static class A11yTolk
{
    public static void Speak(string text, bool interrupt = false, bool bypassSuppress = false, bool bypassBannerHold = false)
        => NavTestState.RecordSpeech(text, interrupt, bypassSuppress, bypassBannerHold);
}

public static class SpatialBeep
{
    public static int BeaconTone, BeaconVolume;
    public static string BeaconToneName => "test";
    public static void SetBeaconTone(int tone) => BeaconTone = tone;
    public static void SetBeaconVolume(int v) => BeaconVolume = v;
    public static void StopDedicated() {}
    public static void PlaySampleDedicated(double a, double d) => CameraDevice.Pings.Add(a);
    public static bool IsReady => NavTestState.SpatialBeepReady;

    public static bool PlayRadar(double azimuthDeg, double distMeters)
        { NavTestState.RecordGeneric("SpatialBeep.PlayRadar",
            new[]
            {
                new KeyValue { Key = "azimuth", Value = azimuthDeg.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) },
                new KeyValue { Key = "dist", Value = distMeters.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) },
            });
        return true;
    }

    public static void UpdateAzimuth(double azimuthDeg, double distMeters)
        => NavTestState.RecordGeneric("SpatialBeep.UpdateAzimuth",
            new[]
            {
                new KeyValue { Key = "azimuth", Value = azimuthDeg.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) },
                new KeyValue { Key = "dist", Value = distMeters.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) },
            });
}
