using WkAccess.TravelBoundaryCheck;

namespace WkAccess.BM
{
    public static class GameState
    {
        public static bool IsInGame => true;
        public static bool IsBattleMainShowing => true;
        public static int[] VisiblePages => Array.Empty<int>();
        public static bool IsTutorialMap => NavTestState.Tutorial;
        public static string CurrentMapName => NavTestState.CurrentMapName;
        public static int CurrentLevelId => NavTestState.CurrentLevelId;
        public static int CurrentChapter => NavTestState.CurrentChapterEvent;
    }
}

namespace WkAccess.BM.Battle
{
    public static class DefeatSpeaker
    {
        static Action<string>? _defeated;
        public static int DefeatedSubscriberCount { get; private set; }

        public static event Action<string>? Defeated
        {
            add { _defeated += value; DefeatedSubscriberCount++; }
            remove { _defeated -= value; DefeatedSubscriberCount--; }
        }

        public static void RaiseDefeated(string name)
        {
            NavTestState.DefeatName = name;
            _defeated?.Invoke(name);
        }
    }
}

namespace CSharpModBase
{
    public static class Common
    {
        public static string ModDir = ".";
    }
}

namespace WkAccess
{
    public static class BuildInfo
    {
        public static string ModName = "WkAccess";
    }
}
