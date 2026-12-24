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
$evidence = Join-Path $toolRoot ("reports\fix-reverse-validation-" + $stamp)
$base = Join-Path ([IO.Path]::GetTempPath()) ("WkDropFixReverse-" + [guid]::NewGuid().ToString("N"))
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

function Set-ContentUtf8([string]$path, [string]$text) {
    [IO.File]::WriteAllText($path, $text, (New-Object Text.UTF8Encoding($false)))
}

function Assert-ExactCount([string]$text, [string]$needle, [int]$expected, [string]$label) {
    $count = ([regex]::Matches($text, [regex]::Escape($needle))).Count
    if ($count -ne $expected) { throw "$label：预期命中 $expected 次，实际 $count 次：$needle" }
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

function Get-NewestReport([string]$groupTool) {
    $reports = Join-Path $groupTool "reports"
    if (-not (Test-Path -LiteralPath $reports)) { return $null }
    return Get-ChildItem -LiteralPath $reports -Directory | Sort-Object Name | Select-Object -Last 1
}

$summary = New-Object System.Collections.Generic.List[string]
$summary.Add("DropSpeechCheck 同种物品漏报专项整改反向验证")
$summary.Add("时间：$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')")
$summary.Add("每个分组都在仓库外独立副本中注入故障；先编译，再运行完整 migrated 检查。")
$summary.Add("要求指定场景重新失败，单凭其他失败不算检出。正式工作区未做破坏性修改。")
$summary.Add("")

$groups = @(
    @{
        Name = "G-撤销退场清理调用"
        Modify = "remove-cleanup-call"
        Expect = "原场景 6 与新增复用场景重新失败"
        MustFail = @(6, 24, 25, 26, 28, 29, 34, 35, 36)
    },
    @{
        Name = "H-未知状态误当已经退场"
        Modify = "unknown-as-exit"
        Expect = "小件/中件状态暂时读空恢复后的重播场景失败"
        MustFail = @(30, 31)
    }
)

$detected = 0
foreach ($g in $groups) {
    $group = New-Group $g.Name
    $popupRelative = if ($SourceSet -eq "S4") { "BM\UI\PopupSpeaker.Drops.cs" } else { "BM\UI\PopupSpeaker.cs" }
    $target = Join-Path $group.Dir "csharp\WkAccess\$popupRelative"
    $text = [IO.File]::ReadAllText($target)
    if ($g.Modify -eq "remove-cleanup-call") {
        $needle = "                ClearConfirmedExitedDropKeys(page);"
        Assert-ExactCount $text $needle 1 $g.Name
        $text = $text.Replace($needle, "                { }   // 反向验证：撤销退场清理")
    } elseif ($g.Modify -eq "unknown-as-exit") {
        $target = Join-Path $group.Dir "csharp\WkAccess\A11yMod\Features\Reward\DropSpeechPolicy.cs"
        $text = [IO.File]::ReadAllText($target)
        $needle = '=> state == "Min" || state == "HideComplete";'
        Assert-ExactCount $text $needle 1 $g.Name
        $text = $text.Replace($needle, '=> state != "Show";')
    } else {
        throw "未知反向验证类型：$($g.Modify)"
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
    $consolePath = Join-Path $group.Dir "console.txt"
    Set-ContentUtf8 $consolePath (($runOut | ForEach-Object { $_.ToString() }) -join "`r`n")

    $report = Get-NewestReport $group.Tool
    if ($null -eq $report) {
        $summary.Add("$($g.Name)：编译成功，但未生成报告，退出码 $runCode")
        $summary.Add("")
        continue
    }
    $dest = Join-Path $evidence $g.Name
    New-Item -ItemType Directory -Path $dest -Force | Out-Null
    Copy-Item -LiteralPath $report.FullName -Destination (Join-Path $dest "report") -Recurse -Force
    Copy-Item -LiteralPath $consolePath -Destination (Join-Path $dest "console.txt") -Force
    Copy-Item -LiteralPath $buildLog -Destination (Join-Path $dest "build.txt") -Force

    $reportText = [IO.File]::ReadAllText((Join-Path $report.FullName "物品掉落播报检查报告.txt"))
    $failedIds = @([regex]::Matches($reportText, "(?m)^\s*场景 (\d+) \[失败\].*$") |
        ForEach-Object { [int]$_.Groups[1].Value } | Sort-Object -Unique)
    $missing = @($g.MustFail | Where-Object { $failedIds -notcontains $_ })

    $summary.Add("$($g.Name)：编译成功，检查退出码 $runCode")
    $summary.Add("  预期检出：$($g.Expect)")
    $summary.Add("  要求失败的场景：$($g.MustFail -join ',')")
    $summary.Add("  实际失败场景：$($failedIds -join ',')")
    if ($runCode -eq 3 -and $missing.Count -eq 0) {
        $detected++
        $summary.Add("  已检出指定故障")
    } else {
        $summary.Add("  未通过反向验证：要求退出 3 且上述要求场景全部失败；缺少 $($missing -join ',')")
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
    (Split-Path -Leaf $resolvedBase) -notmatch '^WkDropFixReverse-[0-9a-f]{32}$') {
    throw "临时目录路径异常，已保留：$resolvedBase"
}
Remove-Item -LiteralPath $resolvedBase -Recurse -Force
if ($detected -ne $groups.Count) { exit 1 }
exit 0
