param([string]$Root, [string]$OutDir)
$ErrorActionPreference = 'Stop'
$inputs = @(
    "ModMain.cs",
    "A11yMod\Sounds\SoundMenuGamepadInput.cs",
    "BM\SceneMonitor.Polling.cs",
    "BM\InteractMonitor.cs",
    "A11yMod\InteractSpeaker.cs",
    "A11yMod\EnvironmentScanSpeaker.cs",
    "A11yMod\CameraTurnKeys.cs",
    "A11yMod\GameTargetLock.cs",
    "BM\Features\Control\ControlGestureRules.cs",
    "BM\Features\Control\ControlLockAttemptToken.cs",
    "BM\Battle\AttackAlertMonitor.cs",
    "BM\Features\Control\ControlInteractTypeNames.cs",
    "BM\Features\Control\ControlAlertGate.cs",
    "A11yMod\Features\Control\ControlAlertSound.cs",

    "BM\Navigation\EnvironmentScanner.cs",
    "BM\Navigation\XInputPoller.cs",
    "BM\Battle\CombatTracker.cs",
    "A11yMod\KeyboardPoller.cs",
    "A11yMod\KeyBindings.cs",
    "A11yMod\KeyCapture.cs" ,
    "A11yMod\Features\Control\ControlCameraInput.cs",
    "BM\Battle\PlayerStanceFacts.cs",
    "A11yMod\Features\Control\StanceGesturePolicy.cs",
    "A11yMod\Features\Control\StanceSwitchSpeech.cs",
    "A11yMod\Patches\StanceGestureGate.cs"
)
$lines = foreach ($relative in $inputs) {
    $digest = [Security.Cryptography.SHA256]::Create()
    try { $hash = [BitConverter]::ToString($digest.ComputeHash([IO.File]::ReadAllBytes((Join-Path $Root $relative)))).Replace('-','') }
    finally { $digest.Dispose() }
    '        { "' + $relative.Replace('\','/') + '", "' + $hash + '" },'
}
$declaration = "namespace WkAccess.A11y; public static partial class Program { static readonly Dictionary<string,string> Inputs = new() { "+ ($lines -join " ") + " }; }"
[IO.File]::WriteAllText((Join-Path $OutDir 'Inputs.g.cs'),$declaration)

$src = [IO.File]::ReadAllText((Join-Path $Root 'A11yMod\KeyBindings.cs')).Replace("`r`n","`n")
$body = "namespace WkAccess.A11yMod; internal static partial class KeyBindings {`n"
foreach ($name in 'OnStoryMenuKey','OnMenuKey') {
    $found = [regex]::Matches($src, "(?ms)^    static void $name\(\)\n    \{.*?^    \}")
    if ($found.Count -ne 1) { throw "Missing or ambiguous $name" }
    $body += $found[0].Value + "`n"
}
[IO.File]::WriteAllText((Join-Path $OutDir 'MenuSource.g.cs'), $body + "}")

$scene = [IO.File]::ReadAllText((Join-Path $Root 'BM\SceneMonitor.Polling.cs')).Replace("`r`n","`n")
$body = "namespace WkAccess.BM; internal static class AlertGateReplay {`n    static readonly RetryGate _gateAttackAlert = new();`n"
foreach ($sig in 'sealed class RetryGate','static void GateTick\([^\n]+\)','static void PollAttackAlert\([^\n]+\)') {
    $found = [regex]::Matches($scene, "(?ms)^    $sig\n    \{.*?^    \}")
    if ($found.Count -ne 1) { throw "Missing or ambiguous $sig" }
    $body += $found[0].Value + "`n"
}
$body += "public static void Reset() => _gateAttackAlert.Reset(); public static void Poll(UObject world, long now) => PollAttackAlert(world, now); }"
[IO.File]::WriteAllText((Join-Path $OutDir 'Gate.g.cs'), $body)
