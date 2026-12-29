// ControlBoundaryCheck 的测试替身。
// 只在本工具项目里编译，绝不写回正式源码目录。
// 所有「设备」输入都通过内存标志模拟；不向系统发送按键、不操作真实镜头、不连接手柄。
using System;
using System.Collections.Generic;

namespace WkAccess
{
    internal static class BuildInfo
    {
        public const string ModName = "WkAccess";
    }
}

namespace CSharpModBase
{
    public static class Common
    {
        public static string ModDir => "CSharpLoader\\Mods";
    }
}

// ───────────────────────── 引擎/游戏基础类型 ─────────────────────────

public struct FVector
{
    public float X;
    public float Y;
    public float Z;
    public FVector(float x, float y, float z) { X = x; Y = y; Z = z; }
}

// 第 54 项 BossDistance 所需的最小编译替身；控制边界用例没有配置大型 Boss 网格，估距原样回扫描距离。
public struct FName
{
    public string? Name;
    public static readonly FName None = new FName();
    public FName(string name) { Name = name; }
    public bool Equals(FName other) => string.Equals(Name ?? "", other.Name ?? "", StringComparison.OrdinalIgnoreCase);
    public override bool Equals(object? obj) => obj is FName other && Equals(other);
    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Name ?? "");
}

public interface IBUC_PartMgrData
{
    int PartRuleID { get; }
    bool GetAllPartInfo(out Dictionary<int, PartInfoData> parts);
}

public class BUC_PartMgrData : IBUC_PartMgrData
{
    public int PartRuleID { get; set; }
    public bool GetAllPartInfo(out Dictionary<int, PartInfoData> parts)
    {
        parts = new Dictionary<int, PartInfoData>();
        return false;
    }
}

public class PartInfoData
{
    public List<string>? RootBoneName;
}

public struct FRotator
{
    public float Yaw;
    public float Pitch;
    public float Roll;
    public FRotator(float yaw, float pitch, float roll = 0) { Yaw = yaw; Pitch = pitch; Roll = roll; }
}

public class FText
{
    public string? Value;
    public FText() { }
    public FText(string? value) { Value = value; }
}

public class FInteractAction
{
    public FText? InteractName;
}

public class UObject { }

public class AActor
{
    static readonly object TestWorld = new();
    public object? World = TestWorld;
    public bool IsDestroyed;
    public string Name = "actor";
    public IntPtr Address = new IntPtr(100);
    public FVector Location;
    public FRotator Rotation;
    public FVector Forward = new FVector(1, 0, 0);
    public readonly Dictionary<Type, object> Data = new();
    public readonly Dictionary<Type, object> Components = new();

    public string? GetName() => Name;
    public FVector GetActorLocation() => Location;
    public FRotator GetActorRotation() => Rotation;
    public FVector GetActorForwardVector() => Forward;
    public virtual void GetActorBounds(bool bOnlyCollidingComponents, out FVector origin, out FVector boxExtent, bool bIncludeFromChildActors)
    {
        origin = Location;
        boxExtent = default;
    }

    public T? GetComponentByClass<T>() where T : class
        => Components.TryGetValue(typeof(T), out var c) ? c as T : null;

    public T? GetData<T>() where T : class
        => Data.TryGetValue(typeof(T), out var d) ? d as T : null;

    public T SetData<T>(T value) where T : class { Data[typeof(T)] = value; return value; }
    public T SetComponent<T>(T value) where T : class { Components[typeof(T)] = value; return value; }
}

public class APawn : AActor { }

public class APlayerController
{
    public FRotator ControlRotation;
    public float AddedYaw;
    public float AddedPitch;
    public FRotator GetControlRotation() => ControlRotation;
    public void AddYawInput(float v) { AddedYaw += v; Sim.YawInputs.Add(v); }
    public void AddPitchInput(float v) { AddedPitch += v; Sim.PitchInputs.Add(v); }
}

public class UAnimMontage
{
    public IntPtr Address = new IntPtr(500);
    public string MontageName = "";
    public string GetName() => MontageName;
}

public class UAnimInstance
{
    public UAnimMontage? Active;
    public UAnimMontage? GetCurrentActiveMontage() => Active;
    public float Montage_GetPlayRate(UAnimMontage m) => 1f;
    public float Montage_GetPosition(UAnimMontage m) => 0f;
}

public class USkeletalMeshComponent
{
    public UAnimInstance? Anim;
    public UAnimInstance? GetAnimInstance() => Anim;
    public AActor? Owner;
    public bool IsDestroyed;
    public AActor? GetOwner() => Owner;
    public bool GetClosestPointOnPhysicsAsset(FVector worldPosition, out FVector closestWorldPosition, out FVector normal, out FName boneName, out float distance)
    {
        closestWorldPosition = default;
        normal = default;
        boneName = FName.None;
        distance = 0f;
        return false;
    }
    public int GetBoneIndex(FName boneName) => -1;
    public float GetClosestPointOnCollision(FVector point, out FVector pointOnBody, FName boneName)
    {
        pointOnBody = default;
        return 0f;
    }
    public FVector GetSocketLocation(FName socketName) => default;
}

