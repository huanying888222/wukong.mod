#requires -Version 5.1
# Without -Source use the local compressed index. Never overwrite a different map.
[CmdletBinding()]
param([ValidateNotNullOrEmpty()] [string] $Source)
$ErrorActionPreference = 'Stop'
$name = 'surface-21393610.wkm'
$expected = 'CB4E5888F8169131D48B3741F9870560D38FFE1C27B52D0142F1C00A9C4848BD'
$packedHash = 'CE2B3A41F2ECE8894EA6062C0CF67369463B5858A55DD1652F18773518A9BC99'
$folder = Join-Path $PSScriptRoot 'WkAccess'
$target = Join-Path $folder $name

function Get-NavigationDigest([IO.Stream] $Stream) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { [BitConverter]::ToString($sha.ComputeHash($Stream)).Replace('-', '') }
    finally { $sha.Dispose() }
}

function Assert-NavigationIndex([string] $Path) {
    $item = Get-Item -LiteralPath $Path -Force
    if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $item.Length -ne 177121796) {
        throw "Unexpected navigation index for build 21393610. Check $Path"
    }
    $stream = [IO.File]::OpenRead($item.FullName)
    try {
        if ((Get-NavigationDigest $stream) -ne $expected) { throw "Incorrect navigation index checksum at $Path" }
    } finally { $stream.Dispose() }
}

if ($Source) {
    $Source = (Get-Item -LiteralPath $Source).FullName
    Assert-NavigationIndex $Source
}
$directory = [IO.Directory]::CreateDirectory($folder)
if ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected link at $folder" }
if (!(Test-Path -LiteralPath $target)) {
    # Publish only a verified file. Simultaneous builds may finish in either order.
    $temp = Join-Path $folder ($name + '.' + [guid]::NewGuid().ToString('N') + '.tmp')
    $output = [IO.File]::Open($temp, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try {
        try {
            if ($Source) {
                $raw = [IO.File]::OpenRead($Source)
                try { $raw.CopyTo($output) } finally { $raw.Dispose() }
            } else {
                $packed = [IO.File]::OpenRead((Join-Path $PSScriptRoot "NavigationData\$name.gz"))
                try {
                    if ($packed.Length -ne 44079797 -or (Get-NavigationDigest $packed) -ne $packedHash) {
                        throw "Incorrect or incomplete NavigationData\$name.gz"
                    }
                    $packed.Position = 0
                    $gzip = [IO.Compression.GZipStream]::new($packed, [IO.Compression.CompressionMode]::Decompress)
                    try { $gzip.CopyTo($output) } finally { $gzip.Dispose() }
                } finally { $packed.Dispose() }
            }
        } finally { $output.Dispose() }
        Assert-NavigationIndex $temp
        try { [IO.File]::Move($temp, $target) }
        catch { if (![IO.File]::Exists($target)) { throw } }
    } finally {
        if ([IO.File]::Exists($temp)) { [IO.File]::Delete($temp) }
    }
}
Assert-NavigationIndex $target
Write-Output "Verified $target"
