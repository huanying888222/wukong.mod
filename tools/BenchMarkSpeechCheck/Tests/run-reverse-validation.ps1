param(
    [string]$BenchMarkToolRoot = "",
    [string]$FormalRoot = ""
)

$ErrorActionPreference = "Stop"
$toolRoot = if ([string]::IsNullOrWhiteSpace($BenchMarkToolRoot)) { Split-Path -Parent $PSScriptRoot } else { [IO.Path]::GetFullPath($BenchMarkToolRoot) }
$repo = Split-Path -Parent (Split-Path -Parent $toolRoot)
if ([string]::IsNullOrWhiteSpace($FormalRoot)) { $FormalRoot = Join-Path $repo "csharp\WkAccess" }
$FormalRoot = [IO.Path]::GetFullPath($FormalRoot)
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$evidence = Join-Path $toolRoot ("reports\reverse-validation-" + $stamp)
$base = Join-Path ([IO.Path]::GetTempPath()) ("WkBenchReverse-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $evidence -Force | Out-Null
New-Item -ItemType Directory -Path $base -Force | Out-Null

$formalFiles = @(
    "A11y\PassiveSpeech.cs",
    "A11y\BannerHold.cs",
    "A11y\SpeechRouter.cs",
    "BM\UI\BenchMarkPage.cs",
    "A11yMod\SettingsMenu.cs",
    "A11yMod\BenchMarkAnnouncer.cs",
    "BM\SceneMonitor.cs",
    "BM\SceneMonitor.Polling.cs",
    "ModMain.cs"
)

function Copy-Text([string]$from, [string]$to) {
    New-Item -ItemType Directory -Path (Split-Path -Parent $to) -Force | Out-Null
    Copy-Item -LiteralPath $from -Destination $to -Force
}

function Assert-One([string]$text, [string]$needle, [string]$label) {
    $count = ([regex]::Matches($text, [regex]::Escape($needle))).Count
    if ($count -ne 1) { throw "$label：预期命中一次，实际 $count 次：$needle" }
}

function Assert-OneRegex([string]$text, [string]$pattern, [string]$label) {
    $count = ([regex]::Matches($text, $pattern)).Count
    if ($count -ne 1) { throw "$label：预期正则命中一次，实际 $count 次：$pattern" }
}

function New-Group([string]$name) {
    $dir = Join-Path $base $name
    $groupTool = Join-Path $dir "tools\BenchMarkSpeechCheck"
    New-Item -ItemType Directory -Path $groupTool -Force | Out-Null
    foreach ($rel in $formalFiles) {
        Copy-Text (Join-Path $FormalRoot $rel) (Join-Path $dir "csharp\WkAccess\$rel")
    }
    Get-ChildItem -LiteralPath $toolRoot -File | Where-Object { $_.Extension -in @(".cs", ".csproj") } |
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
$summary.Add("BenchMarkSpeechCheck 反向故障验证")
$summary.Add("时间：$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')")
$summary.Add("每个分组都在仓库外独立副本中修改一处；先构建，再运行完整 migrated 检查。")
$summary.Add("正式工作区未做破坏性修改。每组临时副本复制报告后删除。")
$summary.Add("")

$groups = @(
    @{
        Name = "A-处理函数恢复直接PassiveSpeech"
        File = "ModMain.cs"
        Replace = @("??= (text) => SpeechRouter.Submit(SpeechSource.BenchMarkResult, text);", "??= (text) => PassiveSpeech.Announce(text);")
        Expect = "正式接线检查的 BenchMark 处理函数/来源；即使声音没变也必须失败"
        Diagnostic = "ModMain.Init 的 BenchMark 处理函数改回直接 PassiveSpeech.Announce"
        RequireScenario = $false
    },
    @{
        Name = "B-来源错写成ItemDrop"
        File = "ModMain.cs"
        Replace = @("SpeechSource.BenchMarkResult", "SpeechSource.ItemDrop")
        Expect = "正式接线检查的来源；四项同走被动通道，不能靠运行通道发现"
        Diagnostic = "ModMain.Init 的 BenchMark 来源是 SpeechSource.ItemDrop"
        RequireScenario = $false
    },
    @{
        Name = "C-来源错写成GuidePopbox"
        File = "ModMain.cs"
        Replace = @("SpeechSource.BenchMarkResult", "SpeechSource.GuidePopbox")
        Expect = "正式接线检查的来源；不能把四种来源混用"
        Diagnostic = "ModMain.Init 的 BenchMark 来源是 SpeechSource.GuidePopbox"
        RequireScenario = $false
    },
    @{
        Name = "D-Init删掉先退订"
        File = "ModMain.cs"
        Remove = "        BenchMarkAnnouncer.OnAnnounce -= benchMarkAnnounce;"
        Expect = "Init 的先退订缺失；重复接线会额外播报"
        Diagnostic = "ModMain.Init 缺少或重复 BenchMark 先退订（-=）"
        RequireScenario = $false
    },
    @{
        Name = "E-Init重复订阅一次"
        File = "ModMain.cs"
        Duplicate = "        BenchMarkAnnouncer.OnAnnounce += benchMarkAnnounce;"
        Expect = "Init 订阅次数变为 2"
        Diagnostic = "ModMain.Init 的 BenchMark 正式订阅（+=）次数为 2"
        RequireScenario = $false
    },
    @{
        Name = "F-取消BenchMarkResult路由映射"
        File = "A11y\SpeechRouter.cs"
        Remove = "            case SpeechSource.BenchMarkResult:"
        Expect = "SelectDelivery 映射缺失；运行时有事件却没有结果播报"
        Diagnostic = "SelectDelivery 未把 GuidePopbox、ItemDrop、BenchMarkResult、ProgressReward、GeneralPopup、ChapterAward、EndCredits、CombatTracker、BossRushSettlement 明确共同映射为 Passive"
        RequireScenario = $true
        CaseFile = "case-05.txt"
        CaseFailure = "结果：失败 - tolk-receive 文本或次数不符"
        Counts = "bench-event=1，bench-route=1，direct-enter=0，direct-result=0，tolk-receive=0"
    },
    @{
        Name = "G-Init漏掉正式订阅"
        File = "ModMain.cs"
        Remove = "        BenchMarkAnnouncer.OnAnnounce += benchMarkAnnounce;"
        Expect = "Init 正式订阅缺失"
        Diagnostic = "ModMain.Init 的 BenchMark 正式订阅（+=）次数为 0"
        RequireScenario = $false
    },
    @{
        Name = "H-DeInit漏掉卸载退订"
        File = "ModMain.cs"
        Remove = "        if (benchMarkAnnounce != null) BenchMarkAnnouncer.OnAnnounce -= benchMarkAnnounce;"
        Expect = "DeInit 卸载退订缺失"
        Diagnostic = "DeInit 的 BenchMark 卸载退订（-=）次数为 0"
        RequireScenario = $false
    },
    @{
        Name = "I-页号相同但类名错误"
        File = "BM\UI\BenchMarkPage.cs"
        Replace = @('page.GetType().Name.IndexOf("BenchMark", StringComparison.OrdinalIgnoreCase) >= 0', 'page.PageID == (int)EnPageID.BenchMark')
        Expect = "场景 8 在错误页面发布了可读的结果"
        Diagnostic = ""
        RequireScenario = $true
        CaseFile = "case-08.txt"
        CaseFailure = "结果：失败 - 只有 PageID=74 但类名不含 BenchMark 时不得读取"
        Counts = "bench-event=1，bench-route=1，direct-enter=0，direct-result=0，tolk-receive=1"
    },
    @{
        Name = "J-菜单正确参数只在注释里"
        File = "A11yMod\SettingsMenu.cs"
        Replace = @("A11yTolk.Speak(text, interrupt: true, bypassSuppress: true);", "A11yTolk.Speak(text, interrupt: false, bypassSuppress: true); // A11yTolk.Speak(text, interrupt: true, bypassSuppress: true);")
        Expect = "源码检查识别实际打断参数，不受注释干扰"
        Diagnostic = "SettingsMenu.Speak 的主动通道参数被改动"
        RequireScenario = $false
    },
    @{
        Name = "K-退订前提前清空处理函数"
        File = "ModMain.cs"
        Replace = @("var benchMarkAnnounce = _onBenchMarkAnnounce;", "_onBenchMarkAnnounce = null; var benchMarkAnnounce = _onBenchMarkAnnounce;")
        Expect = "有退订语句却提前清掉了处理函数"
        Diagnostic = "DeInit 必须先取出 BenchMark 处理函数"
        RequireScenario = $false
    },
    @{
        Name = "L-遗漏共享通道重启"
        File = "ModMain.cs"
        Remove = "        PassiveSpeech.Start();"
        Expect = "共享通道没有启用"
        Diagnostic = "缺少提前启用被动播报"
        RequireScenario = $false
    },
    @{
        Name = "M-页面策略重复监听"
        File = "A11yMod\BenchMarkAnnouncer.cs"
        Duplicate = "        BenchMarkPage.Changed += listener.OnPage;"
        Expect = "即使防重挡住声音也能检出多一份订阅"
        RequireScenario = $true
        CaseFile = "case-28.txt"
        CaseFailure = "结果：失败 - 同轮只应有一个策略监听和一个旁听"
        Counts = "bench-event=0，bench-route=0"
    },
    @{
        Name = "N-重启后复活旧备用消息"
        File = "A11y\PassiveSpeech.cs"
        Replace = @("if (session.Alive) A11yTolk.Speak(text, interrupt: true);", "if (!IsStopped) A11yTolk.Speak(text, interrupt: true);")
        Expect = "旧备用不能只看当前启用开关"
        RequireScenario = $true
        CaseFile = "case-30.txt"
        CaseFailure = "结果：失败 - tolk-receive 文本或次数不符"
        Counts = "tolk-receive=2"
    },
    @{
        Name = "O-省略页面策略启动"
        File = "ModMain.cs"
        Remove = "        BenchMarkAnnouncer.Start();"
        Expect = "有结果处理函数却没有页面监听"
        Diagnostic = "结果页监听启用缺失、重复或顺序不对"
        RequireScenario = $false
    },
    @{
        Name = "P-漏掉旧定时任务保护"
        File = "BM\SceneMonitor.Polling.cs"
        Remove = "                    if (run != _fallbackRun) return;"
        Expect = "停止后必须作废旧任务"
        Diagnostic = "页面通知、原检查节拍或作废保护缺失"
        RequireScenario = $false
    },
    @{
        Name = "Q-提前检查结果"
        File = "A11yMod\BenchMarkAnnouncer.cs"
        Replace = @("const int SettleMs = 500;", "const int SettleMs = 300;")
        Expect = "450ms 不得开口"
        RequireScenario = $true
        CaseFile = "case-04.txt"
        CaseFailure = "结果：失败 - 进页满 500ms 前不得探测"
        Counts = "bench-event=1，bench-route=1"
    }
)

$detected = 0
foreach ($g in $groups) {
    $group = New-Group $g.Name
    $target = Join-Path $group.Dir "csharp\WkAccess\$($g.File)"
    $text = [IO.File]::ReadAllText($target)
    if ($g.ContainsKey("Remove")) {
        Assert-One $text $g.Remove $g.Name
        $text = $text.Replace($g.Remove, "")
    }
    elseif ($g.ContainsKey("Duplicate")) {
        Assert-One $text $g.Duplicate $g.Name
        $text = $text.Replace($g.Duplicate, $g.Duplicate + "`r`n" + $g.Duplicate)
    }
    else {
        Assert-One $text $g.Replace[0] $g.Name
        $text = $text.Replace($g.Replace[0], $g.Replace[1])
    }
    Set-ContentUtf8 $target $text

    $buildLog = Join-Path $group.Dir "build.txt"
    $buildOut = & dotnet build (Join-Path $group.Tool "BenchMarkSpeechCheck.csproj") -c Release --nologo -v:quiet "-p:ModRoot=$($group.ModRoot)" -p:NuGetAudit=false 2>&1
    $buildCode = $LASTEXITCODE
    Set-ContentUtf8 $buildLog (($buildOut | ForEach-Object { $_.ToString() }) -join "`r`n")
    if ($buildCode -ne 0) {
        $summary.Add("$($g.Name)：编译失败，退出码 $buildCode（不能算检出）")
        $summary.Add("  日志：$(Join-Path $g.Name 'build.txt')")
        $summary.Add("")
        continue
    }

    $dll = Join-Path $group.Tool "bin\Release\net8.0\BenchMarkSpeechCheck.dll"
    $runOut = & dotnet $dll --mode migrated --root $group.ModRoot 2>&1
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

    $reportText = [IO.File]::ReadAllText((Join-Path $report.FullName "性能测试结果页播报检查报告.txt"))
    $scenarioFails = [regex]::Matches($reportText, "(?m)^\s*场景 (\d+) \[失败\].*$") | ForEach-Object { $_.Value.Trim() }
    $sourceFails = [regex]::Matches($reportText, "(?m)^\s*失败：.*$") | ForEach-Object { $_.Value.Trim() }
    $summary.Add("$($g.Name)：编译成功，检查退出码 $runCode")
    $summary.Add("  预期检出：$($g.Expect)")
    $hitSource = if ($g.Diagnostic) { ($sourceFails -join "`n").Contains("失败：" + $g.Diagnostic) } else { $null -eq $sourceFails }
    $hitScenario = $null -eq $scenarioFails
    if ($g.RequireScenario) {
        $caseText = [IO.File]::ReadAllText((Join-Path $report.FullName $g.CaseFile))
        $hitScenario = $caseText.Contains($g.CaseFailure) -and $caseText.Contains($g.Counts)
    }
    if ($runCode -eq 3 -and $hitSource -and $hitScenario -and !$reportText.Contains("执行错误：")) {
        $detected++
        $summary.Add("  已检出指定故障")
    } else {
        $summary.Add("  未通过反向验证。要求退出 3 且命中指定诊断和行为，实际源码匹配=$hitSource，行为匹配=$hitScenario")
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
    (Split-Path -Leaf $resolvedBase) -notmatch '^WkBenchReverse-[0-9a-f]{32}$') {
    throw "临时目录路径异常，已保留：$resolvedBase"
}
Remove-Item -LiteralPath $resolvedBase -Recurse -Force
if ($detected -ne $groups.Count) { exit 1 }
exit 0