namespace b1
{
    public enum EInteractType
    {
        RebirthPoint,
        StandardObj,
        StrangeBox,
        Collection,
        DropItem,
        TaskNpc,
        MeditationPoint,
        Rescue,
        BoLangGu,
        RequireItem,
        Focus,
        Cricket,
    }

    public enum ELockTargetWayType { None, Manual, Auto }

    public enum EnPageID
    {
        Story = 3,
        ShrineMain = 7,
        FallDying = 8,
        Death = 9,
        RoleMain = 12,
        EquipMain = 14,
        BagMain = 15,
        Shop = 25,
        EquipShop = 26,
        Confirm = 27,
        ConfirmThree = 28,
        TalentMain = 29,
        LearnLegacyTalent = 31,
        Setting = 33,
        SoakingMain = 41,
        WeaponBuild = 46,
        RoleWeaponBuild = 47,
        EquipBuild = 48,
        NpcInteract = 51,
        CollectionMain = 52,
        ChapterAward = 53,
        ChapterMovie = 54,
        TravelNotesMain = 55,
        SeqMediaPlayer = 58,
        Farm = 63,
        TakePhoto = 68,
        QTEInteract = 70,
        EndCredits = 71,
        SoulSkillCollect = 72,
        SoulSkillStrength = 73,
        HuluStrength = 75,
        WineStrength = 76,
        EditionAward = 78,
        ShaderCompilingConfirm = 86,
        Map = 87,
        BossReChallengeMain = 90,
        BossIterationsMain = 91,
        BossRushSettlement = 92,
        BossIterationsAward = 94,
        GMConfirm = 97,
    }

    public enum EGSInputMode { GameOnly, UIOnly, UIAndGame }

    public enum EMontageBindReason { NormalSkill, ChargeSkill, EngageSkill }

    public enum EMontageCallbackState { OnStarted, OnCompleted, OnBlendOut, OnInterrupted, OnPlayFailed }

    public enum EProjectileSpawnMethod { Normal, Other }

    public enum ECollisionHitMoveEnableReqType { None, BANS_CloseHitMove, Dead, Buff }

    public class BGUTargetInfo
    {
        public AActor? LockTargetActor;
        public ELockTargetWayType LockTargetWayType;
    }

    public class BUC_UnitBarInfoData
    {
        public BtlShare.EBGUBloodBarType BarType;
        public bool IsDead;
        public bool PlayerInBossBattle;
    }

    public class BUC_InteractData
    {
        public int InteractiveUnitID;
        public FUStInteractiveUnitCommDesc? InteractiveUnitCommDesc;
        public List<FInteractAction> ActionList = new();
    }

    public class FUStInteractiveUnitCommDesc
    {
        public EInteractType InteractType;
        public FText? Name;
    }

    public class BUC_DropItemData
    {
        public int ItemResID;
    }

    public class BGUCharacterCS : APawn
    {
        public int ResId;
        public USkeletalMeshComponent? Mesh;
        public BUC_PartMgrData? DebugParts;
        public int GetResID() => ResId;
    }

    public class FProjectileRange
    {
        public float LeftValue;
        public float RightValue;
    }

    public class FProjectileSpeed
    {
        public FProjectileRange Spd = new();
    }

    public class FGSProjecttileObjSpawnNSInfo
    {
        public int ProjectileID;
        public int SpawnWave;
        public int SpawnNumPerWave;
        public FProjectileSpeed ProjectileFlySpd = new();
    }

    public static class FThreading
    {
        public static List<Action>? Queue;
        public static void RunOnGameThread(Action action, string caller = "")
        {
            if (Queue == null) action(); else Queue.Add(action);
        }
    }

    public static class GameDBRuntime
    {
        public static object? GetSoulSkillDesc(int itemId) => null;
        public static ItemDesc? GetItemDesc(int itemId) => null;
    }

    public class ItemDesc { public string? Name; }

    public static class BGU_DataUtil
    {
        public static T? GetReadOnlyData<T>(AActor? actor) where T : class
            => actor?.GetData<T>();
        public static IT? GetReadOnlyData<IT, T>(AActor? actor) where IT : class where T : class
            => actor is BGUCharacterCS c ? c.DebugParts as IT : null;
    }

