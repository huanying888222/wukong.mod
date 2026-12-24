# ProgressSpeechCheck R01 专项反向验证：在仓库外独立副本中逐组注入最小故障。
# 每组从修后干净源码开始；先确认构建成功，再要求指定单测与完整 migrated 检查命中预期。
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
$evidence = Join-Path $toolRoot ("reports\r01-reverse-validation-" + $stamp)
$base = Join-Path ([IO.Path]::GetTempPath()) ("WkProgressR01Reverse-" + [guid]::NewGuid().ToString("N"))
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

function Replace-RegexOnce([string]$text, [string]$pattern, [string]$replacement, [string]$label) {
    $matches = [regex]::Matches($text, $pattern)
    if ($matches.Count -ne 1) { throw "$label：预期唯一命中，实际 $($matches.Count) 次" }
    return [regex]::Replace($text, $pattern, $replacement)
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

function Invoke-Case([string]$dll, [string]$modRoot, [int]$caseId, [string]$logPath) {
    # ProgressSpeechCheck 输出 UTF-8。显式解码，避免中文系统默认代码页把正确的诊断读成乱码。
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = "dotnet"
    $info.Arguments = '"{0}" --case {1} --mode migrated --root "{2}" --source-set {3}' -f $dll, $caseId, $modRoot, $SourceSet
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.StandardOutputEncoding = [Text.Encoding]::UTF8
    $info.StandardErrorEncoding = [Text.Encoding]::UTF8
    $process = [Diagnostics.Process]::Start($info)
    try {
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $process.WaitForExit()
        $text = $stdout.GetAwaiter().GetResult() + $stderr.GetAwaiter().GetResult()
        Set-TextUtf8 $logPath $text
        return @{ Code = $process.ExitCode; Text = $text.Replace("`r`n", "`n") }
    }
    finally { $process.Dispose() }
}

$groups = @(
    @{
        Name = "A-去掉游戏线程执行时凭证校验"
        Location = "BM\UI\PopupSpeaker.Progress.cs（S3/S4；S0 为主文件） : QueueProgressPart 内层游戏线程回调的 CompareExchange 凭证校验"
        Kind = "A"
        SingleCase = 10
        SingleExpect = 2
        SingleNeedles = @(
            "结果：已知问题复现",
            "执行旧回调后历史调用 2 次",
            "tolk-receive:获得经验120 | tolk-receive:等级提升 | tolk-receive:灵光点 +2"
        )
        ExtraCase = 31
        ExtraExpect = 3
        ExtraNeedles = @(
            "结果：失败 - 旧任务提前交出了后来的奖励",
            "旧任务额外交出了 1 句"
        )
        ReportNeedles = @(
            "场景 10 [已知问题复现]",
            "场景 31 [失败]",
            "场景 32 [失败]",
            "旧任务提前交出了后来的奖励"
        )
        Expect = "单测 10 号严格复现三句并退出 2；31 号提前交出；完整扩项因普通新增场景失败退出 3"
    },
    @{
        Name = "B-同来源续期复用旧凭证"
        Location = "BM\UI\PopupSpeaker.Progress.cs（S3/S4；S0 为主文件） : QueueProgressPart 仅来源切换时换票，同来源续期沿用旧凭证"
        Kind = "B"
        SingleCase = 33
        SingleExpect = 3
        SingleNeedles = @(
            "结果：失败 - 旧任务提前交出了后来的奖励",
            "旧任务额外交出了 1 句",
            "tolk-receive:获得经验120，灵光点 +2 | tolk-receive:等级提升"
        )
        ReportNeedles = @(
            "场景 33 [失败]",
            "旧任务提前交出了后来的奖励",
            "tolk-receive:获得经验120，灵光点 +2 | tolk-receive:等级提升"
        )
        Expect = "同来源续期不换票，33 号旧任务提前交出并最终拆成两句，完整检查退出 3"
    },
    @{
        Name = "C-去掉游戏线程内实例所有权拦截"
        Location = "BM\UI\PopupSpeaker.Progress.cs（S3/S4；S0 为主文件） : QueueProgressPart 内层游戏线程回调的 !IsSlotOwner() 判断"
        Kind = "C"
        SingleCase = 35
        SingleExpect = 3
        SingleNeedles = @(
            "结果：失败 - 不应产生复查调用，实际 1 次",
            "tolk-receive:获得经验120",
            "失去所有权后旧任务新增：history=1"
        )
        ControlCase = 6
        ControlExpect = 0
        ReportNeedles = @(
            "场景 35 [失败]",
            "不应产生复查调用，实际 1 次",
            "场景 6 [通过]"
        )
        Expect = "入口过滤仍使 6 号通过；仅已投递旧任务在失去所有权后仍复查和出声，35 号失败，完整检查退出 3"
    }
)

$patternA = '(?m)^[ \t]*if \(!ReferenceEquals\(\n[ \t]*System\.Threading\.Interlocked\.CompareExchange\(ref _progressTicket, null, ticket\),\n[ \t]*ticket\)\)\n[ \t]*return;\n'
$replacementA = ''
$patternB1 = '(?m)^[ \t]*if \(rules\.ShouldFlush\(_progressLogTag, path\)\) FlushProgress\(\);[^\n]*\n'
$replacementB1 = "        bool sourceChanged = rules.ShouldFlush(_progressLogTag, path);`n        if (sourceChanged) FlushProgress();`n"
$patternB2 = '(?m)^[ \t]*CancelProgressTimer\(\);\n[ \t]*var ticket = new object\(\);\n[ \t]*System\.Threading\.Interlocked\.Exchange\(ref _progressTicket, ticket\);\n'
$replacementB2 = @(
    "        object ticket;",
    "        if (sourceChanged)",
    "        {",
    "            CancelProgressTimer();",
    "            ticket = new object();",
    "            System.Threading.Interlocked.Exchange(ref _progressTicket, ticket);",
    "        }",
    "        else",
    "        {",
    "            // 故障注入：同来源续期沿用旧凭证，只重启计时器。",
    "            try { _progressFlushTimer?.Dispose(); } catch { }",
    "            _progressFlushTimer = null;",
    "            ticket = _progressTicket ?? new object();",
    "            System.Threading.Interlocked.Exchange(ref _progressTicket, ticket);",
    "        }",
    ""
) -join "`n"
$patternC = '(?m)^[ \t]*if \(!_running \|\| !IsSlotOwner\(\)\) return;\n([ \t]*if \(!ReferenceEquals\()'
$replacementC = "                        if (!_running) return;" + [char]10 + '$1'

$summary = New-Object System.Collections.Generic.List[string]
$summary.Add("ProgressSpeechCheck R01 专项反向故障验证")
$summary.Add("时间：$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')")
$summary.Add("每组从修后干净源码的仓库外独立副本开始，只注入一处最小故障；先构建成功，再跑单测与完整 migrated 检查。")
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
    $popupRelative = if ($SourceSet -eq "S0") { "BM\UI\PopupSpeaker.cs" } else { "BM\UI\PopupSpeaker.Progress.cs" }
    $target = Join-Path $group.ModRoot $popupRelative
    $text = [IO.File]::ReadAllText($target)
    $normalized = $text.Replace("`r`n", "`n")
    if ($g.Kind -eq "A") {
        $normalized = Replace-RegexOnce $normalized $patternA $replacementA "$($g.Name) A 故障"
    }
    elseif ($g.Kind -eq "B") {
        $normalized = Replace-RegexOnce $normalized $patternB1 $replacementB1 "$($g.Name) B 故障1"
        $normalized = Replace-RegexOnce $normalized $patternB2 $replacementB2 "$($g.Name) B 故障2"
    }
    elseif ($g.Kind -eq "C") {
        $normalized = Replace-RegexOnce $normalized $patternC $replacementC "$($g.Name) C 故障"
    }
    $hits = if ($g.Kind -eq "B") { "两处替换各唯一命中 1 次" } else { "唯一命中 1 次" }
    Set-TextUtf8 $target $normalized

    $dest = Join-Path $evidence $g.Name
    New-Item -ItemType Directory -Path $dest -Force | Out-Null

    $buildLog = Join-Path $group.Dir "build.txt"
    $buildOut = & dotnet build (Join-Path $group.Tool "ProgressSpeechCheck.csproj") -c Release --nologo -v:quiet "-p:ModRoot=$($group.ModRoot)" "-p:PopupSourceSet=$SourceSet" -p:NuGetAudit=false -p:UseSharedCompilation=false 2>&1
    $buildCode = $LASTEXITCODE
    Set-TextUtf8 $buildLog (($buildOut | ForEach-Object { $_.ToString() }) -join "`r`n")
    Copy-Item -LiteralPath $buildLog -Destination (Join-Path $dest "build.txt") -Force
    if ($buildCode -ne 0) {
        $summary.Add("$($g.Name)：修改位置 $($g.Location)；$hits；编译失败，退出码 $buildCode（不能算检出）")
        $summary.Add("")
        continue
    }

    $dll = Join-Path $group.Tool "bin\Release\net8.0\ProgressSpeechCheck.dll"
    $single = Invoke-Case $dll $group.ModRoot $g.SingleCase (Join-Path $dest "case-$($g.SingleCase).txt")
    $singleNeedlesOk = $true
    $missingSingle = New-Object System.Collections.Generic.List[string]
    if ($single.Code -ne $g.SingleExpect) { $singleNeedlesOk = $false; $missingSingle.Add("退出码 $($single.Code)，预期 $($g.SingleExpect)") }
    foreach ($needle in $g.SingleNeedles) {
        if (-not $single.Text.Contains($needle)) { $singleNeedlesOk = $false; $missingSingle.Add("缺少：$needle") }
    }

    $extraOk = $true
    $extraSummary = ""
    if ($g.ContainsKey("ExtraCase")) {
        $extra = Invoke-Case $dll $group.ModRoot $g.ExtraCase (Join-Path $dest "case-$($g.ExtraCase).txt")
        $extraOk = ($extra.Code -eq $g.ExtraExpect)
        $missingExtra = New-Object System.Collections.Generic.List[string]
        if ($extra.Code -ne $g.ExtraExpect) { $missingExtra.Add("退出码 $($extra.Code)，预期 $($g.ExtraExpect)") }
        foreach ($needle in $g.ExtraNeedles) {
            if (-not $extra.Text.Contains($needle)) { $extraOk = $false; $missingExtra.Add("缺少：$needle") }
        }
        $extraSummary = "附加单测 场景 $($g.ExtraCase) 退出 $($extra.Code)（预期 $($g.ExtraExpect)）" + $(if ($extraOk) { "，命中预期" } else { "，未命中：" + ($missingExtra -join "；") })
    }
    if ($g.ContainsKey("ControlCase")) {
        $ctrl = Invoke-Case $dll $group.ModRoot $g.ControlCase (Join-Path $dest "case-$($g.ControlCase).txt")
        $ctrlOk = ($ctrl.Code -eq $g.ControlExpect) -and $ctrl.Text.Contains("结果：通过")
        if (-not $ctrlOk) { $extraOk = $false }
        $extraSummary = "对照单测 场景 $($g.ControlCase) 退出 $($ctrl.Code)（预期 $($g.ControlExpect) 且通过）" + $(if ($ctrlOk) { "，未受入口过滤外的故障影响" } else { "，对照失败" })
    }

    $runOut = & dotnet $dll --mode migrated --root $group.ModRoot --report-root $group.Reports --source-set $SourceSet 2>&1
    $runCode = $LASTEXITCODE
    Set-TextUtf8 (Join-Path $dest "full-console.txt") (($runOut | ForEach-Object { $_.ToString() }) -join "`r`n")

    $report = Get-ChildItem -LiteralPath $group.Reports -Directory | Sort-Object Name | Select-Object -Last 1
    $fullOk = $false
    $missingReport = New-Object System.Collections.Generic.List[string]
    if ($null -ne $report) {
        Copy-Item -LiteralPath $report.FullName -Destination (Join-Path $dest "report") -Recurse -Force
        $reportText = [IO.File]::ReadAllText((Join-Path $report.FullName "打坐与升级奖励统一播报检查报告.txt"))
        $fullOk = ($runCode -eq 3)
        if (-not $fullOk) { $missingReport.Add("完整检查退出码 $runCode，预期 3") }
        foreach ($needle in $g.ReportNeedles) {
            if (-not $reportText.Contains($needle)) { $fullOk = $false; $missingReport.Add("报告缺少：$needle") }
        }
    }
    else {
        $missingReport.Add("未生成完整报告，退出码 $runCode")
    }

    $ok = $singleNeedlesOk -and $extraOk -and $fullOk
    if ($ok) { $detected++ }
    $summary.Add("$($g.Name)：修改位置 $($g.Location)；$hits；编译成功，退出码 0")
    $summary.Add("  预期检出：$($g.Expect)")
    $summary.Add("  单测 场景 $($g.SingleCase) 退出 $($single.Code)（预期 $($g.SingleExpect)）" + $(if ($singleNeedlesOk) { "，命中指定诊断与行为" } else { "，未命中：" + ($missingSingle -join "；") }))
    if ($extraSummary.Length -gt 0) { $summary.Add("  $extraSummary") }
    $summary.Add("  完整检查退出 $runCode（预期 3）" + $(if ($fullOk) { "，指定场景与错误命中" } else { "，未命中：" + ($missingReport -join "；") }))
    if ($ok) { $summary.Add("  已检出指定故障") }
    else { $summary.Add("  未通过反向验证") }
    $summary.Add("  证据：$(Join-Path $g.Name 'report')")
    $summary.Add("")
}

$summary.Add("指定故障检出：$detected/$($scanGroups.Count)")
$summaryPath = Join-Path $evidence "R01反向验证汇总.txt"
Set-TextUtf8 $summaryPath ($summary -join "`r`n")
$summary | ForEach-Object { Write-Output $_ }
Write-Output "汇总证据：$summaryPath"

$resolvedBase = (Resolve-Path -LiteralPath $base).Path
$tempRoot = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path.TrimEnd('\')
if ((Split-Path -Parent $resolvedBase) -ne $tempRoot -or
    (Split-Path -Leaf $resolvedBase) -notmatch '^WkProgressR01Reverse-[0-9a-f]{32}$') {
    throw "临时目录路径异常，已保留：$resolvedBase"
}
Remove-Item -LiteralPath $resolvedBase -Recurse -Force
if ($detected -ne $scanGroups.Count) { exit 1 }
exit 0
