// BossDistanceCheck 的外部设备/引擎/输出替身。只模拟字段、几何查询、时间和读屏出口；
// 不调用游戏、读屏或设备，也不包含任何距离算法或播报拼句规则。
using System;
using System.Collections.Generic;
using System.Linq;
using WkAccess.A11y;

public enum EnPageID
{
    Setting = 33, BagMain = 15, EquipMain = 14, TalentMain = 29, TravelNotesMain = 55, RoleMain = 12,
    Death = 9, ShrineMain = 7, Shop = 25, EquipShop = 26, SoulSkillCollect = 72, EditionAward = 78,
    NpcInteract = 51, HuluStrength = 75, WineStrength = 76, SoakingMain = 41, WeaponBuild = 46,
    RoleWeaponBuild = 47, EquipBuild = 48, Farm = 63, SoulSkillStrength = 73, ChapterAward = 53,
    LearnLegacyTalent = 31, BossReChallengeMain = 90, BossIterationsMain = 91, BossRushSettlement = 92,
    BossIterationsAward = 94, CollectionMain = 52, Map = 87, Defeated = 24
}

public struct FVector
{
    public float X;
    public float Y;
    public float Z;
    public FVector(float x, float y, float z) { X = x; Y = y; Z = z; }
    public override string ToString() => $"({X},{Y},{Z})";
}

public struct FName
{
    public string? Name;
    public static readonly FName None = new FName();
    public FName(string name) { Name = name; }
    public bool Equals(FName other) => string.Equals(Name ?? "", other.Name ?? "", StringComparison.OrdinalIgnoreCase);
    public override bool Equals(object? obj) => obj is FName other && Equals(other);
    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Name ?? "");
    public override string ToString() => Name ?? "None";
}

public class AActor
{
    static readonly object TestWorld = new();
    public object? World = TestWorld;
    public bool IsDestroyed;
    public string DebugName = "";
    public bool AmbientByName;
    public FVector Position;
    public BUC_UnitBarInfoData? DebugBar;
    public bool DebugInBattle = true;
    public bool ThrowOnLocation;
    public FVector BoundsOrigin;
    public FVector BoundsExtent;
    public bool ThrowOnBounds;
    public int LocationCalls;
    public int BoundsCalls;
    public string GetName() => DebugName;

    public virtual FVector GetActorLocation()
    {
        LocationCalls++;
        if (ThrowOnLocation) throw new InvalidOperationException("模拟位置读取异常");
        return Position;
    }

    public virtual void GetActorBounds(bool bOnlyCollidingComponents, out FVector origin, out FVector boxExtent, bool bIncludeFromChildActors)
    {
        BoundsCalls++;
        if (ThrowOnBounds) throw new InvalidOperationException("模拟包围盒读取异常");
        origin = BoundsOrigin;
        boxExtent = BoundsExtent;
    }
}

public class APawn : AActor { }

public class BUC_UnitBarInfoData
{
    public bool PlayerInBossBattle;
    public float BloodBarPercent;
    public bool IsInBattle = true;
    public bool IsDead;
    public bool ThrowOnBarType;
    BtlShare.EBGUBloodBarType _bar;
    public BtlShare.EBGUBloodBarType BarType
    {
        get { if (ThrowOnBarType) throw new InvalidOperationException("模拟血条档位异常"); return _bar; }
        set { _bar = value; }
    }
}

public interface IBUC_PartMgrData
{
    int PartRuleID { get; }
    bool GetAllPartInfo(out Dictionary<int, PartInfoData> parts);
}

public class PartInfoData
{
    public List<string>? RootBoneName;
    public bool IsActive = true;
    public bool IsBreak;
    public bool CanReduceUnitHP = true;
    public float ReduceHPAdditionRatio;
    public bool IsPartHPLocked;
    public float CurrentPartDamagedValue = 1f;
    public int DescID;
    public string PartName = "";
}

public class BUC_PartMgrData : IBUC_PartMgrData
{
    public int PartRuleID { get; set; } = 1;
    public Dictionary<int, PartInfoData>? Parts = new();
    public bool ThrowOnGetAll;
    public int GetAllCalls;
    public bool GetAllPartInfo(out Dictionary<int, PartInfoData> parts)
    {
        GetAllCalls++;
        if (ThrowOnGetAll) throw new InvalidOperationException("模拟部件数据异常");
        parts = Parts!;
        return Parts != null;
    }
}

