// 只模拟 WaypointSonar.Poll 会用到的游戏事实（位置、地图、暂停与目标事件壳）。
// 节拍、距离、失效判断、扫描切换全部走真实 WaypointSonar.cs；本文件没有节拍公式。
using WkAccess.A11y;
using WkAccess.BM.Navigation;

namespace MarkerDirectionCheck
{
    /// <summary>WaypointSonar.NowMs 的唯一测试替换点，由 run.py 精确注入生成源。</summary>
    public static class TestClock
    {
        public static long NowMs;
    }

    public static class World
    {
        public static AActor? PlayerPawn = new AActor();
        public static bool InGame = true;
        public static bool CanOperate = true;
        public static bool Paused;
        public static int MapId;
        public static double AzimuthDeg;

        public static void Reset()
        {
            PlayerPawn = new AActor { Location = new FVector(0, 0, 0) };
            InGame = true;
            CanOperate = true;
            Paused = false;
            MapId = 0;
            AzimuthDeg = 0;
            EnvironmentScanner.LastSpokenKind = ScanKind.Enemy;
            EnvironmentScanner.LastSpokenEnemy = null;
            EnvironmentScanner.LastSpokenBuilding = null;
            EnvironmentScanner.LastSpokenInteract = null;
        }
    }
}

public struct FVector
{
    public float X, Y, Z;
    public FVector(float x, float y, float z) { X = x; Y = y; Z = z; }
}

public class AActor
{
    public BUS_GSEventCollection? Events;
    public bool IsDestroyed;
    public FVector Location;
    public FVector GetActorLocation() => Location;
}

public class BGUCharacterCS : AActor { }

public enum EBGUInteractUnitState
{
    BeforeActive,
    Active,
    AfterInactive,
}

public enum EInteractType
{
    Other,
    Collection,
    StandardObj,
    StrangeBox,
}

public sealed class BUC_InteractCommDesc
{
    public EInteractType InteractType;
}

public sealed class BUC_InteractData
{
    public int InteractCounter;
    public EBGUInteractUnitState InteractUnitStatePersistent;
    public BUC_InteractCommDesc? InteractiveUnitCommDesc;
    public event Action<EBGUInteractUnitState, EBGUInteractUnitState>? OnInteractUnitStatePersistentChg;
    public void NotifyState(EBGUInteractUnitState oldValue, EBGUInteractUnitState newValue)
        => OnInteractUnitStatePersistentChg?.Invoke(oldValue, newValue);
}

public sealed class BUC_UnitBarInfoData
{
    public BtlShare.EBGUBloodBarType BarType;
    public float BloodBarPercent;
}

public static class BGU_DataUtil
{
    public static T? GetReadOnlyData<T>(AActor actor) where T : class => null;
}

public static class BGUFunctionLibraryCS
{
    public static bool BGUIsUnitDead(BGUCharacterCS unit) => false;
}

namespace BtlShare
{
    public enum EBGUBloodBarType
    {
        None,
        Normal,
    }
}

namespace b1.EventDelDefine
{
    public delegate void Del_UnitDead(AActor attacker, int reason, int dmgId, bool stiff, float am, int req, bool isDot, int abnormal);
    public delegate void Del_Void_Actor(AActor actor);
}

public sealed class BUS_GSEventCollection
{
    public event b1.EventDelDefine.Del_UnitDead? Evt_UnitDead;
    public b1.EventDelDefine.Del_UnitDead? CaptureDeath() => Evt_UnitDead;
    public b1.EventDelDefine.Del_Void_Actor? CaptureFinish() => Evt_TriggerFinishInteract;
    public event b1.EventDelDefine.Del_Void_Actor? Evt_TriggerFinishInteract;
}

public static class BUS_EventCollectionCS
{
    public static BUS_GSEventCollection? Get(AActor actor) => actor.Events;
}

public static class GameFrameTick
{
    public sealed class Entry { }
    public static Entry Register(string name, int interval, Action callback) => new Entry();
    public static void Unregister(Entry entry) { }
}

namespace WkAccess.BM
{
    public static class WkUtils
    {
        public static AActor? GetControlledPawn() => MarkerDirectionCheck.World.PlayerPawn;
    }

    public static class GameState
    {
        public static bool IsInGame => MarkerDirectionCheck.World.InGame;
    }
}

namespace WkAccess.A11yMod
{
    public static class MenuGate
    {
        public static bool CanOpenInBattle(out string reason)
        {
            reason = "";
            return MarkerDirectionCheck.World.CanOperate;
        }

        public static bool OffBattleMain(out string reason)
        {
            reason = "";
            return MarkerDirectionCheck.World.Paused;
        }
    }
}

namespace WkAccess.A11y.UE
{
    internal static class MarkerTestNamespace { }
}

namespace WkAccess.BM.UI
{
    internal static class MarkerTestNamespace { }
}

namespace WkAccess.BM.Navigation
{
    public sealed class ScanTarget
    {
        public AActor? Actor;
        public FVector Position;
        public string Name = "";
    }

    public static class EnvironmentScanner
    {
        public static ScanKind LastSpokenKind = ScanKind.Enemy;
        public static ScanTarget? LastSpokenEnemy;
        public static ScanTarget? LastSpokenBuilding;
        public static ScanTarget? LastSpokenInteract;

        public static FVector ResolveLiveTargetPos(AActor actor) => actor.GetActorLocation();
        public static double RecalcAzimuth(FVector targetPos) => MarkerDirectionCheck.World.AzimuthDeg;
    }

    public static class MapBoundsProvider
    {
        public static int CurrentMapId() => MarkerDirectionCheck.World.MapId;
    }

    public static class NavMenu
    {
        public sealed class NavPoint
        {
            public string Name = "";
            public float X, Y, Z;
            public AActor? Actor;
        }
    }
}
