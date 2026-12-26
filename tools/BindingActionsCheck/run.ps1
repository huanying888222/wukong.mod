param(
    [switch]$Wired,
    [string]$ReportRoot = ""
)
$ErrorActionPreference = "Stop"
$tool = [IO.Path]::GetFullPath($PSScriptRoot)
$root = [IO.Path]::GetFullPath((Join-Path $tool "..\.."))
$project = Join-Path $tool "BindingActionsCheck.csproj"
$dll = Join-Path $tool "bin\Release\net8.0\BindingActionsCheck.dll"
if ([string]::IsNullOrWhiteSpace($ReportRoot)) { $ReportRoot = Join-Path $tool "reports" }
$ReportRoot = [IO.Path]::GetFullPath($ReportRoot)
New-Item -ItemType Directory -Force -Path $ReportRoot | Out-Null
$env:NuGetAudit = "false"
$env:PYTHONUTF8 = "1"
$env:PSModulePath = "$env:SystemRoot\System32\WindowsPowerShell\v1.0\Modules;" + $env:PSModulePath

function Build-Harness([string]$modRoot, [string]$label) {
    $modRoot = [IO.Path]::GetFullPath($modRoot)
    if (!(Test-Path -LiteralPath $modRoot -PathType Container)) { throw "ModRoot missing: $modRoot" }
    $log = Join-Path $ReportRoot "$label-build.log"
    & dotnet build $project -c Release -t:Rebuild --nologo -v:minimal "-p:ModRoot=$modRoot" -p:NuGetAudit=false -p:UseSharedCompilation=false *> $log
    if ($LASTEXITCODE -ne 0) { throw "Harness build failed ($label), exit=$LASTEXITCODE log=$log" }
    if (!(Test-Path -LiteralPath $dll -PathType Leaf)) { throw "Harness DLL missing after $label build" }
}

function Run-Harness([string]$mode, [string]$name) {
    $report = Join-Path $ReportRoot "$name.json"
    $log = Join-Path $ReportRoot "$name-run.log"
    & dotnet $dll --mode $mode --report $report *> $log
    $code = $LASTEXITCODE
    $obj = Get-Content -LiteralPath $report -Raw -Encoding utf8 | ConvertFrom-Json
    Write-Host ("{0}: cases={1} passed={2} failed={3} skipped={4} checks={5} autoInstalled={6} exit={7}" -f $name,$obj.results.Count,$obj.passed,$obj.failed,$obj.skipped,$obj.checks,$obj.autoInstalled,$code)
    if ($code -ne 0 -or $obj.failed -ne 0) { throw "BindingActionsCheck failed ($name) exit=$code report=$report" }
}

$main = Join-Path $root "csharp\WkAccess"
Build-Harness $main "main"
Run-Harness "mirror" "joint-after"
exit 0
