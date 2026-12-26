param(
  [string]$ModRoot = "",
  [switch]$Wired,
  [string]$BuildRoot = "",
  [switch]$SourceOnly,
  [Parameter(ValueFromRemainingArguments=$true)][string[]]$ForwardArgs = @()
)
$ErrorActionPreference = 'Stop'
$toolDir = $PSScriptRoot
$repo = Split-Path -Parent (Split-Path -Parent $toolDir)
if ([string]::IsNullOrWhiteSpace($ModRoot)) { $ModRoot = Join-Path $repo 'csharp\WkAccess' }
$mode = if ($Wired) { 'wired' } else { 'core' }
if ([string]::IsNullOrWhiteSpace($BuildRoot)) { $BuildRoot = Join-Path $repo ('_scanlanding-work\' + $mode) }
$ModRoot = [IO.Path]::GetFullPath($ModRoot)
$BuildRoot = [IO.Path]::GetFullPath($BuildRoot)
$reports = Join-Path $toolDir 'reports'
$project = Join-Path $toolDir 'ScanLandingCheck.csproj'
foreach ($part in 'bin','obj') {
  $target = Join-Path $BuildRoot $part
  if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force }
}
New-Item -ItemType Directory -Force -Path $BuildRoot,$reports | Out-Null
$buildLog = Join-Path $BuildRoot 'build.log'
$argsBuild = @('build',$project,'-c','Release','--nologo','-v:minimal',"-p:ModRoot=$ModRoot","-p:Wired=$($Wired.ToString().ToLowerInvariant())","-p:BuildRoot=$BuildRoot",'-p:NuGetAudit=false','-p:UseSharedCompilation=false')
& dotnet @argsBuild *> $buildLog
if ($LASTEXITCODE -ne 0) {
  Write-Output "ScanLandingCheck build failed exit=$LASTEXITCODE log=$buildLog"
  Get-Content -LiteralPath $buildLog -Tail 80
  exit 4
}
$dll = Join-Path $BuildRoot 'bin\Release\net8.0\ScanLandingCheck.dll'
if (-not (Test-Path -LiteralPath $dll)) { Write-Output 'missing freshly built ScanLandingCheck.dll'; exit 4 }
if ($SourceOnly) { Write-Output "build-ok $buildLog"; exit 0 }
$runArgs = @('--repo',$repo,'--mod-root',$ModRoot,'--report-root',$reports,'--mode',$mode) + $ForwardArgs
& dotnet $dll @runArgs
exit $LASTEXITCODE
