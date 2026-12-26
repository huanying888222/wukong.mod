// 仅替代与本次规则无关的旧模块、游戏输入键与读屏输出；新管理页、真实 SpatialBeep/KillCueAudio、
// 真实 SettingsMenu 导航和真实 WkConfig 落盘都链接生产源码，未在此重写。
namespace WkAccess
{
    internal static class BuildInfo
    {
        internal const string ModName = "WkAccess";
    }
}

namespace CSharpModBase
{
    public static class Common
    {
        // WkConfig 落盘只在工具自己的 bin/Release/net8.0/SoundMenuCheckSandbox/WkAccess 下。
        public const string ModDir = "SoundMenuCheckSandbox";
    }
}

namespace WkAccess.BM.Navigation
{
    internal static class NavigationBeacon
    {
        internal static bool Enabled = true;
        internal static int Interval = 500;
        public static bool IsEnabled => Enabled;
        public static int BeaconVolume => WkAccess.A11y.SpatialBeep.BeaconVolume;
        public static int BeaconTone => WkAccess.A11y.SpatialBeep.BeaconTone;
        public static int BeaconIntervalMs => Interval;
        public static void SetEnabled(bool enabled) => Enabled = enabled;
        public static void SetBeaconVolume(int percent) => WkAccess.A11y.SpatialBeep.SetBeaconVolume(percent);
        public static void SetBeaconTone(int index) => WkAccess.A11y.SpatialBeep.SetBeaconTone(index);
        public static void SetBeaconIntervalMs(int ms) => Interval = Math.Max(100, Math.Min(2000, ms));
    }

    internal static class WaypointSonar
    {
        internal static bool Enabled = true;
        internal static int Volume = 100;
        public static void SetEnabled(bool on) => Enabled = on;
        public static void SetVolume(int percent)
        {
            Volume = Math.Max(0, Math.Min(100, percent));
            WkAccess.A11y.SpatialBeep.SetMarkerVolume(Volume);
        }
        public static void HandleGamepadTap() { }
    }
}

namespace WkAccess.BM.Battle
{
    internal static class AttackAlertMonitor
    {
        internal static volatile bool Enabled = true;
        internal static int SetCalls;
        public static void SetEnabled(bool on) { Enabled = on; SetCalls++; }
    }
}

namespace UnrealEngine.InputCore
{
    public readonly struct FKey : IEquatable<FKey>
    {
        public readonly string Name;
        public FKey(string name) { Name = name; }
        public bool Equals(FKey other) => string.Equals(Name, other.Name, StringComparison.Ordinal);
        public override bool Equals(object? obj) => obj is FKey other && Equals(other);
        public override int GetHashCode() => Name?.GetHashCode() ?? 0;
        public override string ToString() => Name ?? "";
    }

    public static class EKeys
    {
        public static readonly FKey Gamepad_DPad_Up = new("Gamepad_DPad_Up");
        public static readonly FKey Gamepad_DPad_Down = new("Gamepad_DPad_Down");
        public static readonly FKey Gamepad_DPad_Left = new("Gamepad_DPad_Left");
        public static readonly FKey Gamepad_DPad_Right = new("Gamepad_DPad_Right");
        public static readonly FKey Gamepad_FaceButton_Bottom = new("Gamepad_FaceButton_Bottom");
        public static readonly FKey Gamepad_FaceButton_Right = new("Gamepad_FaceButton_Right");
    }
}
