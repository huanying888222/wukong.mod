# ProgressSpeechCheck 反向验证：在仓库外独立临时副本中逐组注入故障。
# 每组从干净副本开始，先确认构建成功，再要求 migrated 检查退出 3 并命中指定诊断和场景。
param(
    [string]$ProgressToolRoot = "",
    [string]$FormalRoot = "",
    [string]$OnlyGroup = "",
    [ValidateSet("S0", "S3", "S4")]
    [string]$SourceSet = "S4"
)

$ErrorActionPreference = "Stop"
$toolRoot = if ([string]::IsNullOrWhiteSpace($ProgressToolRoot)) { Split-Path -Parent $PSScriptRoot } else { [IO.Path]::GetFullPath($ProgressToolRoot) }
$repo = Split-Path -Parent (Split-Path -Parent $toolRoot)
if ([string]::IsNullOrWhiteSpace($FormalRoot)) { $FormalRoot = Join-Path $repo "csharp\WkAccess" }
$FormalRoot = [IO.Path]::GetFullPath($FormalRoot)
$stamp = (Get-Date -Format "yyyyMMdd-HHmmss") + "-" + [guid]::NewGuid().ToString("N").Substring(0,8)
$evidence = Join-Path $toolRoot ("reports\reverse-validation-" + $stamp)
$base = Join-Path ([IO.Path]::GetTempPath()) ("WkProgressReverse-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $evidence -Force | Out-Null

$formalFiles = @(
    "BM\Features\Reward\RewardRules.cs",
    "A11yMod\Features\Reward\AchievementSpeechPolicy.cs",
    "A11yMod\Features\Reward\ChapterCardSpeechPolicy.cs",
    "A11yMod\Features\Reward\DropSpeechPolicy.cs",
    "A11yMod\Features\Reward\GourdReplyPolicy.cs",
    "A11yMod\Features\Reward\GuideTipSpeechPolicy.cs",
    "A11yMod\Features\Reward\PopupTextPolicy.cs",
    "A11yMod\Features\Reward\ProgressRewardPolicy.cs",
    "A11yMod\Features\Reward\RewardComposition.cs",
    "A11y\ReflectCache.cs",
    "A11y\PassiveSpeech.cs",
    "A11y\BannerHold.cs",
    "A11y\SpeechRouter.cs",
    "BM\UI\GuidePopboxSpeaker.cs",
    "BM\UI\BenchMarkPage.cs", "A11yMod\BenchMarkAnnouncer.cs",
    "A11yMod\SettingsMenu.cs",
    "ModMain.cs"
) + @(
    switch ($SourceSet) {
        "S0" { "BM\UI\PopupSpeaker.cs" }
        "S3" { "BM\UI\PopupSpeaker.cs"; "BM\UI\PopupSpeaker.Progress.cs" }
        "S4" { "BM\UI\PopupSpeaker.cs"; "BM\UI\PopupSpeaker.Progress.cs"; "BM\UI\PopupSpeaker.Drops.cs" }
    }
)

function Assert-FormalSourceSet {
    foreach ($rel in $formalFiles) {
        if (-not (Test-Path -LiteralPath (Join-Path $FormalRoot $rel) -PathType Leaf)) {
            throw "源集合 $SourceSet 缺少正式文件：$rel（$FormalRoot）"
        }
    }
    $popupDir = Join-Path $FormalRoot "BM\UI"
    $actual = @(Get-ChildItem -LiteralPath $popupDir -Filter "PopupSpeaker*.cs" -File | ForEach-Object Name | Sort-Object)
    $expected = @($formalFiles | Where-Object { $_ -like "BM\UI\PopupSpeaker*.cs" } | ForEach-Object { Split-Path -Leaf $_ } | Sort-Object)
    if (($actual -join "|") -ne ($expected -join "|")) {
        throw "源集合 $SourceSet 与正式根中的 PopupSpeaker 文件不一致：实际 $($actual -join ',')；预期 $($expected -join ',')"
    }
}

Assert-FormalSourceSet

function Copy-Text([string]$from, [string]$to) {
    New-Item -ItemType Directory -Path (Split-Path -Parent $to) -Force | Out-Null
    Copy-Item -LiteralPath $from -Destination $to -Force
}

function Set-TextUtf8([string]$path, [string]$text) {
    $dir = Split-Path -Parent $path
    if (-not [string]::IsNullOrWhiteSpace($dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    [IO.File]::WriteAllText($path, $text, (New-Object Text.UTF8Encoding($false)))
}

function Assert-One([string]$text, [string]$needle, [string]$label) {
    $count = ([regex]::Matches($text, [regex]::Escape($needle))).Count
    if ($count -ne 1) { throw "$label：预期命中一次，实际 $count 次：$needle" }
}

function New-Group([string]$name) {
    $dir = Join-Path $base $name
    $groupTool = Join-Path $dir "tools\ProgressSpeechCheck"
    $groupReports = Join-Path $dir "reports"
    New-Item -ItemType Directory -Path $groupTool -Force | Out-Null
    New-Item -ItemType Directory -Path $groupReports -Force | Out-Null
    foreach ($rel in $formalFiles) {
        Copy-Text (Join-Path $FormalRoot $rel) (Join-Path $dir "csharp\WkAccess\$rel")
    }
    Get-ChildItem -LiteralPath $toolRoot -File | Where-Object { $_.Extension -in @(".cs", ".csproj", ".ps1") } |
        ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $groupTool $_.Name) -Force }
    return @{ Dir = $dir; Tool = $groupTool; ModRoot = (Join-Path $dir "csharp\WkAccess"); Reports = $groupReports }
}

$groups = @(
    @{
        Name = "A-FlushProgress改回直接PassiveSpeech"
        File = "BM\UI\PopupSpeaker.cs"
        FileS3 = "BM\UI\PopupSpeaker.Progress.cs"
        FileS4 = "BM\UI\PopupSpeaker.Progress.cs"
        Replace = @("        OnProgressAnnounce?.Invoke(text);", "        PassiveSpeech.Announce(text);")
        Expect = "即使声音相同，也必须报缺少新事件"
        SourceDiagnostics = @(
            "PopupSpeaker.FlushProgress 直接调用 PassiveSpeech.Announce，缺少 OnProgressAnnounce 发布"
        )
        RequireScenario = $true
        CaseFile = "case-01.txt"
        ScenarioText = "进度事件文本或次数不符"
        ExtraChecks = @("history-call=1", "tolk-receive=1")
    },
    @{
        Name = "B-来源错写成ItemDrop"
        File = "ModMain.cs"
        Replace = @("SpeechSource.ProgressReward", "SpeechSource.ItemDrop")
        Expect = "正式源码检查必须报出具体错误来源"
        SourceDiagnostics = @(
            "ModMain.Init 的进度来源是 SpeechSource.ItemDrop，预期 SpeechSource.ProgressReward"
        )
        RequireScenario = $false
    },
    @{
        Name = "C-删掉Init先退订"
        File = "ModMain.cs"
        Remove = "        PopupSpeaker.OnProgressAnnounce -= progressAnnounce;"
        Expect = "Init 先退订缺失；实际提取接线执行两遍应复现两次送达"
        SourceDiagnostics = @(
            "ModMain.Init 缺少或重复进度先退订（-=）：实际 0 次，预期 1"
        )
        RequireScenario = $true
        CaseFile = "case-13.txt"
        ScenarioText = "模块处理函数应仍只有一份"
        ExtraChecks = @("progress-event=1", "progress-route=2", "tolk-receive=2")
    },
    @{
        Name = "D-漏掉正式订阅"
        File = "ModMain.cs"
        Remove = "        PopupSpeaker.OnProgressAnnounce += progressAnnounce;"
        Expect = "事件仍发布，模块无处理、无语音送达"
        SourceDiagnostics = @(
            "ModMain.Init 的进度正式订阅（+=）次数为 0，预期 1"
        )
        RequireScenario = $true
        CaseFile = "case-13.txt"
        ScenarioText = "等待超时"
        ExtraChecks = @("progress-event=1", "progress-route=0", "tolk-receive=0")
    },
    @{
        Name = "E-FlushProgress重复发布"
        File = "BM\UI\PopupSpeaker.cs"
        FileS3 = "BM\UI\PopupSpeaker.Progress.cs"
        FileS4 = "BM\UI\PopupSpeaker.Progress.cs"
        Replace = @("        OnProgressAnnounce?.Invoke(text);", "        OnProgressAnnounce?.Invoke(text);`r`n        OnProgressAnnounce?.Invoke(text);")
        Expect = "发布两次必须被事件和送达次数检出，不能被复查去重掩盖"
        SourceDiagnostics = @(
            "PopupSpeaker.FlushProgress 的 OnProgressAnnounce 发布次数为 2，预期 1"
        )
        RequireScenario = $true
        CaseFile = "case-01.txt"
        ScenarioText = "进度事件文本或次数不符"
        ExtraChecks = @("progress-event=2", "progress-route=2", "tolk-receive=2")
    },
    @{
        Name = "F-删除ProgressReward路由映射"
        File = "A11y\SpeechRouter.cs"
        Remove = "            case SpeechSource.ProgressReward:"
        Expect = "有效事件仍发布，模块也处理，但直连与 Tolk 都收不到"
        SourceDiagnostics = @(
            "SelectDelivery 未把 GuidePopbox、ItemDrop、BenchMarkResult、ProgressReward、GeneralPopup、ChapterAward、EndCredits、CombatTracker、BossRushSettlement 明确共同映射为 Passive"
        )
        RequireScenario = $true
        CaseFile = "case-01.txt"
        ScenarioText = "等待超时"
        ExtraChecks = @("progress-event=1", "progress-route=1", "direct-enter=0", "tolk-receive=0")
    },
    @{
        Name = "G1-漏掉卸载退订"
        File = "ModMain.cs"
        Remove = "        if (progressAnnounce != null) PopupSpeaker.OnProgressAnnounce -= progressAnnounce;"
        Expect = "保留退订语句检查，并让单独退订场景看到残留语音"
        SourceDiagnostics = @(
            "DeInit 的进度卸载退订（-=）次数为 0，预期 1"
        )
        RequireScenario = $true
        CaseFile = "case-14.txt"
        ScenarioText = "结果：失败"
        ExtraChecks = @("progress-route=1", "tolk-receive=1")
    },
    @{
        Name = "G2-退订前提前清空引用"
        File = "ModMain.cs"
        Replace = @("        var progressAnnounce = _onProgressAnnounce;", "        _onProgressAnnounce = null; var progressAnnounce = _onProgressAnnounce;")
        Expect = "有退订语句但提前清掉处理函数，顺序检查与场景都必须检出"
        SourceDiagnostics = @(
            "DeInit 必须先取出进度处理函数，再判空退订，最后清空引用一次"
        )
        RequireScenario = $true
        CaseFile = "case-14.txt"
        ScenarioText = "结果：失败"
        ExtraChecks = @("progress-route=1", "tolk-receive=1")
    },
    @{
        Name = "H-交换打坐等级和灵光点顺序"
        File = "BM\UI\PopupSpeaker.cs"
        FileS3 = "BM\UI\PopupSpeaker.Progress.cs"
        FileS4 = "A11yMod\Features\Reward\ProgressRewardPolicy.cs"
        Replace = @("            if (tp != null) parts.Add(tp);`r`n            if (lv != null) parts.Add(lv);", "            if (lv != null) parts.Add(lv);`r`n            if (tp != null) parts.Add(tp);")
        Expect = "完整打坐样例必须逐字失败"
        SourceDiagnostics = @(
            "FlushProgress 打坐输出顺序不是经验、灵光点、等级"
        )
        RequireScenario = $true
        CaseFile = "case-01.txt"
        ScenarioText = "复查 Add 文本或次数不符"
        ExtraChecks = @("等级提升，灵光点 +2")
    },
    @{
        Name = "I-删除灵光点对105的过滤"
        File = "BM\UI\PopupSpeaker.cs"
        FileS3 = "BM\UI\PopupSpeaker.Progress.cs"
        FileS4 = "A11yMod\Features\Reward\ProgressRewardPolicy.cs"
        Replace = @("if (part == ProgressPart.Talent && r == 105) return null;", "")
        Expect = "原因 105 的用例必须检出多报灵光点"
        SourceDiagnostics = @(
            "OnTalentPointChanged 丢失对原因 105 的过滤"
        )
        RequireScenario = $true
        CaseFile = "case-05.txt"
        ScenarioText = "复查 Add 文本或次数不符"
        ExtraChecks = @("等级提升，灵光点 +2")
    }
)

$summary = New-Object System.Collections.Generic.List[string]
$summary.Add("ProgressSpeechCheck 反向故障验证")
$summary.Add("时间：$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')")
$summary.Add("每个分组都在仓库外独立副本中修改一处；先构建成功，再运行完整 migrated 检查。")
$summary.Add("正式工作区未做破坏性修改。每组临时副本复制报告后删除。")
$summary.Add("")
$scanGroups = @($groups | Where-Object {
    [string]::IsNullOrWhiteSpace($OnlyGroup) -or ($_.Name -split '-', 2)[0] -eq $OnlyGroup -or $_.Name -eq $OnlyGroup
})
if ($scanGroups.Count -eq 0) { throw "未匹配到故障组 $OnlyGroup，未执行反向验证" }
New-Item -ItemType Directory -Path $base -Force | Out-Null
$detected = 0
foreach ($g in $scanGroups) {
    $group = New-Group $g.Name
    $rel = if ($g.ContainsKey("FileS4") -and $SourceSet -eq "S4") { $g.FileS4 }
        elseif ($g.ContainsKey("FileS3") -and $SourceSet -ne "S0") { $g.FileS3 }
        else { $g.File }
    $target = Join-Path $group.ModRoot $rel
    $text = [IO.File]::ReadAllText($target)
    if ($g.ContainsKey("Remove")) {
        $normalized = $text.Replace("`r`n", "`n")
        Assert-One $normalized ($g.Remove + "`n") $g.Name
        $normalized = $normalized.Replace($g.Remove + "`n", "")
        $text = $normalized.Replace("`n", "`r`n")
    }
    else {
        $text = $text.Replace("`r`n", "`n").Replace("`n", "`r`n")
        Assert-One $text $g.Replace[0] $g.Name
        $text = $text.Replace($g.Replace[0], $g.Replace[1])
    }
    Set-TextUtf8 $target $text

    $buildLog = Join-Path $group.Dir "build.txt"
    $buildOut = & dotnet build (Join-Path $group.Tool "ProgressSpeechCheck.csproj") -c Release --nologo -v:quiet "-p:ModRoot=$($group.ModRoot)" "-p:PopupSourceSet=$SourceSet" -p:NuGetAudit=false -p:UseSharedCompilation=false 2>&1
    $buildCode = $LASTEXITCODE
    Set-TextUtf8 $buildLog (($buildOut | ForEach-Object { $_.ToString() }) -join "`r`n")
    if ($buildCode -ne 0) {
        $summary.Add("$($g.Name)：编译失败，退出码 $buildCode（不能算检出）")
        $summary.Add("  日志：$(Join-Path $g.Name 'build.txt')")
        $summary.Add("")
        continue
    }

    $dll = Join-Path $group.Tool "bin\Release\net8.0\ProgressSpeechCheck.dll"
    $runOut = & dotnet $dll --mode migrated --root $group.ModRoot --report-root $group.Reports --source-set $SourceSet 2>&1
    $runCode = $LASTEXITCODE
    Set-TextUtf8 (Join-Path $group.Dir "console.txt") (($runOut | ForEach-Object { $_.ToString() }) -join "`r`n")

    $report = Get-ChildItem -LiteralPath $group.Reports -Directory | Sort-Object Name | Select-Object -Last 1
    if ($null -eq $report) {
        $summary.Add("$($g.Name)：编译成功，但未生成报告，退出码 $runCode")
        $summary.Add("")
        continue
    }

    $dest = Join-Path $evidence $g.Name
    New-Item -ItemType Directory -Path $dest -Force | Out-Null
    Copy-Item -LiteralPath $report.FullName -Destination (Join-Path $dest "report") -Recurse -Force
    Copy-Item -LiteralPath (Join-Path $group.Dir "console.txt") -Destination (Join-Path $dest "console.txt") -Force
    Copy-Item -LiteralPath $buildLog -Destination (Join-Path $dest "build.txt") -Force

    $reportText = [IO.File]::ReadAllText((Join-Path $report.FullName "打坐与升级奖励统一播报检查报告.txt"))
    $sourceFails = [regex]::Matches($reportText, "(?m)^\s*失败：.*$") | ForEach-Object { $_.Value.Trim() }
    $sourceFailText = ($sourceFails -join "`n")
    $missing = New-Object System.Collections.Generic.List[string]
    foreach ($diagnostic in $g.SourceDiagnostics) {
        if (-not $sourceFailText.Contains($diagnostic)) { $missing.Add($diagnostic) }
    }
    $hitSource = $missing.Count -eq 0

    $hitScenario = $true
    $missingScenario = New-Object System.Collections.Generic.List[string]
    if ($g.RequireScenario) {
        $casePath = Join-Path $report.FullName $g.CaseFile
        if (-not (Test-Path -LiteralPath $casePath)) {
            $hitScenario = $false
            $missingScenario.Add("缺少场景文件 $($g.CaseFile)")
        }
        else {
            $caseText = [IO.File]::ReadAllText($casePath)
            if (-not $caseText.Contains("结果：失败")) {
                $hitScenario = $false
                $missingScenario.Add("场景未失败")
            }
            if (-not $caseText.Contains($g.ScenarioText)) {
                $hitScenario = $false
                $missingScenario.Add("场景失败文本未命中：$($g.ScenarioText)")
            }
            foreach ($needle in $g.ExtraChecks) {
                if (-not $caseText.Contains($needle)) {
                    $hitScenario = $false
                    $missingScenario.Add("场景计数未命中：$needle")
                }
            }
        }
    }

    $summary.Add("$($g.Name)：编译成功，检查退出码 $runCode")
    $summary.Add("  预期检出：$($g.Expect)")
    if ($runCode -eq 3 -and $hitSource -and $hitScenario -and -not $reportText.Contains("执行错误：")) {
        $detected++
        $summary.Add("  已检出指定故障")
    }
    else {
        $summary.Add("  未通过反向验证。要求退出 3 且命中指定诊断和行为；实际源码匹配=$hitSource，行为匹配=$hitScenario")
    }
    if ($sourceFails.Count -gt 0) {
        $summary.Add("  源码检查失败：")
        foreach ($line in $sourceFails) { $summary.Add("    $line") }
    }
    else {
        $summary.Add("  源码检查失败：无")
    }
    if ($missing.Count -gt 0) {
        $summary.Add("  缺少源码诊断：")
        foreach ($line in $missing) { $summary.Add("    $line") }
    }
    if ($missingScenario.Count -gt 0) {
        $summary.Add("  缺少场景证据：")
        foreach ($line in $missingScenario) { $summary.Add("    $line") }
    }
    $summary.Add("  证据：$(Join-Path $g.Name 'report')")
    $summary.Add("")
}

$summary.Add("指定故障检出：$detected/$($scanGroups.Count)")
$summaryPath = Join-Path $evidence "反向验证汇总.txt"
Set-TextUtf8 $summaryPath ($summary -join "`r`n")
$summary | ForEach-Object { Write-Output $_ }
Write-Output "汇总证据：$summaryPath"

$resolvedBase = (Resolve-Path -LiteralPath $base).Path
$tempRoot = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path.TrimEnd('\')
if ((Split-Path -Parent $resolvedBase) -ne $tempRoot -or
    (Split-Path -Leaf $resolvedBase) -notmatch '^WkProgressReverse-[0-9a-f]{32}$') {
    throw "临时目录路径异常，已保留：$resolvedBase"
}
Remove-Item -LiteralPath $resolvedBase -Recurse -Force
if ($detected -ne $scanGroups.Count) { exit 1 }
exit 0
