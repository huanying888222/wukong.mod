param(
    [switch]$KeepCopies,
    [ValidateSet('second', 'third')]
    [string]$Stage = 'third'
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$OutputEncoding = New-Object System.Text.UTF8Encoding($false)

$toolDir = Split-Path -Parent $PSScriptRoot
$repoRoot = (Resolve-Path (Join-Path $toolDir '..\..')).Path
$project = Join-Path $toolDir 'RouteFollowCheck.csproj'
$reportsDir = Join-Path $toolDir 'reports'
$stamp = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0, 6)
$verify = Join-Path $reportsDir 'verification'
$verifyDir = Join-Path $verify ('selftest-' + $stamp)
[System.IO.Directory]::CreateDirectory($verifyDir) | Out-Null

$script:checks = New-Object System.Collections.ArrayList
$script:faults = New-Object System.Collections.ArrayList
$script:tempRoots = New-Object System.Collections.ArrayList
$formalNavFiles = @(
    'RouteFollower.cs',
    'RouteFollower.Matching.cs',
    'RouteFollower.Deviation.cs',
    'RouteFollower.Arrival.cs',
    'RouteFollower.State.cs',
    'BundledPathReader.cs',
    'RoutePlanner.cs',
    'NarrowCenterline.cs',
    'AreasData.cs'
)

