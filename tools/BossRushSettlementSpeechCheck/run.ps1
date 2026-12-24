param(
    [ValidateSet("baseline", "migrated")]
    [string]$Mode = "migrated",
    [string]$ModRoot = "",
    [string]$ReportRoot = ""
)

$ErrorActionPreference = "Stop"
$toolDir = $PSScriptRoot
$repo = Split-Path -Parent (Split-Path -Parent $toolDir)
if ([string]::IsNullOrWhiteSpace($ModRoot)) { $ModRoot = Join-Path $repo "csharp\WkAccess" }
if ([string]::IsNullOrWhiteSpace($ReportRoot)) { $ReportRoot = Join-Path $toolDir "reports" }
$ModRoot = [IO.Path]::GetFullPath($ModRoot)
$ReportRoot = [IO.Path]::GetFullPath($ReportRoot)

$buildRoot = Join-Path ([IO.Path]::GetTempPath()) ("WkBossRushBuild-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $buildRoot -Force | Out-Null
Get-ChildItem -LiteralPath $toolDir -File | Where-Object { $_.Extension -in @(".cs", ".csproj", ".ps1") } |
    ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $buildRoot $_.Name) -Force }

$project = Join-Path $buildRoot "BossRushSettlementSpeechCheck.csproj"
$buildLog = Join-Path $buildRoot "build.log"
dotnet build $project -c Release --nologo -v:minimal "-p:ModRoot=$ModRoot" -p:NuGetAudit=false -p:UseSharedCompilation=false *> $buildLog
if ($LASTEXITCODE -ne 0) {
    Write-Output "BossRushSettlementSpeechCheck 编译失败，退出码 $LASTEXITCODE；日志 $buildLog"
    Get-Content -LiteralPath $buildLog -Tail 60
    exit 4
}

$dll = Join-Path $buildRoot "bin\Release\net8.0\BossRushSettlementSpeechCheck.dll"
Write-Output "工具构建目录：$buildRoot"
Write-Output "工具 DLL：$dll"
dotnet $dll --mode $Mode --root $ModRoot --report-root $ReportRoot
exit $LASTEXITCODE