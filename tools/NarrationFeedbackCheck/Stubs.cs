// 仅替换外部读屏出口、游戏线程投递、键枚举、配置存储和尚未交付的跨组发布端。
// 生产记录、白名单、ZIP、键表/改键、设置注册与桥接文件均直接链接实际源码。
global using CSharpModBase;
using System.Collections.Concurrent;
using System.Threading;

namespace UnrealEngine.InputCore
{
    public readonly struct FKey : IEquatable<FKey>
    {
        public string Name { get; }
        public FKey(string name) { Name = name; }
        public bool Equals(FKey other) => Name == other.Name;
        public override bool Equals(object? obj) => obj is FKey other && Equals(other);
        public override int GetHashCode() => Name?.GetHashCode() ?? 0;
        public override string ToString() => Name ?? "";
    }

    public static class EKeys
    {
        private static FKey Key(string n) => new FKey(n);
        public static readonly FKey A=Key("A"), Apostrophe=Key("Apostrophe"), B=Key("B"), Backslash=Key("Backslash"), BackSpace=Key("BackSpace");
        public static readonly new FKey Equals = Key("Equals");
        public static readonly FKey C=Key("C"), Comma=Key("Comma"), D=Key("D"), Delete=Key("Delete"), Down=Key("Down"), E=Key("E"), Eight=Key("Eight"), End=Key("End"), Enter=Key("Enter"), Escape=Key("Escape"), F=Key("F");
        public static readonly FKey F1=Key("F1"), F10=Key("F10"), F11=Key("F11"), F12=Key("F12"), F2=Key("F2"), F3=Key("F3"), F4=Key("F4"), F5=Key("F5"), F6=Key("F6"), F7=Key("F7"), F8=Key("F8"), F9=Key("F9"), Five=Key("Five"), Four=Key("Four");
        public static readonly FKey G=Key("G"), H=Key("H"), Home=Key("Home"), I=Key("I"), Insert=Key("Insert"), J=Key("J"), K=Key("K"), L=Key("L"), Left=Key("Left"), LeftBracket=Key("LeftBracket"), M=Key("M"), N=Key("N"), Nine=Key("Nine");
        public static readonly FKey NumPadEight=Key("NumPadEight"), NumPadFive=Key("NumPadFive"), NumPadFour=Key("NumPadFour"), NumPadNine=Key("NumPadNine"), NumPadOne=Key("NumPadOne"), NumPadSeven=Key("NumPadSeven"), NumPadSix=Key("NumPadSix"), NumPadThree=Key("NumPadThree"), NumPadTwo=Key("NumPadTwo"), NumPadZero=Key("NumPadZero");
        public static readonly FKey O=Key("O"), One=Key("One"), P=Key("P"), PageDown=Key("PageDown"), PageUp=Key("PageUp"), Period=Key("Period"), Q=Key("Q"), R=Key("R"), Right=Key("Right"), RightBracket=Key("RightBracket"), S=Key("S"), Semicolon=Key("Semicolon"), Seven=Key("Seven"), Six=Key("Six"), Slash=Key("Slash"), SpaceBar=Key("SpaceBar");
        public static readonly FKey T=Key("T"), Tab=Key("Tab"), Three=Key("Three"), Two=Key("Two"), U=Key("U"), Up=Key("Up"), V=Key("V"), W=Key("W"), X=Key("X"), Xxx=Key("Xxx"), Y=Key("Y"), Z=Key("Z"), Zero=Key("Zero");
    }
}

namespace CSharpModBase
{
    internal static class FThreading
    {
        private static readonly object Sync = new object();
        private static readonly Queue<Action> Pending = new Queue<Action>();
        private static int _enqueued;
        internal static int EnqueuedCount => Volatile.Read(ref _enqueued);
        internal static int PendingCount { get { lock (Sync) return Pending.Count; } }

        internal static void RunOnGameThread(Action action)
        {
            lock (Sync) { Pending.Enqueue(action); Interlocked.Increment(ref _enqueued); }
        }

