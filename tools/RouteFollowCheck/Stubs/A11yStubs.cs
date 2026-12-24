using WkAccess.RouteFollowCheck;

namespace WkAccess.A11y
{
    /// <summary>只给回放注入用：ToString 不含编译机绝对路径，干净副本也能逐字节对照。</summary>
    public sealed class InjectedSpeechException : Exception
    {
        public InjectedSpeechException(string message) : base(message) { }
        public override string ToString() => $"{GetType().FullName}: {Message}";
    }

    public static class A11yLog
    {
        public static void Debug(string message) => ReplayRuntime.Current?.RecordLog("DEBUG", message);
        public static void Info(string message) => ReplayRuntime.Current?.RecordLog("INFO", message);
        public static void Warning(string message) => ReplayRuntime.Current?.RecordLog("WARN", message);
        public static void Error(string message) => ReplayRuntime.Current?.RecordLog("ERROR", message);
    }

    public static class A11yTolk
    {
        public static void Speak(string text, bool interrupt = false)
        {
            var engine = ReplayRuntime.Current;
            if (engine != null && string.Equals(engine.ThrowOnSpeechText, text, StringComparison.Ordinal))
            {
                var ex = new InjectedSpeechException($"注入朗读异常：{text}");
                engine.RecordException("A11yTolk.Speak[脚本异常]", ex, true);
                throw ex;
            }
            engine?.RecordSpeech(text, interrupt);
        }
    }
}
