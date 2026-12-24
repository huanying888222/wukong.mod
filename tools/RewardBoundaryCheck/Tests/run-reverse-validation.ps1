param(
    [string]$FormalRoot = "",
    [string]$ToolRoot = ""
)

# Reward 组反向故障验证（第三步以后新增）：十组故障，各自只破坏一条规则。
# 每组都在仓库外临时副本中注入、编译并运行目标场景；正式源码根只读。
$ErrorActionPreference = "Stop"
$toolDir = if ([string]::IsNullOrWhiteSpace($ToolRoot)) { Split-Path -Parent $PSScriptRoot } else { [IO.Path]::GetFullPath($ToolRoot) }
$repo = Split-Path -Parent (Split-Path -Parent $toolDir)
if ([string]::IsNullOrWhiteSpace($FormalRoot)) { $FormalRoot = Join-Path $repo "csharp\WkAccess" }
$FormalRoot = [IO.Path]::GetFullPath($FormalRoot)
$stamp = (Get-Date -Format "yyyyMMdd-HHmmss") + "-" + [guid]::NewGuid().ToString("N").Substring(0,8)
$evidence = Join-Path $toolDir ("reports\reverse-validation-" + $stamp)
$tempRoot = [IO.Path]::GetTempPath()
if ([string]::IsNullOrWhiteSpace($tempRoot)) { $tempRoot = $env:TEMP }
if ([string]::IsNullOrWhiteSpace($tempRoot)) { $tempRoot = Join-Path $repo "scratch" }
$base = Join-Path $tempRoot ("WkRewardReverse-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $evidence -Force | Out-Null
New-Item -ItemType Directory -Path $base -Force | Out-Null

function Set-ContentUtf8([string]$path, [string]$text) {
    New-Item -ItemType Directory -Path (Split-Path -Parent $path) -Force | Out-Null
    [IO.File]::WriteAllText($path, $text, (New-Object Text.UTF8Encoding($false)))
}

function Assert-One([string]$text, [string]$needle, [string]$label) {
    $count = ([regex]::Matches($text, [regex]::Escape($needle))).Count
    if ($count -ne 1) { throw "$label：预期命中一次，实际 $count 次：$needle" }
}

function Copy-Tool([string]$name, [string]$destRoot) {
    $src = Join-Path (Join-Path $repo "tools") $name
    $dst = Join-Path $destRoot ("tools\" + $name)
    New-Item -ItemType Directory -Path $dst -Force | Out-Null
    Get-ChildItem -LiteralPath $src -File |
        Where-Object { $_.Extension -in @(".cs", ".csproj", ".ps1", ".bat") } |
        ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $dst -Force }
    return $dst
}

function Copy-Formal([string]$rel, [string]$destRoot) {
    $from = Join-Path $FormalRoot $rel
    if (-not (Test-Path -LiteralPath $from -PathType Leaf)) { throw "缺少正式文件：$rel" }
    $to = Join-Path $destRoot ("csharp\WkAccess\" + $rel)
    Set-ContentUtf8 $to ([IO.File]::ReadAllText($from))
}

function Build-Tool([string]$csproj, [string]$modRoot, [string]$log) {
    $out = & dotnet build $csproj -c Release --nologo -v:quiet "-p:ModRoot=$modRoot" -p:NuGetAudit=false 2>&1
    $code = $LASTEXITCODE
    Set-ContentUtf8 $log (($out | ForEach-Object { $_.ToString() }) -join "`r`n")
    return $code
}

$summary = New-Object System.Collections.Generic.List[string]
$summary.Add("RewardBoundaryCheck 反向故障验证")
$summary.Add("时间：$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')")
$summary.Add("每组在仓库外独立副本中注入一处故障，先编译，再运行指定正式场景。")
$summary.Add("正式工作区只读；临时副本结束后删除。")
$summary.Add("")

$popupFiles = @(
    "BM\Features\Reward\RewardRules.cs",
    "A11yMod\Features\Reward\RewardComposition.cs",
    "A11y\ReflectCache.cs", "A11y\PassiveSpeech.cs", "A11y\BannerHold.cs", "A11y\SpeechRouter.cs",
    "BM\UI\PopupSpeaker.cs", "BM\UI\PopupSpeaker.Progress.cs", "BM\UI\PopupSpeaker.Drops.cs",
    "BM\Features\Page\PageGuidePopboxReader.cs",
    "A11yMod\Features\Page\PageGuidePopboxPolicy.cs",
    "A11yMod\Features\Page\PageGuidePopboxPresenter.cs",
    "BM\Features\Page\PageContracts.cs",
    "A11yMod\Features\Page\PageItemFocusPolicy.cs",
    "BM\UI\BagItemTracker.cs",
    "BM\UI\GuidePopboxSpeaker.cs", "BM\UI\CommTipsSpeaker.cs", "BM\UI\BenchMarkPage.cs",
    "BM\UI\GuideTipSpeaker.cs", "BM\UI\AchievementAnnouncer.cs", "BM\UI\AchievementNameFallback.cs",
    "BM\UI\DescText.cs", "BM\UI\ConfirmSpeaker.cs",
    "BM\Features\Reward\GuideTipGroupReader.cs",
    "A11yMod\Features\Reward\AchievementSpeechPolicy.cs", "A11yMod\Features\Reward\GuideTipSpeechPolicy.cs",
    "A11yMod\Features\Reward\DropSpeechPolicy.cs", "A11yMod\Features\Reward\ProgressRewardPolicy.cs",
    "A11yMod\Features\Reward\PopupTextPolicy.cs", "A11yMod\Features\Reward\ChapterCardSpeechPolicy.cs",
    "A11yMod\Features\Reward\GourdReplyPolicy.cs",
    "A11yMod\BenchMarkAnnouncer.cs", "A11yMod\SettingsMenu.cs", "ModMain.cs"
)
$chapterFiles = @(
    "A11y\ReflectCache.cs", "A11y\PassiveSpeech.cs", "A11y\BannerHold.cs", "A11y\SpeechRouter.cs",
    "BM\UI\ChapterAwardAnnouncer.cs", "BM\SceneMonitor.cs", "BM\SceneMonitor.Polling.cs",
    "A11yMod\Patches\UIChapterAward.cs", "ModMain.cs"
)
$bossFiles = @(
    "A11y\ReflectCache.cs", "A11y\PassiveSpeech.cs", "A11y\BannerHold.cs", "A11y\SpeechRouter.cs",
    "BM\UI\BossRushSettlementAnnouncer.cs", "BM\UI\ChapterAwardAnnouncer.cs",
    "A11yMod\Patches\UIBossRushSettlement.cs", "BM\SceneMonitor.Polling.cs", "ModMain.cs"
)

$groups = @(
    @{ Name = "A-提前释放物品防重"; Target = "A11yMod\Features\Reward\DropSpeechPolicy.cs";
       Old = '=> state == "Min" || state == "HideComplete";'; New = '=> state != "Show";';
       Tool = "RewardBoundaryCheck"; Case = 5003; Files = $popupFiles;
       Expect = "未知/读空状态被当成退场，Reward-R03 恢复后同物重播" },
    @{ Name = "B-退场不释放"; Target = "A11yMod\Features\Reward\DropSpeechPolicy.cs";
       Old = '=> state == "Min" || state == "HideComplete";'; New = '=> false;';
       Tool = "RewardBoundaryCheck"; Case = 5001; Files = $popupFiles;
       Expect = "明确退场后同槽复用不再播报，Reward-R01 第二次同物丢失" },
    @{ Name = "C-旧计时器领取新批"; Target = "BM\UI\PopupSpeaker.Progress.cs";
       Regex = '(?s)if \(!ReferenceEquals\(\s*System\.Threading\.Interlocked\.CompareExchange\(ref _progressTicket, null, ticket\),\s*ticket\)\)\s*return;\s*';
       Tool = "RewardBoundaryCheck"; Case = 5007; Files = $popupFiles;
       Expect = "旧合句回调提前交出新批，Reward-R07 旧回调发布新句" },
    @{ Name = "D-通关奖励格改排队"; Target = "BM\UI\ChapterAwardAnnouncer.cs";
       Old = 'OnItemChanged?.Invoke(text);'; New = 'OnAnnounce?.Invoke(text);';
       Tool = "ChapterAwardSpeechCheck"; Case = 105; Files = $chapterFiles;
       Expect = "通关奖励格不再走即时通道，ChapterAward 用例105 物品事件缺失" },
    @{ Name = "E-错误抑制Boss乙格"; Target = "BM\UI\BossRushSettlementAnnouncer.cs";
       Old = "        if (key == _lastAwardKey) return;`r`n        _lastAwardKey = key;";
       New = "        if (key == _lastAwardKey) return;`r`n        if (name == `"石虎节`" && _lastAwardKey.Length > 0) return;`r`n        _lastAwardKey = key;";
       Tool = "BossRushSettlementSpeechCheck"; Case = 402; Files = $bossFiles;
       Expect = "误删乙格，BossRush 用例402缺少石虎节" },
    @{ Name = "F-仅丢回到甲"; Target = "BM\UI\BossRushSettlementAnnouncer.cs";
       Old = '        _lastAwardKey = key;';
       New = '        bool skipReturn = name == "虹霓云绦" && _lastAwardKey.StartsWith("石虎节|", StringComparison.Ordinal); _lastAwardKey = key; if (skipReturn) return;';
       Tool = "BossRushSettlementSpeechCheck"; Case = 402; Files = $bossFiles;
       Expect = "甲乙甲最后一甲丢失，前两格与翻页后乙保留" },
    @{ Name = "G-合句错误延长"; Target = "BM\UI\PopupSpeaker.Progress.cs";
       Old = "ProgressCoalesceMs = 60;"; New = "ProgressCoalesceMs = 600;";
       Tool = "RewardBoundaryCheck"; Case = 5006; Files = $popupFiles;
       Expect = "合句计时请求必须为60ms" },
    @{ Name = "H-成就旧轮复活"; Target = "BM\UI\AchievementAnnouncer.cs";
       Old = "if (!ReferenceEquals(session, _session)) return;" ; New = "";
       Tool = "RewardBoundaryCheck"; Case = 4101; Files = $popupFiles;
       Expect = "旧成就串入新轮" },
    @{ Name = "I-题面换题漏读"; Target = "BM\UI\ConfirmSpeaker.cs";
       Old = "        if (ReferenceEquals(page, _dialog))"; New = "        if (ReferenceEquals(page, _dialog) && _announced) return; if (ReferenceEquals(page, _dialog))";
       Tool = "RewardBoundaryCheck"; Case = 4103; Files = $popupFiles;
       Expect = "同窗第二题" },
    @{ Name = "J-错误读取教学节点"; Target = "BM\Features\Reward\GuideTipGroupReader.cs";
       Old = "if (!accepts(type)) return null;"; New = "if (!accepts(type)) { GameDBRuntime.GetGuideNodeDesc(301); return null; }";
       Tool = "RewardBoundaryCheck"; Case = 4001; Files = $popupFiles;
       Expect = "非 Normal 组不应读取节点" }
)

$detected = 0
foreach ($g in $groups) {
    $dir = Join-Path $base $g.Name
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
    foreach ($rel in $g.Files) { Copy-Formal $rel $dir }
    $groupTool = Copy-Tool $g.Tool $dir
    $target = Join-Path $dir ("csharp\WkAccess\" + $g.Target)
    $text = [IO.File]::ReadAllText($target)
    if ($g.Case -eq 4101) {
        if ([regex]::Matches($text,[regex]::Escape($g.Old)).Count -ne 2) { throw "成就批次检查点不匹配" }
        $text = $text.Replace($g.Old, $g.New)
    } elseif ($g.ContainsKey("Regex")) {
        $matches = [regex]::Matches($text, $g.Regex)
        if ($matches.Count -ne 1) { throw "$($g.Name)：预期命中一次，实际 $($matches.Count) 次" }
        $text = [regex]::Replace($text, $g.Regex, "")
    } else {
        Assert-One $text $g.Old $g.Name
        $text = $text.Replace($g.Old, $g.New)
    }
    Set-ContentUtf8 $target $text

    $modRoot = Join-Path $dir "csharp\WkAccess"
    $csproj = Join-Path $groupTool ($g.Tool + ".csproj")
    $buildLog = Join-Path $dir "build.txt"
    $buildCode = Build-Tool $csproj $modRoot $buildLog
    if ($buildCode -ne 0) {
        $summary.Add("$($g.Name)：编译失败，退出码 $buildCode（不能算检出）")
        $summary.Add("  日志：$(Join-Path $g.Name 'build.txt')")
        continue
    }

    $dll = Join-Path $groupTool ("bin\Release\net8.0\" + $g.Tool + ".dll")
    $caseArgs = @("--case", $g.Case, "--mode", "migrated", "--root", $modRoot)
    if ($g.Tool -eq "RewardBoundaryCheck") { $caseArgs += @("--source-set", "S4") }
    $runOut = & dotnet $dll @caseArgs 2>&1
    $runCode = $LASTEXITCODE
    $console = ($runOut | ForEach-Object { $_.ToString() }) -join "`r`n"
    Set-ContentUtf8 (Join-Path $dir "console.txt") $console

    $dest = Join-Path $evidence $g.Name
    New-Item -ItemType Directory -Path $dest -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $dir "console.txt") -Destination (Join-Path $dest "console.txt") -Force
    Copy-Item -LiteralPath $buildLog -Destination (Join-Path $dest "build.txt") -Force

    $summary.Add("$($g.Name)：编译成功，检查退出码 $runCode")
    $summary.Add("  预期检出：$($g.Expect)")
    $needle = switch ($g.Case) {
        5003 { "恢复后同物不得重播" }
        5001 { "同槽再获得同物再次发布" }
        5007 { "旧回调不得发布" }
        105  { "实际 source=ChapterAward" }
        402  { "成功送达文本、顺序或次数不符" }
        default { $g.Expect }
    }
    $diagnostic = ($console -split "`r?`n" | Where-Object { $_ -like "结果：失败*" } | Select-Object -First 1)
    $hit = $diagnostic -and $diagnostic.Contains($needle)
    if ($g.Case -eq 402 -and $hit) {
        $actual = ($diagnostic -split "，实际 ",2)[-1]
        $labels = ([regex]::Matches($actual, "奖励 (虹霓云绦|石虎节)，") | ForEach-Object { $_.Groups[1].Value }) -join "/"
        $hit = if ($g.Name.StartsWith("F-")) { $labels -eq "虹霓云绦/石虎节/石虎节" } else { $labels -eq "虹霓云绦" }
    }
    if ($runCode -eq 3 -and $console -match "(?m)^用例 $($g.Case)（" -and $hit) {
        $detected++
        $summary.Add("  已检出指定故障（指定场景返回 3 且输出「结果：失败」）")
    } else {
        $summary.Add("  未通过反向验证：需要退出码 3 且指定场景输出「结果：失败」")
    }
    $failLine = ($console -split "`r?`n" | Where-Object { $_ -like "*结果：失败*" } | Select-Object -First 1)
    if ($failLine) { $summary.Add("  场景失败行：$($failLine.Trim())") }
    $summary.Add("  证据：$(Join-Path $g.Name 'console.txt')")
    $summary.Add("")
}

# 原副本复跑：同样场景在未注入的正式源码上应全部通过。
$recovered = 0
foreach ($check in $groups) {
    $csproj = Join-Path (Join-Path (Join-Path $repo "tools") $check.Tool) ($check.Tool + ".csproj")
    $buildCode = Build-Tool $csproj $FormalRoot (Join-Path $evidence ("formal-build-" + $check.Tool + "-" + $check.Case + ".txt"))
    if ($buildCode -ne 0) { $summary.Add("原副本构建失败：$($check.Tool) 用例$($check.Case)（退出码 $buildCode）"); continue }
    $dll = Join-Path (Join-Path (Join-Path $repo "tools") $check.Tool) ("bin\Release\net8.0\" + $check.Tool + ".dll")
    $caseArgs = @("--case", $check.Case, "--mode", "migrated", "--root", $FormalRoot)
    if ($check.Tool -eq "RewardBoundaryCheck") { $caseArgs += @("--source-set", "S4") }
    $out = & dotnet $dll @caseArgs 2>&1
    $code = $LASTEXITCODE
    $plain = ($out | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine
    Set-ContentUtf8 (Join-Path $evidence ("formal-" + $check.Name + ".txt")) $plain
    if ($code -eq 0 -and $plain -match "(?m)^用例 $($check.Case)（" -and $plain -match "(?m)^结果：通过\s*$") { $recovered++ }
    $summary.Add("原副本复跑 $($check.Tool) 用例$($check.Case)：退出码 $code（要求 0）")
}

$summary.Add("原版恢复：$recovered/$($groups.Count)")
$summary.Add("指定故障检出：$detected/$($groups.Count)")
$summaryPath = Join-Path $evidence "反向验证汇总.txt"
Set-ContentUtf8 $summaryPath ($summary -join "`r`n")
$summary | ForEach-Object { Write-Output $_ }
Write-Output "汇总证据：$summaryPath"

try {
    $resolvedBase = (Resolve-Path -LiteralPath $base).Path
    if ((Split-Path -Parent $resolvedBase) -eq (Resolve-Path -LiteralPath $tempRoot).Path.TrimEnd('\') -and (Split-Path -Leaf $resolvedBase) -match '^WkRewardReverse-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolvedBase -Recurse -Force
    }
} catch { }
if ($groups.Count -ne 10 -or $detected -ne $groups.Count -or $recovered -ne $groups.Count) { exit 1 }
exit 0
