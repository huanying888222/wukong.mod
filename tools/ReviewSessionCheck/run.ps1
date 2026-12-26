param(
    [string]$RunName = ("run-" + (Get-Date -Format "yyyyMMdd-HHmmss") + "-" + [guid]::NewGuid().ToString("N").Substring(0,8)),
    [string]$ModRoot = "",
    [string]$ReportRoot = ""
)

$ErrorActionPreference = "Stop"
$tool = [System.IO.Path]::GetFullPath($PSScriptRoot)
$root = [System.IO.Path]::GetFullPath((Join-Path $tool "..\.."))
if ([string]::IsNullOrWhiteSpace($ModRoot)) { $ModRoot = Join-Path $root "csharp\WkAccess" }
$ModRoot = (Resolve-Path -LiteralPath $ModRoot).Path
if ([string]::IsNullOrWhiteSpace($ReportRoot)) { $ReportRoot = Join-Path $tool "reports" }
$ReportRoot = [System.IO.Path]::GetFullPath($ReportRoot)
if ($RunName -notmatch '^[A-Za-z0-9_-]+$') { Write-Host "Invalid run name"; exit 4 }
$runRoot = [System.IO.Path]::GetFullPath((Join-Path $ReportRoot $RunName))
New-Item -ItemType Directory -Force -Path $ReportRoot | Out-Null
if (Test-Path -LiteralPath $runRoot) { Write-Host "Report exists: $runRoot"; exit 4 }
try { New-Item -ItemType Directory -Path $runRoot | Out-Null } catch { Write-Host $_; exit 4 }

