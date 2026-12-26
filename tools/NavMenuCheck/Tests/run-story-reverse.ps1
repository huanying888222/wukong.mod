param(
    [string]$OutRoot = ""
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$OutputEncoding = New-Object System.Text.UTF8Encoding($false)

$toolDir = Split-Path -Parent $PSScriptRoot
$repoRoot = (Resolve-Path (Join-Path $toolDir '..\..')).Path
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
if ([string]::IsNullOrWhiteSpace($OutRoot)) {
    $OutRoot = Join-Path $toolDir ('reports\story-reverse\' + $stamp)
} elseif (-not [IO.Path]::IsPathRooted($OutRoot)) {
    $OutRoot = Join-Path $repoRoot $OutRoot
}
if (Test-Path -LiteralPath $OutRoot) { throw "输出目录已存在，禁止覆盖旧证据：$OutRoot" }
New-Item -ItemType Directory -Path $OutRoot -Force | Out-Null
$script:rows = New-Object System.Collections.Generic.List[object]

function Write-Utf8([string]$Path, [string]$Text) {
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { [IO.Directory]::CreateDirectory($dir) | Out-Null }
    [IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($false)))
}

function Normalize([string]$Text) {
    return $Text.Replace("`r`n", "`n").Replace("`r", "`n")
}

function Invoke-Cmd([string[]]$Arguments, [string]$LogPath) {
    $prev = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $lines = & $Arguments[0] @($Arguments[1..($Arguments.Length - 1)]) 2>&1
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $prev
    }
    $text = ($lines | Out-String)
    if ($LogPath) { Write-Utf8 $LogPath $text }
    return [pscustomobject]@{ Code = $code; Text = $text }
}

function Copy-ToolTo([string]$Root) {
    $targetTool = Join-Path $Root 'tools\NavMenuCheck'
    New-Item -ItemType Directory -Path $targetTool -Force | Out-Null
    Get-ChildItem -LiteralPath $toolDir -File -Force | Where-Object {
        $_.Extension -in @('.cs', '.csproj', '.ps1', '.bat')
    } | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $targetTool $_.Name) -Force }
    Copy-Item -LiteralPath (Join-Path $toolDir 'Stubs') -Destination (Join-Path $targetTool 'Stubs') -Recurse -Force
    return $targetTool
}

function Copy-SourcesTo([string]$Root) {
    $nav = Join-Path $Root 'csharp\WkAccess\BM\Navigation'
    $a11y = Join-Path $Root 'csharp\WkAccess\A11y'
    New-Item -ItemType Directory -Path $nav -Force | Out-Null
    New-Item -ItemType Directory -Path $a11y -Force | Out-Null
    $repoNav = Join-Path $repoRoot 'csharp\WkAccess\BM\Navigation'
    Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\A11y\FailureLog.cs') `
        -Destination (Join-Path $a11y 'FailureLog.cs') -Force
    $all = @()
    foreach ($name in @('NavMenu.cs', 'AreasData.cs', 'TeleportHelper.cs', 'NavMenu.StoryMenu.cs', 'NavMenu.Teleport.cs')) {
        $dst = Join-Path $nav $name
        Copy-Item -LiteralPath (Join-Path $repoNav $name) -Destination $dst -Force
        $all += $dst
    }
    return [pscustomobject]@{ Nav = $nav; Story = (Join-Path $nav 'NavMenu.StoryMenu.cs'); All = $all }
}

