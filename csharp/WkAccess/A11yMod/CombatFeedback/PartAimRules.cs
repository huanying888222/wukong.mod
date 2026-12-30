namespace WkAccess.A11yMod;

/// <summary>Cycle the actual lock list once. Never use damage body IDs as camera points.</summary>
public static class PartAimRules
{
    // Native Actor/SceneComp locks can leave the camera's socket empty. A real
    // skeleton lock must always resolve to the exact socket the game selected.
    public static bool Current(bool skeleton, string socket, string? cameraSocket) =>
        !string.IsNullOrWhiteSpace(socket) && (socket == cameraSocket ||
            !skeleton && socket == "CAMERA_LOCK" && string.IsNullOrEmpty(cameraSocket));

    public static string? Next(IReadOnlyList<string> ordered, string current, int step, bool manualInput,
        bool inBattle, Func<string, bool> available)
    {
        if (manualInput || !inBattle || step is not (-1 or 1) || ordered.Count < 2 ||
            string.IsNullOrWhiteSpace(current)) return null;
        int index = -1;
        for (int i = 0; i < ordered.Count; i++)
            if (ordered[i] == current) { index = i; break; }
        if (index < 0) return null;
        for (int i = 1; i < ordered.Count; i++)
        {
            index = (index + step + ordered.Count) % ordered.Count;
            string candidate = ordered[index];
            if (candidate != current && !string.IsNullOrWhiteSpace(candidate) && available(candidate))
                return candidate;
        }
        return null;
    }

    public static bool Confirm(object original, object? target, string socket, string? actual, bool manual, bool stillValid) =>
        manual && stillValid && ReferenceEquals(original, target) && !string.IsNullOrWhiteSpace(socket) &&
        string.Equals(socket, actual, StringComparison.Ordinal);
}
