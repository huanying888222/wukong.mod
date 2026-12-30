// 仅替代存储、读屏、手柄、游戏内物品执行。实际绑定表、配置解码、键盘分发和槽位映射全部来自产品代码。
namespace WkAccess.A11y
{
    static class A11yLog
    {
        public static void Warning(string s) { }
        public static void Info(string s) { }
    }
    static class A11yTolk { public static void Speak(string s, bool interrupt, bool bypassSuppress) { } }
}
namespace WkAccess.BM.Navigation { static class GamepadScheme { internal const bool IsTypeA = false; } }
namespace WkAccess.BM.UI
{
    static class EquipLayout { public static string? ShortcutDirection(int position) => throw new NotSupportedException(); }
}
namespace WkAccess.A11yMod
{
    internal static partial class QuickSlotAction
    {
        internal static readonly List<int> Used = new();
        internal static bool _mounted = true;
        const string LogPrefix = "test";
        static void Use(int position) => Used.Add(position);
    }

    static class WkConfig
    {
        public static readonly Dictionary<string, object?> Data = new();
        public static bool Has(string key) => Data.ContainsKey(key);
        public static bool TryGetString(string key, out string value)
        {
            value = (Data[key] as string)!;
            return value != null;
        }
        public static bool TryGetBool(string key, out bool value)
        {
            value = Data[key] is true;
            return Data[key] is bool;
        }
        public static bool Commit(IReadOnlyDictionary<string, object?> changes) => throw new NotSupportedException();
    }

    static class BindingPad
    {
        public static bool IsInstalled => false;
        public static void Reset() {}
        public static void Stop() {}
        public static bool Button(string key, bool down, long now, BindingContext context) => false;
        public static bool Heartbeat(long now, BindingContext context) => false;
    }

    static class BindingHold
    {
        public const string CameraLeft = "kb.hold.cameraLeft", CameraRight = "kb.hold.cameraRight",
            CameraUp = "kb.hold.cameraUp", CameraDown = "kb.hold.cameraDown",
            MouseLeft = "kb.hold.mouseLeft", MouseRight = "kb.hold.mouseRight",
            LeftShift = "kb.hold.leftShift", LeftCtrl = "kb.hold.leftCtrl";
        public static bool IsContinuous(string id) => id.StartsWith("kb.hold.", StringComparison.Ordinal);
        public static bool Press(string id, bool pad, string control, string[]? parts) => false;
        public static void OnBindingChanged(string id, bool pad) { }
        public static void Cancel(bool pad) { }
    }
}

// 仅读取枚举名称。值不需要与游戏相同，场景策略取产品源码。
namespace b1
{
    internal enum EnPageID
    {
        Unknown, Archives, PastMemory, SoundtrackV2, MusicExport, GuideMain, RoleMeditationPointMain, TakePhoto,
        Map, ChapterAward, BossRushSettlement, BossReChallengeMain, BossIterationsMain, Confirm, StartGame
    }
}
