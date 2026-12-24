#requires -Version 5.1
# OfflineCheck 的汇总判断逻辑。
# 本文件只读取工具已经写出的自测汇总和四份正式报告，不读取四套工具的控制台日志，
# 也不自行重做路线匹配、语音送达、补丁所有权、回调时序或传送结果判断。

$script:FormalStatusDescriptions = @{
    0 = '通过'
    2 = '仅有已知问题或警告'
    3 = '发现新增异常'
    4 = '未能完成可信检查'
}

function Read-TextFileSafe {
    param([string]$Path)

    if ([string]::IsNullOrWhiteSpace($Path)) {
        return [pscustomobject]@{ Ok = $false; Text = ''; Error = '路径为空' }
    }
    try {
        if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
            return [pscustomobject]@{ Ok = $false; Text = ''; Error = '文件不存在' }
        }
        $text = [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
        $text = (($text -replace "`r`n", "`n") -replace "`r", "`n")
        return [pscustomobject]@{ Ok = $true; Text = $text; Error = '' }
    }
    catch {
        return [pscustomobject]@{ Ok = $false; Text = ''; Error = $_.Exception.Message }
    }
}

function Find-LineIndexExact {
    param([string[]]$Lines, [string]$Value)

    for ($i = 0; $i -lt $Lines.Count; $i++) {
        if ($Lines[$i].Trim() -ceq $Value) { return $i }
    }
    return -1
}

function Find-LineIndexPrefix {
    param([string[]]$Lines, [string]$Prefix, [int]$StartAt = 0)

    if ($StartAt -lt 0) { $StartAt = 0 }
    for ($i = $StartAt; $i -lt $Lines.Count; $i++) {
        if ($Lines[$i].TrimStart().StartsWith($Prefix, [System.StringComparison]::Ordinal)) { return $i }
    }
    return -1
}

function Get-LineValue {
    param([string[]]$Lines, [string]$Prefix)

    foreach ($line in $Lines) {
        $trimmed = $line.TrimStart().TrimStart([char]0xFEFF)
        if ($trimmed.StartsWith($Prefix, [System.StringComparison]::Ordinal)) {
            return $trimmed.Substring($Prefix.Length).Trim()
        }
    }
    return $null
}

function Get-RegexValue {
    param([string]$Text, [string]$Pattern, [int]$Group = 1)

    $m = [regex]::Match($Text, $Pattern)
    if ($m.Success -and $m.Groups.Count -gt $Group) { return $m.Groups[$Group].Value }
    return $null
}

function Get-SectionLines {
    param([string[]]$Lines, [string]$Heading)

    $start = Find-LineIndexExact $Lines $Heading
    if ($start -lt 0) { return @() }

    $result = New-Object System.Collections.ArrayList
    for ($i = $start + 1; $i -lt $Lines.Count; $i++) {
        if ($Lines[$i] -match '^[一二三四五六七八九]、') { break }
        [void]$result.Add($Lines[$i])
    }
    return @($result.ToArray())
}

function Get-BlockLines {
    param([string[]]$Lines, [string]$Heading)

    $start = Find-LineIndexExact $Lines $Heading
    if ($start -lt 0) { return @() }

    $result = New-Object System.Collections.ArrayList
    for ($i = $start + 1; $i -lt $Lines.Count; $i++) {
        if ($Lines[$i].Trim() -eq '') { break }
        [void]$result.Add($Lines[$i])
    }
    return @($result.ToArray())
}

# 关键字段只能出现一次。否则取第一条会掩盖后面的冲突。
function Test-ReportFields {
    param($Lines, $Prefixes, $Problems)
    foreach ($prefix in $Prefixes) {
        $count = 0
        foreach ($line in $Lines) {
            if ($line.TrimStart().StartsWith($prefix, [StringComparison]::Ordinal)) { $count++ }
        }
        if ($count -ne 1) { [void]$Problems.Add("字段「$prefix」应出现一次，实际 $count 次。") }
    }
}

function New-RouteReportResult {
    return [pscustomobject]@{
        Kind = 'RouteCheck'
        Path = ''
        ReadOk = $false
        Title = ''
        TitleOk = $false
        IdentityOk = $false
        ExitCode = -1
        ExitCodeKnown = $false
        UnexpectedExitCode = $false
        Complete = $false
        DataFile = ''
        RawCount = $null
        LoadedCount = $null
        UnloadedCount = $null
        FailedCount = $null
        KnownCount = $null
        NewCount = $null
        WarningCount = $null
        ForwardTested = $null
        ForwardSuccess = $null
        ForwardFailure = $null
        ReverseTested = $null
        ReverseSuccess = $null
        ReverseFailure = $null
        OneWayCount = $null
        OneWayForwardSuccess = $null
        OneWayForwardTotal = $null
        OneWayReverseReject = $null
        OneWayReverseTotal = $null
        OneWayLibrarySafe = $null
        OneWayLibraryTotal = $null
        BoundaryTotal = $null
        BoundaryPass = $null
        BoundaryFail = $null
        KnownIssues = @()
        NewIssues = @()
        Problems = @()
    }
}

