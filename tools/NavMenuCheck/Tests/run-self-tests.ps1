param(
    [string]$NavMenuStoryMenuSource = "",
    [string]$NavMenuTeleportSource = "",
    [ValidateSet('S0', 'S1', 'S2')][string]$NavMenuStage = "S2"
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$OutputEncoding = New-Object System.Text.UTF8Encoding($false)

$toolDir = Split-Path -Parent $PSScriptRoot
$repoRoot = (Resolve-Path (Join-Path $toolDir '..\..')).Path
$dll = Join-Path $toolDir 'bin\Release\net8.0\NavMenuCheck.dll'
$runPs1 = Join-Path $toolDir 'run.ps1'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$selfRoot = Join-Path $toolDir ('reports\self-tests\' + $stamp)
New-Item -ItemType Directory -Path $selfRoot -Force | Out-Null
$script:summary = New-Object System.Collections.Generic.List[string]

function Write-Utf8([string]$Path, [string]$Text) {
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { [IO.Directory]::CreateDirectory($dir) | Out-Null }
    [IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($false)))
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

function Add-Result([string]$Name, [bool]$Ok, [string]$Detail) {
    $line = ("{0}`t{1}`t{2}" -f $Name, ($(if ($Ok) { 'PASS' } else { 'FAIL' })), $Detail)
    $script:summary.Add($line)
    Write-Output $line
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
    New-Item -ItemType Directory -Path $nav -Force | Out-Null
    $a11y = Join-Path $Root 'csharp\WkAccess\A11y'
    New-Item -ItemType Directory -Path $a11y -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\A11y\FailureLog.cs') `
        -Destination (Join-Path $a11y 'FailureLog.cs') -Force
    $repoNav = Join-Path $repoRoot 'csharp\WkAccess\BM\Navigation'
    $all = @()
    foreach ($name in @('NavMenu.cs', 'AreasData.cs', 'TeleportHelper.cs')) {
        $dst = Join-Path $nav $name
        Copy-Item -LiteralPath (Join-Path $repoNav $name) -Destination $dst -Force
        $all += $dst
    }
    $extra = @()
    $storySource = if (-not [string]::IsNullOrWhiteSpace($NavMenuStoryMenuSource)) {
        $NavMenuStoryMenuSource
    } elseif ($NavMenuStage -eq 'S1' -or $NavMenuStage -eq 'S2') {
        Join-Path $repoNav 'NavMenu.StoryMenu.cs'
    } else { '' }
    $teleportSource = if (-not [string]::IsNullOrWhiteSpace($NavMenuTeleportSource)) {
        $NavMenuTeleportSource
    } elseif ($NavMenuStage -eq 'S2') {
        Join-Path $repoNav 'NavMenu.Teleport.cs'
    } else { '' }
    foreach ($pair in @(
        @{ Path = $storySource; Name = 'NavMenu.StoryMenu.cs' },
        @{ Path = $teleportSource; Name = 'NavMenu.Teleport.cs' })) {
        if (-not [string]::IsNullOrWhiteSpace($pair.Path)) {
            if (-not (Test-Path -LiteralPath $pair.Path -PathType Leaf)) {
                throw "显式额外源码不存在：$($pair.Path)"
            }
            Copy-Item -LiteralPath $pair.Path -Destination (Join-Path $nav $pair.Name) -Force
            $extra += (Join-Path $nav $pair.Name)
            $all += (Join-Path $nav $pair.Name)
        }
    }
    return [pscustomobject]@{
        Nav = $nav
        Main = (Join-Path $nav 'NavMenu.cs')
        Extra = $extra
        All = $all
    }
}

function Build-Temp([string]$Project, [string]$LogPath) {
    $buildArgs = @('dotnet', 'build', $Project, '-c', 'Release', '--nologo', '-v', 'minimal', ('-p:NavMenuStage=' + $NavMenuStage))
    if (-not [string]::IsNullOrWhiteSpace($NavMenuStoryMenuSource)) {
        $buildArgs += ('-p:NavMenuStoryMenuSource=' + (Join-Path (Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $Project)) ) 'csharp\WkAccess\BM\Navigation\NavMenu.StoryMenu.cs'))
    }
    if (-not [string]::IsNullOrWhiteSpace($NavMenuTeleportSource)) {
        $buildArgs += ('-p:NavMenuTeleportSource=' + (Join-Path (Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $Project)) ) 'csharp\WkAccess\BM\Navigation\NavMenu.Teleport.cs'))
    }
    return Invoke-Cmd $buildArgs $LogPath
}