    public static partial class BGUFunctionLibraryCS
    {
        public static AActor? GetUnitLockTargetActor(AActor actor) => Sim.LockedActor;
        public static BGUTargetInfo? BGUGetTargetInfo(AActor actor)
            => Sim.LockedActor == null && !Sim.ManualLockFlag
                ? null
                : new BGUTargetInfo { LockTargetActor = Sim.LockedActor, LockTargetWayType = Sim.ManualLockFlag ? ELockTargetWayType.Manual : ELockTargetWayType.Auto };
    }

    public static class BGUFuncLibInput
    {
        public static void BGUInputCameraLockTarget(AActor pawn, AActor? target)
        {
            Sim.LockCalls.Add(target == null ? "unlock" : "lock:" + target.Name);
            Sim.LockActors.Add(target);
            if (target == null)
            {
                Sim.LockedActor = null;
                Sim.ManualLockFlag = false;
            }
            else if (Sim.AcceptLock)
            {
                Sim.LockedActor = target;
                Sim.ManualLockFlag = true;
            }
        }
    }

    public static class GSG
    {
        public static UObject? Context;
        public static GSGPlayerStub GamePlayer = new();
    }

    /// <summary>GSG.GamePlayer 的最小层级替身：与实机读取链 Actor.Wear.Stance 同形。</summary>
    public sealed class GSGPlayerStub
    {
        public GSGPlayerStub Actor => this;
        public GSGPlayerStub Wear => this;
        public ArchiveB1.Stance Stance;
    }

    public class InputModeTracker
    {
        public EGSInputMode InputMode = EGSInputMode.GameOnly;
    }

    public class EnhancedInputMgr
    {
        public InputModeTracker? InputModeTracker = new();
        public FInputActionProcessor? InputActionProcessor;
    }

    public static class BGW_EnhancedInputMgrV2
    {
        public static EnhancedInputMgr? Get(UObject? ctx) => Sim.InputMgr;
        public static b1.Plugins.GSInput.EGSInputType CurrentInputType = b1.Plugins.GSInput.EGSInputType.Gamepad;
        public static b1.Plugins.GSInput.EGSInputType GetCurrentInputType() => CurrentInputType;
    }

    public static class UGSE_AnimFuncLib
    {
        public static bool MontageIsValidAdditive(UAnimMontage? m) => false;
        public static string GetMontageSlotName(UAnimMontage? m, int index) => "FullBody";
    }

    public static class B1GlobalFNames
    {
        public static string UpperBody => "UpperBody";
        public static string LeftArm => "LeftArm";
        public static string RightArm => "RightArm";
    }

}

namespace b1.ECS
{
    /// <summary>模拟游戏的最佳交互引用（引用类型；同 Actor 可以有不同包装实例）。</summary>
    public class EntitySharedRef
    {
        public AActor? Target;
        public AActor? Actor() => Target;
        public static EntitySharedRef Of(AActor? a) => new EntitySharedRef { Target = a };
    }
}

namespace b1.EventDelDefine
{
    public delegate void Del_Void_ActorActorFloat(AActor victim, AActor attacker, float dmg);
    public delegate void Del_PlayMontageCallback(b1.EMontageBindReason reason, UAnimMontage? montage, b1.EMontageCallbackState state);
    public delegate void Del_SetIsEnableCollisionHitMove(bool isEnable, b1.ECollisionHitMoveEnableReqType reqType, int reqId);
    public delegate void Del_OnNotifyStateSpawnProjectileObj(ref b1.FGSProjecttileObjSpawnNSInfo info, bool needStop, b1.EProjectileSpawnMethod method, int uid);
    public delegate void Del_UnitInBattle(b1.BGUCharacterCS actor, string unitGuid, int battleInfoExtendId, bool canForceLeaveBattle);
}

namespace BtlShare
{
    public enum EBGUBloodBarType { None, BossBar, EnemyBar, EliteBar, PlayerBar }
}

namespace b1
{
    /// <summary>BGW 全局事件集：只记录订阅/退订次数，不触发真实游戏事件。</summary>
    public class BGW_EventCollection
    {
        public delegate void Del_BGW_UnitCastSkillSuccess(AActor actor, int skillId);

        Delegate? _cast, _hurt;
        public int CastAdds, HurtAdds, CastRemoves, HurtRemoves;
        public bool FailHurt;
        public bool FailUp;
        public EventDelDefine.Del_Void_FKeyEvent? Down, Up;
        public event EventDelDefine.Del_Void_FKeyEvent Evt_OnKeyDownEvent { add => Down+=value; remove => Down-=value; }
        public event EventDelDefine.Del_Void_FKeyEvent Evt_OnKeyUpEvent
        {
            add { if (FailUp) throw new InvalidOperationException(); Up+=value; }
            remove => Up-=value;
        }
        public event EventDelDefine.Del_Void_FAnalogInputEvent? Evt_OnAnalogInputEvent;
        public int CastCount => _cast?.GetInvocationList().Length ?? 0;
        public int HurtCount => _hurt?.GetInvocationList().Length ?? 0;
        public Del_BGW_UnitCastSkillSuccess? RawCast => (Del_BGW_UnitCastSkillSuccess?)_cast;
        public bool ThrowOnAdd;

