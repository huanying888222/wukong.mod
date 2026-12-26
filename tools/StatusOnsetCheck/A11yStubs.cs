using System.Collections.Generic;
using System.Text.RegularExpressions;
using BtlShare;

namespace WkAccess.A11y
{
    internal static class A11yLog
    {
        public static void Info(string message) => Sim.Active?.Logs.Add(message);
        public static void Warning(string message) => Sim.Active?.Warnings.Add(message);
        public static void Error(string message) => Sim.Active?.Warnings.Add(message);
        public static void Debug(string message) => Sim.Active?.Debugs.Add(message);
    }

    internal static class A11yTolk
    {
        public static void Speak(string text, bool interrupt = false, bool bypassSuppress = false, bool bypassBannerHold = false)
        {
            Sim.Active?.Speech.Add(new SpeechCall(text, interrupt, bypassSuppress, bypassBannerHold));
        }
    }
}

namespace WkAccess.A11y.UE
{
    using b1;

    internal static class WkUtils
    {
        public static AActor? GetControlledPawn() => Sim.Active?.Controlled;
        public static UnrealEngine.Engine.UObject? GetWorld() => Sim.Active?.World;
    }
}

namespace WkAccess.BM.UI
{
    internal static class DescText
    {
        public static string Read(object? row, string memberName)
        {
            if (row is FUStBuffDesc desc && memberName == nameof(FUStBuffDesc.BuffTips)) return desc.BuffTips;
            return "";
        }
    }

    internal static class B1WidgetResolvers
    {
        public static string? CleanRichText(string? raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            var s = Regex.Replace(raw!, "<[^<>]*>|</>", "");
            s = Regex.Replace(s, "\\{[^{}]*\\}", "");
            s = Regex.Replace(s, "\\[[^\\[\\]]*\\]", "");
            s = Regex.Replace(s, "\\s+", " ").Trim();
            return s.Length == 0 ? null : s;
        }
    }
}