function Get-RouteFormalReport {
    param([string]$Path)

    $r = New-RouteReportResult
    $r.Path = $Path
    $read = Read-TextFileSafe $Path
    if (-not $read.Ok) {
        $r.Problems = @("正式报告无法读取：$($read.Error)")
        return $r
    }

    $r.ReadOk = $true
    $lines = @($read.Text -split '\r?\n')
    if ($lines.Count -gt 0) {
        $r.Title = $lines[0].TrimStart([char]0xFEFF).Trim()
    }
    $problems = New-Object System.Collections.ArrayList

    if ($r.Title -ceq 'WkAccess 路线自动化检查报告') {
        $r.TitleOk = $true
    }
    else {
        [void]$problems.Add("路线报告标题不正确：$($r.Title)")
    }

    $dataFile = Get-RegexValue $read.Text '(?m)^数据文件位置：([^\r\n]+)$'
    if ($null -ne $dataFile) { $r.DataFile = $dataFile.Trim() }
    else { [void]$problems.Add('路线报告缺少“数据文件位置”。') }

    $statusText = Get-RegexValue $read.Text '(?m)^退出状态：(\d+)（[^\r\n]*）[ \t]*$'
    if ($null -eq $statusText) {
        $statusText = Get-RegexValue $read.Text '(?m)^退出状态：(\d+)[ \t]*$'
    }
    if ($null -ne $statusText) {
        $code = 0
        if ([int]::TryParse($statusText, [ref]$code)) {
            $r.ExitCode = $code
            $r.ExitCodeKnown = $true
        }
    }
    elseif ($read.Text -match '(?m)^结果：工具执行失败[ \t]*$') {
        $r.ExitCode = 4
        $r.ExitCodeKnown = $true
        [void]$problems.Add('路线工具报告自身退出状态 4（工具执行失败）。')
    }
    else {
        [void]$problems.Add('路线报告缺少可识别的退出状态。')
    }

    if ($r.ExitCodeKnown -and $r.ExitCode -eq 4) {
        $r.Problems = @($problems.ToArray())
        return $r
    }
    if ($r.ExitCodeKnown -and @(0, 2, 3) -notcontains $r.ExitCode) {
        $r.UnexpectedExitCode = $true
        [void]$problems.Add("路线报告退出状态 $($r.ExitCode) 无法识别。")
        $r.Problems = @($problems.ToArray())
        return $r
    }
    if (-not $r.ExitCodeKnown) {
        $r.Problems = @($problems.ToArray())
        return $r
    }

    Test-ReportFields $lines @('退出状态：','数据文件位置：','失败项目数量：','警告项目数量：','退出状态说明：') $problems
    $headings = @(
        '一、基础统计',
        '二、数据合法性检查',
        '三、正向端点匹配',
        '四、反向端点匹配',
        '五、单向路线限制',
        '六、高度差与边界条件',
        '七、未加载路线',
        '八、其他异常与警告',
        '九、检查结论'
    )
    foreach ($heading in $headings) {
        if ((Find-LineIndexExact $lines $heading) -lt 0) {
            [void]$problems.Add("路线报告缺少章节：$heading")
        }
    }

    $raw = Get-RegexValue $read.Text '(?m)^原始路线共(\d+)条。[ \t]*$'
    $loaded = Get-RegexValue $read.Text '(?m)^模组实际加载(\d+)条。[ \t]*$'
    $unloaded = Get-RegexValue $read.Text '(?m)^未加载(\d+)条。[ \t]*$'
    if ($null -ne $raw) { $r.RawCount = [int]$raw } else { [void]$problems.Add('路线报告缺少原始路线总数。') }
    if ($null -ne $loaded) { $r.LoadedCount = [int]$loaded } else { [void]$problems.Add('路线报告缺少实际加载条数。') }
    if ($null -ne $unloaded) { $r.UnloadedCount = [int]$unloaded } else { [void]$problems.Add('路线报告缺少未加载条数。') }

    $failed = Get-RegexValue $read.Text '(?m)^失败项目数量：(\d+)（其中已知异常 (\d+) 项，新增异常 (\d+) 项）[ \t]*$' 1
    $known = Get-RegexValue $read.Text '(?m)^失败项目数量：(\d+)（其中已知异常 (\d+) 项，新增异常 (\d+) 项）[ \t]*$' 2
    $new = Get-RegexValue $read.Text '(?m)^失败项目数量：(\d+)（其中已知异常 (\d+) 项，新增异常 (\d+) 项）[ \t]*$' 3
    $warnings = Get-RegexValue $read.Text '(?m)^警告项目数量：(\d+)[ \t]*$'
    if ($null -ne $failed) { $r.FailedCount = [int]$failed } else { [void]$problems.Add('路线报告缺少失败项目数量。') }
    if ($null -ne $known) { $r.KnownCount = [int]$known } else { [void]$problems.Add('路线报告缺少已知异常数量。') }
    if ($null -ne $new) { $r.NewCount = [int]$new } else { [void]$problems.Add('路线报告缺少新增异常数量。') }
    if ($null -ne $warnings) { $r.WarningCount = [int]$warnings } else { [void]$problems.Add('路线报告缺少警告项目数量。') }

    $knownEntries = New-Object System.Collections.ArrayList
    $newEntries = New-Object System.Collections.ArrayList
    foreach ($line in $lines) {
        # 数据合法性以外的失败没有“（新增异常）”后缀，不能丢掉这些真实回归。
        if ($line -match '^\s+(?:失败：(?:基础统计|边界测试)|(?:正向端点匹配|反向端点匹配|单向路线\S*) 第\d+条：)') {
            $detail = $line.Trim()
            [void]$newEntries.Add([pscustomobject]@{ Index = 0; Name = $detail; Identity = $detail; Text = $detail })
            continue
        }
        $knownMatch = [regex]::Match($line, '^\s*第(\d+)条（(.+?)）：.*（已知问题：([^）]+)）\s*$')
        if ($knownMatch.Success) {
            [void]$knownEntries.Add([pscustomobject]@{
                Index = [int]$knownMatch.Groups[1].Value
                Name = $knownMatch.Groups[2].Value
                Identity = $knownMatch.Groups[3].Value
            })
            continue
        }
        $newMatch = [regex]::Match($line, '^\s*第(\d+)条（(.+?)）：.*（新增异常）\s*$')
        if ($newMatch.Success) {
            [void]$newEntries.Add([pscustomobject]@{
                Index = [int]$newMatch.Groups[1].Value
                Name = $newMatch.Groups[2].Value
                Identity = '第' + $newMatch.Groups[1].Value + '条（' + $newMatch.Groups[2].Value + '）'
            })
        }
    }
    $r.KnownIssues = @($knownEntries.ToArray())
    $r.NewIssues = @($newEntries.ToArray())

    if ($null -ne $r.KnownCount -and $r.KnownIssues.Count -ne $r.KnownCount) {
        [void]$problems.Add("路线报告的已知异常数量 $($r.KnownCount) 与已识别的已知失败条目 $($r.KnownIssues.Count) 不一致。")
    }
    if ($null -ne $r.NewCount -and $r.NewIssues.Count -ne $r.NewCount) {
        [void]$problems.Add("路线报告的新增异常数量 $($r.NewCount) 与已识别的新增失败条目 $($r.NewIssues.Count) 不一致。")
    }
    if ($null -ne $failed -and $null -ne $known -and $null -ne $new -and $r.FailedCount -ne ($r.KnownCount + $r.NewCount)) {
        [void]$problems.Add("路线报告的失败项目数量 $($r.FailedCount) 与已知 $($r.KnownCount) 加新增 $($r.NewCount) 不一致。")
    }

    $forwardSection = @(Get-SectionLines $lines '三、正向端点匹配')
    $reverseSection = @(Get-SectionLines $lines '四、反向端点匹配')
    $oneWaySection = @(Get-SectionLines $lines '五、单向路线限制')
    $boundarySection = @(Get-SectionLines $lines '六、高度差与边界条件')
    $forwardText = $forwardSection -join "`n"
    $reverseText = $reverseSection -join "`n"
    $oneWayText = $oneWaySection -join "`n"
    $boundaryText = $boundarySection -join "`n"

    $forwardTested = Get-RegexValue $forwardText '测试已加载折线路线 (\d+) 条'
    $forwardResult = [regex]::Match($forwardText, '成功(\d+)条，失败(\d+)条，其中匹配到其他路线(\d+)条。')
    $reverseTested = Get-RegexValue $reverseText '测试已加载双向折线路线 (\d+) 条'
    $reverseResult = [regex]::Match($reverseText, '成功(\d+)条，失败(\d+)条，其中匹配到其他路线(\d+)条。')
    $oneWayCount = Get-RegexValue $oneWayText '已加载单向路线 (\d+) 条。'
    $oneWayIsolation = [regex]::Match($oneWayText, '单条路线隔离测试：正向成功 (\d+)/(\d+)，反向被拒绝 (\d+)/(\d+)。')
    $oneWayLibrary = [regex]::Match($oneWayText, '完整路线库反向测试：未误用本单向路线 (\d+)/(\d+)，其中命中其他合法返回路线 (\d+) 条。')
    $boundaryResult = [regex]::Match($boundaryText, '共 (\d+) 项，通过 (\d+) 项，失败 (\d+) 项。')

    if ($null -ne $forwardTested) { $r.ForwardTested = [int]$forwardTested } else { [void]$problems.Add('路线报告缺少正向测试条数。') }
    if ($forwardResult.Success) {
        $r.ForwardSuccess = [int]$forwardResult.Groups[1].Value
        $r.ForwardFailure = [int]$forwardResult.Groups[2].Value
    }
    else { [void]$problems.Add('路线报告缺少正向测试结果。') }
    if ($null -ne $reverseTested) { $r.ReverseTested = [int]$reverseTested } else { [void]$problems.Add('路线报告缺少反向测试条数。') }
    if ($reverseResult.Success) {
        $r.ReverseSuccess = [int]$reverseResult.Groups[1].Value
        $r.ReverseFailure = [int]$reverseResult.Groups[2].Value
    }
    else { [void]$problems.Add('路线报告缺少反向测试结果。') }
    if ($null -ne $oneWayCount) { $r.OneWayCount = [int]$oneWayCount } else { [void]$problems.Add('路线报告缺少单向路线数量。') }
    if ($oneWayIsolation.Success) {
        $r.OneWayForwardSuccess = [int]$oneWayIsolation.Groups[1].Value
        $r.OneWayForwardTotal = [int]$oneWayIsolation.Groups[2].Value
        $r.OneWayReverseReject = [int]$oneWayIsolation.Groups[3].Value
        $r.OneWayReverseTotal = [int]$oneWayIsolation.Groups[4].Value
    }
    else { [void]$problems.Add('路线报告缺少单条路线隔离测试结果。') }
    if ($oneWayLibrary.Success) {
        $r.OneWayLibrarySafe = [int]$oneWayLibrary.Groups[1].Value
        $r.OneWayLibraryTotal = [int]$oneWayLibrary.Groups[2].Value
    }
    else { [void]$problems.Add('路线报告缺少完整路线库反向测试结果。') }
    if ($boundaryResult.Success) {
        $r.BoundaryTotal = [int]$boundaryResult.Groups[1].Value
        $r.BoundaryPass = [int]$boundaryResult.Groups[2].Value
        $r.BoundaryFail = [int]$boundaryResult.Groups[3].Value
    }
    else { [void]$problems.Add('路线报告缺少高度差与边界条件结果。') }

    if ($r.RawCount -ne ($r.LoadedCount + $r.UnloadedCount) -or
        $r.ForwardTested -gt $r.LoadedCount -or $r.ForwardTested -ne ($r.ReverseTested + $r.OneWayCount) -or
        $r.ForwardTested -ne ($r.ForwardSuccess + $r.ForwardFailure) -or
        $r.ReverseTested -ne ($r.ReverseSuccess + $r.ReverseFailure) -or
        $r.BoundaryTotal -le 0 -or $r.BoundaryTotal -ne ($r.BoundaryPass + $r.BoundaryFail)) {
        [void]$problems.Add('路线加载、正反向或边界测试的数量不一致，或缺少边界测试。')
    }
    $oneWayFailures = 0
    foreach ($pair in @(@($r.OneWayForwardSuccess,$r.OneWayForwardTotal),
                         @($r.OneWayReverseReject,$r.OneWayReverseTotal),
                         @($r.OneWayLibrarySafe,$r.OneWayLibraryTotal))) {
        if ($pair[1] -ne $r.OneWayCount -or $pair[0] -gt $pair[1]) {
            [void]$problems.Add('单向路线统计与测试条数不一致。')
        }
        $oneWayFailures += $pair[1] - $pair[0]
    }
    if (($r.ForwardFailure + $r.ReverseFailure + $r.BoundaryFail + $oneWayFailures) -gt $r.NewCount -or
        ($r.NewCount -eq 0 -and ($r.LoadedCount -eq 0 -or $r.UnloadedCount -gt $r.KnownCount))) {
        [void]$problems.Add('路线失败或未加载数量与结论中的异常数量矛盾。')
    }

    if ($null -ne $r.NewCount -and $null -ne $r.KnownCount -and $null -ne $r.WarningCount) {
        if ($r.ExitCode -eq 0 -and ($r.NewCount -ne 0 -or $r.KnownCount -ne 0 -or $r.WarningCount -ne 0)) {
            [void]$problems.Add('路线报告退出状态 0，但结论中仍有已知异常、新增异常或警告。')
        }
        elseif ($r.ExitCode -eq 2 -and ($r.NewCount -ne 0 -or ($r.KnownCount + $r.WarningCount) -eq 0)) {
            [void]$problems.Add('路线报告退出状态 2，但结论不是仅有已知异常或警告。')
        }
        elseif ($r.ExitCode -eq 3 -and $r.NewCount -le 0) {
            [void]$problems.Add('路线报告退出状态 3，但结论没有列出新增异常。')
        }
    }

    $r.Problems = @($problems.ToArray())
    $r.Complete = ($r.Problems.Count -eq 0)
    return $r
}