        public event Del_BGW_UnitCastSkillSuccess Evt_BGW_UnitCastSkillSuccess
        {
            add { if (ThrowOnAdd) throw new InvalidOperationException("模拟全局起手订阅失败"); CastAdds++; _cast = Delegate.Combine(_cast, value); }
            remove { CastRemoves++; _cast = Delegate.Remove(_cast, value); }
        }

        public event EventDelDefine.Del_Void_ActorActorFloat Evt_BGW_BeHurt
        {
            add { if (ThrowOnAdd || FailHurt) throw new InvalidOperationException("模拟全局受击订阅失败"); HurtAdds++; _hurt = Delegate.Combine(_hurt, value); }
            remove { HurtRemoves++; _hurt = Delegate.Remove(_hurt, value); }
        }

        public static BGW_EventCollection? Get(UObject? context) => Sim.GlobalCollection;
    }

    /// <summary>BGS“单位进战斗”事件集：可配置订阅失败、可统计当前处理器数。</summary>
    public class BGS_GSEventCollection
    {
        EventDelDefine.Del_UnitInBattle? _handlers;
        public int AddCount, RemoveCount;
        public bool ThrowOnAdd;

        public event EventDelDefine.Del_UnitInBattle Evt_BGS_UnitInBattle
        {
            add { if (ThrowOnAdd) throw new InvalidOperationException("模拟单位进战斗订阅失败"); AddCount++; _handlers += value; }
            remove { RemoveCount++; _handlers -= value; }
        }

        public int HandlerCount => _handlers?.GetInvocationList().Length ?? 0;
        public EventDelDefine.Del_UnitInBattle? RawHandler => _handlers;

        public void Raise(BGUCharacterCS actor, string guid = "g", int id = 0, bool force = false)
            => _handlers?.Invoke(actor, guid, id, force);
    }

    public static class BGS_EventCollectionCS
    {
        public static BGS_GSEventCollection? Get(UObject? context) => Sim.UnitInBattleCollection;
    }

    /// <summary>单位级事件集（弹波/动画/位移窗）。C17 不发单位事件，只要求能编译与退订。</summary>
    public class BUS_GSEventCollection
    {
        public event EventDelDefine.Del_OnNotifyStateSpawnProjectileObj? Evt_OnNotifyStateSpawnProjectileObj;
        public event EventDelDefine.Del_PlayMontageCallback? Evt_PlayMontageCallback;
        public event EventDelDefine.Del_SetIsEnableCollisionHitMove? Evt_SetIsEnableCollisionHitMove;
        public Action? Evt_ClearCameraLock;
        public int Adds;
        b1.EventDelDefine.Del_Void? _stanceSuccess;
        public bool FailStanceAddBefore, ThrowStanceAddAfter;
        public int StanceAdds, StanceRemoves;
        public event b1.EventDelDefine.Del_Void? Evt_OnWeaponStanceSwitchSuccess
        {
            add
            {
                StanceAdds++;
                if (FailStanceAddBefore) { FailStanceAddBefore = false; throw new InvalidOperationException("模拟棍式事件订阅前失败"); }
                _stanceSuccess += value;
                if (ThrowStanceAddAfter) { ThrowStanceAddAfter = false; throw new InvalidOperationException("模拟棍式事件订阅半挂失败"); }
            }
            remove { StanceRemoves++; _stanceSuccess -= value; }
        }
        public b1.EventDelDefine.Del_Void? SnapStanceSuccess => _stanceSuccess;
        public void RaiseStanceSuccess() => _stanceSuccess?.Invoke();
        public int StanceHandlerCount => _stanceSuccess?.GetInvocationList().Length ?? 0;
    }

    public static class BUS_EventCollectionCS
    {
        public static readonly Dictionary<AActor, BUS_GSEventCollection?> ByActor = new();
        public static BUS_GSEventCollection? Get(AActor? actor)
            => actor != null && ByActor.TryGetValue(actor, out var col) ? col : Sim.UnitEvents;
    }

    public class BPS_GSEventCollection
    {
        public event b1.EventDelDefine.Del_Param_APawn? Evt_BPS_OnControlledPawnChange;
        public b1.EventDelDefine.Del_Param_APawn? Snapshot => Evt_BPS_OnControlledPawnChange;
        public void RaisePawnChanged(APawn? pawn) => Evt_BPS_OnControlledPawnChange?.Invoke(pawn!);
        public int HandlerCount => Evt_BPS_OnControlledPawnChange?.GetInvocationList().Length ?? 0;
    }