public class BGUCharacterCS : AActor
{
    public int ResId;
    public USkeletalMeshComponent? Mesh;
    public BUC_PartMgrData? Parts;
    public int GetResID() => ResId;
}

public static class BGU_DataUtil
{
    public static T? GetReadOnlyData<T>(AActor? actor) where T : class
        => typeof(T) == typeof(BUC_UnitBarInfoData) ? actor?.DebugBar as T : null;

    public static IT? GetReadOnlyData<IT, T>(AActor? actor) where IT : class where T : class
        => typeof(IT) == typeof(IBUC_PartMgrData) && actor is BGUCharacterCS c ? c.Parts as IT : null;
}

public class USkeletalMeshComponent
{
    public AActor? Owner;
    public bool IsDestroyed;
    public int OwnerCalls, ContactCalls, BoneIndexCalls, CollisionCalls, SocketCalls;

    public bool ThrowOnOwner, ThrowOnContact, ThrowOnBoneIndex, ThrowOnCollision, ThrowOnSocket;
    public bool ContactResult;
    public FVector ContactPoint;
    public FName ContactBone = FName.None;
    public float ContactReportedDistance;
    public Action? AfterContact;

    public readonly List<string> Bones = new() { "root", "body", "weak", "head", "tail" };
    public readonly Dictionary<string, FVector> SocketPoints = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, FVector> CollisionPoints = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, float> CollisionGaps = new(StringComparer.OrdinalIgnoreCase);

    public AActor? GetOwner()
    {
        OwnerCalls++;
        if (ThrowOnOwner) throw new InvalidOperationException("模拟组件属主读取异常");
        return Owner;
    }

    public bool GetClosestPointOnPhysicsAsset(FVector worldPosition, out FVector closestWorldPosition, out FVector normal, out FName boneName, out float distance)
    {
        ContactCalls++;
        if (ThrowOnContact) throw new InvalidOperationException("模拟物理资产查询异常");
        if (!ContactResult)
        {
            closestWorldPosition = default;
            normal = default;
            boneName = FName.None;
            distance = 0f;
            return false;
        }
        closestWorldPosition = ContactPoint;
        normal = new FVector(1, 0, 0);
        boneName = ContactBone;
        distance = ContactReportedDistance;
        AfterContact?.Invoke();
        return true;
    }

