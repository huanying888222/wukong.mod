// Test substitutes for the game's window, availability and screen-reader device only.
namespace WkAccess.A11y
{
    internal static class A11yTolk
    {
        internal const bool Suppressed = false;
        internal static readonly Queue<string> Speech = new();
        internal static void Speak(string text, bool interrupt) => Speech.Enqueue(text);
    }
}

namespace WkAccess.A11yMod
{
    internal static class SettingsMenu { internal static bool IsOpen => false; }
    internal static class GameWindow { internal static bool IsForeground() => true; }
    internal static class FThreading { internal static bool IsInGameThread() => true; }
}
namespace WkAccess.BM.UI
{
    internal static class ReviewMode { internal static bool IsOpen => false; }
}
namespace WkAccess.BM.Navigation
{
    internal static class NavigationBeacon { internal static bool IsEnabled => true; }
    internal static class EnvironmentScanner { internal static bool ScanAmbientCreatures => false; }
    internal static class NavMenu
    {
        internal enum Mode { Idle }
        internal static Mode CurrentMode => Mode.Idle;
    }
}
