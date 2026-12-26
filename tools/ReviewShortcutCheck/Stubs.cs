using System.Collections.Concurrent;
using UnrealEngine.InputCore;

// 仅外部世界/设备/引擎/未交付的跨组端点替身。生产判定全部来自下方链接的真实源码。
namespace UnrealEngine.InputCore
{
    public readonly struct FKey : IEquatable<FKey>
    {
        readonly string? _name;
        public FKey(string name) { _name = name; }
        public string Name => _name ?? "";
        public bool Equals(FKey other) => string.Equals(Name, other.Name, StringComparison.Ordinal);
        public override bool Equals(object? obj) => obj is FKey k && Equals(k);
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Name);
        public override string ToString() => Name;
        public static bool operator ==(FKey left, FKey right) => left.Equals(right);
        public static bool operator !=(FKey left, FKey right) => !left.Equals(right);
        public static FKey Make(string name) => new(name);
    }

    public readonly struct FKeyEvent
    {
        public FKeyEvent(FKey key) { Key = key; }
        public FKey Key { get; }
    }

    public static class EKeys
    {
        static FKey Key(string s) => new(s);
        public static readonly FKey A = Key("A"), B = Key("B"), C = Key("C"), D = Key("D"), E = Key("E");
        public static readonly FKey F = Key("F"), G = Key("G"), H = Key("H"), I = Key("I"), J = Key("J");
        public static readonly FKey K = Key("K"), L = Key("L"), M = Key("M"), N = Key("N"), O = Key("O");
        public static readonly FKey P = Key("P"), Q = Key("Q"), R = Key("R"), S = Key("S"), T = Key("T");
        public static readonly FKey U = Key("U"), V = Key("V"), W = Key("W"), X = Key("X"), Y = Key("Y"), Z = Key("Z");
        public static readonly FKey Zero = Key("Zero"), One = Key("One"), Two = Key("Two"), Three = Key("Three");
        public static readonly FKey Four = Key("Four"), Five = Key("Five"), Six = Key("Six"), Seven = Key("Seven");
        public static readonly FKey Eight = Key("Eight"), Nine = Key("Nine");
        public static readonly FKey F1 = Key("F1"), F2 = Key("F2"), F3 = Key("F3"), F4 = Key("F4");
        public static readonly FKey F5 = Key("F5"), F6 = Key("F6"), F7 = Key("F7"), F8 = Key("F8");
        public static readonly FKey F9 = Key("F9"), F10 = Key("F10"), F11 = Key("F11"), F12 = Key("F12");
        public static readonly FKey Enter = Key("Enter"), Escape = Key("Escape"), Tab = Key("Tab");
        public static readonly FKey BackSpace = Key("BackSpace"), SpaceBar = Key("SpaceBar");
        public static readonly FKey Up = Key("Up"), Down = Key("Down"), Left = Key("Left"), Right = Key("Right");
        public static readonly FKey PageUp = Key("PageUp"), PageDown = Key("PageDown");
        public static readonly FKey Home = Key("Home"), End = Key("End"), Insert = Key("Insert"), Delete = Key("Delete");
        public static readonly FKey Backslash = Key("Backslash"), Comma = Key("Comma"), Period = Key("Period");
        public static readonly FKey Slash = Key("Slash"), Semicolon = Key("Semicolon"), Apostrophe = Key("Apostrophe");
        public static readonly FKey LeftBracket = Key("LeftBracket"), RightBracket = Key("RightBracket");
        public new static readonly FKey Equals = Key("Equals");
        public static readonly FKey NumPadZero = Key("NumPadZero"), NumPadOne = Key("NumPadOne"), NumPadTwo = Key("NumPadTwo");
        public static readonly FKey NumPadThree = Key("NumPadThree"), NumPadFour = Key("NumPadFour"), NumPadFive = Key("NumPadFive");
        public static readonly FKey NumPadSix = Key("NumPadSix"), NumPadSeven = Key("NumPadSeven"), NumPadEight = Key("NumPadEight");
        public static readonly FKey NumPadNine = Key("NumPadNine");
        // 手柄数字键：与游戏 FKey 同名；此处仅让真实 XInput 适配生产文件可编译和接收模拟设备事件。
        public static readonly FKey Gamepad_DPad_Up = Key("Gamepad_DPad_Up");
        public static readonly FKey Gamepad_DPad_Down = Key("Gamepad_DPad_Down");
        public static readonly FKey Gamepad_DPad_Left = Key("Gamepad_DPad_Left");
        public static readonly FKey Gamepad_DPad_Right = Key("Gamepad_DPad_Right");
        public static readonly FKey Gamepad_FaceButton_Bottom = Key("Gamepad_FaceButton_Bottom");
        public static readonly FKey Gamepad_FaceButton_Right = Key("Gamepad_FaceButton_Right");
        public static readonly FKey Gamepad_FaceButton_Left = Key("Gamepad_FaceButton_Left");
        public static readonly FKey Gamepad_FaceButton_Top = Key("Gamepad_FaceButton_Top");
        public static readonly FKey Gamepad_RightShoulder = Key("Gamepad_RightShoulder");
        public static readonly FKey Gamepad_LeftThumbstick = Key("Gamepad_LeftThumbstick");
        public static readonly FKey Gamepad_RightThumbstick = Key("Gamepad_RightThumbstick");
        public static readonly FKey Gamepad_Special_Right = Key("Gamepad_Special_Right");
        public static readonly FKey Gamepad_Special_Left = Key("Gamepad_Special_Left");
        public static readonly FKey Gamepad_LeftTrigger = Key("Gamepad_LeftTrigger");
        public static readonly FKey Gamepad_RightTrigger = Key("Gamepad_RightTrigger");
    }
}

