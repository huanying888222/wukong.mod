param(
    [string]$DropToolRoot = "",
    [string]$FormalRoot = "",
    [ValidateSet("S0", "S3", "S4")]
    [string]$SourceSet = "S4"
)

$ErrorActionPreference = "Stop"
$toolRoot = if ([string]::IsNullOrWhiteSpace($DropToolRoot)) { Split-Path -Parent $PSScriptRoot } else { [IO.Path]::GetFullPath($DropToolRoot) }
$repo = Split-Path -Parent (Split-Path -Parent $toolRoot)
if ([string]::IsNullOrWhiteSpace($FormalRoot)) { $FormalRoot = Join-Path $repo "csharp\WkAccess" }
$FormalRoot = [IO.Path]::GetFullPath($FormalRoot)
$stamp = (Get-Date -Format "yyyyMMdd-HHmmss") + "-" + [guid]::NewGuid().ToString("N").Substring(0,8)
$evidence = Join-Path $toolRoot ("reports\reverse-validation-" + $stamp)
$base = Join-Path ([IO.Path]::GetTempPath()) ("WkDropReverse-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $evidence -Force | Out-Null
New-Item -ItemType Directory -Path $base -Force | Out-Null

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
    "A11yMod\SettingsMenu.cs",
    "A11yMod\Patches\DropWidgets.cs",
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

function Assert-One([string]$text, [string]$needle, [string]$label) {
    $count = ([regex]::Matches($text, [regex]::Escape($needle))).Count
    if ($count -ne 1) { throw "$label：预期命中一次，实际 $count 次：$needle" }
}

function New-Group([string]$name) {
    $dir = Join-Path $base $name
    $groupTool = Join-Path $dir "tools\DropSpeechCheck"
    New-Item -ItemType Directory -Path $groupTool -Force | Out-Null
    foreach ($rel in $formalFiles) {
        Copy-Text (Join-Path $FormalRoot $rel) (Join-Path $dir "csharp\WkAccess\$rel")
    }
    Get-ChildItem -LiteralPath $toolRoot -File | Where-Object { $_.Extension -in @(".cs", ".csproj", ".ps1", ".bat", ".md", ".gitignore") } |
        ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $groupTool -Force }
    return @{ Dir = $dir; Tool = $groupTool; ModRoot = (Join-Path $dir "csharp\WkAccess") }
}

function Set-ContentUtf8([string]$path, [string]$text) {
    [IO.File]::WriteAllText($path, $text, (New-Object Text.UTF8Encoding($false)))
}

function Get-NewestReport([string]$groupTool) {
    $reports = Join-Path $groupTool "reports"
    if (-not (Test-Path -LiteralPath $reports)) { return $null }
    return Get-ChildItem -LiteralPath $reports -Directory | Sort-Object Name | Select-Object -Last 1
}

$summary = New-Object System.Collections.Generic.List[string]
$summary.Add("DropSpeechCheck 反向故障验证")
$summary.Add("时间：$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')")
$summary.Add("每个分组都在仓库外独立副本中修改一处；先构建，再运行完整 migrated 检查。")
$summary.Add("正式工作区未做破坏性修改。每组临时副本复制报告后删除。")
$summary.Add("")

$groups = @(
    @{ Name = "A-掉落恢复直接调用被动通道"; File = "BM\UI\PopupSpeaker.cs"; FileS4 = "BM\UI\PopupSpeaker.Drops.cs"; Replace = @("        OnDropAnnounce?.Invoke(text);", "        PassiveSpeech.Announce(text);"); Expect = "源码检查的掉落直接发布兜底；多数掉落场景收不到 drop-publish" },
    @{ Name = "B-ItemDrop错写成GuidePopbox"; File = "ModMain.cs"; Replace = @("SpeechSource.ItemDrop", "SpeechSource.GuidePopbox"); Expect = "源码检查的来源/处理函数" },
    @{ Name = "C-Init删掉先退订"; File = "ModMain.cs"; Remove = "        PopupSpeaker.OnDropAnnounce -= dropAnnounce;"; Expect = "源码检查的初始化先摘再订与接线次数" },
    @{ Name = "D-重复发布一次"; File = "BM\UI\PopupSpeaker.cs"; FileS4 = "BM\UI\PopupSpeaker.Drops.cs"; Replace = @("        OnDropAnnounce?.Invoke(text);", "        OnDropAnnounce?.Invoke(text);`r`n        OnDropAnnounce?.Invoke(text);"); Expect = "源码检查的发布次数；行为场景的重复提交/播报" },
    @{ Name = "E-取消ItemDrop路由映射"; File = "A11y\SpeechRouter.cs"; Remove = "            case SpeechSource.ItemDrop:"; Expect = "源码检查的 ItemDrop 映射；掉落场景漏播" },
    @{ Name = "F-Init删掉正式订阅"; File = "ModMain.cs"; Remove = "        PopupSpeaker.OnDropAnnounce += dropAnnounce;"; Expect = "源码检查的正式订阅次数" },
    @{ Name = "I-进度奖励重复发布"; File = "BM\UI\PopupSpeaker.cs"; FileS3 = "BM\UI\PopupSpeaker.Progress.cs"; FileS4 = "BM\UI\PopupSpeaker.Progress.cs"; Replace = @("        OnProgressAnnounce?.Invoke(text);", "        OnProgressAnnounce?.Invoke(text);`r`n        OnProgressAnnounce?.Invoke(text);"); Expect = "即使掉落场景全通过，也须单独检出进度奖励发布两次" }
)