function New-ReverseCopy([string]$Name) {
    $root = Join-Path $env:TEMP ('NavMenuStoryReverse-' + $Name + '-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
    New-Item -ItemType Directory -Path $root -Force | Out-Null
    $tool = Copy-ToolTo $root
    $sources = Copy-SourcesTo $root
    return [pscustomobject]@{
        Root = $root
        Tool = $tool
        Project = (Join-Path $tool 'NavMenuCheck.csproj')
        Dll = (Join-Path $tool 'bin\Release\net8.0\NavMenuCheck.dll')
        Sources = $sources
    }
}

function Apply-UniqueReplacement([object]$Sources, [string]$Old, [string]$New) {
    $oldN = Normalize $Old
    $newN = Normalize $New
    $hits = @()
    foreach ($file in $Sources.All) {
        $text = Normalize ([IO.File]::ReadAllText($file))
        $count = ([regex]::Matches($text, [regex]::Escape($oldN))).Count
        if ($count -gt 0) { $hits += [pscustomobject]@{ File = $file; Count = $count } }
    }
    $total = ($hits | Measure-Object -Property Count -Sum).Sum
    if ($total -ne 1) {
        throw "故障注入目标不唯一或不存在：命中 $total 次；片段：$($oldN.Substring(0, [Math]::Min(100, $oldN.Length)))"
    }
    $file = $hits[0].File
    $text = Normalize ([IO.File]::ReadAllText($file))
    $replaced = $text.Replace($oldN, $newN)
    if ($replaced -eq $text) { throw "故障注入未生效：$file" }
    Write-Utf8 $file $replaced
    return $file
}

# 以下故障全部只改临时副本里的正式 NavMenu.StoryMenu.cs；每条先成功编译，再由指定真实入口场景检出。
$faults = @(
    @{
        Name = '01-confirm-only-save'
        Case = 'A03-station-browse-exit'
        ExpectStep = 'main-down-2'
        ExpectFailure = '第1章线路1站点记忆：期望 1，实际 0'
        Description = '恢复为只有确认后才保存站点浏览位置（上下移动不记）'
        Replacements = @(
            @{
                Old = @'
        _sel = (_sel - 1 + _menuCount) % _menuCount;
        RememberCurrentBrowsePosition();
        SpeakCurrent();
'@
                New = @'
        _sel = (_sel - 1 + _menuCount) % _menuCount;
        SpeakCurrent();
'@
            },
            @{
                Old = @'
        _sel = (_sel + 1) % _menuCount;
        RememberCurrentBrowsePosition();
        SpeakCurrent();
'@
                New = @'
        _sel = (_sel + 1) % _menuCount;
        SpeakCurrent();
'@
            }
        )
    },
    @{
        Name = '02-shared-station-index-across-lines'
        Case = 'B01-main-and-side-independent'
        ExpectStep = 'enter-side1'
        ExpectFailure = '第1章线路2站点记忆：期望 0，实际 <无>'
        Description = '同一章不同线路共用第 0 个站点槽（串站）'
        Replacements = @(
            @{
                Old = 'if (_lastStationByChapterLine.TryGetValue((chapter, line), out int index) &&'
                New = 'if (_lastStationByChapterLine.TryGetValue((chapter, 0), out int index) &&'
            },
            @{
                Old = '_lastStationByChapterLine[(chapter.ChapterId, _lineSel)] = _sel;'
                New = '_lastStationByChapterLine[(chapter.ChapterId, 0)] = _sel;'
            }
        )
    },
    @{
        Name = '03-shared-line-index-across-chapters'
        Case = 'C01-ch1-to-ch2'
        ExpectStep = 'down-side2'
        ExpectFailure = '第1章线路记忆：期望 2，实际 <无>'
        Description = '不同章节共用同一份线路浏览位置'
        Replacements = @(
            @{
                Old = 'if (_lastLineByChapter.TryGetValue(chapter, out int index) &&'
                New = 'if (_lastLineByChapter.TryGetValue(0, out int index) &&'
            },
            @{
                Old = '_lastLineByChapter[chapter.ChapterId] = _sel;'
                New = '_lastLineByChapter[0] = _sel;'
            }
        )
    },
    @{
        Name = '04-return-overwrites-station-memory'
        Case = 'A04-return-and-reenter'
        ExpectStep = 'back-to-lines'
        ExpectFailure = '第1章线路1站点记忆：期望 2，实际 0'
        Description = '从站点表退格回线路表时用线路下标覆盖站点记忆'
        Replacements = @(
            @{
                Old = @'
            RememberCurrentBrowsePosition();
            _inStations = false;
            _sel = _lineSel;
            _menuCount = _lines?.Count ?? 0;
            RememberCurrentBrowsePosition();
            A11yLog.Info("[NavMenu] 退格：站点表 → 线路表");
'@
                New = @'
            RememberCurrentBrowsePosition();
            _inStations = false;
            _sel = _lineSel;
            _menuCount = _lines?.Count ?? 0;
            if (_menuChapter != null)
                _lastStationByChapterLine[(_menuChapter.ChapterId, _lineSel)] = _sel;
            A11yLog.Info("[NavMenu] 退格：站点表 → 线路表");
'@
            }
        )
    },
    @{
        Name = '05-restore-executes-confirm'
        Case = 'E02-restore-never-navigates'
        ExpectStep = 'restore'
        ExpectFailure = '已锁定，主线站3，前方，30米'
        Description = '恢复已有站点历史时错误再调一次 OnConfirm，自动锁定并启动导航'
        Replacements = @(
            @{
                Old = @'
            _sel = RestoreStationIndex(_menuChapter.ChapterId, lineIndex, _menuCount);
            RememberCurrentBrowsePosition();
'@
                New = @'
            _sel = RestoreStationIndex(_menuChapter.ChapterId, lineIndex, _menuCount);
            if (_lastStationByChapterLine.ContainsKey((_menuChapter.ChapterId, lineIndex)))
                OnConfirm();
            RememberCurrentBrowsePosition();
'@
            }
        )
    },
    @{
        Name = '06-reuse-stale-distance'
        Case = 'F04-distance-recomputed'
        ExpectStep = 'reopen-enter'
        ExpectFailure = '实际 [剧情菜单，距离章，共1条线路，1、主线 | 进入主线，共6站，6、浮屠界下层，175米]'
        Description = '按站名缓存第一次解析的距离，恢复时重复播放旧 175 米'
        Replacements = @(
            @{
                Old = '    static int _lastBackAt;'
                New = @'
    static int _lastBackAt;
    static readonly Dictionary<string, string> _badDistanceCacheForReverseTest = new();
'@
            },
            @{
                Old = @'
                if (res != null)
                {
                    double dx = res.Pos.X - playerPos.Value.X, dy = res.Pos.Y - playerPos.Value.Y;
                    double dist = System.Math.Sqrt(dx * dx + dy * dy) / 100.0;
                    sb.Append('，').Append((int)System.Math.Round(dist)).Append('米');
                }
'@
                New = @'
                if (res != null)
                {
                    if (!_badDistanceCacheForReverseTest.TryGetValue(st.Name, out string distanceText))
                    {
                        double dx = res.Pos.X - playerPos.Value.X, dy = res.Pos.Y - playerPos.Value.Y;
                        double dist = System.Math.Sqrt(dx * dx + dy * dy) / 100.0;
                        distanceText = ((int)System.Math.Round(dist)).ToString();
                        _badDistanceCacheForReverseTest[st.Name] = distanceText;
                    }
                    sb.Append('，').Append(distanceText).Append('米');
                }
'@
            }
        )
    },
    @{
        Name = '07-empty-line-resets-line-index'
        Case = 'D01-empty-line'
        ExpectStep = 'enter-empty'
        ExpectFailure = '仍停在原空线路：期望 1，实际 0'
        Description = '进入空线路失败后把线路焦点从原空线路错误归零'
        Replacements = @(
            @{
                Old = @'
                _menuCount = _lines.Count;
                _sel = lineIndex;
                Speak("该线路没有站点");
'@
                New = @'
                _menuCount = _lines.Count;
                _sel = 0;
                Speak("该线路没有站点");
'@
            }
        )
    },
    @{
        Name = '08-exit-clears-all-memory'
        Case = 'A03-station-browse-exit'
        ExpectStep = 'exit-long-up'
        ExpectFailure = '第1章线路1站点记忆：期望 9，实际 <无>'
        Description = '每次 ExitMenuState（菜单退出）都清空两份浏览记忆'
        Replacements = @(
            @{
                Old = @'
    static void ExitMenuState()
    {
        CurrentMode = Mode.Idle;
        _menuCount = 0;
'@
                New = @'
    static void ExitMenuState()
    {
        CurrentMode = Mode.Idle;
        _lastLineByChapter.Clear();
        _lastStationByChapterLine.Clear();
        _menuCount = 0;
'@
            }
        )
    }
)

$formalProject = Join-Path $toolDir 'NavMenuCheck.csproj'
$formalDll = Join-Path $toolDir 'bin\Release\net8.0\NavMenuCheck.dll'
$formalBuild = Invoke-Cmd @('dotnet', 'build', $formalProject, '-c', 'Release', '--nologo', '-v', 'minimal') (Join-Path $OutRoot 'formal-build.log')
if ($formalBuild.Code -ne 0 -or -not (Test-Path -LiteralPath $formalDll)) {
    throw "正式源码前置构建失败（exit=$($formalBuild.Code)）"
}
Write-Output "正式源码构建成功；开始独立临时副本故障注入。"

foreach ($fault in $faults) {
    $copy = $null
    $evidence = Join-Path $OutRoot $fault.Name
    New-Item -ItemType Directory -Path $evidence -Force | Out-Null
    try {
        $copy = New-ReverseCopy $fault.Name
        $changed = @()
        $ordinal = 0
        foreach ($replacement in $fault.Replacements) {
            $ordinal++
            $file = Apply-UniqueReplacement $copy.Sources $replacement.Old $replacement.New
            $changed += "replacement=$ordinal file=$($file.Substring($copy.Root.Length + 1))"
        }
        Write-Utf8 (Join-Path $copy.Root 'changed-source.txt') (($changed -join "`n") + "`n")
        Copy-Item -LiteralPath $copy.Sources.Story -Destination (Join-Path $evidence 'injected-NavMenu.StoryMenu.cs') -Force
        Write-Utf8 (Join-Path $evidence 'changed-source.txt') (($changed -join "`n") + "`n")

        $build = Invoke-Cmd @('dotnet', 'build', $copy.Project, '-c', 'Release', '--nologo', '-v', 'minimal') (Join-Path $evidence 'build.log')
        $buildOk = ($build.Code -eq 0) -and (Test-Path -LiteralPath $copy.Dll)
        Write-Utf8 (Join-Path $evidence 'build-exit.txt') ("exit=$($build.Code); dllExists=$(Test-Path -LiteralPath $copy.Dll)`n")
        if (-not $buildOk) { throw "故障副本未编译成功（exit=$($build.Code)）：$($fault.Name)" }
        Write-Output "[$($fault.Name)] 故障版本构建成功 exit=0"

        $caseJson = Join-Path $evidence 'case.json'
        $run = Invoke-Cmd @('dotnet', $copy.Dll, '--scenario', $fault.Case, '--out', $caseJson) (Join-Path $evidence 'run.stdout.txt')
        Write-Utf8 (Join-Path $evidence 'run.stderr.txt') ''
        if (-not (Test-Path -LiteralPath $caseJson)) { throw "故障副本没有生成案例 JSON：$($fault.Name)" }
        $report = Get-Content -LiteralPath $caseJson -Raw -Encoding utf8 | ConvertFrom-Json
        $failed = @($report.Business.Steps | Where-Object { $_.Failure } | Select-Object -First 1)
        $stepName = if ($failed.Count -gt 0) { [string]$failed[0].Name } else { '' }
        $failedStep = if ($failed.Count -gt 0) { $failed[0] } else { $null }
        $detected = ($run.Code -eq 3) -and ($stepName -eq $fault.ExpectStep) -and ($report.Id -eq $fault.Case) -and
                    ($report.Status -eq '失败') -and ([string]$failedStep.Failure).StartsWith('断言失败：') -and
                    ([string]$failedStep.Failure).Contains($fault.ExpectFailure) -and
                    ($report.Failure -eq ($stepName + '：' + $failedStep.Failure))

        $restoredJson = Join-Path $evidence 'restored-case.json'
        $restored = Invoke-Cmd @('dotnet', $formalDll, '--scenario', $fault.Case, '--out', $restoredJson) (Join-Path $evidence 'restored-run.stdout.txt')
        $restoredOk = ($restored.Code -eq 0) -and (Test-Path -LiteralPath $restoredJson)

        if ($restoredOk) {
            $clean = Get-Content -LiteralPath $restoredJson -Raw -Encoding utf8 | ConvertFrom-Json
            $restoredOk = ($clean.Id -eq $fault.Case) -and ($clean.Status -eq '通过') -and (-not $clean.Failure)
        }
        $row = [pscustomobject]@{
            Name = $fault.Name
            Description = $fault.Description
            Case = $fault.Case
            InjectedBuildExit = $build.Code
            InjectedBuildSucceeded = $buildOk
            FaultRunExit = $run.Code
            ExpectedFailedStep = $fault.ExpectStep
            ExpectedFailure = $fault.ExpectFailure
            ActualFailedStep = $stepName
            ActualFailure = [string]$report.Failure
            StepFailure = if ($failedStep) { [string]$failedStep.Failure } else { '' }
            StateBefore = if ($failedStep) { $failedStep.StateBefore } else { $null }
            StateAfter = if ($failedStep) { $failedStep.StateAfter } else { $null }
            DetectedAsExpected = $detected
            RestoredRunExit = $restored.Code
            RestoredPassed = $restoredOk
        }
        $script:rows.Add($row)
        [IO.File]::WriteAllText((Join-Path $evidence 'fault-result.json'), ($row | ConvertTo-Json -Depth 20), (New-Object System.Text.UTF8Encoding($false)))
        Write-Output ("[$($fault.Name)] 故障exit=$($run.Code) failedStep=$stepName detected=$detected restoredExit=$($restored.Code)")
        if (-not $detected) {
            throw "故障未被指定断言检出：$($fault.Name)；期望步骤=$($fault.ExpectStep)，实际=$stepName，failure=$($report.Failure)"
        }
        if (-not $restoredOk) { throw "恢复正式源码后未重新通过：$($fault.Name) exit=$($restored.Code)" }
    } finally {
        if ($copy -and (Test-Path -LiteralPath $copy.Root)) {
            Remove-Item -LiteralPath $copy.Root -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
}

$afterDir = Join-Path $OutRoot 'formal-after-restore-full'
$after = Invoke-Cmd @('dotnet', $formalDll, '--all', '--outdir', $afterDir) (Join-Path $OutRoot 'formal-after-restore-full.stdout.txt')
$script:rows.Add([pscustomobject]@{
    Name = 'formal-after-restore-full'
    Description = '八个独立故障副本结束后，正式源码全量回归'
    Case = 'ALL'
    InjectedBuildExit = $null
    InjectedBuildSucceeded = $null
    FaultRunExit = $after.Code
    ExpectedFailedStep = ''
    ActualFailedStep = ''
    ActualFailure = if ($after.Code -eq 0) { '' } else { 'formal full run failed' }
    StepFailure = ''
    StateBefore = $null
    StateAfter = $null
    DetectedAsExpected = ($after.Code -eq 0)
    RestoredRunExit = $after.Code
    RestoredPassed = ($after.Code -eq 0)
})
[IO.File]::WriteAllText((Join-Path $OutRoot 'reverse-summary.json'), ($script:rows | ConvertTo-Json -Depth 30), (New-Object System.Text.UTF8Encoding($false)))
$tsv = @("name`tcase`tinjectedBuildExit`tfaultRunExit`tactualFailedStep`tdetected`trestoredRunExit")
foreach ($row in $script:rows) {
    $tsv += ("{0}`t{1}`t{2}`t{3}`t{4}`t{5}`t{6}" -f $row.Name, $row.Case, $row.InjectedBuildExit, $row.FaultRunExit, $row.ActualFailedStep, $row.DetectedAsExpected, $row.RestoredRunExit)
}
Write-Utf8 (Join-Path $OutRoot 'reverse-summary.tsv') ($tsv -join "`n")
if ($after.Code -ne 0) { throw "正式源码恢复后的全量 NavMenuCheck 失败 exit=$($after.Code)" }
Write-Output "全部 8 个故障均先编译成功、由对应真实入口断言检出；恢复正式源码后逐例和全量均通过。"
Write-Output "证据目录：$OutRoot"
exit 0
