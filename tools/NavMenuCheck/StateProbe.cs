using System.Reflection;

namespace WkAccess.NavMenuCheck;

/// <summary>
/// 状态探针：读取正式 NavMenu 的私有静态字段用于证据记录/中间状态断言。
/// 观测只读、不驱动菜单行为；所有行为仍由真实公开入口和替身触发。
/// 唯一写入是测试隔离用的 ResetSessionMemoryForScenario，清的是生产实际使用的两份字典。
/// </summary>
public static class StateProbe
{
    static readonly Type T = typeof(NavMenu);
    static readonly FieldInfo FMenuCount = Field("_menuCount");
    static readonly FieldInfo FSel = Field("_sel");
    static readonly FieldInfo FLineMemory = Field("_lastLineByChapter");
    static readonly FieldInfo FStationMemory = Field("_lastStationByChapterLine");
    static readonly FieldInfo FMenuChapter = Field("_menuChapter");
    static readonly FieldInfo FLines = Field("_lines");
    static readonly FieldInfo FLineSel = Field("_lineSel");
    static readonly FieldInfo FInStations = Field("_inStations");
    static readonly FieldInfo FLastBackAt = Field("_lastBackAt");
    static readonly FieldInfo FTeleportChoice = Field("_teleportChoice");
    static readonly FieldInfo FTeleportPending = Field("_teleportPending");
    static readonly FieldInfo FTeleportPendingFar = Field("_teleportPendingFar");
    static readonly FieldInfo FLandmark = Field("_landmarkLock");
    static readonly FieldInfo FEnemy = Field("_enemyLock");
    static readonly FieldInfo FInteract = Field("_interactLock");
    static readonly FieldInfo FStory = Field("_storyLock");
    static readonly FieldInfo FLastLock = Field("_lastLockSlot");

    static FieldInfo Field(string name)
        => T.GetField(name, BindingFlags.NonPublic | BindingFlags.Static)
           ?? throw new InvalidOperationException($"NavMenu 字段缺失（只读探针无法取证）：{name}");

    static Dictionary<int, int> LineMemoryMap()
        => (Dictionary<int, int>)(FLineMemory.GetValue(null)
           ?? throw new InvalidOperationException("NavMenu 线路记忆字典为 null"));

    static Dictionary<(int Chapter, int Line), int> StationMemoryMap()
        => (Dictionary<(int Chapter, int Line), int>)(FStationMemory.GetValue(null)
           ?? throw new InvalidOperationException("NavMenu 站点记忆字典为 null"));

    public static int? LineAt(StateSnapshot state, int chapter)
    {
        foreach (var entry in state.LineMemory)
            if (entry.Chapter == chapter) return entry.Line;
        return null;
    }

    public static int? StationAt(StateSnapshot state, int chapter, int line)
    {
        foreach (var entry in state.StationMemory)
            if (entry.Chapter == chapter && entry.Line == line) return entry.Station;
        return null;
    }

    /// <summary>测试隔离清理：只清生产实际使用的会话记忆，不设置任何替代记忆或菜单状态。</summary>
    internal static void ResetSessionMemoryForScenario()
    {
        LineMemoryMap().Clear();
        StationMemoryMap().Clear();
    }

    public static StateSnapshot Snapshot()
    {
        var chapter = FMenuChapter.GetValue(null) as StoryData.StoryChapter;
        var lines = FLines.GetValue(null) as List<StoryData.StoryLine>;
        var lineMemory = LineMemoryMap();
        var stationMemory = StationMemoryMap();
        return new StateSnapshot
        {
            Mode = NavMenu.CurrentMode.ToString(),
            MenuCount = (int)(FMenuCount.GetValue(null) ?? 0),
            Sel = (int)(FSel.GetValue(null) ?? 0),
            LineSel = (int)(FLineSel.GetValue(null) ?? 0),
            InStations = (bool)(FInStations.GetValue(null) ?? false),
            LineMemory = lineMemory.OrderBy(kv => kv.Key)
                .Select(kv => new LineMemoryEntry { Chapter = kv.Key, Line = kv.Value }).ToList(),
            StationMemory = stationMemory
                .OrderBy(kv => kv.Key.Chapter).ThenBy(kv => kv.Key.Line)
                .Select(kv => new StationMemoryEntry
                {
                    Chapter = kv.Key.Chapter,
                    Line = kv.Key.Line,
                    Station = kv.Value,
                }).ToList(),
            LineCount = lines?.Count,
            ChapterId = chapter?.ChapterId,
            LastBackAt = (int)(FLastBackAt.GetValue(null) ?? 0),
            TeleportChoice = (bool)(FTeleportChoice.GetValue(null) ?? false),
            TeleportPendingFar = (bool)(FTeleportPendingFar.GetValue(null) ?? false),
            TeleportPending = NavTestState.Label(FTeleportPending.GetValue(null)),
            LandmarkLock = NavTestState.Label(FLandmark.GetValue(null)),
            EnemyLock = NavTestState.Label(FEnemy.GetValue(null)),
            InteractLock = NavTestState.Label(FInteract.GetValue(null)),
            StoryLock = NavTestState.Label(FStory.GetValue(null)),
            LastLock = NavTestState.Label(FLastLock.GetValue(null)),
        };
    }
}
