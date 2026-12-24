# ChapterAwardSpeechCheck 反向验证：在仓库外独立临时副本中只注入一处故障。
# 先确认工具与正式源码构建成功，再验证源码检查诊断与指定场景回归均能检出。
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
$base = Join-Path ([IO.Path]::GetTempPath()) ("WkChapterAwardReverse-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $evidence -Force | Out-Null

$formalFiles = @(
    "ModMain.cs",
    "A11y\SpeechRouter.cs",
    "A11y\PassiveSpeech.cs",
    "A11y\BannerHold.cs",
    "A11y\ReflectCache.cs",
    "A11y\A11yTolk.cs",
    "A11y\NvdaDirect.cs",
    "BM\UI\ChapterAwardAnnouncer.cs",
    "BM\SceneMonitor.cs",
    "BM\SceneMonitor.Polling.cs",
    "A11yMod\Patches\UIChapterAward.cs"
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
    $groupTool = Join-Path $dir "tools\ChapterAwardSpeechCheck"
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

$variants = @(
    @{ Group = "A"; Name = "A-摘要接线绕过路由直接PassiveSpeech"; File = "ModMain.cs";
       Old = "            ??= (text) => SpeechRouter.Submit(SpeechSource.ChapterAward, text);";
       New = "            ??= (text) => PassiveSpeech.Announce(text);";
       SourceDiag = @("摘要接线不符：router=False");
       CaseId = 101; CaseMust = @("模块处理实际 SpeechSource 或次数不符") },
    @{ Group = "B"; Name = "B1-摘要来源误写成ItemDrop"; File = "ModMain.cs";
       Old = "SpeechSource.ChapterAward"; New = "SpeechSource.ItemDrop";
       SourceDiag = @("摘要接线不符：router=False");
       CaseId = 101; CaseMust = @("source=ItemDrop") },
    @{ Group = "B"; Name = "B2-摘要来源误写成GuidePopbox"; File = "ModMain.cs";
       Old = "SpeechSource.ChapterAward"; New = "SpeechSource.GuidePopbox";
       SourceDiag = @("摘要接线不符：router=False");
       CaseId = 101; CaseMust = @("source=GuidePopbox") },
    @{ Group = "C"; Name = "C-去掉Init摘要先退订"; File = "ModMain.cs";
       RemoveLine = "        ChapterAwardAnnouncer.OnAnnounce -= chapterAwardAnnounce;";
       SourceDiag = @("摘要接线不符：router=True, 无直接Passive=True, 先减后加=False, 减=0, 加=1");
       CaseId = 118; CaseMust = @("成功送达文本、顺序或次数不符") },
    @{ Group = "D"; Name = "D-漏掉Init摘要正式订阅"; File = "ModMain.cs";
       RemoveLine = "        ChapterAwardAnnouncer.OnAnnounce += chapterAwardAnnounce;";
       SourceDiag = @("摘要接线不符：router=True, 无直接Passive=True, 先减后加=False, 减=1, 加=0");
       CaseId = 101; CaseMust = @("成功送达文本、顺序或次数不符") },
    @{ Group = "E"; Name = "E-摘要事件重复发布"; File = "BM\UI\ChapterAwardAnnouncer.cs";
       Old = "OnAnnounce?.Invoke(text!);"; New = "OnAnnounce?.Invoke(text!);`n                        OnAnnounce?.Invoke(text!);";
       SourceDiag = @();
       CaseId = 101; CaseMust = @("结算模块事件次数或文本不符") },
    @{ Group = "F"; Name = "F-删除ChapterAward路由映射"; File = "A11y\SpeechRouter.cs";
       RemoveLine = "            case SpeechSource.ChapterAward:";
       SourceDiag = @("SelectDelivery 映射不符：cases=GuidePopbox,ItemDrop,BenchMarkResult,ProgressReward,GeneralPopup,EndCredits,CombatTracker,BossRushSettlement；");
       CaseId = 101; CaseMust = @("成功送达文本、顺序或次数不符", "未登记的播报来源") },
    @{ Group = "G"; Name = "G1-卸载漏退订摘要"; File = "ModMain.cs";
       RemoveLine = "        if (chapterAwardAnnounce != null) ChapterAwardAnnouncer.OnAnnounce -= chapterAwardAnnounce;";
       SourceDiag = @("DeInit 退订不符：摘要=False");
       CaseId = 118; CaseMust = @("成功送达文本、顺序或次数不符") },
    @{ Group = "G"; Name = "G2-卸载先清引用再取摘要"; File = "ModMain.cs";
       Old = "        var chapterAwardAnnounce = _onChapterAwardAnnounce;`n        if (chapterAwardAnnounce != null) ChapterAwardAnnouncer.OnAnnounce -= chapterAwardAnnounce;`n        _onChapterAwardAnnounce = null;";
       New = "        _onChapterAwardAnnounce = null;`n        var chapterAwardAnnounce = _onChapterAwardAnnounce;`n        if (chapterAwardAnnounce != null) ChapterAwardAnnouncer.OnAnnounce -= chapterAwardAnnounce;`n        _onChapterAwardAnnounce = null;";
       SourceDiag = @("DeInit 退订不符：摘要=False");
       CaseId = 118; CaseMust = @("成功送达文本、顺序或次数不符") },
    @{ Group = "H"; Name = "H-奖励格误改走被动路由"; File = "ModMain.cs";
       Old = "        var chapterAwardItemChanged = _onChapterAwardItemChanged`n            ??= (text) => A11yTolk.Speak(text, true);";
       New = "        var chapterAwardItemChanged = _onChapterAwardItemChanged`n            ??= (text) => SpeechRouter.Submit(SpeechSource.ChapterAward, text);";
       SourceDiag = @("奖励格接线不符：直接Tolk=False, 先减后加=True, 减=1, 加=1");
       CaseId = 105; CaseMust = @("模块处理实际 SpeechSource 或次数不符", "source=ChapterAward") },
    @{ Group = "I"; Name = "I-取消第3页挂起清理"; File = "BM\UI\ChapterAwardAnnouncer.cs";
       Old = "    public static void NotifySpeechIdle()`n    {`n        if (!_active || !_pendingEntry) return;`n        _pendingEntry = false;";
       New = "    public static void NotifySpeechIdle()`n    {`n        if (!_active || !_pendingEntry) return;";
       SourceDiag = @("NotifySpeechIdle 保护缺失：清挂起=False");
       CaseId = 107; CaseMust = @("成功送达文本、顺序或次数不符", "火铃") },
    @{ Group = "J"; Name = "J1-删除共享通知的ChapterAward接收方"; File = "ModMain.cs";
       RemoveLine = "                ChapterAwardAnnouncer.NotifySpeechIdle();";
       SourceDiag = @("共享空闲接线不符：+= 1, -= 1, 先减后加=True, ChapterOrder=-1");
       CaseId = 107; CaseMust = @("等待超时", "OnIdle补第3页首件") },
    @{ Group = "J"; Name = "J2-删除共享通知的BossRush接收方"; File = "ModMain.cs";
       RemoveLine = "                BossRushSettlementAnnouncer.NotifySpeechIdle();";
       SourceDiag = @("共享空闲接线不符：+= 1, -= 1, 先减后加=True, ChapterOrder=", "BossOrder=-1");
       CaseId = 111; CaseMust = @("等待超时", "共享OnIdle与旁听") },
    @{ Group = "K"; Name = "K-延时旧场次保护失效"; File = "BM\UI\ChapterAwardAnnouncer.cs";
       Old = "                    if (!_active || mySession != _session) return;   // 已被停止/被新一轮取代 → 静默放弃";
       New = "                    if (!_active) return;   // 已被停止/被新一轮取代 → 静默放弃";
       SourceDiag = @("TryStart 关键保护缺失：延时=True, 场次=False, 页码早退=True, 发布=True");
       CaseId = 102; CaseMust = @("结算模块事件次数或文本不符") },
    @{ Group = "L"; Name = "L-延时任务不跳过奖励页"; File = "BM\UI\ChapterAwardAnnouncer.cs";
       Old = "                    if (PageIndexOf(top) >= 3) return;";
       New = "                    // PageIndexOf(top) >= 3 removed";
       SourceDiag = @("TryStart 关键保护缺失：延时=True, 场次=True, 页码早退=False, 发布=True");
       CaseId = 103; CaseMust = @("Page=3 时旧任务不应播摘要") },
    @{ Group = "M"; Name = "M-共享OnIdle误订空处理函数"; File = "ModMain.cs";
       Old = "        PassiveSpeech.OnIdle += passiveIdle;";
       New = "        PassiveSpeech.OnIdle += () => { };";
       SourceDiag = @("共享空闲接线不符：+= 1, -= 1, 先减后加=False");
       CaseId = 107; CaseMust = @("等待超时", "OnIdle补第3页首件") },
    @{ Group = "N"; Name = "N-奖励格Init漏先退订"; File = "ModMain.cs";
       RemoveLine = "        ChapterAwardAnnouncer.OnItemChanged -= chapterAwardItemChanged;";
       SourceDiag = @("奖励格接线不符：直接Tolk=True, 先减后加=False, 减=0, 加=1");
       CaseId = 118; CaseMust = @("成功送达文本、顺序或次数不符", "获得龙胆，上品 | 获得龙胆，上品") }
)

$scan = @($variants | Where-Object { [string]::IsNullOrWhiteSpace($Only) -or $_.Group -eq $Only -or $_.Name -eq $Only })
if ($scan.Count -eq 0) { throw "未匹配到故障组 $Only" }
New-Item -ItemType Directory -Path $base -Force | Out-Null

$summary = New-Object System.Collections.Generic.List[string]
$summary.Add("ChapterAwardSpeechCheck 反向故障验证")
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

    $proj = Join-Path $copy.Tool "ChapterAwardSpeechCheck.csproj"
    $buildOut = & dotnet build $proj -c Release --nologo -v:minimal "-p:ModRoot=$($copy.ModRoot)" -p:NuGetAudit=false -p:UseSharedCompilation=false 2>&1
    $buildCode = $LASTEXITCODE
    Write-Utf8 (Join-Path $copy.Dir "build.txt") (($buildOut | ForEach-Object { $_.ToString() }) -join "`n")
    if ($buildCode -ne 0) {
        $summary.Add("$($v.Name)：编译失败，退出码 $buildCode（不能算检出）")
        $groupOk[$v.Group] = $false
        continue
    }
    $dll = Join-Path $copy.Tool "bin\Release\net8.0\ChapterAwardSpeechCheck.dll"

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
if ((Split-Path -Parent $resolvedBase) -eq $tempRoot -and (Split-Path -Leaf $resolvedBase) -match '^WkChapterAwardReverse-[0-9a-f]{32}$') {
    Remove-Item -LiteralPath $resolvedBase -Recurse -Force
}
if ($okCount -ne $scan.Count) { exit 1 }
exit 0