namespace UnrealEngine.SlateCore { public enum ESlateVisibility { Visible, Collapsed, Hidden } }

public class UObject { }

namespace WkAccess.A11y
{
    public static class MonotonicClock
    {
        static long _now;
        public static long SharedNow => Interlocked.Read(ref _now);
        public static long Now => SharedNow;
        public static void Set(long value) => Interlocked.Exchange(ref _now, value);
        public static void Advance(long delta) => Interlocked.Add(ref _now, delta);
    }

    public static class A11yLog
    {
        public static readonly ConcurrentQueue<string> Lines = new();
        public static void Debug(string message) => Lines.Enqueue("DEBUG " + message);
        public static void Info(string message) => Lines.Enqueue("INFO " + message);
        public static void Warning(string message) => Lines.Enqueue("WARN " + message);
        public static void Error(string message) => Lines.Enqueue("ERROR " + message);
        public static void Clear() { while (Lines.TryDequeue(out _)) { } }
    }

    public sealed record SpeechCall(string Text, bool Interrupt, bool BypassSuppress, bool BypassBannerHold);
    public static class A11yTolk
    {
        static readonly object Lock = new();
        static readonly List<SpeechCall> _calls = new();
        public static void Speak(string text, bool interrupt = false, bool bypassSuppress = false, bool bypassBannerHold = false)
        {
            lock (Lock) _calls.Add(new SpeechCall(text, interrupt, bypassSuppress, bypassBannerHold));
        }
        public static SpeechCall[] Calls { get { lock (Lock) return _calls.ToArray(); } }
        public static void ClearCalls() { lock (Lock) _calls.Clear(); }
    }

    public static class FThreading
    {
        public static int Calls;
        public static void RunOnGameThread(Action action) { Interlocked.Increment(ref Calls); action(); }
    }
}

namespace WkAccess.A11y.UE
{
    public static class WkUtils
    {
        public static UObject? World = new();
        public static UObject? GetWorld() => World;
    }
}

namespace b1.EventDelDefine
{
    public delegate void Del_Void_FKeyEvent(FKeyEvent e);
}

public sealed class BGW_EventCollection
{
    public static BGW_EventCollection Instance { get; } = new();
    public static BGW_EventCollection? Get(UObject? world) => world == null ? null : Instance;
    public event b1.EventDelDefine.Del_Void_FKeyEvent? Evt_OnKeyDownEvent;
    public event b1.EventDelDefine.Del_Void_FKeyEvent? Evt_OnKeyUpEvent;
    public int KeyDownCount => Evt_OnKeyDownEvent?.GetInvocationList().Length ?? 0;
    public int KeyUpCount => Evt_OnKeyUpEvent?.GetInvocationList().Length ?? 0;
    public void RaiseKeyDown(FKey key) => Evt_OnKeyDownEvent?.Invoke(new FKeyEvent(key));
    public void RaiseKeyUp(FKey key) => Evt_OnKeyUpEvent?.Invoke(new FKeyEvent(key));
}