function Test-ScenarioEvidence {
    param($Report, $Lines, $Problems)

    # 场景是测试合同的一部分。已知问题数量可以随正式修复减少。
    $speech = $Report.Kind -eq 'SpeechCheck'
    $required = if ($speech) { 'N01','N02','N03','I01','F01','R01','F02','R02' } else { 'H01','H02','T01','T02','T03','T04','T05' }
    Test-ReportFields $Lines @('仓库根目录：','工具目录：','退出码：','结论：','场景结果：','已知问题（已复现）：','各场景明细：','真实源码与替身的边界：') $Problems
    if ($speech) {
        Test-ReportFields $Lines @('正式编译源码：','场景执行：','已知问题复现：','已知问题（未复现）：') $Problems
    } else {
        Test-ReportFields $Lines @('退出码说明：','环境与来源：','已知问题登记：') $Problems
    }
    foreach ($heading in '场景结果：','已知问题（已复现）：','新增问题：','未执行项：') {
        if (@($Lines -ceq $heading).Count -ne 1 -or @(Get-BlockLines $Lines $heading).Count -eq 0) {
            [void]$Problems.Add("章节缺失、重复或为空：$heading")
        }
    }
    $results = @{}
    foreach ($row in $Report.ScenarioResults) { $results[$row.Id] = $row.Status }
    if (@(Get-BlockLines $Lines '场景结果：').Count -ne $results.Count -or
        $results.Count -ne $required.Count -or @($required | Where-Object { -not $results.ContainsKey($_) }).Count) {
        [void]$Problems.Add("应有场景 $($required -join '、')，实际识别 $($results.Keys -join '、')。")
    }

    $knownIds = @()
    foreach ($line in @(Get-BlockLines $Lines '已知问题（已复现）：')) {
        if ($line.Trim() -eq '无') { continue }
        # 缩进四格的是上一条问题的动态证据。
        if ($line.StartsWith('    ')) { continue }
        $pattern = if ($speech) { '）\s*：([A-Z]\d+)\b' } else { '（([A-Z]\d+)）：' }
        if ($line -match $pattern) { $knownIds += $Matches[1] }
        else { [void]$Problems.Add("无法识别已知问题所属场景：$line") }
    }
    $newIds = @($Report.NewIssues | ForEach-Object { $_.Scenario })
    foreach ($id in ($knownIds + $newIds)) {
        if ($id -notin $required) { [void]$Problems.Add("问题对应的场景无法识别：$id") }
    }
    foreach ($id in $required) {
        # SpeechCheck 同一场景同时出现两类问题时，只显示“新增异常”。
        $expected = if ($id -in $newIds) {
            if (-not $speech -and $id -in $knownIds) { '已知问题+新增异常' } else { '新增异常' }
        } elseif ($id -in $knownIds) { '已知问题' } else { '通过' }
        if ($results[$id] -ne $expected) { [void]$Problems.Add("$id 场景状态和问题清单不一致，应为 $expected。") }
    }

    $details = @{}
    $start = Find-LineIndexExact $Lines '各场景明细：'
    $pattern = if ($speech) { '^=+ ([A-Z]\d+) .+（([^）]+)） =+$' } else { '^([A-Z]\d+)（.+）：(.+)$' }
    $current = ''
    $eventBlocks = @{}
    for ($i = $start + 1; $i -lt $Lines.Count; $i++) {
        if ($Lines[$i] -match $pattern) {
            $current = $Matches[1]
            if ($details.ContainsKey($current) -or $results[$current] -ne $Matches[2]) {
                [void]$Problems.Add("$current 场景明细重复或与结果不一致。")
            }
            $details[$current] = $Matches[2]
        } elseif ($speech -and $Lines[$i] -match '^原始事件（共 (\d+) 条）：$') {
            $declared = [int]$Matches[1]
            $count = 0
            while ($i + 1 -lt $Lines.Count -and $Lines[$i+1] -match '^\s+#\d+ 类型=') { $count++; $i++ }
            if ($eventBlocks.ContainsKey($current) -or $declared -ne $count -or $count -eq 0) {
                [void]$Problems.Add("$current 原始事件重复或不完整，声明 $declared 条，实际 $count 条。")
            }
            $eventBlocks[$current] = $true
        }
    }
    foreach ($id in $required) {
        if (-not $details.ContainsKey($id) -or ($speech -and -not $eventBlocks.ContainsKey($id))) {
            [void]$Problems.Add("缺少 $id 的完整场景明细。")
        }
    }
}

function New-SpeechReportResult {
    return [pscustomobject]@{
        Kind = 'SpeechCheck'
        Path = ''
        ReadOk = $false
        Title = ''
        TitleOk = $false
        IdentityOk = $false
        RepoRoot = ''
        ToolDir = ''
        SourceFile = ''
        ExitCode = -1
        ExitCodeKnown = $false
        UnexpectedExitCode = $false
        Complete = $false
        ScenarioExecuted = $null
        ScenarioTotal = $null
        ScenarioResults = @()
        KnownCount = $null
        KnownIssues = @()
        NewCount = $null
        NewIssues = @()
        UnexecutedCount = $null
        UnexecutedItems = @()
        Problems = @()
    }
}

function Get-SpeechFormalReport {
    param([string]$Path)

    $r = New-SpeechReportResult
    $r.Path = $Path
    $read = Read-TextFileSafe $Path
    if (-not $read.Ok) {
        $r.Problems = @("正式报告无法读取：$($read.Error)")
        return $r
    }

    $r.ReadOk = $true
    $lines = @($read.Text -split '\r?\n')
    if ($lines.Count -gt 0) { $r.Title = $lines[0].TrimStart([char]0xFEFF).Trim() }
    $problems = New-Object System.Collections.ArrayList

    if ($r.Title -ceq 'SpeechCheck 语音播报离线检查报告') { $r.TitleOk = $true }
    else { [void]$problems.Add("语音报告标题不正确：$($r.Title)") }

    $repo = Get-LineValue $lines '仓库根目录：'
    $tool = Get-LineValue $lines '工具目录：'
    $source = Get-LineValue $lines '正式编译源码：'
    if ($null -ne $repo) { $r.RepoRoot = $repo }
    if ($null -ne $tool) { $r.ToolDir = $tool }
    if ($null -ne $source) { $r.SourceFile = $source }

    $statusText = Get-RegexValue $read.Text '(?m)^退出码：(\d+)（[^\r\n]*）[ \t]*$'
    if ($null -eq $statusText) { $statusText = Get-RegexValue $read.Text '(?m)^退出码：(\d+)[ \t]*$' }
    if ($null -ne $statusText) {
        $code = 0
        if ([int]::TryParse($statusText, [ref]$code)) {
            $r.ExitCode = $code
            $r.ExitCodeKnown = $true
        }
    }
    else { [void]$problems.Add('语音报告缺少可识别的退出码。') }

    $execMatch = [regex]::Match($read.Text, '(?m)^场景执行：(\d+)/(\d+) 已完成[ \t]*$')
    if ($execMatch.Success) {
        $r.ScenarioExecuted = [int]$execMatch.Groups[1].Value
        $r.ScenarioTotal = [int]$execMatch.Groups[2].Value
    }
    $knownCountText = Get-RegexValue $read.Text '(?m)^已知问题复现：(\d+) 项[ \t]*$'
    $newCountText = Get-RegexValue $read.Text '(?m)^新增问题：(\d+) 项[ \t]*$'
    $unexecValue = Get-RegexValue $read.Text '(?m)^未执行项：(.+)$'
    if ($null -ne $knownCountText) { $r.KnownCount = [int]$knownCountText }
    if ($null -ne $newCountText) { $r.NewCount = [int]$newCountText }
    if ($null -ne $unexecValue) {
        $uv = $unexecValue.Trim()
        if ($uv -ceq '无') { $r.UnexecutedCount = 0 }
        elseif ($uv -match '^\d+$') { $r.UnexecutedCount = [int]$uv }
        else { [void]$problems.Add("语音报告的未执行项字段无法识别：$uv") }
    }

    $scenarioLines = @(Get-BlockLines $lines '场景结果：')
    $scenarioList = New-Object System.Collections.ArrayList
    $seenScenarios = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    foreach ($line in $scenarioLines) {
        $m = [regex]::Match($line, '^([A-Za-z][A-Za-z0-9_-]*)：(通过|已知问题|新增异常|未执行)\s*$')
        if (-not $m.Success) { continue }
        $id = $m.Groups[1].Value
        if (-not $seenScenarios.Add($id)) {
            [void]$problems.Add("语音报告的场景结果重复：$id")
        }
        [void]$scenarioList.Add([pscustomobject]@{
            Id = $id
            Status = $m.Groups[2].Value
        })
    }
    $r.ScenarioResults = @($scenarioList.ToArray())

    $knownLines = @(Get-BlockLines $lines '已知问题（已复现）：')
    $knownList = New-Object System.Collections.ArrayList
    foreach ($line in $knownLines) {
        if ($line.Trim() -ceq '无') { continue }
        $m = [regex]::Match($line, '^\s*([A-Z][A-Z0-9_-]+)（([^）]*)）')
        if ($m.Success) {
            [void]$knownList.Add([pscustomobject]@{
                Id = $m.Groups[1].Value
                Description = $m.Groups[2].Value
            })
        }
    }
    $r.KnownIssues = @($knownList.ToArray())

    $newLines = @(Get-BlockLines $lines '新增问题：')
    $newList = New-Object System.Collections.ArrayList
    foreach ($line in $newLines) {
        if ($line.Trim() -ceq '无') { continue }
        $m = [regex]::Match($line, '^\s*([A-Z]\d+)\s+\[新增\]\s+([A-Za-z]+)')
        if ($m.Success) {
            $identity = $m.Groups[1].Value + '/' + $m.Groups[2].Value
            [void]$newList.Add([pscustomobject]@{ Identity = $identity; Scenario = $m.Groups[1].Value; Kind = $m.Groups[2].Value; Text = $line.Trim() })
            continue
        }
        $m2 = [regex]::Match($line, '^\s*\[新增\]\s+([A-Za-z]+)')
        if ($m2.Success) {
            [void]$newList.Add([pscustomobject]@{ Identity = $m2.Groups[1].Value; Scenario = ''; Kind = $m2.Groups[1].Value; Text = $line.Trim() })
        }
    }
    $r.NewIssues = @($newList.ToArray())

    $unexecLines = @(Get-BlockLines $lines '未执行项：')
    $unexecList = New-Object System.Collections.ArrayList
    foreach ($line in $unexecLines) {
        if ($line.Trim() -ceq '无') { continue }
        if ($line.Trim() -ne '') { [void]$unexecList.Add($line.Trim()) }
    }
    $r.UnexecutedItems = @($unexecList.ToArray())

    if ($r.ExitCodeKnown -and $r.ExitCode -eq 4) {
        $r.Problems = @($problems.ToArray())
        return $r
    }
    if ($r.ExitCodeKnown -and @(0, 2, 3) -notcontains $r.ExitCode) {
        $r.UnexpectedExitCode = $true
        [void]$problems.Add("语音报告退出码 $($r.ExitCode) 无法识别。")
        $r.Problems = @($problems.ToArray())
        return $r
    }
    if (-not $r.ExitCodeKnown) {
        $r.Problems = @($problems.ToArray())
        return $r
    }

    if ($null -eq $r.ScenarioExecuted -or $null -eq $r.ScenarioTotal) {
        [void]$problems.Add('语音报告缺少场景执行数量。')
    }
    elseif ($r.ScenarioTotal -le 0 -or $r.ScenarioExecuted -ne $r.ScenarioTotal) {
        [void]$problems.Add("语音报告未完整执行场景：$($r.ScenarioExecuted)/$($r.ScenarioTotal)。")
    }
    if ($r.ScenarioResults.Count -ne $r.ScenarioExecuted) {
        [void]$problems.Add("语音报告的场景结果行数 $($r.ScenarioResults.Count) 与声明已完成 $($r.ScenarioExecuted) 不一致。")
    }
    if ($null -eq $r.KnownCount) { [void]$problems.Add('语音报告缺少已知问题复现数量。') }
    if ($null -eq $r.NewCount) { [void]$problems.Add('语音报告缺少新增问题数量。') }
    if ($null -eq $r.UnexecutedCount) { [void]$problems.Add('语音报告缺少未执行项数量。') }

    if ($null -ne $r.KnownCount -and $r.KnownIssues.Count -ne $r.KnownCount) {
        [void]$problems.Add("语音报告的已知问题数量 $($r.KnownCount) 与已知问题条目 $($r.KnownIssues.Count) 不一致。")
    }
    if ($null -ne $r.NewCount -and $r.NewIssues.Count -ne $r.NewCount) {
        [void]$problems.Add("语音报告的新增问题数量 $($r.NewCount) 与新增问题条目 $($r.NewIssues.Count) 不一致。")
    }
    if ($null -ne $r.UnexecutedCount) {
        if ($r.UnexecutedItems.Count -ne $r.UnexecutedCount) {
            [void]$problems.Add("语音报告的未执行项数量 $($r.UnexecutedCount) 与未执行条目 $($r.UnexecutedItems.Count) 不一致。")
        }
        if ($r.UnexecutedCount -ne 0) {
            [void]$problems.Add("语音报告仍有 $($r.UnexecutedCount) 个未执行项。")
        }
    }

    $statusCounts = @{
        '通过' = 0
        '已知问题' = 0
        '新增异常' = 0
        '未执行' = 0
    }
    foreach ($sr in $r.ScenarioResults) {
        if ($statusCounts.ContainsKey($sr.Status)) { $statusCounts[$sr.Status]++ }
        else { [void]$problems.Add("语音报告包含未知场景状态：$($sr.Id) $($sr.Status)") }
    }
    if ($r.ScenarioResults | Where-Object { $_.Status -eq '未执行' }) {
        [void]$problems.Add('语音报告在应当完整执行的状态下仍有未执行场景。')
    }

    if ($null -ne $r.KnownCount -and $null -ne $r.NewCount -and $null -ne $r.UnexecutedCount) {
        if ($r.ExitCode -eq 0 -and ($r.KnownCount -ne 0 -or $r.NewCount -ne 0 -or $r.UnexecutedCount -ne 0)) {
            [void]$problems.Add('语音报告退出码 0，但结论中仍有已知问题、新增问题或未执行项。')
        }
        elseif ($r.ExitCode -eq 2 -and ($r.KnownCount -le 0 -or $r.NewCount -ne 0 -or $r.UnexecutedCount -ne 0)) {
            [void]$problems.Add('语音报告退出码 2，但结论不是仅有已知问题。')
        }
        elseif ($r.ExitCode -eq 3 -and $r.NewCount -le 0) {
            [void]$problems.Add('语音报告退出码 3，但结论没有新增问题。')
        }
        if ($r.ExitCode -eq 0 -and $statusCounts['已知问题'] -gt 0) { [void]$problems.Add('语音报告退出码 0，但场景结果仍有已知问题。') }
        if ($r.ExitCode -eq 0 -and $statusCounts['新增异常'] -gt 0) { [void]$problems.Add('语音报告退出码 0，但场景结果仍有新增异常。') }
        if ($r.ExitCode -eq 2 -and $statusCounts['已知问题'] -eq 0) { [void]$problems.Add('语音报告退出码 2，但场景结果没有已知问题。') }
        if ($r.ExitCode -eq 3 -and $statusCounts['新增异常'] -eq 0) { [void]$problems.Add('语音报告退出码 3，但场景结果没有新增异常。') }
    }

    Test-ScenarioEvidence $r $lines $problems
    $r.Problems = @($problems.ToArray())
    $r.Complete = ($r.Problems.Count -eq 0)
    return $r
}

