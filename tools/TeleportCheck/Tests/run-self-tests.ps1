$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$OutputEncoding = New-Object System.Text.UTF8Encoding($false)

$script:toolChecks = New-Object System.Collections.ArrayList
$script:formalChecks = New-Object System.Collections.ArrayList
$script:createdRoots = New-Object System.Collections.ArrayList
$script:formal1 = $null
$script:formal2 = $null

$toolDir = Split-Path -Parent $PSScriptRoot
$repoRoot = (Resolve-Path (Join-Path $toolDir '..\..')).Path
$project = Join-Path $toolDir 'TeleportCheck.csproj'
$dll = Join-Path $toolDir 'bin\Release\net8.0\TeleportCheck.dll'
$reportsDir = Join-Path $toolDir 'reports'
$verifyDir = Join-Path $reportsDir 'verification'

function Write-Utf8([string]$Path, [string]$Text, [bool]$Bom = $false) {
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) {
        [System.IO.Directory]::CreateDirectory($dir) | Out-Null
    }
    [System.IO.File]::Delete($Path)
    $stream = [System.IO.File]::Open($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
    try {
        $writer = New-Object System.IO.StreamWriter($stream, (New-Object System.Text.UTF8Encoding($Bom)))
        try { $writer.Write($Text) } finally { $writer.Dispose() }
    } finally { $stream.Dispose() }
}

function Read-Text([string]$Path) {
    return [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
}

function Invoke-Dotnet([string[]]$Arguments, [string]$LogPath) {
    $previous = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $lines = & dotnet @Arguments 2>&1
        $code = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previous }
    $text = ($lines | Out-String)
    if ($LogPath) { Write-Utf8 $LogPath $text $false }
    return [pscustomobject]@{ Code = $code; Output = $text }
}

function Add-ToolCheck([string]$Name, [bool]$Ok, [string]$Detail) {
    [void]$script:toolChecks.Add([pscustomobject]@{ Name = $Name; Ok = $Ok; Detail = $Detail })
}

function Add-FormalCheck([string]$Name, [bool]$Ok, [string]$Detail) {
    [void]$script:formalChecks.Add([pscustomobject]@{ Name = $Name; Ok = $Ok; Detail = $Detail })
}

function Get-Count([string]$Text, [string]$Label) {
    $m = [regex]::Matches($Text, '(\d+)\s*' + [regex]::Escape($Label))
    if ($m.Count -eq 0) { return -1 }
    return [int]$m[$m.Count - 1].Groups[1].Value
}

function Normalize-Report([string]$Text) {
    $kept = @()
    foreach ($line in ($Text -split '\r?\n')) {
        if ($line -match '^检查时间：') { continue }
        if ($line -match '^  从开始到最终播报/观察结束：') { continue }
        if ($line -match '^  操作编号：') { continue }
        if ($line -match '^  结果记录：') { continue }
        if ($line -match '^    \+\d+ms ') { continue }
        $kept += $line
    }
    return ($kept -join "`n")
}

function Test-FormalShape([string]$Text, [int]$ExpectedScenarios) {
    $statusLines = @([regex]::Matches($Text, '(?m)^(S\d+)：(通过|失败|未完成)\s*$'))
    if ($statusLines.Count -ne $ExpectedScenarios) { return $false }
    if (@($statusLines | Where-Object { $_.Groups[2].Value -ne '通过' }).Count -ne 0) { return $false }
    if ($Text -notmatch '(?m)^阈值样本核对：通过\s*$') { return $false }
    if ($Text -notmatch '(?m)^已知问题（已复现）：\s*$') { return $false }
    if ($Text -notmatch '(?m)^新增问题：\s*$') { return $false }
    if ($Text -notmatch '(?m)^未执行项：\s*$') { return $false }
    if ($Text -notmatch '(?m)^各场景明细：\s*$') { return $false }
    return $true
}

