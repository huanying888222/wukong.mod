# CombatTrackerSpeechCheck 反向验证：仓库外独立副本每次只注入一处故障。
param(
    [string]$ToolRoot = "",
    [string]$FormalRoot = "",
    [string]$Only = ""
)

$ErrorActionPreference = "Continue"
$toolRoot = if ([string]::IsNullOrWhiteSpace($ToolRoot)) { Split-Path -Parent $PSScriptRoot } else { [IO.Path]::GetFullPath($ToolRoot) }
$repo = Split-Path -Parent (Split-Path -Parent $toolRoot)
if ([string]::IsNullOrWhiteSpace($FormalRoot)) { $FormalRoot = Join-Path $repo "csharp\WkAccess" }
$FormalRoot = [IO.Path]::GetFullPath($FormalRoot)
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$evidence = Join-Path $toolRoot ("reports\reverse-validation-" + $stamp)
$base = Join-Path ([IO.Path]::GetTempPath()) ("WkCombatTrackerReverse-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $evidence -Force | Out-Null

$formalFiles = @(
    "ModMain.cs",
    "A11y\SpeechRouter.cs",
    "A11y\PassiveSpeech.cs",
    "A11y\BannerHold.cs",
    "A11y\ReflectCache.cs",
    "A11y\A11yTolk.cs",
    "A11y\NvdaDirect.cs",
    "BM\Battle\CombatTracker.cs",
    "BM\Battle\CombatGate.cs",
    "BM\Battle\BattleDamageMonitor.cs",
    "BM\Battle\DefeatSpeaker.cs",
    "BM\UI\CgSpeaker.cs",
    "A11yMod\SettingsRegistry.cs"
)

function Read-Lf([string]$path) { return ([IO.File]::ReadAllText($path)).Replace("`r`n", "`n") }
function Write-Crlf([string]$path, [string]$text) {
    $dir = Split-Path -Parent $path
    if (-not [string]::IsNullOrWhiteSpace($dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    [IO.File]::WriteAllText($path, $text.Replace("`n", "`r`n"), (New-Object Text.UTF8Encoding($false)))
}
function Write-Utf8([string]$path, [string]$text) {
    $dir = Split-Path -Parent $path
    if (-not [string]::IsNullOrWhiteSpace($dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    [IO.File]::WriteAllText($path, $text, (New-Object Text.UTF8Encoding($false)))
}
function Assert-One([string]$text, [string]$needle, [string]$label) {
    $count = ([regex]::Matches($text, [regex]::Escape($needle))).Count
    if ($count -ne 1) { throw "$label：预期命中一次，实际 $count 次：$needle" }
}
function Replace-One([string]$text, [string]$old, [string]$new, [string]$label) {
    Assert-One $text $old $label
    return $text.Replace($old, $new)
}
function Remove-Line-One([string]$text, [string]$line, [string]$label) {
    $needle = $line + "`n"
    Assert-One $text $needle $label
    return $text.Replace($needle, "")
}
function New-VariantCopy([string]$name) {
    $dir = Join-Path $base $name
    $groupTool = Join-Path $dir "tools\CombatTrackerSpeechCheck"
    New-Item -ItemType Directory -Path $groupTool -Force | Out-Null
    foreach ($rel in $formalFiles) {
        $src = Join-Path $FormalRoot $rel
        $dst = Join-Path $dir "csharp\WkAccess\$rel"
        New-Item -ItemType Directory -Path (Split-Path -Parent $dst) -Force | Out-Null
        Copy-Item -LiteralPath $src -Destination $dst -Force
    }
    Get-ChildItem -LiteralPath $toolRoot -File | Where-Object { $_.Extension -in @(".cs", ".csproj", ".ps1") } |
        ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $groupTool $_.Name) -Force }
    return @{ Dir = $dir; ModRoot = (Join-Path $dir "csharp\WkAccess"); Tool = $groupTool }
}

$quietBlock = "            if (!QuietEnough())`n            {`n                A11yLog.Debug(`$`"[CombatTracker] 有人正在念 → 跳过这一跳（不排队、不抢断）: \`"{text}\`"`");`n                return;`n            }"
$quietNoReturn = "            if (!QuietEnough())`n            {`n                A11yLog.Debug(`$`"[CombatTracker] 有人正在念 → 跳过这一跳（不排队、不抢断）: \`"{text}\`"`");`n            }"
$quietReplay = "            if (!QuietEnough())`n            {`n                A11yLog.Debug(`$`"[CombatTracker] 有人正在念 → 跳过这一跳（不排队、不抢断）: \`"{text}\`"`");`n                FThreading.RunOnGameThread(() => { var replay = text; OnAnnounce?.Invoke(replay); });`n                return;`n            }"
$quietCount = "            if (!QuietEnough())`n            {`n                _spoken++;`n                A11yLog.Debug(`$`"[CombatTracker] 有人正在念 → 跳过这一跳（不排队、不抢断）: \`"{text}\`"`");`n                return;`n            }"

$variants = @(
    @{ Group = "A"; Name = "A-ModMain战斗追踪处理函数绕过路由直接PassiveSpeech"; File = "ModMain.cs";
       Old = "            ??= (text) => SpeechRouter.Submit(SpeechSource.CombatTracker, text);";
       New = "            ??= (text) => PassiveSpeech.Announce(text);";
       SourceDiag = @("战斗追踪接线不符：router=False, -= 1, += 1, 先减后加=True");
       CaseId = 312; CaseMust = @("模块处理实际 SpeechSource 或次数不符") },
    @{ Group = "B"; Name = "B1-战斗追踪来源误写成ItemDrop"; File = "ModMain.cs";
       Old = "SpeechSource.CombatTracker"; New = "SpeechSource.ItemDrop";
       SourceDiag = @("战斗追踪接线不符：router=False, -= 1, += 1, 先减后加=True");
       CaseId = 312; CaseMust = @("source=ItemDrop") },
    @{ Group = "B"; Name = "B2-战斗追踪来源误写成GuidePopbox"; File = "ModMain.cs";
       Old = "SpeechSource.CombatTracker"; New = "SpeechSource.GuidePopbox";
       SourceDiag = @("战斗追踪接线不符：router=False, -= 1, += 1, 先减后加=True");
       CaseId = 312; CaseMust = @("source=GuidePopbox") },
    @{ Group = "C"; Name = "C-去掉Init战斗追踪先退订"; File = "ModMain.cs";
       RemoveLine = "        CombatTracker.OnAnnounce -= combatTrackerAnnounce;";
       SourceDiag = @("战斗追踪接线不符：router=True, -= 0, += 1, 先减后加=False");
       CaseId = 309; CaseMust = @("模块处理实际 SpeechSource 或次数不符") },
    @{ Group = "D"; Name = "D-漏掉Init战斗追踪正式订阅"; File = "ModMain.cs";
       RemoveLine = "        CombatTracker.OnAnnounce += combatTrackerAnnounce;";
       SourceDiag = @("战斗追踪接线不符：router=True, -= 1, += 0, 先减后加=False");
       CaseId = 312; CaseMust = @("成功送达文本、顺序或次数不符") },
    @{ Group = "E"; Name = "E-战斗追踪整句事件重复发布"; File = "BM\Battle\CombatTracker.cs";
       Old = "            OnAnnounce?.Invoke(text);";
       New = "            OnAnnounce?.Invoke(text);`n            OnAnnounce?.Invoke(text);";
       SourceDiag = @("OnAnnounce?.Invoke(text) 出现 2 次，预期 1");
       CaseId = 312; CaseMust = @("成功送达文本、顺序或次数不符") },
    @{ Group = "F"; Name = "F-删除CombatTracker路由映射"; File = "A11y\SpeechRouter.cs";
       RemoveLine = "            case SpeechSource.CombatTracker:";
       SourceDiag = @("SelectDelivery 映射不符：cases=GuidePopbox,ItemDrop,BenchMarkResult,ProgressReward,GeneralPopup,ChapterAward,EndCredits,BossRushSettlement；");
       CaseId = 312; CaseMust = @("成功送达文本、顺序或次数不符") },
    @{ Group = "G"; Name = "G1-卸载漏退订战斗追踪事件"; File = "ModMain.cs";
       RemoveLine = "        if (combatTrackerAnnounce != null) CombatTracker.OnAnnounce -= combatTrackerAnnounce;";
       SourceDiag = @("DeInit 退订/顺序不符：take=True, sub=False");
       CaseId = 309; CaseMust = @("模块处理实际 SpeechSource 或次数不符") },
    @{ Group = "G"; Name = "G2-卸载先清引用再取战斗追踪委托"; File = "ModMain.cs";
       Old = "        var combatTrackerAnnounce = _onCombatTrackerAnnounce;`n        if (combatTrackerAnnounce != null) CombatTracker.OnAnnounce -= combatTrackerAnnounce;`n        _onCombatTrackerAnnounce = null;";
       New = "        _onCombatTrackerAnnounce = null;`n        var combatTrackerAnnounce = _onCombatTrackerAnnounce;`n        if (combatTrackerAnnounce != null) CombatTracker.OnAnnounce -= combatTrackerAnnounce;`n        _onCombatTrackerAnnounce = null;";
       SourceDiag = @("DeInit 退订/顺序不符：take=True, sub=True, 同委托=True, 取先于退=True, 退先于清=False");
       CaseId = 309; CaseMust = @("模块处理实际 SpeechSource 或次数不符") },
    @{ Group = "H"; Name = "H-CombatTracker模块恢复直接PassiveSpeech"; File = "BM\Battle\CombatTracker.cs";
       Old = "            OnAnnounce?.Invoke(text);";
       New = "            PassiveSpeech.Announce(text);";
       SourceDiag = @("CombatTracker 仍直接调用 PassiveSpeech.Announce", "OnAnnounce?.Invoke(text) 出现 0 次，预期 1");
       CaseId = 312; CaseMust = @("模块处理实际 SpeechSource 或次数不符") },
    @{ Group = "I"; Name = "I-去掉忙时跳过返回"; File = "BM\Battle\CombatTracker.cs";
       Old = $quietBlock; New = $quietNoReturn;
       SourceDiag = @();
       CaseId = 306; CaseMust = @("设置静音 该拍不得提交/播报") },
    @{ Group = "J"; Name = "J-忙时改成延迟重放上一拍"; File = "BM\Battle\CombatTracker.cs";
       Old = $quietBlock; New = $quietReplay;
       SourceDiag = @();
       CaseId = 306; CaseMust = @("设置静音 该拍不得提交/播报") },
    @{ Group = "K"; Name = "K-错误移动播报计数到忙时"; File = "BM\Battle\CombatTracker.cs";
       Old = $quietBlock; New = $quietCount;
       SourceDiag = @("Poll 计数点或顺序不符");
       CaseId = 306; CaseMust = @("设置静音 该拍不得提交/播报") },
    @{ Group = "L"; Name = "L-删除导航菜单让位闸"; File = "BM\Battle\CombatTracker.cs";
       Old = "            if (NavMenu.CurrentMode != NavMenu.Mode.Idle || EnvironmentScanSpeaker.IsInputPageBlocked())";
       New = "            if (EnvironmentScanSpeaker.IsInputPageBlocked())";
       SourceDiag = @("Poll 前置闸有缺失");
       CaseId = 306; CaseMust = @("导航菜单 该拍不得提交/播报") },
    @{ Group = "M"; Name = "M-去掉投递前身份保护"; File = "BM\Battle\CombatTracker.cs";
       Old = "            int round = Volatile.Read(ref _switchRound);`n            if (!TimerStillCurrent(state, round)) return;`n            FThreading.RunOnGameThread";
       New = "            int round = Volatile.Read(ref _switchRound);`n            FThreading.RunOnGameThread";
       SourceDiag = @("TimerTick 缺少投递前或执行前的身份/轮次保护");
       CaseId = 314; CaseMust = @("旧定时器回调即使在新表建立后运行也不得投递任务") },
    @{ Group = "N"; Name = "N-去掉执行前身份保护"; File = "BM\Battle\CombatTracker.cs";
       Old = "                if (!TimerStillCurrent(state, round)) return;`n                Poll();";
       New = "                Poll();";
       SourceDiag = @("TimerTick 缺少投递前或执行前的身份/轮次保护");
       CaseId = 310; CaseMust = @("旧表已投递的任务在新表启用后仍须零扫描零播报") },
    @{ Group = "O"; Name = "O-关闭时不递增开关轮次"; File = "BM\Battle\CombatTracker.cs";
       Old = "            Enabled = false;`n            Interlocked.Increment(ref _switchRound);`n            ResetFight();`n            return;";
       New = "            Enabled = false;`n            ResetFight();`n            return;";
       SourceDiag = @("SetEnabled(false) 缺少开关轮次失效或清场");
       CaseId = 315; CaseMust = @("只关设置再开时，关闭前已投递任务不得执行扫描或播报") }
)

$scan = @($variants | Where-Object { [string]::IsNullOrWhiteSpace($Only) -or $_.Group -eq $Only -or $_.Name -eq $Only })
if ($scan.Count -eq 0) { throw "未匹配到故障组 $Only" }
New-Item -ItemType Directory -Path $base -Force | Out-Null

$summary = New-Object System.Collections.Generic.List[string]
$summary.Add("CombatTrackerSpeechCheck 反向故障验证")
$summary.Add("时间：$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')")
$summary.Add("每个变体在仓库外独立副本只改一处；先确认构建成功，再核对源码诊断和指定场景失败。")
$summary.Add("")
$okCount = 0
$groupOk = @{}; $groupTotal = @{}
foreach ($v in $scan) {
    if (-not $groupTotal.ContainsKey($v.Group)) { $groupTotal[$v.Group] = 0; $groupOk[$v.Group] = $true }
    $groupTotal[$v.Group]++
    $copy = New-VariantCopy $v.Name
    $target = Join-Path $copy.ModRoot $v.File
    $text = Read-Lf $target
    if ($v.ContainsKey("RemoveLine")) { $text = Remove-Line-One $text $v.RemoveLine $v.Name }
    else { $text = Replace-One $text $v.Old $v.New $v.Name }
    Write-Crlf $target $text
    Write-Utf8 (Join-Path $copy.Dir "mutation.txt") ("文件：$($v.File)`n" + $(if ($v.ContainsKey("RemoveLine")) { "移除行：$($v.RemoveLine)" } else { "替换：$($v.Old)`n为：$($v.New)" }))

    $proj = Join-Path $copy.Tool "CombatTrackerSpeechCheck.csproj"
    $buildOut = & dotnet build $proj -c Release --nologo -v:minimal "-p:ModRoot=$($copy.ModRoot)" -p:NuGetAudit=false -p:UseSharedCompilation=false 2>&1
    $buildCode = $LASTEXITCODE
    Write-Utf8 (Join-Path $copy.Dir "build.txt") (($buildOut | ForEach-Object { $_.ToString() }) -join "`n")
    if ($buildCode -ne 0) {
        $summary.Add("$($v.Name)：编译失败，退出码 $buildCode（不能算检出）")
        $groupOk[$v.Group] = $false
        continue
    }
    $dll = Join-Path $copy.Tool "bin\Release\net8.0\CombatTrackerSpeechCheck.dll"

    $missing = New-Object System.Collections.Generic.List[string]
    $srcOut = & dotnet $dll --mode migrated --root $copy.ModRoot --source-only 2>&1
    $srcCode = $LASTEXITCODE
    Write-Utf8 (Join-Path $copy.Dir "source.txt") (($srcOut | ForEach-Object { $_.ToString() }) -join "`n")
    $srcText = ($srcOut | ForEach-Object { $_.ToString() }) -join "`n"
    if ($v.SourceDiag.Count -gt 0) {
        if ($srcCode -ne 3) { $missing.Add("源码检查退出码 $srcCode，预期 3") }
        foreach ($d in $v.SourceDiag) { if (-not $srcText.Contains($d)) { $missing.Add("缺少源码诊断：$d") } }
    } else {
        if ($srcCode -ne 0) { $missing.Add("本变体预期源码检查不失败，实际退出 $srcCode") }
    }

    $caseOut = & dotnet $dll --mode migrated --root $copy.ModRoot --case $v.CaseId 2>&1
    $caseCode = $LASTEXITCODE
    Write-Utf8 (Join-Path $copy.Dir "case.txt") (($caseOut | ForEach-Object { $_.ToString() }) -join "`n")
    $caseText = ($caseOut | ForEach-Object { $_.ToString() }) -join "`n"
    if ($caseCode -ne 3) { $missing.Add("场景退出码 $caseCode，预期 3") }
    if (-not $caseText.Contains("结果：失败")) { $missing.Add("场景未报告失败") }
    foreach ($m in $v.CaseMust) { if (-not $caseText.Contains($m)) { $missing.Add("场景输出缺少：$m") } }
    if ($caseText.Contains("执行错误：")) { $missing.Add("场景出现执行错误") }

    $dest = Join-Path $evidence $v.Name
    New-Item -ItemType Directory -Path $dest -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $copy.Dir "mutation.txt") -Destination $dest -Force
    Copy-Item -LiteralPath (Join-Path $copy.Dir "build.txt") -Destination $dest -Force
    Copy-Item -LiteralPath (Join-Path $copy.Dir "source.txt") -Destination $dest -Force
    Copy-Item -LiteralPath (Join-Path $copy.Dir "case.txt") -Destination $dest -Force

    $ok = ($missing.Count -eq 0)
    if ($ok) { $okCount++ } else { $groupOk[$v.Group] = $false }
    $summary.Add("$($v.Name)：构建成功；源码检查退出 $srcCode；场景 $($v.CaseId) 退出 $caseCode；" + $(if ($ok) { "已检出指定故障" } else { "未通过" }))
    if (-not $ok) { foreach ($m in $missing) { $summary.Add("  " + $m) } }
    $summary.Add("  证据：$($v.Name)")
    $summary.Add("")
}
$detectedGroups = 0
foreach ($g in @($groupTotal.Keys | Sort-Object)) { if ($groupOk[$g]) { $detectedGroups++ } }
$summary.Add("指定故障组检出：$detectedGroups/$($groupTotal.Count)")
$summary.Add("指定故障变体检出：$okCount/$($scan.Count)")
$summaryPath = Join-Path $evidence "反向验证汇总.txt"
Write-Utf8 $summaryPath ($summary -join "`r`n")
$summary | ForEach-Object { Write-Output $_ }
Write-Output "汇总证据：$summaryPath"
$resolvedBase = (Resolve-Path -LiteralPath $base).Path
$tempRoot = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path.TrimEnd('\')
if ((Split-Path -Parent $resolvedBase) -eq $tempRoot -and (Split-Path -Leaf $resolvedBase) -match '^WkCombatTrackerReverse-[0-9a-f]{32}$') {
    Remove-Item -LiteralPath $resolvedBase -Recurse -Force
}
if ($okCount -ne $scan.Count) { exit 1 }
exit 0
