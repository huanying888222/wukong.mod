param(
    [string]$Only = "",
    [string]$Report = "",
    [string]$Json = "",
    [switch]$SkipStage,
    [switch]$SkipBuild
)
$ErrorActionPreference = 'Stop'
$env:PYTHONUTF8 = '1'
$env:NuGetAudit = 'false'
$env:PSModulePath = "$env:SystemRoot\System32\WindowsPowerShell\v1.0\Modules;" + $env:PSModulePath
$tool = $PSScriptRoot
$root = (Resolve-Path (Join-Path $tool '..\..')).Path
$out = Join-Path $tool 'out'
New-Item -ItemType Directory -Force -Path $out | Out-Null
if (!$Report) { $Report = Join-Path $out 'NarrationCheck-report.txt' }
if (!$Json) { $Json = Join-Path $out 'NarrationCheck-result.json' }
$buildLog = Join-Path $out 'build.log'
if (!$SkipBuild) {
    dotnet build (Join-Path $tool 'NarrationCheck.csproj') -c Release -p:NuGetAudit=false -p:UseSharedCompilation=false *> $buildLog
    if ($LASTEXITCODE -ne 0) {
        Get-Content -LiteralPath $buildLog -Encoding utf8 -Tail 40
        throw "NarrationCheck build failed exit=$LASTEXITCODE"
    }
}
$pack = Join-Path $root 'assets\wkad-zh-Hans'
$stage = Join-Path $out 'stage\descriptions'
if (!$SkipStage) {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $stage | Out-Null
    Copy-Item -Path (Join-Path $pack '*') -Exclude 'preview.tsv' -Destination $stage -Force
}
if (!(Test-Path -LiteralPath (Join-Path $stage 'chapters.tsv'))) { throw 'descriptions staging directory is unavailable' }
$dll = Join-Path $tool 'bin\Release\net8.0\NarrationCheck.dll'
if (!(Test-Path -LiteralPath $dll)) { throw 'NarrationCheck.dll has not been built' }
$runArgs = @($dll, '--pack', $pack, '--mod-root', (Join-Path $out 'stage'), '--report', $Report, '--json', $Json)
if ($Only) { $runArgs += @('--only', $Only) }
& dotnet @runArgs *>&1 | Tee-Object -FilePath (Join-Path $out 'console.log')
exit $LASTEXITCODE
