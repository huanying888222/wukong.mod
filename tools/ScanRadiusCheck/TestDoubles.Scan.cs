// ScanRadiusCheck 专用替身：仅模拟引擎/游戏对象、时间、地图资产与输出，不含扫描算法。
using System;
using System.Collections;
using System.Collections.Generic;

public class GSUIPage
{
    public IDictionary? InteractIconDic;
}

public class FTransform
{
    public FVector Translation;
}

namespace WkAccess.BM.Features.Control
{
    internal static class ControlInteractTypeNames
    {
        public static bool TryGet(EInteractType type, out string name)
        {
            name = type switch
            {
                EInteractType.RebirthPoint => "土地庙",
                EInteractType.StandardObj or EInteractType.StrangeBox => "宝箱",
                EInteractType.Collection => "采集物",
                EInteractType.DropItem => "掉落物",
                EInteractType.TaskNpc => "NPC",
                EInteractType.MeditationPoint => "打坐点",
                _ => "可交互物品",
            };
            return true;
        }
    }
}

namespace WkAccess.BM
{
    public static class AreasData
    {
        public class Point
        {
            public string Name = "";
            public string Category = "";
            public double X, Y, Z;
        }
        public static void TryLoad() { }
        public static Point? GetNearestInCurrentMap(double x, double y, double z, string[] categories, double radius, double zTol) => null;
        public static int MapIdFromMapName(string? name) => MapAssets.MapIdFromName(name);
        public static int ChapterFromMapId(int mapId) => MapAssets.ChapterFromMapId(mapId);
        public static int MapIdOfRegisteredPoint(string name, double x, double y, double z, int cur) => -1;
    }

    public static class GameStateSceneBridge
    {
        // GameState 本体在 TestDoubles.cs 的 WkAccess.BM 命名空间里；此文件不重复定义。
    }
}

namespace WkAccess.BM.Navigation
{
    public sealed class ActorRefComparer : IEqualityComparer<AActor>
    {
        public bool Equals(AActor? x, AActor? y) => ReferenceEquals(x, y);
        public int GetHashCode(AActor obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
    }

    public static class InteractTracker
    {
        public static List<(AActor Actor, EInteractType Type)> Interactables = new();
        public static List<(AActor Actor, EInteractType Type)> GetInteractables() => Interactables;
    }

    public static class PathGuidance
    {
        public static double Yaw;
        public static double GetPlayerYaw() => Yaw;
    }

    internal static class WaypointSonar
    {
        public static readonly List<(ScanKind Kind, ScanTarget Target)> Spoken = new();
        public static void OnTargetSpoken(ScanKind kind, ScanTarget target) => Spoken.Add((kind, target));
    }

    public static class RebirthPointLibrary
    {
        public static int FindMapIdByStationName(string name) => -1;
        public static void NotifySceneReady() { }
    }

    public static class MapAssets
    {
        // 可注入的假地图：id -> (宽 cm, 高 cm, 原点X, 原点Y)。null = 加载失败；异常 = 解析异常。
        public sealed class Area
        {
            public int Id;
            public b1.GSMapAreaBaseData Data = new();
        }
        public static readonly Dictionary<int, Area> Areas = new();
        public static readonly List<int> LoadRequests = new();
        public static int LoadFailuresRemaining;
        public static bool ThrowOnLoad;
        public static string? MapNameForId;
        public static readonly Dictionary<string, int> NameToId = new();
        public static readonly HashSet<int> KnownChapters = new() { 10, 20, 30, 40, 50, 70, 80, 98 };

        public static void Reset()
        {
            Areas.Clear(); LoadRequests.Clear(); LoadFailuresRemaining = 0; ThrowOnLoad = false;
            MapNameForId = null; NameToId.Clear();
            WkAccess.BM.GameState.CurrentLevelId = -1;
            WkAccess.BM.GameState.CurrentMapName = "";
            WkAccess.BM.GameState.CurrentChapter = -1;
            WkAccess.A11y.UE.WkUtils.ControlledPawn = null;
        }

