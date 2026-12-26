using UnrealEngine.InputCore;

namespace WkAccess.A11yMod;

/// <summary>
/// Thin FKey adapter for the two existing event paths. It owns held-key bookkeeping only while
/// consuming help input, so the release of a key that closed help cannot fall through to action.
/// No hook or poller lives here; public patches call these methods from existing key edges.
/// </summary>
internal static class PageHelpInput
{
    static readonly HashSet<string> Held = new(StringComparer.Ordinal);

    internal static void Start() => Held.Clear();
    internal static void Stop() => Held.Clear();
    internal static bool HasHeld => Held.Count != 0;

    /// <summary>Call after existing edge/capture gates and before any other key dispatch.</summary>
    internal static bool TryHandleKeyDown(FKey key, bool shift, bool ctrl, bool alt)
    {
        if (!PageHelpAction.IsOpen) return false;
        string name = Name(key);
        Held.Add(name);
        return PageHelpAction.Handle(name, shift, ctrl, alt);
    }

    internal static bool TryHandleKeyUp(FKey key)
    {
        string name = Name(key);
        if (Held.Remove(name)) return true;
        return PageHelpAction.IsOpen;
    }

    internal static bool TryHandlePadDown(FKey key)
    {
        if (!PageHelpAction.IsOpen) return false;
        string name = Name(key);
        Held.Add(name);
        return PageHelpAction.Handle(name, false, false, false);
    }

    internal static bool TryHandlePadUp(FKey key)
    {
        string name = Name(key);
        if (Held.Remove(name)) return true;
        return PageHelpAction.IsOpen;
    }

    static string Name(FKey key)
    {
        try { return KeyTable.KeyName(key); }
        catch { return key.ToString() ?? ""; }
    }
}
