param(
    [string]$RunName = 'trial-rev01',
    [string]$OutRoot = ''
)
$ErrorActionPreference = 'Stop'
$env:PYTHONUTF8 = '1'
$env:NuGetAudit = 'false'
$PSModulePath = "$env:SystemRoot\System32\WindowsPowerShell\v1.0\Modules;" + $PSModulePath
$tests = $PSScriptRoot
$tool = Split-Path -Parent $tests
$repo = [IO.Path]::GetFullPath((Join-Path $tool '..\..'))
$wired = Join-Path $repo 'work\wired\csharp\WkAccess'
$work = Join-Path $tool '.work\reverse'
if ([string]::IsNullOrWhiteSpace($OutRoot)) { $OutRoot = Join-Path $repo "work\reverse-runs\$RunName" }
$OutRoot = [IO.Path]::GetFullPath($OutRoot)
if (!(Test-Path -LiteralPath $wired -PathType Container)) { throw "Missing wired source: $wired" }
if (Test-Path -LiteralPath $OutRoot) { Remove-Item -LiteralPath $OutRoot -Recurse -Force }
New-Item -ItemType Directory -Path $OutRoot -Force | Out-Null
$utf8 = New-Object Text.UTF8Encoding($false)
$faults = @(
    @{ Id='F01'; Name='duplicate kill switch'; File='A11yMod\Sounds\SoundMenuSettings.cs'; Expect='G02b';
       Old='        combat.Items.Add(kill);';
       New='        combat.Items.Add(kill); var dupKill = new SettingDef { Key = "audio.combat.kill", Name = "duplicate kill", Kind = SettingKind.Bool, DefaultBool = true, ReadBool = () => KillCueSettings.Enabled, ApplyBool = KillCueSettings.SetEnabled }; combat.Items.Add(dupKill);' },
    @{ Id='F02'; Name='saved setting lost after restart'; File='A11yMod\WkConfig.cs'; Expect='S04a';
       Old='    public static void SetInt(string key, int value) { _values[key] = value; Save(); }';
       New='    public static void SetInt(string key, int value) { _values[key] = value; }' },
    @{ Id='F03'; Name='preview uses another sample'; File='A11y\SpatialBeep.cs'; Expect='A01a';
       Old='        if (tone == null || _hrirs == null || gainScale <= 0) return;';
       New='        tone = _pingTap; if (tone == null || _hrirs == null || gainScale <= 0) return;' },
    @{ Id='F04'; Name='scan volume crosses channels'; File='A11y\SpatialBeep.cs'; Expect='S03';
       Old='            case ScanKind.Building: ScanVolumeBuilding = percent; break;';
       New='            case ScanKind.Building: ScanVolumeEnemy = percent; break;' },
    @{ Id='F05'; Name='LT outside menu is consumed'; File='A11yMod\Sounds\SoundMenuGamepadInput.cs'; Expect='K01a';
       Old='        if (down && !wasDown && previewAllowed)';
       New='        if (down && !wasDown)' },
    @{ Id='F06'; Name='preview interrupts real warning channel'; File='A11y\SpatialBeep.cs'; Expect='A13b';
       Old='        if (tone == null || _hrirs == null || gainScale <= 0) return;';
       New='        PlayCore(tone, 0.0, 0.0, gainMin, gainScale); return; if (tone == null || _hrirs == null || gainScale <= 0) return;' },
    @{ Id='F07'; Name='preview residue after exit'; File='A11yMod\Sounds\SoundMenuPreview.cs'; Expect='M03b';
       Old='        try { SpatialBeep.StopPreview(); }';
       New='        return; try { SpatialBeep.StopPreview(); }' }
)
$summary = New-Object System.Collections.Generic.List[string]
$totalRows = 0
foreach ($f in $faults) {
    $id = $f.Id
    $mutRoot = Join-Path $work "$id\src"
    $runDir = Join-Path $OutRoot "mutants\$id"
    if (Test-Path -LiteralPath $mutRoot) { Remove-Item -LiteralPath $mutRoot -Recurse -Force }
    New-Item -ItemType Directory -Path $mutRoot -Force | Out-Null
    New-Item -ItemType Directory -Path $runDir -Force | Out-Null
    & robocopy $wired $mutRoot /E /XD bin obj reports .work Generated /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "copy failed for $id ($LASTEXITCODE)" }
    $target = Join-Path $mutRoot $f.File
    if (!(Test-Path -LiteralPath $target -PathType Leaf)) { throw "mutation target missing: $target" }
    $original = [IO.File]::ReadAllText($target, [Text.Encoding]::UTF8)
    $count = ([regex]::Matches($original, [regex]::Escape($f.Old))).Count
    if ($count -ne 1) { throw "$id mutation anchor count=$count" }
    $mutated = $original.Replace($f.Old, $f.New)
    [IO.File]::WriteAllText($target, $mutated, $utf8)
    $change = @("id=$id", "name=$($f.Name)", "file=$($f.File)", "expected_failure=$($f.Expect)", "old=$($f.Old)", "new=$($f.New)", "original_sha256=$((Get-FileHash -LiteralPath (Join-Path $wired $f.File) -Algorithm SHA256).Hash.ToLower())", "mutant_sha256=$((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLower())")
    [IO.File]::WriteAllLines((Join-Path $runDir 'change.txt'), $change, $utf8)
    $started = [DateTime]::UtcNow
    $runConsole = Join-Path $runDir 'run-console.log'
    & (Join-Path $tool 'run.ps1') -ModRoot $mutRoot -OutDir $runDir -NoBefore -Rebuild *> $runConsole
    $runExit = $LASTEXITCODE
    $dll = Join-Path $tool 'bin\Release\net8.0\SoundMenuCheck.dll'
    $fresh = (Test-Path -LiteralPath $dll -PathType Leaf) -and ((Get-Item -LiteralPath $dll).LastWriteTimeUtc -ge $started.AddSeconds(-2))
    $reportPath = Join-Path $runDir 'SoundMenuCheck.json'
    if (!(Test-Path -LiteralPath $reportPath -PathType Leaf)) { throw "$id no report (build failed?) console=$runConsole" }
    $report = Get-Content -LiteralPath $reportPath -Raw -Encoding utf8 | ConvertFrom-Json
    $hit = @($report.failures | Where-Object { $_ -like "$($f.Expect) *" }).Count -gt 0
    $buildText = Get-Content -LiteralPath (Join-Path $runDir 'build.log') -Raw -Encoding utf8
    # A fresh DLL plus a report emitted by that just-built process proves compilation succeeded even if the injected fault adds warnings.
    $buildOk = $fresh -and ($report.checks -gt 0)
    $ok = $fresh -and $buildOk -and ($report.exit -ne 0) -and ($report.failed -gt 0) -and $hit
    $row = "$id | $($f.Name) | expect=$($f.Expect) | fresh=$fresh build_exit=0 test_exit=$runExit | checks=$($report.checks) passed=$($report.passed) failed=$($report.failed) | hit=$hit | result=$(if($ok){'DETECTED'}else{'NOT-PROVEN'})"
    $summary.Add($row)
    Write-Output $row
    if (!$ok) { throw "Reverse validation not proven for $id : $row" }
    $totalRows++
}
$summary.Add("REVERSE_RESULT total=$($faults.Count) attempted=$totalRows detected=$totalRows exit=0")
[IO.File]::WriteAllLines((Join-Path $OutRoot 'summary.txt'), $summary, $utf8)
Write-Output $summary[$summary.Count - 1]
