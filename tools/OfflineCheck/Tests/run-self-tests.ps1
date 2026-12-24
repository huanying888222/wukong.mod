$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$OutputEncoding = New-Object System.Text.UTF8Encoding($false)

$toolDir = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$repoRoot = (Resolve-Path (Join-Path $toolDir '..\..')).Path
$reportsDir = Join-Path $toolDir 'reports'
$selfTestRoot = Join-Path $reportsDir 'self-tests'

if ((Test-Path -LiteralPath $reportsDir) -and ((Get-Item -Force -LiteralPath $reportsDir).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw "拒绝在目录联接或符号链接下运行自测：$reportsDir"
}
[void][IO.Directory]::CreateDirectory($reportsDir)
if ((Test-Path -LiteralPath $selfTestRoot) -and ((Get-Item -Force -LiteralPath $selfTestRoot).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw "拒绝在目录联接或符号链接下运行自测：$selfTestRoot"
}
[void][IO.Directory]::CreateDirectory($selfTestRoot)
$evidenceRoot = Join-Path $selfTestRoot ((Get-Date).ToString('yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
[void][IO.Directory]::CreateDirectory($evidenceRoot)

$script:checks = New-Object System.Collections.ArrayList
$script:createdRoots = New-Object System.Collections.ArrayList

function Add-Check {
    param([string]$Name, [bool]$Ok, [string]$Detail = '')
    [void]$script:checks.Add([pscustomobject]@{ Name = $Name; Ok = $Ok; Detail = $Detail })
}

function Write-FakeFile {
    param([string]$Path, [string]$Text)
    $parent = Split-Path -Parent $Path
    if ($parent) { [void][IO.Directory]::CreateDirectory($parent) }
    [IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($true)))
}

function Read-FakeText {
    param([string]$Path)
    return [IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
}

function Get-FakeSha256 {
    param([string]$Path)
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $stream = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
        try { $bytes = $sha.ComputeHash($stream) } finally { $stream.Dispose() }
        return ([BitConverter]::ToString($bytes)).Replace('-', '')
    }
    finally { $sha.Dispose() }
}

function New-FakeRouteReport {
    param(
        [int]$Status = 2,
        [int]$Raw = 286,
        [int]$Loaded = 284,
        [int]$Known = 2,
        [int]$NewCount = 0,
        [int]$Warnings = 9,
        [string]$FailureLines = '',
        [int]$Forward = 284,
        [int]$Reverse = 255,
        [int]$OneWay = 29,
        [int]$Boundary = 14
    )
    $unloaded = $Raw - $Loaded
    $failed = $Known + $NewCount
    $tpl = @'
WkAccess 路线自动化检查报告
检查时间：2026-01-01 00:00:00 +08:00
数据文件位置：@DATA@
一、基础统计
原始路线共@RAW@条。
模组实际加载@LOADED@条。
未加载@UNLOADED@条。
二、数据合法性检查
失败明细：
@FAILURES@
三、正向端点匹配
测试已加载折线路线 @LOADED@ 条。
成功@FORWARD@条，失败0条，其中匹配到其他路线0条。
四、反向端点匹配
测试已加载双向折线路线 @REVERSE@ 条。
成功@REVERSE@条，失败0条，其中匹配到其他路线0条。
五、单向路线限制
已加载单向路线 @ONEWAY@ 条。
单条路线隔离测试：正向成功 @ONEWAY@/@ONEWAY@，反向被拒绝 @ONEWAY@/@ONEWAY@。
完整路线库反向测试：未误用本单向路线 @ONEWAY@/@ONEWAY@，其中命中其他合法返回路线 0 条。
六、高度差与边界条件
共 @BOUNDARY@ 项，通过 @BOUNDARY@ 项，失败 0 项。
七、未加载路线
八、其他异常与警告
九、检查结论
失败项目数量：@FAILED@（其中已知异常 @KNOWN@ 项，新增异常 @NEW@ 项）
警告项目数量：@WARNINGS@
退出状态：@STATUS@（测试用状态）
退出状态说明：0=通过，2=已知，3=新增，4=失败。
'@
    $text = $tpl.Replace('@RAW@', [string]$Raw).Replace('@LOADED@', [string]$Loaded).Replace('@UNLOADED@', [string]$unloaded)
    $text = $text.Replace('@FAILURES@', $FailureLines).Replace('@FORWARD@', [string]$Forward).Replace('@REVERSE@', [string]$Reverse)
    $text = $text.Replace('@ONEWAY@', [string]$OneWay).Replace('@BOUNDARY@', [string]$Boundary)
    $text = $text.Replace('@FAILED@', [string]$failed).Replace('@KNOWN@', [string]$Known).Replace('@NEW@', [string]$NewCount)
    return $text.Replace('@WARNINGS@', [string]$Warnings).Replace('@STATUS@', [string]$Status)
}

function New-FakeSpeechReport {
    param([string]$Mode = 'known', [int]$Status = -1)
    switch ($Mode) {
        'healthy' {
            if ($Status -lt 0) { $Status = 0 }
            $known = 0; $new = 0; $knownSection = '  无'; $newSection = '  无'
            $scenarios = "N01：通过`nN02：通过`nN03：通过`nI01：通过`nF01：通过`nR01：通过`nF02：通过`nR02：通过"
        }
        'new' {
            if ($Status -lt 0) { $Status = 3 }
            $known = 0; $new = 1; $knownSection = '  无'
            $newSection = '  F01 [新增] OutOfOrder：测试样本新增乱序'
            $scenarios = "N01：通过`nN02：通过`nN03：通过`nI01：通过`nF01：新增异常`nR01：通过`nF02：通过`nR02：通过"
        }
        default {
            if ($Status -lt 0) { $Status = 2 }
            $known = 1; $new = 0
            $knownSection = '  PS-DIRECT-CURRENT-LOST（直连开口前失败时当前句未送达）：F01 测试样本'
            $newSection = '  无'
            $scenarios = "N01：通过`nN02：通过`nN03：通过`nI01：通过`nF01：已知问题`nR01：通过`nF02：通过`nR02：通过"
        }
    }
    $tpl = @'
SpeechCheck 语音播报离线检查报告
检查时间：2026-01-01 00:00:00
仓库根目录：@REPO@
工具目录：@TOOL@
正式编译源码：@SOURCE@
源码 SHA256：测试样本（已与编译时记录核对一致）

结论：
退出码：@STATUS@（测试用状态）
场景执行：8/8 已完成
已知问题复现：@KNOWN@ 项
新增问题：@NEW@ 项
未执行项：无

场景结果：
@SCENARIOS@

已知问题（已复现）：
@KNOWN_SECTION@

已知问题（未复现）：
  无

新增问题：
@NEW_SECTION@

未执行项：
  无
'@
    $text = $tpl.Replace('@STATUS@', [string]$Status).Replace('@KNOWN@', [string]$known).Replace('@NEW@', [string]$new)
    $details = foreach ($row in $scenarios -split "`n") {
        $id,$state = $row -split '：'
        "================ $id 样本（$state） ================`n原始事件（共 1 条）：`n  #1 类型=scenario-end 场景=$id"
    }
    $text += "`n`n真实源码与替身的边界：`n  样本`n`n各场景明细：`n" + ($details -join "`n`n")
    return $text.Replace('@SCENARIOS@', $scenarios).Replace('@KNOWN_SECTION@', $knownSection).Replace('@NEW_SECTION@', $newSection)
}

function New-FakeLifecycleReport {
    param([string]$Mode = 'known')
    $h01 = '  LC-UNPATCH-OTHER（H01）：A 的无范围卸载误删 B 的补丁。'
    $t03 = '  LC-PUMP-AFTER-STOP（T03）：停止后备用线程仍可能启动并执行旧任务。'
    switch ($Mode) {
        'healthy' {
            $status = 0; $healthy = 7; $known = 0; $knownScenarios = 0; $new = 0; $newScenarios = 0
            $scenarios = "H01：通过`nH02：通过`nT01：通过`nT02：通过`nT03：通过`nT04：通过`nT05：通过"
            $knownSection = '  无'; $newSection = '  无'
        }
        'one-recovered' {
            $status = 2; $healthy = 6; $known = 1; $knownScenarios = 1; $new = 0; $newScenarios = 0
            $scenarios = "H01：已知问题`nH02：通过`nT01：通过`nT02：通过`nT03：通过`nT04：通过`nT05：通过"
            $knownSection = $h01; $newSection = '  无'
        }
        'new' {
            $status = 3; $healthy = 3; $known = 2; $knownScenarios = 2; $new = 2; $newScenarios = 2
            $scenarios = "H01：已知问题`nH02：通过`nT01：新增异常`nT02：通过`nT03：已知问题`nT04：新增异常`nT05：通过"
            $knownSection = $h01 + "`n" + $t03
            $newSection = "  T01 [新增 FRAME_TASK_DUPLICATED]：测试样本一帧重复执行。`n  T04 [新增 NEW_TASK_DUPLICATED]：测试样本新任务重复执行。"
        }
        default {
            $status = 2; $healthy = 5; $known = 2; $knownScenarios = 2; $new = 0; $newScenarios = 0
            $scenarios = "H01：已知问题`nH02：通过`nT01：通过`nT02：通过`nT03：已知问题`nT04：通过`nT05：通过"
            $knownSection = $h01 + "`n" + $t03; $newSection = '  无'
        }
    }
    $tpl = @'
LifecycleCheck 卸载隔离与调度器停止离线检查报告
检查时间：2026-01-01 00:00:00
退出码：@STATUS@（测试用状态）
结论：七个场景执行 7/7，健康 @HEALTHY@，已知问题 @KNOWN@ 项（@KNOWN_SCENARIOS@ 个场景），新增问题 @NEW@ 项（@NEW_SCENARIOS@ 个场景），未完成 0 项。

场景结果：
@SCENARIOS@

已知问题（已复现）：
@KNOWN_SECTION@

新增问题：
@NEW_SECTION@

未执行项：
  无

已知问题登记：
  LC-UNPATCH-OTHER（H01）：A 的无范围卸载误删 B 的补丁。
  LC-PUMP-AFTER-STOP（T03）：停止后备用线程仍可能启动并执行旧任务。

环境与来源：
  仓库根目录：@REPO@
  工具目录：@TOOL@
  说明：样本报告。
'@
    $text = $tpl.Replace('@STATUS@', [string]$status).Replace('@HEALTHY@', [string]$healthy).Replace('@KNOWN@', [string]$known)
    $text = $text.Replace('@KNOWN_SCENARIOS@', [string]$knownScenarios).Replace('@NEW@', [string]$new)
    $text = $text.Replace('@NEW_SCENARIOS@', [string]$newScenarios).Replace('@SCENARIOS@', $scenarios)
    $details = foreach ($row in $scenarios -split "`n") { $row.Replace('：','（样本）：') }
    $text += "`n`n各场景明细：`n" + ($details -join "`n") + "`n`n真实源码与替身的边界：`n  样本`n退出码说明：样本"
    return $text.Replace('@KNOWN_SECTION@', $knownSection).Replace('@NEW_SECTION@', $newSection)
}

function New-FakeTeleportReport {
    param([string]$Mode = 'healthy')
    $rows = New-Object System.Collections.ArrayList
    for ($i = 1; $i -le 20; $i++) {
        $id = 'S' + $i.ToString('00')
        $status = if ($Mode -eq 'new' -and $i -eq 9) { '失败' } else { '通过' }
        [void]$rows.Add($id + '：' + $status)
    }
    $scenarios = ($rows -join "`n")
    if ($Mode -eq 'new') {
        $status = 3; $healthy = 19; $new = 1; $newSection = '  S09：测试样本故意失败。'
    }
    else {
        $status = 0; $healthy = 20; $new = 0; $newSection = '  无'
    }
    $details = foreach ($row in $rows) { $row.Replace('：', '（样本）：') }
    $tpl = @'
TeleportCheck 传送结果离线检查报告
检查时间：2026-01-01 00:00:00
退出码：@STATUS@（测试用状态）
结论：场景 20/20 完成，健康 @HEALTHY@，已知问题 0 项，新增问题 @NEW@ 项，未完成 0 项。

场景结果：
@SCENARIOS@

已知问题（已复现）：
  无

阈值样本核对：通过
  正式水平到达阈值：8.00 米

新增问题：
@NEW_SECTION@

未执行项：
  无

已知问题登记：
  无

环境与来源：
  仓库根目录：@REPO@
  工具目录：@TOOL@
  正式源码：@TELEPORT_SOURCE@
  说明：样本报告。

各场景明细：
@DETAILS@

退出码说明：
  测试样本
'@
    $text = $tpl.Replace('@STATUS@', [string]$status).Replace('@HEALTHY@', [string]$healthy)
    $text = $text.Replace('@NEW@', [string]$new).Replace('@SCENARIOS@', $scenarios)
    $text = $text.Replace('@NEW_SECTION@', $newSection).Replace('@DETAILS@', ($details -join "`n"))
    return $text
}

function New-FakeSummary {
    param(
        [string]$Tool,
        [int]$FormalStatus = 2,
        [int]$RecordedExit = 0,
        [bool]$FinalPass = $true,
        [bool]$RouteFormalPass = $true
    )
    $title = switch ($Tool) {
        'RouteCheck' { 'RouteCheck 验证记录' }
        'SpeechCheck' { 'SpeechCheck 验证记录' }
        'TeleportCheck' { 'TeleportCheck 验证记录' }
        default { 'LifecycleCheck 验证记录' }
    }
    $finalText = if ($FinalPass) { '通过' } else { '不通过' }
    $header = @(
        $title,
        '检查时间：2026-01-01 00:00:00',
        '仓库根目录：@REPO@'
    )
    if ($Tool -ne 'RouteCheck') { $header += '工具目录：@TOOL@' }

    if ($Tool -eq 'RouteCheck') {
        $body = @(
            '',
            '工具自身测试结果：',
            '通过：样本工具检查一。',
            '通过：样本工具检查二。',
            '正式路线数据检查结果：',
            '通过：样本正式检查一。',
            '通过：样本正式检查二。',
            '工具自身测试状态：通过',
            ('正式路线数据检查状态：' + $(if ($RouteFormalPass) { '通过（没有新增异常，且不是工具执行失败）' } else { '未通过（存在新增异常或工具执行失败，或尚未运行）' })),
            ('最终验收状态：' + $finalText),
            ('本脚本自身退出状态：' + $RecordedExit)
        )
    }
    else {
        $health = switch ($FormalStatus) {
            0 { '全部健康（主程序退出 0）' }
            2 { '存在已登记已知问题，主程序退出 2' }
            3 { '存在新增异常（主程序退出 3）' }
            default { ('工具执行失败（主程序退出 ' + $FormalStatus + '）') }
        }
        $body = @(
            '',
            '工具自身测试结果：',
            '通过：样本工具检查一。',
            '通过：样本工具检查二。',
            '工具自身测试状态：通过（通过 2 项，失败 0 项，总数 2 项）',
            '正式检查结果：',
            '通过：样本正式检查一。',
            '通过：样本正式检查二。',
            ('正式逻辑健康结果：' + $health),
            ('最终验收状态：' + $finalText),
            ('本脚本自身退出状态：' + $RecordedExit)
        )
    }
    return (($header + $body) -join "`r`n") + "`r`n"
}

function Clone-CaseFiles {
    param([hashtable]$Source)
    $copy = @{}
    foreach ($suite in $Source.Keys) {
        $inner = @{}
        foreach ($name in $Source[$suite].Keys) { $inner[$name] = $Source[$suite][$name] }
        $copy[$suite] = $inner
    }
    return $copy
}

function Get-KnownRouteFailures {
    return "  第248条（褐铁战车 → 灰烬林-春秋寨）：折线路径点数量为 2（已知问题：known-skipped-route-248）`n  第260条（红孩儿（从陨砖坑可导航到此） → 夜叉王）：折线路径点数量为 2（已知问题：known-skipped-route-260）"
}

function Get-KnownCaseFiles {
    $rf = Get-KnownRouteFailures
    return @{
        RouteCheck = @{
            'verification-summary.txt' = New-FakeSummary -Tool RouteCheck -FormalStatus 2 -RouteFormalPass $true
            '01-正式数据-第一次.txt' = New-FakeRouteReport -Known 2 -Warnings 9 -FailureLines $rf
            '01-正式数据-第二次.txt' = New-FakeRouteReport -Known 2 -Warnings 9 -FailureLines $rf
        }
        SpeechCheck = @{
            'verification-summary.txt' = New-FakeSummary -Tool SpeechCheck -FormalStatus 2
            'formal-1.txt' = New-FakeSpeechReport -Mode known
            'formal-2.txt' = New-FakeSpeechReport -Mode known
        }
        LifecycleCheck = @{
            'verification-summary.txt' = New-FakeSummary -Tool LifecycleCheck -FormalStatus 2
            'formal-1.txt' = New-FakeLifecycleReport -Mode known
            'formal-2.txt' = New-FakeLifecycleReport -Mode known
        }
        TeleportCheck = @{
            'verification-summary.txt' = New-FakeSummary -Tool TeleportCheck -FormalStatus 0
            'formal-1.txt' = New-FakeTeleportReport -Mode healthy
            'formal-2.txt' = New-FakeTeleportReport -Mode healthy
        }
    }
}

function Get-HealthyCaseFiles {
    return @{
        RouteCheck = @{
            'verification-summary.txt' = New-FakeSummary -Tool RouteCheck -FormalStatus 0 -RouteFormalPass $true
            '01-正式数据-第一次.txt' = New-FakeRouteReport -Status 0 -Raw 3 -Loaded 3 -Known 0 -NewCount 0 -Warnings 0 -FailureLines '' -Forward 3 -Reverse 2 -OneWay 1
            '01-正式数据-第二次.txt' = New-FakeRouteReport -Status 0 -Raw 3 -Loaded 3 -Known 0 -NewCount 0 -Warnings 0 -FailureLines '' -Forward 3 -Reverse 2 -OneWay 1
        }
        SpeechCheck = @{
            'verification-summary.txt' = New-FakeSummary -Tool SpeechCheck -FormalStatus 0
            'formal-1.txt' = New-FakeSpeechReport -Mode healthy
            'formal-2.txt' = New-FakeSpeechReport -Mode healthy
        }
        LifecycleCheck = @{
            'verification-summary.txt' = New-FakeSummary -Tool LifecycleCheck -FormalStatus 0
            'formal-1.txt' = New-FakeLifecycleReport -Mode healthy
            'formal-2.txt' = New-FakeLifecycleReport -Mode healthy
        }
        TeleportCheck = @{
            'verification-summary.txt' = New-FakeSummary -Tool TeleportCheck -FormalStatus 0
            'formal-1.txt' = New-FakeTeleportReport -Mode healthy
            'formal-2.txt' = New-FakeTeleportReport -Mode healthy
        }
    }
}

function Get-WarningsCaseFiles {
    return @{
        RouteCheck = @{
            'verification-summary.txt' = New-FakeSummary -Tool RouteCheck -FormalStatus 2 -RouteFormalPass $true
            '01-正式数据-第一次.txt' = New-FakeRouteReport -Status 2 -Raw 284 -Loaded 284 -Known 0 -NewCount 0 -Warnings 2 -FailureLines ''
            '01-正式数据-第二次.txt' = New-FakeRouteReport -Status 2 -Raw 284 -Loaded 284 -Known 0 -NewCount 0 -Warnings 2 -FailureLines ''
        }
        SpeechCheck = @{
            'verification-summary.txt' = New-FakeSummary -Tool SpeechCheck -FormalStatus 0
            'formal-1.txt' = New-FakeSpeechReport -Mode healthy
            'formal-2.txt' = New-FakeSpeechReport -Mode healthy
        }
        LifecycleCheck = @{
            'verification-summary.txt' = New-FakeSummary -Tool LifecycleCheck -FormalStatus 0
            'formal-1.txt' = New-FakeLifecycleReport -Mode healthy
            'formal-2.txt' = New-FakeLifecycleReport -Mode healthy
        }
        TeleportCheck = @{
            'verification-summary.txt' = New-FakeSummary -Tool TeleportCheck -FormalStatus 0
            'formal-1.txt' = New-FakeTeleportReport -Mode healthy
            'formal-2.txt' = New-FakeTeleportReport -Mode healthy
        }
    }
}

function Get-OneRecoveredCaseFiles {
    $known = Get-KnownCaseFiles
    $known['LifecycleCheck'] = @{
        'verification-summary.txt' = New-FakeSummary -Tool LifecycleCheck -FormalStatus 2
        'formal-1.txt' = New-FakeLifecycleReport -Mode one-recovered
        'formal-2.txt' = New-FakeLifecycleReport -Mode one-recovered
    }
    return $known
}

function Get-NewCaseFiles {
    $known = Get-KnownCaseFiles
    $known['LifecycleCheck'] = @{
        'verification-summary.txt' = New-FakeSummary -Tool LifecycleCheck -FormalStatus 3 -RecordedExit 1 -FinalPass $false
        'formal-1.txt' = New-FakeLifecycleReport -Mode new
        'formal-2.txt' = New-FakeLifecycleReport -Mode new
    }
    return $known
}

function New-FakeStubText {
    return @'
$ErrorActionPreference = 'Stop'
$toolDir = Split-Path -Parent $PSScriptRoot
$repoRoot = Split-Path -Parent (Split-Path -Parent $toolDir)
$caseDir = Join-Path $PSScriptRoot 'CaseData'
$spawn = Join-Path $caseDir 'spawn-child.txt'
if (Test-Path -LiteralPath $spawn) {
    $marker = $env:OFFLINECHECK_TEST_CHILD_PIDFILE
    if ($marker) {
        $ps = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
        $child = Start-Process -FilePath $ps -ArgumentList @('-NoProfile','-Command','Start-Sleep -Seconds 120') -PassThru -WindowStyle Hidden
        [IO.File]::WriteAllText($marker, [string]$child.Id)
    }
}
$sleepFile = Join-Path $caseDir 'sleep.txt'
if (Test-Path -LiteralPath $sleepFile) {
    $seconds = [int]([IO.File]::ReadAllText($sleepFile).Trim())
    if ($seconds -gt 0) { Start-Sleep -Seconds $seconds }
}
$source = Join-Path $caseDir 'files'
$target = Join-Path $toolDir 'reports\verification'
if (Test-Path -LiteralPath $source) {
    [void][IO.Directory]::CreateDirectory($target)
    foreach ($file in Get-ChildItem -LiteralPath $source -Recurse -File) {
        $rel = $file.FullName.Substring((Resolve-Path -LiteralPath $source).Path.Length).TrimStart('\')
        $dest = Join-Path $target $rel
        [void][IO.Directory]::CreateDirectory((Split-Path -Parent $dest))
        $text = [IO.File]::ReadAllText($file.FullName, [Text.Encoding]::UTF8)
        $text = $text.Replace('@REPO@', $repoRoot).Replace('@TOOL@', $toolDir)
        $text = $text.Replace('@DATA@', (Join-Path $repoRoot 'csharp\WkAccess\bundled-paths.json'))
        $text = $text.Replace('@SOURCE@', (Join-Path $repoRoot 'csharp\WkAccess\A11y\PassiveSpeech.cs'))
        $text = $text.Replace('@TELEPORT_SOURCE@', (Join-Path $repoRoot 'csharp\WkAccess\BM\Navigation\TeleportHelper.cs'))
        [IO.File]::WriteAllText($dest, $text, (New-Object Text.UTF8Encoding($true)))
    }
}
$exitFile = Join-Path $caseDir 'exit.txt'
$code = 0
if (Test-Path -LiteralPath $exitFile) { $code = [int]([IO.File]::ReadAllText($exitFile).Trim()) }
exit $code
'@
}

function New-FakeWorkspace {
    param(
        [string]$Name,
        [hashtable]$SuiteFiles,
        [hashtable]$ExitCodes = @{},
        [string]$SleepSuite = '',
        [int]$SleepSeconds = 0,
        [string]$SpawnSuite = '',
        [switch]$ChinesePath
    )
    $leaf = if ($ChinesePath) { 'OCST 中文 路径 ' + [Guid]::NewGuid().ToString('N').Substring(0, 8) } else { 'OCST-' + [Guid]::NewGuid().ToString('N').Substring(0, 8) }
    $root = Join-Path $env:TEMP $leaf
    [void][IO.Directory]::CreateDirectory($root)
    [void]$script:createdRoots.Add($root)

    $ocDir = Join-Path $root 'tools\OfflineCheck'
    [void][IO.Directory]::CreateDirectory($ocDir)
    Copy-Item -LiteralPath (Join-Path $toolDir 'run.ps1') -Destination $ocDir
    Copy-Item -LiteralPath (Join-Path $toolDir 'Summary.ps1') -Destination $ocDir
    Copy-Item -LiteralPath (Join-Path $toolDir 'run.bat') -Destination $ocDir
    Copy-Item -LiteralPath (Join-Path $toolDir '.gitignore') -Destination $ocDir
    Write-FakeFile (Join-Path $root '.gitignore') "reports/`r`n"

    $stub = New-FakeStubText
    $suiteToolFiles = @{
        'RouteCheck' = @('RouteCheck.csproj', 'Extract-ModSources.ps1', 'known-issues.json')
        'SpeechCheck' = @('SpeechCheck.csproj', 'Generate-SourceInfo.ps1', 'known-issues.json')
        'LifecycleCheck' = @('LifecycleCheck.csproj', 'known-issues.json', 'SourceGen\LifecycleSourceGen.csproj', 'SourceGen\Program.cs')
        'TeleportCheck' = @('TeleportCheck.csproj', 'known-issues.json', 'samples.json')
    }
    foreach ($suiteId in @('RouteCheck', 'SpeechCheck', 'LifecycleCheck', 'TeleportCheck')) {
        $suiteDir = Join-Path $root ('tools\' + $suiteId)
        [void][IO.Directory]::CreateDirectory((Join-Path $suiteDir 'Tests'))
        foreach ($rel in $suiteToolFiles[$suiteId]) {
            Write-FakeFile (Join-Path $suiteDir $rel) 'sample'
        }
        Write-FakeFile (Join-Path $suiteDir 'Tests\run-self-tests.ps1') $stub
        $caseDir = Join-Path $suiteDir 'Tests\CaseData'
        [void][IO.Directory]::CreateDirectory((Join-Path $caseDir 'files'))
        if ($SuiteFiles.ContainsKey($suiteId)) {
            foreach ($fileName in $SuiteFiles[$suiteId].Keys) {
                Write-FakeFile (Join-Path $caseDir ('files\' + $fileName)) $SuiteFiles[$suiteId][$fileName]
            }
        }
        $exit = 0
        if ($ExitCodes.ContainsKey($suiteId)) { $exit = [int]$ExitCodes[$suiteId] }
        Write-FakeFile (Join-Path $caseDir 'exit.txt') ([string]$exit)
        if ($SleepSuite -eq $suiteId -and $SleepSeconds -gt 0) { Write-FakeFile (Join-Path $caseDir 'sleep.txt') ([string]$SleepSeconds) }
        if ($SpawnSuite -eq $suiteId) { Write-FakeFile (Join-Path $caseDir 'spawn-child.txt') '1' }
    }

    $sourceFiles = @{
        'csharp\WkAccess\bundled-paths.json' = '[]'
        'csharp\WkAccess\BM\Navigation\RouteFollower.cs' = '// fake route follower'
        'csharp\WkAccess\BM\Navigation\RouteFollower.Matching.cs' = '// fake route matching'
        'csharp\WkAccess\BM\Navigation\AreasData.cs' = '// fake areas data'
        'csharp\WkAccess\BM\Navigation\BundledPathReader.cs' = '// fake bundled path reader'
        'csharp\WkAccess\A11y\PassiveSpeech.cs' = '// fake passive speech'
        'csharp\WkAccess\ModMain.cs' = '// fake main'
        'csharp\WkAccess\BuildInfo.cs' = '// fake build info'
        'csharp\WkAccess\A11yMod\GameFrameTick.cs' = '// fake frame tick'
        'csharp\WkAccess\A11yMod\Patches\GameFrameTickPatch.cs' = '// fake frame tick patch'
        'csharp\WkAccess\BM\Navigation\TeleportHelper.cs' = '// fake teleport helper'
    }
    foreach ($rel in $sourceFiles.Keys) { Write-FakeFile (Join-Path $root $rel) $sourceFiles[$rel] }

    $old = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { & git -C $root init -q 2>&1 | Out-Null }
    finally { $ErrorActionPreference = $old }

    return [pscustomobject]@{
        Root = $root
        OfflineCheck = $ocDir
        Reports = Join-Path $ocDir 'reports'
        RunBat = Join-Path $ocDir 'run.bat'
    }
}

function Invoke-FakeEntry {
    param(
        [string]$BatPath,
        [string]$WorkingDirectory,
        [string]$Arguments = '',
        [int]$TimeoutSeconds = 300,
        [hashtable]$EnvironmentOverrides = @{}
    )
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $env:ComSpec
    $argText = if ([string]::IsNullOrEmpty($Arguments)) { '' } else { ' ' + $Arguments }
    $psi.Arguments = '/d /s /c ""' + $BatPath + '"' + $argText + '"'
    $psi.WorkingDirectory = $WorkingDirectory
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $psi.StandardOutputEncoding = New-Object System.Text.UTF8Encoding($false)
    $psi.StandardErrorEncoding = New-Object System.Text.UTF8Encoding($false)
    foreach ($key in $EnvironmentOverrides.Keys) { $psi.EnvironmentVariables[$key] = [string]$EnvironmentOverrides[$key] }
    $proc = New-Object System.Diagnostics.Process
    $proc.StartInfo = $psi
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $result = [pscustomobject]@{ Started = $false; ExitCode = $null; TimedOut = $false; Output = ''; Error = ''; DurationSeconds = 0; LaunchError = '' }
    try {
        [void]$proc.Start()
        $result.Started = $true
        $outTask = $proc.StandardOutput.ReadToEndAsync()
        $errTask = $proc.StandardError.ReadToEndAsync()
        if (-not $proc.WaitForExit($TimeoutSeconds * 1000)) {
            $result.TimedOut = $true
            try {
                $kill = Start-Process -FilePath (Join-Path $env:SystemRoot 'System32\taskkill.exe') -ArgumentList @('/PID', [string]$proc.Id, '/T', '/F') -WindowStyle Hidden -PassThru -Wait
            }
            catch { }
            if (-not $proc.WaitForExit(10000)) { try { $proc.Kill() } catch { }; try { [void]$proc.WaitForExit(5000) } catch { } }
        }
        try { $result.Output = $outTask.GetAwaiter().GetResult() } catch { }
        try { $result.Error = $errTask.GetAwaiter().GetResult() } catch { }
        if ($proc.HasExited) { $result.ExitCode = $proc.ExitCode }
    }
    catch { $result.LaunchError = $_.Exception.Message }
    finally {
        $proc.Dispose()
        $sw.Stop()
        $result.DurationSeconds = $sw.Elapsed.TotalSeconds
    }
    return $result
}

function Get-ReportPathFromOutput {
    param([string]$Output)
    $m = [regex]::Match($Output, '(?m)^总报告：(.+?)\r?$')
    if ($m.Success) { return $m.Groups[1].Value.Trim() }
    return ''
}

function Save-CaseEvidence {
    param([string]$Name, $RunResult, [string]$ReportPath)
    $caseDir = Join-Path $evidenceRoot $Name
    [void][IO.Directory]::CreateDirectory($caseDir)
    [IO.File]::WriteAllText((Join-Path $caseDir 'console.txt'), ($RunResult.Output + "`r`n--- STDERR ---`r`n" + $RunResult.Error), (New-Object System.Text.UTF8Encoding($true)))
    if ($ReportPath -ne '' -and (Test-Path -LiteralPath $ReportPath)) {
        $runDir = Split-Path -Parent $ReportPath
        $runName = Split-Path -Leaf $runDir
        Copy-Item -LiteralPath $runDir -Destination (Join-Path $caseDir $runName) -Recurse -Force
        [IO.File]::WriteAllText((Join-Path $caseDir 'exit.txt'), [string]$RunResult.ExitCode, (New-Object System.Text.UTF8Encoding($false)))
    }
}

function Remove-SelfTestRoot {
    param([string]$Root)
    if ([string]::IsNullOrWhiteSpace($Root)) { return }
    try {
        $full = [IO.Path]::GetFullPath($Root).TrimEnd('\')
        $temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
        if ([IO.Path]::GetDirectoryName($full) -ne $temp) { return }
        if ([IO.Path]::GetFileName($full) -notmatch '^OCST') { return }
        if (Test-Path -LiteralPath $full) { Remove-Item -LiteralPath $full -Recurse -Force -ErrorAction SilentlyContinue }
    }
    catch { }
}

function Get-InputHashes {
    param([string]$Root)
    $map = @{}
    foreach ($rel in @(
        'csharp\WkAccess\bundled-paths.json',
        'csharp\WkAccess\BM\Navigation\RouteFollower.cs',
        'csharp\WkAccess\BM\Navigation\RouteFollower.Matching.cs',
        'csharp\WkAccess\BM\Navigation\AreasData.cs',
        'csharp\WkAccess\BM\Navigation\BundledPathReader.cs',
        'csharp\WkAccess\A11y\PassiveSpeech.cs',
        'csharp\WkAccess\ModMain.cs',
        'csharp\WkAccess\BuildInfo.cs',
        'csharp\WkAccess\A11yMod\GameFrameTick.cs',
        'csharp\WkAccess\A11yMod\Patches\GameFrameTickPatch.cs'
    )) {
        $path = Join-Path $Root $rel
        if (Test-Path -LiteralPath $path) { $map[$rel] = Get-FakeSha256 $path }
        else { $map[$rel] = 'MISSING' }
    }
    return $map
}

function Get-GitStatusAt {
    param([string]$Root)
    $old = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $lines = & git -C $Root status --short 2>&1
        return (($lines | ForEach-Object { "$_" }) -join "`n")
    }
    finally { $ErrorActionPreference = $old }
}

$tempCwd = $null
$decoyProcess = $null
$script:GlobalOk = $true
$gitBeforeReal = Get-GitStatusAt $repoRoot
$inputHashesReal = Get-InputHashes $repoRoot

try {
    # 直接验证解析器。两份报告即使同样被改坏，也不得通过。
    . (Join-Path $toolDir 'Summary.ps1')
    $cases = Get-KnownCaseFiles
    $route = $cases.RouteCheck['01-正式数据-第一次.txt']
    $voice = $cases.SpeechCheck['formal-1.txt']
    $life = $cases.LifecycleCheck['formal-1.txt']
    $tele = $cases.TeleportCheck['formal-1.txt']
    $sample = Join-Path $evidenceRoot 'parser-sample.txt'
    $variants = @(
        @('语音替换必测场景','SpeechCheck',$voice.Replace('R02','X99')),
        @('生命周期替换必测场景','LifecycleCheck',$life.Replace('T04','X99')),
        @('生命周期替换 T05 必测场景','LifecycleCheck',$life.Replace('T05','X99')),
        @('语音新增异常与结论矛盾','SpeechCheck',$voice.Replace('N01：通过','N01：新增异常').Replace('N01 样本（通过）','N01 样本（新增异常）')),
        @('语音报告缺全部明细','SpeechCheck',$voice.Substring(0,$voice.IndexOf('各场景明细：'))),
        @('语音最后一个事件缺失','SpeechCheck',$voice.Substring(0,$voice.LastIndexOf('  #1 '))),
        @('生命周期报告缺结尾','LifecycleCheck',$life.Substring(0,$life.IndexOf('退出码说明：'))),
        @('生命周期已知问题场景错位','LifecycleCheck',$life.Replace('LC-PUMP-AFTER-STOP（T03）','LC-PUMP-AFTER-STOP（T02）')),
        @('路线匹配统计自相矛盾','RouteCheck',$route.Replace('成功284条，失败0条','成功284条，失败1条')),
        @('路线边界失败被结论漏记','RouteCheck',$route.Replace('通过 14 项，失败 0 项','通过 13 项，失败 1 项')),
        @('路线加载数矛盾','RouteCheck',$route.Replace('未加载2条','未加载3条')),
        @('单向反向失效被漏记','RouteCheck',$route.Replace('反向被拒绝 29/29','反向被拒绝 28/29')),
        @('追加矛盾的退出码','SpeechCheck',($voice + "`n退出码：3（新增）")),
        @('传送健康场景数与结论矛盾','TeleportCheck',$tele.Replace('健康 20','健康 19')),
        @('传送报告缺少正式源码路径','TeleportCheck',($tele -replace '(?m)^  正式源码：[^\r\n]*\r?\n','')),
        @('传送新增问题数量矛盾','TeleportCheck',$tele.Replace('新增问题 0 项','新增问题 1 项'))
    )
    foreach ($case in $variants) {
        Write-FakeFile $sample $case[2]
        $parsed = Get-FormalReport $case[1] $sample
        Add-Check $case[0] ($parsed.ReadOk -and -not $parsed.Complete -and $parsed.Problems.Count -gt 0) ($parsed.Problems -join '；')
    }
    $matchFail = (New-FakeRouteReport -Status 3 -Raw 284 -Loaded 284 -Known 0 -NewCount 1 -Warnings 0 -Forward 283).Replace('成功283条，失败0条','成功283条，失败1条').Replace('四、反向端点匹配',"  正向端点匹配 第2条：路径内容不符`n四、反向端点匹配")
    $empty = (New-FakeRouteReport -Status 3 -Raw 0 -Loaded 0 -Known 0 -NewCount 1 -Warnings 0 -Forward 0 -Reverse 0 -OneWay 0).Replace('二、数据合法性检查',"  失败：基础统计 原始路线数量：空数组`n二、数据合法性检查")
    foreach ($content in @($matchFail,$empty)) {
        Write-FakeFile $sample $content
        $parsed = Get-FormalReport RouteCheck $sample
        Add-Check '路线新增失败正确归为正式状态 3' ($parsed.Complete -and $parsed.ExitCode -eq 3 -and $parsed.NewIssues.Count -eq 1) ($parsed.NewIssues.Identity -join '、')
    }
    $summaryText = $cases.SpeechCheck['verification-summary.txt'].Replace('@REPO@',$repoRoot).Replace('@TOOL@',$toolDir)
    foreach ($variant in @(($summaryText -replace '(?m)^正式逻辑健康结果：.*$', ''),($summaryText + "`n本脚本自身退出状态：1"))) {
        Write-FakeFile $sample $variant
        $parsed = Get-SummaryReport SpeechCheck $sample $repoRoot $toolDir 0
        Add-Check '自测汇总缺健康结果或重复退出码时拒绝' (-not $parsed.AllGood -and $parsed.InconsistencyProblems.Count -gt 0) ($parsed.InconsistencyProblems -join '；')
    }

    # 1. 无历史报告的干净副本 + 全部当前已知问题。
    $files = Get-KnownCaseFiles
    $ws = New-FakeWorkspace -Name 'baseline-known' -SuiteFiles $files
    $gitBefore = Get-GitStatusAt $ws.Root
    $hashesBefore = Get-InputHashes $ws.Root
    $oldDirsBefore = @()
    if (Test-Path -LiteralPath $ws.Reports) { $oldDirsBefore = @(Get-ChildItem -LiteralPath $ws.Reports -Directory | ForEach-Object { $_.Name }) }
    $run = Invoke-FakeEntry -BatPath $ws.RunBat -WorkingDirectory $ws.Root
    $reportPath = Get-ReportPathFromOutput $run.Output
    Save-CaseEvidence 'baseline-known' $run $reportPath
    $text = if ($reportPath -and (Test-Path -LiteralPath $reportPath)) { Read-FakeText $reportPath } else { '' }
    Add-Check '干净副本完整运行通过' ($run.ExitCode -eq 0 -and -not $run.TimedOut) "退出码=$($run.ExitCode)；耗时=$([math]::Round($run.DurationSeconds,1)) 秒；报告存在=$([bool]$reportPath)"
    Add-Check '总报告开头包含标准结论' ($text.Contains('本轮验收通过，四套检查均已完成，没有发现新增异常。') -and $text.Contains('路线　286 条中加载 284 条，未加载 2 条，警告 9 条。') -and $text.Contains('语音　8 个场景已完成，直连失败时当前句 B 仍会漏送。') -and $text.Contains('卸载与调度器　7 个场景已完成，仍会误删其他模组补丁，停止后旧任务仍可能运行。') -and $text.Contains('传送　20 个场景已完成，未发现已知问题或新增异常。')) '已读取本轮总报告开头'
    Add-Check '总报告写有正确入口' ($text.Contains('运行入口：') -and $text.Contains('tools\OfflineCheck\run.bat')) '运行入口行'
    Add-Check '无历史报告时只产生本轮结果' ($oldDirsBefore.Count -eq 0 -and $text.Contains('原有报告保护：通过') -and $text.Contains('检查前既有文件 0 个')) "运行前旧报告目录=$($oldDirsBefore.Count) 个"
    Add-Check '总报告保留各套日志、汇总与两次正式报告' ($text.Contains('完整自测标准输出.txt') -and $text.Contains('verification-summary.txt') -and $text.Contains('01-正式数据-第一次.txt') -and $text.Contains('formal-1.txt') -and $text.Contains('formal-2.txt') -and (Test-Path -LiteralPath (Join-Path $ws.OfflineCheck 'reports'))) '已检查路径与文件'
    $afterText = if ($reportPath) { $text } else { '' }
    Add-Check '总报告展示自测统计与两份正式结果' ($text.Contains('工具自身检查：2 项通过') -and $text.Contains('正式检查汇总行：2 项通过') -and $text.Contains('第一次读取：存在=True；退出码=2；完整=True。') -and $text.Contains('第二次读取：存在=True；退出码=2；完整=True。')) '样本统计 2/2 与正式状态 2'
    $hashesAfter = Get-InputHashes $ws.Root
    $hashSame = $true
    foreach ($key in $hashesBefore.Keys) { if ($hashesBefore[$key] -ne $hashesAfter[$key]) { $hashSame = $false } }
    $gitAfter = Get-GitStatusAt $ws.Root
    Add-Check '原输入哈希与 Git 状态前后一致' ($hashSame -and $gitBefore -eq $gitAfter) "输入一致=$hashSame；Git 状态一致=$($gitBefore -eq $gitAfter)"
    Add-Check '总报告列出新读取实现并纳入输入核对' ($text.Contains('csharp\WkAccess\BM\Navigation\BundledPathReader.cs')) '总报告的正式输入清单包含 BundledPathReader.cs'
    Remove-SelfTestRoot $ws.Root

    # 只在临时副本模拟前一个工具切到 UTF-8 后的标准输入。保留真正的子进程和放行时机。
    $ws = New-FakeWorkspace -Name 'utf8-start-signal' -SuiteFiles (Get-HealthyCaseFiles)
    $runnerFile = Join-Path $ws.OfflineCheck 'run.ps1'
    $runnerText = Read-FakeText $runnerFile
    $sendSignal = '$proc.StandardInput.WriteLine(''run'')'
    $sendWithBom = @'
if ($proc.StandardInput.Encoding.GetPreamble().Length -eq 0) {
            $prefix = [Text.Encoding]::UTF8.GetPreamble()
            $proc.StandardInput.BaseStream.Write($prefix, 0, $prefix.Length)
        }
        $proc.StandardInput.WriteLine('run')
'@
    if ([regex]::Matches($runnerText, [regex]::Escape($sendSignal)).Count -ne 1) { throw '没有唯一的启动信号注入位置' }
    Write-FakeFile $runnerFile ($runnerText.Replace($sendSignal, $sendWithBom))
    $run = Invoke-FakeEntry -BatPath $ws.RunBat -WorkingDirectory $ws.Root
    $reportPath = Get-ReportPathFromOutput $run.Output
    Save-CaseEvidence 'utf8-start-signal' $run $reportPath
    $text = if ($reportPath -and (Test-Path -LiteralPath $reportPath)) { Read-FakeText $reportPath } else { '' }
    Add-Check '带 UTF-8 BOM 的启动信号能放行四套子检查' ($run.ExitCode -eq 0 -and $text.Contains('正式检查综合状态 0')) "退出码=$($run.ExitCode)"
    Remove-SelfTestRoot $ws.Root

    # 2. 全部健康。
    $ws = New-FakeWorkspace -SuiteFiles (Get-HealthyCaseFiles)
    $run = Invoke-FakeEntry -BatPath $ws.RunBat -WorkingDirectory $ws.Root
    $reportPath = Get-ReportPathFromOutput $run.Output
    Save-CaseEvidence 'all-healthy' $run $reportPath
    $text = if ($reportPath -and (Test-Path -LiteralPath $reportPath)) { Read-FakeText $reportPath } else { '' }
    Add-Check '全部健康样本验收通过且综合状态 0' ($run.ExitCode -eq 0 -and $text.Contains('本轮验收通过') -and $text.Contains('正式检查综合状态 0') -and $text.Contains('模组当前没有已知问题或警告。')) "退出码=$($run.ExitCode)"
    Remove-SelfTestRoot $ws.Root

    # 3. 只有警告。
    $ws = New-FakeWorkspace -SuiteFiles (Get-WarningsCaseFiles)
    $run = Invoke-FakeEntry -BatPath $ws.RunBat -WorkingDirectory $ws.Root
    $reportPath = Get-ReportPathFromOutput $run.Output
    Save-CaseEvidence 'warnings-only' $run $reportPath
    $text = if ($reportPath -and (Test-Path -LiteralPath $reportPath)) { Read-FakeText $reportPath } else { '' }
    Add-Check '只有警告样本仍视为通过' ($run.ExitCode -eq 0 -and $text.Contains('模组仍有路线警告。') -and $text.Contains('正式检查综合状态 2') -and -not $text.Contains('known-skipped-route-248')) "退出码=$($run.ExitCode)"
    Remove-SelfTestRoot $ws.Root

    # 4. 仅剩已知问题且减少一项，测试不因已知数量变少拒绝。
    $ws = New-FakeWorkspace -SuiteFiles (Get-OneRecoveredCaseFiles)
    $run = Invoke-FakeEntry -BatPath $ws.RunBat -WorkingDirectory $ws.Root
    $reportPath = Get-ReportPathFromOutput $run.Output
    Save-CaseEvidence 'one-recovered' $run $reportPath
    $text = if ($reportPath -and (Test-Path -LiteralPath $reportPath)) { Read-FakeText $reportPath } else { '' }
    Add-Check '已知问题减少一项仍可通过' ($run.ExitCode -eq 0 -and $text.Contains('卸载与调度器　7 个场景已完成，仍会误删其他模组补丁。') -and -not $text.Contains('停止后旧任务仍可能运行。')) "退出码=$($run.ExitCode)"
    Remove-SelfTestRoot $ws.Root

    # 5. 独立样本出现新增异常。
    $ws = New-FakeWorkspace -SuiteFiles (Get-NewCaseFiles) -ExitCodes @{ LifecycleCheck = 1 }
    $run = Invoke-FakeEntry -BatPath $ws.RunBat -WorkingDirectory $ws.Root
    $reportPath = Get-ReportPathFromOutput $run.Output
    Save-CaseEvidence 'new-issue' $run $reportPath
    $text = if ($reportPath -and (Test-Path -LiteralPath $reportPath)) { Read-FakeText $reportPath } else { '' }
    Add-Check '新增异常样本验收未通过并保留综合状态 3' ($run.ExitCode -eq 1 -and $text.Contains('本轮验收未通过') -and $text.Contains('正式检查综合状态 3') -and $text.Contains('T01/FRAME_TASK_DUPLICATED') -and $text.Contains('LC-UNPATCH-OTHER') -and $text.Contains('LC-PUMP-AFTER-STOP')) "退出码=$($run.ExitCode)"
    Remove-SelfTestRoot $ws.Root

    # 6. 仅有一份正式报告。
    $files = Clone-CaseFiles (Get-KnownCaseFiles)
    $files['RouteCheck'].Remove('01-正式数据-第二次.txt')
    $ws = New-FakeWorkspace -SuiteFiles $files
    $run = Invoke-FakeEntry -BatPath $ws.RunBat -WorkingDirectory $ws.Root
    $reportPath = Get-ReportPathFromOutput $run.Output
    Save-CaseEvidence 'only-one-report' $run $reportPath
    $text = if ($reportPath -and (Test-Path -LiteralPath $reportPath)) { Read-FakeText $reportPath } else { '' }
    Add-Check '只有一份正式报告时拒绝通过' ($run.ExitCode -eq 1 -and $text.Contains('本轮两份正式报告没有同时存在并可读')) "退出码=$($run.ExitCode)"
    Remove-SelfTestRoot $ws.Root

    # 7. 第二份正式报告截断。
    $files = Clone-CaseFiles (Get-KnownCaseFiles)
    $full = $files['RouteCheck']['01-正式数据-第二次.txt']
    $files['RouteCheck']['01-正式数据-第二次.txt'] = (@($full -split "`r?`n") | Select-Object -First 7) -join "`r`n"
    $ws = New-FakeWorkspace -SuiteFiles $files
    $run = Invoke-FakeEntry -BatPath $ws.RunBat -WorkingDirectory $ws.Root
    $reportPath = Get-ReportPathFromOutput $run.Output
    Save-CaseEvidence 'truncated-report' $run $reportPath
    $text = if ($reportPath -and (Test-Path -LiteralPath $reportPath)) { Read-FakeText $reportPath } else { '' }
    Add-Check '截断的正式报告不被当作完整报告' ($run.ExitCode -eq 1 -and $text.Contains('第 2 份正式报告未完整执行或章节不完整')) "退出码=$($run.ExitCode)"
    Remove-SelfTestRoot $ws.Root

    # 8. 两次正式报告结论矛盾。
    $files = Clone-CaseFiles (Get-KnownCaseFiles)
    $files['RouteCheck']['01-正式数据-第二次.txt'] = New-FakeRouteReport -Known 1 -Warnings 0 -Raw 286 -Loaded 285 -Forward 285 -Reverse 256 -FailureLines '  第248条（褐铁战车 → 灰烬林-春秋寨）：折线路径点数量为 2（已知问题：known-skipped-route-248）'
    $ws = New-FakeWorkspace -SuiteFiles $files
    $run = Invoke-FakeEntry -BatPath $ws.RunBat -WorkingDirectory $ws.Root
    $reportPath = Get-ReportPathFromOutput $run.Output
    Save-CaseEvidence 'contradictory-reports' $run $reportPath
    $text = if ($reportPath -and (Test-Path -LiteralPath $reportPath)) { Read-FakeText $reportPath } else { '' }
    Add-Check '两次正式报告矛盾时拒绝通过' ($run.ExitCode -eq 1 -and $text.Contains('两次正式报告的关键结论、问题分类或场景状态不一致')) "退出码=$($run.ExitCode)"
    Remove-SelfTestRoot $ws.Root

    # 9. 完整自测脚本非零但报告写通过。
    $ws = New-FakeWorkspace -SuiteFiles (Get-KnownCaseFiles) -ExitCodes @{ RouteCheck = 1 }
    $run = Invoke-FakeEntry -BatPath $ws.RunBat -WorkingDirectory $ws.Root
    $reportPath = Get-ReportPathFromOutput $run.Output
    Save-CaseEvidence 'child-nonzero-report-pass' $run $reportPath
    $text = if ($reportPath -and (Test-Path -LiteralPath $reportPath)) { Read-FakeText $reportPath } else { '' }
    Add-Check '脚本非零但报告写通过仍拒绝' ($run.ExitCode -eq 1 -and $text.Contains('完整自测脚本退出码 1') -and $text.Contains('自测汇总记录的退出状态')) "退出码=$($run.ExitCode)"
    Remove-SelfTestRoot $ws.Root

    # 10. 子进程返回 0 但正式报告含新增异常。
    $files = Clone-CaseFiles (Get-NewCaseFiles)
    $files['LifecycleCheck']['verification-summary.txt'] = New-FakeSummary -Tool LifecycleCheck -FormalStatus 3 -RecordedExit 0 -FinalPass $true
    $ws = New-FakeWorkspace -SuiteFiles $files
    $run = Invoke-FakeEntry -BatPath $ws.RunBat -WorkingDirectory $ws.Root
    $reportPath = Get-ReportPathFromOutput $run.Output
    Save-CaseEvidence 'child-zero-new-report' $run $reportPath
    $text = if ($reportPath -and (Test-Path -LiteralPath $reportPath)) { Read-FakeText $reportPath } else { '' }
    Add-Check '子进程返回 0 但报告含新增仍拒绝' ($run.ExitCode -eq 1 -and $text.Contains('正式检查综合状态 3') -and $text.Contains('T01/FRAME_TASK_DUPLICATED')) "退出码=$($run.ExitCode)"
    Remove-SelfTestRoot $ws.Root

    # 11. 正式报告使用未知退出码。
    $files = Clone-CaseFiles (Get-KnownCaseFiles)
    $files['SpeechCheck']['verification-summary.txt'] = New-FakeSummary -Tool SpeechCheck -FormalStatus 7 -RecordedExit 1 -FinalPass $false
    $files['SpeechCheck']['formal-1.txt'] = New-FakeSpeechReport -Mode known -Status 7
    $files['SpeechCheck']['formal-2.txt'] = New-FakeSpeechReport -Mode known -Status 7
    $ws = New-FakeWorkspace -SuiteFiles $files -ExitCodes @{ SpeechCheck = 1 }
    $run = Invoke-FakeEntry -BatPath $ws.RunBat -WorkingDirectory $ws.Root
    $reportPath = Get-ReportPathFromOutput $run.Output
    Save-CaseEvidence 'unknown-formal-code' $run $reportPath
    $text = if ($reportPath -and (Test-Path -LiteralPath $reportPath)) { Read-FakeText $reportPath } else { '' }
    Add-Check '正式报告未知退出码被明确拒绝' ($run.ExitCode -eq 1 -and $text.Contains('无法识别的退出码')) "退出码=$($run.ExitCode)"
    Remove-SelfTestRoot $ws.Root

    # 12. 完整自测脚本使用未知退出码。
    $ws = New-FakeWorkspace -SuiteFiles (Get-KnownCaseFiles) -ExitCodes @{ LifecycleCheck = 42 }
    $run = Invoke-FakeEntry -BatPath $ws.RunBat -WorkingDirectory $ws.Root
    $reportPath = Get-ReportPathFromOutput $run.Output
    Save-CaseEvidence 'unknown-child-code' $run $reportPath
    $text = if ($reportPath -and (Test-Path -LiteralPath $reportPath)) { Read-FakeText $reportPath } else { '' }
    Add-Check '脚本未知退出码被明确拒绝' ($run.ExitCode -eq 1 -and $text.Contains('完整自测脚本退出码 42')) "退出码=$($run.ExitCode)"
    Remove-SelfTestRoot $ws.Root

    # 13. 场景缺失但仍声称 8/8。
    $files = Clone-CaseFiles (Get-KnownCaseFiles)
    foreach ($name in @('formal-1.txt', 'formal-2.txt')) {
        $files['SpeechCheck'][$name] = ($files['SpeechCheck'][$name] -replace '(?m)^N01：通过\r?\n', '')
    }
    $ws = New-FakeWorkspace -SuiteFiles $files
    $run = Invoke-FakeEntry -BatPath $ws.RunBat -WorkingDirectory $ws.Root
    $reportPath = Get-ReportPathFromOutput $run.Output
    Save-CaseEvidence 'missing-scenario' $run $reportPath
    $text = if ($reportPath -and (Test-Path -LiteralPath $reportPath)) { Read-FakeText $reportPath } else { '' }
    Add-Check '报告声明的场景数与实际行数不符时拒绝' ($run.ExitCode -eq 1 -and $text.Contains('场景结果行数') -and $text.Contains('不一致')) "退出码=$($run.ExitCode)"
    Remove-SelfTestRoot $ws.Root

    # 14. 超时：只终止本次启动的进程树。
    $files = Get-KnownCaseFiles
    $files['RouteCheck'] = @{}
    $marker = Join-Path $evidenceRoot 'timeout-child.pid'
    $decoy = Start-Process -FilePath (Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe') -ArgumentList @('-NoProfile','-Command','Start-Sleep -Seconds 90') -PassThru -WindowStyle Hidden
    $decoyProcess = $decoy
    $ws = New-FakeWorkspace -SuiteFiles $files -SleepSuite 'RouteCheck' -SleepSeconds 30 -SpawnSuite 'RouteCheck'
    $run = Invoke-FakeEntry -BatPath $ws.RunBat -WorkingDirectory $ws.Root -Arguments '-SuiteTimeoutSeconds 2' -EnvironmentOverrides @{ 'OFFLINECHECK_TEST_CHILD_PIDFILE' = $marker }
    $reportPath = Get-ReportPathFromOutput $run.Output
    Save-CaseEvidence 'timeout' $run $reportPath
    $text = if ($reportPath -and (Test-Path -LiteralPath $reportPath)) { Read-FakeText $reportPath } else { '' }
    Add-Check '单套超时使总入口失败并继续其他套' ($run.ExitCode -eq 1 -and $text.Contains('超过 2 秒未结束') -and $text.Contains('语音　8 个场景已完成') -and $text.Contains('卸载与调度器　7 个场景已完成')) "退出码=$($run.ExitCode)"
    Start-Sleep -Milliseconds 500
    $childPid = $null
    if (Test-Path -LiteralPath $marker) { $childPid = [int](Read-FakeText $marker).Trim() }
    $childAlive = $false
    if ($null -ne $childPid) { $childAlive = $null -ne (Get-Process -Id $childPid -ErrorAction SilentlyContinue) }
    $decoyAlive = $null -ne (Get-Process -Id $decoy.Id -ErrorAction SilentlyContinue)
    Add-Check '超时只结束本次子进程树' ($null -ne $childPid -and -not $childAlive -and $text.Contains('已终止本次子进程树')) "子进程 PID=$childPid；仍存活=$childAlive"
    Add-Check '超时没有按进程名结束无关 PowerShell' $decoyAlive "无关 PowerShell PID=$($decoy.Id)；仍存活=$decoyAlive"
    if ($null -ne $childPid -and $childAlive) { Stop-Process -Id $childPid -Force -ErrorAction SilentlyContinue }
    if ($decoyAlive) { Stop-Process -Id $decoy.Id -Force -ErrorAction SilentlyContinue }
    $decoyProcess = $null
    Remove-SelfTestRoot $ws.Root

    # 15. 报告目录是目录联接时必须拒绝写入。
    $ws = New-FakeWorkspace -SuiteFiles (Get-KnownCaseFiles)
    $linkTarget = Join-Path $env:TEMP ('OCST-target-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    [void]$script:createdRoots.Add($linkTarget)
    [void][IO.Directory]::CreateDirectory($linkTarget)
    $outsideFile = Join-Path $linkTarget 'keep.txt'
    Write-FakeFile $outsideFile 'outside-sentinel'
    $outsideHash = Get-FakeSha256 $outsideFile
    $mklink = & cmd.exe /d /s /c ('mklink /J "' + $ws.Reports + '" "' + $linkTarget + '"') 2>&1
    $linkExit = $LASTEXITCODE
    $run = Invoke-FakeEntry -BatPath $ws.RunBat -WorkingDirectory $ws.Root
    $reportPath = Get-ReportPathFromOutput $run.Output
    Save-CaseEvidence 'unsafe-report-junction' $run $reportPath
    $outsideAfter = Get-FakeSha256 $outsideFile
    Add-Check '报告目录联接被拒绝且外部文件未变' ($linkExit -eq 0 -and $run.ExitCode -eq 1 -and $run.Output.Contains('拒绝使用目录联接或符号链接') -and $outsideHash -eq $outsideAfter) "退出码=$($run.ExitCode)；外部哈希未变=$($outsideHash -eq $outsideAfter)"
    if (Test-Path -LiteralPath $ws.Reports) { & cmd.exe /d /s /c ('rmdir "' + $ws.Reports + '"') 2>&1 | Out-Null }
    Remove-SelfTestRoot $linkTarget
    Remove-SelfTestRoot $ws.Root

    # 16. 旧成功报告 + 本轮第一套缺输入，旧结果不能混用。
    $files = Get-KnownCaseFiles
    $ws = New-FakeWorkspace -SuiteFiles $files
    $oldOffline = Join-Path $ws.Reports '20200101-old-success\离线检查总报告.txt'
    Write-FakeFile $oldOffline 'OLD SUCCESS - MUST NOT BE USED'
    $oldOfflineHash = Get-FakeSha256 $oldOffline
    $externalOld = Join-Path $env:TEMP ('OCST-hard-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    [void]$script:createdRoots.Add($externalOld)
    & cmd.exe /d /s /c ('mklink /H "' + $externalOld + '" "' + $oldOffline + '"') 2>&1 | Out-Null
    $oldRoute1 = Join-Path $ws.Root 'tools\RouteCheck\reports\verification\01-正式数据-第一次.txt'
    $oldRoute2 = Join-Path $ws.Root 'tools\RouteCheck\reports\verification\01-正式数据-第二次.txt'
    $oldRouteSummary = Join-Path $ws.Root 'tools\RouteCheck\reports\verification\verification-summary.txt'
    Write-FakeFile $oldRoute1 $files['RouteCheck']['01-正式数据-第一次.txt']
    Write-FakeFile $oldRoute2 $files['RouteCheck']['01-正式数据-第二次.txt']
    Write-FakeFile $oldRouteSummary $files['RouteCheck']['verification-summary.txt']
    $oldRouteHash = Get-FakeSha256 $oldRoute1
    Remove-Item -LiteralPath (Join-Path $ws.Root 'csharp\WkAccess\BM\Navigation\AreasData.cs') -Force
    $run = Invoke-FakeEntry -BatPath $ws.RunBat -WorkingDirectory $ws.Root
    $reportPath = Get-ReportPathFromOutput $run.Output
    Save-CaseEvidence 'old-report-missing-input' $run $reportPath
    $text = if ($reportPath -and (Test-Path -LiteralPath $reportPath)) { Read-FakeText $reportPath } else { '' }
    Add-Check '旧成功报告不会被本轮复用' ($run.ExitCode -eq 1 -and $text.Contains('本轮验收未通过') -and $text.Contains('路线　本次未完成') -and $text.Contains('缺少正式输入：csharp\WkAccess\BM\Navigation\AreasData.cs') -and -not $text.Contains('本轮验收通过')) "退出码=$($run.ExitCode)"
    Add-Check '第一套缺文件时其余三套仍产出结果' ($text.Contains('语音　8 个场景已完成') -and $text.Contains('卸载与调度器　7 个场景已完成') -and $text.Contains('传送　20 个场景已完成')) '报告包含语音、卸载调度器和传送结果'
    Add-Check '旧报告和硬链接外部内容保持不变' ((Get-FakeSha256 $oldOffline) -eq $oldOfflineHash -and (Get-FakeSha256 $externalOld) -eq $oldOfflineHash -and (Get-FakeSha256 $oldRoute1) -eq $oldRouteHash) '旧总报告、硬链接和旧路线报告哈希未变'
    Remove-Item -LiteralPath $externalOld -Force -ErrorAction SilentlyContinue
    Remove-SelfTestRoot $ws.Root

    # 16b. 新读取实现缺失时，路线检查不得复用旧成功报告。
    $files = Get-KnownCaseFiles
    $ws = New-FakeWorkspace -SuiteFiles $files
    Remove-Item -LiteralPath (Join-Path $ws.Root 'csharp\WkAccess\BM\Navigation\BundledPathReader.cs') -Force
    $run = Invoke-FakeEntry -BatPath $ws.RunBat -WorkingDirectory $ws.Root
    $reportPath = Get-ReportPathFromOutput $run.Output
    Save-CaseEvidence 'missing-reader-input' $run $reportPath
    $text = if ($reportPath -and (Test-Path -LiteralPath $reportPath)) { Read-FakeText $reportPath } else { '' }
    Add-Check '缺少 BundledPathReader.cs 时路线检查不继续' ($run.ExitCode -eq 1 -and $text.Contains('路线　本次未完成') -and $text.Contains('缺少正式输入：csharp\WkAccess\BM\Navigation\BundledPathReader.cs') -and $text.Contains('语音　8 个场景已完成')) "退出码=$($run.ExitCode)"
    Remove-SelfTestRoot $ws.Root

    # 16c. 匹配职责文件缺失时，路线检查同样不得复用旧成功报告。
    $files = Get-KnownCaseFiles
    $ws = New-FakeWorkspace -SuiteFiles $files
    Remove-Item -LiteralPath (Join-Path $ws.Root 'csharp\WkAccess\BM\Navigation\RouteFollower.Matching.cs') -Force
    $run = Invoke-FakeEntry -BatPath $ws.RunBat -WorkingDirectory $ws.Root
    $reportPath = Get-ReportPathFromOutput $run.Output
    Save-CaseEvidence 'missing-matching-input' $run $reportPath
    $text = if ($reportPath -and (Test-Path -LiteralPath $reportPath)) { Read-FakeText $reportPath } else { '' }
    Add-Check '缺少 RouteFollower.Matching.cs 时路线检查不继续' ($run.ExitCode -eq 1 -and $text.Contains('路线　本次未完成') -and $text.Contains('缺少正式输入：csharp\WkAccess\BM\Navigation\RouteFollower.Matching.cs') -and $text.Contains('语音　8 个场景已完成')) "退出码=$($run.ExitCode)"
    Remove-SelfTestRoot $ws.Root

    # 16d. 运行途中改动匹配职责文件，报告必须给出前后指纹并判定本批过期。
    $files = Get-KnownCaseFiles
    $ws = New-FakeWorkspace -SuiteFiles $files -SleepSuite 'SpeechCheck' -SleepSeconds 4
    $reportsRoot = Join-Path $ws.Root 'tools\OfflineCheck\reports'
    $changePsi = New-Object System.Diagnostics.ProcessStartInfo
    $changePsi.FileName = $env:ComSpec
    $changePsi.Arguments = '/d /s /c ""' + $ws.RunBat + '""'
    $changePsi.WorkingDirectory = $ws.Root
    $changePsi.UseShellExecute = $false
    $changePsi.RedirectStandardOutput = $true
    $changePsi.RedirectStandardError = $true
    $changePsi.CreateNoWindow = $true
    $changePsi.StandardOutputEncoding = New-Object System.Text.UTF8Encoding($false)
    $changePsi.StandardErrorEncoding = New-Object System.Text.UTF8Encoding($false)
    $runner = New-Object System.Diagnostics.Process
    $runner.StartInfo = $changePsi
    [void]$runner.Start()
    $changeOutTask = $runner.StandardOutput.ReadToEndAsync()
    $changeErrTask = $runner.StandardError.ReadToEndAsync()
    $runDirForChange = ''
    for ($i = 0; $i -lt 600; $i++) {
        if (Test-Path -LiteralPath $reportsRoot) {
            foreach ($d in @(Get-ChildItem -LiteralPath $reportsRoot -Directory)) {
                if (Test-Path -LiteralPath (Join-Path $d.FullName 'SpeechCheck')) {
                    $runDirForChange = $d.FullName
                    break
                }
            }
        }
        if ($runDirForChange -ne '' -or $runner.HasExited) { break }
        Start-Sleep -Milliseconds 100
    }
    if ($runDirForChange -ne '') {
        Add-Content -LiteralPath (Join-Path $ws.Root 'csharp\WkAccess\BM\Navigation\RouteFollower.Matching.cs') -Value "`r`n// self-test: changed during unified check" -Encoding UTF8
    }
    if (-not $runner.WaitForExit(180000)) {
        try { $runner.Kill() } catch { }
        try { [void]$runner.WaitForExit(5000) } catch { }
    }
    $runCode = $runner.ExitCode
    $runOutput = ''
    $runError = ''
    try { $runOutput = $changeOutTask.GetAwaiter().GetResult() } catch { }
    try { $runError = $changeErrTask.GetAwaiter().GetResult() } catch { }
    $changeReport = if ($runDirForChange -ne '') { Join-Path $runDirForChange '离线检查总报告.txt' } else { '' }
    $changeText = if ($changeReport -ne '' -and (Test-Path -LiteralPath $changeReport)) { Read-FakeText $changeReport } else { '' }
    $changeResult = [pscustomobject]@{ Started = $true; ExitCode = $runCode; TimedOut = $false; Output = $runOutput; Error = $runError; DurationSeconds = 0; LaunchError = '' }
    Save-CaseEvidence 'input-change-during-run' $changeResult $changeReport
    Add-Check '运行途中改动匹配文件后统一入口退出 1' ($runDirForChange -ne '' -and $runCode -eq 1) "退出码=$runCode；检测到运行目录=$($runDirForChange -ne '')"
    Add-Check '输入变化报告标明本批结果已过期' ($changeText.Contains('本批结果已过期：原仓库输入在运行期间发生变化：csharp\WkAccess\BM\Navigation\RouteFollower.Matching.cs')) '总报告包含匹配文件输入变化说明'
    Add-Check '输入变化报告给出运行前后指纹' ($changeText.Contains('运行前=') -and $changeText.Contains('运行后=') -and $changeText.Contains('RouteFollower.Matching.cs')) '总报告列出运行前/运行后哈希'
    Remove-SelfTestRoot $ws.Root

    # 17. 含中文和空格的路径，从其他工作目录调用。
    $tempCwd = Join-Path $env:TEMP ('OCST 中文 空格 cwd ' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    [void][IO.Directory]::CreateDirectory($tempCwd)
    $ws = New-FakeWorkspace -SuiteFiles (Get-KnownCaseFiles) -ChinesePath
    $run = Invoke-FakeEntry -BatPath $ws.RunBat -WorkingDirectory $tempCwd
    $reportPath = Get-ReportPathFromOutput $run.Output
    Save-CaseEvidence 'chinese-space-other-cwd' $run $reportPath
    $text = if ($reportPath -and (Test-Path -LiteralPath $reportPath)) { Read-FakeText $reportPath } else { '' }
    Add-Check '含中文空格路径和外部工作目录仍成功' ($run.ExitCode -eq 0 -and $text.Contains('本轮验收通过') -and $text.Contains('调用时工作目录：' + $tempCwd)) "退出码=$($run.ExitCode)；耗时=$([math]::Round($run.DurationSeconds,1)) 秒"
    Add-Check '从其他工作目录调用没有等待按键卡住' (-not $run.TimedOut -and $run.DurationSeconds -lt 120) "外部超时未触发；耗时=$([math]::Round($run.DurationSeconds,1)) 秒"
    Remove-SelfTestRoot $ws.Root
    Remove-SelfTestRoot $tempCwd
    $tempCwd = $null

    # 18. 传送项目出现新增异常时，总报告单独给出“传送”结论并保留问题标识。
    $files = Clone-CaseFiles (Get-KnownCaseFiles)
    $files['TeleportCheck'] = @{
        'verification-summary.txt' = New-FakeSummary -Tool TeleportCheck -FormalStatus 3 -RecordedExit 1 -FinalPass $false
        'formal-1.txt' = New-FakeTeleportReport -Mode new
        'formal-2.txt' = New-FakeTeleportReport -Mode new
    }
    $ws = New-FakeWorkspace -SuiteFiles $files -ExitCodes @{ TeleportCheck = 1 }
    $run = Invoke-FakeEntry -BatPath $ws.RunBat -WorkingDirectory $ws.Root
    $reportPath = Get-ReportPathFromOutput $run.Output
    Save-CaseEvidence 'teleport-new-issue' $run $reportPath
    $text = if ($reportPath -and (Test-Path -LiteralPath $reportPath)) { Read-FakeText $reportPath } else { '' }
    Add-Check '传送新增异常样本验收未通过并保留问题标识' ($run.ExitCode -eq 1 -and $text.Contains('正式检查综合状态 3') -and $text.Contains('TeleportCheck：S09/FAIL') -and $text.Contains('传送　20 个场景已完成，发现新增异常 1 项。')) "退出码=$($run.ExitCode)"
    Remove-SelfTestRoot $ws.Root

    $gitAfterReal = Get-GitStatusAt $repoRoot
    $inputHashesRealAfter = Get-InputHashes $repoRoot
    $realInputSame = $true
    foreach ($key in $inputHashesReal.Keys) { if ($inputHashesReal[$key] -ne $inputHashesRealAfter[$key]) { $realInputSame = $false } }
    Add-Check '本次自测未改动正式输入和原仓库 Git 状态' ($realInputSame -and $gitBeforeReal -eq $gitAfterReal) "正式输入一致=$realInputSame；原仓库 Git 状态一致=$($gitBeforeReal -eq $gitAfterReal)"
}
catch {
    Add-Check '自测脚本未因异常中止' $false $_.Exception.Message
}
finally {
    if ($null -ne $decoyProcess) { Stop-Process -Id $decoyProcess.Id -Force -ErrorAction SilentlyContinue }
    if ($null -ne $tempCwd) { Remove-SelfTestRoot $tempCwd }
    foreach ($root in $script:createdRoots) { Remove-SelfTestRoot $root }
}

$pass = @($script:checks | Where-Object { $_.Ok }).Count
$fail = @($script:checks | Where-Object { $_.Ok -eq $false }).Count
$total = $script:checks.Count
$allOk = ($fail -eq 0 -and $total -gt 0)
$summary = New-Object System.Text.StringBuilder
[void]$summary.AppendLine('OfflineCheck 汇总逻辑自测记录')
[void]$summary.AppendLine('检查时间：' + (Get-Date).ToString('yyyy-MM-dd HH:mm:ss zzz'))
[void]$summary.AppendLine('仓库根目录：' + $repoRoot)
[void]$summary.AppendLine('证据目录：' + $evidenceRoot)
[void]$summary.AppendLine('')
foreach ($check in $script:checks) {
    if ($check.Ok) { [void]$summary.AppendLine('通过：' + $check.Name + '。' + $check.Detail) }
    else { [void]$summary.AppendLine('未通过：' + $check.Name + '。' + $check.Detail) }
}
[void]$summary.AppendLine('')
[void]$summary.AppendLine('通过：' + $pass + ' 项；未通过：' + $fail + ' 项；总数：' + $total + ' 项。')
[void]$summary.AppendLine('最终状态：' + $(if ($allOk) { '通过' } else { '不通过' }))
[void]$summary.AppendLine('本脚本自身退出状态：' + $(if ($allOk) { '0' } else { '1' }))
$summaryPath = Join-Path $evidenceRoot 'verification-summary.txt'
[IO.File]::WriteAllText($summaryPath, $summary.ToString(), (New-Object System.Text.UTF8Encoding($true)))
Write-Output $summary.ToString()
Write-Output ('自测汇总：' + $summaryPath)
Write-Output ('自测退出码：' + $(if ($allOk) { '0' } else { '1' }))
exit $(if ($allOk) { 0 } else { 1 })
