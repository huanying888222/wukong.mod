$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$OutputEncoding = New-Object System.Text.UTF8Encoding($false)

# LifecycleCheck 工具自身验证脚本。
# 结果写入 tools\LifecycleCheck\reports\verification\；临时副本只放在系统临时目录。
# 正式模组源码在所有副本实验前后保持只读；脚本在结束时只清理自己创建的临时目录。

$script:toolChecks = New-Object System.Collections.ArrayList
$script:formalChecks = New-Object System.Collections.ArrayList
$script:blockedChecks = New-Object System.Collections.ArrayList
$script:createdRoots = New-Object System.Collections.ArrayList
$script:baselineAccepted = $false
$script:baselineH01Known = $false
$script:baselineT03Known = $false
$script:formal1 = $null
$script:formal2 = $null

$toolDir = Split-Path -Parent $PSScriptRoot
$repoRoot = (Resolve-Path (Join-Path $toolDir '..\..')).Path
$project = Join-Path $toolDir 'LifecycleCheck.csproj'
$dll = Join-Path $toolDir 'bin\Release\net8.0\LifecycleCheck.dll'
$reportsDir = Join-Path $toolDir 'reports'
$verifyDir = Join-Path $reportsDir 'verification'

if ($env:LIFECYCLECHECK_HARMONY_DLL) {
    $harmonyDll = $env:LIFECYCLECHECK_HARMONY_DLL
} else {
    $harmonyDll = Join-Path $env:USERPROFILE '.nuget\packages\lib.harmony\2.3.3\lib\net8.0\0Harmony.dll'
}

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

function Get-Sha256([string]$Path) {
    $hash = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($hash.ComputeHash([IO.File]::ReadAllBytes($Path))).Replace('-', '') }
    finally { $hash.Dispose() }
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

function Invoke-CmdBat([string]$Bat, [string]$LogPath) {
    $previous = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $lines = & cmd.exe /c "`"$Bat`"" 2>&1
        $code = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previous }
    $text = ($lines | Out-String)
    if ($LogPath) { Write-Utf8 $LogPath $text $false }
    return [pscustomobject]@{ Code = $code; Output = $text }
}

function Add-ToolCheck([string]$Name, [bool]$Ok, [string]$Detail) {
    [void]$script:toolChecks.Add([pscustomobject]@{ Name = $Name; Ok = $Ok; Detail = $Detail })
}

function Add-InjectionCheck([string]$Name, [bool]$Ok, [string]$Detail) {
    if (-not $Ok -and -not $script:baselineAccepted) {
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
    # 忽略检查时间和带“动态：”前缀的时间、线程编号、精确回调次数、原始事件。
    $kept = @($lines | Where-Object { $_ -notmatch '^检查时间：' -and $_ -notmatch '^\s*动态：' })
    return ($kept -join "`n")
}

function Get-Section([string]$Text, [string]$Start, [string]$End) {
    $t = $Text -replace "`r`n", "`n"
    $pattern = [regex]::Escape($Start) + "\n(.*?)\n\n" + [regex]::Escape($End)
    $m = [regex]::Match($t, $pattern, [System.Text.RegularExpressions.RegexOptions]::Singleline)
    if ($m.Success) { return $m.Groups[1].Value }
    return ''
}

function Get-KnownSection([string]$Text) {
    return Get-Section $Text '已知问题（已复现）：' '新增问题：'
}

function Get-NewSection([string]$Text) {
    return Get-Section $Text '新增问题：' '未执行项：'
}

function Get-UnexecutedSection([string]$Text) {
    return Get-Section $Text '未执行项：' '已知问题登记：'
}

function Test-ScenarioLines([string]$Text) {
    $t = $Text -replace "`r`n", "`n"
    $ids = @('H01', 'H02', 'T01', 'T02', 'T03', 'T04', 'T05')
    foreach ($id in $ids) {
        if ($t -notmatch ("(?m)^" + $id + "：(通过|已知问题|新增异常|已知问题\+新增异常|未完成)\r?$")) { return $false }
    }
    return $true
}

function Test-FormalConclusion([int]$Code, [string]$Text) {
    $t = $Text -replace "`r`n", "`n"
    if ($t -notmatch ("(?m)^退出码：" + $Code + "（")) { return $false }
    if ($Code -eq 4) {
        if ($t -match '工具无法完成验证：') { return $true }
        $unexec4 = (Get-UnexecutedSection $Text).Trim()
        return ($unexec4 -ne '' -and $unexec4 -ne '无')
    }
    if (-not (Test-ScenarioLines $Text)) { return $false }
    $known = (Get-KnownSection $Text).Trim()
    $new = (Get-NewSection $Text).Trim()
    $unexec = (Get-UnexecutedSection $Text).Trim()
    if ($known -eq '' -or $new -eq '' -or $unexec -eq '') { return $false }
    if ($unexec -ne '无') { return $false }
    if ($Code -eq 0) { return ($known -eq '无' -and $new -eq '无') }
    if ($Code -eq 2) { return ($known -ne '无' -and $new -eq '无') }
    if ($Code -eq 3) { return ($new -ne '无') }
    return $false
}

function Get-Count([string]$Text, [string]$Label) {
    $m = [regex]::Matches($Text, '(\d+)\s*' + [regex]::Escape($Label))
    if ($m.Count -eq 0) { return -1 }
    return [int]$m[$m.Count - 1].Groups[1].Value
}