        public static int MapIdFromName(string? name) => name != null && NameToId.TryGetValue(name, out int id) ? id : 0;
        public static int ChapterFromMapId(int mapId) => KnownChapters.Contains(mapId) ? 1 : 0;

        public static void AddArea(int id, double widthCm, double heightCm, double ox = 0, double oy = 0)
        {
            var d = new b1.GSMapAreaBaseData
            {
                MapSize = new FVector((float)widthCm, (float)heightCm, 0),
                MapScale = 1,
                OriginPos = new FVector((float)ox, (float)oy, 0),
            };
            Areas[id] = new Area { Id = id, Data = d };
        }

        public static b1.GSMapAreaBaseData? FindFromPath(string path)
        {
            int sep = path.LastIndexOf('_');
            if (sep < 0 || !int.TryParse(path.Substring(sep + 1), out int id)) return null;
            LoadRequests.Add(id);
            return Areas.TryGetValue(id, out var a) ? a.Data : null;
        }
    }
}

namespace WkAccess.BM.Battle
{
    public static class FollowLock
    {
        public static readonly List<AActor?> Scanned = new();
        public static void OnScanned(AActor? actor) => Scanned.Add(actor);
    }
}

namespace UnrealEngine.Runtime
{
    public enum ELoadFlags { None }
    public static class UObject
    {
        public static T? LoadObject<T>(object? outer, string path, object? owner, ELoadFlags flags) where T : class
        {
            // 路径形如 /Game/.../DA_MapArea_Base_{id}.DA_MapArea_Base_{id}，取文件名中的数字调假资产库。
            int dot = path.IndexOf('.');
            string stem = dot > 0 ? path.Substring(0, dot) : path;
            if (!(typeof(T) == typeof(b1.GSMapAreaBaseData))) return null;
            var data = WkAccess.BM.Navigation.MapAssets.FindFromPath(stem);
            return data as T;
        }
    }
}

namespace b1
{
    public enum EBGUInteractUnitState { None = 0, BeforeInactive = 1, AfterInactive = 3 }
    public enum EGSYesNo { No, Yes }

    public class GSMapAreaBaseData
    {
        public FVector MapSize;
        public double MapScale;
        public FVector OriginPos;
    }

    public class BGURebirthPointBase : AActor { }

    public class BUC_RebirthPointData
    {
        public int RebirthPointConfigID;
        public FTransform? RebirthPointRebirthTrans;
    }

    public class BUC_CollectionData
    {
        public int CollectionDropId;
        public int GroupId;
    }

    public class RebirthPointDesc
    {
        public string? Name;
        public EGSYesNo IsZhaoHunFan;
    }

    public class CollectionSpawnGroupDesc
    {
        public FText? GroupName;
    }

    public static class BGW_GameDB
    {
        public static RebirthPointDesc? GetRebirthPointDesc(int id) => null;
        public static CollectionSpawnGroupDesc? GetCollectionSpawnGroupDescByID(int id) => null;
    }

    public interface IBIC_GlobalActorData
    {
        bool GetActorAliveState(string unitGuid);
    }

    public class BIC_GlobalActorData : IBIC_GlobalActorData
    {
        public bool GetActorAliveState(string unitGuid) => true;
    }
}

namespace ResB1
{
    public class CollectionDropDesc { public int DropId; }
    public class DropItemOne { public int ItemId; }
    public class DropLibConfig { public int DropId; }
    public class CommDropRuleDesc
    {
        public List<DropItemOne> RandDrop = new();
        public List<DropLibConfig> DropLib = new();
    }
}

namespace WkAccess.A11yMod
{
    // 菜单回放只需这些只读形状；不是生产菜单实现（CurrentText 从正式源精确抽取）。
    public sealed class MenuAction { public string Name = ""; }
    public sealed class MenuListItem
    {
        public Func<string> Text = () => "";
        public List<MenuAction> Actions = new();
    }
    public sealed class MenuList
    {
        public string Title = "";
        public string Header = "";
        public List<MenuListItem> Items = new();
    }

    public static class FailureLog
    {
        public static void Report(string a, string b, string c, Exception e, string d) { }
        public static void Recover(string a, string b, string c, string d) { }
    }
}
