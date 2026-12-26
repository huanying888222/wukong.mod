global using static WkAccess.BuildInfo;
global using CSharpModBase;
global using WkAccess;
global using WkAccess.A11y;
global using WkAccess.A11yMod;
using System.Collections;
using System.Globalization;

namespace CSharpModBase
{
    public static class Common
    {
        public const string ModDir = "";
    }
}

namespace WkAccess
{
    internal static class BuildInfo
    {
        internal const string ModName = "WkAccess";
    }
}

namespace WkAccess.BM.Navigation
{
    public static class GamepadScheme
    {
        public static bool IsTypeA { get; set; }
    }
}

namespace WkAccess.A11y
{
    public static class A11yLog
    {
        public static readonly List<string> Lines = new();
        public static void Info(string message) { Lines.Add("INFO " + message); }
        public static void Warning(string message) { Lines.Add("WARN " + message); }
        public static void Error(string message) { Lines.Add("ERR " + message); }
        public static void Debug(string message) { }
    }

    public static class A11yTolk
    {
        public static readonly List<string> Speech = new();
        public static void Speak(string text, bool interrupt = false, bool bypassSuppress = false, bool bypassBannerHold = false)
            => Speech.Add(text);
    }
}

namespace ModBindingCoreCheck
{
    /// <summary>文件位置与故障注入的替身；编码、冲突、状态机仍由正式生产类执行。</summary>
    internal sealed class MemoryBindingStore : IBindingStore
    {
        internal readonly Dictionary<string, object> Values = new(StringComparer.Ordinal);
        internal bool FailCommit;
        internal int CommitCalls;
        internal readonly List<string> CommitLog = new();

        public bool Has(string key) => Values.ContainsKey(key);
        public bool TryGetString(string key, out string value)
        {
            if (Values.TryGetValue(key, out var v) && v is string s) { value = s; return true; }
            value = ""; return false;
        }
        public bool TryGetBool(string key, out bool value)
        {
            if (Values.TryGetValue(key, out var v) && v is bool b) { value = b; return true; }
            value = false; return false;
        }
        public bool Commit(IReadOnlyDictionary<string, object?> changes)
        {
            CommitCalls++;
            if (FailCommit) { CommitLog.Add("FAILED " + string.Join(",", changes.Keys)); return false; }
            var copy = Values.ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
            foreach (var kv in changes)
            {
                CommitLog.Add((kv.Value == null ? "REMOVE " : "SET ") + kv.Key + "=" + (kv.Value?.ToString() ?? "<null>"));
                if (kv.Value == null) copy.Remove(kv.Key);
                else copy[kv.Key] = kv.Value;
            }
            Values.Clear(); foreach (var kv in copy) Values[kv.Key] = kv.Value;
            return true;
        }
        internal void Seed(string key, object value) => Values[key] = value;
    }
}
