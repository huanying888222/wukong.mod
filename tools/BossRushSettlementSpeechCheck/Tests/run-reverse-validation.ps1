# BossRushSettlementSpeechCheck 反向验证：仓库外独立副本每次只注入一组指定故障。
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
$base = Join-Path ([IO.Path]::GetTempPath()) ("WkBossRushReverse-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $evidence -Force | Out-Null

$formalFiles = @(
    "ModMain.cs",
    "A11y\SpeechRouter.cs",
    "A11y\PassiveSpeech.cs",
    "A11y\BannerHold.cs",
    "A11y\ReflectCache.cs",
    "A11y\A11yTolk.cs",
    "A11y\NvdaDirect.cs",
    "BM\UI\BossRushSettlementAnnouncer.cs",
    "BM\UI\ChapterAwardAnnouncer.cs",
    "A11yMod\Patches\UIBossRushSettlement.cs",
    "BM\SceneMonitor.Polling.cs"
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
    $groupTool = Join-Path $dir "tools\BossRushSettlementSpeechCheck"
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

$battleBlock = "        else if (state == `"BattleInfo`")`n        {`n            if (!_battleSpoken)`n            {`n                if (!SummaryStillSpeaking())`n                {`n                    TrySpeakBattleInfo();`n                }`n                else if (_eventsOk)`n                {`n                    DeferBattleInfo();   // 事件路没有`"下一拍`"，挂起等摘要念完（OnIdle 或一次性兜底）`n                }`n                // 轮询路：什么都不做，下一拍自然再看（原样）`n            }`n        }"
$battleEarly = "        else if (state == `"BattleInfo`")`n        {`n            if (!_battleSpoken) TrySpeakBattleInfo();`n        }"
$awardBlock = "            // postfix 更早），不先开口就会`"先念奖励、再念摘要`"，顺序反了。`n            TryAnnounceSummary();`n`n            var page = FindPage();"
$awardNoSummary = "            // postfix 更早），不先开口就会`"先念奖励、再念摘要`"，顺序反了。`n`n            var page = FindPage();"

$variants = @(
    @{ Group = "A"; Name = "A-ModMain处理器绕过路由直接PassiveSpeech"; File = "ModMain.cs";
       Old = "            ??= (text) => SpeechRouter.Submit(SpeechSource.BossRushSettlement, text);";
       New = "            ??= (text) => PassiveSpeech.Announce(text);";
       SourceDiag = @("Boss 结算接线不符：router=False, -= 1, += 1, 先减后加=True");
       CaseId = 401; CaseMust = @("模块处理实际 SpeechSource 或次数不符") },
    @{ Group = "B"; Name = "B1-Boss结算来源误写成ItemDrop"; File = "ModMain.cs";
       Old = "SpeechSource.BossRushSettlement"; New = "SpeechSource.ItemDrop";
       SourceDiag = @("Boss 结算接线不符：router=False, -= 1, += 1, 先减后加=True");
       CaseId = 401; CaseMust = @("source=ItemDrop") },
    @{ Group = "B"; Name = "B2-Boss结算来源误写成GuidePopbox"; File = "ModMain.cs";
       Old = "SpeechSource.BossRushSettlement"; New = "SpeechSource.GuidePopbox";
       SourceDiag = @("Boss 结算接线不符：router=False, -= 1, += 1, 先减后加=True");
       CaseId = 401; CaseMust = @("source=GuidePopbox") },
    @{ Group = "C"; Name = "C-去掉Init先退订"; File = "ModMain.cs";
       RemoveLine = "        BossRushSettlementAnnouncer.OnAnnounce -= bossRushSettleAnnounce;";
       SourceDiag = @("Boss 结算接线不符：router=True, -= 0, += 1, 先减后加=False");
       CaseId = 409; CaseMust = @("成功送达文本、顺序或次数不符") },
    @{ Group = "D"; Name = "D-漏掉Init正式订阅"; File = "ModMain.cs";
       RemoveLine = "        BossRushSettlementAnnouncer.OnAnnounce += bossRushSettleAnnounce;";
       SourceDiag = @("Boss 结算接线不符：router=True, -= 1, += 0, 先减后加=False");
       CaseId = 401; CaseMust = @("成功送达文本、顺序或次数不符") },
    @{ Group = "E"; Name = "E-删除BossRushSettlement路由映射"; File = "A11y\SpeechRouter.cs";
       RemoveLine = "            case SpeechSource.BossRushSettlement:";
       SourceDiag = @("SelectDelivery 映射不符：cases=GuidePopbox,ItemDrop,BenchMarkResult,ProgressReward,GeneralPopup,ChapterAward,EndCredits,CombatTracker；");
       CaseId = 401; CaseMust = @("成功送达文本、顺序或次数不符") },
    @{ Group = "F"; Name = "F-卸载漏退订Boss结算事件"; File = "ModMain.cs";
       RemoveLine = "        if (bossRushSettleAnnounce != null) BossRushSettlementAnnouncer.OnAnnounce -= bossRushSettleAnnounce;";
       SourceDiag = @("DeInit 退订/顺序不符：take=True, sub=False");
       CaseId = 409; CaseMust = @("退订后模块订阅不得再路由或送达") },
    @{ Group = "G"; Name = "G-卸载先清引用再取委托"; File = "ModMain.cs";
       Old = "        var bossRushSettleAnnounce = _onBossRushSettleAnnounce;`n        if (bossRushSettleAnnounce != null) BossRushSettlementAnnouncer.OnAnnounce -= bossRushSettleAnnounce;`n        _onBossRushSettleAnnounce = null;";
       New = "        _onBossRushSettleAnnounce = null;`n        var bossRushSettleAnnounce = _onBossRushSettleAnnounce;`n        if (bossRushSettleAnnounce != null) BossRushSettlementAnnouncer.OnAnnounce -= bossRushSettleAnnounce;`n        _onBossRushSettleAnnounce = null;";
       SourceDiag = @("DeInit 退订/顺序不符：take=True, sub=True, 同委托=True, 取先于退=True, 退先于清=False");
       CaseId = 409; CaseMust = @("退订后模块订阅不得再路由或送达") },
    @{ Group = "H"; Name = "H-OnAnnounce重复发布一次"; File = "BM\UI\BossRushSettlementAnnouncer.cs";
       Old = "        try { OnAnnounce?.Invoke(text); }";
       New = "        try { OnAnnounce?.Invoke(text); OnAnnounce?.Invoke(text); }";
       SourceDiag = @("统一 Speak 出口不符：speak=False");
       CaseId = 401; CaseMust = @("成功送达文本、顺序或次数不符") },
    @{ Group = "I"; Name = "I-取消奖励焦点先补摘要"; File = "BM\UI\BossRushSettlementAnnouncer.cs";
       Old = $awardBlock; New = $awardNoSummary;
       SourceDiag = @();
       CaseId = 402; CaseMust = @("成功送达文本、顺序或次数不符") },
    @{ Group = "J"; Name = "J-恢复奖励整页去重（破坏A-B-A）"; File = "BM\UI\BossRushSettlementAnnouncer.cs";
       Edits = @(
           @{ Old = "    static string _lastAwardKey = `"`";"; New = "    static string _lastAwardKey = `"`";`n    static readonly HashSet<string> _spokenAwards = new();"; Label = "J字段" },
           @{ Old = "        if (key == _lastAwardKey) return;`n        _lastAwardKey = key;"; New = "        if (!_spokenAwards.Add(key)) return;`n        if (key == _lastAwardKey) return;`n        _lastAwardKey = key;"; Label = "J去重" }
       );
       SourceDiag = @("奖励去重口径被改：awardKey=True, 无整页去重=False, 格不带数量=True");
       CaseId = 402; CaseMust = @("成功送达文本、顺序或次数不符") },
    @{ Group = "K"; Name = "K-数据页不再等摘要提前读"; File = "BM\UI\BossRushSettlementAnnouncer.cs";
       Old = $battleBlock; New = $battleEarly;
       SourceDiag = @();
       CaseId = 404; CaseMust = @("直连摘要仍在念时数据页应挂起等待") },
    @{ Group = "L"; Name = "L-事件模式仍重复开定时器"; File = "BM\UI\BossRushSettlementAnnouncer.cs";
       Old = "        if (_eventsOk)`n        {"; New = "        if (false)`n        {";
       SourceDiag = @("事件/备用路径结构不符：constants=True, timer=False");
       CaseId = 406; CaseMust = @("事件模式应激活且不创建定时器") },
    @{ Group = "M"; Name = "M-奖励格误改为Tolk立即通道"; File = "BM\UI\BossRushSettlementAnnouncer.cs";
       Old = "        Speak(text);"; New = "        A11yTolk.Speak(text, true);";
       SourceDiag = @("BossRushSettlementAnnouncer 出现越层或直接出口");
       CaseId = 410; CaseMust = @("直连摘要占用时奖励格应进入被动FIFO而不是立即抢断") },
    @{ Group = "N"; Name = "N-忽略阶段收尾挂载失败"; File = "A11yMod\Patches\UIBossRushSettlement.cs";
       Old = 'ok &= Hook(harmony, typeof(DSBossRushSettlement), "EndSwitchPageState"';
       New = '_ = Hook(harmony, typeof(DSBossRushSettlement), "EndSwitchPageState"';
       SourceDiag = @();
       CaseId = 413; CaseMust = @("五钩子模式选择错误，缺失项 EndSwitchPageState") },
    @{ Group = "O"; Name = "O-直连失败丢掉当前奖励"; File = "A11y\PassiveSpeech.cs";
       Old = 'SpeakViaTolk(session, text);' + "`n                " + 'Degrade(session, $"返回码 {err}");';
       New = 'Degrade(session, $"返回码 {err}");';
       SourceDiag = @();
       CaseId = 414; CaseMust = @("Tolk 实收文本、顺序或次数不符") },
    @{ Group = "P"; Name = "P-不复查入队后的静音"; File = "A11y\PassiveSpeech.cs";
       Old = "if (A11yTolk.Suppressed)`n        {`n            A11yLog.Info";
       New = "if (false)`n        {`n            A11yLog.Info";
       SourceDiag = @();
       CaseId = 415; CaseMust = @("成功送达文本、顺序或次数不符") }
)

$scan = @($variants | Where-Object { [string]::IsNullOrWhiteSpace($Only) -or $_.Group -eq $Only -or $_.Name -eq $Only })
if ($scan.Count -eq 0) { throw "未匹配到故障组 $Only" }
New-Item -ItemType Directory -Path $base -Force | Out-Null

$summary = New-Object System.Collections.Generic.List[string]
$summary.Add("BossRushSettlementSpeechCheck 反向故障验证")
$summary.Add("时间：$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')")
$summary.Add("每个变体在仓库外独立副本只注入一组指定故障；先确认构建成功，再核对源码诊断和指定场景失败。")
$summary.Add("")
$okCount = 0
$groupOk = @{}; $groupTotal = @{}
foreach ($v in $scan) {
    if (-not $groupTotal.ContainsKey($v.Group)) { $groupTotal[$v.Group] = 0; $groupOk[$v.Group] = $true }
    $groupTotal[$v.Group]++
    $copy = New-VariantCopy $v.Name
    $target = Join-Path $copy.ModRoot $v.File
    $text = Read-Lf $target
    $editSummary = New-Object System.Collections.Generic.List[string]
    if ($v.ContainsKey("Edits")) {
        foreach ($e in $v.Edits) {
            $text = Replace-One $text $e.Old $e.New $e.Label
            $editSummary.Add("替换：$($e.Old)`n为：$($e.New)")
        }
    } elseif ($v.ContainsKey("RemoveLine")) {
        $text = Remove-Line-One $text $v.RemoveLine $v.Name
        $editSummary.Add("移除行：$($v.RemoveLine)")
    } else {
        $text = Replace-One $text $v.Old $v.New $v.Name
        $editSummary.Add("替换：$($v.Old)`n为：$($v.New)")
    }
    Write-Crlf $target $text
    Write-Utf8 (Join-Path $copy.Dir "mutation.txt") ("文件：$($v.File)`n" + ($editSummary -join "`n---`n"))

    $proj = Join-Path $copy.Tool "BossRushSettlementSpeechCheck.csproj"
    $buildOut = & dotnet build $proj -c Release --nologo -v:minimal "-p:ModRoot=$($copy.ModRoot)" -p:NuGetAudit=false -p:UseSharedCompilation=false 2>&1
    $buildCode = $LASTEXITCODE
    Write-Utf8 (Join-Path $copy.Dir "build.txt") (($buildOut | ForEach-Object { $_.ToString() }) -join "`n")
    if ($buildCode -ne 0) {
        $summary.Add("$($v.Name)：编译失败，退出码 $buildCode（不能算检出）")
        $groupOk[$v.Group] = $false
        continue
    }
    $dll = Join-Path $copy.Tool "bin\Release\net8.0\BossRushSettlementSpeechCheck.dll"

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
if ((Split-Path -Parent $resolvedBase) -eq $tempRoot -and (Split-Path -Leaf $resolvedBase) -match '^WkBossRushReverse-[0-9a-f]{32}$') {
    Remove-Item -LiteralPath $resolvedBase -Recurse -Force
}
if ($okCount -ne $scan.Count) { exit 1 }
exit 0
