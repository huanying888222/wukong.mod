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
if ([string]::IsNullOrWhiteSpace($BuildRoot)) { $BuildRoot = Join-Path $toolDir "reports\native-check-build" }
$ModRoot = [IO.Path]::GetFullPath($ModRoot)
$ReportRoot = [IO.Path]::GetFullPath($ReportRoot)
$BuildRoot = [IO.Path]::GetFullPath($BuildRoot)
New-Item -ItemType Directory -Force -Path $BuildRoot | Out-Null
Get-ChildItem -LiteralPath $toolDir -File | Where-Object { $_.Extension -in @(".cs", ".csproj", ".ps1") } |
    ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $BuildRoot $_.Name) -Force }
& (Join-Path $toolDir "MenuSource.ps1") $ModRoot $BuildRoot
$project = Join-Path $BuildRoot "BindingNativeCheck.csproj"
$buildLog = Join-Path $BuildRoot "build.log"
dotnet build $project -c Release --nologo -v:minimal "-p:ModRoot=$ModRoot" -p:NuGetAudit=false -p:UseSharedCompilation=false *> $buildLog
if ($LASTEXITCODE -ne 0) {
    Write-Output "BindingNativeCheck 编译失败，退出码 $LASTEXITCODE；日志 $buildLog"
    Get-Content -LiteralPath $buildLog -Tail 100
    exit 4
}
$dll = Join-Path $BuildRoot "bin\Release\net8.0\BindingNativeCheck.dll"
Write-Output "工具构建目录：$BuildRoot"
Write-Output "工具 DLL：$dll"
if ($SourceOnly) { exit 0 }
$programArgs = @("--root", $ModRoot, "--report-root", $ReportRoot) + $ForwardArgs
& dotnet $dll @programArgs
exit $LASTEXITCODE
