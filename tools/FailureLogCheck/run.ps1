param(
    [string]$FailureLogSource = "",
    [string]$Out = "",
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$toolDir = $PSScriptRoot
$repo = Split-Path -Parent (Split-Path -Parent $toolDir)
if ([string]::IsNullOrWhiteSpace($FailureLogSource)) {
    $FailureLogSource = Join-Path $repo 'csharp\WkAccess\A11y\FailureLog.cs'
}
$FailureLogSource = [IO.Path]::GetFullPath($FailureLogSource)
$project = Join-Path $toolDir 'FailureLogCheck.csproj'
$dll = Join-Path $toolDir 'bin\Release\net8.0\FailureLogCheck.dll'
$buildLog = Join-Path ([IO.Path]::GetTempPath()) ('failurelogcheck-build-' + [guid]::NewGuid().ToString('N') + '.log')
if (-not $SkipBuild) {
    if (Test-Path -LiteralPath $dll) { Remove-Item -LiteralPath $dll -Force }
    & dotnet build $project -c Release --nologo -p:NuGetAudit=false "-p:FailureLogSource=$FailureLogSource" *> $buildLog
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $dll)) {
        Write-Host "构建失败，日志=$buildLog" -ForegroundColor Red
        exit 4
    }
}
if ([string]::IsNullOrWhiteSpace($Out)) {
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $suffix = [guid]::NewGuid().ToString('N').Substring(0, 8)
    $Out = Join-Path $toolDir "reports\$stamp-$suffix\故障日志检查报告.txt"
}
& dotnet $dll --repo $repo --source $FailureLogSource --out $Out
exit $LASTEXITCODE