function New-ReverseCopy([string]$Name) {
    $root = Join-Path $env:TEMP ('NavMenuCheck-reverse-' + $Name + '-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
    New-Item -ItemType Directory -Path $root -Force | Out-Null
    $tool = Copy-ToolTo $root
    $sources = Copy-SourcesTo $root
    return [pscustomobject]@{ Root = $root; Tool = $tool; Project = (Join-Path $tool 'NavMenuCheck.csproj'); Dll = (Join-Path $tool 'bin\Release\net8.0\NavMenuCheck.dll'); Sources = $sources }
}

function Apply-UniqueReplacement([object]$Sources, [string]$Old, [string]$New) {
    $files = @($Sources.All)
    $hits = @()
    $oldN = $Old.Replace("`r`n", "`n").Replace("`r", "`n")
    $newN = $New.Replace("`r`n", "`n").Replace("`r", "`n")
    foreach ($file in $files) {
        $text = [IO.File]::ReadAllText($file).Replace("`r`n", "`n").Replace("`r", "`n")
        $count = ([regex]::Matches($text, [regex]::Escape($oldN))).Count
        if ($count -gt 0) { $hits += [pscustomobject]@{ File = $file; Count = $count } }
    }
    $total = ($hits | Measure-Object -Property Count -Sum).Sum
    if ($total -ne 1) {
        throw "故障注入目标在显式源集合中不唯一或不存在：命中 $total 次；文本片段：$($Old.Substring(0, [Math]::Min(80, $Old.Length)))"
    }
    $file = $hits[0].File
    $text = [IO.File]::ReadAllText($file).Replace("`r`n", "`n").Replace("`r", "`n")
    $replaced = $text.Replace($oldN, $newN)
    if ($replaced -eq $text) { throw "故障注入替换未生效：$file" }
    Write-Utf8 $file $replaced
    return $file
}

function Apply-ToolReplacement([string]$Path, [string]$Old, [string]$New) {
    $oldN = $Old.Replace("`r`n", "`n").Replace("`r", "`n")
    $newN = $New.Replace("`r`n", "`n").Replace("`r", "`n")
    $text = [IO.File]::ReadAllText($Path).Replace("`r`n", "`n").Replace("`r", "`n")
    $count = ([regex]::Matches($text, [regex]::Escape($oldN))).Count
    if ($count -ne 1) { throw "工具自测注入目标不唯一：$Path 命中 $count 次" }
    Write-Utf8 $Path ($text.Replace($oldN, $newN))
}

function Copy-Evidence([string]$Root, [string]$Name) {
    $dir = Join-Path $selfRoot ('reverse\' + $Name)
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
    foreach ($f in @('case.json', 'run.stdout.txt', 'run.stderr.txt', 'build.log', 'changed-source.txt')) {
        $src = Join-Path $Root $f
        if (Test-Path -LiteralPath $src) { Copy-Item -LiteralPath $src -Destination (Join-Path $dir $f) -Force }
    }
}

Write-Output "自测目录：$selfRoot"

# ===== 1. 两次正式运行 + 逐例比较 =====
$formal1 = Join-Path $selfRoot 'formal-1'
$formal2 = Join-Path $selfRoot 'formal-2'
$env:NAVMENUCHECK_OUTDIR = $formal1
$env:NAVMENUCHECK_STAGE = $NavMenuStage
if (-not [string]::IsNullOrWhiteSpace($NavMenuStoryMenuSource)) { $env:NAVMENUCHECK_STORY_SOURCE = (Resolve-Path -LiteralPath $NavMenuStoryMenuSource).Path }
else { Remove-Item Env:\NAVMENUCHECK_STORY_SOURCE -ErrorAction SilentlyContinue }
if (-not [string]::IsNullOrWhiteSpace($NavMenuTeleportSource)) { $env:NAVMENUCHECK_TELEPORT_SOURCE = (Resolve-Path -LiteralPath $NavMenuTeleportSource).Path }
else { Remove-Item Env:\NAVMENUCHECK_TELEPORT_SOURCE -ErrorAction SilentlyContinue }

$r = Invoke-Cmd @('powershell.exe', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $runPs1) (Join-Path $selfRoot 'formal-1.console.txt')
Add-Result 'formal-run-1' ($r.Code -eq 0) ("exit=" + $r.Code)
if ($r.Code -ne 0) { Write-Utf8 (Join-Path $selfRoot 'self-test-summary.txt') ($script:summary -join "`n"); exit 4 }

$env:NAVMENUCHECK_OUTDIR = $formal2
$r2 = Invoke-Cmd @('powershell.exe', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $runPs1) (Join-Path $selfRoot 'formal-2.console.txt')
Add-Result 'formal-run-2' ($r2.Code -eq 0) ("exit=" + $r2.Code)
if ($r2.Code -ne 0) { Write-Utf8 (Join-Path $selfRoot 'self-test-summary.txt') ($script:summary -join "`n"); exit 4 }

$cmp = Invoke-Cmd @('dotnet', $dll, '--compare', $formal1, $formal2) (Join-Path $selfRoot 'compare.txt')
Add-Result 'formal-compare' ($cmp.Code -eq 0) ("exit=" + $cmp.Code)
if ($cmp.Code -ne 0) { Write-Utf8 (Join-Path $selfRoot 'self-test-summary.txt') ($script:summary -join "`n"); exit 4 }

# 只改报告副本，不能覆盖正式运行结果。两边漏同一例时也必须失败。
foreach ($kind in @('partial', 'tampered', 'duplicate')) {
    $bad = Join-Path $selfRoot ('compare-' + $kind)
    [IO.Directory]::CreateDirectory($bad) | Out-Null
    $cases = Join-Path $formal1 'cases'
    foreach ($file in (Get-ChildItem -LiteralPath $cases -Filter '*.json' -File)) {
        if ($kind -eq 'partial' -and $file.Name -ne 'S00-smoke.json') { continue }
        Copy-Item -LiteralPath $file.FullName -Destination $bad
    }
    $smoke = Join-Path $bad 'S00-smoke.json'
    if ($kind -eq 'tampered') {
        Apply-ToolReplacement $smoke '"Name": "read-mode"' '"Name": "altered-step"'
    } elseif ($kind -eq 'duplicate') {
        Copy-Item -LiteralPath $smoke -Destination (Join-Path $bad 'extra.json')
    }
    $check = Invoke-Cmd @('dotnet', $dll, '--compare', $bad, $bad) (Join-Path $selfRoot ("compare-$kind.log"))
    Add-Result "compare-$kind" ($check.Code -eq 4) ("exit=" + $check.Code)
    if ($check.Code -ne 4) { throw "compare-$kind 未拒绝损坏的证据" }
}
$reuse = Invoke-Cmd @('dotnet', $dll, '--all', '--outdir', $formal1) (Join-Path $selfRoot 'reuse.log')
Add-Result 'reject-used-report-dir' ($reuse.Code -eq 4) ("exit=" + $reuse.Code)
if ($reuse.Code -ne 4) { throw '未保护旧报告目录' }

# ===== 2. 反向故障副本 =====
$faults = @(
    @{
        Name = 'backspace-station-direct-exit'; Case = 'S02-backspace'; Expect = 'set-clock-and-first-back';
        Old = "A11yLog.Info(`"[NavMenu] 退格：站点表 → 线路表`");`n            Speak(`"返回线路列表，`" + SpeakCurrentText());`n            return true;";
        New = "A11yLog.Info(`"[NavMenu] 退格：站点表 → 线路表`");`n            Speak(`"退出导航`");`n            ExitMenuState();`n            return true;"
    },
    @{
        Name = 'backspace-150-boundary'; Case = 'S02-backspace'; Expect = 'at-150';
        Old = 'if (_lastBackAt != 0 && now - _lastBackAt < BackGuardMs) return true;';
        New = 'if (_lastBackAt != 0 && now - _lastBackAt <= BackGuardMs) return true;'
    },
    @{
        Name = 'handoff-by-name'; Case = 'S03-locks'; Expect = 'trylock-story-k-handoff';
        Old = 'if (old != null && !ReferenceEquals(old, newOwner)) UnlockSlot(old);';
        New = 'if (old != null && !string.Equals(old.Name, newOwner?.Name, System.StringComparison.Ordinal)) UnlockSlot(old);'
    },
    @{
        Name = 'cancel-lock-teleport-clears-locks'; Case = 'S06-teleport-locks'; Expect = 'confirm-cancel';
        Old = "_teleportChoice = true;   // 复位默认选项`n                CurrentMode = Mode.Idle;`n                Speak(`"已取消`");`n                return;";
        New = "_teleportChoice = true;   // 复位默认选项`n                OnTeleportArrived();`n                Speak(`"已取消`");`n                return;"
    },
    @{
        Name = 'confirm-uses-stale-coords'; Case = 'S07-teleport-dynamic'; Expect = 'move-and-confirm-success';
        Old = "var p = EnvironmentScanner.ResolveLiveTargetPos(pending.Actor);`n                tx = p.X; ty = p.Y; tz = p.Z;";
        New = "tx = pending.X; ty = pending.Y; tz = pending.Z;"
    },
    @{
        Name = 'interact-enemy-monster-quick'; Case = 'S07-teleport-dynamic'; Expect = 'confirm-interact-data';
        Old = 'monsterTeleport: monster && !mustLoad,';
        New = 'monsterTeleport: monster,'
    },
    @{
        Name = 'arrival-missing-interact-slot'; Case = 'S09-teleport-integration'; Expect = 'confirm-success-real';
        Old = "RouteFollower.StopIfOwner(landmark);`n            RouteFollower.StopIfOwner(enemy);`n            RouteFollower.StopIfOwner(interact);`n            RouteFollower.StopIfOwner(story);";
        New = "RouteFollower.StopIfOwner(landmark);`n            RouteFollower.StopIfOwner(enemy);`n            RouteFollower.StopIfOwner(story);"
    },
    @{
        Name = 'arrived-late-owner'; Case = 'S04-events'; Expect = 'flush-old-arrived';
        Old = 'UnlockSlot(owner);';
        New = 'UnlockSlot(keepInteract ? RouteFollower.CurrentOwner as NavPoint : owner);'
    },
    @{
        Name = 'stopped-late-owner'; Case = 'S12-auto-switch'; Expect = 'release';
        Old = 'UnlockSlot(owner);';
        New = 'UnlockSlot(!keepInteract ? RouteFollower.CurrentOwner as NavPoint : owner);'
    },
    @{
        Name = 'arrival-stops-new-target'; Case = 'S16-teleport-switch'; Expect = 'complete';
        Old = 'return () => ClearTeleportTargets(landmark, enemy, interact, story, revision);';
        New = 'return OnTeleportArrived;'
    },
    @{
        Name = 'arrival-closes-new-menu'; Case = 'S18-new-menu'; Expect = 'complete';
        Old = 'if (_menuRevision != revision) return;';
        New = '// 错误地关闭途中重开的菜单'
    }
)

foreach ($fault in $faults) {
    $copy = $null
    try {
        $copy = New-ReverseCopy $fault.Name
        $changed = Apply-UniqueReplacement $copy.Sources $fault.Old $fault.New
        Write-Utf8 (Join-Path $copy.Root 'changed-source.txt') ("changed=" + $changed + "`n")
        $build = Build-Temp $copy.Project (Join-Path $copy.Root 'build.log')
        if ($build.Code -ne 0) { throw "故障副本构建失败（exit=$($build.Code)）：$($fault.Name)" }
        $out = Join-Path $copy.Root 'case.json'
        $run = Invoke-Cmd @('dotnet', $copy.Dll, '--scenario', $fault.Case, '--out', $out) (Join-Path $copy.Root 'run.stdout.txt')
        Write-Utf8 (Join-Path $copy.Root 'run.stderr.txt') ''
        $failure = ''
        if (Test-Path -LiteralPath $out) {
            $j = Get-Content -LiteralPath $out -Raw | ConvertFrom-Json
            $failure = [string]$j.Failure
        }
        $ok = ($run.Code -eq 3) -and ($failure -like ('*' + $fault.Expect + '*'))
        Add-Result ('reverse-' + $fault.Name) $ok ("exit=$($run.Code); expect=$($fault.Expect); failure=$failure")
        Copy-Evidence $copy.Root $fault.Name
        if (-not $ok) { throw "反向故障未被指定案例抓到：$($fault.Name)" }
    } finally {
        if ($copy -and (Test-Path -LiteralPath $copy.Root)) { Remove-Item -LiteralPath $copy.Root -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

# ===== 3. 缺文件 / 构建失败 / 不运行旧 DLL =====
try {
    $copy = New-ReverseCopy 'missing-source'
    $build = Build-Temp $copy.Project (Join-Path $copy.Root 'build.log')
    if ($build.Code -ne 0) { throw '缺文件测试前置构建失败' }
    if (-not (Test-Path -LiteralPath $copy.Dll)) { throw '缺文件测试前置 DLL 不存在' }
    Remove-Item -LiteralPath $copy.Sources.Main -Force
    Remove-Item Env:\NAVMENUCHECK_STORY_SOURCE -ErrorAction SilentlyContinue
    Remove-Item Env:\NAVMENUCHECK_TELEPORT_SOURCE -ErrorAction SilentlyContinue
    $run = Invoke-Cmd @('powershell.exe', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $copy.Tool 'run.ps1')) (Join-Path $copy.Root 'run.stdout.txt')
    $ok = ($run.Code -eq 4) -and (-not (Test-Path -LiteralPath $copy.Dll))
    Add-Result 'missing-source-build-failure-no-old-dll' $ok ("exit=$($run.Code); dllExists=$(Test-Path -LiteralPath $copy.Dll)")
    Copy-Evidence $copy.Root 'missing-source'
    if (-not $ok) { throw '缺文件/构建失败/旧 DLL 保护自测失败' }
} finally {
    if ($copy -and (Test-Path -LiteralPath $copy.Root)) { Remove-Item -LiteralPath $copy.Root -Recurse -Force -ErrorAction SilentlyContinue }
}

# ===== 4. 运行中源码变化必须报工具失败 =====
try {
    $copy = New-ReverseCopy 'source-change'
    $build = Build-Temp $copy.Project (Join-Path $copy.Root 'build.log')
    if ($build.Code -ne 0) { throw '源码变化测试前置构建失败' }
    $stdout = Join-Path $copy.Root 'run.stdout.txt'
    $stderr = Join-Path $copy.Root 'run.stderr.txt'
    $startedMarker = Join-Path $copy.Root 'started.marker'
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = 'dotnet'
    $psi.Arguments = ('"' + $copy.Dll + '" --scenario S08-teleport-outcomes --out "' + (Join-Path $copy.Root 'case.json') + '" --started-marker "' + $startedMarker + '"')
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $p = [System.Diagnostics.Process]::Start($psi)
    $ready = $false
    for ($i = 0; $i -lt 150; $i++) {
        if (Test-Path -LiteralPath $startedMarker) { $ready = $true; break }
        if ($p.HasExited) { break }
        Start-Sleep -Milliseconds 100
    }
    if (-not $ready) { throw '源码变化测试未观察到子进程开始标记' }
    [IO.File]::AppendAllText($copy.Sources.Main, "`n// selftest source change`n", (New-Object System.Text.UTF8Encoding($false)))
    $outText = $p.StandardOutput.ReadToEnd()
    $errText = $p.StandardError.ReadToEnd()
    $p.WaitForExit()
    $exitCode = $p.ExitCode
    Write-Utf8 $stdout $outText
    Write-Utf8 $stderr $errText
    $text = $outText + $errText
    $ok = ($exitCode -eq 4) -and ($text -like '*运行中正式源码发生变化*')
    Add-Result 'running-source-change' $ok ("exit=$exitCode; detected=$($text -like '*运行中正式源码发生变化*')")
    Copy-Evidence $copy.Root 'source-change'
    if (-not $ok) { throw '运行中源码变化未被报出' }
} finally {
    if ($copy -and (Test-Path -LiteralPath $copy.Root)) { Remove-Item -LiteralPath $copy.Root -Recurse -Force -ErrorAction SilentlyContinue }
}

# ===== 5. 证据不完整（compare 输入缺失）必须报 4 =====
$missingDir = Join-Path $selfRoot 'missing-compare-dir'
$cmpMissing = Invoke-Cmd @('dotnet', $dll, '--compare', $missingDir, (Join-Path $selfRoot 'formal-1')) (Join-Path $selfRoot 'compare-missing.txt')
Add-Result 'compare-missing-evidence' ($cmpMissing.Code -eq 4) ("exit=" + $cmpMissing.Code)
if ($cmpMissing.Code -ne 4) { throw '证据不完整未报工具失败' }

# ===== 6. 未执行预定步骤必须失败 =====
try {
    $copy = New-ReverseCopy 'unexecuted-step'
    Apply-ToolReplacement (Join-Path $copy.Tool 'Scenarios.cs') `
        'Plan = new[] { "init", "read-mode" },' `
        'Plan = new[] { "init", "read-mode", "missing-step" },'
    $build = Build-Temp $copy.Project (Join-Path $copy.Root 'build.log')
    if ($build.Code -ne 0) { throw '预定步骤守卫测试前置构建失败' }
    $out = Join-Path $copy.Root 'case.json'
    $run = Invoke-Cmd @('dotnet', $copy.Dll, '--scenario', 'S00-smoke', '--out', $out) (Join-Path $copy.Root 'run.stdout.txt')
    Write-Utf8 (Join-Path $copy.Root 'run.stderr.txt') ''
    $failure = ''
    if (Test-Path -LiteralPath $out) {
        $j = Get-Content -LiteralPath $out -Raw | ConvertFrom-Json
        $failure = [string]$j.Failure
    }
    $ok = ($run.Code -eq 3) -and ($failure -like '*预定步骤未全部执行*')
    Add-Result 'unexecuted-step-guard' $ok ("exit=$($run.Code); failure=$failure")
    Copy-Evidence $copy.Root 'unexecuted-step'
    if (-not $ok) { throw '未执行预定步骤未被报出' }
} finally {
    if ($copy -and (Test-Path -LiteralPath $copy.Root)) { Remove-Item -LiteralPath $copy.Root -Recurse -Force -ErrorAction SilentlyContinue }
}

$script:summary.Add('')
$script:summary.Add("自测目录：$selfRoot")
Write-Utf8 (Join-Path $selfRoot 'self-test-summary.txt') ($script:summary -join "`n")
Write-Output ("自测汇总：" + (Join-Path $selfRoot 'self-test-summary.txt'))
exit 0