    public static class BPS_EventCollectionCS
    {
        public static BPS_GSEventCollection? Current;
        public static BPS_GSEventCollection? GetLocal(UObject? world) => Current;
    }
}

namespace WkAccess.BM
{
    public static class GameState
    {
        public static bool IsInGame = true;
        public static bool IsTutorialMap;
        public static int[] VisiblePages = Array.Empty<int>();
        public static bool IsBattleMainShowing = true;
    }
}

namespace WkAccess.A11y.UE
{
    public static class WkUtils
    {
        public static UObject GetWorld() => new UObject();
        public static APawn? ControlledPawn;
        public static object? PlayerController;
        public static APawn? GetControlledPawn() => ControlledPawn;
        public static object? GetPlayerController() => PlayerController;
        public static string GetClassName(AActor? actor) => actor?.Name ?? "?";
    }
}

namespace WkAccess.A11y
{
    public static class A11yLog
    {
        public static List<string> Infos = new();
        public static List<string> Warnings = new();
        public static List<string> Errors = new();
        public static void Info(string m)
        {
            if (Sim.LogInfos) Infos.Add(m);
            if (m.StartsWith("[EnvScan] 交互物扫描触发", StringComparison.Ordinal)) StanceReplay.Note("feedback.right-scan-request");
        }
        public static void Warning(string m) { Warnings.Add(m); }
        public static void Error(string m) { Errors.Add(m); }
        public static void Debug(string m) { }
        public static void ResetForTest() { Infos = new(); Warnings = new(); Errors = new(); }
    }

    public static class A11yTolk
    {
        public static void Speak(string text, bool interrupt, bool bypassSuppress = false, bool bypassBannerHold = false)
        {
            Sim.Speech.Add((text, interrupt));
            StanceReplay.Note("tts:" + text);
        }

        public static void ResetForTest() => Sim.Speech.Clear();
    }

    public enum ScanKind { Enemy, Building, Interact }

    public static class SpatialBeep
    {
        public static bool IsReady = true;
        public static bool PlayScan(ScanKind kind, double azimuth, double distance)
        {
            Sim.Beeps.Add(("scan:" + kind, azimuth, distance));
            return Sim.PlayScanResult;
        }

        public static void PlayDodge(double azimuth, double distance)
            => Sim.Beeps.Add(("dodge", azimuth, distance));

        public static void UpdateAzimuth(double azimuth, double distance) { }
        public static void Stop() { }
    }
}

namespace WkAccess.BM.UI
{
    internal static class B1WidgetResolvers
    {
        public static string? ResolveFText(FText? text) => text?.Value;
        public static string? CleanEquipName(string? name) => name;
    }
}

namespace WkAccess.A11yMod.Features.Control
{
    /// <summary>替换正式源的设备读取：只读测试内存里的按键状态，绝不调用 Win32。</summary>
    internal static class ControlCameraInput
    {
        public static readonly HashSet<int> Down = new();
        public static bool IsKeyDown(int vk) => Down.Contains(vk);
        public static void ResetForTest() => Down.Clear();
    }
}

namespace WkAccess.A11yMod
{
    public static class GameFrameTick
    {
        public sealed class Entry
        {
            public string Name = "";
            public Action Callback = () => { };
            public int IntervalMs;
        }

        public static Entry? Last;
        public static Entry? LastWindow;
        public static int RegisterCount;

        public static Entry Register(string name, int intervalMs, Action callback)
        {
            RegisterCount++;
            var e = new Entry { Name = name, IntervalMs = intervalMs, Callback = callback };
            Last = e;
            return e;
        }

        public static void Unregister(Entry? e) { if (ReferenceEquals(e, Last)) Last = null; }

        public static void RegisterWindow(string name, int intervalMs, int totalMs, Action callback)
        {
            LastWindow = new Entry { Name = name, IntervalMs = intervalMs, Callback = callback };
        }
    }

    public static class GameWindow
    {
        public static bool Foreground = true;
        public static bool IsForeground() => Foreground;
    }

    internal static class NativeKeySettings
    {
        internal static bool SuppressModKey(UnrealEngine.InputCore.FKey key) => false;
        internal static void ReleaseKey(UnrealEngine.InputCore.FKey key) { }
    }

    public static class SettingsMenu
    {
        public static bool IsNarrationPreviewRow, CanPreviewSound, IsSoundMenuActive;
        public static int Preview, Moves, Enters;
        public static void PreviewCurrentSound() => Preview++;
        public static void OnUp() => Moves++;
        public static void OnDown() => Moves++;
        public static void OnLeft() => Moves++;
        public static void OnRight() => Moves++;
        public static void OnEnter() => Enters++;
        public static void OnBack() { }
        public static bool IsOpen;
        public static void Toggle() => IsOpen = !IsOpen;
        public static void Close() => IsOpen = false;
    }

