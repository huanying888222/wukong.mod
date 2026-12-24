$ErrorActionPreference = 'Stop'

$script:toolChecks = New-Object System.Collections.ArrayList
$script:formalChecks = New-Object System.Collections.ArrayList
$script:blockedChecks = New-Object System.Collections.ArrayList
$script:createdRoots = New-Object System.Collections.ArrayList

$toolDir = Split-Path -Parent $PSScriptRoot
$repoRoot = (Resolve-Path (Join-Path $toolDir '..\..')).Path
$project = Join-Path $toolDir 'SpeechCheck.csproj'
$dll = Join-Path $toolDir 'bin\Release\net8.0\SpeechCheck.dll'
$reportsDir = Join-Path $toolDir 'reports'
$verifyDir = Join-Path $reportsDir 'verification'

function Write-Utf8([string]$Path, [string]$Text, [bool]$Bom = $false) {
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) {
        [System.IO.Directory]::CreateDirectory($dir) | Out-Null
    }
    # 只替换本次指定的文件名，避免原地截断硬链接指向的文件。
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

# 故障副本会继承当前源码已有的行为。基准异常时仍执行实验，但不能断言每个失败都是工具错误。
function Add-InjectionCheck([string]$Name, [bool]$Ok, [string]$Detail) {
    if (-not $Ok -and -not $baselineAccepted) {
        [void]$script:blockedChecks.Add($Name + '。' + $Detail)
    } else {
        Add-ToolCheck $Name $Ok $Detail
    }
}

function Add-FormalCheck([string]$Name, [bool]$Ok, [string]$Detail) {
    [void]$script:formalChecks.Add([pscustomobject]@{ Name = $Name; Ok = $Ok; Detail = $Detail })
}

function Test-FormalAccepted([int]$Code) {
    return ($Code -eq 0 -or $Code -eq 2)
}

function Normalize-Report([string]$Text) {
    $lines = $Text -split '\r?\n'
    # 比较结论、逐句原文、通道、数量、实际顺序和失败明细。原始事件另存，线程调度会改变事件号。
    $kept = @($lines | Where-Object { $_ -notmatch '^(检查时间：|原始事件（|  #\d+ 类型=)' } |
        ForEach-Object { $_ -replace '序号=\d+', '序号=*' })
    return ($kept -join "`n")
}

function Test-ScenarioLines([string]$Text) {
    $t = $Text -replace "`r`n", "`n"
    $ids = @('N01', 'N02', 'N03', 'I01', 'F01', 'F02', 'R01', 'R02')
    foreach ($id in $ids) {
        if ($t -notmatch ("(?m)^" + $id + "：(通过|已知问题|新增异常)\r?$")) { return $false }
    }
    return $true
}

function Test-FormalConclusion([int]$Code, [string]$Text) {
    $t = $Text -replace "`r`n", "`n"
    if ($t -notmatch ("(?m)^退出码：" + $Code + "（")) { return $false }
    if ($Code -eq 4) { return $t -match '工具无法完成验证' }
    if ($Code -eq 3) { return $t -match '(?m)^新增问题：[1-9]\d* 项$' }
    if ($Code -eq 2) {
        return ($t -match '(?m)^F01：已知问题\r?$') `
            -and ($t -match '已知问题（已复现）：\n\s*PS-DIRECT-CURRENT-LOST') `
            -and ($t -match '新增问题：\n\s*无')
    }
    if ($Code -eq 0) {
        return ($t -notmatch '(?m)：已知问题\r?$') `
            -and ($t -notmatch '(?m)：新增异常\r?$') `
            -and ($t -match '新增问题：\n\s*无')
    }
    return $false
}

