#requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateNotNullOrEmpty()][string]$Destination)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$modPrefix = 'CSharpLoader/Mods/WkAccess/'

function Get-TestBuildHash([string] $Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $file = [IO.File]::OpenRead($Path)
    try { return [BitConverter]::ToString($sha.ComputeHash($file)).Replace('-', '') }
    finally { $file.Dispose(); $sha.Dispose() }
}

function Assert-EmptyTestFolder([string] $Path) {
    if ($Path -notmatch '^[a-zA-Z]:[\\/]' -or $Path.Substring(2).Contains(':')) {
        throw 'Choose an absolute local drive path for the empty output folder.'
    }
    $full = [IO.Path]::GetFullPath($Path).TrimEnd('\','/')
    if ($full.Length -le 3 -or $full.EndsWith('.') -or $full.EndsWith(' ')) {
        throw 'Do not use a drive root or an ambiguous folder name.'
    }
    if ([IO.File]::Exists($full) -or ([IO.Directory]::Exists($full) -and [IO.Directory]::GetFileSystemEntries($full).Length)) {
        throw "Output folder must be empty. Never choose a game folder: $full"
    }
    $parent = [IO.Directory]::GetParent($full)
    if (!$parent -or !$parent.Exists) { throw 'Create the parent folder first.' }
    for ($dir = [IO.DirectoryInfo]::new($full); $null -ne $dir; $dir = $dir.Parent) {
        if ($dir.Exists -and (($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            [IO.File]::Exists((Join-Path $dir.FullName 'b1.exe')) -or
            [IO.File]::Exists((Join-Path $dir.FullName 'b1\Binaries\Win64\b1-Win64-Shipping.exe')))) {
            throw "Use a normal empty folder outside the game: $full"
        }
    }
    return $full
}

# GitHub archives use LF while a Windows checkout can use CRLF. Reproduce
# the verified Windows bytes only for the specific plain text game data.
function Copy-TestBuildFile([string] $Relative, [string] $OutFile, [string] $Expected) {
    if (!$Relative.Contains('/')) { $source = "csharp/WkAccess/runtime/$Relative" }
    elseif ($Relative.StartsWith($modPrefix)) {
        $leaf = $Relative.Substring($modPrefix.Length)
        if ($leaf.StartsWith('descriptions/')) { $source = 'assets/wkad-zh-Hans/' + $leaf.Substring(13) }
        elseif ($leaf.StartsWith('hrtf/')) { $source = 'tools/soundtest2/thirdparty/MITfull/elev0/' + $leaf.Substring(5) }
        else { $source = "csharp/WkAccess/$leaf" }
    }
    else { throw "Missing loader dependency: $Relative" }
    $from = Join-Path $repo $source
    if (($source -match '\.(json|conf)$') -and (Get-TestBuildHash $from) -cne $Expected) {
        # Use a byte-preserving single-byte encoding. No BOM conversion.
        $latin = [Text.Encoding]::GetEncoding(28591)
        $text = $latin.GetString([IO.File]::ReadAllBytes($from))
        $data = $latin.GetBytes([Regex]::Replace($text, '\r?\n', [string][char]13+[char]10))
        $target = [IO.File]::Open($OutFile, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
        try { $target.Write($data, 0, $data.Length) } finally { $target.Dispose() }
    }
    else { [IO.File]::Copy($from, $OutFile, $false) }
}

$output = Assert-EmptyTestFolder $Destination
$archive = Join-Path $PSScriptRoot 'Runtime.zip'
if ((Get-TestBuildHash $archive) -cne 'EE639D930726635C6748641F7550430551AC8A74DFA0C269E6B243CC868FC101') {
    throw 'Incomplete or mismatched route11 runtime archive.'
}
$rows = [IO.File]::ReadAllLines((Join-Path $PSScriptRoot 'Files.sha256'), [Text.Encoding]::ASCII)
$sha = [Security.Cryptography.SHA256]::Create()
try {
    $text = ($rows -join [char]10) + [char]10
    $manifest = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::ASCII.GetBytes($text))).Replace('-', '')
} finally { $sha.Dispose() }
if ($manifest -cne '94ED297B3D69B0E6BAFB7FE90A26E37C45EB155C918F04E9E7BDDBBA5090B958' -or $rows.Length -ne 861) {
    throw 'Incomplete or mismatched route11 file manifest.'
}

# This only materializes the local map in the source checkout. No game
# directory, command-line option or personal configuration is modified.
& (Join-Path $repo 'csharp\Prepare-Surfaces.ps1')
Add-Type -AssemblyName System.IO.Compression.FileSystem
$loader = [IO.Compression.ZipFile]::OpenRead($archive)
try {
    $base = Join-Path $output 'b1\Binaries\Win64'
    if ($loader.Entries.Count -ne 15) { throw 'Unexpected runtime file count.' }
    foreach ($row in $rows) {
        if ($row -cnotmatch '^([0-9A-F]{64})  ([A-Za-z0-9_.-]+(?:/[A-Za-z0-9_.-]+)*)$' -or $Matches[2].Contains('..')) {
            throw 'Invalid file list.'
        }
        $expected, $relative = $Matches[1], $Matches[2]
        $path = [IO.Path]::GetFullPath((Join-Path $base $relative))
        if (!$path.StartsWith($base + '\', [StringComparison]::OrdinalIgnoreCase)) { throw $relative }
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
        $entry = $loader.GetEntry($relative)
        if ($null -ne $entry) { [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $path, $false) }
        else { Copy-TestBuildFile $relative $path $expected }
        if ((Get-TestBuildHash $path) -cne $expected) { throw "File mismatch: $relative" }
    }
} finally { $loader.Dispose() }

$notices = Join-Path $output 'licenses'
[void][IO.Directory]::CreateDirectory($notices)
[IO.File]::Copy((Join-Path $repo 'LICENSE'), (Join-Path $notices 'WkAccess-LICENSE.txt'), $false)
foreach ($source in @((Join-Path $repo 'csharp\WkAccess\runtime\licenses'), (Join-Path $PSScriptRoot 'licenses'))) {
    foreach ($file in [IO.Directory]::GetFiles($source,'*.txt')) {
        [IO.File]::Copy($file, (Join-Path $notices ([IO.Path]::GetFileName($file))), $false)
    }
}
Write-Output "WkAccess route11. Verified $($rows.Length) files. Package ready in $output"
