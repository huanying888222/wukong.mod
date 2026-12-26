param(
    [string]$ModRoot = "",
    [string]$OutDir = "",
    [string]$MirrorRoot = "",
    [switch]$Wired,
    [switch]$Rebuild
)
$ErrorActionPreference = 'Stop'
$env:NuGetAudit = 'false'
$here = $PSScriptRoot
$repo = [IO.Path]::GetFullPath((Join-Path $here '..\..'))
if ([string]::IsNullOrWhiteSpace($ModRoot)) { $ModRoot = Join-Path $repo 'csharp\WkAccess' }
$ModRoot = [IO.Path]::GetFullPath($ModRoot)
if (!(Test-Path -LiteralPath (Join-Path $ModRoot 'A11yMod\PageHelpAction.cs') -PathType Leaf)) { throw "Missing PageHelp production root: $ModRoot" }
if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $OutDir = if ($Wired) { Join-Path $here 'out\wired' } else { Join-Path $here 'out\main' }
}
$OutDir = [IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
$project = Join-Path $here 'PageHelpCheck.csproj'
$buildLog = Join-Path $OutDir 'build.log'
$console = Join-Path $OutDir 'console.log'
$report = Join-Path $OutDir 'PageHelpCheck.json'
$buildArgs = @('build', $project, '-c', 'Release', '--nologo', '-v:minimal', "-p:ModRoot=$ModRoot", '-p:NuGetAudit=false', '-p:UseSharedCompilation=false')
if ($Rebuild) { $buildArgs += '-t:Rebuild' }
if ($Wired) {
    if ([string]::IsNullOrWhiteSpace($MirrorRoot)) { $MirrorRoot = Join-Path $repo '_mirror\wired' }
    $MirrorRoot = [IO.Path]::GetFullPath($MirrorRoot)
    $buildArgs += @('-p:IncludeMirrorAdapter=true', "-p:MirrorRoot=$MirrorRoot")
}
& dotnet @buildArgs *> $buildLog
$buildCode = $LASTEXITCODE
if ($buildCode -ne 0) {
    Write-Host "Build failed exit=$buildCode log=$buildLog"
    Get-Content -LiteralPath $buildLog -Encoding utf8 -Tail 40
    exit 4
}
$dll = Join-Path $here 'bin\Release\net8.0\PageHelpCheck.dll'
if (!(Test-Path -LiteralPath $dll -PathType Leaf)) { Write-Host 'Fresh PageHelpCheck.dll missing'; exit 4 }
$env:PAGEHELP_SOURCE_ROOT = $ModRoot
& dotnet $dll --out $report *> $console
$code = $LASTEXITCODE
Get-Content -LiteralPath $console -Encoding utf8 | Write-Output
Write-Host "report=$report build_log=$buildLog dll_sha256=$((Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash.ToLowerInvariant()) build_exit=$buildCode"
exit $code
