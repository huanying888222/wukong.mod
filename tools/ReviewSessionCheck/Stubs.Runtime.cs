using System.Collections.Concurrent;

namespace WkAccess.A11y
{
    /// <summary>测试时钟：只替身时间来源，记录算法仍用正式 SpeechHistory。</summary>
    public static class MonotonicClock
    {
        static long _now;
        public static long SharedNow => Now;
        public static long Now => Interlocked.Read(ref _now);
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
    }

    public sealed record SpeechCall(string Text, bool Interrupt, bool BypassSuppress, bool BypassBannerHold);

    /// <summary>读屏出口替身：只记调用，不加载 Tolk、不出声、不写历史。</summary>
    public static class A11yTolk
    {
        static readonly object Lock = new();
        static readonly List<SpeechCall> _calls = new();
        public static bool Suppressed;
        public static void Speak(string text, bool interrupt = false, bool bypassSuppress = false, bool bypassBannerHold = false)
        {
            lock (Lock) _calls.Add(new SpeechCall(text, interrupt, bypassSuppress, bypassBannerHold));
        }
        public static SpeechCall[] Calls { get { lock (Lock) return _calls.ToArray(); } }
        public static void ClearCalls() { lock (Lock) _calls.Clear(); }
    }

    public static class BannerHold
    {
        static readonly object Lock = new();
        static readonly List<string> _banners = new();
        public static void SpeakBanner(string text) { lock (Lock) _banners.Add(text); }
        public static string[] Banners { get { lock (Lock) return _banners.ToArray(); } }
        public static void ClearBanners() { lock (Lock) _banners.Clear(); }
    }

    public static class FThreading
    {
        public static int Calls;
        public static void RunOnGameThread(Action action)
        {
            Interlocked.Increment(ref Calls);
            action();
        }
    }
}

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
    }
}

namespace UnrealEngine.SlateCore
{
    public enum ESlateVisibility { Visible, Collapsed, Hidden }
}

namespace WkAccess.A11yMod
{
    using UnrealEngine.InputCore;
    using WkAccess.BM.UI;

    internal static class KeyConfig
    {
        public static int Saves;
        public static int Clears;
        public static void Save(KeyTable.Entry entry) => Saves++;
        public static void ClearAll() => Clears++;
    }

    /// <summary>
    /// 测试只编译键位表中与本项有关的真实匹配；完整 KeyBindings.RegisterAll 由既有 MenuHandoffCheck
    /// 和外层编译回归覆盖。正常复审经 KeyboardPoller → ReviewMode.TryHandleKey，不依赖这里。
    /// </summary>
    internal static class KeyBindings
    {
        public static void RegisterAll() { }
        internal static bool TryFixedMenuEnter(FKey key, bool shift, bool ctrl, bool alt) => false;
    }

    internal static class KeyCapture
    {
        public static bool IsActive => false;
        public static bool TryKeyDown(FKey key) => false;
        public static void ClearPress() { }
    }

    internal static class MouseHoldKeys
    {
        public static int RecheckCount;
        public static void RecheckGates() => Interlocked.Increment(ref RecheckCount);
    }

    internal static class GameWindow
    {
        public static bool Foreground = true;
        public static bool IsForeground() => Foreground;
    }
}

namespace WkAccess.A11yMod.Features.Control
{
    public sealed class ControlLockAttemptToken
    {
        public static readonly ControlLockAttemptToken Shared = new();
        int _snapshot;
        public int Snapshot => Volatile.Read(ref _snapshot);
        public int Bump() => Interlocked.Increment(ref _snapshot);
    }
}

namespace WkAccess.A11yMod.Features.Control
{
    using UnrealEngine.InputCore;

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
        public static bool IsStale(long now, long lastEventAt, int staleMs)
            => lastEventAt != 0 && now - lastEventAt > staleMs;
    }
}

public static class Utils
{
    public static int Calls;
    public static void TryRunOnGameThread(Action action)
    {
        Interlocked.Increment(ref Calls);
        action();
    }
}

public static class UGSE_EngineFuncLib
{
    public static UnrealEngine.InputCore.FKey GetInputKey(UnrealEngine.InputCore.FKeyEvent e) => e.Key;
}