    public static class AutoPath
    {
        public static bool Armed;
        public static bool Enabled = true;
        public static bool StepResult;
        public static readonly List<string> PlayerTurnedCalls = new();
        public static readonly List<string> StepCalls = new();
        public static int ForcedLockCalls, ReleaseForcedLockCalls, ResetCalls;

        public static void NotePlayerTurnedCamera(string how) => PlayerTurnedCalls.Add(how);
        public static bool Step(APlayerController pc, APawn pawn) { StepCalls.Add("step"); return StepResult; }
        public static void ResetRuntime() { ResetCalls++; }
        public static void NoteMonsterForcedLock() => ForcedLockCalls++;
        public static void ReleaseMonsterForcedLock() => ReleaseForcedLockCalls++;
    }
}

namespace WkAccess.BM.UI
{
    public static class ReviewMode
    {
        public static int Steps;
        public static bool OpenAtLatest() { Steps = 0; return IsOpen = true; }
        public static void Prev() => Steps--;
        public static void Next() => Steps++;
        public static void ReadCurrent() { }
        // 这里回放 F2、F3、J 和手柄。复查翻阅键由 ReviewSessionCheck 链接真实实现。
        internal static bool TryHandleKey(FKey key, bool shift, bool ctrl, bool alt) => false;
        public static bool IsOpen;
        public static void Toggle() => IsOpen = !IsOpen;
    }

    public static class PlayerAttrMenu
    {
        public static bool IsOpen;
        public static bool IsEquipContext()=>false;
        public static void Close() {}
        public static void OnUp() { }
        public static void OnDown() { }
        public static void Toggle() { }
    }

    public static class CgSpeaker
    {
        public static bool IsInCg;
    }
}

namespace WkAccess.BM.Navigation
{
    public class ScanTarget
    {
        public string Name = "";
        public double Azimuth;
        public double Distance;
        public FVector Position;
        public float HealthPercent = -1;
        public AActor? Actor;
    }

    public static class EnvironmentScanner
    {
        public static List<ScanTarget> InteractList = new();
        public static List<ScanTarget> EnemyList = new();
        public static List<ScanTarget> BuildingList = new();
        public static Queue<ScanTarget> NextInteractQueue = new();
        public static Queue<ScanTarget> NextEnemyQueue = new();
        public static Queue<ScanTarget> NextBuildingQueue = new();

        public static ScanTarget? LastSpokenEnemy;
        public static ScanTarget? NearestEnemyResult;
        public static bool StaleResult;

        public static List<ScanTarget> ScanInteractables() => InteractList;
        public static List<ScanTarget> ScanEnemies() => EnemyList;
        public static List<ScanTarget> ScanBuildings() => BuildingList;
        public static ScanTarget? NextInteractTarget() => NextInteractQueue.Count > 0 ? NextInteractQueue.Dequeue() : null;
        public static ScanTarget? PrevInteractTarget() => NextInteractQueue.Count > 0 ? NextInteractQueue.Dequeue() : null;
        public static ScanTarget? NextEnemyTarget() => NextEnemyQueue.Count > 0 ? NextEnemyQueue.Dequeue() : null;
        public static ScanTarget? PrevEnemyTarget() => NextEnemyQueue.Count > 0 ? NextEnemyQueue.Dequeue() : null;
        public static ScanTarget? NextBuildingTarget() => NextBuildingQueue.Count > 0 ? NextBuildingQueue.Dequeue() : null;
        public static ScanTarget? PrevBuildingTarget() => NextBuildingQueue.Count > 0 ? NextBuildingQueue.Dequeue() : null;

        public static double RecalcAzimuth(FVector targetPos) => 90;
        public static string AzimuthToWord(double az) => "右方";
        public static string FormatAliveTarget(string name, float healthPercent, string? dirWord, double distMeters)
        {
            var sb = new System.Text.StringBuilder(name);
            if (healthPercent >= 0) sb.Append('，').Append((int)Math.Round(healthPercent)).Append('%');
            if (!string.IsNullOrEmpty(dirWord)) sb.Append('，').Append(dirWord);
            if (distMeters >= 0) sb.Append('，').Append((int)Math.Round(distMeters)).Append('米');
            return sb.ToString();
        }

        // InteractMonitor 的具体名解析替身：C01 固定给可控文字。
        public static string? ResolvePickupItemName(AActor actor) => null;
        public static int PickupItemResId(AActor actor) => 0;
        public static bool IsWeaponLabelUnit(int unitId) => false;
        public static string AppendDone(string name, AActor actor) => name;
        public static string? ResolveCollectionDropItemName(AActor actor) => null;
        public static string? ResolveCollectionGroupName(AActor actor) => null;

