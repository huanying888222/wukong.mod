param(
    [string]$OutDir = "",
    [string]$Fixtures = ""
)
$ErrorActionPreference = 'Stop'
$env:NuGetAudit = 'false'
$env:PYTHONUTF8 = '1'
$here = $PSScriptRoot
$parent = Split-Path -Parent $here
if ([string]::IsNullOrWhiteSpace($OutDir)) { $OutDir = Join-Path $here 'reports\latest' }
$OutDir = [IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
$generated = Join-Path $here 'Generated'
New-Item -ItemType Directory -Path $generated -Force | Out-Null
Get-ChildItem -LiteralPath $generated -Filter '*.g.cs' -File -ErrorAction SilentlyContinue | Remove-Item -Force
& python -X utf8 (Join-Path $parent 'prepare.py') (Join-Path $here 'Snapshot') (Join-Path $generated 'RegistryExtract.g.cs')
if ($LASTEXITCODE -ne 0) { throw 'before prepare.py failed' }
$build = Join-Path $OutDir 'before-build.log'
& dotnet build (Join-Path $here 'BeforeProbe.csproj') -c Release --nologo -v:minimal -p:NuGetAudit=false -p:UseSharedCompilation=false *> $build
if ($LASTEXITCODE -ne 0) { Write-Host "Before build failed log=$build"; Get-Content -LiteralPath $build -Tail 40 -Encoding utf8; exit 4 }
if ([string]::IsNullOrWhiteSpace($Fixtures)) { $Fixtures = Join-Path $parent 'bin\Release\net8.0\fixtures' }
$Fixtures = [IO.Path]::GetFullPath($Fixtures)
if (!(Test-Path -LiteralPath (Join-Path $Fixtures 'hrtf') -PathType Container)) { throw "Missing fixtures: $Fixtures" }
$env:SOUNDMENU_FIXTURES = $Fixtures
$dll = Join-Path $here 'bin\Release\net8.0\BeforeProbe.dll'
$report = Join-Path $OutDir 'BeforeProbe.json'
$console = Join-Path $OutDir 'before-console.log'
& dotnet $dll --out $report *> $console
$code = $LASTEXITCODE
Get-Content -LiteralPath $console -Encoding utf8 | Write-Output
Write-Host "before_report=$report"
exit $code
