namespace WkAccess.TravelBoundaryCheck
{
    public static class CameraDevice
    {
        public static int Key;
        public static bool Foreground = true;
        public static List<double> Pings = new();
    }
    public static class BeaconClock
    {
        static long ms = 100000;
        public static System.DateTime UtcNow => new(ms * 10000, DateTimeKind.Utc);
        public static void Advance(long delta) => ms += delta;
        public static void Anchor(FVector pos, long age)
        {
            NavigationBeacon.ResetRoute();
            NavigationBeacon.RefreshUiGate();
            NavigationBeacon.Update(new[]{default(FVector),pos},new[]{0f,1000f},0,default,0,pos);
            Advance(age);
        }
    }
}
namespace b1
{
    public enum EnPageID { Confirm = 1001, ConfirmThree, GMConfirm, ShaderCompilingConfirm, TakePhoto, QTEInteract, Map, TravelNotesMain, BattleMainCon = 2, Story = 35 }
    public enum EGSInputMode { GameOnly }
    public static class GSG { public static object? Context => null; }
    public class BGW_EnhancedInputMgrV2
    {
        public BGW_EnhancedInputMgrV2? InputModeTracker => null;
        public EGSInputMode InputMode => EGSInputMode.GameOnly;
        public static BGW_EnhancedInputMgrV2? Get(object ctx) => null;
    }
}
namespace WkAccess.BM.Locale { static class EnumLocale { public static string Page(EnPageID page) => page.ToString(); } }
namespace WkAccess.A11yMod
{
    static class ReviewMode { public static bool IsOpen => false; }
    static class PlayerAttrMenu { public static bool IsOpen => false; }
    static class GameWindow { public static bool IsForeground() => CameraDevice.Foreground; }
}
namespace WkAccess.A11yMod.Features.Control
{
    static class ControlCameraInput { public static bool IsKeyDown(int key) => CameraDevice.Key == key; }
}
namespace WkAccess.BM.Features.Control
{
    class ControlLockAttemptToken { public static ControlLockAttemptToken Shared = new(); public void Cancel() {} }
}