        public static bool IsStaleEnemy(ScanTarget? t) => StaleResult;
        public static ScanTarget? NearestLiveEnemy() => NearestEnemyResult;
        public static void NoteEnemySpoken(AActor? actor, string name) { }

        public static void ResetForTest()
        {
            InteractList = new(); EnemyList = new(); BuildingList = new();
            NextInteractQueue = new(); NextEnemyQueue = new(); NextBuildingQueue = new();
            LastSpokenEnemy = null; NearestEnemyResult = null; StaleResult = false;
        }
    }

    public static class EnemyTracker
    {
        public static string ResolveEnemyName(AActor actor) => actor?.Name ?? "?";
        public static bool IsAmbientPrey(int resId) => false;
        public static bool IsAmbientPreyByName(AActor? actor) => false;
    }

    public static class WorldEntityScanner
    {
        public static List<AActor> CachedEnemies = new();
        public static List<AActor> FreshEnemies = new();
        public static int CachedCalls, FreshCalls;

        public static List<AActor> GetEnemyActors(bool cached = false)
        {
            if (cached) CachedCalls++; else FreshCalls++;
            return cached ? CachedEnemies : FreshEnemies;
        }

        public static bool IsHostileAlive(AActor player, AActor other) => true;
        public static bool IsDormantBossBody(AActor target, out int dummy) { dummy = 0; return false; }

        public static void ResetForTest()
        {
            CachedEnemies = new(); FreshEnemies = new();
            CachedCalls = 0; FreshCalls = 0;
        }
    }

    public static class NavMenu
    {
        public static void OnNextNodeKey(){} public static void SpeakLockVitals(){}
        public enum Mode { Idle, Selecting, TeleportConfirm }
        public static long MenuRevision => 0;
        public static Mode CurrentMode = Mode.Idle;

        public static bool ForceLockResult = true;
        public static AActor? ForcedLockActor;
        public static bool UnlockEnemyResult = true;
        public static bool IsEnemyLockedOnValue;
        public static AActor? LockedEnemyActor;
        public static int ForceLockCalls, UnlockEnemyCalls, NoteLockAttachedCalls;
        public static readonly List<string> Events = new();

        public static void OnUpShortPress() { Events.Add("UpShort"); StanceReplay.Note("feedback.up"); }
        public static void ExitMenuOnUiOpen() {}
        public static void PollLockedTarget() {}
        public static void OnUpLongPress() { Events.Add("OnUpLongPress"); StanceReplay.Note("long.up"); }
        public static void OnLeftLongPress() { Events.Add("OnLeftLongPress"); StanceReplay.Note("long.left"); }
        public static void OnDownLongPress() { Events.Add("OnDownLongPress"); StanceReplay.Note("long.down"); }
        public static void OnInteractLongPress() { Events.Add("OnInteractLongPress"); StanceReplay.Note("long.right"); }
        public static void UnlockAll() => Events.Add("UnlockAll");
        public static void OnConfirm() { Events.Add("OnConfirm"); StanceReplay.Note("confirm.confirm"); }
        public static void OnTeleportConfirm() { Events.Add("OnTeleportConfirm"); StanceReplay.Note("confirm.confirm"); }
        public static void OnShortPress() { Events.Add("OnShortPress"); StanceReplay.Note("feedback.left"); }
        public static void OnUp() { Events.Add("OnUp"); StanceReplay.Note("story.previous"); }
        public static void OnDown() => Events.Add("OnDown");
        public static void OnTeleportRequest() => Events.Add("OnTeleportRequest");
        public static void OnTeleportChoiceSet(bool ok) { Events.Add("OnTeleportChoiceSet:" + ok); StanceReplay.Note("confirm.choice:" + ok); }
        public static void OnEnemyTeleportRequest() { Events.Add("OnEnemyTeleportRequest"); StanceReplay.Note("teleport.enemy"); CurrentMode = Mode.TeleportConfirm; }
        public static void OnLandmarkTeleportRequest() { Events.Add("OnLandmarkTeleportRequest"); StanceReplay.Note("teleport.landmark"); CurrentMode = Mode.TeleportConfirm; }
        public static void OnInteractTeleportRequest() { Events.Add("OnInteractTeleportRequest"); StanceReplay.Note("teleport.interact"); CurrentMode = Mode.TeleportConfirm; }
        public static void SpeakInteractLocked() { Events.Add("SpeakInteractLocked"); StanceReplay.Note("feedback.interact-repeat"); }
        public static void SpeakEnemyLocked() { Events.Add("SpeakEnemyLocked"); StanceReplay.Note("feedback.enemy-repeat"); }
        public static bool HasEnemyLockOrNative;
        public static bool EnemyLockUsable;
        public static bool IsLandmarkLocked;
        public static bool IsInteractLocked;