    public int GetBoneIndex(FName boneName)
    {
        BoneIndexCalls++;
        if (ThrowOnBoneIndex) throw new InvalidOperationException("模拟骨名查询异常");
        string name = boneName.Name ?? "";
        for (int i = 0; i < Bones.Count; i++) if (string.Equals(Bones[i], name, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    public float GetClosestPointOnCollision(FVector point, out FVector pointOnBody, FName boneName)
    {
        CollisionCalls++;
        if (ThrowOnCollision) throw new InvalidOperationException("模拟根骨碰撞查询异常");
        string name = boneName.Name ?? "";
        if (CollisionPoints.TryGetValue(name, out var p) && CollisionGaps.TryGetValue(name, out float gap))
        {
            pointOnBody = p;
            return gap;
        }
        pointOnBody = default;
        return 0f;
    }

    public FVector GetSocketLocation(FName socketName)
    {
        SocketCalls++;
        if (ThrowOnSocket) throw new InvalidOperationException("模拟骨点读取异常");
        return SocketPoints.TryGetValue(socketName.Name ?? "", out var p) ? p : default;
    }
}

public static class GeometryTestState
{
    public static void ResetMesh(USkeletalMeshComponent m)
    {
        m.OwnerCalls = m.ContactCalls = m.BoneIndexCalls = m.CollisionCalls = m.SocketCalls = 0;
        m.ThrowOnOwner = m.ThrowOnContact = m.ThrowOnBoneIndex = m.ThrowOnCollision = m.ThrowOnSocket = false;
        m.AfterContact = null;
    }
}

namespace BtlShare
{
    public enum EBGUBloodBarType { None, BossBar, EnemyBar, EliteBar, PlayerBar }
}

namespace WkAccess.A11y
{
    // 只替身通道占用状态；既有 Stubs.A11y.cs 引用的 IsStopped/NotifyActiveInterrupt 也在这里给出。
    public static class PassiveSpeech
    {
        public static bool IsSpeaking { get; set; }
        public static bool IsStopped { get; set; }
        public static void NotifyActiveInterrupt() { }
    }
}

namespace WkAccess.A11y.UE
{
    public static class WkUtils
    {
        public static APawn? ControlledPawn { get; set; }
        public static bool ThrowOnGetControlledPawn;
        public static int Calls;
        public static APawn? GetControlledPawn()
        {
            Calls++;
            if (ThrowOnGetControlledPawn) throw new InvalidOperationException("模拟玩家读取异常");
            return ControlledPawn;
        }
    }
}

namespace WkAccess.BM
{
    public static class GameState
    {
        public static bool IsInGame { get; set; }
        public static bool IsTutorialMap { get; set; }
        public static HashSet<int> VisiblePages { get; set; } = new();
    }

    public static class CombatGate
    {
        public static volatile bool IsActive;
    }
}

namespace WkAccess.BM.Navigation
{
    public static class EnemyTracker
    {
        public static bool IsAmbientPrey(int resId) => resId switch
        {
            4180 or 4181 or 4182 or 4183 or 4184 or 4185 or 4718 or 4499 or 1000 or 4191 or 1402 => true,
            _ => false,
        };
        public static bool IsAmbientPreyByName(AActor? actor) => actor?.AmbientByName ?? false;
    }

    public static class WorldEntityScanner
    {
        public static List<AActor> CachedEnemies = new();
        public static List<AActor> FreshEnemies = new();
        public static int CachedCalls { get; private set; }
        public static int FreshCalls { get; private set; }
        public static List<AActor> GetEnemyActors(bool cached)
        {
            if (cached) CachedCalls++; else FreshCalls++;
            return cached ? CachedEnemies : FreshEnemies;
        }
        public static bool IsUnitInBattle(AActor unit, BUC_UnitBarInfoData? bar)
            => unit?.DebugInBattle ?? bar?.IsInBattle ?? false;
        public static void ResetForTest()
        {
            CachedEnemies = new List<AActor>();
            FreshEnemies = new List<AActor>();
            CachedCalls = FreshCalls = 0;
        }
    }

    public sealed class ScanTarget
    {
        public string Name = "";
        public double Azimuth;
        public double Distance;
        public FVector Position;
        public float HealthPercent = -1f;
        public AActor? Actor;
    }

    public static class EnvironmentScanner
    {
        public static double PlayerYawDegrees;
        public static List<ScanTarget> EnemyResult = new();
        public static List<ScanTarget> InteractResult = new();
        public static List<ScanTarget> BuildingResult = new();
        public static ScanTarget? NextEnemy;
        public static ScanTarget? NextBuilding;
        public static ScanTarget? NextInteract;
        public static int ScanEnemyCalls, NextEnemyCalls, PrevEnemyCalls, ScanBuildingCalls, ScanInteractCalls;
        public static int FormatCalls, AzimuthWordCalls, RecalcCalls, ResolveNameCalls;
        public static List<string> FormatDistances = new();

        public static string FormatAliveTarget(string name, float healthPercent, string? dirWord, double distMeters)
        {
            FormatCalls++;
            FormatDistances.Add(distMeters.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            var sb = new System.Text.StringBuilder(name);
            if (healthPercent >= 0)
            {
                int pct = (int)Math.Round(healthPercent);
                sb.Append('，').Append(pct).Append('%');
            }
            if (!string.IsNullOrEmpty(dirWord)) sb.Append('，').Append(dirWord);
            if (distMeters >= 0) sb.Append('，').Append((int)Math.Round(distMeters)).Append('米');
            return sb.ToString();
        }

        public static string AzimuthToWord(double az)
        {
            AzimuthWordCalls++;
            return az switch
            {
                >= 337.5 or < 22.5 => "前方",
                >= 22.5 and < 67.5 => "右前方",
                >= 67.5 and < 112.5 => "右方",
                >= 112.5 and < 157.5 => "右后方",
                >= 157.5 and < 202.5 => "后方",
                >= 202.5 and < 247.5 => "左后方",
                >= 247.5 and < 292.5 => "左方",
                _ => "左前方",
            };
        }

        public static double RecalcAzimuth(FVector targetPos)
        {
            RecalcCalls++;
            var p = WkAccess.A11y.UE.WkUtils.GetControlledPawn();
            if (p == null || p.IsDestroyed) return 0;
            var pp = p.GetActorLocation();
            double dx = targetPos.X - pp.X, dy = targetPos.Y - pp.Y;
            double az = Math.Atan2(dy, dx) * 180.0 / Math.PI - PlayerYawDegrees;
            az %= 360.0;
            if (az < 0) az += 360.0;
            return az;
        }

        public static string ResolveUnitName(AActor unit, out bool isBossLike)
        {
            ResolveNameCalls++;
            isBossLike = true;
            return string.IsNullOrWhiteSpace(unit?.DebugName) ? "目标" : unit!.DebugName!;
        }

        public static List<ScanTarget> ScanEnemies() { ScanEnemyCalls++; return EnemyResult; }
        public static List<ScanTarget> ScanInteractables() { ScanInteractCalls++; return InteractResult; }
        public static List<ScanTarget> ScanBuildings() { ScanBuildingCalls++; return BuildingResult; }
        public static ScanTarget? NextEnemyTarget() { NextEnemyCalls++; return NextEnemy; }
        public static ScanTarget? PrevEnemyTarget() { PrevEnemyCalls++; return NextEnemy; }
        public static ScanTarget? NextInteractTarget() => NextInteract;
        public static ScanTarget? PrevInteractTarget() => NextInteract;
        public static ScanTarget? NextBuildingTarget() => NextBuilding;
        public static ScanTarget? PrevBuildingTarget() => NextBuilding;

        public static void ResetForTest()
        {
            PlayerYawDegrees = 0;
            EnemyResult = new List<ScanTarget>();
            InteractResult = new List<ScanTarget>();
            BuildingResult = new List<ScanTarget>();
            NextEnemy = NextBuilding = NextInteract = null;
            ScanEnemyCalls = NextEnemyCalls = PrevEnemyCalls = ScanBuildingCalls = ScanInteractCalls = 0;
            FormatCalls = AzimuthWordCalls = RecalcCalls = ResolveNameCalls = 0;
            FormatDistances.Clear();
        }
    }
}

namespace WkAccess.A11y
{
    public enum ScanKind { Enemy, Building, Interact }

    public static class SpatialBeep
    {
        public static bool IsReady = true;
        public static bool PlayScanResult = true;
        public static int PlayScanCalls, UpdateAzimuthCalls, StopCalls, PlayRadarCalls;
        public static ScanKind LastScanKind;
        public static double LastScanAzimuth, LastScanDistance;
        public static double LastUpdateAzimuth, LastUpdateDistance;
        public static double LastRadarAzimuth, LastRadarDistance;
        public static void ResetForTest()
        {
            IsReady = true; PlayScanResult = true;
            PlayScanCalls = UpdateAzimuthCalls = StopCalls = PlayRadarCalls = 0;
            LastScanKind = default; LastScanAzimuth = LastScanDistance = 0;
            LastUpdateAzimuth = LastUpdateDistance = 0;
            LastRadarAzimuth = LastRadarDistance = 0;
        }
        public static bool PlayScan(ScanKind kind, double azimuth, double distance)
        {
            PlayScanCalls++; LastScanKind = kind; LastScanAzimuth = azimuth; LastScanDistance = distance;
            return PlayScanResult;
        }
        public static void UpdateAzimuth(double azimuth, double distance)
        {
            UpdateAzimuthCalls++; LastUpdateAzimuth = azimuth; LastUpdateDistance = distance;
        }
        public static void Stop() => StopCalls++;
        public static void PlayRadar(double azimuth, double distance)
        {
            PlayRadarCalls++; LastRadarAzimuth = azimuth; LastRadarDistance = distance;
        }
    }
}

namespace WkAccess.A11yMod
{
    public static class GameFrameTick
    {
        public static readonly List<(string Name, int IntervalMs, int TotalMs, Action Callback)> Windows = new();
        public static int RegisterCalls;
        public static void RegisterWindow(string name, int intervalMs, int totalMs, Action callback)
        {
            RegisterCalls++;
            Windows.Add((name, intervalMs, totalMs, callback));
        }
        public static void FireAll()
        {
            var snapshot = Windows.ToArray();
            foreach (var w in snapshot) w.Callback();
        }
        public static void ResetForTest() { Windows.Clear(); RegisterCalls = 0; }
    }
}