function New-LifecycleReportResult {
    return [pscustomobject]@{
        Kind = 'LifecycleCheck'
        Path = ''
        ReadOk = $false
        Title = ''
        TitleOk = $false
        IdentityOk = $false
        RepoRoot = ''
        ToolDir = ''
        ExitCode = -1
        ExitCodeKnown = $false
        UnexpectedExitCode = $false
        Complete = $false
        ScenarioExecuted = $null
        ScenarioTotal = $null
        HealthyCount = $null
        KnownCount = $null
        KnownScenarioCount = $null
        NewCount = $null
        NewScenarioCount = $null
        UnexecutedCount = $null
        ScenarioResults = @()
        KnownIssues = @()
        NewIssues = @()
        UnexecutedItems = @()
        Problems = @()
    }
}

function Get-LifecycleFormalReport {
    param([string]$Path)

    $r = New-LifecycleReportResult
    $r.Path = $Path
    $read = Read-TextFileSafe $Path
    if (-not $read.Ok) {
        $r.Problems = @("正式报告无法读取：$($read.Error)")
        return $r
    }

    $r.ReadOk = $true
    $lines = @($read.Text -split '\r?\n')
    if ($lines.Count -gt 0) { $r.Title = $lines[0].TrimStart([char]0xFEFF).Trim() }
    $problems = New-Object System.Collections.ArrayList

    if ($r.Title -ceq 'LifecycleCheck 卸载隔离与调度器停止离线检查报告') { $r.TitleOk = $true }
    else { [void]$problems.Add("卸载与调度器报告标题不正确：$($r.Title)") }

    $repo = Get-LineValue $lines '仓库根目录：'
    $tool = Get-LineValue $lines '工具目录：'
    if ($null -ne $repo) { $r.RepoRoot = $repo }
    if ($null -ne $tool) { $r.ToolDir = $tool }

    $statusText = Get-RegexValue $read.Text '(?m)^退出码：(\d+)（[^\r\n]*）[ \t]*$'
    if ($null -eq $statusText) { $statusText = Get-RegexValue $read.Text '(?m)^退出码：(\d+)[ \t]*$' }
    if ($null -ne $statusText) {
        $code = 0
        if ([int]::TryParse($statusText, [ref]$code)) {
            $r.ExitCode = $code
            $r.ExitCodeKnown = $true
        }
    }
    else { [void]$problems.Add('卸载与调度器报告缺少可识别的退出码。') }

    $conclusion = [regex]::Match($read.Text, '(?m)^结论：.*?执行\s*(\d+)/(\d+)，健康\s*(\d+)，已知问题\s*(\d+)\s*项（(\d+)\s*个场景），新增问题\s*(\d+)\s*项（(\d+)\s*个场景），未完成\s*(\d+)\s*项。[ \t]*$')
    if ($conclusion.Success) {
        $r.ScenarioExecuted = [int]$conclusion.Groups[1].Value
        $r.ScenarioTotal = [int]$conclusion.Groups[2].Value
        $r.HealthyCount = [int]$conclusion.Groups[3].Value
        $r.KnownCount = [int]$conclusion.Groups[4].Value
        $r.KnownScenarioCount = [int]$conclusion.Groups[5].Value
        $r.NewCount = [int]$conclusion.Groups[6].Value
        $r.NewScenarioCount = [int]$conclusion.Groups[7].Value
        $r.UnexecutedCount = [int]$conclusion.Groups[8].Value
    }

    $scenarioLines = @(Get-BlockLines $lines '场景结果：')
    $scenarioList = New-Object System.Collections.ArrayList
    $seenScenarios = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    foreach ($line in $scenarioLines) {
        $m = [regex]::Match($line, '^([A-Z]\d+)：(通过|已知问题|新增异常|已知问题\+新增异常|未完成)\s*$')
        if (-not $m.Success) { continue }
        $id = $m.Groups[1].Value
        if (-not $seenScenarios.Add($id)) { [void]$problems.Add("卸载与调度器报告的场景结果重复：$id") }
        [void]$scenarioList.Add([pscustomobject]@{ Id = $id; Status = $m.Groups[2].Value })
    }
    $r.ScenarioResults = @($scenarioList.ToArray())

    $knownLines = @(Get-BlockLines $lines '已知问题（已复现）：')
    $knownList = New-Object System.Collections.ArrayList
    foreach ($line in $knownLines) {
        if ($line.Trim() -ceq '无') { continue }
        $m = [regex]::Match($line, '^\s*([A-Z][A-Z0-9-]+)（([^）]*)）')
        if ($m.Success) {
            [void]$knownList.Add([pscustomobject]@{
                Id = $m.Groups[1].Value
                Description = $m.Groups[2].Value
            })
        }
    }
    $r.KnownIssues = @($knownList.ToArray())

    $newLines = @(Get-BlockLines $lines '新增问题：')
    $newList = New-Object System.Collections.ArrayList
    foreach ($line in $newLines) {
        if ($line.Trim() -ceq '无') { continue }
        $m = [regex]::Match($line, '^\s*([A-Z]\d+)\s+\[新增\s+([A-Za-z0-9_-]+)\]')
        if ($m.Success) {
            [void]$newList.Add([pscustomobject]@{
                Identity = $m.Groups[1].Value + '/' + $m.Groups[2].Value
                Scenario = $m.Groups[1].Value
                Code = $m.Groups[2].Value
                Text = $line.Trim()
            })
        }
    }
    $r.NewIssues = @($newList.ToArray())

    $unexecLines = @(Get-BlockLines $lines '未执行项：')
    $unexecList = New-Object System.Collections.ArrayList
    foreach ($line in $unexecLines) {
        if ($line.Trim() -ceq '无') { continue }
        if ($line.Trim() -ne '') { [void]$unexecList.Add($line.Trim()) }
    }
    $r.UnexecutedItems = @($unexecList.ToArray())

    if ($r.ExitCodeKnown -and $r.ExitCode -eq 4) {
        $r.Problems = @($problems.ToArray())
        return $r
    }
    if ($r.ExitCodeKnown -and @(0, 2, 3) -notcontains $r.ExitCode) {
        $r.UnexpectedExitCode = $true
        [void]$problems.Add("卸载与调度器报告退出码 $($r.ExitCode) 无法识别。")
        $r.Problems = @($problems.ToArray())
        return $r
    }
    if (-not $r.ExitCodeKnown) {
        $r.Problems = @($problems.ToArray())
        return $r
    }

    if (-not $conclusion.Success) {
        [void]$problems.Add('卸载与调度器报告缺少可识别的结论行。')
    }
    else {
        if ($r.ScenarioTotal -le 0 -or $r.ScenarioExecuted -ne $r.ScenarioTotal) {
            [void]$problems.Add("卸载与调度器报告未完整执行场景：$($r.ScenarioExecuted)/$($r.ScenarioTotal)。")
        }
        if ($r.ScenarioResults.Count -ne $r.ScenarioExecuted) {
            [void]$problems.Add("场景结果行数 $($r.ScenarioResults.Count) 与声明已完成 $($r.ScenarioExecuted) 不一致。")
        }
        if ($r.UnexecutedCount -ne 0 -or $r.UnexecutedItems.Count -ne 0) {
            [void]$problems.Add("卸载与调度器报告仍有未完成项：结论 $($r.UnexecutedCount) 项，明细 $($r.UnexecutedItems.Count) 项。")
        }
        if ($r.KnownIssues.Count -ne $r.KnownCount) {
            [void]$problems.Add("已知问题数量 $($r.KnownCount) 与已知问题条目 $($r.KnownIssues.Count) 不一致。")
        }
        if ($r.NewIssues.Count -ne $r.NewCount) {
            [void]$problems.Add("新增问题数量 $($r.NewCount) 与新增问题条目 $($r.NewIssues.Count) 不一致。")
        }

        $counts = @{
            '通过' = 0
            '已知问题' = 0
            '新增异常' = 0
            '已知问题+新增异常' = 0
            '未完成' = 0
        }
        foreach ($sr in $r.ScenarioResults) {
            if ($counts.ContainsKey($sr.Status)) { $counts[$sr.Status]++ }
            else { [void]$problems.Add("卸载与调度器报告包含未知场景状态：$($sr.Id) $($sr.Status)") }
        }
        $knownScenarios = $counts['已知问题'] + $counts['已知问题+新增异常']
        $newScenarios = $counts['新增异常'] + $counts['已知问题+新增异常']
        if ($r.HealthyCount -ne $counts['通过']) {
            [void]$problems.Add("健康场景数量 $($r.HealthyCount) 与场景结果 $($counts['通过']) 不一致。")
        }
        if ($r.KnownScenarioCount -ne $knownScenarios) {
            [void]$problems.Add("已知问题涉及场景数 $($r.KnownScenarioCount) 与场景结果 $knownScenarios 不一致。")
        }
        if ($r.NewScenarioCount -ne $newScenarios) {
            [void]$problems.Add("新增问题涉及场景数 $($r.NewScenarioCount) 与场景结果 $newScenarios 不一致。")
        }
        if ($r.UnexecutedCount -ne $counts['未完成']) {
            [void]$problems.Add("未完成场景数量 $($r.UnexecutedCount) 与场景结果 $($counts['未完成']) 不一致。")
        }

        if ($r.ExitCode -eq 0 -and ($r.KnownCount -ne 0 -or $r.NewCount -ne 0 -or $r.UnexecutedCount -ne 0 -or $counts['通过'] -ne $r.ScenarioTotal)) {
            [void]$problems.Add('卸载与调度器报告退出码 0，但场景或结论不是全部健康。')
        }
        elseif ($r.ExitCode -eq 2 -and ($r.KnownCount -le 0 -or $r.NewCount -ne 0 -or $r.UnexecutedCount -ne 0)) {
            [void]$problems.Add('卸载与调度器报告退出码 2，但结论不是仅有已知问题。')
        }
        elseif ($r.ExitCode -eq 3 -and $r.NewCount -le 0) {
            [void]$problems.Add('卸载与调度器报告退出码 3，但结论没有新增问题。')
        }
    }

    if ((Find-LineIndexExact $lines '已知问题登记：') -lt 0) {
        [void]$problems.Add('卸载与调度器报告缺少“已知问题登记”章节。')
    }
    if ($null -eq $repo) { [void]$problems.Add('卸载与调度器报告缺少仓库根目录。') }
    if ($null -eq $tool) { [void]$problems.Add('卸载与调度器报告缺少工具目录。') }

    Test-ScenarioEvidence $r $lines $problems
    $r.Problems = @($problems.ToArray())
    $r.Complete = ($r.Problems.Count -eq 0)
    return $r
}

