param(
    [string]$ModRoot = "",
    [string]$ReportRoot = "",
    [string]$BuildRoot = "",
    [switch]$SourceOnly,
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$ForwardArgs = @()
)

$ErrorActionPreference = "Stop"
trap { Write-Output $_.Exception.Message; exit 4 }
$toolDir = $PSScriptRoot
$repo = Split-Path -Parent (Split-Path -Parent $toolDir)
if ([string]::IsNullOrWhiteSpace($ModRoot)) { $ModRoot = Join-Path $repo "csharp\WkAccess" }
if ([string]::IsNullOrWhiteSpace($ReportRoot)) { $ReportRoot = Join-Path $toolDir "reports" }
if ([string]::IsNullOrWhiteSpace($BuildRoot)) { $BuildRoot = Join-Path $toolDir "reports\hold-build" }
$ModRoot = [IO.Path]::GetFullPath($ModRoot)
$ReportRoot = [IO.Path]::GetFullPath($ReportRoot)
$BuildRoot = [IO.Path]::GetFullPath($BuildRoot)
New-Item -ItemType Directory -Force -Path $BuildRoot | Out-Null

Get-ChildItem -LiteralPath $toolDir -File | Where-Object { $_.Extension -in @(".cs",".csproj",".ps1") } |
    ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $BuildRoot $_.Name) -Force }
$project = Join-Path $BuildRoot "BindingHoldCheck.csproj"
$buildLog = Join-Path $BuildRoot "build.log"
dotnet build $project -c Release --nologo -v:minimal "-p:ModRoot=$ModRoot" -p:NuGetAudit=false -p:UseSharedCompilation=false *> $buildLog
if ($LASTEXITCODE -ne 0) {
    Write-Output "BindingHoldCheck build failed exit=$LASTEXITCODE log=$buildLog"
    Get-Content -LiteralPath $buildLog -Tail 100
    exit 4
}
$dll = Join-Path $BuildRoot "bin\Release\net8.0\BindingHoldCheck.dll"
Write-Output "tool build dir: $BuildRoot"
Write-Output "tool dll: $dll"
if ($SourceOnly) { exit 0 }
$programArgs = @("--root", $ModRoot, "--report-root", $ReportRoot) + $ForwardArgs
& dotnet $dll @programArgs
exit $LASTEXITCODE