# 正常版本也可能有行为场景失败，不能只看退出码。每组都必须命中对应的源码诊断。
$expectedFailures = @{
    A = "FlushPendingDropSpeech 的发布次数为 0"
    B = "SpeechSource.ItemDrop 在 ModMain 出现 0 次"
    C = "ModMain 的掉落事件接线次数异常：Init 1，DeInit 1"
    D = "FlushPendingDropSpeech 的发布次数为 2"
    E = "SelectDelivery 的 ItemDrop/GuidePopbox 映射不完整"
    F = "ModMain 的掉落事件接线次数异常：Init 1，DeInit 1"
    I = "FlushProgress 的 OnProgressAnnounce 引用次数为 2，预期 1"
}
$detected = 0
foreach ($g in $groups) {
    $group = New-Group $g.Name
    $rel = if ($g.ContainsKey("FileS4") -and $SourceSet -eq "S4") { $g.FileS4 }
        elseif ($g.ContainsKey("FileS3") -and $SourceSet -ne "S0") { $g.FileS3 }
        else { $g.File }
    $target = Join-Path $group.Dir "csharp\WkAccess\$rel"
    $text = [IO.File]::ReadAllText($target)
    if ($g.ContainsKey("Remove")) {
        Assert-One $text $g.Remove $g.Name
        $text = $text.Replace($g.Remove, "")
    } else {
        Assert-One $text $g.Replace[0] $g.Name
        $text = $text.Replace($g.Replace[0], $g.Replace[1])
    }
    Set-ContentUtf8 $target $text

    $buildLog = Join-Path $group.Dir "build.txt"
    $buildOut = & dotnet build (Join-Path $group.Tool "DropSpeechCheck.csproj") -c Release --nologo -v:quiet "-p:ModRoot=$($group.ModRoot)" "-p:PopupSourceSet=$SourceSet" -p:NuGetAudit=false 2>&1
    $buildCode = $LASTEXITCODE
    Set-ContentUtf8 $buildLog (($buildOut | ForEach-Object { $_.ToString() }) -join "`r`n")
    if ($buildCode -ne 0) {
        $summary.Add("$($g.Name)：编译失败，退出码 $buildCode（不能算检出）")
        $summary.Add("  日志：$(Join-Path $g.Name 'build.txt')")
        $summary.Add("")
        continue
    }

    $dll = Join-Path $group.Tool "bin\Release\net8.0\DropSpeechCheck.dll"
    $runOut = & dotnet $dll --mode migrated --root $group.ModRoot --source-set $SourceSet 2>&1
    $runCode = $LASTEXITCODE
    Set-ContentUtf8 (Join-Path $group.Dir "console.txt") (($runOut | ForEach-Object { $_.ToString() }) -join "`r`n")

    $report = Get-NewestReport $group.Tool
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

    $reportText = [IO.File]::ReadAllText((Join-Path $report.FullName "物品掉落播报检查报告.txt"))
    $scenarioFails = [regex]::Matches($reportText, "(?m)^\s*场景 (\d+) \[失败\].*$") | ForEach-Object { $_.Value.Trim() }
    $sourceFails = [regex]::Matches($reportText, "(?m)^\s*失败：.*$") | ForEach-Object { $_.Value.Trim() }
    $summary.Add("$($g.Name)：编译成功，检查退出码 $runCode")
    $summary.Add("  预期检出：$($g.Expect)")
    $diagnostic = $expectedFailures[$g.Name.Substring(0, 1)]
    if ($runCode -eq 3 -and ($sourceFails -join "`n").Contains("失败：" + $diagnostic)) {
        $detected++
        $summary.Add("  已检出指定故障")
    } else {
        $summary.Add("  未通过反向验证，要求退出 3 且命中：$diagnostic")
    }
    if ($sourceFails.Count -gt 0) {
        $summary.Add("  源码检查失败：")
        foreach ($line in $sourceFails) { $summary.Add("    $line") }
    } else {
        $summary.Add("  源码检查失败：无")
    }
    if ($scenarioFails.Count -gt 0) {
        $summary.Add("  场景失败：")
        foreach ($line in $scenarioFails) { $summary.Add("    $line") }
    } else {
        $summary.Add("  场景失败：无")
    }
    $summary.Add("  证据：$(Join-Path $g.Name 'report')")
    $summary.Add("")
}

$summary.Add("指定故障检出：$detected/$($groups.Count)")
$summaryPath = Join-Path $evidence "反向验证汇总.txt"
Set-ContentUtf8 $summaryPath ($summary -join "`r`n")
$summary | ForEach-Object { Write-Output $_ }
Write-Output "汇总证据：$summaryPath"

$resolvedBase = (Resolve-Path -LiteralPath $base).Path
if ((Split-Path -Parent $resolvedBase) -ne (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path.TrimEnd('\') -or
    (Split-Path -Leaf $resolvedBase) -notmatch '^WkDropReverse-[0-9a-f]{32}$') {
    throw "临时目录路径异常，已保留：$resolvedBase"
}
Remove-Item -LiteralPath $resolvedBase -Recurse -Force
if ($detected -ne $groups.Count) { exit 1 }
exit 0