function New-MinimalCopy([string]$Name) {
    $root = Join-Path $env:TEMP ("LifecycleCheck-selftest-" + $Name + "-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
    $tool = Join-Path $root 'tools\LifecycleCheck'
    $sourceRoot = Join-Path $root 'csharp\WkAccess'
    $sourceTick = Join-Path $sourceRoot 'A11yMod'
    $sourcePatch = Join-Path $sourceTick 'Patches'
    [System.IO.Directory]::CreateDirectory($tool) | Out-Null
    [System.IO.Directory]::CreateDirectory($sourceTick) | Out-Null
    [System.IO.Directory]::CreateDirectory($sourcePatch) | Out-Null
    [System.IO.Directory]::CreateDirectory((Join-Path $tool 'SourceGen')) | Out-Null

    Get-ChildItem -LiteralPath $toolDir -File -Force | Where-Object {
        $_.Extension -in @('.cs', '.csproj') -or $_.Name -in @('known-issues.json', 'run.bat')
    } | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $tool -Force }
    Get-ChildItem -LiteralPath (Join-Path $toolDir 'SourceGen') -File -Force | Where-Object {
        $_.Extension -in @('.cs', '.csproj')
    } | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $tool 'SourceGen') -Force }
    Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\ModMain.cs') -Destination $sourceRoot -Force
    Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\BuildInfo.cs') -Destination $sourceRoot -Force
    Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\A11yMod\GameFrameTick.cs') -Destination $sourceTick -Force
    Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\A11yMod\Patches\GameFrameTickPatch.cs') -Destination $sourcePatch -Force
    [void]$script:createdRoots.Add($root)
    return [pscustomobject]@{
        Root = $root
        Tool = $tool
        Dll = (Join-Path $tool 'bin\Release\net8.0\LifecycleCheck.dll')
        Project = (Join-Path $tool 'LifecycleCheck.csproj')
        ModMain = (Join-Path $sourceRoot 'ModMain.cs')
        BuildInfo = (Join-Path $sourceRoot 'BuildInfo.cs')
        GameFrameTick = (Join-Path $sourceTick 'GameFrameTick.cs')
        Patch = (Join-Path $sourcePatch 'GameFrameTickPatch.cs')
    }
}