# 计数只按任务书给出的阶段验收预期填写，不能从实测结果倒推。
$stageExpectation = if ($Stage -eq 'second') {
    [pscustomobject]@{ Total = 201; Pass = 194; Suspicion = 3; Pressure = 4; Exit = 3 }
} else {
    [pscustomobject]@{ Total = 246; Pass = 242; Suspicion = 0; Pressure = 4; Exit = 0 }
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

function Add-Check([string]$Name, [bool]$Ok, [string]$Detail = '') {
    [void]$script:checks.Add([pscustomobject]@{ Name = $Name; Ok = $Ok; Detail = $Detail })
    if ($Ok) { Write-Host ("  通过  " + $Name) }
    else { Write-Host ("  失败  " + $Name + "：" + $Detail) }
    return $Ok
}

function Require-Check([string]$Name, [bool]$Ok, [string]$Detail = '') {
    if (-not (Add-Check $Name $Ok $Detail)) { throw ("自测失败：" + $Name + "；" + $Detail) }
}

function Invoke-Dotnet([string[]]$Arguments, [string]$LogPath, [string]$WorkDir = $repoRoot) {
    $previous = $ErrorActionPreference
    Push-Location $WorkDir
    try {
        $ErrorActionPreference = 'Continue'
        $lines = & dotnet @Arguments 2>&1
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previous
        Pop-Location
    }
    $text = ($lines | Out-String)
    if ($LogPath) { Write-Utf8 $LogPath $text $false }
    return [pscustomobject]@{ Code = $code; Output = $text }
}

function Invoke-Batch([string]$Bat, [string[]]$Arguments, [string]$LogPath, [string]$WorkDir) {
    $previous = $ErrorActionPreference
    Push-Location $WorkDir
    try {
        $ErrorActionPreference = 'Continue'
        $lines = & $Bat @Arguments 2>&1
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previous
        Pop-Location
    }
    $text = ($lines | Out-String)
    if ($LogPath) { Write-Utf8 $LogPath $text $false }
    return [pscustomobject]@{ Code = $code; Output = $text }
}

function New-CleanCopy([string]$Name) {
    $root = Join-Path ([IO.Path]::GetTempPath()) ('RF2-self-' + $Name + '-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
    $toolDest = Join-Path $root 'tools\RouteFollowCheck'
    [System.IO.Directory]::CreateDirectory($toolDest) | Out-Null
    Get-ChildItem -LiteralPath $toolDir -Recurse -File -Force | Where-Object {
        $_.FullName -notmatch '\\(bin|obj|generated|reports)\\'
    } | ForEach-Object {
        $rel = $_.FullName.Substring($toolDir.Length + 1)
        $dst = Join-Path $toolDest $rel
        $dir = Split-Path -Parent $dst
        if (-not (Test-Path -LiteralPath $dir)) { [System.IO.Directory]::CreateDirectory($dir) | Out-Null }
        Copy-Item -LiteralPath $_.FullName -Destination $dst -Force
    }
    $nav = Join-Path $root 'csharp\WkAccess\BM\Navigation'
    [System.IO.Directory]::CreateDirectory($nav) | Out-Null
    foreach ($f in $formalNavFiles) {
        Copy-Item -LiteralPath (Join-Path $repoRoot ('csharp\WkAccess\BM\Navigation\' + $f)) -Destination (Join-Path $nav $f) -Force
    }
    $a11y = Join-Path $root 'csharp\WkAccess\A11y'
    [System.IO.Directory]::CreateDirectory($a11y) | Out-Null
    Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\A11y\FailureLog.cs') -Destination (Join-Path $a11y 'FailureLog.cs') -Force
    Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\bundled-paths.json') -Destination (Join-Path $root 'csharp\WkAccess\bundled-paths.json') -Force
    Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\bundled-narrow.json') -Destination (Join-Path $root 'csharp\WkAccess\bundled-narrow.json') -Force
    [void]$script:tempRoots.Add($root)
    return [pscustomobject]@{
        Root = $root
        Project = (Join-Path $toolDest 'RouteFollowCheck.csproj')
        Dll = (Join-Path $toolDest 'bin\Release\net8.0\RouteFollowCheck.dll')
        Tool = $toolDest
    }
}

function Read-Json([string]$Path) {
    $text = [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
    return ($text | ConvertFrom-Json)
}

function Hash-File([string]$Path) {
    return (Get-FileHash -Algorithm SHA256 -LiteralPath $Path).Hash
}

function Read-FormalHashes {
    $paths = @()
    $paths += $formalNavFiles | ForEach-Object { 'csharp\WkAccess\BM\Navigation\' + $_ }
    $paths += 'csharp\WkAccess\bundled-paths.json'
    $paths += 'csharp\WkAccess\bundled-narrow.json'
    $parts = @()
    foreach ($rel in $paths) {
        $p = Join-Path $repoRoot $rel
        if (-not (Test-Path -LiteralPath $p)) { throw "正式输入缺失：$rel" }
        $parts += ((Hash-File $p) + '  ' + $rel)
    }
    return ($parts -join "`n")
}

function First-Difference([string]$RawPath) {
    if (-not (Test-Path -LiteralPath $RawPath)) { return '没有结果文件' }
    try { $j = Read-Json $RawPath } catch { return ('结果无法解析：' + $_.Exception.Message) }
    $fail = @($j.Checks | Where-Object { -not $_.Passed }) | Select-Object -First 1
    if ($fail) { return ("检查失败 " + $fail.Name + "；期望=" + $fail.Expected + "；实测=" + $fail.Actual) }
    $tool = @($j.ToolErrors) | Select-Object -First 1
    if ($tool) { return ("工具/证据：" + $tool) }
    return ("结果=" + $j.Outcome + "，退出码=" + $j.ExitCode)
}

function Test-ReplayFault($Definition, $Base, $Actual, [int]$Code) {
    if (!$Actual -or !$Base -or $Base.Id -cne $Definition.Target -or $Actual.Id -cne $Definition.Target -or
        $Base.ExitCode -ne 0 -or $Actual.ExitCode -ne $Code -or $Actual.ChildExitCode -ne $Code -or
        $Base.DataFingerprint -cne $Actual.DataFingerprint -or !$Actual.DataFingerprint -or
        !$Actual.Timeline.Count -or !$Base.Timeline.Count) { return $false }
    $expected = $diagnostics[$Definition.Id]
    $old = @($Base.Checks | Where-Object { $_.Name -ceq $expected })
    $new = @($Actual.Checks | Where-Object { $_.Name -ceq $expected })
    if ($old.Count -ne 1 -or $new.Count -ne 1 -or !$old[0].Passed -or $new[0].Passed -ne $false -or
        $old[0].Expected -cne $new[0].Expected -or $old[0].Actual -ceq $new[0].Actual) { return $false }
    if ($Definition.Id -eq '05') {
        # 只有这个变体会走原场景不应发生的寻路。必须抓到预期的错误请求和计数，不能只看退出码。
        $extra = @($Actual.PathCalls | Where-Object { $_.Unexpected })
        $other = @($Actual.ToolErrors | Where-Object { $_ -notmatch '^第 \d+ 次寻路没有约定：' })
        return ($Code -eq 4 -and $Actual.Outcome -eq '工具/证据不全' -and $extra.Count -gt 0 -and
            $extra.Count -eq $Actual.ToolErrors.Count -and !$other.Count -and $extra[0].Ordinal -eq 2 -and
            $extra[0].TimeMs -eq 13800 -and $extra[0].Start.X -eq 5901 -and $extra[0].Start.Y -eq 1801 -and
            $extra[0].Goal.X -eq 20000 -and $new[0].Actual -eq '10200')
    }
    if ($Definition.Id -eq '12') {
        return ($Code -eq 4 -and $Actual.Outcome -eq '工具/证据不全' -and
            $Actual.ToolErrors.Count -eq 1 -and $Actual.ToolErrors[0].StartsWith('漏掉约定寻路 #1：末点等号拦截后续航') -and
            $new[0].Expected -eq '0' -and $new[0].Actual -eq '1')
    }
    if ($Definition.Id -eq '17' -or $Definition.Id -eq '18') {
        # 身份校验被去掉后，过期的 FollowMain 还会发起未约定的寻路（只判断运行标志时还可能
        # 逐段接力并清掉新导航）。退出 4 本身不算证明：同时核对具体请求、序号、时间、
        # 命中检查，以及全部工具错误都必须是这些未约定寻路。
        $extra = @($Actual.PathCalls | Where-Object { $_.Unexpected })
        $other = @($Actual.ToolErrors | Where-Object { $_ -notmatch '^第 \d+ 次寻路没有约定：' })
        $goalX = if ($Definition.Id -eq '17') { 2000 } else { 20000 }
        $ordinal = if ($Definition.Id -eq '17') { 1 } else { 2 }
        $expectedTotal = if ($Definition.Id -eq '17') { 1 } else { $extra.Count + 1 }
        $ownerOk = if ($Definition.Id -eq '17') { $true } else { $Actual.FinalState.Owner -ceq '(null)' -and -not $Actual.FinalState.Following }
        return ($Code -eq 4 -and $Actual.Outcome -eq '工具/证据不全' -and
            $Actual.ToolErrors.Count -eq $extra.Count -and $extra.Count -gt 0 -and !$other.Count -and
            $extra[0].Ordinal -eq $ordinal -and $extra[0].TimeMs -eq 10000 -and
            $extra[0].Start.X -eq 0 -and $extra[0].Start.Y -eq 0 -and $extra[0].Start.Z -eq 0 -and
            $extra[0].Goal.X -eq $goalX -and $extra[0].Goal.Y -eq 0 -and $extra[0].Goal.Z -eq 0 -and
            $new[0].Actual -eq ([string]$expectedTotal) -and $ownerOk)
    }
    if ($Definition.Id -eq '20') {
        return ($Code -eq 4 -and $Actual.Outcome -eq '工具/证据不全' -and
            $Actual.ToolErrors.Count -eq 1 -and $Actual.ToolErrors[0].StartsWith('漏掉约定寻路 #2：新 B ') -and
            $Actual.PathCalls.Count -eq 1 -and $Actual.PathCalls[0].Goal.X -eq 2000 -and
            $Actual.MissingPathExpectations.Count -eq 1 -and $Actual.MissingPathExpectations[0].Goal.X -eq 7000 -and
            $Actual.FinalState.Following -eq $false)
    }
    if ($Definition.Id -eq '25') {
        # 未清旧重询会让 B 起步后再多问一次。必须核对那次请求，不只看退出 4。
        $extra = @($Actual.PathCalls | Where-Object { $_.Unexpected })
        $other = @($Actual.ToolErrors | Where-Object { $_ -notmatch '^第 \d+ 次寻路没有约定：' })
        $goals = @($extra | ForEach-Object { [int]$_.Goal.X })
        return ($Code -eq 4 -and $Actual.Outcome -eq '工具/证据不全' -and
            $extra.Count -eq 7 -and $Actual.ToolErrors.Count -eq 7 -and !$other.Count -and
            $extra[0].Ordinal -eq 3 -and $extra[0].TimeMs -eq 10200 -and
            $extra[0].Start.X -eq 0 -and $extra[0].Start.Y -eq 0 -and
            $extra[0].Goal.X -eq 20000 -and $extra[0].Goal.Y -eq 0 -and
            (($goals -join ',') -eq '20000,15000,10000,7000,5000,3000,1500') -and
            $new[0].Actual -eq '9')
    }
    if ($Definition.Id -in @('35','39')) {
        $startX = if ($Definition.Id -eq '35') { 5900 } else { 2300 }
        # 进度退回 float 或不处理前缀舍入时，满九米仍会误问主路和接力候选。
        $extra = @($Actual.PathCalls | Where-Object { $_.Unexpected })
        $other = @($Actual.ToolErrors | Where-Object { $_ -notmatch '^第 \d+ 次寻路没有约定：' })
        return ($Code -eq 4 -and $Actual.Outcome -eq '工具/证据不全' -and
            $extra.Count -eq 7 -and $Actual.ToolErrors.Count -eq 7 -and !$other.Count -and
            $extra[0].Ordinal -eq 2 -and $extra[0].TimeMs -eq 13800 -and
            $extra[0].Start.X -eq $startX -and $extra[0].Start.Y -eq 1801 -and
            $extra[0].Goal.X -eq 20000 -and $extra[0].Goal.Y -eq 0 -and
            $new[0].Actual -eq '8')
    }
    if ($Definition.Id -eq '36') {
        return ($Code -eq 4 -and $Actual.Outcome -eq '工具/证据不全' -and
            $Actual.ToolErrors.Count -eq 1 -and
            $Actual.ToolErrors[0].StartsWith('漏掉约定寻路 #2：偏离重规划') -and
            $Actual.PathCalls.Count -eq 1 -and
            $Actual.MissingPathExpectations.Count -eq 1 -and
            $Actual.MissingPathExpectations[0].Label -eq '偏离重规划' -and
            $new[0].Actual -eq '发起导航')
    }
    $outcome = if ($Definition.Id -eq '10') { '压力实验差异' } else { '行为异常' }
    return ($Code -eq 3 -and $Actual.Outcome -eq $outcome -and !$Actual.ToolErrors.Count)
}

function Patch-Source([string]$Path, [string]$Old, [string]$New) {
    $text = [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
    $count = [regex]::Matches($text, [regex]::Escape($Old)).Count
    if ($count -ne 1) { throw "故障补丁匹配次数为 $count（应为 1）：$Path" }
    $text = $text.Replace($Old, $New)
    Write-Utf8 $Path $text $false
}

function Patch-Regex([string]$Path, [string]$Pattern, [string]$Replacement) {
    $text = [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
    $count = [regex]::Matches($text, $Pattern).Count
    if ($count -ne 1) { throw "故障正则匹配次数为 $count（应为 1）：$Path" }
    $text = [regex]::Replace($text, $Pattern, $Replacement)
    Write-Utf8 $Path $text $false
}

# 只在隔离副本加入一个带已知旧故障的探针场景。正式库不包含 X1.1。
function Add-ControlledProbe($Copy, [string]$SpeechText) {
    $probeSource = Join-Path $Copy.Tool 'Scenarios\ControlledProbe.cs'
    $code = @'
namespace WkAccess.RouteFollowCheck
{
    public static class ControlledProbe
    {
        static FVector V(float x) => new(x, 0, 0);

        public static void Register(List<CaseDefinition> list)
        {
            list.Add(new CaseDefinition
            {
                Id = "X1.1",
                Group = "X1",
                Title = "隔离副本可控旧故障探针",
                Kind = CaseKind.Probe,
                UsesOfficialData = false,
                InputNote = "只在自测隔离副本存在，正式库没有此场景。",
                BuildFixture = () => ScenarioHelpers.Empty("空路线、空窄桥"),
                Run = e =>
                {
                    e.SetMap("/Game/00Main/Maps/BYS/BYS_persistentlevel");
                    e.SetPlayer(0, 0, 0);
                    e.ExpectPath("探针", V(0), V(1000), V(0), V(1000));
                    e.StartFollowTo("探针", V(1000), e.NewOwner("A", "A"));
                    e.Tick();
                    e.Stop();
                },
                Check = e => e.CheckEqual("旧疑点错播", 1,
                    e.Result.Speech.Count(s => s.Text == "旧疑点错播")),
            });
        }
    }
}
'@
    Write-Utf8 $probeSource $code $false
    $catalog = Join-Path $Copy.Tool 'Scenarios\CaseCatalog.cs'
    Patch-Source $catalog 'StartupRecoveryCases.Register(list);' "StartupRecoveryCases.Register(list);`n            ControlledProbe.Register(list);"
    $manifest = Join-Path $Copy.Tool 'Scenarios\expected-cases.txt'
    [System.IO.File]::AppendAllText($manifest, "`nX1.1`n", (New-Object System.Text.UTF8Encoding($false)))
    $follower = Join-Path $Copy.Root 'csharp\WkAccess\BM\Navigation\RouteFollower.State.cs'
    Patch-Source $follower 'if (startLine != null) A11yTolk.Speak(startLine, interrupt: false);' (
        "if (startLine != null) A11yTolk.Speak(startLine, interrupt: false);`n" +
        "                A11yTolk.Speak(`"$SpeechText`", interrupt: false);")
}

function Test-RuntimeSourceChange([string]$Name, [string]$RelativeFile) {
    $copy = New-CleanCopy ('runtime-' + $Name)
    $build = Invoke-Dotnet @('build', $copy.Project, '-c', 'Release', '--nologo', '-v', 'minimal', '-p:UseSharedCompilation=false') (Join-Path $verifyDir ('build-runtime-' + $Name + '.log')) $copy.Root
    Require-Check ("运行中修改实验准备构建 " + $Name) ($build.Code -eq 0) ("退出码 " + $build.Code)
    $out = Join-Path $verifyDir ('runtime-change-' + $Name)
    [IO.Directory]::CreateDirectory($out) | Out-Null
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = 'dotnet'
    $psi.Arguments = '"' + $copy.Dll + '" --group A1 --out "' + $out + '"'
    $psi.WorkingDirectory = $copy.Root
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $psi.StandardOutputEncoding = New-Object System.Text.UTF8Encoding($false)
    $psi.StandardErrorEncoding = New-Object System.Text.UTF8Encoding($false)
    $proc = New-Object System.Diagnostics.Process
    $proc.StartInfo = $psi
    [void]$proc.Start()
    $outTask = $proc.StandardOutput.ReadToEndAsync()
    $errTask = $proc.StandardError.ReadToEndAsync()
    $firstRaw = Join-Path $out 'raw\A1.1.json'
    $sawFirst = $false
    for ($i = 0; $i -lt 600; $i++) {
        if (Test-Path -LiteralPath $firstRaw) { $sawFirst = $true; break }
        if ($proc.HasExited) { break }
        Start-Sleep -Milliseconds 50
    }
    if ($sawFirst) {
        $target = Join-Path $copy.Root $RelativeFile
        Add-Content -LiteralPath $target -Value "`r`n// self-test: runtime source change" -Encoding UTF8
    }
    if (-not $proc.WaitForExit(180000)) {
        try { $proc.Kill() } catch { }
        try { [void]$proc.WaitForExit(5000) } catch { }
    }
    $code = $proc.ExitCode
    $proc.Dispose()
    $text = ''
    try { $text = [IO.File]::ReadAllText((Join-Path $out 'summary.json'), [Text.Encoding]::UTF8) } catch { }
    Add-Check ("运行中改变 " + $RelativeFile + " 使结果过期") ($sawFirst -and $code -eq 4 -and $text.Contains('运行期间源码或输入已变化，本批结果已过期')) ("看到首个场景=" + $sawFirst + "；退出=" + $code)
}

$formalBefore = Read-FormalHashes
New-Item -ItemType Directory -Path $verifyDir -Force | Out-Null
Write-Output ("验证目录：" + $verifyDir)

try {
    $build = Invoke-Dotnet @('build', $project, '-c', 'Release', '--nologo', '-v', 'minimal', '-p:UseSharedCompilation=false') (Join-Path $verifyDir 'build-tool.log')
    Require-Check '工具 Release 构建' ($build.Code -eq 0) ("退出码 " + $build.Code)

    $dll = Join-Path $toolDir 'bin\Release\net8.0\RouteFollowCheck.dll'
    Require-Check 'Release DLL 存在' (Test-Path -LiteralPath $dll) $dll

    $baseline1 = Join-Path $verifyDir 'baseline-1'
    $baseline2 = Join-Path $verifyDir 'baseline-2'
    $run1 = Invoke-Dotnet @($dll, '--timestamp', 'SELFTEST-FIXED', '--out', $baseline1) (Join-Path $verifyDir 'baseline-1.console.txt')
    Require-Check '第一次完整基线退出码' ($run1.Code -eq $stageExpectation.Exit) ("实际 " + $run1.Code)
    $run2 = Invoke-Dotnet @($dll, '--timestamp', 'SELFTEST-FIXED', '--out', $baseline2) (Join-Path $verifyDir 'baseline-2.console.txt')
    Require-Check '第二次完整基线退出码' ($run2.Code -eq $stageExpectation.Exit) ("实际 " + $run2.Code)

    $s1 = Read-Json (Join-Path $baseline1 'summary.json')
    $s2 = Read-Json (Join-Path $baseline2 'summary.json')
    Require-Check '基线场景数' (($s1.Total -eq $stageExpectation.Total) -and ($s2.Total -eq $stageExpectation.Total)) ("实际 " + $s1.Total + '/' + $s2.Total)
    Require-Check '基线分类数' (($s1.Pass -eq $stageExpectation.Pass) -and ($s1.SuspicionReproduced -eq $stageExpectation.Suspicion) -and ($s1.PressureObserved -eq $stageExpectation.Pressure) -and ($s1.ToolFailure -eq 0) -and ($s1.BehaviorAnomaly -eq 0)) ("通过=" + $s1.Pass + ' 疑点=' + $s1.SuspicionReproduced + ' 压力=' + $s1.PressureObserved + ' 工具失败=' + $s1.ToolFailure)
    $b1hash = Hash-File (Join-Path $baseline1 'behaviors.json')
    $b2hash = Hash-File (Join-Path $baseline2 'behaviors.json')
    $r1hash = Hash-File (Join-Path $baseline1 '报告.txt')
    $r2hash = Hash-File (Join-Path $baseline2 '报告.txt')
    Require-Check '两轮 behaviors.json 逐字节一致' ($b1hash -eq $b2hash) ($b1hash + ' != ' + $b2hash)
    Require-Check '两轮报告逐字节一致' ($r1hash -eq $r2hash) ($r1hash + ' != ' + $r2hash)
    Write-Utf8 (Join-Path $verifyDir 'two-run-difference.txt') (@(
        'behaviors.json'
        ('  第一轮 ' + $b1hash)
        ('  第二轮 ' + $b2hash)
        '  差异 0 字节'
        '报告.txt'
        ('  第一轮 ' + $r1hash)
        ('  第二轮 ' + $r2hash)
        '  差异 0 字节'
    ) -join "`n") $false

    $clean = New-CleanCopy 'clean'
    Require-Check '干净副本无 bin' (-not (Test-Path -LiteralPath (Join-Path $clean.Root 'tools\RouteFollowCheck\bin'))) ''
    Require-Check '干净副本无 obj' (-not (Test-Path -LiteralPath (Join-Path $clean.Root 'tools\RouteFollowCheck\obj'))) ''
    Require-Check '干净副本无 generated' (-not (Test-Path -LiteralPath (Join-Path $clean.Root 'tools\RouteFollowCheck\generated'))) ''
    Require-Check '干净副本无历史报告' (-not (Test-Path -LiteralPath (Join-Path $clean.Root 'tools\RouteFollowCheck\reports'))) ''
    $cleanBuild = Invoke-Dotnet @('build', $clean.Project, '-c', 'Release', '--nologo', '-v', 'minimal', '-p:UseSharedCompilation=false') (Join-Path $verifyDir 'build-clean.log') $clean.Root
    Require-Check '干净副本构建' ($cleanBuild.Code -eq 0) ("退出码 " + $cleanBuild.Code)
    $cleanOut = Join-Path $verifyDir 'clean-run'
    $cleanRun = Invoke-Dotnet @($clean.Dll, '--timestamp', 'SELFTEST-FIXED', '--out', $cleanOut) (Join-Path $verifyDir 'clean-run.console.txt') $clean.Root
    Require-Check '干净副本完整退出码' ($cleanRun.Code -eq $stageExpectation.Exit) ("实际 " + $cleanRun.Code)
    $cleanHash = Hash-File (Join-Path $cleanOut 'behaviors.json')
    Require-Check '干净副本行为与仓库副本一致' ($cleanHash -eq $b1hash) ($cleanHash + ' != ' + $b1hash)
    $comparison = Invoke-Dotnet @($dll, '--compare', $baseline1, $cleanOut) (Join-Path $verifyDir 'compare-clean.log')
    Require-Check '跨目录逐拍比较无差异' ($comparison.Code -eq 0 -and $comparison.Output.Contains('变化 0 例')) $comparison.Output

    # 正式库不再保留任何真实疑点时，仍要验证「疑点复现」与「行为异常」不是只看退出码。
    # X1.1 只在隔离副本存在：第一轮注入已知旧故障，第二轮保留旧故障并改成另一句错播。
    $probe = New-CleanCopy 'probe'
    Add-ControlledProbe $probe '旧疑点错播'
    $probeOut = Join-Path $verifyDir 'probe-old-fault'
    $probeRun = Invoke-Batch (Join-Path $probe.Tool 'run.bat') @('--case','X1.1','--timestamp','PROBE-FIXED','--out',$probeOut) (Join-Path $verifyDir 'probe-old-fault.log') $probe.Root
    $probeJson = Read-Json (Join-Path $probeOut 'raw\X1.1.json')
    Require-Check '隔离副本可控旧故障稳定复现' ($probeRun.Code -eq 3 -and
        $probeJson.Outcome -eq '疑点复现' -and
        @($probeJson.Checks | Where-Object { -not $_.Passed }).Count -eq 0) $probeJson.Outcome

    $probe2 = New-CleanCopy 'probe-extra'
    Add-ControlledProbe $probe2 '错误播报'
    $probe2Out = Join-Path $verifyDir 'probe-old-fault-wrong-speech'
    $probe2Run = Invoke-Batch (Join-Path $probe2.Tool 'run.bat') @('--case','X1.1','--timestamp','PROBE-FIXED','--out',$probe2Out) (Join-Path $verifyDir 'probe-old-fault-wrong-speech.log') $probe2.Root
    $probe2Json = Read-Json (Join-Path $probe2Out 'raw\X1.1.json')
    Require-Check '已有旧故障再制造错播判为行为异常' ($probe2Run.Code -eq 3 -and
        $probe2Json.Outcome -eq '行为异常' -and
        $probe2Json.OutcomeDetail.Contains('旧疑点错播')) $probe2Json.OutcomeDetail

    $difference = Invoke-Dotnet @($dll, '--compare', $probeOut, $probe2Out) (Join-Path $verifyDir 'compare-probe-difference.log')
    Require-Check '同为退出 3 仍能定位具体时间线与错播' ($difference.Code -eq 3 -and
        $difference.Output.Contains('X1.1.Timeline') -and
        $difference.Output.Contains('错误播报')) $difference.Output

    $emptyDir = Join-Path $verifyDir 'empty-input'
    New-Item -ItemType Directory -Path $emptyDir -Force | Out-Null
    $emptyResult = Join-Path $verifyDir 'missing-input-result.json'
    $missingRun = Invoke-Dotnet @($dll, '--run-case', 'A1.1', '--data-root', $emptyDir, '--result', $emptyResult) (Join-Path $verifyDir 'missing-input.console.txt')
    Require-Check '缺少输入明确失败（4）' ($missingRun.Code -eq 4) ("实际 " + $missingRun.Code)
    $missingJson = Read-Json $emptyResult
    Require-Check '缺少输入写入工具错误' (($missingJson.ToolErrors.Count -gt 0) -and ($missingJson.Outcome -eq '工具/证据不全')) $missingJson.Outcome

    $fakeRoot = Join-Path $verifyDir 'fake-manifest-root'
    $fakeNav = Join-Path $fakeRoot 'csharp\WkAccess\BM\Navigation'
    $fakeManifestDir = Join-Path $fakeRoot 'tools\RouteFollowCheck\Scenarios'
    New-Item -ItemType Directory -Path $fakeNav -Force | Out-Null
    New-Item -ItemType Directory -Path $fakeManifestDir -Force | Out-Null
    [System.IO.File]::WriteAllText((Join-Path $fakeNav 'RouteFollower.cs'), '', (New-Object System.Text.UTF8Encoding($false)))
    $manifestLines = Get-Content -LiteralPath (Join-Path $toolDir 'Scenarios\expected-cases.txt') -Encoding UTF8
    $firstCase = ($manifestLines | Where-Object { $_ -match '^\s*[^#\s]' } | Select-Object -First 1)
    $reduced = $manifestLines | Where-Object { $_ -ne $firstCase }
    Write-Utf8 (Join-Path $fakeManifestDir 'expected-cases.txt') (($reduced -join "`n") + "`n") $false
    $deleteRun = Invoke-Dotnet @($dll, '--list') (Join-Path $verifyDir 'delete-scenario.console.txt') $fakeRoot
    Require-Check '清单少一个场景明确失败（4）' ($deleteRun.Code -eq 4) ("实际 " + $deleteRun.Code)
    Require-Check '失败原因是清单与实现不一致' ($deleteRun.Output.Contains('场景清单与实现不一致')) ''

    $stale = New-CleanCopy 'stale-build'
    $staleBuild = Invoke-Dotnet @('build', $stale.Project, '-c', 'Release', '--nologo', '-v', 'minimal', '-p:UseSharedCompilation=false') (Join-Path $verifyDir 'build-stale-ok.log') $stale.Root
    Require-Check '旧产物实验先成功构建' ($staleBuild.Code -eq 0) ("退出码 " + $staleBuild.Code)
    $oldDll = Join-Path $stale.Root 'tools\RouteFollowCheck\bin\Release\net8.0\RouteFollowCheck.dll'
    Require-Check '旧 DLL 已存在' (Test-Path -LiteralPath $oldDll) ''
    $oldReportDir = Join-Path $stale.Root 'old-report'
    New-Item -ItemType Directory -Path $oldReportDir -Force | Out-Null
    $oldReport = Join-Path $oldReportDir '旧的报告.txt'
    Write-Utf8 $oldReport '这是旧报告，不得被本轮构建失败覆盖。' $false
    $oldReportHash = Hash-File $oldReport
    $staleProgram = Join-Path $stale.Tool 'Program.cs'
    $broken = [System.IO.File]::ReadAllText($staleProgram, [System.Text.Encoding]::UTF8) + "`nthis is not C#`n"
    Write-Utf8 $staleProgram $broken $false
    $newOut = Join-Path $verifyDir 'stale-new-out'
    $bat = Join-Path $stale.Root 'tools\RouteFollowCheck\run.bat'
    $staleRun = Invoke-Batch $bat @('--out', $newOut) (Join-Path $verifyDir 'stale-build.console.txt') $stale.Root
    Require-Check '旧产物存在时构建失败退出 4' ($staleRun.Code -eq 4) ("实际 " + $staleRun.Code)
    Require-Check '构建失败不创建新报告' (-not (Test-Path -LiteralPath $newOut)) $newOut
    Require-Check '旧报告哈希不变' ((Hash-File $oldReport) -eq $oldReportHash) ''
    Require-Check '旧 DLL 在构建失败后未用于运行' (-not (Test-Path -LiteralPath $oldDll)) ''

    # 任一正式职责文件缺失都必须让构建失败，不能拿旧 DLL 继续出报告。
    $missingMatching = New-CleanCopy 'missing-matching'
    $missingBuild = Invoke-Dotnet @('build', $missingMatching.Project, '-c', 'Release', '--nologo', '-v', 'minimal', '-p:UseSharedCompilation=false') (Join-Path $verifyDir 'build-missing-matching-ok.log') $missingMatching.Root
    Require-Check '缺文件实验先成功构建' ($missingBuild.Code -eq 0) ("退出码 " + $missingBuild.Code)
    $missingOldDll = $missingMatching.Dll
    Remove-Item -LiteralPath (Join-Path $missingMatching.Root 'csharp\WkAccess\BM\Navigation\RouteFollower.Matching.cs') -Force
    $missingOut = Join-Path $verifyDir 'missing-matching-out'
    $missingRun = Invoke-Batch (Join-Path $missingMatching.Tool 'run.bat') @('--out', $missingOut) (Join-Path $verifyDir 'missing-matching-run.log') $missingMatching.Root
    Require-Check '缺失匹配职责文件时构建失败退出 4' ($missingRun.Code -eq 4) ("实际 " + $missingRun.Code)
    Require-Check '缺失匹配职责文件时不创建新报告' (-not (Test-Path -LiteralPath $missingOut)) $missingOut
    Require-Check '缺失匹配职责文件时不运行旧 DLL' (-not (Test-Path -LiteralPath $missingOut)) ''

    Test-RuntimeSourceChange 'matching' 'csharp\WkAccess\BM\Navigation\RouteFollower.Matching.cs'

    $missingDeviation = New-CleanCopy 'missing-deviation'
    $missingDeviationBuild = Invoke-Dotnet @('build', $missingDeviation.Project, '-c', 'Release', '--nologo', '-v', 'minimal', '-p:UseSharedCompilation=false') (Join-Path $verifyDir 'build-missing-deviation-ok.log') $missingDeviation.Root
    Require-Check '缺失偏离职责文件实验先成功构建' ($missingDeviationBuild.Code -eq 0) ("退出码 " + $missingDeviationBuild.Code)
    Remove-Item -LiteralPath (Join-Path $missingDeviation.Root 'csharp\WkAccess\BM\Navigation\RouteFollower.Deviation.cs') -Force
    $missingDeviationOut = Join-Path $verifyDir 'missing-deviation-out'
    $missingDeviationRun = Invoke-Batch (Join-Path $missingDeviation.Tool 'run.bat') @('--out', $missingDeviationOut) (Join-Path $verifyDir 'missing-deviation-run.log') $missingDeviation.Root
    Require-Check '缺失偏离职责文件时构建失败退出 4' ($missingDeviationRun.Code -eq 4) ("实际 " + $missingDeviationRun.Code)
    Require-Check '缺失偏离职责文件时不创建新报告' (-not (Test-Path -LiteralPath $missingDeviationOut)) $missingDeviationOut

    Test-RuntimeSourceChange 'deviation' 'csharp\WkAccess\BM\Navigation\RouteFollower.Deviation.cs'

    $missingArrival = New-CleanCopy 'missing-arrival'
    $missingArrivalBuild = Invoke-Dotnet @('build', $missingArrival.Project, '-c', 'Release', '--nologo', '-v', 'minimal', '-p:UseSharedCompilation=false') (Join-Path $verifyDir 'build-missing-arrival-ok.log') $missingArrival.Root
    Require-Check '缺失到达职责文件实验先成功构建' ($missingArrivalBuild.Code -eq 0) ("退出码 " + $missingArrivalBuild.Code)
    Remove-Item -LiteralPath (Join-Path $missingArrival.Root 'csharp\WkAccess\BM\Navigation\RouteFollower.Arrival.cs') -Force
    $missingArrivalOut = Join-Path $verifyDir 'missing-arrival-out'
    $missingArrivalRun = Invoke-Batch (Join-Path $missingArrival.Tool 'run.bat') @('--out', $missingArrivalOut) (Join-Path $verifyDir 'missing-arrival-run.log') $missingArrival.Root
    Require-Check '缺失到达职责文件时构建失败退出 4' ($missingArrivalRun.Code -eq 4) ("实际 " + $missingArrivalRun.Code)
    Require-Check '缺失到达职责文件时不创建新报告' (-not (Test-Path -LiteralPath $missingArrivalOut)) $missingArrivalOut

    Test-RuntimeSourceChange 'arrival' 'csharp\WkAccess\BM\Navigation\RouteFollower.Arrival.cs'

    $missingState = New-CleanCopy 'missing-state'
    $missingStateBuild = Invoke-Dotnet @('build', $missingState.Project, '-c', 'Release', '--nologo', '-v', 'minimal', '-p:UseSharedCompilation=false') (Join-Path $verifyDir 'build-missing-state-ok.log') $missingState.Root
    Require-Check '缺失状态职责文件实验先成功构建' ($missingStateBuild.Code -eq 0) ("退出码 " + $missingStateBuild.Code)
    Remove-Item -LiteralPath (Join-Path $missingState.Root 'csharp\WkAccess\BM\Navigation\RouteFollower.State.cs') -Force
    $missingStateOut = Join-Path $verifyDir 'missing-state-out'
    $missingStateRun = Invoke-Batch (Join-Path $missingState.Tool 'run.bat') @('--out', $missingStateOut) (Join-Path $verifyDir 'missing-state-run.log') $missingState.Root
    Require-Check '缺失状态职责文件时构建失败退出 4' ($missingStateRun.Code -eq 4) ("实际 " + $missingStateRun.Code)
    Require-Check '缺失状态职责文件时不创建新报告' (-not (Test-Path -LiteralPath $missingStateOut)) $missingStateOut

    Test-RuntimeSourceChange 'state' 'csharp\WkAccess\BM\Navigation\RouteFollower.State.cs'

    $faultDefs = @(
        @{ Id = '01'; Name = '反向命中后不倒点序'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.Matching.cs'; Target = 'A2.2';
           Old = '        if (bestReverse) path.Reverse();';
           New = '        // [故障注入 01] 删除反向倒点序' },
        @{ Id = '02'; Name = '允许 300 厘米整报到达'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.Arrival.cs'; Target = 'C1.2';
           Old = '        if (goalDist < arriveCm && goalZCm < ArriveZCm && (!cacheEndGate || endHit || goalDist < CacheArriveGoalCm))';
           New = '        if (goalDist <= arriveCm && goalZCm < ArriveZCm && (!cacheEndGate || endHit || goalDist < CacheArriveGoalCm))' },
        @{ Id = '03'; Name = '移除常规目标高度拦截'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.Arrival.cs'; Target = 'C1.5';
           Old = '        if (goalDist < arriveCm && goalZCm < ArriveZCm && (!cacheEndGate || endHit || goalDist < CacheArriveGoalCm))';
           New = '        if (goalDist < arriveCm && (!cacheEndGate || endHit || goalDist < CacheArriveGoalCm))' },
        @{ Id = '04'; Name = '去掉 3500ms 偏离确认等待'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.Deviation.cs'; Target = 'B1.2';
           Old = '    const int OffRouteConfirmMs = 3500;';
           New = '    const int OffRouteConfirmMs = 0;' },
        @{ Id = '05'; Name = '去掉 900 厘米前进宽限'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.Deviation.cs'; Target = 'B1.8';
           Old = '    const float OffRouteProgressGraceCm = 900f;';
           New = '    const float OffRouteProgressGraceCm = float.MaxValue;' },
        @{ Id = '06'; Name = '取消换层 3000ms 冷却'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.Deviation.cs'; Target = 'B3.6';
           Old = '    const int FloorReplanCooldownMs = 3000;';
           New = '    const int FloorReplanCooldownMs = 0;' },
        @{ Id = '07'; Name = '剧情 CG 中继续跟随'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.State.cs'; Target = 'D3.3';
           Old = '        if (CgSpeaker.IsInCg)';
           New = '        if (false && CgSpeaker.IsInCg)' },
        @{ Id = '08'; Name = '楼梯也播横向纠偏'; File = 'csharp\WkAccess\BM\Navigation\NarrowCenterline.cs'; Target = 'D2.6';
           Old = '    public static bool WarnLateral => _active != null && _active.Label != "楼梯";';
           New = '    public static bool WarnLateral => _active != null;' },
        @{ Id = '09'; Name = '节点播报后追加同拍进度句'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.cs'; Target = 'B4.6';
           Regex = '(?s)if \(nodeSpoke\) _lastProgressM = \(int\)\(remaining / \(ProgressStepM \* 100f\)\) \* ProgressStepM;\s*else AnnounceProgress\(remaining, yaw, near, pos\);';
           New = 'AnnounceProgress(remaining, yaw, near, pos);' },
        @{ Id = '10'; Name = '删除 FinishFollow 的会话身份检查'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.State.cs'; Target = 'E3.3';
           Old = '        if (!ReferenceEquals(_session, session)) return;';
           New = '        // [故障注入 10] 删除 FinishFollow 的会话身份检查' },
        @{ Id = '11'; Name = '同层范围缩小到 299'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.Deviation.cs'; Target = 'B3.10';
           Old = 'const float FloorBandCm = 300f;'; New = 'const float FloorBandCm = 299f;' },
        @{ Id = '12'; Name = '距内置末点 300 整也放行'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.Arrival.cs'; Target = 'C2.7';
           Old = 'endPlanCm < CacheArriveEndCm'; New = 'endPlanCm <= CacheArriveEndCm' },
        @{ Id = '13'; Name = '角色为空时恢复用默认坐标'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.cs'; Target = 'A1.7';
           Regex = '(?s)                if \(!hasPos\)\r?\n                \{\r?\n                    FailureLog\.ReportCode\([\s\S]*?\r?\n                    return;\r?\n                \}\r?\n                FailureLog\.Recover\("导航", "路线跟随", "读取玩家", "已重新读到角色"\);';
           New = '                // [故障注入 13] 删除 hasPos 检查，恢复默认坐标参与导航' },
        @{ Id = '14'; Name = '把真实原点误当无效位置'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.cs'; Target = 'A1.10';
           Regex = 'if \(!hasPos\)(\r?\n\s*\{)';
           New = 'if (!hasPos || (pos.X == 0f && pos.Y == 0f && pos.Z == 0f))$1   // [故障注入 14]' },
        @{ Id = '15'; Name = '起步失败只清运行标志'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.State.cs'; Target = 'A1.8';
           Regex = '(?s)            _running = false;\r?\n            _owner = null;\r?\n            _backupGoal = null;\r?\n            _session = null;';
           New = '            _running = false;   // [故障注入 15] 只清运行标志，留下发起人和会话' },
        @{ Id = '16'; Name = '起步失败改用全局 Stop'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.State.cs'; Target = 'A1.8';
           Regex = '(?s)    static void FailStartup\(object session\)\r?\n    \{\r?\n        lock \(Lock\)\r?\n        \{\r?\n            if \(!IsSessionCurrent\(session\)\) return;\r?\n            _running = false;\r?\n            _owner = null;\r?\n            _backupGoal = null;\r?\n            _session = null;\r?\n            var entry = _tickEntry;\r?\n            _tickEntry = null;\r?\n            if \(entry != null\) GameFrameTick\.Unregister\(entry\);\r?\n        \}\r?\n    \}';
           New = '    static void FailStartup(object session) { Stop(); }   // [故障注入 16] 失败就清一切' },
        @{ Id = '17'; Name = '完全不校验起步身份'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.State.cs'; Target = 'E3.4';
           Old = 'lock (Lock) return ReferenceEquals(_session, session);';
           New = 'lock (Lock) return true;   // [故障注入 17] 完全不校验起步身份' },
        @{ Id = '18'; Name = '只校验运行标志，忽略起步身份'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.State.cs'; Target = 'E3.8';
           Old = 'lock (Lock) return ReferenceEquals(_session, session);';
           New = 'lock (Lock) return _running && !_stop;   // [故障注入 18] 只看运行标志' },
        @{ Id = '19'; Name = '嵌套启动后遗忘外层身份'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.State.cs'; Target = 'E5.6';
           Old = '_startupCall = previous;'; New = '_startupCall = null;' },
        @{ Id = '20'; Name = '起步计算中换目标仍共用旧身份'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.State.cs'; Target = 'E5.9';
           Old = 'if (_stop || _session?.Starting == true)'; New = 'if (_stop)' },
        @{ Id = '21'; Name = '未取到角色就清除剧情暂停'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.cs'; Target = 'E5.2';
           Regex = '(?s)                if \(!hasPos\)\r?\n                \{\r?\n                    FailureLog\.ReportCode\([\s\S]*?\r?\n                    return;\r?\n                \}\r?\n                FailureLog\.Recover\("导航", "路线跟随", "读取玩家", "已重新读到角色"\);';
           New = '                if (!hasPos) { _cgPaused = false; return; }   // [故障注入 21]' },
        @{ Id = '22'; Name = '角色消失仍使用默认朝向'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.cs'; Target = 'E5.4';
           Old = 'if (!hasHeading) return;'; New = 'if (!hasHeading) yaw = 0;' },
        @{ Id = '23'; Name = '剧情恢复覆盖玩家的主动请求'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.State.cs'; Target = 'E5.28';
           Old = 'if (!_needReplan && !_needRepath)'; New = 'if (!_needReplan)' },
        @{ Id = '24'; Name = '停止后仍接受旧失败反馈'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.State.cs'; Target = 'E5.8';
           Old = 'if (_startupCall is FollowSession active && !IsSessionCurrent(active))'; New = 'if (_startupCall is FollowSession active && _session != null && !IsSessionCurrent(active))' },
        @{ Id = '25'; Name = '全新起步继承旧目标的待消费重询'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.State.cs'; Target = 'E2.2';
           Old = "        // 2026-12-23 第二批：新目标不能继承旧目标的待消费重询、等待闸或内置末端闸门。`r`n        // 同一目标的重询/续航/换层不走这里，仍保留各自原有的等待与末端保护。`r`n        _needRepath = false;`r`n        _repathSilent = false;`r`n        _nextStepAtMs = 0;`r`n";
           New = "        // 2026-12-23 第二批：新目标不能继承旧目标的待消费重询、等待闸或内置末端闸门。`r`n        // 同一目标的重询/续航/换层不走这里，仍保留各自原有的等待与末端保护。`r`n        _nextStepAtMs = 0;`r`n" },
        @{ Id = '26'; Name = '切目标未清高差提示位'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.State.cs'; Target = 'E2.3';
           Old = "        // 2026-12-23 第二批：新目标不能继承旧目标的待消费重询、等待闸或内置末端闸门。`r`n        // 同一目标的重询/续航/换层不走这里，仍保留各自原有的等待与末端保护。`r`n        _needRepath = false;`r`n        _repathSilent = false;`r`n        _nextStepAtMs = 0;`r`n        _cacheRouteNarrow = false;`r`n        _cacheEndPt = default;`r`n        _cacheGateSpoke = false;`r`n";
           New = "        // 2026-12-23 第二批：新目标不能继承旧目标的待消费重询、等待闸或内置末端闸门。`r`n        // 同一目标的重询/续航/换层不走这里，仍保留各自原有的等待与末端保护。`r`n        _needRepath = false;`r`n        _repathSilent = false;`r`n        _nextStepAtMs = 0;`r`n        _cacheRouteNarrow = false;`r`n        _cacheEndPt = default;`r`n" },
        @{ Id = '27'; Name = '切目标未清旧内置末端'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.State.cs'; Target = 'E2.4';
           Old = "        // 2026-12-23 第二批：新目标不能继承旧目标的待消费重询、等待闸或内置末端闸门。`r`n        // 同一目标的重询/续航/换层不走这里，仍保留各自原有的等待与末端保护。`r`n        _needRepath = false;`r`n        _repathSilent = false;`r`n        _nextStepAtMs = 0;`r`n        _cacheRouteNarrow = false;`r`n        _cacheEndPt = default;`r`n        _cacheGateSpoke = false;`r`n";
           New = "        // 2026-12-23 第二批：新目标不能继承旧目标的待消费重询、等待闸或内置末端闸门。`r`n        // 同一目标的重询/续航/换层不走这里，仍保留各自原有的等待与末端保护。`r`n        _needRepath = false;`r`n        _repathSilent = false;`r`n        _nextStepAtMs = 0;`r`n        _cacheGateSpoke = false;`r`n" },
        @{ Id = '28'; Name = '切目标未清旧等待闸'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.State.cs'; Target = 'E2.6';
           Old = "        // 2026-12-23 第二批：新目标不能继承旧目标的待消费重询、等待闸或内置末端闸门。`r`n        // 同一目标的重询/续航/换层不走这里，仍保留各自原有的等待与末端保护。`r`n        _needRepath = false;`r`n        _repathSilent = false;`r`n        _nextStepAtMs = 0;`r`n        _cacheRouteNarrow = false;`r`n        _cacheEndPt = default;`r`n        _cacheGateSpoke = false;`r`n";
           New = "        // 2026-12-23 第二批：新目标不能继承旧目标的待消费重询、等待闸或内置末端闸门。`r`n        // 同一目标的重询/续航/换层不走这里，仍保留各自原有的等待与末端保护。`r`n        _needRepath = false;`r`n        _repathSilent = false;`r`n        _cacheRouteNarrow = false;`r`n        _cacheEndPt = default;`r`n        _cacheGateSpoke = false;`r`n" },
        @{ Id = '29'; Name = '把同目标等待也取消'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.cs'; Target = 'B2.6';
           Old = '            if (Environment.TickCount - _nextStepAtMs < 0) return;   // 静默期没到（原 Sleep(2000)）';
           New = '            if (Environment.TickCount - _nextStepAtMs < -1) return;   // [故障注入 29]' },
        @{ Id = '30'; Name = '关掉同目标内置末端保护'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.Arrival.cs'; Target = 'C2.1';
           Regex = '(?s)bool cacheEndGate = _cacheRouteNarrow\s*&& DistanceCm\(_cacheEndPt, new FVector\(_goalX, _goalY, _goalZ\)\) < ArriveCm;';
           New = 'bool cacheEndGate = false;   // [故障注入 30]' },
        @{ Id = '31'; Name = '取消窄桥同侧节流'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.cs'; Target = 'E2.5';
           Old = '                            if (side != _narrowWarnSide || nowTick - _narrowWarnTick > 2000)';
           New = '                            if (nowTick >= 0)   // [故障注入 31]' },
        @{ Id = '32'; Name = '永远不再报窄桥横向纠偏'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.cs'; Target = 'E2.22';
           Old = '                            if (side != _narrowWarnSide || nowTick - _narrowWarnTick > 2000)';
           New = '                            if (nowTick < 0)   // [故障注入 32]' }
    )
    if ($Stage -eq 'third') {
        $faultDefs += @(
            @{ Id = '33'; Name = '静默独木桥离开时仍叙述'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.cs'; Target = 'D2.7';
               Old = '                        if (!prevSilent) A11yTolk.Speak(surf.Length == 0 ? "过桥了" : $"过了{surf}", interrupt: false);';
               New = '                        if (!NarrowCenterline.Silent) A11yTolk.Speak(surf.Length == 0 ? "过桥了" : $"过了{surf}", interrupt: false);' },
            @{ Id = '34'; Name = '静默恢复重询失败时仍播报'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.cs'; Target = 'D3.7';
               Old = '                    if (ComputeRoute(pos, reason: who, silentFailure: silent))';
               New = '                    if (ComputeRoute(pos, reason: who))' },
            @{ Id = '35'; Name = '偏离进度退回 float'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.Deviation.cs'; Target = 'B1.6';
               Old = '            double offRouteProgressCm = PreciseProgressAt(_path, projSegment, pos);';
               New = '                    double offRouteProgressCm = projWalked;   // [故障注入 35]' },
            @{ Id = '36'; Name = '把 900 厘米宽限改成 899'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.Deviation.cs'; Target = 'B1.5';
               Old = '    const float OffRouteProgressGraceCm = 900f;';
               New = '    const float OffRouteProgressGraceCm = 899f;' },
            @{ Id = '37'; Name = '静默参数误吞所有失败播报'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.cs'; Target = 'B4.3';
               Old = '                    SpeakNoPath(origin, goal, silentFailure);';
               New = '                    SpeakNoPath(origin, goal, true);   // [故障注入 37]' },
            @{ Id = '38'; Name = '关掉窄桥安全纠偏'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.cs'; Target = 'D2.1';
               Old = '                    if (NarrowCenterline.WarnLateral)';
               New = '                    if (false && NarrowCenterline.WarnLateral)' },
            @{ Id = '39'; Name = '累计前缀相减不处理舍入'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.Deviation.cs'; Target = 'B1.28';
               Old = 'offRouteProgressCm - _offRouteStartProgress + roundoff'; New = 'offRouteProgressCm - _offRouteStartProgress' },
            @{ Id = '40'; Name = '同桥换目的地仍锁旧方向'; File = 'csharp\WkAccess\BM\Navigation\NarrowCenterline.cs'; Target = 'E2.25';
               Old = 'wasInside && !newDestination &&'; New = 'wasInside &&' },
            @{ Id = '41'; Name = '新目标沿用旧换层时间'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.State.cs'; Target = 'E2.29';
               Old = "            _floorReplanCount = 0;`r`n            _floorReplanTick = 0L;`r`n            _lastTickZ = float.NaN;`r`n        }`r`n        _targetName = name;";
               New = "            _floorReplanCount = 0;`r`n            // 未清换层时间`r`n            _lastTickZ = float.NaN;`r`n        }`r`n        _targetName = name;" },
            @{ Id = '42'; Name = '末段失败保留错误的接力下标'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.cs'; Target = 'D3.12';
               Old = '            RestoreLeg();'; New = '            // 未恢复接力进度' },
            @{ Id = '43'; Name = '桥中掉头不重置转折提示'; File = 'csharp\WkAccess\BM\Navigation\NarrowCenterline.cs'; Target = 'E2.34';
               Old = 'if (!wasInside || changedLine || bestDir != prevDir)'; New = 'if (!wasInside || changedLine)' },
            @{ Id = '44'; Name = '允许旧接力结果覆盖新会话'; File = 'csharp\WkAccess\BM\Navigation\RouteFollower.State.cs'; Target = 'D3.18';
               Old = '(!ReferenceEquals(step, _session) || _needReplan)'; New = '_needReplan' }
        )
    }

    $diagnostics = @{
        '01'='选中点序与预期一致'; '02'='平面 300 Arrived 次数'; '03'='高差闸门播报'
        '04'='3400 前没有偏离重算记录'; '05'='前进 901 清零'; '06'='冷却内不新增重算'
        '07'='10001 触发剧情推进'; '08'='楼梯不报横向纠偏'; '09'='节点播报'; '10'='A 收尾没有误停 B'
        '11'='远段在同层带宽内才开始偏离计时'; '12'='末点平面门限 Arrived 次数'
        '13'='角色为空拍仍跟随'; '14'='原点拍已记录高度'; '15'='A1.8：CurrentOwner 清空'
        '16'='A1.8：停止标志未被全局置位'; '17'='冲刷后路径未算'; '18'='寻路只有 B 一次'
        '19'='最新路线末点'
        '20'='仍跟随新目标'
        '21'='剧情推进次数'
        '22'='没有位置不报方向'
        '23'='主动请求只播一次刷新'
        '24'='有效起步播报次数'
        '25'='A 与 B 各一次寻路'; '26'='切换后 B 独立提示一次'; '27'='切 B 后正常到达'
        '28'='14000 处理 B'; '29'='等待边界'; '30'='目标平面 200 不到'
        '31'='前后只纠正一次'; '32'='纠偏次数'
        '33'='离开那一拍仍无过桥句'; '34'='静默失败不念没有可走路径'
        '35'='900 没有新增寻路'; '36'='前进 899 仍重算'
        '37'='主动失败仍报没有可走路径'; '38'='横向 101 厘米报'
        '39'='寻路总数'; '40'='切换时方向'; '41'='新目标换层重算时刻'
        '42'='10800 接力游标'; '43'='掉头左转仅一次'; '44'='交接时新坐标'
    }
    foreach ($f in $faultDefs) {
        $copy = New-CleanCopy ('fault' + $f.Id)
        $targetFile = Join-Path $copy.Root $f.File
        if ($f.ContainsKey('Regex')) {
            Patch-Regex $targetFile $f.Regex $f.New
        } else {
            Patch-Source $targetFile $f.Old $f.New
        }
        $fb = Invoke-Dotnet @('build', $copy.Project, '-c', 'Release', '--nologo', '-v', 'minimal', '-p:UseSharedCompilation=false') (Join-Path $verifyDir ('fault-' + $f.Id + '-build.log')) $copy.Root
        $compileOk = $fb.Code -eq 0
        $faultOut = Join-Path $verifyDir ('fault-' + $f.Id + '-run')
        $frun = $null
        if ($compileOk) {
            $frun = Invoke-Dotnet @($copy.Dll, '--case', $f.Target, '--timestamp', 'SELFTEST-FAULT', '--out', $faultOut) (Join-Path $verifyDir ('fault-' + $f.Id + '-run.console.txt')) $copy.Root
        }
        $raw = Join-Path $faultOut ('raw\' + $f.Target + '.json')
        $diff = if ($compileOk -and $frun -and ($frun.Code -ne 0)) { First-Difference $raw } else { '未执行或退出码为 0' }
        $healthy = Read-Json (Join-Path $baseline1 ('raw\' + $f.Target + '.json'))
        $actual = if (Test-Path -LiteralPath $raw) { Read-Json $raw } else { $null }
        $detected = $compileOk -and $frun -and (Test-ReplayFault $f $healthy $actual $frun.Code)
        if ($f.Id -eq '01' -and $actual) {
            Require-Check '拒绝没有原始证据的非零退出' (!(Test-ReplayFault $f $healthy $null 4)) ''
            $actual.Checks = $healthy.Checks
            Require-Check '拒绝未命中指定检查的退出 3' (!(Test-ReplayFault $f $healthy $actual 3)) ''
        }
        if ($f.Id -eq '05' -and $actual) {
            $actual.ToolErrors += '无关工具失败'
            Require-Check '拒绝夹杂其他工具错误的退出 4' (!(Test-ReplayFault $f $healthy $actual 4)) ''
        }
        $runCode = -1
        if ($frun) { $runCode = $frun.Code }
        [void]$script:faults.Add([pscustomobject]@{
            Id = $f.Id; Name = $f.Name; File = $f.File; Target = $f.Target;
            CompileCode = $fb.Code; RunCode = $runCode;
            FirstDifference = $diff; Detected = $detected
        })
        [void](Add-Check ('故障 ' + $f.Id + ' 先编译成功') $compileOk ("退出码 " + $fb.Code))
        [void](Add-Check ('故障 ' + $f.Id + ' 由 ' + $f.Target + ' 回放发现') $detected $diff)
    }

    $formalAfter = Read-FormalHashes
    Require-Check '正式导航源码/JSON 前后哈希一致' ($formalBefore -eq $formalAfter) ''
    Require-Check '工具临时副本未改动正式输入' ($formalBefore -eq $formalAfter) ''
}
catch {
    [void](Add-Check '自测执行未中断' $false ($_.Exception.Message))
}
finally {
    $failed = @($script:checks | Where-Object { -not $_.Ok })
    $lines = New-Object System.Collections.ArrayList
    [void]$lines.Add('RouteFollowCheck 自测')
    [void]$lines.Add('验证目录：' + $verifyDir)
    [void]$lines.Add('自测检查：' + $script:checks.Count + '；通过 ' + ($script:checks.Count - $failed.Count) + '；失败 ' + $failed.Count)
    [void]$lines.Add('')
    foreach ($c in $script:checks) {
        [void]$lines.Add((($(if ($c.Ok) { '通过' } else { '失败' })) + '  ' + $c.Name + '  ' + $c.Detail))
    }
    [void]$lines.Add('')
    [void]$lines.Add('故障注入汇总：')
    foreach ($f in $script:faults) {
        [void]$lines.Add(('  ' + $f.Id + ' ' + $f.Name + '；编译=' + $f.CompileCode + '；回放=' + $f.RunCode + '；场景=' + $f.Target + '；发现=' + $f.Detected + '；首次差异=' + $f.FirstDifference))
    }
    [void]$lines.Add('')
    [void]$lines.Add(('两轮对照、干净副本、缺失输入、清单缺场景、旧产物构建失败和 ' + $faultDefs.Count + ' 个行为故障的日志都在本验证目录。'))
    Write-Utf8 (Join-Path $verifyDir 'verification-summary.txt') ($lines -join "`n") $false
    if (-not $KeepCopies) {
        $tempBase = [System.IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
        foreach ($root in $script:tempRoots) {
            if ([string]::IsNullOrEmpty($root)) { continue }
            $full = [System.IO.Path]::GetFullPath($root).TrimEnd('\')
            if (-not $full.StartsWith($tempBase + '\', [System.StringComparison]::OrdinalIgnoreCase)) { continue }
            if ([IO.Path]::GetFileName($full) -notlike 'RF2-self-*') { continue }
            if (Test-Path -LiteralPath $full) { Remove-Item -LiteralPath $full -Recurse -Force -ErrorAction SilentlyContinue }
        }
    }
    Write-Output ''
    Write-Output ('自测结果：' + ($script:checks.Count - $failed.Count) + '/' + $script:checks.Count + ' 通过；验证目录 ' + $verifyDir)
}

if (@($script:checks | Where-Object { -not $_.Ok }).Count -gt 0) { exit 1 }
exit 0
