using System.Reflection;

namespace WkAccess.NavMenuCheck;

/// <summary>
/// 只读探针：仅读取正式 NavMenu 的私有静态字段用于证据记录/中间状态断言。
/// 不写字段、不驱动菜单行为；所有行为仍由真实公开入口和替身触发。
/// </summary>
public static class StateProbe
{
    static readonly Type T = typeof(NavMenu);
    static readonly FieldInfo FMenuCount = Field("_menuCount");
    static readonly FieldInfo FSel = Field("_sel");
    static readonly FieldInfo FLastMenuIndex = Field("_lastMenuIndex");
    static readonly FieldInfo FLastLineSel = Field("_lastLineSel");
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

    public static StateSnapshot Snapshot()
    {
        var chapter = FMenuChapter.GetValue(null) as StoryData.StoryChapter;
        var lines = FLines.GetValue(null) as List<StoryData.StoryLine>;
        return new StateSnapshot
        {
            Mode = NavMenu.CurrentMode.ToString(),
            MenuCount = (int)(FMenuCount.GetValue(null) ?? 0),
            Sel = (int)(FSel.GetValue(null) ?? 0),
            LineSel = (int)(FLineSel.GetValue(null) ?? 0),
            InStations = (bool)(FInStations.GetValue(null) ?? false),
            LastMenuIndex = (int)(FLastMenuIndex.GetValue(null) ?? 0),
            LastLineSel = (int)(FLastLineSel.GetValue(null) ?? 0),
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