function New-TeleportReportResult {
    return [pscustomobject]@{
        Kind = 'TeleportCheck'
        Path = ''
        ReadOk = $false
        Title = ''
        TitleOk = $false
        IdentityOk = $false
        RepoRoot = ''
        ToolDir = ''
        SourceFile = ''
        ExitCode = -1
        ExitCodeKnown = $false
        UnexpectedExitCode = $false
        Complete = $false
        ScenarioExecuted = $null
        ScenarioTotal = $null
        HealthyCount = $null
        KnownCount = 0
        KnownScenarioCount = 0
        NewCount = $null
        NewScenarioCount = 0
        UnexecutedCount = $null
        ScenarioResults = @()
        KnownIssues = @()
        NewIssues = @()
        UnexecutedItems = @()
        Problems = @()
    }
}

function Get-TeleportFormalReport {
    param([string]$Path)

    $r = New-TeleportReportResult
    $r.Path = $Path
    $read = Read-TextFileSafe $Path
    if (-not $read.Ok) {
        $r.Problems = @("正式报告无法读取：$($read.Error)")
        return $r
    }

    $r.ReadOk = $true
    $lines = @($read.Text -split '\r?\n')
    if ($lines.Count -gt 0) { $r.Title = $lines[0].TrimStart([char]0xFEFF).Trim() }
    $problems = New-Object System.Collections.ArrayList

    if ($r.Title -ceq 'TeleportCheck 传送结果离线检查报告') { $r.TitleOk = $true }
    else { [void]$problems.Add("传送报告标题不正确：$($r.Title)") }

    $repo = Get-LineValue $lines '仓库根目录：'
    $tool = Get-LineValue $lines '工具目录：'
    $source = Get-LineValue $lines '正式源码：'
    if ($null -ne $repo) { $r.RepoRoot = $repo }
    if ($null -ne $tool) { $r.ToolDir = $tool }
    if ($null -ne $source) { $r.SourceFile = $source }

    $statusText = Get-RegexValue $read.Text '(?m)^退出码：(\d+)（[^\r\n]*）[ \t]*$'
    if ($null -ne $statusText) {
        $code = 0
        if ([int]::TryParse($statusText, [ref]$code)) {
            $r.ExitCode = $code
            $r.ExitCodeKnown = $true
        }
    }
    else { [void]$problems.Add('传送报告缺少可识别的退出码。') }

    $conclusion = [regex]::Match($read.Text, '(?m)^结论：场景\s*(\d+)/(\d+)\s*完成，健康\s*(\d+)，已知问题\s*(\d+)\s*项，新增问题\s*(\d+)\s*项，未完成\s*(\d+)\s*项。\s*$')
    if ($conclusion.Success) {
        $r.ScenarioExecuted = [int]$conclusion.Groups[1].Value
        $r.ScenarioTotal = [int]$conclusion.Groups[2].Value
        $r.HealthyCount = [int]$conclusion.Groups[3].Value
        $r.KnownCount = [int]$conclusion.Groups[4].Value
        $r.NewCount = [int]$conclusion.Groups[5].Value
        $r.UnexecutedCount = [int]$conclusion.Groups[6].Value
    }

    $scenarioLines = @(Get-BlockLines $lines '场景结果：')
    $scenarioList = New-Object System.Collections.ArrayList
    $seenScenarios = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    foreach ($line in $scenarioLines) {
        $m = [regex]::Match($line, '^([A-Z]\d+)：(通过|失败|未完成)\s*$')
        if (-not $m.Success) { continue }
        $id = $m.Groups[1].Value
        if (-not $seenScenarios.Add($id)) { [void]$problems.Add("传送报告的场景结果重复：$id") }
        [void]$scenarioList.Add([pscustomobject]@{ Id = $id; Status = $m.Groups[2].Value })
    }
    $r.ScenarioResults = @($scenarioList.ToArray())

    $knownLines = @(Get-BlockLines $lines '已知问题（已复现）：')
    foreach ($line in $knownLines) {
        if ($line.Trim() -ne '' -and $line.Trim() -ne '无') {
            [void]$problems.Add("传送报告仍登记了已知问题：$($line.Trim())")
        }
    }

    $newLines = @(Get-BlockLines $lines '新增问题：')
    $newList = New-Object System.Collections.ArrayList
    foreach ($line in $newLines) {
        if ($line.Trim() -ceq '无') { continue }
        if ($line.Trim() -eq '') { continue }
        $trimmed = $line.Trim()
        $m = [regex]::Match($trimmed, '^(S\d+)：')
        if ($m.Success) {
            [void]$newList.Add([pscustomobject]@{
                Identity = $m.Groups[1].Value + '/FAIL'
                Scenario = $m.Groups[1].Value
                Code = 'FAIL'
                Text = $trimmed
            })
        }
        else {
            [void]$newList.Add([pscustomobject]@{
                Identity = 'THRESHOLD/THRESHOLD'
                Scenario = '阈值样本'
                Code = 'THRESHOLD'
                Text = $trimmed
            })
        }
    }
    $r.NewIssues = @($newList.ToArray())

    $unexecLines = @(Get-BlockLines $lines '未执行项：')
    $unexecList = New-Object System.Collections.ArrayList
    foreach ($line in $unexecLines) {
        if ($line.Trim() -ceq '无') { continue }
        if ($line.Trim() -ne '') { [void]$unexecList.Add($line.Trim()) }
    }
    $r.UnexecutedItems = @($unexecList.ToArray())

    if ($r.ExitCodeKnown -and @(0, 2, 3, 4) -notcontains $r.ExitCode) {
        $r.UnexpectedExitCode = $true
        [void]$problems.Add("传送报告退出码 $($r.ExitCode) 无法识别。")
        $r.Problems = @($problems.ToArray())
        return $r
    }
    if (-not $r.ExitCodeKnown) {
        $r.Problems = @($problems.ToArray())
        return $r
    }

    if (-not $conclusion.Success) {
        [void]$problems.Add('传送报告缺少可识别的结论行。')
    }
    else {
        if ($r.ScenarioTotal -le 0 -or $r.ScenarioExecuted -ne $r.ScenarioTotal) {
            [void]$problems.Add("传送报告未完整执行场景：$($r.ScenarioExecuted)/$($r.ScenarioTotal)。")
        }
        if ($r.ScenarioResults.Count -ne $r.ScenarioExecuted) {
            [void]$problems.Add("传送报告场景结果行数 $($r.ScenarioResults.Count) 与声明已完成 $($r.ScenarioExecuted) 不一致。")
        }
        if ($r.UnexecutedCount -ne 0 -or $r.UnexecutedItems.Count -ne 0) {
            [void]$problems.Add("传送报告仍有未完成项：结论 $($r.UnexecutedCount) 项，明细 $($r.UnexecutedItems.Count) 项。")
        }
        if ($r.KnownCount -ne 0) {
            [void]$problems.Add("传送报告不应登记已知问题：$($r.KnownCount) 项。")
        }
        if ($r.NewIssues.Count -ne $r.NewCount) {
            [void]$problems.Add("新增问题数量 $($r.NewCount) 与新增问题条目 $($r.NewIssues.Count) 不一致。")
        }

        $counts = @{'通过' = 0; '失败' = 0; '未完成' = 0}
        foreach ($sr in $r.ScenarioResults) {
            if ($counts.ContainsKey($sr.Status)) { $counts[$sr.Status]++ }
            else { [void]$problems.Add("传送报告包含未知场景状态：$($sr.Id) $($sr.Status)") }
        }
        if ($r.HealthyCount -ne $counts['通过']) {
            [void]$problems.Add("健康场景数量 $($r.HealthyCount) 与场景结果 $($counts['通过']) 不一致。")
        }
        $r.NewScenarioCount = $counts['失败']
        if ($r.UnexecutedCount -ne $counts['未完成']) {
            [void]$problems.Add("未完成场景数量 $($r.UnexecutedCount) 与场景结果 $($counts['未完成']) 不一致。")
        }

        if ($r.ExitCode -eq 0 -and ($counts['通过'] -ne $r.ScenarioTotal -or $r.NewCount -ne 0 -or $r.UnexecutedCount -ne 0)) {
            [void]$problems.Add('传送报告退出码 0，但场景或结论不是全部健康。')
        }
        elseif ($r.ExitCode -eq 3 -and $r.NewCount -le 0) {
            [void]$problems.Add('传送报告退出码 3，但结论没有新增问题。')
        }
        elseif ($r.ExitCode -eq 2) {
            [void]$problems.Add('传送工具不产生“仅有已知问题”的退出码 2。')
        }
    }

    if ((Find-LineIndexPrefix $lines '阈值样本核对：') -lt 0) {
        [void]$problems.Add('传送报告缺少“阈值样本核对”章节。')
    }
    if ((Find-LineIndexExact $lines '已知问题登记：') -lt 0) {
        [void]$problems.Add('传送报告缺少“已知问题登记”章节。')
    }
    if ($null -eq $repo) { [void]$problems.Add('传送报告缺少仓库根目录。') }
    if ($null -eq $tool) { [void]$problems.Add('传送报告缺少工具目录。') }
    if ($null -eq $source) { [void]$problems.Add('传送报告缺少正式源码路径。') }
    if ($r.ExitCode -ne 4) {
        Test-ReportFields $lines @('仓库根目录：','工具目录：','正式源码：','退出码：','结论：','场景结果：','已知问题（已复现）：','新增问题：','未执行项：','已知问题登记：','各场景明细：','退出码说明：') $problems
    }

    $r.Problems = @($problems.ToArray())
    $r.Complete = ($r.Problems.Count -eq 0)
    return $r
}