        internal static int RunPending(int maximum = int.MaxValue)
        {
            int ran = 0;
            while (ran < maximum)
            {
                Action action;
                lock (Sync)
                {
                    if (Pending.Count == 0) break;
                    action = Pending.Dequeue();
                }
                action();
                ran++;
            }
            return ran;
        }

        internal static void ClearForTests()
        {
            lock (Sync) { Pending.Clear(); _enqueued = 0; }
        }
    }
}

namespace WkAccess.A11y
{
    internal static class A11yLog
    {
        private static readonly object Sync = new object();
        internal static readonly List<string> Lines = new List<string>();
        internal static void Info(string message) { lock (Sync) Lines.Add("INFO " + message); }
        internal static void Warning(string message) { lock (Sync) Lines.Add("WARN " + message); }
        internal static void Error(string message) { lock (Sync) Lines.Add("ERROR " + message); }
        internal static void ClearForTests() { lock (Sync) Lines.Clear(); }
        internal static string[] SnapshotForTests() { lock (Sync) return Lines.ToArray(); }
    }

    internal sealed class SpeechForTests
    {
        internal string Text = "";
        internal bool Interrupt, BypassSuppress, BypassBannerHold;
    }

    internal static class A11yTolk
    {
        private static readonly object Sync = new object();
        internal static readonly List<SpeechForTests> Spoken = new List<SpeechForTests>();
        internal static void Speak(string text, bool interrupt = false, bool bypassSuppress = false, bool bypassBannerHold = false)
        {
            lock (Sync) Spoken.Add(new SpeechForTests { Text = text, Interrupt = interrupt, BypassSuppress = bypassSuppress, BypassBannerHold = bypassBannerHold });
        }
        internal static void ClearForTests() { lock (Sync) Spoken.Clear(); }
        internal static SpeechForTests[] SnapshotForTests() { lock (Sync) return Spoken.ToArray(); }
    }
}

namespace WkAccess.A11yMod
{
    // 此专项只测旧键表与 F8。新核心的加载与配置落盘由 ModBindingCoreCheck 验证。
    internal static class ModBindingCore
    {
        internal static bool IsStarted => false;
        internal static void Reload() { }
    }
    // AD659-06 依赖替身：本专项不链接新核心，只验证旧配置/导出行为；这里保留旧键表的默认文本。
    internal static class BindingKeyText
    {
        internal static string? Label(string id, bool gamepad)
        {
            var entry = KeyTable.Get(id);
            return entry == null ? null : KeyTable.Describe(entry);
        }
        internal static string? Short(string id, bool gamepad) => Label(id, gamepad);
    }
    internal static class WkConfig
    {
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, object> Values = new Dictionary<string, object>();
        internal static void ClearForTests() { lock (Sync) Values.Clear(); }
        internal static bool Has(string key) { lock (Sync) return Values.ContainsKey(key); }
        internal static bool TryGetBool(string key, out bool value)
        {
            lock (Sync)
            {
                if (Values.TryGetValue(key, out var v) && v is bool b) { value = b; return true; }
                value = false; return false;
            }
        }
        internal static int TryGetInt(string key, int def)
        {
            lock (Sync) return Values.TryGetValue(key, out var v) && v is int i ? i : def;
        }
        internal static bool TryGetString(string key, out string value)
        {
            lock (Sync)
            {
                if (Values.TryGetValue(key, out var v) && v is string s) { value = s; return true; }
                value = ""; return false;
            }
        }
        internal static void SetBool(string key, bool value) { lock (Sync) Values[key] = value; }
        internal static void SetInt(string key, int value) { lock (Sync) Values[key] = value; }
        internal static void SetString(string key, string value) { lock (Sync) Values[key] = value; }
        internal static bool Remove(string key) { lock (Sync) return Values.Remove(key); }
        internal static int CountForTests { get { lock (Sync) return Values.Count; } }
    }

    // 仅用于让实际提取的 SettingsRegistry.ApplyLoaded 中旧 Cycle 分支通过编译；
    // 本项的两个条目都是 Bool / Action，不进入该分支。
    internal static class ScanRadiusSettings
    {
        internal static bool RejectsOutOfRangeCycle(string key) => false;
    }

    public sealed class MenuList
    {
    }
}
