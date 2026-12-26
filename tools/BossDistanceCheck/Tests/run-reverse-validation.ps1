param([string]$RunName = '')
# ASCII only: Windows PowerShell 5 reads BOM-less scripts in the ANSI code page.
# One independent copy of production inputs per fault; exactly one mutation; compile then run designated assertions.
$ErrorActionPreference = 'Continue'
$env:NuGetAudit = 'false'
$tool = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$root = [IO.Path]::GetFullPath((Join-Path $tool '..\..'))
Set-Location -LiteralPath $root
if ([string]::IsNullOrWhiteSpace($RunName)) { $RunName = Get-Date -Format 'yyyyMMdd-HHmmss' }
$runDir = Join-Path $tool "reports\reverse-$RunName"
if (Test-Path -LiteralPath $runDir) { $runDir = "$runDir-" + (Get-Date -Format 'HHmmss') }
New-Item -ItemType Directory -Force -Path $runDir | Out-Null
$proj = Join-Path $tool 'BossDistanceCheck.csproj'
$utf8 = New-Object System.Text.UTF8Encoding($false)
$log = New-Object System.Collections.Generic.List[string]
function Add-Log([string]$s) { Write-Host $s; $log.Add($s) }

$faults = @(
    @{
        Id = 'F01'; Name = 'ordinary-enemy-wrongly-included'; File = 'BM\Battle\BossDistance.cs'; Expected = @('G03a');
        Edits = @(@{
            Old = @'
        switch (bar.BarType)
        {
'@
            New = @'
        return true;
        switch (bar.BarType)
        {
'@
        })
    },
    @{
        Id = 'F02'; Name = 'prefer-damage-boosting-part'; File = 'BM\Battle\BossDistance.cs'; Expected = @('G15b');
        Edits = @(@{
            Old = @'
            var part = pair.Value;
            if (part == null || part.RootBoneName == null) continue;
'@
            New = @'
            var part = pair.Value;
            if (part == null || part.RootBoneName == null) continue;
            if (!part.CanReduceUnitHP) continue;
'@
        })
    },
    @{
        Id = 'F03'; Name = 'centimeters-reported-as-meters'; File = 'BM\Battle\BossDistance.cs'; Expected = @('G01b');
        Edits = @(@{
            Old = @'
                    return BossDistanceReading.Contact(rawCm / CmPerMeter, rawCm);
'@
            New = @'
                    return BossDistanceReading.Contact(rawCm, rawCm);
'@
        })
    },
    @{
        Id = 'F04'; Name = 'invalid-geometry-fabricates-zero'; File = 'BM\Battle\BossDistance.cs'; Expected = @('G09a');
        Edits = @(@{
            Old = @'
            return BossDistanceReading.Fallback(fallbackMeters, "fallback-geometry-unconfirmed");
'@
            New = @'
            return BossDistanceReading.Fallback(0.0, "fallback-geometry-unconfirmed");
'@
        })
    },
    @{
        Id = 'F05'; Name = 'reuse-previous-same-name-body'; File = 'BM\Battle\BossDistance.cs'; Expected = @('G20b');
        Edits = @(
            @{
                Old = @'
    internal const int MaxRootCandidates = 128;
'@
                New = @'
    internal const int MaxRootCandidates = 128;
    static AActor? _lastBodyOwner;
    static double _lastBodyRaw;
'@
            },
            @{
                Old = @'
            if (!(maxExtent >= LargeMinExtentCm))
                return BossDistanceReading.Fallback(fallbackMeters, "fallback-not-large");
'@
                New = @'
            if (!(maxExtent >= LargeMinExtentCm))
                return BossDistanceReading.Fallback(fallbackMeters, "fallback-not-large");
            if (_lastBodyOwner != null && !ReferenceEquals(_lastBodyOwner, unit)
                && string.Equals(_lastBodyOwner.GetName(), unit.GetName(), StringComparison.Ordinal))
                return BossDistanceReading.Contact(_lastBodyRaw / CmPerMeter, _lastBodyRaw);
'@
            },
            @{
                Old = @'
                double rawCm = DistanceCm(origin, point);
                if (FiniteDouble(rawCm))
                    return BossDistanceReading.Contact(rawCm / CmPerMeter, rawCm);
'@
                New = @'
                double rawCm = DistanceCm(origin, point);
                if (FiniteDouble(rawCm))
                {
                    _lastBodyOwner = unit;
                    _lastBodyRaw = rawCm;
                    return BossDistanceReading.Contact(rawCm / CmPerMeter, rawCm);
                }
'@
            }
        )
    },
    @{
        Id = 'F06'; Name = 'write-new-distance-back-to-scan-target'; File = 'A11yMod\EnvironmentScanSpeaker.cs'; Expected = @('S01d','S01e');
        Edits = @(@{
            Old = @'
        var name = EnvironmentScanner.FormatAliveTarget(t.Name, t.HealthPercent, dir, spokenDistance);
'@
            New = @'
        t.Distance = spokenDistance;
        var name = EnvironmentScanner.FormatAliveTarget(t.Name, t.HealthPercent, dir, spokenDistance);
'@
        })
    }
)

Add-Log "Reverse validation run=$RunName root=$root"
Add-Log "Each fault gets its own copy under $runDir\mutants; compile success is required before running."
$allHit = $true
$summaries = New-Object System.Collections.Generic.List[string]

foreach ($f in $faults) {
    $id = $f.Id
    $faultDir = Join-Path $runDir "mutants\$id"
    $mod = Join-Path $faultDir 'csharp\WkAccess'
    $files = @('BM\Battle\BossDistance.cs', 'A11yMod\EnvironmentScanSpeaker.cs', 'BM\Battle\CombatTracker.cs', 'BM\Navigation\NavMenu.cs')
    foreach ($rel in $files) {
        $dst = Join-Path $mod $rel
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dst) | Out-Null
        Copy-Item -LiteralPath (Join-Path $root "csharp\WkAccess\$rel") -Destination $dst
    }
    $target = Join-Path $mod $f.File
    $originalSha = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
    $text = [IO.File]::ReadAllText($target, [Text.Encoding]::UTF8).Replace("`r`n", "`n")
    $editLog = New-Object System.Collections.Generic.List[string]
    $editNo = 0
    foreach ($edit in $f.Edits) {
        $editNo++
        $old = $edit.Old.Replace("`r`n", "`n").Trim("`n")
        $new = $edit.New.Replace("`r`n", "`n").Trim("`n")
        $count = ([regex]::Matches($text, [regex]::Escape($old))).Count
        if ($count -ne 1) { throw "$id edit#$editNo expected exactly one match, got $count in $($f.File)" }
        $text = $text.Replace($old, $new)
        $editLog.Add("EDIT $editNo`n--- old`n$old`n+++ new`n$new`n")
    }
    [IO.File]::WriteAllText($target, $text, $utf8)
    $mutantSha = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
    $change = "Fault $id : $($f.Name)`nFile: csharp/WkAccess/$($f.File)`nOriginal SHA256: $originalSha`nMutant SHA256:   $mutantSha`nExpected failing assertions: $($f.Expected -join ', ')`n`n" + ($editLog -join "`n")
    [IO.File]::WriteAllText((Join-Path $faultDir 'change.txt'), $change, $utf8)

    $outDir = Join-Path $faultDir 'bin\'
    $objDir = Join-Path $faultDir 'obj\'
    $buildStarted = Get-Date
    $buildOut = & dotnet build $proj -t:Rebuild -c Release -p:Phase=After "-p:ModRoot=$mod" "-p:OutputPath=$outDir" "-p:BaseIntermediateOutputPath=$objDir" "-p:MSBuildProjectExtensionsPath=$objDir" -v:minimal --nologo 2>&1
    $buildCode = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $faultDir 'build.log'), [string[]]$buildOut, $utf8)
    $exe = Join-Path $outDir 'BossDistanceCheck.exe'
    $exeFresh = (Test-Path -LiteralPath $exe) -and ((Get-Item -LiteralPath $exe).LastWriteTime -ge $buildStarted.AddSeconds(-2))
    Add-Log "$id buildExit=$buildCode freshExe=$exeFresh"
    if ($buildCode -ne 0 -or -not $exeFresh) {
        Add-Log "$id NOT DETECTED: mutant did not compile or binary was not fresh"
        $allHit = $false
        $summaries.Add("$id|$($f.Name)|buildExit=$buildCode|fresh=$exeFresh|runExit=<not-run>|expected=$($f.Expected -join ',')|hit=NO|before=$originalSha|after=$mutantSha")
        continue
    }
    $report = Join-Path $faultDir 'report.txt'
    $runOut = & $exe --out $report 2>&1
    $runCode = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $faultDir 'run.log'), [string[]]$runOut, $utf8)
    $fails = @()
    if (Test-Path -LiteralPath $report) {
        $fails = @([IO.File]::ReadAllLines($report, [Text.Encoding]::UTF8) | Where-Object { $_.StartsWith('FAIL ') } | ForEach-Object { ($_ -split ' ', 3)[1] })
    }
    $hits = @($f.Expected | Where-Object { $fails -contains $_ })
    $good = ($runCode -eq 1) -and ($hits.Count -eq $f.Expected.Count)
    if (-not $good) { $allHit = $false }
    Add-Log "$id runExit=$runCode expected=$($f.Expected -join ',') hits=$($hits -join ',') totalFails=$($fails.Count) good=$good"
    $summaries.Add("$id|$($f.Name)|buildExit=$buildCode|fresh=$exeFresh|runExit=$runCode|expected=$($f.Expected -join ',')|hit=$($hits -join ',')|totalFails=$($fails.Count)|good=$good|before=$originalSha|after=$mutantSha")
}

