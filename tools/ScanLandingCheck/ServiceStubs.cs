using UnrealEngine.Runtime;

namespace WkAccess.ScanLandingCheck
{
    public static class GameStateTest
    {
        public static void Set(string map, int level, int mapId, bool inGame = true)
        {
            WkAccess.BM.GameState.CurrentMapName = map;
            WkAccess.BM.GameState.CurrentLevelId = level;
            WkAccess.BM.GameState.IsInGame = inGame;
            WkAccess.BM.GameState.IsTutorialMap = false;
            AreasData.TestMapIds[map] = mapId;
        }
    }

    public static class RouteFollowerTest
    {
        public static object? ActiveOwner;
        public static void Reset() { ActiveOwner = null; }
    }
}

namespace WkAccess.A11y
{
    using WkAccess.ScanLandingCheck;
    public static class A11yLog
    {
        public static void Debug(string message) => TestState.PutLog("Debug", message);
        public static void Info(string message) => TestState.PutLog("Info", message);
        public static void Warning(string message) => TestState.PutLog("Warning", message);
        public static void Error(string message) => TestState.PutLog("Error", message);
        public static void WarningLimited(string key, Exception ex) => TestState.PutLog("Warning", key + ":" + ex.GetType().Name);
    }
    public static class A11yTolk
    {
        public static void Speak(string text, bool interrupt = false, bool bypassSuppress = false, bool bypassBannerHold = false)
            => TestState.PutSpeech(text);
    }
    public static class SpatialBeep { public static bool IsReady => false; }
}

namespace WkAccess.A11y.UE
{
    using WkAccess.ScanLandingCheck;
    public static class WkUtils
    {
        public static UWorld? GetWorld() => TestState.World;
        public static APawn? GetControlledPawn() => TestState.Pawn;
        public static AController? GetPlayerController() => TestState.Controller;
    }
}

namespace WkAccess.BM
{
    public static class GameState
    {
        public static string CurrentMapName { get; set; } = "test://map10";
        public static int CurrentLevelId { get; set; } = 10;
        public static bool IsInGame { get; set; } = true;
        public static bool IsTutorialMap { get; set; }
    }
}

namespace WkAccess.BM.Navigation
{
    using WkAccess.ScanLandingCheck;
    using UnrealEngine.Engine;
    using UnrealEngine.Runtime;

    public sealed class ScanTarget
    {
        public string Name = "";
        public FVector Position;
        public AActor? Actor;
    }

    public static class EnvironmentScanner
    {
        public static ScanTarget? LastSpokenEnemy, LastSpokenInteract, LastSpokenBuilding;
        public static FVector ResolveLiveTargetPos(AActor actor) => actor.GetActorLocation();
        public static double RecalcAzimuth(FVector p) => 0;
        public static string AzimuthToWord(double a) => "前";
    }

    public static class AreasData
    {
        public static readonly Dictionary<string, int> TestMapIds = new()
        { ["test://map10"] = 10, ["test://map25"] = 25, ["test://map98"] = 98 };
        public static int MapIdFromMapName(string name) => TestMapIds.TryGetValue(name ?? "", out var id) ? id : -1;
        public static string NormalizeName(string? n) => n ?? "";
    }

    public static class RouteFollower
    {
        public static bool IsFollowing => RouteFollowerTest.ActiveOwner != null;
        public static object? CurrentOwner => RouteFollowerTest.ActiveOwner;
        public static void StartFollowTo(string name, float x, float y, float z, object? owner, object? backup = null, float arrive = 0)
            => RouteFollowerTest.ActiveOwner = owner;
        public static void StopIfOwner(object? owner)
        { if (ReferenceEquals(RouteFollowerTest.ActiveOwner, owner)) RouteFollowerTest.ActiveOwner = null; }
        public static void Stop() => RouteFollowerTest.ActiveOwner = null;
    }

    public static class TeleportPreloader
    {
        public static Task? Pending;
        public static void Abort(string why) => TestState.PreloadAborts++;
        public static Task? Arm(string name, float x, float y, float z)
        {
            TestState.NotePreloadArm(name, new FVector(x, y, z));
            return Pending ?? Task.CompletedTask;
        }
        public static void ReleaseAfterArrival() => TestState.NotePreloadRelease();
    }

    public static class MapBoundsProvider
    {
        public static bool ForceSameMap = true;
        public static bool IsSameMap(FVector position, string name, bool live, bool trustedCoords = false) => ForceSameMap;
    }
}

namespace WkAccess.BM
{
    public static class InteractMonitor { public static void ForceReannounce() { } }
}

namespace WkAccess.BM.Battle
{
    internal static class BattleNamespaceStub { }
}

namespace WkAccess.A11yMod
{
    public static class SettingsMenu { public static bool IsOpen; }
    public static class KeyTable { public static string KeyTextOf(string id) => "测试键"; }
    public static class ReviewMode { public static bool IsOpen; }
    public static class EnvironmentScanSpeaker { public static bool IsInputPageBlocked() => false; }
}
