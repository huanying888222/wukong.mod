param(
    [string]$ModRoot = "",
    [string]$WiredRoot = "",
    [string]$OutDir = "",
    [string]$BuildRoot = "",
    [switch]$CoreOnly,
    [switch]$WiredOnly
)
$ErrorActionPreference = "Stop"
trap { Write-Output ("BindingContextCheck: " + $_.Exception.Message); exit 4 }
$env:NuGetAudit = "false"
$here = $PSScriptRoot
$repo = [IO.Path]::GetFullPath((Join-Path $here "..\.."))
if ([string]::IsNullOrWhiteSpace($ModRoot)) { $ModRoot = Join-Path $repo "csharp\WkAccess" }
if ([string]::IsNullOrWhiteSpace($WiredRoot)) { $WiredRoot = $ModRoot }
$ModRoot = [IO.Path]::GetFullPath($ModRoot)
$WiredRoot = [IO.Path]::GetFullPath($WiredRoot)
$token = (Get-Date -Format "yyyyMMdd-HHmmss") + "-" + [guid]::NewGuid().ToString("N").Substring(0,8)
if ([string]::IsNullOrWhiteSpace($OutDir)) { $OutDir = Join-Path $here ("reports\run-" + $token) }
if ([string]::IsNullOrWhiteSpace($BuildRoot)) { $BuildRoot = Join-Path $here ("reports\bc-run\" + $token) }
$OutDir = [IO.Path]::GetFullPath($OutDir)
$BuildRoot = [IO.Path]::GetFullPath($BuildRoot)
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$project = Join-Path $here "BindingContextCheck.csproj"
$scheduleFile = @(Get-ChildItem -LiteralPath $here -Filter "*.tsv" -File | Where-Object { $_.Name -notmatch '^[\x00-\x7F]+$' -and $_.Length -gt 8000 } | Select-Object -First 1)
if ($scheduleFile.Count -eq 0) { throw "missing action schedule TSV at Context root" }
$schedule = $scheduleFile[0].FullName

$modes = New-Object System.Collections.ArrayList
if (!$WiredOnly) { [void]$modes.Add("core") }
if (!$CoreOnly) {
    if (Test-Path -LiteralPath $WiredRoot -PathType Container) { [void]$modes.Add("wired") }
    elseif ($WiredOnly) { throw ("missing wired source root: " + $WiredRoot) }
    else { Write-Output ("wired skipped: no mirror at " + $WiredRoot) }
}

$summary = New-Object System.Collections.ArrayList
$overall = 0
foreach ($mode in $modes) {
    $root = if ($mode -eq "core") { $ModRoot } else { $WiredRoot }
    if (!(Test-Path -LiteralPath (Join-Path $root "A11yMod\BindingScene.cs") -PathType Leaf)) { throw ("missing production source: " + $root) }
    $br = Join-Path $BuildRoot $mode
    New-Item -ItemType Directory -Force -Path $br | Out-Null
    $buildLog = Join-Path $OutDir ("build-" + $mode + ".log")
    $console = Join-Path $OutDir ("console-" + $mode + ".log")
    $report = Join-Path $OutDir ("BindingContextCheck-" + $mode + ".json")
    $matrix = Join-Path $OutDir ("scene-matrix-" + $mode + ".tsv")
    $buildArgs = @("build", $project, "-t:Rebuild", "-c", "Release", "--nologo", "-v:minimal",
        "-p:ModRoot=$root", "-p:BuildRoot=$br", "-p:NuGetAudit=false", "-p:UseSharedCompilation=false")
    if ($mode -eq "wired") { $buildArgs += "-p:Wired=true" }
    & dotnet @buildArgs *> $buildLog
    $buildCode = $LASTEXITCODE
    if ($buildCode -ne 0) {
        Write-Output ("BindingContextCheck " + $mode + " build failed exit=" + $buildCode + " log=" + $buildLog)
        Get-Content -LiteralPath $buildLog -Encoding UTF8 -Tail 40 | Write-Output
        exit 4
    }
    $dll = Join-Path $br "bin\net8.0\BindingContextCheck.dll"
    if (!(Test-Path -LiteralPath $dll -PathType Leaf)) { throw ("fresh harness dll missing: " + $dll) }
    & dotnet $dll --mode $mode --mod-root $root --report $report --schedule $schedule --matrix $matrix *> $console
    $code = $LASTEXITCODE
    Get-Content -LiteralPath $console -Encoding UTF8 | Write-Output
    $short = "no report"
    if (Test-Path -LiteralPath $report -PathType Leaf) {
        $r = Get-Content -LiteralPath $report -Raw -Encoding UTF8 | ConvertFrom-Json
        $short = ("mode={0} cases={1} checks={2} passed={3} failed={4} exit={5}" -f $r.mode, @($r.cases).Count, $r.checks, $r.passed, $r.failed, $r.exitCode)
    }
    Write-Output ("BindingContextCheck " + $mode + " build_exit=" + $buildCode + " dll_sha256=" + (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash.ToLowerInvariant() + " report=" + $report + " | " + $short)
    [void]$summary.Add("$mode exit=$code $short")
    if ($code -ne 0 -and $overall -eq 0) { $overall = $code }
}
$summary | Set-Content -LiteralPath (Join-Path $OutDir "summary.txt") -Encoding UTF8
exit $overall