# Final clean rebuild from the actual working-copy production files, then full suite again.
Add-Log 'Clean rebuild + full rerun from the unmodified working-copy production sources.'
$cleanBuildOut = & dotnet build $proj -t:Rebuild -c Release -p:Phase=After -v:minimal --nologo 2>&1
$cleanBuildCode = $LASTEXITCODE
[IO.File]::WriteAllLines((Join-Path $runDir 'clean-build.log'), [string[]]$cleanBuildOut, $utf8)
$cleanExe = Join-Path $tool 'bin\After\net8.0\BossDistanceCheck.exe'
$cleanReport = Join-Path $runDir 'clean-report.txt'
$cleanOut = & $cleanExe --out $cleanReport 2>&1
$cleanRunCode = $LASTEXITCODE
[IO.File]::WriteAllLines((Join-Path $runDir 'clean-run.log'), [string[]]$cleanOut, $utf8)
$cleanResult = if (Test-Path -LiteralPath $cleanReport) { @([IO.File]::ReadAllLines($cleanReport, [Text.Encoding]::UTF8) | Where-Object { $_.StartsWith('RESULT ') })[-1] } else { '<missing>' }
Add-Log "CLEAN buildExit=$cleanBuildCode runExit=$cleanRunCode $cleanResult"
$cleanOk = ($cleanBuildCode -eq 0) -and ($cleanRunCode -eq 0) -and ($cleanResult -match '^RESULT pass=172 fail=0$')

$summary = New-Object System.Collections.Generic.List[string]
$summary.Add('BossDistanceCheck reverse validation summary')
$summary.Add("runDir=$runDir")
$summary.Add('Method: independent input copy per fault under mutants/<id>/csharp/WkAccess; exactly one listed mutation; Rebuild into that mutant own bin/obj; only a fresh exe is run; require main exit=1 AND named assertion hits.')
foreach ($s in $summaries) { $summary.Add('MUTANT ' + $s) }
$summary.Add("CLEAN buildExit=$cleanBuildCode runExit=$cleanRunCode result=$cleanResult ok=$cleanOk")
$summary.Add("RESULT allFaultsDetected=$allHit clean=$cleanOk")
[IO.File]::WriteAllLines((Join-Path $runDir 'summary.txt'), $summary.ToArray(), $utf8)
Add-Log "SUMMARY file=$(Join-Path $runDir 'summary.txt')"
foreach ($s in $summary) { Add-Log $s }
if ($allHit -and $cleanOk) { exit 0 } else { exit 1 }
