using UnrealEngine.InputCore;

namespace UnrealEngine.InputCore
{
    /// <summary>Only key identity is needed by the thin production FKey adapter.</summary>
    public readonly struct FKey
    {
        public readonly string KeyName;
        public FKey(string name) { KeyName = name; }
        public override string ToString() => KeyName;
    }
}

namespace WkAccess.A11y
{
    internal static class A11yTolk
    {
        internal static readonly List<string> Calls = new();
        internal static bool Throw;
        internal static void Reset() { Calls.Clear(); Throw = false; }
        internal static void Speak(string text, bool interrupt = false, bool bypassSuppress = false, bool bypassBannerHold = false)
        {
            if (Throw) throw new InvalidOperationException("stub speech failure");
            Calls.Add(text);
        }
    }

    internal static class FailureLog
    {
        internal static readonly List<string> Reported = new();
        internal static void Reset() => Reported.Clear();
        internal static void Report(string module, string action, string stage, Exception exception, string fallback)
            => Reported.Add(stage + ":" + exception.GetType().Name);
        internal static void ReportCode(string module, string action, string stage, string code, string fallback)
            => Reported.Add(stage + ":" + code);
    }
}

namespace WkAccess.A11yMod
{
    /// <summary>The only KeyTable surface the FKey adapter uses; no game key table is loaded in this offline tool.</summary>
    internal static class KeyTable
    {
        internal static string KeyName(FKey key) => key.KeyName;
    }
}
