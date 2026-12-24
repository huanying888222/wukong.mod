param(
    [ValidateSet("baseline", "migrated")]
    [string]$Mode = "migrated",
    [string]$ModRoot = ""
)

$ErrorActionPreference = "Stop"
$toolDir = $PSScriptRoot
$repo = Split-Path -Parent (Split-Path -Parent $toolDir)
if ([string]::IsNullOrWhiteSpace($ModRoot)) {
    $ModRoot = Join-Path $repo "csharp\WkAccess"
}
$ModRoot = [IO.Path]::GetFullPath($ModRoot)

$project = Join-Path $toolDir "BenchMarkSpeechCheck.csproj"
$historical = $Mode -eq 'baseline' -and (Test-Path -LiteralPath (Join-Path $ModRoot 'BM\UI\BenchMarkAnnouncer.cs'))
dotnet build $project "-p:HistoricalBench=$historical" -c Release --nologo -v:minimal "-p:ModRoot=$ModRoot" -p:NuGetAudit=false
if ($LASTEXITCODE -ne 0) {
    Write-Output "BenchMarkSpeechCheck 编译失败，退出码 $LASTEXITCODE"
    exit 4
}

$dll = Join-Path $toolDir "bin\Release\net8.0\BenchMarkSpeechCheck.dll"
dotnet $dll --mode $Mode --root $ModRoot
exit $LASTEXITCODE
