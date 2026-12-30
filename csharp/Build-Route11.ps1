#requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $GameBinary,
    [ValidateRange(0,10)] [int] $Rounds = 0
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$project = Join-Path $PSScriptRoot 'WkAccess'
$scratch = Join-Path $PSScriptRoot '.route11'
$loader = Join-Path $scratch 'CSharpLoader'
$archive = Join-Path $PSScriptRoot '..\test-build\route11\Runtime.zip'
& (Join-Path $PSScriptRoot 'Prepare-References.ps1') -GameBinary $GameBinary
& (Join-Path $PSScriptRoot 'Prepare-Surfaces.ps1')

if ($Rounds -eq 0) {
    & dotnet build (Join-Path $project 'WkAccess.csproj') -c Release -p:Stable=true "-p:GameFolder=$scratch\NoDeploy" -warnaserror
    if ($LASTEXITCODE) { throw "Build failed ($LASTEXITCODE)" }
    return
}

# Compare the compiled assembly with both the SDK and shipped loader contracts.
# Extract only these named references, never game files or user settings.
if ((Get-FileHash -LiteralPath $archive).Hash -cne 'EE639D930726635C6748641F7550430551AC8A74DFA0C269E6B243CC868FC101') {
    throw 'Unexpected test runtime. Check the downloaded branch.'
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
foreach ($folder in $scratch,$loader) {
    if ([IO.Directory]::CreateDirectory($folder).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "Refusing a linked directory: $folder"
    }
}
$zip = [IO.Compression.ZipFile]::OpenRead($archive)
try {
    foreach ($name in 'Mono.Cecil.dll','CSharpModBase.dll','0Harmony.dll') {
        $entry = $zip.GetEntry("CSharpLoader/$name")
        $path = Join-Path $loader $name
        $stream = $entry.Open()
        $sha = [Security.Cryptography.SHA256]::Create()
        try { $expected = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','') }
        finally { $sha.Dispose(); $stream.Dispose() }
        if (![IO.File]::Exists($path)) { [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$path,$false) }
        if ((Get-FileHash -LiteralPath $path).Hash -cne $expected) { throw "Loader mismatch: $path" }
    }
} finally { $zip.Dispose() }
$previous = $env:WK_TEST_DROP_ROWS
try {
    if (!$previous) { $env:WK_TEST_DROP_ROWS = Join-Path $PSScriptRoot 'tests\Loader\drop-fixture.tsv' }
    & (Join-Path $PSScriptRoot 'tests\Test-Integration.ps1') -GameBinary $GameBinary -Loader $loader -Rounds $Rounds
} finally { $env:WK_TEST_DROP_ROWS = $previous }
