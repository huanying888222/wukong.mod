using WkAccess.TravelBoundaryCheck;

namespace WkAccess.A11yMod;

public static class SettingsMenu
{
    public static bool IsOpen => NavTestState.SettingsOpen;
}

internal static class MenuGate
{
    public static bool OffBattleMain(out string why) { why = ""; return SettingsMenu.IsOpen; }
    public static bool CanOpenInBattle(out string why)
    {
        why = NavTestState.MenuGateWhy;
        NavTestState.RecordGeneric("MenuGate.CanOpenInBattle",
            new[] { new KeyValue { Key = "allowed", Value = NavTestState.MenuGateAllowed.ToString() } },
            NavTestState.MenuGateAllowed.ToString());
        return NavTestState.MenuGateAllowed;
    }
}

internal static class KeyTable
{
    public static string KeyTextOf(string id)
    {
        var text = NavTestState.KeyTexts.TryGetValue(id, out var v) ? v : "该键";
        NavTestState.RecordGeneric("KeyTable.KeyTextOf",
            new[] { new KeyValue { Key = "id", Value = id } }, text);
        return text;
    }
}

public static class GameTargetLock
{
    public enum NativeUnlock
    {
        Nothing,
        Released,
        NotManual,
        Failed,
    }

    public static void LockScannedEnemy(bool alwaysForceSlot = false)
    {
        NavTestState.RecordGeneric("GameTargetLock.LockScannedEnemy",
            new[] { new KeyValue { Key = "alwaysForceSlot", Value = alwaysForceSlot.ToString() } });
    }

    public static NativeUnlock ReleaseNativeManualLock(string why)
    {
        NavTestState.RecordGeneric("GameTargetLock.ReleaseNativeManualLock",
            new[] { new KeyValue { Key = "why", Value = why } }, NavTestState.NativeReleaseResult.ToString());
        return NavTestState.NativeReleaseResult;
    }
}

public static class EnvironmentScanSpeaker
{
    public static bool IsInputPageBlocked() => false;
    public static volatile int SpeechGen;

    public static void OnBuildingScanKey(bool fromKeyboard = false)
    {
        NavTestState.RecordGeneric("EnvironmentScanSpeaker.OnBuildingScanKey",
            new[] { new KeyValue { Key = "fromKeyboard", Value = fromKeyboard.ToString() } });
    }
}
