param(
    [Parameter(Mandatory = $true)][string]$Output,
    [Parameter(Mandatory = $true)][string]$Files
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)

$items = @()
foreach ($raw in ($Files -split ';')) {
    $p = $raw.Trim()
    if ($p.Length -eq 0) { continue }
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) {
        throw "NavMenu 正式源码缺失：$p"
    }
    $full = (Resolve-Path -LiteralPath $p).Path
    # MSBuild 调用的 Windows PowerShell 不一定能加载 Get-FileHash。
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $bytes = $sha.ComputeHash([IO.File]::ReadAllBytes($full))
        $hash = [BitConverter]::ToString($bytes).Replace('-', '').ToLowerInvariant()
    } finally {
        $sha.Dispose()
    }
    $items += [pscustomobject]@{ Label = [IO.Path]::GetFileName($full); Path = $full; Hash = $hash }
}

$dir = Split-Path -Parent $Output
if ($dir -and -not (Test-Path -LiteralPath $dir)) {
    [IO.Directory]::CreateDirectory($dir) | Out-Null
}

function Escape-Verbatim([string]$s) {
    return $s.Replace('"', '""')
}

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add('namespace WkAccess.NavMenuCheck;')
$lines.Add('')
$lines.Add('internal static class GeneratedSourceInfo')
$lines.Add('{')
$lines.Add('    internal static readonly string[] Labels = new[] {')
foreach ($it in $items) { $lines.Add('        @"' + (Escape-Verbatim $it.Label) + '",') }
$lines.Add('    };')
$lines.Add('    internal static readonly string[] Files = new[] {')
foreach ($it in $items) { $lines.Add('        @"' + (Escape-Verbatim $it.Path) + '",') }
$lines.Add('    };')
$lines.Add('    internal static readonly string[] BuildSha256 = new[] {')
foreach ($it in $items) { $lines.Add('        "' + $it.Hash + '",') }
$lines.Add('    };')
$lines.Add('}')
$lines.Add('')

[System.IO.File]::WriteAllLines($Output, $lines, (New-Object System.Text.UTF8Encoding($false)))
