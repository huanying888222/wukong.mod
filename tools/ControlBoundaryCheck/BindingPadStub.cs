using System;
using System.Collections.Generic;

namespace WkAccess.A11yMod
{
    // AD659-06 minimal dependency for existing tests that compile shared production files but do not
    // install the sixth-batch runtime. IsInstalled is always false here, so legacy entry paths run.
    internal sealed class BindingPadOutcome
    {
        internal bool Consumed { get; set; }
        internal bool HadCycle { get; set; }
        internal bool WasChord { get; set; }
        internal bool HoldFired { get; set; }
        internal string Control { get; set; } = "";
        internal long HeldMs { get; set; } = -1;
        internal bool ShortPress { get; set; }
        internal bool TeleportRequested { get; set; }
        internal readonly List<string> Invoked = new();
    }

    internal static class BindingPad
    {
        internal static Func<long> Clock = () => 0;
        internal static bool IsInstalled => false;
        internal static bool HasLiveState => false;
        internal static bool IsControlHeld(string control) => false;
        internal static void Reset() { }
        internal static void Stop() { }
        internal static bool Button(string control, bool down, long now, BindingContext context) => false;
        internal static bool Heartbeat(long now, BindingContext context) => false;
        internal static bool UsesOriginalGesture(string actionId) => false;
        internal static bool HasAnyOriginalGesture() => false;
        internal static BindingPadOutcome ButtonDetailed(string control, bool down, long now, BindingContext context, string? skipActionId)
            => new BindingPadOutcome();
    }
}
