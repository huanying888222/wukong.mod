namespace WkAccess.A11yMod
{
    static class CameraTurnKeys { public static void CancelSeek(string why) { } }
    static class AutoPath { public static void NotePlayerTurnedCamera(string how) { } }
}

namespace WkAccess.BM.UI
{
    static class CgSpeaker { public static bool IsInCg => false; }
    static class ReviewMode { public static bool IsOpen => false; }
}
