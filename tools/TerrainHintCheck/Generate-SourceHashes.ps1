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
        throw "TerrainHint 正式源码缺失：$p"
    }
    $full = (Resolve-Path -LiteralPath $p).Path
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

$marksPath = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..\csharp\WkAccess\bundled-marks.json')).Path
$marksLine = '        @"' + (Escape-Verbatim $marksPath) + '",'
$lines = New-Object System.Collections.Generic.List[string]
$lines.Add('namespace WkAccess.TerrainHintCheck;')
$lines.Add('')
$lines.Add('internal static class GeneratedSourceInfo')
$lines.Add('{')
$lines.Add('    internal static readonly string[] Labels = new[] {')
foreach ($it in $items) { $lines.Add('        @"' + (Escape-Verbatim $it.Label) + '",') }
$lines.Add('    };')
$lines.Add('    internal static readonly string[] Files = new[] {')
foreach ($it in $items) { $lines.Add('        @"' + (Escape-Verbatim $it.Path) + '",') }
$lines.Add($marksLine)
$lines.Add('    };')
$lines.Add('    internal static readonly string[] BuildSha256 = new[] {')
foreach ($it in $items) { $lines.Add('        "' + $it.Hash + '",') }
$sha = [System.Security.Cryptography.SHA256]::Create()
try {
    $marksHash = [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($marksPath))).Replace('-', '').ToLowerInvariant()
} finally { $sha.Dispose() }
$lines.Add('        "' + $marksHash + '",')
$lines.Add('    };')
$lines.Add('}')
$lines.Add('')

[System.IO.File]::WriteAllLines($Output, $lines, (New-Object System.Text.UTF8Encoding($false)))