        public static bool ForceLockEnemy(bool speak = false, bool startNavigation = true)
        {
            ForceLockCalls++;
            if (ForceLockResult) ForcedLockActor = Sim.ForcedLockCandidate ?? EnvironmentScanner.LastSpokenEnemy?.Actor;
            return ForceLockResult;
        }

        public static bool IsEnemyLockedOn(AActor? target)
            => target != null && (ReferenceEquals(ForcedLockActor, target) || (Sim.GameLockIsForcedSlot && ReferenceEquals(LockedEnemyActor, target)));

        public static bool UnlockEnemy()
        {
            UnlockEnemyCalls++;
            if (UnlockEnemyResult) ForcedLockActor = null;
            return UnlockEnemyResult;
        }

        public static void NoteLockAttached() => NoteLockAttachedCalls++;
        public static bool NativeLockPoint => false;

        public static void ResetForTest()
        {
            CurrentMode = Mode.Idle;
            ForceLockResult = true; ForcedLockActor = null; UnlockEnemyResult = true;
            IsEnemyLockedOnValue = false; LockedEnemyActor = null;
            ForceLockCalls = 0; UnlockEnemyCalls = 0; NoteLockAttachedCalls = 0;
            Events.Clear();
        }
    }
}

namespace WkAccess.BM.Locale
{
    internal static class EnumLocale
    {
        public static string Page(EnPageID id) => id.ToString();
    }
}

namespace WkAccess.A11y
{
    /// <summary>所有会被场景断言的可观察记录。</summary>
    public static class Sim
    {
        public static readonly List<(string Text, bool Interrupt)> Speech = new();
        public static readonly List<(string Kind, double Az, double Dist)> Beeps = new();
        public static readonly List<float> YawInputs = new();
        public static readonly List<float> PitchInputs = new();
        public static readonly List<string> LockCalls = new();
        public static readonly List<AActor?> LockActors = new();

        public static AActor? LockedActor;
        public static bool ManualLockFlag;
        public static bool AcceptLock;
        public static AActor? ForcedLockCandidate;
        public static bool GameLockIsForcedSlot;

        public static BGW_EventCollection? GlobalCollection;
        public static BGS_GSEventCollection? UnitInBattleCollection;
        public static BUS_GSEventCollection? UnitEvents;
        public static BPS_GSEventCollection? LocalBpsEvents;
        public static EnhancedInputMgr? InputMgr;
        public static bool PlayScanResult = true;
        public static bool LogInfos;

        public static void Reset()
        {
            Speech.Clear(); Beeps.Clear(); YawInputs.Clear(); PitchInputs.Clear(); LockCalls.Clear(); LockActors.Clear();
            SpatialBeep.IsReady = true;
            GameState.IsInGame = true;
            GameState.IsTutorialMap = false;
            GameState.IsBattleMainShowing = true;
            GameState.VisiblePages = Array.Empty<int>();
            GameWindow.Foreground = true;
            CgSpeaker.IsInCg = false;
            SettingsMenu.IsOpen = false;
            ReviewMode.IsOpen = false;
            PlayerAttrMenu.IsOpen = false;
            NavMenu.CurrentMode = NavMenu.Mode.Idle;
            AutoPath.Armed = false;
            AutoPath.Enabled = true;
            AutoPath.StepResult = false;
            AutoPath.PlayerTurnedCalls.Clear();
            AutoPath.StepCalls.Clear();
            AutoPath.ForcedLockCalls = 0;
            AutoPath.ReleaseForcedLockCalls = 0;
            AutoPath.ResetCalls = 0;
            WkUtils.ControlledPawn = null;
            WkUtils.PlayerController = null;
            GSG.Context = null;
            ControlCameraInput.ResetForTest();
            LockedActor = null; ManualLockFlag = false; AcceptLock = false;
            ForcedLockCandidate = null; GameLockIsForcedSlot = false;
            GlobalCollection = null; UnitInBattleCollection = null;
            UnitEvents = new BUS_GSEventCollection();
            LocalBpsEvents = new BPS_GSEventCollection();
            BPS_EventCollectionCS.Current = LocalBpsEvents;
            BUS_EventCollectionCS.ByActor.Clear();
            GSG.GamePlayer = new GSGPlayerStub();
            BGW_EnhancedInputMgrV2.CurrentInputType = b1.Plugins.GSInput.EGSInputType.Gamepad;
            InputMgr = new EnhancedInputMgr();
            PlayScanResult = true;
            LogInfos = false;
            A11yLog.ResetForTest();
        }
    }
}
