param(
    [string]$RunName = ("run-" + (Get-Date -Format "yyyyMMdd-HHmmss") + "-" + [guid]::NewGuid().ToString("N").Substring(0,8)),
    [string]$ModRoot = "",
    [string]$ReportRoot = "",
    [switch]$MirrorWired
)
$ErrorActionPreference = "Stop"
$env:PYTHONUTF8 = "1"
$env:NuGetAudit = "false"
$tool = [IO.Path]::GetFullPath($PSScriptRoot)
$root = [IO.Path]::GetFullPath((Join-Path $tool "..\.."))
if ([string]::IsNullOrWhiteSpace($ModRoot)) { $ModRoot = Join-Path $root "csharp\WkAccess" }
$ModRoot = (Resolve-Path -LiteralPath $ModRoot).Path
if ([string]::IsNullOrWhiteSpace($ReportRoot)) { $ReportRoot = Join-Path $tool "reports" }
$ReportRoot = [IO.Path]::GetFullPath($ReportRoot)
if ($RunName -notmatch '^[A-Za-z0-9_-]+$') { Write-Host "Invalid run name"; exit 4 }
$runRoot = [IO.Path]::GetFullPath((Join-Path $ReportRoot $RunName))
New-Item -ItemType Directory -Force -Path $ReportRoot | Out-Null
if (Test-Path -LiteralPath $runRoot) { Write-Host "Report exists: $runRoot"; exit 4 }
try { New-Item -ItemType Directory -Path $runRoot | Out-Null } catch { Write-Host $_; exit 4 }

function Get-Inputs {
    $proj = Join-Path $tool "ReviewShortcutCheck.csproj"
    $proj
    $doc = [xml][IO.File]::ReadAllText($proj)
    foreach ($node in $doc.SelectNodes('//Compile[@Include]')) {
        $src = $node.GetAttribute('Include')
        if ($src.StartsWith('$(ModRoot)\')) {
            $full = Join-Path $ModRoot $src.Substring(11)
            if (($src.EndsWith('ModBindingCore.MirrorOnly.cs') -or $src.EndsWith('ReviewShortcutBindingAdapter.cs')) -and !(Test-Path -LiteralPath $full)) { continue }
            $full
        }
    }
    Get-ChildItem -LiteralPath $tool -File | Where-Object { $_.Extension -in '.cs','.csproj','.bat','.ps1','.txt' } | ForEach-Object FullName
    foreach ($f in @($proj)) { }
}
function Get-InputHashes {
    $result = foreach ($f in @(Get-Inputs | Sort-Object -Unique)) {
        if (!(Test-Path -LiteralPath $f -PathType Leaf)) { throw "Missing input: $f" }
        $hash = (Get-FileHash -LiteralPath $f -Algorithm SHA256).Hash
        "$hash  $f"
    }
    return @($result)
}
try {
    $lines = @(Get-InputHashes)
    $lines | Set-Content -LiteralPath (Join-Path $runRoot 'inputs.sha256') -Encoding utf8
} catch { Write-Host $_; exit 4 }

$log = Join-Path $runRoot "build.log"
$common = @("--nologo","-v","minimal","-c","Release","-t:Rebuild","-p:NuGetAudit=false","-p:UseSharedCompilation=false","-p:ModRoot=$ModRoot","-p:MirrorWired=$($MirrorWired.IsPresent.ToString().ToLowerInvariant())")
& dotnet build (Join-Path $tool "ReviewShortcutCheck.csproj") @common *> $log
$buildExit = $LASTEXITCODE
"exit_code=$buildExit" | Set-Content -LiteralPath (Join-Path $runRoot 'build.exit.txt') -Encoding ascii
if ($buildExit -ne 0) { Write-Host "harness build failed exit=$buildExit log=$log"; exit 4 }
$dll = Join-Path $tool "bin\Release\net8.0\ReviewShortcutCheck.dll"
if (!(Test-Path -LiteralPath $dll -PathType Leaf)) { Write-Host "harness dll missing"; exit 4 }

$env:REVIEW_SHORTCUT_REPORT = Join-Path $runRoot 'results.txt'
$env:REVIEW_SHORTCUT_JSON = Join-Path $runRoot 'results.json'
$env:REVIEW_SHORTCUT_WORK = Join-Path $runRoot 'work'
$console = Join-Path $runRoot 'console.log'
& dotnet $dll *> $console
$mainExit = $LASTEXITCODE
"main_exit=$mainExit" | Set-Content -LiteralPath (Join-Path $runRoot 'main.exit.txt') -Encoding ascii
if (!(Test-Path -LiteralPath $env:REVIEW_SHORTCUT_REPORT -PathType Leaf)) { Write-Host "report missing"; exit 4 }
Get-Content -LiteralPath $env:REVIEW_SHORTCUT_REPORT -Encoding utf8 | Select-String '^passed=|^\[FAIL\]'
Write-Host "RUN_ROOT=$runRoot"
try {
    $after = @(Get-InputHashes)
    if (Compare-Object @($lines) @($after)) { throw "Inputs changed during run" }
    $cases = @(Get-Content -LiteralPath $env:REVIEW_SHORTCUT_REPORT -Encoding utf8 | Where-Object { $_ -match '^\[(PASS|FAIL)\] ' })
    $ids = @($cases | ForEach-Object { ($_ -split ' ')[1] } | Sort-Object -Unique)
    $expected = @(Get-Content -LiteralPath (Join-Path $tool 'cases.txt') -Encoding utf8 | Where-Object { $_.Trim().Length -gt 0 } | Sort-Object -Unique)
    if ($cases.Count -ne $expected.Count -or $ids.Count -ne $expected.Count -or (Compare-Object $ids $expected)) { throw "Unexpected or incomplete case list" }
    $failed = @($cases | Where-Object { $_ -match '^\[FAIL\]' })
    if ($mainExit -eq 1 -and $failed.Count -gt 0) { exit 1 }
    if ($mainExit -ne 0 -or $failed.Count -ne 0) { throw "Unexpected test result exit=$mainExit" }
} catch { Write-Host $_; exit 4 }
exit 0