function New-MinimalCopy([string]$Name) {
    $root = Join-Path $env:TEMP ("SpeechCheck-selftest-" + $Name + "-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
    $tool = Join-Path $root 'tools\SpeechCheck'
    $sourceDir = Join-Path $root 'csharp\WkAccess\A11y'
    [System.IO.Directory]::CreateDirectory($tool) | Out-Null
    [System.IO.Directory]::CreateDirectory($sourceDir) | Out-Null
    Get-ChildItem -LiteralPath $toolDir -File -Force | Where-Object {
        $_.Extension -in @('.cs', '.csproj') -or $_.Name -in @('Generate-SourceInfo.ps1', 'known-issues.json', 'run.bat')
    } | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $tool -Force
    }
    Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\A11y\PassiveSpeech.cs') -Destination $sourceDir -Force
    [void]$script:createdRoots.Add($root)
    return [pscustomobject]@{
        Root = $root
        Tool = $tool
        Source = (Join-Path $sourceDir 'PassiveSpeech.cs')
        Dll = (Join-Path $tool 'bin\Release\net8.0\SpeechCheck.dll')
    }
}

function Build-Copy($Copy, [string]$Tag) {
    $log = Join-Path $verifyDir ("fault-" + $Tag + "-build.console.txt")
    if (Test-Path -LiteralPath $Copy.Dll) { Remove-Item -LiteralPath $Copy.Dll -Force }
    $build = Invoke-Dotnet @('build', (Join-Path $Copy.Tool 'SpeechCheck.csproj'), '-c', 'Release', '--nologo', '-v', 'minimal') $log
    $ok = ($build.Code -eq 0) -and (Test-Path -LiteralPath $Copy.Dll)
    Add-ToolCheck ("临时副本构建（" + $Tag + "）") $ok ("退出状态 " + $build.Code + "，日志 fault-" + $Tag + "-build.console.txt")
    return $ok
}

