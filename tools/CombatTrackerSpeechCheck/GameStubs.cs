using System;
using System.Collections.Generic;
using WkAccess.A11y;

public enum EnPageID { Defeated = 24 }

public struct FVector
{
    public float X;
    public float Y;
    public float Z;
    public FVector(float x, float y, float z) { X = x; Y = y; Z = z; }
}

public class AActor
{
    static readonly object TestWorld = new();
    public object? World = TestWorld;
    public bool IsDestroyed;
    public string? DebugName;
    public BUC_UnitBarInfoData? DebugBar;
    public bool DebugInBattle = true;
    public bool AmbientByName;
    public bool ThrowOnLocation;
    public FVector Position;
    public virtual FVector GetActorLocation()
    {
        if (ThrowOnLocation) throw new InvalidOperationException("模拟位置读取异常");
        return Position;
    }
    public FVector BoundsOrigin;
    public FVector BoundsExtent;
    public bool ThrowOnBounds;
    public virtual void GetActorBounds(bool bOnlyCollidingComponents, out FVector origin, out FVector boxExtent, bool bIncludeFromChildActors)
    {
        if (ThrowOnBounds) throw new InvalidOperationException("模拟包围盒读取异常");
        origin = BoundsOrigin;
        boxExtent = BoundsExtent;
    }
}

public class APawn : AActor { }

public class BUC_UnitBarInfoData
{
    public BtlShare.EBGUBloodBarType BarType = BtlShare.EBGUBloodBarType.None;
    public bool PlayerInBossBattle;
    public float BloodBarPercent;
    public bool IsInBattle = true;
    public bool IsDead;
}

public class BGUCharacterCS : AActor
{
    public int ResId;
    public USkeletalMeshComponent? Mesh;
    public BUC_PartMgrData? DebugParts;
    public int GetResID() => ResId;
}

public static class BGU_DataUtil
{
    public static T? GetReadOnlyData<T>(AActor actor) where T : class
        => actor?.DebugBar as T;

    // 第 54 项新增的 BossDistance 只读同一份部件数据；既有用例不设置 DebugParts，仍走原中心距离。
    public static IT? GetReadOnlyData<IT, T>(AActor actor) where IT : class where T : class
        => actor is BGUCharacterCS c ? c.DebugParts as IT : null;
}

// 第 54 项依赖的引擎 API 的最小编译替身。既有战斗追踪用例的 Boss/Mesh/DebugParts 均为空，几何估距自然回原值。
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

public class USkeletalMeshComponent
{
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

namespace BtlShare
{
    // 与正式游戏枚举同序：数值上头目(3)反而比妖王(1)大，CombatTracker 必须靠 BarRank 映射。
    public enum EBGUBloodBarType
    {
        None,
        BossBar,
        EnemyBar,
        EliteBar,
        PlayerBar,
    }
}

namespace WkAccess.BM
{
    public static class GameState
    {
        public static bool IsInGame { get; set; }
    }
}

namespace WkAccess.A11y.UE
{
    public static class WkUtils
    {
        public static APawn? ControlledPawn { get; set; }
        public static APawn? GetControlledPawn() => ControlledPawn;
    }
}

namespace WkAccess.BM.Battle
{
    public static class CombatGate
    {
        public static volatile bool IsActive;
    }
}

namespace WkAccess.BM.Navigation
{
    public static class NavMenu
    {
        public enum Mode { Idle, Selecting, TeleportConfirm }
        public static Mode CurrentMode { get; set; } = Mode.Idle;
    }

    public static class EnvironmentScanSpeaker
    {
        public static bool IsInputBlocked { get; set; }
        public static bool IsInputPageBlocked() => IsInputBlocked;
    }

    public static class EnemyTracker
    {
        public static bool IsAmbientPrey(int resId) => resId switch
        {
            4180 or 4181 or 4182 or 4183 or 4184 or 4185 => true,
            4718 => true,
            4499 => true,
            1000 or 4191 or 1402 => true,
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
            CachedCalls = 0;
            FreshCalls = 0;
        }
    }

    public static class EnvironmentScanner
    {
        /// <summary>模拟固定玩家朝向 0 度；只用于把目标坐标换算为方位词，真实朝向读取仍由游戏提供。</summary>
        public static double PlayerYawDegrees;

        public static string FormatAliveTarget(string name, float healthPercent, string? dirWord, double distMeters)
        {
            var sb = new System.Text.StringBuilder(name);
            if (healthPercent >= 0)
            {
                int pct = (int)System.Math.Round(healthPercent);
                sb.Append('，').Append(pct).Append('%');
            }
            if (!string.IsNullOrEmpty(dirWord))
                sb.Append('，').Append(dirWord);
            if (distMeters >= 0)
                sb.Append('，').Append((int)System.Math.Round(distMeters)).Append('米');
            return sb.ToString();
        }

        public static string AzimuthToWord(double az)
        {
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
            var p = WkUtils.GetControlledPawn();
            if (p == null || p.IsDestroyed) return 0;
            var pp = p.GetActorLocation();
            double dx = targetPos.X - pp.X;
            double dy = targetPos.Y - pp.Y;
            double az = Math.Atan2(dy, dx) * 180.0 / Math.PI - PlayerYawDegrees;
            az %= 360.0;
            if (az < 0) az += 360.0;
            return az;
        }

        public static string ResolveUnitName(AActor unit, out bool isBossLike)
        {
            isBossLike = true;
            return string.IsNullOrWhiteSpace(unit?.DebugName) ? "目标" : unit!.DebugName!;
        }

        public static void ResetForTest()
        {
            PlayerYawDegrees = 0;
        }
    }
}
namespace WkAccess.A11yMod
{
    internal static class CombatTrackerProbePlaceholder { }
}