function New-MinimalCopy([string]$Name) {
    $root = Join-Path $env:TEMP ("TeleportCheck-selftest-" + $Name + "-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
    $tool = Join-Path $root 'tools\TeleportCheck'
    $sourceDir = Join-Path $root 'csharp\WkAccess\BM\Navigation'
    [System.IO.Directory]::CreateDirectory($tool) | Out-Null
    [System.IO.Directory]::CreateDirectory($sourceDir) | Out-Null
    Get-ChildItem -LiteralPath $toolDir -File -Force | Where-Object {
        $_.Extension -in @('.cs', '.csproj', '.json', '.bat')
    } | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $tool -Force }
    Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\BM\Navigation\TeleportHelper.cs') `
        -Destination (Join-Path $sourceDir 'TeleportHelper.cs') -Force
    $a11yDir = Join-Path $root 'csharp\WkAccess\A11y'
    [System.IO.Directory]::CreateDirectory($a11yDir) | Out-Null
    Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\A11y\FailureLog.cs') `
        -Destination (Join-Path $a11yDir 'FailureLog.cs') -Force
    [void]$script:createdRoots.Add($root)
    return [pscustomobject]@{
        Root = $root
        Tool = $tool
        Dll = (Join-Path $tool 'bin\Release\net8.0\TeleportCheck.dll')
        Project = (Join-Path $tool 'TeleportCheck.csproj')
        Source = (Join-Path $sourceDir 'TeleportHelper.cs')
    }
}