function Remove-TempRoots {
    $tempBase = [System.IO.Path]::GetFullPath($env:TEMP)
    foreach ($root in $script:createdRoots) {
        if ([string]::IsNullOrEmpty($root)) { continue }
        $full = [System.IO.Path]::GetFullPath($root)
        if (-not $full.StartsWith($tempBase, [System.StringComparison]::OrdinalIgnoreCase)) { continue }
        if ([IO.Path]::GetDirectoryName($full) -ne $tempBase.TrimEnd('\') -or
            [IO.Path]::GetFileName($full) -notlike 'LifecycleCheck-selftest-*') { continue }
        if (Test-Path -LiteralPath $full) {
            Remove-Item -LiteralPath $full -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
}

function Build-Copy($Copy, [string]$Tag) {
    $log = Join-Path $verifyDir ("fault-" + $Tag + "-build.console.txt")
    if (Test-Path -LiteralPath $Copy.Dll) { Remove-Item -LiteralPath $Copy.Dll -Force }
    $build = Invoke-Dotnet @('build', $Copy.Project, '-c', 'Release', '--nologo', '-v', 'minimal') $log
    $ok = ($build.Code -eq 0) -and (Test-Path -LiteralPath $Copy.Dll)
    Add-ToolCheck ("临时副本构建（" + $Tag + "）") $ok ("退出状态 " + $build.Code + "，日志 fault-" + $Tag + "-build.console.txt")
    return $ok
}

function Copy-ReportFile([string]$Root, [string]$RelativePath, [string]$Source) {
    $fullRoot = [IO.Path]::GetFullPath($Root).TrimEnd('\')
    $path = $fullRoot
    foreach ($part in $RelativePath.Split([char[]]'\/')) {
        if ($part -in @('', '.', '..') -or $part.Contains(':') -or $part -match '[. ]$') {
            throw "报告路径无效：$RelativePath"
        }
        $path = Join-Path $path $part
        if ((Test-Path -LiteralPath $path) -and
            ((Get-Item -Force -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "拒绝通过联接或符号链接复制报告：$path"
        }
    }
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
    # 删除本目录下的旧文件名再新建，避免 Copy-Item -Force 原地截断外部硬链接。
    [IO.File]::Delete($path)
    [IO.File]::Copy($Source, $path, $false)
}

function Copy-ReportsToVerify($Copy, [string]$Tag) {
    $src = Join-Path $Copy.Tool 'reports'
    if (-not (Test-Path -LiteralPath $src)) { return }
    $srcFull = (Resolve-Path -LiteralPath $src).Path.TrimEnd('\')
    foreach ($file in Get-ChildItem -LiteralPath $src -File -Recurse -Force) {
        $rel = $file.FullName.Substring($srcFull.Length).TrimStart('\', '/')
        Copy-ReportFile $verifyDir ("fault-" + $Tag + "-reports\" + $rel) $file.FullName
    }
}

function Invoke-CopyTool($Copy, [string]$Tag) {
    $log = Join-Path $verifyDir ("fault-" + $Tag + "-run.console.txt")
    $r = Invoke-Dotnet @($Copy.Dll) $log
    $reportPath = Join-Path $Copy.Tool 'reports\生命周期检查报告.txt'
    $text = ''
    if (Test-Path -LiteralPath $reportPath) {
        $text = Read-Text $reportPath
        Write-Utf8 (Join-Path $verifyDir ("fault-" + $Tag + ".txt")) $text $true
    }
    Copy-ReportsToVerify $Copy $Tag
    return [pscustomobject]@{ Code = $r.Code; Text = $text; Output = $r.Output }
}

function Invoke-CopyDllWithArgs($Copy, [string]$Tag, [string[]]$Arguments) {
    $log = Join-Path $verifyDir ("fault-" + $Tag + ".console.txt")
    return Invoke-Dotnet (@($Copy.Dll) + $Arguments) $log
}

function Set-TextFile([string]$Path, [string]$Text) {
    Write-Utf8 $Path $Text $false
}

function Get-NewLine([string]$Text) {
    if ($Text.Contains("`r`n")) { return "`r`n" }
    return "`n"
}

# 使用 Roslyn 给出的 UTF-16 位置，避免误改 Init、注释或多行调用。
function Get-UnloadSpan($Copy) {
    $manifest = Read-Text (Join-Path $toolDir 'obj\Release\net8.0\LifecycleGenerated\ExtractionManifest.txt')
    $span = [regex]::Match($manifest, '(?m)^DeInit\.UnpatchAll\.Span=(\d+),(\d+)\r?$')
    if (-not $span.Success -or -not $manifest.Contains('ModMain.cs SHA256=' + (Get-Sha256 $Copy.ModMain))) {
        throw '无法用构建清单定位副本中真实的 DeInit 卸载语句'
    }
    return [pscustomobject]@{ Start = [int]$span.Groups[1].Value; Length = [int]$span.Groups[2].Value }
}

function Set-DeInitUnloadScoped($Copy) {
    $src = Read-Text $Copy.ModMain
    $span = Get-UnloadSpan $Copy
    Set-TextFile $Copy.ModMain ($src.Remove($span.Start, $span.Length).Insert($span.Start, '_harmony.UnpatchAll(HarmonyId);'))
    return $true
}

function Set-StopPumpFixed($Copy) {
    $src = Read-Text $Copy.GameFrameTick
    $pattern = '(public static void StopPump\(\)\s*\{\s*)(_pumpRunning = false;)'
    $count = ([regex]::Matches($src, $pattern)).Count
    if ($count -ne 1) { return $false }
    $new = [regex]::Replace($src, $pattern, '${1}_driverStarted = false; ${2}')
    Set-TextFile $Copy.GameFrameTick $new
    return ($new -match '_driverStarted = false;\s+_pumpRunning = false;')
}

function Set-NoiseAndInitNoArg($Copy) {
    $src = Read-Text $Copy.ModMain
    $nl = Get-NewLine $src
    $span = Get-UnloadSpan $Copy
    $noise = '        // 注释里写 _harmony.UnpatchAll(); 不应被当成执行' + $nl +
             '        _ = "_harmony.UnpatchAll();";' + $nl +
             '#if !WKA_STABLE' + $nl +
             '        _harmony.UnpatchAll();' + $nl +
             '#endif' + $nl +
             '        _harmony' + $nl +
             '            /* 多行排版 */' + $nl +
             '            .UnpatchAll(' + $nl +
             '            );'
    $src = $src.Remove($span.Start, $span.Length).Insert($span.Start, $noise)
    $scoped = '_harmony.UnpatchAll(HarmonyId);'
    if (([regex]::Matches($src, [regex]::Escape($scoped))).Count -ne 1) { return $false }
    $src = $src.Replace($scoped, '_harmony.UnpatchAll();')
    Set-TextFile $Copy.ModMain $src
    return $true
}

function Set-DeInitCallCommentOnly($Copy) {
    $src = Read-Text $Copy.ModMain
    $nl = Get-NewLine $src
    $noise = '        // 注释里写 _harmony.UnpatchAll(); 不应被当成执行' + $nl +
             '        _ = "_harmony.UnpatchAll();";' + $nl +
             '#if !WKA_STABLE' + $nl +
             '        _harmony.UnpatchAll();' + $nl +
             '#endif' + $nl +
             '        _harmony' + $nl +
             '            /* 多行排版 */' + $nl +
             '            .UnpatchAll(' + $nl +
             '            );'
    $comment = '        // 注释里写 _harmony.UnpatchAll(); 不应被当成执行' + $nl +
               '        _ = "_harmony.UnpatchAll();";' + $nl +
               '#if !WKA_STABLE' + $nl +
               '        _harmony.UnpatchAll();' + $nl +
               '#endif' + $nl +
               '        // _harmony' + $nl +
               '        //     .UnpatchAll();'
    if (([regex]::Matches($src, [regex]::Escape($noise))).Count -ne 1) { return $false }
    Set-TextFile $Copy.ModMain ($src.Replace($noise, $comment))
    return $true
}

function Set-DuplicateCallback($Copy) {
    $src = Read-Text $Copy.GameFrameTick
    $old = 'e.Callback();'
    if (([regex]::Matches($src, [regex]::Escape($old))).Count -ne 1) { return $false }
    $new = $src.Replace($old, 'e.Callback(); e.Callback();')
    Set-TextFile $Copy.GameFrameTick $new
    return (([regex]::Matches($new, [regex]::Escape('e.Callback(); e.Callback();'))).Count -eq 1)
}

function Set-RemoveT05ReentryGuard($Copy) {
    $src = Read-Text $Copy.GameFrameTick
    $old = 'if (Interlocked.CompareExchange(ref e.Executing, 1, 0) != 0) continue;'
    if (([regex]::Matches($src, [regex]::Escape($old))).Count -ne 1) { return $false }
    $new = $src.Replace($old, '// LifecycleCheck selftest: per-entry reentry guard removed')
    Set-TextFile $Copy.GameFrameTick $new
    return (([regex]::Matches($new, [regex]::Escape($old))).Count -eq 0)
}

function Set-ChildNoResult($Copy) {
    $src = Read-Text (Join-Path $Copy.Tool 'Program.cs')
    $nl = Get-NewLine $src
    $old = '        int exitCode = 0;'
    if (([regex]::Matches($src, [regex]::Escape($old))).Count -ne 1) { return $false }
    $new = $src.Replace($old, '        if (key.Length > 0) return 0;' + $nl + '        int exitCode = 0;')
    Set-TextFile (Join-Path $Copy.Tool 'Program.cs') $new
    return $true
}

function Set-MissingT04($Copy) {
    $path = Join-Path $Copy.Tool 'ScenarioCatalog.cs'
    $src = Read-Text $path
    $pattern = 'public static readonly IReadOnlyList<ChildJob> Jobs = All(\s*\.Select\()'
    if (([regex]::Matches($src, $pattern)).Count -ne 1) { return $false }
    $new = [regex]::Replace($src, $pattern, 'public static readonly IReadOnlyList<ChildJob> Jobs = All.Where(s => s.Id != "T04")${1}')
    Set-TextFile $path $new
    return ($new -match 'All\.Where\(s => s\.Id != "T04"\)')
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
    $health = ''
    if ($formalCode -eq 0) {
        $health = '全部健康（主程序退出 0）'
    } elseif ($formalCode -eq 2) {
        $knownText = ''
        foreach ($item in @($script:formal1, $script:formal2)) {
            if ($null -eq $item) { continue }
            $known = Get-KnownSection $item.Output
            $ids = [regex]::Matches($known, '(LC-[A-Z0-9-]+)（[A-Z0-9]+）') | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique
            $knownText = ($ids -join '、')
        }
        $health = '存在已登记已知问题（' + $knownText + '），主程序退出 2'
    } elseif ($formalCode -eq 3) {
        $health = '存在新增异常（主程序退出 3）'
    } else {
        $health = ('工具执行失败（主程序退出 ' + $formalCode + '）')
    }

    $sb = New-Object System.Text.StringBuilder
    [void]$sb.AppendLine('LifecycleCheck 验证记录')
    [void]$sb.AppendLine('检查时间：' + (Get-Date).ToString('yyyy-MM-dd HH:mm:ss'))
    [void]$sb.AppendLine('仓库根目录：' + $repoRoot)
    [void]$sb.AppendLine('工具目录：' + $toolDir)
    [void]$sb.AppendLine('Harmony 依赖：' + $harmonyDll)
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('工具自身测试结果：')
    foreach ($c in $script:toolChecks) {
        $detailText = ''
        if ($c.Detail) { $detailText = '。' + $c.Detail }
        if ($c.Ok) { [void]$sb.AppendLine('通过：' + $c.Name + $detailText) }
        else { [void]$sb.AppendLine('未通过：' + $c.Name + '：' + $c.Detail) }
    }
    if ($script:blockedChecks.Count -gt 0) {
        [void]$sb.AppendLine('正式检查已有异常，以下副本实验受基准影响，单独列出，不计入通过或失败。')
        foreach ($blocked in $script:blockedChecks) { [void]$sb.AppendLine('无法独立判定：' + $blocked) }
    }
    $toolState = '未通过'
    if ($toolOk) { $toolState = '通过' }
    elseif ($toolFail -eq 0 -and $script:blockedChecks.Count -gt 0) { $toolState = '未完成' }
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
    [void]$sb.AppendLine('说明：工具自身测试全部通过、七个场景完整执行且两次正式检查结果一致并都返回 0 或 2 时脚本才退出 0；')
    [void]$sb.AppendLine('正式检查返回 3 或 4 时脚本必须非零。当前基线预计七个场景全部通过；已知问题定义继续保留，不把必须检出已知问题写成成功条件。')
    [void]$sb.AppendLine('临时故障实验只修改本次创建的临时副本，运行结束后仅清理这些临时目录。')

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

Add-ToolCheck 'Harmony 2.3.3 net8.0 依赖存在' (Test-Path -LiteralPath $harmonyDll) $harmonyDll

try {
    if (Test-Path -LiteralPath $dll) { Remove-Item -LiteralPath $dll -Force }
    $build = Invoke-Dotnet @('build', $project, '-c', 'Release', '--nologo', '-v', 'minimal') (Join-Path $verifyDir '00-build.console.txt')
    $warnings = Get-Count $build.Output '个警告'
    $errors = Get-Count $build.Output '个错误'
    $buildOk = ($build.Code -eq 0) -and (Test-Path -LiteralPath $dll)
    Add-ToolCheck '源码链接编译与构建' ($buildOk -and $warnings -eq 0 -and $errors -eq 0) `
        ("退出状态 " + $build.Code + "，警告 " + $warnings + "，错误 " + $errors + "，构建日志 00-build.console.txt")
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
        Add-FormalCheck '第一次七个验收点均已完成' $false '未运行'
        Add-FormalCheck '第二次七个验收点均已完成' $false '未运行'
        Add-FormalCheck '正式检查结论与退出码一致' $false '未运行'
        Add-FormalCheck '两次正式检查结论一致（忽略检查时间和动态记录）' $false '未运行'
        Add-FormalCheck '正式报告包含结论摘要与全部场景明细章节' $false '未运行'
    } else {
        $t1 = ''
        $t2 = ''
        $p1 = Join-Path $verifyDir 'formal-1.txt'
        $p2 = Join-Path $verifyDir 'formal-2.txt'
        if (Test-Path -LiteralPath $p1) { $t1 = Read-Text $p1 }
        if (Test-Path -LiteralPath $p2) { $t2 = Read-Text $p2 }

        $script:baselineAccepted = (Test-FormalAccepted $script:formal1.Code) -and (Test-FormalAccepted $script:formal2.Code)
        $script:baselineH01Known = (Get-KnownSection $t1) -match 'LC-UNPATCH-OTHER（H01）'
        $script:baselineT03Known = (Get-KnownSection $t1) -match 'LC-PUMP-AFTER-STOP（T03）'
        Add-FormalCheck '正式检查完整运行两次' ((Test-ScenarioLines $t1) -and (Test-ScenarioLines $t2)) ("退出状态 " + $script:formal1.Code + " 与 " + $script:formal2.Code)
        Add-FormalCheck '正式检查第一次退出状态为 0 或 2' (Test-FormalAccepted $script:formal1.Code) ("退出状态 " + $script:formal1.Code)
        Add-FormalCheck '正式检查第二次退出状态为 0 或 2' (Test-FormalAccepted $script:formal2.Code) ("退出状态 " + $script:formal2.Code)
        Add-FormalCheck '第一次七个验收点均已完成' (Test-ScenarioLines $t1) '场景完成行检查'
        Add-FormalCheck '第二次七个验收点均已完成' (Test-ScenarioLines $t2) '场景完成行检查'
        Add-FormalCheck '正式检查结论与退出码一致' ((Test-FormalConclusion $script:formal1.Code $t1) -and (Test-FormalConclusion $script:formal2.Code $t2)) ("退出码 " + $script:formal1.Code + " 与 " + $script:formal2.Code)
        Add-FormalCheck '两次正式检查结论一致（忽略检查时间和动态记录）' ((Normalize-Report $t1) -ceq (Normalize-Report $t2)) '比较所有者、命中增量、驱动来源、先后关系、场景状态和问题分类'
        $sectionsOk = ($t1 -match '场景结果：') -and ($t1 -match '已知问题（已复现）：') `
            -and ($t1 -match '新增问题：') -and ($t1 -match '未执行项：') `
            -and ($t1 -match '退出码：') -and ($t1 -match '各场景明细：') `
            -and ($t1 -match '真实源码与替身的边界：')
        Add-FormalCheck '正式报告包含结论摘要与全部场景明细章节' $sectionsOk '章节关键字检查'
    }

    # 副本 1：注释/字符串里的无参写法与 Init 同名调用不应影响 DeInit 卸载动作
    if ($script:baselineAccepted -and $script:baselineH01Known) {
        try {
            $copy = New-MinimalCopy 'noise-init'
            $ok = Set-NoiseAndInitNoArg $copy
            Add-ToolCheck '注释/字符串与 Init 同名调用改动已写入唯一位置' $ok '写入副本'
            if ($ok -and (Build-Copy $copy 'noise-init')) {
                $sentinel = Join-Path $copy.Tool 'reports\keep-old.txt'
                Write-Utf8 $sentinel 'keep' $false
                $run = Invoke-CopyTool $copy 'noise-init'
                $h01Known = (Get-KnownSection $run.Text) -match 'LC-UNPATCH-OTHER（H01）'
                $sameKnown = ($run.Text -match '(?m)^H01：已知问题\r?$') -and $h01Known
                Add-InjectionCheck '注释/字符串中的无参写法不被执行，Init 同名调用不改 H01 卸载动作' `
                    ($run.Code -eq $script:formal1.Code -and $sameKnown) `
                    ("退出状态 " + $run.Code + "，H01已知=" + $h01Known)
                $sentinelOk = (Test-Path -LiteralPath $sentinel) -and ((Read-Text $sentinel) -eq 'keep')
                Add-ToolCheck '自测运行不递归清空副本 reports 中的旧文件' $sentinelOk 'keep-old.txt 仍存在且内容未变'

                $oldReport = Join-Path $copy.Tool 'reports\生命周期检查报告.txt'
                $oldHash = ''
                if (Test-Path -LiteralPath $oldReport) {
                    $oldHash = Get-Sha256 $oldReport
                }
                $deleted = Set-DeInitCallCommentOnly $copy
                Add-ToolCheck 'DeInit 卸载调用已改为仅保留注释' $deleted '真实调用被注释'
                if ($deleted) {
                    $bat = Invoke-CmdBat (Join-Path $copy.Tool 'run.bat') (Join-Path $verifyDir 'fault-unload-deleted-run.console.txt')
                    $newHash = ''
                    if (Test-Path -LiteralPath $oldReport) {
                        $newHash = Get-Sha256 $oldReport
                    }
                    $okDelete = ($bat.Code -eq 4) -and (-not (Test-Path -LiteralPath $copy.Dll)) `
                        -and ($oldHash -ne '') -and ($newHash -eq $oldHash) `
                        -and ($bat.Output -match '源码提取失败')
                    Add-ToolCheck '删除 DeInit 关键调用后 run.bat 拒绝构建且不运行旧 DLL' $okDelete `
                        ("run.bat 退出 " + $bat.Code + "，旧DLL存在=" + (Test-Path -LiteralPath $copy.Dll) + "，旧报告哈希未变=" + ($newHash -eq $oldHash))
                }
            }
        } catch {
            Add-ToolCheck '注释/字符串与 Init 同名调用对照' $false ('异常：' + $_.Exception.Message)
        }
    }

    # 副本 2：只把 DeInit 的无参卸载改为按 HarmonyId
    if ($script:baselineAccepted -and $script:baselineH01Known) {
        try {
            $copy = New-MinimalCopy 'scoped-unload'
            $ok = Set-DeInitUnloadScoped $copy
            Add-ToolCheck 'DeInit 卸载调用已限定为按 HarmonyId' $ok '写入副本'
            if ($ok -and (Build-Copy $copy 'scoped-unload')) {
                $run = Invoke-CopyTool $copy 'scoped-unload'
                $expected = if ($script:baselineT03Known) { 2 } else { 0 }
                $known = Get-KnownSection $run.Text
                $okH01 = (($run.Text -match '(?m)^H01：通过\r?$')) -and ($known -notmatch 'LC-UNPATCH-OTHER（H01）')
                $okB = $run.Text.Contains('H01 Shared 卸载后：所有者=LifecycleCheck.Other；补丁数=1') `
                    -and $run.Text.Contains('H01 OtherOnly 卸载后：所有者=LifecycleCheck.Other；补丁数=1')
                $okT03 = (($known -match 'LC-PUMP-AFTER-STOP（T03）') -eq $script:baselineT03Known)
                Add-InjectionCheck '限定卸载范围后 H01 通过、B 两处保留、T03 状态不变' `
                    ($run.Code -eq $expected -and $okH01 -and $okB -and $okT03) `
                    ("退出状态 " + $run.Code + "（预期 " + $expected + "），H01通过=" + $okH01 + "，B两处保留=" + $okB + "，T03已知不变=" + $okT03)
            }
        } catch {
            Add-ToolCheck '限定卸载范围副本' $false ('异常：' + $_.Exception.Message)
        }
    }

    # 副本 3：只在 StopPump 内使等待中的监测失效
    if ($script:baselineAccepted -and $script:baselineT03Known) {
        try {
            $copy = New-MinimalCopy 'stop-monitor'
            $ok = Set-StopPumpFixed $copy
            Add-ToolCheck 'StopPump 副本已加入停止后监测失效对照' $ok '写入 _driverStarted = false'
            if ($ok -and (Build-Copy $copy 'stop-monitor')) {
                $run = Invoke-CopyTool $copy 'stop-monitor'
                $expected = if ($script:baselineH01Known) { 2 } else { 0 }
                $known = Get-KnownSection $run.Text
                $okT03 = ($run.Text -match '(?m)^T03：通过\r?$') -and ($known -notmatch 'LC-PUMP-AFTER-STOP（T03）')
                $okT02 = $run.Text -match '(?m)^T02：通过\r?$'
                $okH01 = (($known -match 'LC-UNPATCH-OTHER（H01）') -eq $script:baselineH01Known)
                Add-InjectionCheck '停止后监测失效时 T03 通过，T02 仍正常降级' `
                    ($run.Code -eq $expected -and $okT03 -and $okT02 -and $okH01) `
                    ("退出状态 " + $run.Code + "（预期 " + $expected + "），T03通过=" + $okT03 + "，T02通过=" + $okT02)
            }
        } catch {
            Add-ToolCheck '停止后监测失效副本' $false ('异常：' + $_.Exception.Message)
        }
    }

    # 副本 4：当前基线（如仍有已登记问题则应用对应健康对照）整体健康
    if ($script:baselineAccepted) {
        try {
            $copy = New-MinimalCopy 'both-healthy'
            $okUnload = $true
            $okStop = $true
            if ($script:baselineH01Known) { $okUnload = Set-DeInitUnloadScoped $copy }
            if ($script:baselineT03Known) { $okStop = Set-StopPumpFixed $copy }
            Add-ToolCheck '适用的健康对照已写入副本' ($okUnload -and $okStop) ("限定卸载=" + $okUnload + "，停止后监测失效=" + $okStop)
            if ($okUnload -and $okStop -and (Build-Copy $copy 'both-healthy')) {
                $run = Invoke-CopyTool $copy 'both-healthy'
                $known = (Get-KnownSection $run.Text).Trim()
                $new = (Get-NewSection $run.Text).Trim()
                $allPass = $true
                foreach ($id in @('H01', 'H02', 'T01', 'T02', 'T03', 'T04', 'T05')) {
                    if ($run.Text -notmatch ("(?m)^" + $id + "：通过\r?$")) { $allPass = $false }
                }
                Add-InjectionCheck '应用适用的对照后七个场景自然通过且退出 0' `
                    ($run.Code -eq 0 -and $allPass -and $known -eq '无' -and $new -eq '无' -and (Test-FormalAccepted $run.Code)) `
                    ("退出状态 " + $run.Code + "，七场景通过=" + $allPass + "，已知=" + $known + "，新增=" + $new)
            }
        } catch {
            Add-ToolCheck '当前基线健康对照' $false ('异常：' + $_.Exception.Message)
        }
    } else {
        Add-InjectionCheck '当前基线健康对照' $false '基线正式检查未通过，副本实验无法作为健康对照'
    }

    # 副本 5：在正式基线上额外注入 TickDue 一次回调变两次
    if ($script:baselineAccepted) {
        try {
            $copy = New-MinimalCopy 'double-callback'
            $ok = Set-DuplicateCallback $copy
            Add-ToolCheck 'TickDue 单次回调变两次已写入' $ok '写入 e.Callback(); e.Callback();'
            if ($ok -and (Build-Copy $copy 'double-callback')) {
                $run = Invoke-CopyTool $copy 'double-callback'
                $known = Get-KnownSection $run.Text
                $knownPreserved = (($known -match 'LC-UNPATCH-OTHER（H01）') -eq $script:baselineH01Known) `
                    -and (($known -match 'LC-PUMP-AFTER-STOP（T03）') -eq $script:baselineT03Known)
                $newPresent = ((Get-NewSection $run.Text).Trim() -ne '无')
                $t01OrT04 = ($run.Text -match '(?m)^T01：新增异常\r?$') -or ($run.Text -match '(?m)^T04：新增异常\r?$')
                $dupEvidence = $run.Text -match 'FRAME_TASK_DUPLICATED|NEW_TASK_DUPLICATED'
                Add-InjectionCheck '额外重复回调被逐帧检出且原有已知问题保留' `
                    ($run.Code -eq 3 -and $knownPreserved -and $newPresent -and $t01OrT04 -and $dupEvidence) `
                    ("退出状态 " + $run.Code + "，已知保留=" + $knownPreserved + "，新增=" + $newPresent + "，T01或T04新增=" + $t01OrT04)
                Add-ToolCheck '父脚本不接受主程序退出 3 为全部通过' (-not (Test-FormalAccepted $run.Code)) ("退出状态 " + $run.Code)
            }
        } catch {
            Add-ToolCheck '额外重复回调故障副本' $false ('异常：' + $_.Exception.Message)
        }
    } else {
        Add-InjectionCheck '额外重复回调故障副本' $false '基线正式检查未通过，故障副本无法独立判定'
    }

    # 副本 5b：去掉单个登记项的防重入保护，T05 必须检出慢任务重叠
    if ($script:baselineAccepted) {
        try {
            $copy = New-MinimalCopy 't05-reentry'
            $ok = Set-RemoveT05ReentryGuard $copy
            Add-ToolCheck 'T05 单项防重入保护已从副本移除' $ok '移除 Interlocked.CompareExchange 守卫'
            if ($ok -and (Build-Copy $copy 't05-reentry')) {
                $run = Invoke-CopyTool $copy 't05-reentry'
                $t05New = $run.Text -match '(?m)^T05：新增异常\r?$'
                $overlapEvidence = $run.Text -match 'SLOW_TASK_OVERLAP'
                $t03Healthy = $run.Text -match '(?m)^T03：通过\r?$'
                Add-InjectionCheck '移除单项防重入保护后 T05 检出慢任务重叠，T03 仍通过' `
                    ($run.Code -eq 3 -and $t05New -and $overlapEvidence -and $t03Healthy) `
                    ("退出状态 " + $run.Code + "，T05新增=" + $t05New + "，含SLOW_TASK_OVERLAP=" + $overlapEvidence + "，T03通过=" + $t03Healthy)
            }
        } catch {
            Add-ToolCheck 'T05 防重入故障副本' $false ('异常：' + $_.Exception.Message)
        }
    } else {
        Add-InjectionCheck 'T05 防重入故障副本' $false '基线正式检查未通过，故障副本无法独立判定'
    }

    # 副本 6：报告目录保护、旧 DLL 拒绝运行、缺失链接源码
    try {
        $copy = New-MinimalCopy 'guards'
        if (Build-Copy $copy 'guards') {
            $copyReports = Join-Path $copy.Tool 'reports'
            [System.IO.Directory]::CreateDirectory($copyReports) | Out-Null

            $outside = Join-Path $copy.Root 'outside.txt'
            $r = Invoke-CopyDllWithArgs $copy 'guard-outside' @('--out', $outside)
            Add-ToolCheck '拒绝把报告写到 reports 目录之外' (($r.Code -eq 4) -and (-not (Test-Path -LiteralPath $outside))) ("退出状态 " + $r.Code)

            $sample = Join-Path $copy.Root 'sample.txt'
            Write-Utf8 $sample 'keep' $false
            $hard = Join-Path $copyReports 'hard.txt'
            [void](New-Item -ItemType HardLink -Path $hard -Target $sample)
            $r = Invoke-CopyDllWithArgs $copy 'guard-hardlink' @('--out', $hard)
            Add-ToolCheck '拒绝通过硬链接覆盖外部文件' (($r.Code -eq 4) -and ((Read-Text $sample) -eq 'keep')) ("退出状态 " + $r.Code)
            if (Test-Path -LiteralPath $hard) { Remove-Item -LiteralPath $hard -Force }

            $outsideDir = Join-Path $copy.Root 'outside-dir'
            [System.IO.Directory]::CreateDirectory($outsideDir) | Out-Null
            $sample2 = Join-Path $outsideDir 'sample.txt'
            Write-Utf8 $sample2 'keep' $false
            $junction = Join-Path $copyReports 'alias'
            [void](New-Item -ItemType Junction -Path $junction -Target $outsideDir)
            try {
                $r = Invoke-CopyDllWithArgs $copy 'guard-junction' @('--events-dir', (Join-Path $junction 'events'))
                Add-ToolCheck '拒绝通过目录联接写入外部事件' (($r.Code -eq 4) -and (@(Get-ChildItem -LiteralPath $outsideDir -Force).Count -eq 1)) ("退出状态 " + $r.Code)
            } finally { [IO.Directory]::Delete($junction) }

            $nested = Join-Path $copy.Root 'verification\fault-test-reports'
            [void][IO.Directory]::CreateDirectory($nested)
            $alias = Join-Path $nested 'events'
            [void](New-Item -ItemType Junction -Path $alias -Target $outsideDir)
            $blocked = $false
            try { Copy-ReportFile $copy.Root 'verification\fault-test-reports\events\sample.txt' $copy.ModMain }
            catch { $blocked = $_.Exception.Message -match '拒绝通过联接' }
            finally { [IO.Directory]::Delete($alias) }
            Add-ToolCheck '归档报告拒绝嵌套目录联接' ($blocked -and (Read-Text $sample2) -eq 'keep') ("拒绝写入=" + $blocked)
            $archive = Join-Path $nested 'archived.txt'
            [void](New-Item -ItemType HardLink -Path $archive -Target $sample)
            Copy-ReportFile $copy.Root 'verification\fault-test-reports\archived.txt' $copy.ModMain
            Add-ToolCheck '归档报告不覆盖硬链接指向的文件' (((Read-Text $sample) -eq 'keep') -and
                ((Get-Sha256 $archive) -eq (Get-Sha256 $copy.ModMain))) '核对外部内容及归档文件哈希'

            $tick = Read-Text $copy.GameFrameTick
            Set-TextFile $copy.GameFrameTick ($tick + "`r`n// selftest stale source marker`r`n")
            $stale = Invoke-CopyTool $copy 'stale-source'
            Add-ToolCheck '源码变化后旧 DLL 拒绝运行并退出 4' `
                ($stale.Code -eq 4 -and $stale.Text -match '不一致' -and $stale.Text -match '拒绝运行') `
                ("退出状态 " + $stale.Code + "，含不一致=" + ($stale.Text -match '不一致') + "，含拒绝运行=" + ($stale.Text -match '拒绝运行'))
            Add-ToolCheck '父脚本不接受主程序退出 4 为全部通过' (-not (Test-FormalAccepted $stale.Code)) ("退出状态 " + $stale.Code)

            $oldReport = Join-Path $copyReports '生命周期检查报告.txt'
            $oldHash = ''
            if (Test-Path -LiteralPath $oldReport) {
                $oldHash = Get-Sha256 $oldReport
            }
            Remove-Item -LiteralPath $copy.GameFrameTick -Force
            $bat = Invoke-CmdBat (Join-Path $copy.Tool 'run.bat') (Join-Path $verifyDir 'fault-missing-source-run.console.txt')
            $newHash = ''
            if (Test-Path -LiteralPath $oldReport) {
                $newHash = Get-Sha256 $oldReport
            }
            $okMissing = ($bat.Code -eq 4) -and (-not (Test-Path -LiteralPath $copy.Dll)) `
                -and ($oldHash -ne '') -and ($newHash -eq $oldHash) -and ($bat.Output -match '源码提取失败')
            Add-ToolCheck '删除链接源码后 run.bat 退出 4 且不运行旧 DLL' $okMissing `
                ("run.bat 退出 " + $bat.Code + "，旧DLL存在=" + (Test-Path -LiteralPath $copy.Dll) + "，旧报告哈希未变=" + ($newHash -eq $oldHash))
        }
    } catch {
        Add-ToolCheck '报告保护与旧构建拒绝' $false ('异常：' + $_.Exception.Message)
    }

    # 副本 7：缺失场景
    try {
        $copy = New-MinimalCopy 'missing-scenario'
        $ok = Set-MissingT04 $copy
        Add-ToolCheck '缺失 T04 的场景配置已写入' $ok 'Jobs 少一个场景'
        if ($ok -and (Build-Copy $copy 'missing-scenario')) {
            $run = Invoke-CopyTool $copy 'missing-scenario'
            Add-ToolCheck '场景配置与子进程任务不一致时退出 4' `
                ($run.Code -eq 4 -and $run.Text -match '场景配置与子进程任务不一致') `
                ("退出状态 " + $run.Code + "，含配置不一致=" + ($run.Text -match '场景配置与子进程任务不一致'))
        }
    } catch {
        Add-ToolCheck '缺失场景配置' $false ('异常：' + $_.Exception.Message)
    }

    # 副本 8：子进程无结果
    try {
        $copy = New-MinimalCopy 'no-child-result'
        $ok = Set-ChildNoResult $copy
        Add-ToolCheck '子进程无结果故障已写入' $ok '子进程提前返回 0'
        if ($ok -and (Build-Copy $copy 'no-child-result')) {
            $run = Invoke-CopyTool $copy 'no-child-result'
            Add-ToolCheck '子进程无结果时父进程退出 4' `
                ($run.Code -eq 4 -and $run.Text -match '子进程未写出结果') `
                ("退出状态 " + $run.Code + "，含未写出结果=" + ($run.Text -match '子进程未写出结果'))
        }
    } catch {
        Add-ToolCheck '子进程无结果' $false ('异常：' + $_.Exception.Message)
    }

    # 副本 9：提取器必须拒绝无法忠实保留的 DeInit 卸载写法
    try {
        $copy = New-MinimalCopy 'extract-failures'
        if (Build-Copy $copy 'extract-failures') {
            $baseSource = Read-Text $copy.ModMain
            $span = Get-UnloadSpan $copy
            $oldCall = $baseSource.Substring($span.Start, $span.Length)
            $nl = Get-NewLine $baseSource
            $variants = @(
                @{ Tag = 'receiver'; New = '_harmony2.UnpatchAll();'; Pattern = '接收对象无法识别' },
                @{ Tag = 'multiple'; New = $oldCall + $nl + '        ' + $oldCall; Pattern = '多个 UnpatchAll' },
                @{ Tag = 'branch'; New = 'if (true) ' + $oldCall; Pattern = '位于分支' },
                @{ Tag = 'early-return'; New = 'return;' + $nl + '        ' + $oldCall; Pattern = '提前返回' },
                @{ Tag = 'local-function'; New = 'void LocalUnpatch() { }' + $nl + '        ' + $oldCall; Pattern = '局部函数' },
                @{ Tag = 'bad-arg'; New = '_harmony.UnpatchAll(LegacyHarmonyIds);'; Pattern = '参数无法识别' },
                @{ Tag = 'shadow-id'; New = 'string HarmonyId = "LifecycleCheck.Other"; _harmony.UnpatchAll(HarmonyId);'; Pattern = '局部变量 HarmonyId 遮蔽' },
                @{ Tag = 'shadow-receiver'; New = 'var _harmony = new Harmony("Other"); ' + $oldCall; Pattern = '局部变量 _harmony 遮蔽' },
                @{ Tag = 'bare-call'; New = 'UnpatchAll();'; Pattern = '没有可识别的接收对象' }
            )
            foreach ($variant in $variants) {
                Set-TextFile $copy.ModMain ($baseSource.Remove($span.Start, $span.Length).Insert($span.Start, $variant.New))
                $bat = Invoke-CmdBat (Join-Path $copy.Tool 'run.bat') `
                    (Join-Path $verifyDir ('fault-extract-' + $variant.Tag + '-run.console.txt'))
                $ok = ($bat.Code -eq 4) -and (-not (Test-Path -LiteralPath $copy.Dll)) `
                    -and ($bat.Output -match '源码提取失败') -and ($bat.Output -match $variant.Pattern)
                Add-ToolCheck ('提取失败对照：' + $variant.Tag + ' 明确拒绝') $ok `
                    ("run.bat 退出 " + $bat.Code + "，匹配 '" + $variant.Pattern + "'=" + ($bat.Output -match $variant.Pattern))
            }

            Set-TextFile $copy.ModMain $baseSource
            $oldEnv = $env:LIFECYCLECHECK_HARMONY_DLL
            try {
                $missing = Join-Path $copy.Root 'missing-harmony.dll'
                $env:LIFECYCLECHECK_HARMONY_DLL = $missing
                $bat = Invoke-CmdBat (Join-Path $copy.Tool 'run.bat') `
                    (Join-Path $verifyDir 'fault-missing-harmony-run.console.txt')
                $ok = ($bat.Code -eq 4) -and ($bat.Output -match 'Lib\.Harmony 2\.3\.3 net8\.0 not found') -and ($bat.Output -match [regex]::Escape($missing))
                Add-ToolCheck '缺少 Harmony 依赖时说明路径并退出 4' $ok ("run.bat 退出 " + $bat.Code + "，说明路径=" + ($bat.Output -match [regex]::Escape($missing)))
            } finally {
                if ($null -eq $oldEnv) {
                    Remove-Item Env:LIFECYCLECHECK_HARMONY_DLL -ErrorAction SilentlyContinue
                } else {
                    $env:LIFECYCLECHECK_HARMONY_DLL = $oldEnv
                }
            }
        }
    } catch {
        Add-ToolCheck '提取器拒绝无法忠实保留的写法' $false ('异常：' + $_.Exception.Message)
    }
} catch {
    Add-ToolCheck '自测脚本未发生未处理异常' $false ('异常：' + $_.Exception.Message)
} finally {
    Remove-TempRoots
}

Write-Summary
