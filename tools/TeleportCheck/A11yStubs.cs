using WkAccess.TeleportCheck;

namespace WkAccess.A11y;

public static class A11yLog
{
    public static void Debug(string message) => TestState.RecordLog("Debug", message);
    public static void Info(string message) => TestState.RecordLog("Info", message);
    public static void Warning(string message) => TestState.RecordLog("Warning", message);
    public static void Error(string message) => TestState.RecordLog("Error", message);
}

public static class A11yTolk
{
    public static void Speak(string text, bool interrupt = false, bool bypassSuppress = false, bool bypassBannerHold = false)
        => TestState.RecordSpeech(text);
}

public static class SpatialBeep
{
    public static bool IsReady => TestState.SpatialBeepReady;
}