function Get-Inputs {
    $projects = @("ReviewSessionCheck.csproj","variants\HistoryVariant\HistoryVariant.csproj","LegacyAppDomainProbe\LegacyAppDomainProbe.csproj")
    $sources = foreach ($project in $projects) {
        $path = Join-Path $tool $project
        $path
        $doc = [xml][IO.File]::ReadAllText($path)
        foreach ($node in $doc.SelectNodes('//Compile[@Include]')) {
            $src = $node.GetAttribute('Include')
            if ($src.StartsWith('$(ModRoot)\')) { Join-Path $ModRoot $src.Substring(11) }
        }
        Get-ChildItem -LiteralPath (Split-Path $path) -File -Filter '*.cs' | ForEach-Object { $_.FullName }
    }
    $sources += @((Join-Path $tool 'cases.txt'),(Join-Path $tool 'run.ps1'))
    foreach ($file in ($sources | Sort-Object -Unique)) {
        if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing source: $file" }
        $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
        "$hash  $file"
    }
}
try {
    $inputsBefore = @(Get-Inputs)
    $inputsBefore | Set-Content -LiteralPath (Join-Path $runRoot 'inputs.sha256') -Encoding UTF8
} catch { Write-Host $_; exit 4 }

$common = @("--nologo", "-v", "minimal", "-p:NuGetAudit=false", "-p:UseSharedCompilation=false", "-p:ModRoot=$ModRoot")

function Invoke-Build([string]$project, [string[]]$extra, [string]$log) {
    & dotnet build $project @extra @common *> $log
    return $LASTEXITCODE
}

# 1) Two real SpeechHistory copies with different assembly identities in one process.
$vroot = Join-Path $runRoot "variants"
$variantDll = @{}
foreach ($side in @("A", "B")) {
    $name = "HistoryVariant$side"
    $vo = Join-Path $vroot $side
    New-Item -ItemType Directory -Force -Path $vo | Out-Null
    $proj = Join-Path $tool "variants\HistoryVariant\HistoryVariant.csproj"
    $log = Join-Path $runRoot ("build-variant-" + $side + ".log")
    $ec = Invoke-Build $proj @("-c", "Release", "-t:Rebuild", "-p:VariantAssembly=$name", "-p:OutDir=$vo\") $log
    "exit_code=$ec" | Set-Content -LiteralPath (Join-Path $runRoot ("build-variant-" + $side + ".exit.txt")) -Encoding ascii
    if ($ec -ne 0) { Write-Host "variant build $side failed exit=$ec log=$log"; exit 4 }
    $dll = Join-Path $vo ($name + ".dll")
    if (!(Test-Path -LiteralPath $dll)) { Write-Host "variant dll missing: $dll"; exit 4 }
    $variantDll[$side] = $dll
}

# 2) net472 probe with real AppDomain.CreateDomain, linking production SpeechHistory.cs only.
$legacyProj = Join-Path $tool "LegacyAppDomainProbe\LegacyAppDomainProbe.csproj"
$legacyLog = Join-Path $runRoot "build-legacy-domain-probe.log"
$ec = Invoke-Build $legacyProj @("-c", "Release", "-t:Rebuild") $legacyLog
"exit_code=$ec" | Set-Content -LiteralPath (Join-Path $runRoot "build-legacy-domain-probe.exit.txt") -Encoding ascii
if ($ec -ne 0) { Write-Host "legacy domain probe build failed exit=$ec log=$legacyLog"; exit 4 }
$legacyExe = Join-Path $tool "LegacyAppDomainProbe\bin\Release\net472\DomainTest.exe"
if (!(Test-Path -LiteralPath $legacyExe)) { Write-Host "legacy domain probe exe missing: $legacyExe"; exit 4 }
$domainReport = Join-Path $runRoot "cross-domain-report.txt"
& $legacyExe (Join-Path $runRoot "cross-domain-work") *> $domainReport
$domainExit = $LASTEXITCODE
"exit_code=$domainExit" | Set-Content -LiteralPath (Join-Path $runRoot "cross-domain.exit.txt") -Encoding ascii
Write-Host "cross-domain probe exit=$domainExit report=$domainReport"

# 3) Doubles live only in this test project; production sources are linked through ModRoot.
$mainLog = Join-Path $runRoot "build-main.log"
$mainProj = Join-Path $tool "ReviewSessionCheck.csproj"
$buildExit = Invoke-Build $mainProj @("-c", "Release", "-t:Rebuild") $mainLog
"exit_code=$buildExit" | Set-Content -LiteralPath (Join-Path $runRoot "build-main.exit.txt") -Encoding ascii
if ($buildExit -ne 0) { Write-Host "main harness build failed exit=$buildExit log=$mainLog"; exit 4 }
$mainDll = Join-Path $tool "bin\Release\net8.0\ReviewSessionCheck.dll"
if (!(Test-Path -LiteralPath $mainDll)) { Write-Host "main dll missing: $mainDll"; exit 4 }

# 4) Run behavioral tests; H08 starts this same executable as its own fresh-process child.
$env:REVIEW_SESSION_WORK = Join-Path $runRoot "work"
$env:REVIEW_SESSION_REPORT = Join-Path $runRoot "report.txt"
$env:REVIEW_SESSION_VARIANT_A = $variantDll["A"]
$env:REVIEW_SESSION_VARIANT_B = $variantDll["B"]
$env:REVIEW_SESSION_DOMAIN_REPORT = $domainReport
$console = Join-Path $runRoot "console.log"
& dotnet $mainDll *> $console
$mainExit = $LASTEXITCODE
"main_exit=$mainExit" | Set-Content -LiteralPath (Join-Path $runRoot "main.exit.txt") -Encoding ascii
if (!(Test-Path -LiteralPath $env:REVIEW_SESSION_REPORT -PathType Leaf)) { exit 4 }
Get-Content -LiteralPath $env:REVIEW_SESSION_REPORT -Encoding UTF8 | Select-String '^passed=|^\[FAIL\]'
Write-Host "RUN_ROOT=$runRoot"
if ($domainExit -ne 0) { Write-Host "cross-domain probe failed exit=$domainExit"; exit 4 }
try {
    $after = @(Get-Inputs)
    if (Compare-Object $inputsBefore $after) { throw "Inputs changed during run" }
    $cases = @(Get-Content -LiteralPath $env:REVIEW_SESSION_REPORT -Encoding UTF8 | Where-Object { $_ -match '^\[(PASS|FAIL)\] ' })
    $ids = @($cases | ForEach-Object { ($_ -split ' ')[1] } | Sort-Object -Unique)
    $expected = @(Get-Content -LiteralPath (Join-Path $tool 'cases.txt') -Encoding UTF8)
    if ($cases.Count -ne 68 -or $ids.Count -ne 68 -or (Compare-Object $ids $expected)) { throw "Unexpected or incomplete case list" }
    $failed = @($cases | Where-Object { $_ -match '^\[FAIL\]' })
    if ($mainExit -eq 1 -and $failed.Count -gt 0) { exit 1 }
    if ($mainExit -ne 0 -or $failed.Count -ne 0) { throw "Unexpected test result" }
} catch { Write-Host $_; exit 4 }
exit 0
