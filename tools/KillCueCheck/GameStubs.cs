// 离线替身：只替换引擎/游戏对象、UI/读屏出口和与本次规则无关的旧模块。
// 击杀规则、归属遍历、去重、播放器、设置注册/落盘与菜单导航全部来自正式源码。
using b1;

namespace UnrealEngine.Engine
{
    public class UObject
    {
        public IntPtr Address;
        public bool IsDestroyed;
        public UWorld? World;
        public UObject() { }
    }

    public struct FVector
    {
        public float X, Y, Z;
        public FVector(float x, float y, float z) { X = x; Y = y; Z = z; }
    }

    public struct FRotator
    {
        public float Yaw;
        public FRotator(float yaw) { Yaw = yaw; }
    }

    public class UWorld : UObject { public string Tag = ""; }
    public class AController : AActor
    {
        public FRotator Rotation;
        public FRotator GetControlRotation() => Rotation;
    }
    public class APawn : AActor
    {
        public AController? Controller;
        public AController? GetController() => Controller;
    }
    public class AActor : UObject
    {
        public string Name = "";
        public object? Bar;
        public FVector Location;
        public int Calls;
        public Func<AActor?>? OwnerFn;
        public Func<APawn?>? InstigatorFn;
        public Func<AController?>? InstigatorControllerFn;
        public Func<FVector>? LocationFn;
        public Func<bool>? DestroyedFn;
        public FVector GetActorLocation() { Calls++; return LocationFn != null ? LocationFn() : Location; }
        public AActor? GetOwner() { Calls++; return OwnerFn?.Invoke(); }
        public APawn? GetInstigator() { Calls++; return InstigatorFn?.Invoke(); }
        public AController? GetInstigatorController() { Calls++; return InstigatorControllerFn?.Invoke(); }
    }
}

namespace b1
{
    public class BGUCharacterCS : AActor { }
    public static class BGUFunctionLibraryCS
    {
        public static Func<AActor, AActor, bool>? Hostility;
        public static bool BGUIsEnemyTeam(AActor self, AActor other) => Hostility?.Invoke(self, other) ?? false;
    }
    public sealed class BUC_UnitBarInfoData { public BtlShare.EBGUBloodBarType BarType; }
    public static class BGU_DataUtil
    {
        public static T? GetReadOnlyData<T>(AActor victim) where T : class => victim.Bar as T;
    }
    public sealed class BGW_EventCollection
    {
        public static BGW_EventCollection Instance { get; } = new();
        public static BGW_EventCollection? Get(UObject? world) => world == null ? null : Instance;
        public event global::b1.EventDelDefine.Del_Void_ActorActor? Evt_BGW_BeKilled;
        public int SubscriberCount => Evt_BGW_BeKilled?.GetInvocationList().Length ?? 0;
        public Delegate[] Handlers => Evt_BGW_BeKilled?.GetInvocationList() ?? Array.Empty<Delegate>();
        public void Raise(AActor victim, AActor killer) => Evt_BGW_BeKilled?.Invoke(victim, killer);
    }
}

namespace b1.EventDelDefine
{
    public delegate void Del_Void_ActorActor(AActor victim, AActor killer);
}

namespace BtlShare
{
    public enum EBGUBloodBarType { EnemyBar, EliteBar, BossBar }
}

namespace WkAccess.BM
{
    public static class GameState
    {
        public static string CurrentMapName = "test-map";
        public static int CurrentLevelId = 101;
    }
}

namespace WkAccess.A11y.UE
{
    public static class WkUtils
    {
        public static APawn? Controlled;
        public static AController? Controller;
        public static UWorld? World;
        public static APawn? GetControlledPawn() => Controlled;
        public static AController? GetPlayerController() => Controller;
        public static UWorld? GetWorld() => World;
    }
}

namespace WkAccess.BM.Navigation
{
    public static class EnvironmentScanner
    {
        public static Func<AActor, string>? Resolve;
        public static string ResolveUnitName(AActor actor, out int id) { id = 0; return Resolve?.Invoke(actor) ?? actor.Name; }
    }
}

namespace WkAccess.BM.Battle
{
    public static class SoundHintSpeaker
    {
        public static readonly List<string> Kills = new();
        public static void NoteKill(string name) { Kills.Add(name); }
    }
    public static class CombatGate { public static int Notified; public static void NotifyUnitKilled(AActor victim) => Notified++; }
    public static class CombatTracker { public static int Notified; public static void NotifyUnitKilled(AActor victim) => Notified++; }
}

namespace WkAccess.A11y
{
    internal static class MonotonicClock { internal static long Now; }
    public static class A11yLog
    {
        public static readonly List<string> Warnings = new();
        public static readonly List<string> Infos = new();
        public static void Info(string s) => Infos.Add(s);
        public static void Warning(string s) => Warnings.Add(s);
        public static void Error(string s) => Warnings.Add(s);
        public static void Debug(string s) { }
        public static void Clear() { Warnings.Clear(); Infos.Clear(); }
    }
    public static class A11yTolk
    {
        public static readonly List<string> Calls = new();
        public static bool Suppressed;
        public static void Speak(string text, bool interrupt = false, bool bypassSuppress = false) => Calls.Add(text);
        public static void Clear() { Calls.Clear(); Suppressed = false; }
    }
    public static class FailureLog
    {
        public static void Report(string m, string a, string s, Exception ex, string fallback) { }
        public static void Recover(string m, string a, string s, string evidence) { }
    }
    public static class SpeechHistory
    {
        public static readonly List<string> Events = new();
        public static int Count => Events.Count;
        public static void AddEvent(string text) => Events.Add(text);
        public static void Clear() => Events.Clear();
    }
}

namespace WkAccess.BM.UI
{
    public static class ReviewMode
    {
        public static bool IsOpen;
        public static void Toggle() => IsOpen = !IsOpen;
        public static void Stop() => IsOpen = false;
    }
}

namespace WkAccess.A11yMod
{
    public sealed class MenuAction
    {
        public string Name = "";
        public Action Run = delegate { };
    }
    public sealed class MenuListItem
    {
        public Func<string> Text = () => "";
        public Func<string>? Explain;
        public Func<List<string>>? Drill;
        public List<MenuAction> Actions = new();
    }
    public sealed class MenuList
    {
        public string Title = "";
        public string Header = "";
        public List<MenuListItem> Items = new();
    }
    public static class MenuGate
    {
        public static bool CanOpenInBattle(out string why) { why = ""; return true; }
        public static void CancelPendingExit() { }
    }
    public static class KeyCapture { public static void Cancel() { } }
}

namespace WkAccess.BM.Navigation
{
    using WkAccess.A11yMod;
    public static class NavMenu
    {
        public static void HandOffToSettings() { }
        public static string StationText(StoryData.StoryStation s, int index, int total) => s.Name;
        public static void TryTeleportStation(StoryData.StoryStation s) { }
        public static void TryLockStation(StoryData.StoryStation s) { }
    }
    public static class StoryData
    {
        public sealed class StoryStation { public string Name = ""; }
        public sealed class StoryLine { public string Name = ""; public List<StoryStation> Route = new(); }
    }
}

namespace WkAccess.BM.Navigation
{
    internal static class MapBoundsProvider { public static double AutomaticBuildingScanRadius => 150; }
}
