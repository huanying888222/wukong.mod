// Test-only link dependencies for the fully wired AD659-04 mirror.
// TravelBoundaryCheck compiles the real mirror SceneMonitor.OnEvtUIActived;
// its baseline stubs predate Cinema group's two calls from that method.
// These no-op endpoints only satisfy linking; they assert or alter nothing.
namespace WkAccess.TravelBoundaryCheck
{
    internal static class StoryEvents
    {
        public static void PageChanged(b1.EnPageID page, bool active) { }
        public static void Recheck() { }
    }

    internal static class SubtitleSpeaker
    {
        public static void PageChanged(bool active) { }
    }

    internal static class StoryMediaSignals
    {
        public static void NotifyEnteredGame() { }
        public static void NotifyChapterPauseChanged(bool paused) { }
    }
}
