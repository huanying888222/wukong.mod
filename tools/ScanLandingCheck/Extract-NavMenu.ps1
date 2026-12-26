param([Parameter(Mandatory=$true)][string]$Source,[Parameter(Mandatory=$true)][string]$Output)
$ErrorActionPreference = 'Stop'
$src = [IO.File]::ReadAllText($Source).Replace("`r`n","`n")
$names = @('LockBuilding','LockEnemy','LockInteract','ApplyInteractLock','TryLockInteractPoint','UnlockSlot','ForceLockEnemy')
$parts = [Collections.Generic.List[string]]::new()
foreach ($name in $names) {
    $pattern = '(?ms)^    (static|public static) [^\n]*\b' + [regex]::Escape($name) + '\([^\n]*\)\n    \{.*?^    \}'
    $found = [regex]::Matches($src, $pattern)
    if ($found.Count -ne 1) { throw "source extraction for $name found $($found.Count) matches" }
    $parts.Add($found[0].Value)
}
$header = @(
    '// Generated from the wired production NavMenu.cs; bodies are copied verbatim.',
    '#nullable enable',
    'namespace WkAccess.BM.Navigation;',
    'public static partial class NavMenu',
    '{'
)
$text = ($header -join "`n") + "`n" + ($parts -join "`n`n") + "`n}`n"
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Output)) | Out-Null
[IO.File]::WriteAllText($Output, $text, [Text.UTF8Encoding]::new($false))