function Remove-TempRoots {
    $tempBase = [System.IO.Path]::GetFullPath($env:TEMP)
    foreach ($root in $script:createdRoots) {
        if ([string]::IsNullOrEmpty($root)) { continue }
        $full = [System.IO.Path]::GetFullPath($root)
        if (-not $full.StartsWith($tempBase, [System.StringComparison]::OrdinalIgnoreCase)) { continue }
        if ([IO.Path]::GetDirectoryName($full) -ne $tempBase.TrimEnd('\') -or
            [IO.Path]::GetFileName($full) -notlike 'TeleportCheck-selftest-*') { continue }
        if (Test-Path -LiteralPath $full) {
            Remove-Item -LiteralPath $full -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
}

function Set-CopySource([string]$Path, [string]$Old, [string]$New) {
    $text = (Read-Text $Path) -replace "`r`n", "`n"
    if (([regex]::Matches($text, [regex]::Escape($Old))).Count -ne 1) { return $false }
    Write-Utf8 $Path ($text.Replace($Old, $New)) $false
    return $true
}

function Build-Copy($Copy, [string]$Tag) {
    $buildLog = Join-Path $verifyDir ("fault-" + $Tag + "-build.console.txt")
    if (Test-Path -LiteralPath $Copy.Dll) { Remove-Item -LiteralPath $Copy.Dll -Force }
    $build = Invoke-Dotnet @('build', $Copy.Project, '-c', 'Release', '--nologo', '-v', 'minimal') $buildLog
    $ok = ($build.Code -eq 0) -and (Test-Path -LiteralPath $Copy.Dll)
    Add-ToolCheck ("临时副本构建（" + $Tag + "）") $ok ("退出状态 " + $build.Code + "，日志 fault-" + $Tag + "-build.console.txt")
    return $ok
}

function Invoke-FaultScenario($Copy, [string]$Tag, [string]$Scenario) {
    $rel = "reports\verification\fault-" + $Tag + ".txt"
    $outPath = Join-Path $Copy.Tool $rel
    $runLog = Join-Path $verifyDir ("fault-" + $Tag + ".console.txt")
    $run = Invoke-Dotnet @($Copy.Dll, '--scenario', $Scenario, '--out', $outPath) $runLog
    $text = ''
    if (Test-Path -LiteralPath $outPath) {
        $text = Read-Text $outPath
        Write-Utf8 (Join-Path $verifyDir ("fault-" + $Tag + ".txt")) $text $true
    }
    return [pscustomobject]@{ Run = $run; Report = $text; Scenario = $Scenario }
}

function Write-Summary {
    $toolPass = @($script:toolChecks | Where-Object { $_.Ok }).Count
    $toolFail = @($script:toolChecks | Where-Object { -not $_.Ok }).Count
    $formalPass = @($script:formalChecks | Where-Object { $_.Ok }).Count
    $formalFail = @($script:formalChecks | Where-Object { -not $_.Ok }).Count
    $toolOk = ($toolFail -eq 0 -and $script:toolChecks.Count -gt 0)
    $formalOk = ($formalFail -eq 0 -and $script:formalChecks.Count -gt 0)
    $finalOk = ($toolOk -and $formalOk)
    $scriptExit = if ($finalOk) { 0 } else { 1 }

    $formalCode = 4
    if ($null -ne $script:formal1 -and $null -ne $script:formal2) {
        $formalCode = [Math]::Max([int]$script:formal1.Code, [int]$script:formal2.Code)
    }
    $health = if ($formalCode -eq 0) {
        '全部健康（主程序退出 0）'
    } elseif ($formalCode -eq 2) {
        '仅有已登记已知问题（主程序退出 2）'
    } elseif ($formalCode -eq 3) {
        '存在新增异常（主程序退出 3）'
    } else {
        '工具执行失败（主程序退出 ' + $formalCode + '）'
    }

    $sb = New-Object System.Text.StringBuilder
    [void]$sb.AppendLine('TeleportCheck 验证记录')
    [void]$sb.AppendLine('检查时间：' + (Get-Date).ToString('yyyy-MM-dd HH:mm:ss'))
    [void]$sb.AppendLine('仓库根目录：' + $repoRoot)
    [void]$sb.AppendLine('工具目录：' + $toolDir)
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('工具自身测试结果：')
    foreach ($c in $script:toolChecks) {
        $detailText = if ($c.Detail) { '。' + $c.Detail } else { '' }
        if ($c.Ok) { [void]$sb.AppendLine('通过：' + $c.Name + $detailText) }
        else { [void]$sb.AppendLine('未通过：' + $c.Name + '：' + $c.Detail) }
    }
    $toolState = if ($toolOk) { '通过' } else { '未通过' }
    [void]$sb.AppendLine('工具自身测试状态：' + $toolState + '（通过 ' + $toolPass + ' 项，失败 ' + $toolFail + ' 项，总数 ' + $script:toolChecks.Count + ' 项）')
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('正式检查结果：')
    foreach ($c in $script:formalChecks) {
        $detailText = if ($c.Detail) { '。' + $c.Detail } else { '' }
        if ($c.Ok) { [void]$sb.AppendLine('通过：' + $c.Name + $detailText) }
        else { [void]$sb.AppendLine('未通过：' + $c.Name + '：' + $c.Detail) }
    }
    [void]$sb.AppendLine('正式逻辑健康结果：' + $health)
    $finalState = if ($finalOk) { '通过' } else { '未通过' }
    [void]$sb.AppendLine('最终验收状态：' + $finalState)
    [void]$sb.AppendLine('本脚本自身退出状态：' + $scriptExit)
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('说明：工具自身测试全部通过、两次正式检查都完整执行且退出 0 或 2、结论一致时脚本才退出 0。')
    [void]$sb.AppendLine('临时故障实验只修改系统临时目录中的副本，运行结束后只清理这些临时目录。')

    $text = $sb.ToString()
    Write-Utf8 (Join-Path $verifyDir 'verification-summary.txt') $text $true
    Write-Output $text
    exit $scriptExit
}

foreach ($directory in @($reportsDir, $verifyDir)) {
    if ((Test-Path -LiteralPath $directory) -and
        ((Get-Item -Force -LiteralPath $directory).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "拒绝使用带联接或符号链接的报告目录：$directory"
    }
}
[System.IO.Directory]::CreateDirectory($verifyDir) | Out-Null

try {
    if (Test-Path -LiteralPath $dll) { Remove-Item -LiteralPath $dll -Force }
    $build = Invoke-Dotnet @('build', $project, '-c', 'Release', '--nologo', '-v', 'minimal') (Join-Path $verifyDir '00-build.console.txt')
    $warnings = Get-Count $build.Output '个警告'
    $errors = Get-Count $build.Output '个错误'
    $buildOk = ($build.Code -eq 0) -and (Test-Path -LiteralPath $dll)
    Add-ToolCheck '源码链接编译与构建' ($buildOk -and $warnings -eq 0 -and $errors -eq 0) `
        ("退出状态 " + $build.Code + "，警告 " + $warnings + "，错误 " + $errors + "，日志 00-build.console.txt")
    if (-not $buildOk) {
        Write-Summary
    }

    $logic = Invoke-Dotnet @($dll, '--self-test') (Join-Path $verifyDir 'selftest-logic.console.txt')
    $logicLines = @($logic.Output -split '\r?\n' | Where-Object { $_ -match '^(通过|未通过)：' })
    $logicPass = @($logicLines | Where-Object { $_ -like '通过：*' }).Count
    $logicFail = @($logicLines | Where-Object { $_ -like '未通过：*' }).Count
    foreach ($line in $logicLines) {
        if ($line -like '通过：*') { Add-ToolCheck ('判断逻辑：' + $line.Substring(3)) $true '自测通过' }
        else { Add-ToolCheck '判断逻辑自测失败' $false $line }
    }
    Add-ToolCheck '判断逻辑自测进程退出码为 0' ($logic.Code -eq 0) ("退出状态 " + $logic.Code)
    $count = [regex]::Match($logic.Output, '工具自身检查 (\d+)/(\d+) 通过。')
    Add-ToolCheck '判断逻辑自测计数与逐项结果一致' `
        ($count.Success -and ([int]$count.Groups[1].Value -eq $logicPass) -and ([int]$count.Groups[2].Value -eq $logicPass) -and ($logicPass -gt 0)) `
        ($(if ($count.Success) { "计数行 " + $count.Groups[1].Value + "/" + $count.Groups[2].Value + "；逐行 " + $logicPass } else { '未找到计数行' }))

    $script:formal1 = Invoke-Dotnet @($dll, '--out', (Join-Path $verifyDir 'formal-1.txt')) (Join-Path $verifyDir 'formal-1.console.txt')
    $script:formal2 = Invoke-Dotnet @($dll, '--out', (Join-Path $verifyDir 'formal-2.txt')) (Join-Path $verifyDir 'formal-2.console.txt')
    $p1 = Join-Path $verifyDir 'formal-1.txt'
    $p2 = Join-Path $verifyDir 'formal-2.txt'
    $t1 = if (Test-Path -LiteralPath $p1) { Read-Text $p1 } else { '' }
    $t2 = if (Test-Path -LiteralPath $p2) { Read-Text $p2 } else { '' }
    Add-FormalCheck '正式检查完整运行两次' ((Test-FormalShape $t1 20) -and (Test-FormalShape $t2 20)) ("退出状态 " + $script:formal1.Code + " 与 " + $script:formal2.Code)
    Add-FormalCheck '正式检查第一次退出状态为 0 或 2' (@(0, 2) -contains $script:formal1.Code) ("退出状态 " + $script:formal1.Code)
    Add-FormalCheck '正式检查第二次退出状态为 0 或 2' (@(0, 2) -contains $script:formal2.Code) ("退出状态 " + $script:formal2.Code)
    Add-FormalCheck '第一次二十个验收场景均已完成且通过' ((Test-FormalShape $t1 20) -and (([regex]::Matches($t1, '(?m)^S\d+：通过\s*$')).Count -eq 20)) '场景完成行检查'
    Add-FormalCheck '第二次二十个验收场景均已完成且通过' ((Test-FormalShape $t2 20) -and (([regex]::Matches($t2, '(?m)^S\d+：通过\s*$')).Count -eq 20)) '场景完成行检查'
    Add-FormalCheck '两次正式检查结论一致（忽略时间和动态记录）' ((Normalize-Report $t1) -ceq (Normalize-Report $t2)) '比较场景状态、阈值和问题分类'

    # 故障 1：把“角色为空/位置读不到”重新当成确认到达（等价于旧 landed=true）。
    try {
        $copy = New-MinimalCopy 'missing-as-arrived'
        $old = @'
        if (read.State != PawnReadState.Ok)
        {
            CompleteFailure(s, TeleportResult.Unconfirmed, read.Detail);
            return false;
        }
'@ -replace "`r`n", "`n"
        $new = @'
        if (read.State != PawnReadState.Ok)
        {
            CompleteConfirmed(s, new FVector((float)s.ExpectedX, (float)s.ExpectedY, (float)s.ExpectedZ), new ArrivalCheck());
            return false;
        }
'@ -replace "`r`n", "`n"
        $ok = Set-CopySource $copy.Source $old.TrimEnd("`n") $new.TrimEnd("`n")
        Add-ToolCheck '故障写入：角色为空按到达处理（landed=true 等价）' $ok '写入副本'
        if ($ok -and (Build-Copy $copy 'missing-as-arrived')) {
            $r = Invoke-FaultScenario $copy 'missing-as-arrived' 'S06'
            Add-ToolCheck '反向验证：角色为空不再被判成功' ($r.Run.Code -eq 3 -and $r.Report -match '(?m)^S06：失败\s*$') ("退出状态 " + $r.Run.Code)
        }
    } catch { Add-ToolCheck '故障验证：角色为空按到达处理' $false ('异常：' + $_.Exception.Message) }

    # 故障 2：失败分支仍播“已到达”并清导航（角色为空时的旧行为）。
    try {
        $copy = New-MinimalCopy 'empty-arrival-speech'
        $old = 'Speak(result == TeleportResult.Unconfirmed ? "无法确认位置，导航保留" : "传送失败，导航保留");'
        $new = 'Speak($"已到达{s.Name}");' + "`n" + '            NavMenu.OnTeleportArrived();'
        $ok = Set-CopySource $copy.Source $old $new
        Add-ToolCheck '故障写入：失败时仍播报已到达并清理' $ok '写入副本'
        if ($ok -and (Build-Copy $copy 'empty-arrival-speech')) {
            $r = Invoke-FaultScenario $copy 'empty-arrival-speech' 'S06'
            Add-ToolCheck '反向验证：失败分支不会播报已到达或清理导航' ($r.Run.Code -eq 3 -and $r.Report -match '(?m)^S06：失败\s*$') ("退出状态 " + $r.Run.Code)
        }
    } catch { Add-ToolCheck '故障验证：失败分支仍播报已到达' $false ('异常：' + $_.Exception.Message) }

    # 故障 3：恢复旧的 200 米水平成功阈值。
    try {
        $copy = New-MinimalCopy 'legacy-200m'
        $ok = Set-CopySource $copy.Source 'const double ArriveHorizontalM = 8.0;' 'const double ArriveHorizontalM = 200.0;'
        Add-ToolCheck '故障写入：恢复 200 米水平阈值' $ok '写入副本'
        if ($ok -and (Build-Copy $copy 'legacy-200m')) {
            $r = Invoke-FaultScenario $copy 'legacy-200m' 'S09'
            Add-ToolCheck '反向验证：79 米仍会被判失败' ($r.Run.Code -eq 3 -and $r.Report -match '(?m)^S09：失败\s*$') ("退出状态 " + $r.Run.Code)
        }
    } catch { Add-ToolCheck '故障验证：恢复 200 米水平阈值' $false ('异常：' + $_.Exception.Message) }

    # 故障 4：失败时也无条件调用 OnTeleportArrived。
    try {
        $copy = New-MinimalCopy 'unconditional-cleanup'
        $old = '            A11yLog.Warning($"[传送] 操作#{s.Operation} 结果={result}：{reason}");'
        $new = $old + "`n" + '            NavMenu.OnTeleportArrived();'
        $ok = Set-CopySource $copy.Source $old $new
        Add-ToolCheck '故障写入：失败时无条件清理导航' $ok '写入副本'
        if ($ok -and (Build-Copy $copy 'unconditional-cleanup')) {
            $r = Invoke-FaultScenario $copy 'unconditional-cleanup' 'S05'
            Add-ToolCheck '反向验证：失败分支不会调用 OnTeleportArrived' ($r.Run.Code -eq 3 -and $r.Report -match '(?m)^S05：失败\s*$') ("退出状态 " + $r.Run.Code)
        }
    } catch { Add-ToolCheck '故障验证：失败时无条件清理导航' $false ('异常：' + $_.Exception.Message) }

    # 故障 5：去掉操作编号检查，旧任务可在新传送启动后继续执行。
    try {
        $copy = New-MinimalCopy 'no-operation-check'
        $old = @'
    static bool IsCurrent(long operation)
        => _alive && System.Threading.Volatile.Read(ref _operation) == operation;
'@ -replace "`r`n", "`n"
        $new = @'
    static bool IsCurrent(long operation)
        => true;
'@ -replace "`r`n", "`n"
        $ok = Set-CopySource $copy.Source $old.TrimEnd("`n") $new.TrimEnd("`n")
        Add-ToolCheck '故障写入：去掉操作编号检查' $ok '写入副本'
        if ($ok -and (Build-Copy $copy 'no-operation-check')) {
            $r = Invoke-FaultScenario $copy 'no-operation-check' 'S14'
            Add-ToolCheck '反向验证：热重载后旧任务不能继续' ($r.Run.Code -eq 3 -and $r.Report -match '(?m)^S14：失败\s*$') ("退出状态 " + $r.Run.Code)
        }
    } catch { Add-ToolCheck '故障验证：去掉操作编号检查' $false ('异常：' + $_.Exception.Message) }

    Write-Summary
}
finally {
    Remove-TempRoots
}
