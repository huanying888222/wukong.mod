$ErrorActionPreference = "Stop"
$tool = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
$root = [IO.Path]::GetFullPath((Join-Path $tool "..\.."))
$stamp = [guid]::NewGuid().ToString("N").Substring(0,10)
$evidence = Join-Path $tool "reports\reverse-validation\$stamp"
$stage = Join-Path $root ("_rv\" + $stamp)
New-Item -ItemType Directory -Path $evidence,$stage | Out-Null

$production = @(
    "A11y\Runtime\MonotonicClock.cs",
    "A11y\SpeechHistory.cs",
    "A11y\HistoryCursor.cs",
    "BM\UI\ReviewMode.cs",
    "BM\UI\LoadingTipsSpeaker.cs",
    "BM\UI\AchievementAnnouncer.cs",
    "BM\Battle\DefeatBannerSpeaker.cs",
    "BM\Battle\DefeatSpeaker.cs",
    "A11yMod\KeyTable.cs",
    "A11yMod\KeyboardPoller.cs"
)

function Replace-Once([string]$text, [string]$old, [string]$new, [string]$file) {
    $n = ([regex]::Matches($text, [regex]::Escape($old))).Count
    if ($n -ne 1) { throw "mutation anchor count=$n in $file" }
    return $text.Replace($old, $new)
}

$faults = @(
    @{
        Id = "F01-keep-201"
        File = "A11y\SpeechHistory.cs"
        Kind = "one-line"
        Old = "public const int MaxEntries = 200;"
        New = "public const int MaxEntries = 201;"
        Expected = "H02-Boundaries-0-1-19-20-21-199-200-201-over400"
        Description = "capacity raised from 200 to 201; test must catch the 201st retained entry"
    },
    @{
        Id = "F02-ctrl-enter-clears"
        File = "BM\UI\ReviewMode.cs"
        Kind = "clear"
        Expected = "K05-CtrlEnterDoesNotClear"
        Description = "reintroduce clearing shared history when Ctrl-modified review key is swallowed"
    },
    @{
        Id = "F03-page-leak-to-wheel"
        File = "A11yMod\KeyboardPoller.cs"
        Kind = "one-line"
        Old = "if (global::WkAccess.BM.UI.ReviewMode.TryHandleKey(key, shift, ctrl, alt))"
        New = "if (!key.Equals(EKeys.PageUp) && !key.Equals(EKeys.PageDown) && global::WkAccess.BM.UI.ReviewMode.TryHandleKey(key, shift, ctrl, alt))"
        Expected = "K02-Review-PageUpOnlyHistory-NoWheel"
        Description = "let physical PageUp/PageDown skip the review dispatcher and fall through to the potion wheel row"
    },
    @{
        Id = "F04-review-self-record"
        File = "BM\UI\ReviewMode.cs"
        Kind = "self-record"
        Expected = "R12-SelfSpeechNeverRecorded"
        Description = "make ReviewMode.Speak write its own output back into SpeechHistory"
    },
    @{
        Id = "F05-kill-duplicate"
        File = "BM\Battle\DefeatSpeaker.cs"
        Kind = "kill"
        Expected = "D05-OrdinaryKill-SoundHintOnly-NoHistory"
        Description = "add a kill self-record on every killed actor, including ordinary monsters"
    },
    @{
        Id = "F06-clock"
        File = "A11y\SpeechHistory.cs"
        Kind = "one-line"
        Old = "long now = MonotonicClock.SharedNow;"
        New = "long now = MonotonicClock.Now;"
        Expected = "J01-AssemblyClock"
        Description = "clock"
    },
    @{
        Id = "F07-release"
        File = "A11yMod\KeyboardPoller.cs"
        Kind = "one-line"
        Old = "if (!wasHeld || reviewKey) return;"
        New = "if (!wasHeld) return;"
        Expected = "J05-CloseBeforeUp"
        Description = "release"
    },
    @{
        Id = "F08-stale-tick"
        File = "BM\UI\LoadingTipsSpeaker.cs"
        Kind = "one-line"
        Old = "if (ReferenceEquals(run, _run)) Tick();"
        New = "Tick();"
        Expected = "J07-LateTick"
        Description = "stale-tick"
    },
    @{
        Id = "F09-stale-close"
        File = "BM\UI\LoadingTipsSpeaker.cs"
        Kind = "one-line"
        Old = "if (ReferenceEquals(binding, _binding)) OnClose();"
        New = "OnClose();"
        Expected = "J08-LateClose"
        Description = "stale-close"
    },
    @{
        Id = "F10-achievement"
        File = "BM\UI\AchievementAnnouncer.cs"
        Kind = "one-line"
        Old = "SpeechHistory.Add(text);"
        New = "/* missed */"
        Expected = "A01-SingleAchievement-SameSpokenAndRecorded"
        Description = "achievement"
    },
    @{
        Id = "F11-tip"
        File = "BM\UI\LoadingTipsSpeaker.cs"
        Kind = "one-line"
        Old = "SpeechHistory.Add(text);"
        New = "/* missed */"
        Expected = "L01-TitleBody-SameOnce"
        Description = "tip"
    }
)

$summary = New-Object System.Collections.Generic.List[string]
$summary.Add("Reverse validation (each fault compiled in its own disposable copy)")
$summary.Add("root=$root")
$summary.Add("started_utc=$([DateTime]::UtcNow.ToString('O'))")
$allDetected = $true
$faultIndex = 0

foreach ($fault in $faults) {
    $id = $fault.Id
    $faultIndex++
    $copyRoot = Join-Path $stage ("F" + $faultIndex)
    $copyTool = Join-Path $copyRoot "tools\ReviewSessionCheck"
    $copyMod = Join-Path $copyRoot "csharp\WkAccess"
    New-Item -ItemType Directory -Force -Path $copyTool,$copyMod | Out-Null

    # Copy only this tool's sources/scripts and the linked production files; no reports or old bin/obj.
    Get-ChildItem -LiteralPath $tool -Recurse -File | Where-Object {
        $rel = $_.FullName.Substring($tool.Length + 1)
        $rel -notmatch '(^|\\)(reports|bin|obj|r)(\\|$)'
    } | ForEach-Object {
        $rel = $_.FullName.Substring($tool.Length + 1)
        $dst = Join-Path $copyTool $rel
        New-Item -ItemType Directory -Force -Path (Split-Path $dst -Parent) | Out-Null
        Copy-Item -LiteralPath $_.FullName -Destination $dst
    }
    foreach ($rel in $production) {
        $src = Join-Path $root ("csharp\WkAccess\" + $rel)
        $dst = Join-Path $copyMod $rel
        New-Item -ItemType Directory -Force -Path (Split-Path $dst -Parent) | Out-Null
        Copy-Item -LiteralPath $src -Destination $dst
    }

    $target = Join-Path $copyMod $fault.File
    $text = [IO.File]::ReadAllText($target)
    switch ($fault.Kind) {
        "one-line" { $text = Replace-Once $text $fault.Old $fault.New $fault.File }
        "clear" {
            $old = "if (shift || ctrl || alt) return true;"
            $new = "if (shift || ctrl || alt) { if (ctrl) SpeechHistory.ClearForReverseFault(); return true; }"
            $text = Replace-Once $text $old $new $fault.File
            $historyPath = Join-Path $copyMod "A11y\SpeechHistory.cs"
            $history = [IO.File]::ReadAllText($historyPath)
            $last = $history.LastIndexOf("}")
            if ($last -lt 0) { throw "cannot append fault helper" }
            $helper = "`n    internal static int ClearForReverseFault() { var items = _items; if (items == null) return 0; lock (items) { int n = items.Count; items.Clear(); return n; } }`n"
            $history = $history.Substring(0, $last) + $helper + $history.Substring($last)
            [IO.File]::WriteAllText($historyPath, $history)
        }
        "self-record" {
            $old = "static void Speak(string text) => A11yTolk.Speak(text, interrupt: true);"
            $new = "static void Speak(string text) { SpeechHistory.Add(`"FAULT-review-self-record:`" + text); A11yTolk.Speak(text, interrupt: true); }"
            $text = Replace-Once $text $old $new $fault.File
        }
        "kill" {
            $old = "if (victim == null || victim.IsDestroyed) return;"
            $new = $old + "`n            SpeechHistory.Add(`"FAULT-kill-duplicate:`" + victim.Name);"
            $text = Replace-Once $text $old $new $fault.File
        }
        default { throw "unknown mutation kind" }
    }
    [IO.File]::WriteAllText($target, $text)

    $copiedBat = Join-Path $copyTool "run.bat"
    $runName = "fault"
    $outer = Join-Path $evidence ($id + ".console.log")
    & $copiedBat -RunName $runName *> $outer
    $returnValue = $LASTEXITCODE
    $faultRun = Join-Path $copyTool "reports\$runName"
    $buildExitFile = Join-Path $faultRun "build-main.exit.txt"
    if (!(Test-Path -LiteralPath $buildExitFile)) { throw "$id produced no build exit record" }
    $buildExitText = (Get-Content -LiteralPath $buildExitFile -Raw).Trim()
    if ($buildExitText -ne "exit_code=0") { throw "$id did not compile successfully: $buildExitText" }
    $mainExitText = (Get-Content -LiteralPath (Join-Path $faultRun "main.exit.txt") -Raw).Trim()
    $reportFile = Join-Path $faultRun "report.txt"
    $failureLines = @(Get-Content -LiteralPath $reportFile -Encoding UTF8 | Where-Object { $_ -match '^\[FAIL\] ' })
    $failedIds = @($failureLines | ForEach-Object { if ($_ -match '^\[FAIL\] ([^ ]+)') { $Matches[1] } })
    $hit = ($failedIds -contains $fault.Expected) -and ($returnValue -eq 1) -and ($mainExitText -eq "main_exit=1")
    if (-not $hit) { $allDetected = $false }
    $record = @(
        "fault_id=$id"
        "description=$($fault.Description)"
        "mutated_file=csharp/WkAccess/$($fault.File)"
        "build_main=$buildExitText"
        "run_return_value=$returnValue"
        "main_exit=$mainExitText"
        "expected_failure=$($fault.Expected)"
        "expected_failure_hit=$hit"
        "failed_ids=$($failedIds -join ',')"
        "failed_count=$($failureLines.Count)"
        "---- failed assertions ----"
    ) + $failureLines
    $record | Set-Content -LiteralPath (Join-Path $evidence ($id + ".txt")) -Encoding UTF8
    foreach ($name in @("build-main.log","build-main.exit.txt","main.exit.txt","report.txt","cross-domain-report.txt","build-variant-A.log","build-variant-B.log","build-legacy-domain-probe.log")) {
        $src = Join-Path $faultRun $name
        if (Test-Path -LiteralPath $src) { Copy-Item -LiteralPath $src -Destination (Join-Path $evidence ($id + "." + $name)) }
    }
    $line = "$id | build=$buildExitText | run_return=$returnValue | main=$mainExitText | expected=$($fault.Expected) hit=$hit | failed=$($failedIds -join ',')"
    $summary.Add($line)
    Write-Host $line
}

# The clean version must pass again after all mutant runs.
$cleanName = "clean-$stamp"
$cleanOuter = Join-Path $evidence "clean-after.console.log"
& (Join-Path $tool "run.bat") -RunName $cleanName *> $cleanOuter
$cleanReturn = $LASTEXITCODE
$cleanRun = Join-Path $tool "reports\$cleanName"
$cleanReport = Join-Path $cleanRun "report.txt"
$cleanSummary = if (Test-Path -LiteralPath $cleanReport) { (Get-Content -LiteralPath $cleanReport -Encoding UTF8 | Where-Object { $_ -match '^passed=' } | Select-Object -First 1) } else { "missing report" }
$cleanDir = Join-Path $evidence "clean-after"
New-Item -ItemType Directory -Force -Path $cleanDir | Out-Null
foreach ($name in @("report.txt","main.exit.txt","build-main.exit.txt","cross-domain-report.txt","build-main.log")) {
    $src = Join-Path $cleanRun $name
    if (Test-Path -LiteralPath $src) { Copy-Item -LiteralPath $src -Destination (Join-Path $cleanDir $name) }
}
$summary.Add("clean_rerun=$cleanName | return=$cleanReturn | $cleanSummary")
$summary.Add("clean_run_root=$cleanRun")
$summary.Add("all_faults_compiled_and_expected_assertions_hit=$allDetected")
$summary.Add("completed_utc=$([DateTime]::UtcNow.ToString('O'))")
$summary | Set-Content -LiteralPath (Join-Path $evidence "summary.txt") -Encoding UTF8
Write-Host "CLEAN return=$cleanReturn $cleanSummary"
Write-Host "EVIDENCE=$evidence"

# Clean only the disposable copies created above; verify the resolved path first.
$resolvedStage = [IO.Path]::GetFullPath($stage)
$expectedPrefix = [IO.Path]::GetFullPath((Join-Path $root "_rv")) + "\"
if ($resolvedStage.StartsWith($expectedPrefix, [StringComparison]::OrdinalIgnoreCase) -and
    (Test-Path -LiteralPath $resolvedStage) -and
    ((Split-Path $resolvedStage -Leaf) -eq $stamp)) {
    try { Remove-Item -LiteralPath $resolvedStage -Recurse -Force -ErrorAction SilentlyContinue } catch { }
}
if ($cleanReturn -ne 0 -or -not $allDetected) { exit 1 }
exit 0
