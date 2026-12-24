using System.Collections.Generic;

// RewardBoundaryCheck 专属替身：只模拟教学提示、成就、章节卡与普通弹窗测试用到的游戏事实。
// 这些类型只在测试项目编译，不写回生产目录。

namespace HarmonyLib
{
    public sealed class HarmonyMethod
    {
        public HarmonyMethod(System.Reflection.MethodInfo? method) { }
    }

    public sealed class Harmony
    {
        public void Patch(System.Reflection.MethodBase? target, HarmonyMethod? postfix = null) { }
    }

    public static class AccessTools
    {
        public static System.Type? TypeByName(string name) => null;
        public static System.Reflection.MethodInfo? Method(System.Type type, string name)
            => type.GetMethod(name, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public
                                     | System.Reflection.BindingFlags.NonPublic);
        public static System.Reflection.MethodInfo? Method(System.Type type, string name, System.Type[]? parameters)
            => type.GetMethod(name, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public
                                     | System.Reflection.BindingFlags.NonPublic, null, parameters, null);
    }
}

public enum EGuideGroupType
{
    Normal,
    Task,
    Pause,
}

public sealed class GuideGroupDescStub
{
    public EGuideGroupType GuideGroupType = EGuideGroupType.Normal;
    public List<int>? GuideId = new();
}

public sealed class GuideNodeDescStub
{
    public int SortId;
    public string? GuideTitle;
    public string? GuideDesc;
}

public sealed class AchievementDescStub
{
    public string? Name;
}

public sealed class FText
{
    public string Value = "";
    public FText() { }
    public FText(string value) { Value = value; }
    public override string ToString() => Value;
}

namespace b1.UI.Comm
{
    public delegate void DelButtonFocused(int gsid);

    public class BUI_Button : UnrealEngine.UMG.UUserWidget
    {
        public event DelButtonFocused? OnGSButtonFocused;
        public int Gsid = -1;
        public int GetGSID() => Gsid;
        public DelButtonFocused? CaptureFocus() => OnGSButtonFocused;
        public void FireFocused() => OnGSButtonFocused?.Invoke(Gsid);
    }
}

namespace WkAccess.A11yMod.Patches
{
    internal static class RewardBoundaryFocusPlaceholder { }
}

public static class GameDBRuntime
{
    public static object? GetEquipDesc(int id) => null;
    public static object? GetItemDesc(int id) => id == 1001 || id == 3001 ? new object() : null;
    public static object? GetSoulSkillDesc(int id) => null;
    public static readonly Dictionary<int, GuideGroupDescStub> GuideGroups = new();
    public static readonly Dictionary<int, GuideNodeDescStub> GuideNodes = new();
    public static readonly Dictionary<int, AchievementDescStub> Achievements = new();

    public static GuideGroupDescStub? GetGuideGroupDesc(int id)
        => GuideGroups.TryGetValue(id, out var g) ? g : null;

    public static int NodeReads;
    public static GuideNodeDescStub? GetGuideNodeDesc(int id)
    {
        NodeReads++;
        return GuideNodes.TryGetValue(id, out var n) ? n : null;
    }

    public static AchievementDescStub? GetAchievementDesc(int id)
        => Achievements.TryGetValue(id, out var a) ? a : null;

    public static void ResetForTest()
    {
        GuideGroups.Clear();
        GuideNodes.Clear();
        Achievements.Clear();
    }
}

namespace WkAccess.BM.UI
{
    internal static class B1WidgetResolvers
    {
        public static readonly Dictionary<string, string> LocMap = new();

        public static string? ResolveLocKey(string? raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            return LocMap.TryGetValue(raw!, out var v) ? v : raw;
        }

        public static bool LooksLikeLocKey(string? raw)
            => raw != null
               && (raw.StartsWith("FUStGuideNodeDesc.", System.StringComparison.Ordinal)
                   || raw.StartsWith("AchievementDesc.", System.StringComparison.Ordinal));

        public static void ResetForTest() => LocMap.Clear();
    }
}
