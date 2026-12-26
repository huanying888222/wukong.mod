param(
    [string]$ModRoot = "",
    [string]$ReportDir = "",
    [Parameter(ValueFromRemainingArguments = $true)][string[]]$Rest
)

$ErrorActionPreference = "Stop"
trap { Write-Output $_.Exception.Message; exit 4 }
$toolDir = $PSScriptRoot
$repo = Split-Path -Parent (Split-Path -Parent $toolDir)
if ([string]::IsNullOrWhiteSpace($ModRoot)) { $ModRoot = Join-Path $repo "csharp\WkAccess" }
$ModRoot = [IO.Path]::GetFullPath($ModRoot)
if ([string]::IsNullOrWhiteSpace($ReportDir)) { $ReportDir = Join-Path $toolDir ("reports\" + (Get-Date -Format "yyyyMMdd-HHmmss")) }
$ReportDir = [IO.Path]::GetFullPath($ReportDir)
New-Item -ItemType Directory -Force -Path $ReportDir | Out-Null
$project = Join-Path $toolDir "ModBindingCoreCheck.csproj"
$scratch = Join-Path $toolDir ("obj\run-" + [guid]::NewGuid().ToString("N"))
$out = Join-Path $scratch "out"
New-Item -ItemType Directory -Path $out -Force | Out-Null
$env:NUGET_AUDIT = "false"
$env:PSModulePath = "$env:SystemRoot\System32\WindowsPowerShell\v1.0\Modules;" + $env:PSModulePath
dotnet build $project -c Release --nologo "-p:ModRoot=$ModRoot" -p:NuGetAudit=false -p:UseSharedCompilation=false "-p:OutputPath=$out\" "-p:IntermediateOutputPath=$scratch\build\" "-p:MSBuildProjectExtensionsPath=$scratch\restore\" *> (Join-Path $scratch "build.log")
if ($LASTEXITCODE -ne 0) {
    Write-Output "ModBindingCoreCheck build failed, exit=$LASTEXITCODE, log=$(Join-Path $scratch 'build.log')"
    Get-Content -LiteralPath (Join-Path $scratch "build.log") -Tail 80
    exit 4
}
$dll = Join-Path $out "ModBindingCoreCheck.dll"
& dotnet $dll --mod-root $ModRoot --report-dir $ReportDir @Rest
exit $LASTEXITCODE
