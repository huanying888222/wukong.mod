param([switch]$KeepMutants)
$ErrorActionPreference = 'Stop'
$env:NuGetAudit = 'false'
$here = $PSScriptRoot
$repo = [IO.Path]::GetFullPath((Join-Path $here '..\..'))
$main = Join-Path $repo 'csharp\WkAccess'
$root = Join-Path $here '.faults'
$evidence = Join-Path $repo 'delivery\Help\evidence\faults'
if (Test-Path -LiteralPath $root) {
    $fullRoot = [IO.Path]::GetFullPath($root)
    if (!$fullRoot.StartsWith([IO.Path]::GetFullPath($here) + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe fault temp path' }
    Remove-Item -LiteralPath $root -Recurse -Force
}
if (Test-Path -LiteralPath $evidence) {
    $fullEvidence = [IO.Path]::GetFullPath($evidence)
    if (!$fullEvidence.StartsWith([IO.Path]::GetFullPath($repo) + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe evidence path' }
    Remove-Item -LiteralPath $evidence -Recurse -Force
}
New-Item -ItemType Directory -Path $evidence -Force | Out-Null
$run = Join-Path $here 'run.ps1'
$dll = Join-Path $here 'bin\Release\net8.0\PageHelpCheck.dll'
$sourceFiles = @('A11yMod\PageHelpAction.cs','A11yMod\PageHelpInput.cs','A11yMod\PageHelpFixed.cs','BM\UI\PageHelpModels.cs')
function Hash($p) { (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant() }
$before = @{}; foreach ($rel in $sourceFiles) { $before[$rel] = Hash (Join-Path $main $rel) }
$cases = @(
    @{ id='F01'; label='一打开就读整页'; file='A11yMod\PageHelpAction.cs'; target='H01-open-first-only'
       old='            Speak(_rows.Count == 0 ? "暂无可用操作" : _rows[0]);'
       new='            Speak(_rows.Count == 0 ? "暂无可用操作" : string.Join("；", _rows));' },
    @{ id='F02'; label='首句塞入多个操作'; file='A11yMod\PageHelpAction.cs'; target='H02-one-short-row'
       old='            Speak(_rows.Count == 0 ? "暂无可用操作" : _rows[0]);'
       new='            Speak(_rows.Count == 0 ? "暂无可用操作" : _rows.Count > 1 ? _rows[0] + "；" + _rows[1] : _rows[0]);' },
    @{ id='F03'; label='每翻一条都重念教程'; file='A11yMod\PageHelpAction.cs'; target='H04-next-one'
       old="        _index = next;`n        Speak(_rows[_index]);"
       new='        _index = next;' + "`n" + '        Speak("操作帮助，用上下键逐条翻听。" + _rows[_index]);' },
    @{ id='F04'; label='念旧键'; file='A11yMod\PageHelpAction.cs'; target='H81-rebind-live'
       old="            var fresh = Resolve(snapshot, _viewPad);`n            _rows = fresh;"
       new="            var fresh = _rows.Count == 0 ? Resolve(snapshot, _viewPad) : _rows;`n            _rows = fresh;" },
    @{ id='F05'; label='读隐藏项'; file='A11yMod\PageHelpAction.cs'; target='H31-unavailable-hidden'
       old='            if (!offer.Available) continue;'
       new='            // mutant: availability/hidden flag deliberately ignored' },
    @{ id='F06'; label='切设备串键'; file='A11yMod\PageHelpAction.cs'; target='H88-pure-native-switch'
       old="        _viewPad = !_viewPad;`n        _rows = Resolve(snapshot, _viewPad);`n        _index = 0;"
       new="        bool oldView = _viewPad;`n        _viewPad = !_viewPad;`n        _rows = Resolve(snapshot, oldView);`n        _index = 0;" },
    @{ id='F07'; label='帮助浏览误执行底层动作'; file='A11yMod\PageHelpInput.cs'; target='H101-browsing-never-executes'
       old="        Held.Add(name);`n        return PageHelpAction.Handle(name, shift, ctrl, alt);"
       new=('        Held.Add(name);' + [Environment]::NewLine + '        bool consumed = PageHelpAction.Handle(name, shift, ctrl, alt);' + [Environment]::NewLine + '        return name != "Down" && consumed;') }
)
$results = @()
foreach ($c in $cases) {
    $mutant = Join-Path $root ($c.id + '\csharp\WkAccess')
    foreach ($rel in $sourceFiles) {
        $dst = Join-Path $mutant $rel
        New-Item -ItemType Directory -Path (Split-Path -Parent $dst) -Force | Out-Null
        Copy-Item -LiteralPath (Join-Path $main $rel) -Destination $dst
    }
    $path = Join-Path $mutant $c.file
    $text = [IO.File]::ReadAllText($path).Replace("`r`n", "`n")
    $got = ([regex]::Matches($text, [regex]::Escape($c.old))).Count
    if ($got -ne 1) { throw "$($c.id) mutation anchor count=$got" }
    $newText = $text.Replace($c.old, $c.new)
    if ($newText -eq $text) { throw "$($c.id) mutation had no effect" }
    [IO.File]::WriteAllText($path, $newText, (New-Object System.Text.UTF8Encoding($false)))
    $out = Join-Path $evidence $c.id
    New-Item -ItemType Directory -Path $out -Force | Out-Null
    $started = [DateTime]::UtcNow
    $runOut = Join-Path $out 'runner-output.txt'
    & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $run -ModRoot $mutant -OutDir $out -Rebuild *> $runOut
    $runExit = $LASTEXITCODE
    $built = Test-Path -LiteralPath $dll -PathType Leaf
    $fresh = $false
    $sha = ''
    if ($built) {
        $fresh = (Get-Item -LiteralPath $dll).LastWriteTimeUtc -ge $started.AddSeconds(-1)
        $sha = Hash $dll
    }
    $reportPath = Join-Path $out 'PageHelpCheck.json'
    $report = if (Test-Path -LiteralPath $reportPath) { Get-Content -LiteralPath $reportPath -Raw -Encoding utf8 | ConvertFrom-Json } else { $null }
    $targetFailed = $report -ne $null -and @($report.failureIds | Where-Object { $_ -like ($c.target + ' *') }).Count -gt 0
    $compiled = $report -ne $null -and (Select-String -LiteralPath $runOut -SimpleMatch 'build_exit=0' -Quiet)
    $detected = $compiled -and $fresh -and $runExit -ne 0 -and $targetFailed
    $mutantRel = 'csharp\WkAccess\' + $c.file
    $rec = [ordered]@{
        id=$c.id; label=$c.label; file=$mutantRel; target=$c.target;
        compileExit=if($compiled){0}else{1}; runExit=$runExit; dllFresh=$fresh; dllSha256=$sha;
        detected=$detected; totalChecks=if($report){$report.checks}else{0}; totalFailed=if($report){$report.failed}else{-1};
        failedIds=if($report){@($report.failureIds)}else{@()};
        targetFailurePresent=$targetFailed; evidence=('evidence/faults/' + $c.id + '/')
    }
    $results += $rec
    [ordered]@{schema='pagehelp-faults-v1';fault=$c.id;label=$c.label;target=$c.target;result=$rec} |
        ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'fault-result.json') -Encoding utf8
    Write-Host "$($c.id) $($c.label): compile=$compiled fresh=$fresh runExit=$runExit targetFailed=$targetFailed detected=$detected"
}
$after = @{}; foreach ($rel in $sourceFiles) { $after[$rel] = Hash (Join-Path $main $rel) }
$unchanged = $true; foreach ($rel in $sourceFiles) { if ($before[$rel] -ne $after[$rel]) { $unchanged = $false } }
$selected = $results.Count
$detectedCount = @($results | Where-Object { $_.detected }).Count
$summary = [ordered]@{
    schema='pagehelp-faults-v1'; selected=$selected; detected=$detectedCount;
    freshCompiledAndTargetFailed=@($results | Where-Object { $_.compileExit -eq 0 -and $_.dllFresh -and $_.targetFailurePresent -and $_.runExit -ne 0 }).Count;
    ok=($selected -eq 7 -and $detectedCount -eq 7 -and $unchanged);
    mainProductionUnchanged=$unchanged; productionBefore=$before; productionAfter=$after; faults=$results
}
$summary | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $evidence 'faults-summary.json') -Encoding utf8
if (!$KeepMutants) {
    $full = [IO.Path]::GetFullPath($root)
    if ($full.StartsWith([IO.Path]::GetFullPath($here) + '\', [StringComparison]::OrdinalIgnoreCase)) { Remove-Item -LiteralPath $root -Recurse -Force }
}
Write-Host "SUMMARY selected=$selected detected=$detectedCount mainUnchanged=$unchanged"
if ($detectedCount -ne 7 -or !$unchanged) { exit 2 }
exit 0
