using WkAccess.TeleportCheck;

namespace WkAccess.BM;

public static class InteractMonitor
{
    public static void ForceReannounce() => TestState.RecordForceReannounce();
}