public static class UGSE_EngineFuncLib
{
    public static FKey GetInputKey(FKeyEvent e) => e.Key;
}

public static class Utils
{
    public static void TryRunOnGameThread(Action action) => action();
}

namespace WkAccess.A11yMod
{
    using WkAccess.BM.Navigation;
    using WkAccess.BM.UI;

    internal static class KeyConfig
    {
        public static int Saves, Clears;
        public static void Save(KeyTable.Entry e) => Saves++;
        public static void ClearAll() => Clears++;
    }

    internal static class KeyBindings
    {
        public static void RegisterAll() { } // 本专项在 Setup 显式登记临时键；正式登记由完整源码/其它回归核对。
        internal static bool TryFixedMenuEnter(FKey key, bool shift, bool ctrl, bool alt) => false;
    }

    internal static class KeyCapture
    {
        public static bool Active;
        public static int Captured;
        public static bool IsActive => Active;
        public static bool TryKeyDown(FKey key) { if (!Active) return false; Captured++; return true; }
        public static void ClearPress() { }
        public static void Reset() { Active = false; Captured = 0; }
    }

    internal static class MouseHoldKeys { public static void RecheckGates() { } }
    internal static class GameWindow { public static bool Foreground = true; public static bool IsForeground() => Foreground; }
    internal static class NativeKeySettings
    {
        public static bool SuppressModKey(FKey key) => false;
        public static void ReleaseKey(FKey key) { }
    }

    internal static class SettingsMenu
    {
        public static bool IsOpen;
        public static int Toggles;
        public static void Toggle() { Toggles++; IsOpen = !IsOpen; }
        public static void Reset() { IsOpen = false; Toggles = 0; }
    }

    internal static class PlayerAttrMenu
    {
        public static bool IsOpen;
        public static void Reset() => IsOpen = false;
    }

    internal static class ConfirmSpeaker
    {
        public static bool IsHandling;
        public static void Reset() => IsHandling = false;
    }

    internal static class MenuGate
    {
        public static bool Allowed = true;
        public static string BlockReason = "";
        public static bool CanOpenInBattle(out string why) { why = BlockReason; return Allowed; }
        public static void Reset() { Allowed = true; BlockReason = ""; }
    }
}

namespace WkAccess.BM.Navigation
{
    public static class NavMenu
    {
        public enum Mode { Idle, Selecting, TeleportConfirm }
        public static Mode CurrentMode;
        public static int StoryOpenCalls;
        // 仅用于“打开错到 F2”的反向故障：真实方法打开剧情菜单这里只记录入口和模式。
        public static void OnUpLongPress() { StoryOpenCalls++; CurrentMode = Mode.Selecting; }
        public static void Reset() { CurrentMode = Mode.Idle; StoryOpenCalls = 0; }
    }
}

namespace WkAccess.A11yMod.Features.Control
{
    public sealed class ControlLockAttemptToken
    {
        public static readonly ControlLockAttemptToken Shared = new();
        int _snapshot;
        public int Snapshot => Volatile.Read(ref _snapshot);
    }
}

namespace WkAccess.A11yMod.Features.Control
{
    public static class ControlCameraInput
    {
        public static readonly HashSet<int> Held = new();
        public static bool IsKeyDown(int vk) { lock (Held) return Held.Contains(vk); }
        public static void Reset() { lock (Held) Held.Clear(); }
        public static void Set(int vk, bool down) { lock (Held) { if (down) Held.Add(vk); else Held.Remove(vk); } }
    }
}

namespace WkAccess.BM.Features.Control
{
    public static class ControlGestureRules
    {
        public static bool IsStale(long now, long lastEventAt, int staleMs) => lastEventAt != 0 && now - lastEventAt > staleMs;
    }
}
