$ErrorActionPreference = 'Stop'
if (Get-Variable PSNativeCommandUseErrorActionPreference -ErrorAction SilentlyContinue) { $PSNativeCommandUseErrorActionPreference = $false }
$env:PYTHONUTF8 = '1'
$env:NuGetAudit = 'false'
$env:PSModulePath = "$env:SystemRoot\System32\WindowsPowerShell\v1.0\Modules;" + $env:PSModulePath
$tool = $PSScriptRoot
$root = (Resolve-Path (Join-Path $tool '..\..')).Path
$pack = Join-Path $root 'assets\wkad-zh-Hans'
$stage = Join-Path $tool 'out\stage'
if (!(Test-Path -LiteralPath (Join-Path $stage 'descriptions\chapters.tsv'))) { throw 'Run run.bat successfully once first to stage descriptions.' }
$runId = [Guid]::NewGuid().ToString('N').Substring(0,8)
$runs = Join-Path $root "_fault_runs\$runId"
$evidence = Join-Path $tool "out\faults\$runId" 
$prodRelative = @('A11y\ResidentAudio.cs','A11y\StorySounds.cs','BM\UI\AudioDescriptionDialogue.cs','A11yMod\BindingPrompts.cs','A11y\NarrationAudio.cs','A11y\NarrationClock.cs','A11y\NarrationLog.cs','A11y\DescriptionBank.cs','A11y\ChapterDescriptions.cs','A11y\ChapterGaps.cs','BM\UI\NarrationStory.cs','BM\UI\AudioDescriptionHandler.cs','BM\UI\AudioDescriptionChapters.cs','A11yMod\NarrationSettings.cs','BM\Locale\SubtitleStrings.resx','BM\UI\StoryMediaSignals.cs','BM\UI\NarrationStoryWiring.cs','BM\UI\NarrationFeedback.cs','BM\UI\NarrationFeedbackArchive.cs','A11yMod\NarrationFeedbackBridge.cs','A11yMod\CaptionSettings.cs','A11yMod\NarrationFeedbackSettings.cs')
function Assert-Inside([string]$path, [string]$parent) {
    $full = [IO.Path]::GetFullPath($path)
    $base = [IO.Path]::GetFullPath($parent).TrimEnd('\') + '\'
    if (!$full.StartsWith($base, [StringComparison]::OrdinalIgnoreCase)) { throw "Path escapes narration temp area: $full" }
    return $full
}
New-Item -ItemType Directory -Force -Path $runs,$evidence | Out-Null
$before = @{}
foreach ($rel in $prodRelative) { $before[$rel] = (Get-FileHash -LiteralPath (Join-Path $root "csharp\WkAccess\$rel") -Algorithm SHA256).Hash }
$before.GetEnumerator() | Sort-Object Name | ForEach-Object { "$($_.Value)  $($_.Name)" } | Set-Content -LiteralPath (Join-Path $evidence 'source-hashes-before.txt') -Encoding utf8

$faults = @(
    [pscustomobject]@{ Id='F08'; Name='跳过残音'; Target='M01'; Kind='source'; File='BM\UI\AudioDescriptionHandler.cs'; Old='if (!shot.Closing) { EndShot(); return; }'; New='if (!shot.Closing) { StopOpening(); return; }'; Detail='普通镜头跳过只停检查，不清正在播放的旁白' },
    [pscustomobject]@{ Id='F09'; Name='隐去字幕后与角色抢话'; Target='M02'; Kind='source'; File='BM\UI\AudioDescriptionDialogue.cs'; Old='            ClearVoice();'; New='            // omitted'; Detail='有效角色标记不清旁白' },
    [pscustomobject]@{ Id='F01'; Name='删除一份输出'; Target='A07'; Kind='pack-delete'; File='A11y\AudioDescriptionHandler.cs'; Old=''; New=''; Detail='临时素材副本删除一份被引用的 WAV：809d7c2a...wav' },
    [pscustomobject]@{ Id='F02'; Name='篡改录音'; Target='A08'; Kind='pack-tamper'; File='A11y\AudioDescriptionHandler.cs'; Old=''; New=''; Detail='临时素材副本翻转同一份 WAV 最后一个字节，文件名不变' },
    [pscustomobject]@{ Id='F03'; Name='错时补播'; Target='B08'; Kind='source'; File='BM\UI\AudioDescriptionHandler.cs'; Old='int deadline = line.Start + 2 * OpeningInterval;'; New='int deadline = int.MaxValue;'; Detail='去掉开场句的批准时限' },
    [pscustomobject]@{ Id='F04'; Name='关闭字幕导致抢话'; Target='B06'; Kind='source'; File='BM\UI\AudioDescriptionChapters.cs'; Old='result = !first || _captions.Count != 0 || DialogueActive() || A11yTolk.IsSpeaking() ? "busy" :'; New='result = !first || A11yTolk.IsSpeaking() ? "busy" :'; Detail='固定章节句不再因对白或字幕忙而避让' },
    [pscustomobject]@{ Id='F05'; Name='暂停后误播'; Target='B07'; Kind='source'; File='BM\UI\AudioDescriptionHandler.cs'; Old='if (pause.IsBattlePaused || pause.IsInAnyPauseEvent() ||'; New='if ((pause.IsBattlePaused && false) || (pause.IsInAnyPauseEvent() && false) ||'; Detail='开场局部时钟忽略战斗暂停标志（影片State仍非Paused时）' },
    [pscustomobject]@{ Id='F06'; Name='第六回歧义时误选'; Target='C05'; Kind='source'; File='A11y\ChapterGaps.cs'; Old='if (original && SpanError(rate)==SpanError(gap)) return null;'; New='if (original && SpanError(rate)==SpanError(gap) && NarrationClock.Now < 0) return null;'; Detail='两套时序跨度误差相同时不再保守跳过，会落到原始时钟' },
    [pscustomobject]@{ Id='F07'; Name='片段结束任务未撤销'; Target='B05'; Kind='source'; File='BM\UI\AudioDescriptionHandler.cs'; Old='GameFrameTick.Unregister(_openingTick);'; New='// narration fault: opening tick intentionally not unregistered'; Detail='开场对白边界EndShot后只丢引用，不注销游戏帧任务' }
)
$rows = @()
foreach ($f in $faults) {
    $faultRoot = Assert-Inside (Join-Path $runs $f.Id) $runs
    $faultToolDir = Join-Path $faultRoot 'tools\NarrationCheck'
    $faultToolsParent = Join-Path $faultRoot 'tools'
    New-Item -ItemType Directory -Force -Path $faultToolsParent | Out-Null
    New-Item -ItemType Directory -Path $faultToolDir | Out-Null
    Get-ChildItem -LiteralPath $tool -File | Where-Object { $_.Extension -in '.cs','.csproj' } | Copy-Item -Destination $faultToolDir
    $faultProd = Join-Path $faultRoot 'csharp\WkAccess'
    foreach ($rel in $prodRelative) {
        $dst = Join-Path $faultProd $rel
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dst) | Out-Null
        Copy-Item -LiteralPath (Join-Path $root "csharp\WkAccess\$rel") -Destination $dst -Force
    }
    $adDst = Join-Path $faultRoot 'tools\audio_description'
    New-Item -ItemType Directory -Force -Path $adDst | Out-Null
    Copy-Item -Path (Join-Path (Join-Path $root 'tools\audio_description') '*') -Destination $adDst -Force
    $outDir = Join-Path $evidence $f.Id
    New-Item -ItemType Directory -Force -Path $outDir | Out-Null
    $faultPack = $pack
    if ($f.Kind -like 'pack-*') {
        $faultPack = Join-Path $faultRoot 'pack'
        New-Item -ItemType Directory -Force -Path $faultPack | Out-Null
        Copy-Item -Path (Join-Path $pack '*') -Destination $faultPack -Force
        $targetHash = '809d7c2a07d685bafde9910f0097b21e9f8513228c9448a8beff9d7d803fbd05'
        $wav = Join-Path $faultPack ($targetHash + '.wav')
        if ($f.Kind -eq 'pack-delete') { Remove-Item -LiteralPath $wav -Force }
        else { $bytes = [IO.File]::ReadAllBytes($wav); $bytes[$bytes.Length - 1] = [byte]($bytes[$bytes.Length - 1] -bxor 0x5a); [IO.File]::WriteAllBytes($wav, $bytes) }
    }
    else {
        $srcFile = Join-Path $faultProd $f.File
        $text = [IO.File]::ReadAllText($srcFile)
        $count = ([regex]::Matches($text, [regex]::Escape($f.Old))).Count
        if ($count -ne 1) { throw "$($f.Id) locator count=$count expected1" }
        [IO.File]::WriteAllText($srcFile, $text.Replace($f.Old, $f.New), [Text.UTF8Encoding]::new($false))
    }
    @("id=$($f.Id)","name=$($f.Name)","target=$($f.Target)","kind=$($f.Kind)","file=$($f.File)","detail=$($f.Detail)","old=$($f.Old)","new=$($f.New)") | Set-Content -LiteralPath (Join-Path $outDir 'change.txt') -Encoding utf8
    $faultProj = Join-Path $faultToolDir 'NarrationCheck.csproj'
    $buildLog = Join-Path $outDir 'mutant-build.log'
    $began = [DateTime]::UtcNow
    & dotnet build $faultProj -c Release "-p:ModRoot=$faultProd" "-p:RepoRoot=$faultRoot" -p:NuGetAudit=false -p:UseSharedCompilation=false *> $buildLog
    $buildExit = $LASTEXITCODE
    $dll = Join-Path $faultToolDir 'bin\Release\net8.0\NarrationCheck.dll'
    $fresh = (Test-Path -LiteralPath $dll) -and ((Get-Item -LiteralPath $dll).LastWriteTimeUtc -ge $began)
    "buildExit=$buildExit freshDll=$fresh" | Set-Content -LiteralPath (Join-Path $outDir 'mutant-build-exit.txt') -Encoding utf8
    $runExit = -1
    $hit = $false
    if ($buildExit -eq 0 -and $fresh) {
        $runLog = Join-Path $outDir 'mutant-run.log'
        $rep = Join-Path $outDir 'mutant-report.txt'
        $js = Join-Path $outDir 'mutant-result.json'
        & dotnet $dll --pack $faultPack --mod-root $stage --only $f.Target --report $rep --json $js *> $runLog
        $runExit = $LASTEXITCODE
        $hit = (Test-Path -LiteralPath $rep) -and [bool](Select-String -LiteralPath $rep -Pattern ("^FAIL " + $f.Target + " ") -Encoding utf8 -Quiet)
    }
    $ok = ($buildExit -eq 0) -and $fresh -and ($runExit -eq 3) -and $hit
    "runExit=$runExit targetFailHit=$hit ok=$ok" | Set-Content -LiteralPath (Join-Path $outDir 'verdict.txt') -Encoding utf8
    $rows += [pscustomobject]@{ id=$f.Id; name=$f.Name; target=$f.Target; kind=$f.Kind; buildExit=$buildExit; freshDll=$fresh; runExit=$runExit; targetFailHit=$hit; ok=$ok }
    Write-Output ("{0} {1} target={2} buildExit={3} fresh={4} runExit={5} hit={6} ok={7}" -f $f.Id,$f.Name,$f.Target,$buildExit,$fresh,$runExit,$hit,$ok)
}
$after = @{}
foreach ($rel in $prodRelative) { $after[$rel] = (Get-FileHash -LiteralPath (Join-Path $root "csharp\WkAccess\$rel") -Algorithm SHA256).Hash }
$unchanged = $true
foreach ($rel in $prodRelative) { if ($before[$rel] -ne $after[$rel]) { $unchanged = $false } }
$after.GetEnumerator() | Sort-Object Name | ForEach-Object { "$($_.Value)  $($_.Name)" } | Set-Content -LiteralPath (Join-Path $evidence 'source-hashes-after.txt') -Encoding utf8
$allOk = @($rows | Where-Object { -not $_.ok }).Count -eq 0
$okCount = @($rows | Where-Object { $_.ok }).Count
$summary = [ordered]@{ runId = 'narration-' + (Get-Date -Format 'yyyyMMdd-HHmmss'); selected = $rows.Count; detected = $okCount; freshCompiledAndTargetFailed = $okCount; ok = ($allOk -and $unchanged); mainProductionUnchanged = $unchanged; note = '每个 mutant 独立临时副本；最终在原工具干净重建并跑全量，见 quickcheck/report.txt'; faults = $rows }
$summary | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $evidence 'faults-summary.json') -Encoding utf8
if ($allOk -and $unchanged) {
    Remove-Item -LiteralPath (Assert-Inside $runs $root) -Recurse -Force
    Write-Output "FAULTS_ALL_DETECTED=$($rows.Count) MAIN_UNCHANGED=$unchanged"
    exit 0
}
Write-Output "FAULTS_FAILED mainUnchanged=$unchanged"
exit 1