function Invoke-CopyTool($Copy, [string]$Tag) {
    $out = Join-Path $Copy.Tool ("reports\verification\" + $Tag + ".txt")
    $events = Join-Path $Copy.Tool ("reports\verification\" + $Tag + "-events")
    $log = Join-Path $verifyDir ("fault-" + $Tag + "-run.console.txt")
    $r = Invoke-Dotnet @($Copy.Dll, '--out', $out, '--events-dir', $events) $log
    $text = ""
    if (Test-Path -LiteralPath $out) {
        $text = Read-Text $out
        Write-Utf8 (Join-Path $verifyDir ("fault-" + $Tag + ".txt")) $text $true
    }
    return [pscustomobject]@{ Code = $r.Code; Text = $text }
}

function Remove-TempRoots {
    $tempBase = [System.IO.Path]::GetFullPath($env:TEMP)
    foreach ($root in $script:createdRoots) {
        if ([string]::IsNullOrEmpty($root)) { continue }
        $full = [System.IO.Path]::GetFullPath($root)
        if (-not $full.StartsWith($tempBase, [System.StringComparison]::OrdinalIgnoreCase)) { continue }
        if ([IO.Path]::GetDirectoryName($full) -ne $tempBase.TrimEnd('\') -or
            [IO.Path]::GetFileName($full) -notlike 'SpeechCheck-selftest-*') { continue }
        if (Test-Path -LiteralPath $full) {
            Remove-Item -LiteralPath $full -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
}

function Write-Summary {
    $toolPass = @($script:toolChecks | Where-Object { $_.Ok }).Count
    $toolFail = @($script:toolChecks | Where-Object { -not $_.Ok }).Count
    $formalPass = @($script:formalChecks | Where-Object { $_.Ok }).Count
    $formalFail = @($script:formalChecks | Where-Object { -not $_.Ok }).Count
    $toolOk = ($toolFail -eq 0 -and $script:toolChecks.Count -gt 0 -and $script:blockedChecks.Count -eq 0)
    $formalOk = ($formalFail -eq 0 -and $script:formalChecks.Count -gt 0)
    $finalOk = ($toolOk -and $formalOk)
    $scriptExit = if ($finalOk) { 0 } else { 1 }

    $formalCode = 4
    if ($null -ne $script:formal1 -and $null -ne $script:formal2) {
        $formalCode = [Math]::Max([int]$script:formal1.Code, [int]$script:formal2.Code)
    }
    if ($formalCode -eq 0) {
        $health = '全部健康（主程序退出 0）'
    } elseif ($formalCode -eq 2) {
        $health = '存在已登记已知问题（F01 当前句漏送，PS-DIRECT-CURRENT-LOST），主程序退出 2'
    } elseif ($formalCode -eq 3) {
        $health = '存在新增异常（主程序退出 3）'
    } else {
        $health = ('工具执行失败（主程序退出 ' + $formalCode + '）')
    }

    $sb = New-Object System.Text.StringBuilder
    [void]$sb.AppendLine('SpeechCheck 验证记录')
    [void]$sb.AppendLine('检查时间：' + (Get-Date).ToString('yyyy-MM-dd HH:mm:ss'))
    [void]$sb.AppendLine('仓库根目录：' + $repoRoot)
    [void]$sb.AppendLine('工具目录：' + $toolDir)
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('工具自身测试结果：')
    foreach ($c in $script:toolChecks) {
        $detailText = ''
        if ($c.Detail) { $detailText = '。' + $c.Detail }
        if ($c.Ok) { [void]$sb.AppendLine('通过：' + $c.Name + $detailText) }
        else { [void]$sb.AppendLine('未通过：' + $c.Name + '：' + $c.Detail) }
    }
    $toolState = '未通过'
    if ($script:blockedChecks.Count -gt 0) {
        [void]$sb.AppendLine('正式检查已有异常，以下副本实验受基准影响，单独列出，不计入通过或失败。')
        foreach ($blocked in $script:blockedChecks) { [void]$sb.AppendLine('无法独立判定：' + $blocked) }
        if ($toolFail -eq 0) { $toolState = '未完成' }
    }
    if ($toolOk) { $toolState = '通过' }
    [void]$sb.AppendLine('工具自身测试状态：' + $toolState + '（通过 ' + $toolPass + ' 项，失败 ' + $toolFail + ' 项，总数 ' + $script:toolChecks.Count + ' 项）')
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('正式检查结果：')
    foreach ($c in $script:formalChecks) {
        $detailText = ''
        if ($c.Detail) { $detailText = '。' + $c.Detail }
        if ($c.Ok) { [void]$sb.AppendLine('通过：' + $c.Name + $detailText) }
        else { [void]$sb.AppendLine('未通过：' + $c.Name + '：' + $c.Detail) }
    }
    [void]$sb.AppendLine('正式逻辑健康结果：' + $health)
    $finalState = '未通过'
    if ($finalOk) { $finalState = '通过' }
    [void]$sb.AppendLine('最终验收状态：' + $finalState)
    [void]$sb.AppendLine('本脚本自身退出状态：' + $scriptExit)
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('说明：工具自身测试全部通过、八个验收点都完整执行且正式检查退出 0 或 2 时脚本才退出 0；')
    [void]$sb.AppendLine('正式检查返回 3 或 4 时脚本必须非零。当前正式逻辑存在 F01 已登记漏播时，退出 2 属于可接受的已知问题状态。')
    [void]$sb.AppendLine('临时故障实验只修改本次创建的临时副本，运行结束后仅清理这些临时目录。')

    $text = $sb.ToString()
    Write-Utf8 (Join-Path $verifyDir 'verification-summary.txt') $text $true
    Write-Output $text
    exit $scriptExit
}

$script:formal1 = $null
$script:formal2 = $null

# 不清空旧目录，尤其不能沿目录联接删除别处的文件。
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
    $buildOk = ($build.Code -eq 0) -and (Test-Path -LiteralPath $dll)
    Add-ToolCheck '源码链接编译与构建' $buildOk ("退出状态 " + $build.Code + "，构建日志 00-build.console.txt")
    if (-not $buildOk) {
        Add-ToolCheck '构建失败后不运行旧程序' $true '已停止执行，未启动旧 DLL'
        Write-Summary
    }

    $logic = Invoke-Dotnet @($dll, '--self-test') (Join-Path $verifyDir 'selftest-logic.console.txt')
    $logicLines = @($logic.Output -split '\r?\n' | Where-Object { $_ -match '^(通过|未通过)：' })
    $logicPass = @($logicLines | Where-Object { $_ -like '通过：*' }).Count
    $logicFail = @($logicLines | Where-Object { $_ -like '未通过：*' }).Count
    foreach ($line in $logicLines) {
        if ($line -like '通过：*') {
            $body = $line.Substring(3)
            $marker = '。实测：'
            $pos = $body.IndexOf($marker)
            if ($pos -ge 0) {
                $name = $body.Substring(0, $pos)
                $actual = $body.Substring($pos + $marker.Length)
            } else {
                $name = $body
                $actual = '自测通过'
            }
            Add-ToolCheck ('判断逻辑：' + $name) $true $actual
        } else {
            Add-ToolCheck '判断逻辑自测失败' $false $line
        }
    }
    Add-ToolCheck '判断逻辑自测进程退出码为 0' ($logic.Code -eq 0) ("退出状态 " + $logic.Code)
    $countLine = [regex]::Match($logic.Output, '(?m)^自测通过 (\d+) 项，失败 (\d+) 项。')
    if ($countLine.Success) {
        Add-ToolCheck '判断逻辑自测计数与逐项结果一致' `
            (($logicPass -gt 0) -and ([int]$countLine.Groups[1].Value -eq $logicPass) -and ([int]$countLine.Groups[2].Value -eq $logicFail)) `
            ("计数行 通过 " + $countLine.Groups[1].Value + "，失败 " + $countLine.Groups[2].Value + "；逐行 通过 " + $logicPass + "，失败 " + $logicFail)
    } else {
        Add-ToolCheck '判断逻辑自测计数与逐项结果一致' $false '未找到“自测通过 N 项，失败 M 项。”计数行'
    }

    Add-ToolCheck '自测脚本接受正式逻辑退出 0 或 2' ((Test-FormalAccepted 0) -and (Test-FormalAccepted 2)) '接受 0 与 2'
    Add-ToolCheck '自测脚本不接受正式逻辑退出 3 或 4' ((-not (Test-FormalAccepted 3)) -and (-not (Test-FormalAccepted 4))) '不接受 3 与 4'

    $baselineAccepted = $false
    $baselineKnown = $false
    $formalRunError = ''
    try {
        $script:formal1 = Invoke-Dotnet @($dll, '--out', (Join-Path $verifyDir 'formal-1.txt'), '--events-dir', (Join-Path $verifyDir 'run1-events')) (Join-Path $verifyDir 'formal-1.console.txt')
        $script:formal2 = Invoke-Dotnet @($dll, '--out', (Join-Path $verifyDir 'formal-2.txt'), '--events-dir', (Join-Path $verifyDir 'run2-events')) (Join-Path $verifyDir 'formal-2.console.txt')
    } catch {
        $formalRunError = $_.Exception.Message
    }

    if ($null -eq $script:formal1 -or $null -eq $script:formal2) {
        Add-FormalCheck '正式检查完整运行两次' $false ("异常：" + $formalRunError)
        Add-FormalCheck '正式检查第一次退出状态为 0 或 2' $false '未运行'
        Add-FormalCheck '正式检查第二次退出状态为 0 或 2' $false '未运行'
        Add-FormalCheck '第一次八个验收点均已完成' $false '未运行'
        Add-FormalCheck '第二次八个验收点均已完成' $false '未运行'
        Add-FormalCheck '正式检查结论与退出码一致' $false '未运行'
        Add-FormalCheck '两次正式检查结论一致（忽略检查时间）' $false '未运行'
        Add-FormalCheck '正式报告包含结论摘要与全部场景明细章节' $false '未运行'
    } else {
        $t1 = ''
        $t2 = ''
        $p1 = Join-Path $verifyDir 'formal-1.txt'
        $p2 = Join-Path $verifyDir 'formal-2.txt'
        if (Test-Path -LiteralPath $p1) { $t1 = Read-Text $p1 }
        if (Test-Path -LiteralPath $p2) { $t2 = Read-Text $p2 }

        $baselineAccepted = (Test-FormalAccepted $script:formal1.Code) -and (Test-FormalAccepted $script:formal2.Code)
        $baselineKnown = $t1 -match '已知问题（已复现）：\r?\n\s*PS-DIRECT-CURRENT-LOST'
        Add-FormalCheck '正式检查完整运行两次' ((Test-ScenarioLines $t1) -and (Test-ScenarioLines $t2)) ("退出状态 " + $script:formal1.Code + " 与 " + $script:formal2.Code)
        Add-FormalCheck '正式检查第一次退出状态为 0 或 2' (Test-FormalAccepted $script:formal1.Code) ("退出状态 " + $script:formal1.Code)
        Add-FormalCheck '正式检查第二次退出状态为 0 或 2' (Test-FormalAccepted $script:formal2.Code) ("退出状态 " + $script:formal2.Code)
        Add-FormalCheck '第一次八个验收点均已完成' (Test-ScenarioLines $t1) ('场景完成行检查，报告长度 ' + $t1.Length)
        Add-FormalCheck '第二次八个验收点均已完成' (Test-ScenarioLines $t2) ('场景完成行检查，报告长度 ' + $t2.Length)
        Add-FormalCheck '正式检查结论与退出码一致' ((Test-FormalConclusion $script:formal1.Code $t1) -and (Test-FormalConclusion $script:formal2.Code $t2)) ('退出码 ' + $script:formal1.Code + ' 与 ' + $script:formal2.Code)
        Add-FormalCheck '两次正式检查结论一致（忽略检查时间）' ((Normalize-Report $t1) -ceq (Normalize-Report $t2)) '比较行为明细，忽略事件编号和原始线程交错'
        $sectionsOk = ($t1 -match '场景结果：') -and ($t1 -match '已知问题（已复现）：') `
            -and ($t1 -match '新增问题：') -and ($t1 -match '未执行项：') `
            -and ($t1 -match '退出码：') -and ($t1 -match '各场景明细：') `
            -and ($t1 -match '真实源码与替身的边界：')
        Add-FormalCheck '正式报告包含结论摘要与全部场景明细章节' $sectionsOk '章节关键字检查'
    }

    try {
        $copy = New-MinimalCopy 'reverse-degrade'
        $src = Read-Text $copy.Source
        $key = 'var text = string.Join("。", leftover);'
        $count = ([regex]::Matches($src, [regex]::Escape($key))).Count
        Add-ToolCheck '反转降级输出故障注入唯一定位' ($count -eq 1) ("定位次数 " + $count)
        if ($count -eq 1) {
            $new = $src.Replace($key, 'leftover.Reverse(); ' + $key)
            Write-Utf8 $copy.Source $new $false
            $hit = ([regex]::Matches($new, [regex]::Escape('leftover.Reverse(); var text = string.Join("。", leftover);'))).Count
            Add-ToolCheck '反转降级输出故障注入已写入' ($hit -eq 1) ("命中次数 " + $hit)
            if (Build-Copy $copy 'reverse-degrade') {
                $run = Invoke-CopyTool $copy 'reverse-degrade'
                $ok = ($run.Code -eq 3) `
                    -and ($run.Text -match '(?m)^F01：新增异常\r?$') `
                    -and ($run.Text -match '乱序：\r?\n\s*实际顺序：') `
                    -and (($run.Text -match '已知问题（已复现）：\r?\n\s*PS-DIRECT-CURRENT-LOST') -eq $baselineKnown)
                Add-InjectionCheck '反转剩余队列输出时检出 C/D 乱序且退出 3' $ok `
                    ("退出状态 " + $run.Code + "，F01状态新增异常=" + ($run.Text -match '(?m)^F01：新增异常\r?$') + "，基准已知B=" + $baselineKnown + "，逆序后已知B=" + ($run.Text -match '已知问题（已复现）：\r?\n\s*PS-DIRECT-CURRENT-LOST'))
            } else {
                Add-ToolCheck '反转剩余队列输出时检出 C/D 乱序且退出 3' $false '临时构建失败，不能算检出行为错误'
            }
        } else {
            Add-ToolCheck '反转剩余队列输出时检出 C/D 乱序且退出 3' $false '故障注入位置无法唯一定位'
        }
    } catch {
        Add-ToolCheck '反转剩余队列输出时检出 C/D 乱序且退出 3' $false ('异常：' + $_.Exception.Message)
    }

    try {
        $copy = New-MinimalCopy 'interrupt-replay'
        $src = Read-Text $copy.Source
        $anchor = '被动播报被{why}掐断'
        $anchorCount = ([regex]::Matches($src, [regex]::Escape($anchor))).Count
        $idx = $src.IndexOf($anchor)
        $breakIdx = -1
        if ($idx -ge 0) { $breakIdx = $src.IndexOf('break;', $idx) }
        $nl = if ($src.Contains("`r`n")) { "`r`n" } else { "`n" }
        Add-ToolCheck '打断补播故障注入唯一定位' ($anchorCount -eq 1 -and $breakIdx -ge 0) `
            ("锚点次数 " + $anchorCount + "，break位置 " + $breakIdx)
        if ($anchorCount -eq 1 -and $breakIdx -ge 0) {
            $insert = 'SpeakViaTolk(session, text);' + $nl + '                    '
            $new = $src.Substring(0, $breakIdx) + $insert + $src.Substring($breakIdx)
            $hit = ([regex]::Matches($new, [regex]::Escape('SpeakViaTolk(session, text);' + $nl + '                    break;'))).Count
            Add-ToolCheck '打断补播故障注入已写入' ($hit -eq 1) ("命中次数 " + $hit)
            Write-Utf8 $copy.Source $new $false
            if (Build-Copy $copy 'interrupt-replay') {
                $run = Invoke-CopyTool $copy 'interrupt-replay'
                $ok = ($run.Code -eq 3) `
                    -and ($run.Text -match '(?m)^I01：新增异常\r?$') `
                    -and ($run.Text -match 'Replay')
                Add-InjectionCheck '被打断的当前句被额外补播时 I01 失败且退出 3' $ok `
                    ("退出状态 " + $run.Code + "，I01状态新增异常=" + ($run.Text -match '(?m)^I01：新增异常\r?$') + "，含Replay=" + ($run.Text -match 'Replay'))
            } else {
                Add-ToolCheck '被打断的当前句被额外补播时 I01 失败且退出 3' $false '临时构建失败，不能算检出行为错误'
            }
        } else {
            Add-ToolCheck '被打断的当前句被额外补播时 I01 失败且退出 3' $false '故障注入位置无法唯一定位'
        }
    } catch {
        Add-ToolCheck '被打断的当前句被额外补播时 I01 失败且退出 3' $false ('异常：' + $_.Exception.Message)
    }

    # 走真实父子进程。只测 Checker 的人工事件无法发现等待正确答案导致超时的问题。
    try {
        $copy = New-MinimalCopy 'delivery'
        $src = Read-Text $copy.Source
        $anchor = 'bool nvda = A11yTolk.IsNvdaReader();'
        if ([regex]::Matches($src, [regex]::Escape($anchor)).Count -ne 1) { throw '无法唯一定位 Announce' }
        $inject = @"
        string scenario = Sim.Recorder!.CurrentScenario;
        if (scenario == "N03" && _inFlightText == text) return;
        if (scenario == "F01" && Sim.Messages.Any(m => m.Text == text && m.Role.StartsWith("Queued"))) return;
        if (scenario == "R01")
        {
            NvdaDirect.SpeakWithEndMark(text, out _, out _, out _);
            return;
        }
"@
        Write-Utf8 $copy.Source ($src.Replace($anchor, $inject + [Environment]::NewLine + $anchor))
        if (Build-Copy $copy 'delivery') {
            $run = Invoke-CopyTool $copy 'delivery'
            $complete = $run.Code -eq 3 -and (Test-ScenarioLines $run.Text)
            $knownNow = $run.Text -match '已知问题（已复现）：\r?\n\s*PS-DIRECT-CURRENT-LOST'
            $detail = "退出状态 " + $run.Code + "，已知B=" + $knownNow
            Add-InjectionCheck 'N03 少一次重复文本时能列出缺失' ($complete -and
                $run.Text -match 'N03 \[新增\] Missing .*预期 2 次，实际 1 次') $detail
            Add-InjectionCheck 'F01 两条排队消息全部丢失仍逐句核对' ($complete -and
                $run.Text -match 'F01 \[新增\] Missing 角色=Queued1' -and
                $run.Text -match 'F01 \[新增\] Missing 角色=Queued2' -and $baselineKnown -eq $knownNow) $detail
            Add-InjectionCheck 'R01 改走直连时报告错误通道且保留 F01 结论' ($complete -and
                $run.Text -match 'R01 \[新增\] WrongChannel' -and $baselineKnown -eq $knownNow) $detail
        }
    } catch {
        Add-ToolCheck '缺句与错误通道实测' $false $_.Exception.Message
    }

    try {
        $copy = New-MinimalCopy 'callback'
        $src = Read-Text $copy.Source
        # 2026-12-21：被动播报回调增加了卸载有效性检查，锚点随之改为实际回调行。
        $anchor = 'if (session.Alive) A11yTolk.Speak(text, interrupt: true);'
        if ([regex]::Matches($src, [regex]::Escape($anchor)).Count -ne 1) { throw '无法唯一定位 Tolk 回调' }
        $replacement = 'if (session.Alive) { A11yTolk.Speak(text, interrupt: true); throw new Exception("callback-test"); }'
        Write-Utf8 $copy.Source ($src.Replace($anchor, $replacement))
        if (Build-Copy $copy 'callback') {
            $run = Invoke-CopyTool $copy 'callback'
            Add-InjectionCheck '回调抛异常不能判健康' ($run.Code -eq 4 -and
                $run.Text -match '游戏线程回调异常.*callback-test' -and
                $run.Text -match '场景未完成，无法判断') ("退出状态 " + $run.Code)
        }
    } catch {
        Add-ToolCheck '回调异常实测' $false $_.Exception.Message
    }

    try {
        $copy = New-MinimalCopy 'missing-source'
        if (Build-Copy $copy 'missing-source') {
            $oldLog = Join-Path $verifyDir 'fault-missing-source-before.console.txt'
            $old = Invoke-Dotnet @($copy.Dll) $oldLog
            $oldReport = Join-Path $copy.Tool 'reports\语音检查报告.txt'
            $oldHash = ''
            if (Test-Path -LiteralPath $oldReport) {
                $oldHash = (Get-FileHash -LiteralPath $oldReport -Algorithm SHA256).Hash
            }
            Add-InjectionCheck '缺少源码之前的临时副本能生成旧报告' ($old.Code -in @(0, 2, 3) -and $oldHash -ne '') `
                ("退出状态 " + $old.Code + "，旧报告存在=" + ($oldHash -ne ''))

            $outside = Join-Path $copy.Root 'outside'
            [void][IO.Directory]::CreateDirectory($outside)
            $sample = Join-Path $outside 'sample.txt'
            Write-Utf8 $sample 'keep'
            $hard = Join-Path $copy.Tool 'reports\hard.txt'
            $junction = Join-Path $copy.Tool 'reports\alias'
            [void](New-Item -ItemType HardLink -Path $hard -Target $sample)
            $r = Invoke-Dotnet @($copy.Dll, '--out', $hard) (Join-Path $verifyDir 'fault-hardlink.console.txt')
            Add-ToolCheck '拒绝通过硬链接覆盖外部文件' ($r.Code -eq 4 -and (Read-Text $sample) -eq 'keep') ("退出状态 " + $r.Code)
            [void](New-Item -ItemType Junction -Path $junction -Target $outside)
            try {
                $r = Invoke-Dotnet @($copy.Dll, '--events-dir', $junction) (Join-Path $verifyDir 'fault-junction.console.txt')
                Add-ToolCheck '拒绝通过目录联接写入外部事件' ($r.Code -eq 4 -and
                    @(Get-ChildItem -LiteralPath $outside).Count -eq 1) ("退出状态 " + $r.Code)
            } finally { [IO.Directory]::Delete($junction) }

            Remove-Item -LiteralPath $copy.Source -Force
            $bat = Join-Path $copy.Tool 'run.bat'
            $oldEap = $ErrorActionPreference
            $ErrorActionPreference = 'Continue'
            $batOutput = & cmd.exe /c "`"$bat`"" 2>&1 | Out-String
            $batCode = $LASTEXITCODE
            $ErrorActionPreference = $oldEap
            Write-Utf8 (Join-Path $verifyDir 'fault-missing-source-run.console.txt') $batOutput $false
            $newHash = ''
            if (Test-Path -LiteralPath $oldReport) {
                $newHash = (Get-FileHash -LiteralPath $oldReport -Algorithm SHA256).Hash
            }
            $dllExists = Test-Path -LiteralPath $copy.Dll
            $ok = ($batCode -eq 4) -and (-not $dllExists) -and ($newHash -eq $oldHash) -and ($oldHash -ne '')
            Add-ToolCheck '缺少 PassiveSpeech.cs 时构建失败且不运行旧程序' $ok `
                ("run.bat 退出 " + $batCode + "，旧DLL存在=" + $dllExists + "，旧报告哈希未变=" + ($newHash -eq $oldHash))
        } else {
            Add-ToolCheck '缺少 PassiveSpeech.cs 时构建失败且不运行旧程序' $false '临时构建前置失败，无法验证'
        }
    } catch {
        Add-ToolCheck '缺少 PassiveSpeech.cs 时构建失败且不运行旧程序' $false ('异常：' + $_.Exception.Message)
    }

    try {
        $copy = New-MinimalCopy 'stale-source'
        if (Build-Copy $copy 'stale-source') {
            $src = Read-Text $copy.Source
            Write-Utf8 $copy.Source ($src + "`r`n// selftest stale source marker`r`n") $false
            $run = Invoke-CopyTool $copy 'stale-source'
            $ok = ($run.Code -eq 4) -and ($run.Text -match '不一致') -and ($run.Text -match '拒绝运行')
            Add-ToolCheck '正式源码变化后旧构建被拒绝运行' $ok `
                ("退出状态 " + $run.Code + "，报告含不一致=" + ($run.Text -match '不一致') + "，含拒绝运行=" + ($run.Text -match '拒绝运行'))
        } else {
            Add-ToolCheck '正式源码变化后旧构建被拒绝运行' $false '临时构建前置失败，无法验证'
        }
    } catch {
        Add-ToolCheck '正式源码变化后旧构建被拒绝运行' $false ('异常：' + $_.Exception.Message)
    }
} finally {
    Remove-TempRoots
}

Write-Summary