function Get-FormalReport {
    param([string]$Tool, [string]$Path)

    switch ($Tool) {
        'RouteCheck' { return Get-RouteFormalReport $Path }
        'SpeechCheck' { return Get-SpeechFormalReport $Path }
        'LifecycleCheck' { return Get-LifecycleFormalReport $Path }
        'TeleportCheck' { return Get-TeleportFormalReport $Path }
        default { throw "未知工具：$Tool" }
    }
}

function Convert-NormalizedFullPath {
    param([string]$Path)
    if ([string]::IsNullOrWhiteSpace($Path)) { return '' }
    try { return [System.IO.Path]::GetFullPath($Path.Trim()).TrimEnd('\') }
    catch { return $Path.Trim().TrimEnd('\') }
}

function Test-SamePath {
    param([string]$Left, [string]$Right)
    $a = Convert-NormalizedFullPath $Left
    $b = Convert-NormalizedFullPath $Right
    if ($a -eq '' -or $b -eq '') { return $false }
    return [string]::Equals($a, $b, [System.StringComparison]::OrdinalIgnoreCase)
}

function Test-FormalReportIdentity {
    param([string]$Tool, $Report, [string]$CopyRoot)

    $problems = New-Object System.Collections.ArrayList
    if (-not $Report.ReadOk) { [void]$problems.Add('报告无法读取，无法核对身份。') }
    if (-not $Report.TitleOk) { [void]$problems.Add('报告标题不正确。') }

    switch ($Tool) {
        'RouteCheck' {
            $expected = Join-Path $CopyRoot 'csharp\WkAccess\bundled-paths.json'
            if (-not (Test-SamePath $Report.DataFile $expected)) {
                [void]$problems.Add("路线报告的正式数据路径不是本轮副本：$($Report.DataFile)")
            }
        }
        'SpeechCheck' {
            if (-not (Test-SamePath $Report.RepoRoot (Join-Path $CopyRoot ''))) {
                [void]$problems.Add("语音报告的仓库根目录不是本轮副本：$($Report.RepoRoot)")
            }
            if (-not (Test-SamePath $Report.ToolDir (Join-Path $CopyRoot 'tools\SpeechCheck'))) {
                [void]$problems.Add("语音报告的工具目录不是本轮副本：$($Report.ToolDir)")
            }
            if (-not (Test-SamePath $Report.SourceFile (Join-Path $CopyRoot 'csharp\WkAccess\A11y\PassiveSpeech.cs'))) {
                [void]$problems.Add("语音报告的正式源码路径不是本轮副本：$($Report.SourceFile)")
            }
        }
        'LifecycleCheck' {
            if (-not (Test-SamePath $Report.RepoRoot (Join-Path $CopyRoot ''))) {
                [void]$problems.Add("卸载与调度器报告的仓库根目录不是本轮副本：$($Report.RepoRoot)")
            }
            if (-not (Test-SamePath $Report.ToolDir (Join-Path $CopyRoot 'tools\LifecycleCheck'))) {
                [void]$problems.Add("卸载与调度器报告的工具目录不是本轮副本：$($Report.ToolDir)")
            }
        }
        'TeleportCheck' {
            if (-not (Test-SamePath $Report.RepoRoot (Join-Path $CopyRoot ''))) {
                [void]$problems.Add("传送报告的仓库根目录不是本轮副本：$($Report.RepoRoot)")
            }
            if (-not (Test-SamePath $Report.ToolDir (Join-Path $CopyRoot 'tools\TeleportCheck'))) {
                [void]$problems.Add("传送报告的工具目录不是本轮副本：$($Report.ToolDir)")
            }
            if (-not (Test-SamePath $Report.SourceFile (Join-Path $CopyRoot 'csharp\WkAccess\BM\Navigation\TeleportHelper.cs'))) {
                [void]$problems.Add("传送报告的正式源码路径不是本轮副本：$($Report.SourceFile)")
            }
        }
    }

    return [pscustomobject]@{
        Ok = ($problems.Count -eq 0)
        Problems = @($problems.ToArray())
    }
}

function Get-ReportSignature {
    param($Report)

    switch ($Report.Kind) {
        'RouteCheck' {
            $known = @($Report.KnownIssues | Sort-Object Identity, Index, Name | ForEach-Object { "$($_.Identity)|$($_.Index)|$($_.Name)" }) -join ';'
            $new = @($Report.NewIssues | Sort-Object Index, Name | ForEach-Object { "$($_.Index)|$($_.Name)" }) -join ';'
            return @(
                "Exit=$($Report.ExitCode)",
                "Raw=$($Report.RawCount)",
                "Loaded=$($Report.LoadedCount)",
                "Unloaded=$($Report.UnloadedCount)",
                "Failed=$($Report.FailedCount)",
                "Known=$($Report.KnownCount)",
                "New=$($Report.NewCount)",
                "Warnings=$($Report.WarningCount)",
                "KnownRoutes=$known",
                "NewRoutes=$new",
                "Forward=$($Report.ForwardTested)/$($Report.ForwardSuccess)/$($Report.ForwardFailure)",
                "Reverse=$($Report.ReverseTested)/$($Report.ReverseSuccess)/$($Report.ReverseFailure)",
                "OneWay=$($Report.OneWayCount)/$($Report.OneWayForwardSuccess)/$($Report.OneWayForwardTotal)/$($Report.OneWayReverseReject)/$($Report.OneWayReverseTotal)/$($Report.OneWayLibrarySafe)/$($Report.OneWayLibraryTotal)",
                "Boundary=$($Report.BoundaryTotal)/$($Report.BoundaryPass)/$($Report.BoundaryFail)"
            ) -join "`n"
        }
        'SpeechCheck' {
            $scenarios = @($Report.ScenarioResults | Sort-Object Id | ForEach-Object { "$($_.Id)=$($_.Status)" }) -join ';'
            $known = @($Report.KnownIssues | Sort-Object Id | ForEach-Object { $_.Id }) -join ';'
            $new = @($Report.NewIssues | Sort-Object Identity | ForEach-Object { $_.Identity }) -join ';'
            return @(
                "Exit=$($Report.ExitCode)",
                "Scenarios=$($Report.ScenarioExecuted)/$($Report.ScenarioTotal)",
                "KnownCount=$($Report.KnownCount)",
                "NewCount=$($Report.NewCount)",
                "Unexecuted=$($Report.UnexecutedCount)",
                "ScenarioStatus=$scenarios",
                "Known=$known",
                "New=$new"
            ) -join "`n"
        }
        'LifecycleCheck' {
            $scenarios = @($Report.ScenarioResults | Sort-Object Id | ForEach-Object { "$($_.Id)=$($_.Status)" }) -join ';'
            $known = @($Report.KnownIssues | Sort-Object Id | ForEach-Object { $_.Id }) -join ';'
            $new = @($Report.NewIssues | Sort-Object Identity | ForEach-Object { $_.Identity }) -join ';'
            return @(
                "Exit=$($Report.ExitCode)",
                "Scenarios=$($Report.ScenarioExecuted)/$($Report.ScenarioTotal)",
                "Healthy=$($Report.HealthyCount)",
                "KnownCount=$($Report.KnownCount)",
                "KnownScenarios=$($Report.KnownScenarioCount)",
                "NewCount=$($Report.NewCount)",
                "NewScenarios=$($Report.NewScenarioCount)",
                "Unexecuted=$($Report.UnexecutedCount)",
                "ScenarioStatus=$scenarios",
                "Known=$known",
                "New=$new"
            ) -join "`n"
        }
        'TeleportCheck' {
            $scenarios = @($Report.ScenarioResults | Sort-Object Id | ForEach-Object { "$($_.Id)=$($_.Status)" }) -join ';'
            $new = @($Report.NewIssues | Sort-Object Identity | ForEach-Object { $_.Identity }) -join ';'
            return @(
                "Exit=$($Report.ExitCode)",
                "Scenarios=$($Report.ScenarioExecuted)/$($Report.ScenarioTotal)",
                "Healthy=$($Report.HealthyCount)",
                "KnownCount=$($Report.KnownCount)",
                "NewCount=$($Report.NewCount)",
                "Unexecuted=$($Report.UnexecutedCount)",
                "ScenarioStatus=$scenarios",
                "New=$new"
            ) -join "`n"
        }
        default { return '' }
    }
}

function Get-FormalPairAssessment {
    param([string]$Tool, $First, $Second, [string]$CopyRoot)

    $problems = New-Object System.Collections.ArrayList
    foreach ($problem in @($First.Problems)) { [void]$problems.Add("第 1 份正式报告：$problem") }
    foreach ($problem in @($Second.Problems)) { [void]$problems.Add("第 2 份正式报告：$problem") }
    $firstIdentity = Test-FormalReportIdentity $Tool $First $CopyRoot
    $secondIdentity = Test-FormalReportIdentity $Tool $Second $CopyRoot
    foreach ($p in $firstIdentity.Problems) { [void]$problems.Add("第 1 份正式报告：$p") }
    foreach ($p in $secondIdentity.Problems) { [void]$problems.Add("第 2 份正式报告：$p") }

    $behaviorStatus = 4
    $reliable = $false
    $acceptFormal = $false
    $newIssueLabels = @()

    if (-not $First.ReadOk -or -not $Second.ReadOk) {
        [void]$problems.Add('本轮两份正式报告没有同时存在并可读。')
    }
    else {
        if (-not $First.ExitCodeKnown) { [void]$problems.Add('第 1 份正式报告没有可识别的退出码。') }
        if (-not $Second.ExitCodeKnown) { [void]$problems.Add('第 2 份正式报告没有可识别的退出码。') }
        if ($First.UnexpectedExitCode -or $Second.UnexpectedExitCode) {
            [void]$problems.Add("正式报告包含无法识别的退出码：$($First.ExitCode) 与 $($Second.ExitCode)。")
        }
        elseif ($First.ExitCodeKnown -and $Second.ExitCodeKnown -and $First.ExitCode -ne $Second.ExitCode) {
            [void]$problems.Add("两次正式报告的退出码不一致：$($First.ExitCode) 与 $($Second.ExitCode)。")
        }
        elseif ($First.ExitCodeKnown -and $Second.ExitCodeKnown -and $First.ExitCode -eq 4 -and $Second.ExitCode -eq 4) {
            [void]$problems.Add('两次正式报告均为退出状态 4（未能完成可信检查）。')
        }
        elseif ($First.Complete -and $Second.Complete -and $FirstIdentity.Ok -and $SecondIdentity.Ok -and
                $First.ExitCodeKnown -and $Second.ExitCodeKnown -and $First.ExitCode -eq $Second.ExitCode -and
                @(0, 2, 3) -contains $First.ExitCode) {
            $sig1 = Get-ReportSignature $First
            $sig2 = Get-ReportSignature $Second
            if ($sig1 -cne $sig2) {
                [void]$problems.Add('两次正式报告的关键结论、问题分类或场景状态不一致。')
            }
            else {
                $reliable = $true
                $behaviorStatus = $First.ExitCode
                $acceptFormal = (@(0, 2) -contains $First.ExitCode)
                if ($behaviorStatus -eq 3) {
                    $newIssueLabels = @($First.NewIssues | ForEach-Object { $_.Identity } | Select-Object -Unique)
                }
            }
        }
        else {
            if (-not $First.Complete) { [void]$problems.Add('第 1 份正式报告未完整执行或章节不完整。') }
            if (-not $Second.Complete) { [void]$problems.Add('第 2 份正式报告未完整执行或章节不完整。') }
        }
    }

    if ($behaviorStatus -eq 4) { $acceptFormal = $false }

    return [pscustomobject]@{
        BehaviorStatus = $behaviorStatus
        Reliable = $reliable
        AcceptFormal = $acceptFormal
        NewIssueLabels = @($newIssueLabels)
        FirstIdentity = $firstIdentity
        SecondIdentity = $secondIdentity
        Problems = @($problems.ToArray())
        FirstSignature = Get-ReportSignature $First
        SecondSignature = Get-ReportSignature $Second
    }
}

function Get-CombinedFormalStatus {
    param([int[]]$Statuses)

    if ($null -eq $Statuses -or $Statuses.Count -eq 0) { return 4 }
    foreach ($s in $Statuses) {
        if (@(0, 2, 3, 4) -notcontains $s) { return 4 }
    }
    if ($Statuses -contains 4) { return 4 }
    if ($Statuses -contains 3) { return 3 }
    if ($Statuses -contains 2) { return 2 }
    return 0
}

function Get-StatusDescription {
    param([int]$Status)
    if ($script:FormalStatusDescriptions.ContainsKey($Status)) { return $script:FormalStatusDescriptions[$Status] }
    return '状态未知'
}

function Get-CheckRowCounts {
    param([string[]]$Lines, [int]$Start, [int]$End)

    $pass = 0
    $fail = 0
    $failedRows = New-Object System.Collections.ArrayList
    if ($Start -lt 0) { $Start = 0 }
    if ($End -gt $Lines.Count) { $End = $Lines.Count }
    for ($i = $Start; $i -lt $End; $i++) {
        if ($Lines[$i] -match '^通过：') { $pass++ }
        elseif ($Lines[$i] -match '^未通过：') {
            $fail++
            [void]$failedRows.Add($Lines[$i])
        }
    }
    return [pscustomobject]@{
        Pass = $pass
        Fail = $fail
        FailedRows = @($failedRows.ToArray())
    }
}

function Get-SummaryReport {
    param([string]$Tool, [string]$Path, [string]$ExpectedRepoRoot, [string]$ExpectedToolDir, $ActualExitCode)

    $titles = @{
        'RouteCheck' = 'RouteCheck 验证记录'
        'SpeechCheck' = 'SpeechCheck 验证记录'
        'LifecycleCheck' = 'LifecycleCheck 验证记录'
        'TeleportCheck' = 'TeleportCheck 验证记录'
    }
    $result = [pscustomobject]@{
        Kind = $Tool
        Path = $Path
        ReadOk = $false
        TitleOk = $false
        RepoRoot = ''
        RepoRootOk = $false
        ToolDir = ''
        ToolDirOk = $true
        ToolState = ''
        ToolStatePassed = $false
        ToolCheckPassCount = 0
        ToolCheckFailCount = 0
        FormalCheckPassCount = 0
        FormalCheckFailCount = 0
        FailedToolRows = @()
        FailedFormalRows = @()
        StatedToolPassCount = $null
        StatedToolFailCount = $null
        StatedToolTotalCount = $null
        FinalState = ''
        FinalPassed = $false
        RecordedExitCode = $null
        RecordedExitMatchesActual = $false
        FinalExitConsistent = $false
        FormalState = ''
        FormalStatePassed = $false
        ReportedFormalStatus = $null
        InconsistencyProblems = @()
        AllGood = $false
    }

    $read = Read-TextFileSafe $Path
    if (-not $read.Ok) {
        $result.InconsistencyProblems = @("自测汇总无法读取：$($read.Error)")
        return $result
    }
    $result.ReadOk = $true
    $lines = @($read.Text -split '\r?\n')
    $problems = New-Object System.Collections.ArrayList

    if ($lines.Count -gt 0 -and $lines[0].TrimStart([char]0xFEFF).Trim() -ceq $titles[$Tool]) {
        $result.TitleOk = $true
    }
    else {
        [void]$problems.Add("自测汇总标题不正确：$($lines[0])")
    }

    $result.RepoRoot = Get-LineValue $lines '仓库根目录：'
    if ($null -eq $result.RepoRoot) { $result.RepoRoot = '' }
    if ($null -ne $ExpectedRepoRoot -and $ExpectedRepoRoot -ne '' -and (Test-SamePath $result.RepoRoot $ExpectedRepoRoot)) {
        $result.RepoRootOk = $true
    }
    else {
        [void]$problems.Add("自测汇总的仓库根目录不是本轮副本：$($result.RepoRoot)")
    }

    $result.ToolDir = Get-LineValue $lines '工具目录：'
    if ($null -eq $result.ToolDir) { $result.ToolDir = '' }
    if ($null -ne $ExpectedToolDir -and $ExpectedToolDir -ne '' -and $result.ToolDir -ne '') {
        if (-not (Test-SamePath $result.ToolDir $ExpectedToolDir)) {
            $result.ToolDirOk = $false
            [void]$problems.Add("自测汇总的工具目录不是本轮副本：$($result.ToolDir)")
        }
    }
    elseif ($null -ne $ExpectedToolDir -and $ExpectedToolDir -ne '' -and $Tool -in @('SpeechCheck', 'LifecycleCheck', 'TeleportCheck')) {
        $result.ToolDirOk = $false
        [void]$problems.Add('自测汇总缺少工具目录。')
    }

    $toolHeading = Find-LineIndexExact $lines '工具自身测试结果：'
    $formalHeadingName = if ($Tool -eq 'RouteCheck') { '正式路线数据检查结果：' } else { '正式检查结果：' }
    $formalHeading = Find-LineIndexExact $lines $formalHeadingName
    if ($toolHeading -lt 0) { [void]$problems.Add('自测汇总缺少工具自身测试结果章节。') }
    if ($formalHeading -lt 0) { [void]$problems.Add('自测汇总缺少正式检查结果章节。') }

    if ($toolHeading -ge 0) {
        $toolEnd = if ($formalHeading -gt $toolHeading) { $formalHeading } else { $lines.Count }
        $toolCounts = Get-CheckRowCounts $lines ($toolHeading + 1) $toolEnd
        $result.ToolCheckPassCount = $toolCounts.Pass
        $result.ToolCheckFailCount = $toolCounts.Fail
        $result.FailedToolRows = @($toolCounts.FailedRows)
    }
    if ($formalHeading -ge 0) {
        $formalEnd = $lines.Count
        for ($i = $formalHeading + 1; $i -lt $lines.Count; $i++) {
            if ($lines[$i] -match '^(工具自身测试状态：|正式逻辑健康结果：|最终验收状态：)') {
                $formalEnd = $i
                break
            }
        }
        $formalCounts = Get-CheckRowCounts $lines ($formalHeading + 1) $formalEnd
        $result.FormalCheckPassCount = $formalCounts.Pass
        $result.FormalCheckFailCount = $formalCounts.Fail
        $result.FailedFormalRows = @($formalCounts.FailedRows)
    }

    if ($result.ToolCheckPassCount -eq 0 -and $result.ToolCheckFailCount -eq 0) {
        [void]$problems.Add('自测汇总的工具自身测试结果中没有检查行。')
    }
    if ($result.FormalCheckPassCount -eq 0 -and $result.FormalCheckFailCount -eq 0) {
        [void]$problems.Add('自测汇总的正式检查结果中没有检查行。')
    }

    $toolState = Get-LineValue $lines '工具自身测试状态：'
    if ($null -eq $toolState) {
        $result.ToolState = '未找到'
        [void]$problems.Add('自测汇总缺少工具自身测试状态。')
    }
    else {
        $result.ToolState = $toolState
        $result.ToolStatePassed = ($toolState -match '^通过(?:\s*（|$)')
        if ($toolState -match '通过\s+(\d+)\s+项，失败\s+(\d+)\s+项，总数\s+(\d+)\s+项') {
            $result.StatedToolPassCount = [int]$Matches[1]
            $result.StatedToolFailCount = [int]$Matches[2]
            $result.StatedToolTotalCount = [int]$Matches[3]
            if ($result.StatedToolPassCount -ne $result.ToolCheckPassCount -or
                $result.StatedToolFailCount -ne $result.ToolCheckFailCount -or
                $result.StatedToolTotalCount -ne ($result.ToolCheckPassCount + $result.ToolCheckFailCount)) {
                [void]$problems.Add('自测汇总记录的工具检查数量与逐行统计不一致。')
            }
        }
    }

    $finalState = Get-LineValue $lines '最终验收状态：'
    if ($null -eq $finalState) {
        $result.FinalState = '未找到'
        [void]$problems.Add('自测汇总缺少最终验收状态。')
    }
    else {
        $result.FinalState = $finalState
        $result.FinalPassed = ($finalState -match '^通过$')
    }

    Test-ReportFields $lines @('仓库根目录：','工具自身测试状态：','最终验收状态：','本脚本自身退出状态：','工具自身测试结果：',$formalHeadingName) $problems
    $recordedExit = Get-RegexValue $read.Text '(?m)^本脚本自身退出状态：(\d+)[ \t]*$'
    if ($null -eq $recordedExit) {
        [void]$problems.Add('自测汇总缺少自身退出状态。')
    }
    else {
        $result.RecordedExitCode = [int]$recordedExit
        if ($null -ne $ActualExitCode -and [int]$ActualExitCode -eq [int]$recordedExit) {
            $result.RecordedExitMatchesActual = $true
        }
        else {
            [void]$problems.Add("自测汇总记录的退出状态 $recordedExit 与实际退出码 $ActualExitCode 不一致。")
        }
    }

    if ($null -ne $ActualExitCode) {
        if ($result.FinalPassed -and [int]$ActualExitCode -ne 0) {
            [void]$problems.Add("自测汇总声称最终验收通过，但实际退出码为 $ActualExitCode。")
        }
        elseif ((-not $result.FinalPassed) -and [int]$ActualExitCode -eq 0) {
            [void]$problems.Add('自测汇总声称最终验收未通过，但实际退出码为 0。')
        }
        else { $result.FinalExitConsistent = $true }
    }

    if ($Tool -eq 'RouteCheck') {
        Test-ReportFields $lines @('正式路线数据检查状态：') $problems
        $formalState = Get-LineValue $lines '正式路线数据检查状态：'
        if ($null -eq $formalState) {
            [void]$problems.Add('路线自测汇总缺少正式路线数据检查状态。')
        }
        else {
            $result.FormalState = $formalState
            $result.FormalStatePassed = ($formalState -match '^通过')
            if (-not $result.FormalStatePassed) {
                [void]$problems.Add('路线自测汇总显示正式路线数据检查未通过。')
            }
        }
    }
    else {
        Test-ReportFields $lines @('工具目录：','正式逻辑健康结果：') $problems
        $healthLine = Get-LineValue $lines '正式逻辑健康结果：'
        if ($null -ne $healthLine) {
            $result.FormalState = $healthLine
            $m = [regex]::Match($healthLine, '主程序退出\s+(\d+)')
            if ($m.Success) { $result.ReportedFormalStatus = [int]$m.Groups[1].Value }
            if (-not $m.Success -or $result.ReportedFormalStatus -notin 0,2,3,4) {
                [void]$problems.Add('自测汇总中的正式逻辑健康结果无法识别。')
            }
        }
    }

    if (-not $result.ToolStatePassed) {
        [void]$problems.Add("自测汇总的工具自身测试状态不是通过：$($result.ToolState)")
    }
    if ($result.ToolCheckFailCount -gt 0) {
        [void]$problems.Add("自测汇总中工具自身测试有 $($result.ToolCheckFailCount) 行未通过。")
    }
    if ($result.FormalCheckFailCount -gt 0) {
        [void]$problems.Add("自测汇总中正式检查有 $($result.FormalCheckFailCount) 行未通过。")
    }
    if (-not $result.FinalPassed) {
        [void]$problems.Add("自测汇总的最终验收状态不是通过：$($result.FinalState)")
    }
    if (-not $result.RecordedExitMatchesActual) {
        [void]$problems.Add('自测汇总记录的自身退出状态与实际不一致。')
    }

    $result.InconsistencyProblems = @($problems.ToArray())
    $result.AllGood = ($result.TitleOk -and $result.RepoRootOk -and $result.ToolDirOk -and
        $result.ToolStatePassed -and $result.ToolCheckFailCount -eq 0 -and $result.FormalCheckFailCount -eq 0 -and
        $result.ToolCheckPassCount -gt 0 -and $result.FormalCheckPassCount -gt 0 -and
        $result.FinalPassed -and $result.RecordedExitMatchesActual -and $result.FinalExitConsistent -and
        $result.InconsistencyProblems.Count -eq 0)

    return $result
}
