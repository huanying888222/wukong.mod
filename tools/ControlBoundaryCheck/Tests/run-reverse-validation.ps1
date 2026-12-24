# ControlBoundaryCheck 反向验证：仓库外独立副本每次只注入一处故障。
# 运行前请把 TEMP/TMP 指向本人 scratch 下的独立临时目录；脚本只用本机依赖。
param(
    [string]$ToolRoot = "",
    [string]$FormalRoot = "",
    [string]$Only = ""
)

$ErrorActionPreference = "Stop"
$toolRoot = if ([string]::IsNullOrWhiteSpace($ToolRoot)) { Split-Path -Parent $PSScriptRoot } else { [IO.Path]::GetFullPath($ToolRoot) }
$repo = Split-Path -Parent (Split-Path -Parent $toolRoot)
if ([string]::IsNullOrWhiteSpace($FormalRoot)) { $FormalRoot = Join-Path $repo "csharp\WkAccess" }
$FormalRoot = [IO.Path]::GetFullPath($FormalRoot)
$stamp = (Get-Date -Format "yyyyMMdd-HHmmss") + "-" + [guid]::NewGuid().ToString("N").Substring(0,8)
$evidence = Join-Path $toolRoot ("reports\reverse-validation-" + $stamp)
$base = Join-Path ([IO.Path]::GetTempPath()) ("WkControlBoundaryReverse-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $evidence -Force | Out-Null

$formalFiles = @(
    "A11yMod\Features\Control\ControlCameraInput.cs",
    "ModMain.cs",
    "BM\SceneMonitor.Polling.cs",
    "BM\InteractMonitor.cs",
    "A11yMod\InteractSpeaker.cs",
    "A11yMod\EnvironmentScanSpeaker.cs",
    "A11yMod\CameraTurnKeys.cs",
    "A11yMod\GameTargetLock.cs",
    "BM\Features\Control\ControlGestureRules.cs",
    "BM\Features\Control\ControlLockAttemptToken.cs",
    "BM\Battle\AttackAlertMonitor.cs",
    "BM\Features\Control\ControlInteractTypeNames.cs",
    "BM\Features\Control\ControlAlertGate.cs",
    "A11yMod\Features\Control\ControlAlertSound.cs",
    # 正式链接、提取及源码核对的其余输入
    "BM\Navigation\EnvironmentScanner.cs",
    "BM\Navigation\XInputPoller.cs",
    "BM\Battle\CombatTracker.cs",
    "A11yMod\KeyboardPoller.cs",
    "A11yMod\KeyBindings.cs",
    "A11yMod\KeyCapture.cs"
)

function Read-Lf([string]$path) { return ([IO.File]::ReadAllText($path)).Replace("`r`n", "`n") }
function Write-Crlf([string]$path, [string]$text) {
    $dir = Split-Path -Parent $path
    if (-not [string]::IsNullOrWhiteSpace($dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    [IO.File]::WriteAllText($path, $text.Replace("`n", "`r`n"), (New-Object Text.UTF8Encoding($false)))
}
function Write-Utf8([string]$path, [string]$text) {
    $dir = Split-Path -Parent $path
    if (-not [string]::IsNullOrWhiteSpace($dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    [IO.File]::WriteAllText($path, $text, (New-Object Text.UTF8Encoding($false)))
}
function Assert-One([string]$text, [string]$needle, [string]$label) {
    $count = ([regex]::Matches($text, [regex]::Escape($needle))).Count
    if ($count -ne 1) { throw "$label：预期命中一次，实际 $count 次：$needle" }
}
function Replace-One([string]$text, [string]$old, [string]$new, [string]$label) {
    Assert-One $text $old $label
    return $text.Replace($old, $new)
}
function Remove-Line-One([string]$text, [string]$line, [string]$label) {
    $needle = $line + "`n"
    Assert-One $text $needle $label
    return $text.Replace($needle, "")
}
function New-VariantCopy([string]$name) {
    $dir = Join-Path $base $name
    $groupTool = Join-Path $dir "tools\ControlBoundaryCheck"
    New-Item -ItemType Directory -Path $groupTool -Force | Out-Null
    foreach ($rel in $formalFiles) {
        $src = Join-Path $FormalRoot $rel
        if (-not (Test-Path -LiteralPath $src)) { throw "缺少正式源码：$src" }
        $dst = Join-Path $dir "csharp\WkAccess\$rel"
        New-Item -ItemType Directory -Path (Split-Path -Parent $dst) -Force | Out-Null
        Copy-Item -LiteralPath $src -Destination $dst -Force
    }
    Get-ChildItem -LiteralPath $toolRoot -File | Where-Object { $_.Extension -in @(".cs", ".csproj", ".ps1") } |
        ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $groupTool $_.Name) -Force }
    return @{ Dir = $dir; ModRoot = (Join-Path $dir "csharp\WkAccess"); Tool = $groupTool }
}

$variants = @(
    @{ Name = "V01"; Desc = "C01 取消交互 UnitID 去重"; File = "BM\InteractMonitor.cs";
       RemoveLine = "        if (data.InteractiveUnitID == _lastUnitId) return;";
       Case = "C01"; SourceDiag = @("交互按 InteractiveUnitID 去重") },
    @{ Name = "V02"; Desc = "C03 让交互补报抢断"; File = "A11yMod\InteractSpeaker.cs";
       Old = "        A11yTolk.Speak(text, interrupt: false);";
       New = "        A11yTolk.Speak(text, interrupt: true);";
       Case = "C03"; SourceDiag = @("补报走追加通道且只一处") },
    @{ Name = "V03"; Desc = "C05 取消旧扫描代际保护"; File = "A11yMod\EnvironmentScanSpeaker.cs";
       Old = "                if (gen != SpeechGen || !_alive) return;";
       New = "                if (!_alive) return;";
       Case = "C05"; SourceDiag = @("扫描代际/存活检查两处") },
    @{ Name = "V04"; Desc = "C10 长按边界比较符改为大于等于"; File = "BM\Features\Control\ControlGestureRules.cs";
       Old = "public static bool IsLongHold(long heldMs, long longPressMs) => heldMs < 0 || heldMs > longPressMs;";
       New = "public static bool IsLongHold(long heldMs, long longPressMs) => heldMs < 0 || heldMs >= longPressMs;";
       Case = "C10"; SourceDiag = @() },
    @{ Name = "V05"; Desc = "C16 放行旧锁敌重试"; File = "A11yMod\GameTargetLock.cs";
       Old = "            if (!_attempt.IsCurrent(lockAttempt))";
       New = "            if (false && !_attempt.IsCurrent(lockAttempt))";
       Case = "C16"; SourceDiag = @() },
    @{ Name = "V06"; Desc = "C16 旧解锁不判废旧号"; File = "A11yMod\GameTargetLock.cs";
       RemoveLine = "            _attempt.Cancel();";
       Case = "C16"; SourceDiag = @("解锁请求作废旧号") },
    @{ Name = "V07"; Desc = "C17 退订保留错误接管标志"; File = "BM\Battle\AttackAlertMonitor.cs";
       Old = "        _eventDriven = false;`n        var previous = _battleEvents;";
       New = "        var previous = _battleEvents;";
       Case = "C17"; SourceDiag = @("退订先恢复为未接管再解绑旧事件集") },
    @{ Name = "V08"; Desc = "C17 订阅失败后不补跑 RefreshUnitSubs"; File = "BM\Battle\AttackAlertMonitor.cs";
       RemoveLine = "            RefreshUnitSubs();";
       Case = "C17"; SourceDiag = @("TryInit 先订阅单位进战斗再 RefreshUnitSubs") },
    @{ Name = "V09"; Desc = "C13 玩家按方向键不交还自动转视角"; File = "A11yMod\CameraTurnKeys.cs";
       RemoveLine = "            AutoPath.NotePlayerTurnedCamera(`"按了方向键`");";
       Case = "C13"; SourceDiag = @("方向键门禁通过且控制器可用才交还控制") },
    @{ Name = "V10"; Desc = "C08 方向音失败不再念兜底文字"; File = "A11yMod\Features\Control\ControlAlertSound.cs";
       Old = "        else A11yTolk.Speak(`"躲`", interrupt: true);";
       New = "        else { }";
       Case = "C08"; SourceDiag = @("兜底文字仍为「躲」") },
    @{ Name = "V11"; Desc = "C10 长按同时触发短按（长按判定恒假）"; File = "BM\Features\Control\ControlGestureRules.cs";
       Old = "public static bool IsLongHold(long heldMs, long longPressMs) => heldMs < 0 || heldMs > longPressMs;";
       New = "public static bool IsLongHold(long heldMs, long longPressMs) => false;";
       Case = "C10"; SourceDiag = @() },
    @{ Name = "V12"; Desc = "C18 切近目标仍追旧目标"; File = "A11yMod\GameTargetLock.cs";
       Old = 'CameraTurnKeys.CancelSeek("开始新的锁敌请求");'; New = ';';
       Case = "C18"; SourceDiag = @() },
    @{ Name = "V13"; Desc = "C19 放行旧帧"; File = "A11yMod\CameraTurnKeys.cs";
       Old = '_running && session == _session'; New = '_running';
       Case = "C19"; SourceDiag = @() },
    @{ Name = "V14"; Desc = "C20 停止不判废旧锁"; File = "A11yMod\CameraTurnKeys.cs";
       Old = 'global::WkAccess.BM.Features.Control.ControlLockAttemptToken.Shared.Cancel();'; New = ';';
       Case = "C20"; SourceDiag = @() },
    @{ Name = "V15"; Desc = "C21 全局事件忽略换图"; File = "BM\Battle\AttackAlertMonitor.cs";
       Old = '_globalSubscribed && ReferenceEquals(_global, col)'; New = '_globalSubscribed';
       Case = "C21"; SourceDiag = @() },
    @{ Name = "V16"; Desc = "C22 全局半订阅不回滚"; File = "BM\Battle\AttackAlertMonitor.cs";
       Old = "        catch (Exception ex)`n        {`n            UnsubscribeGlobal();"; New = "        catch (Exception ex)`n        {";
       Case = "C22"; SourceDiag = @() },
    @{ Name = "V17"; Desc = "C24 交互误记旧引用"; File = "BM\InteractMonitor.cs";
       Old = 'if (!_reannouncePending) _lastBestRef = newRef;'; New = '_lastBestRef = newRef;';
       Case = "C24"; SourceDiag = @() },
    @{ Name = "V18"; Desc = "C27 仅首次松开"; File = "A11yMod\KeyboardPoller.cs";
       Old = 'if (_upSeen.Add(key))'; New = 'if (!_upSeen.Add(key)) return; else';
       Case = "C27"; SourceDiag = @() },
    @{ Name = "V19"; Desc = "C28 旧键盘排队复活"; File = "A11yMod\KeyboardPoller.cs";
       Old = 'if (!_running || binding != _binding || !IsSlotOwner()) return;'; New = 'if (!_running) return;';
       Case = "C28"; SourceDiag = @() },
    @{ Name = "V20"; Desc = "C30 旧全解误伤新锁"; File = "BM\Navigation\XInputPoller.cs";
       Old = 'attempt != ControlLockAttemptToken.Shared.Snapshot'; New = 'false';
       Case = "C30"; SourceDiag = @() },
    @{ Name = "V21"; Desc = "C31 双击跨轮"; File = "BM\Navigation\XInputPoller.cs";
       Old = '_r3DownAt = _r3ReleasedAt = _rbDownAt = 0;'; New = '_r3DownAt = _rbDownAt = 0;';
       Case = "C31"; SourceDiag = @() },
    @{ Name = "V22"; Desc = "C33 只订一半仍停表"; File = "BM\SceneMonitor.Polling.cs";
       Old = 'alertNow, AttackAlertMonitor.FullySubscribed'; New = 'alertNow, AttackAlertMonitor.EventDriven';
       Case = "C33"; SourceDiag = @() },
    @{ Name = "V23"; Desc = "C26 旧长按抢占新计时"; File = "BM\Navigation\XInputPoller.cs";
       Old = 'if (!ReferenceEquals(owner, _timer)) return;'; New = ';';
       Case = "C26"; SourceDiag = @() }
)

$scan = @($variants | Where-Object { [string]::IsNullOrWhiteSpace($Only) -or $_.Name -eq $Only })
if ($scan.Count -eq 0) { throw "未匹配到故障组 $Only" }
New-Item -ItemType Directory -Path $base -Force | Out-Null

$summary = New-Object System.Collections.Generic.List[string]
$summary.Add("ControlBoundaryCheck 反向故障验证")
$summary.Add("时间：$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')")
$summary.Add("每个变体在仓库外独立副本只改一处；先确认构建成功，再核对源码诊断和指定场景失败。")
$summary.Add("")
$okCount = 0
foreach ($v in $scan) {
    $copy = New-VariantCopy $v.Name
    $target = Join-Path $copy.ModRoot $v.File
    $text = Read-Lf $target
    if ($v.ContainsKey("RemoveLine")) { $text = Remove-Line-One $text $v.RemoveLine $v.Name }
    else { $text = Replace-One $text $v.Old $v.New $v.Name }
    Write-Crlf $target $text
    Write-Utf8 (Join-Path $copy.Dir "mutation.txt") ("文件：$($v.File)`n" + $(if ($v.ContainsKey("RemoveLine")) { "移除行：$($v.RemoveLine)" } else { "替换：$($v.Old)`n为：$($v.New)" }))

    & (Join-Path $copy.Tool "MenuSource.ps1") $copy.ModRoot $copy.Tool
    $proj = Join-Path $copy.Tool "ControlBoundaryCheck.csproj"
    $buildOut = & dotnet build $proj -c Release --nologo -v:minimal "-p:ModRoot=$($copy.ModRoot)" -p:NuGetAudit=false -p:UseSharedCompilation=false 2>&1
    $buildCode = $LASTEXITCODE
    Write-Utf8 (Join-Path $copy.Dir "build.txt") (($buildOut | ForEach-Object { $_.ToString() }) -join "`n")
    if ($buildCode -ne 0) {
        $summary.Add("$($v.Name) $($v.Desc)：编译失败，退出码 $buildCode（不能算检出）")
        continue
    }
    $dll = Join-Path $copy.Tool "bin\Release\net8.0\ControlBoundaryCheck.dll"
    $missing = New-Object System.Collections.Generic.List[string]

    $srcOut = & dotnet $dll --root $copy.ModRoot --source-only 2>&1
    $srcCode = $LASTEXITCODE
    $srcText = ($srcOut | ForEach-Object { $_.ToString() }) -join "`n"
    Write-Utf8 (Join-Path $copy.Dir "source.txt") $srcText
    if ($srcCode -notin @(0,3)) { throw "source check error $srcCode" }
    if ($v.SourceDiag.Count -gt 0) {
        if ($srcCode -ne 3) { $missing.Add("源码检查退出码 $srcCode，预期 3") }
        foreach ($d in $v.SourceDiag) { if (-not $srcText.Contains($d)) { $missing.Add("缺少源码诊断：$d") } }
    }

    $caseOut = & dotnet $dll --case $v.Case --root $copy.ModRoot 2>&1
    $caseCode = $LASTEXITCODE
    $caseText = ($caseOut | ForEach-Object { $_.ToString() }) -join "`n"
    Write-Utf8 (Join-Path $copy.Dir "case.txt") $caseText
    if ($caseCode -ne 3) { $missing.Add("场景 $($v.Case) 退出码 $caseCode，预期 3") }
    if (-not $caseText.Contains("结果：失败")) { $missing.Add("场景未报告失败") }
    if ($caseText.Contains("执行错误：")) { $missing.Add("场景出现执行错误") }

    $dest = Join-Path $evidence $v.Name
    New-Item -ItemType Directory -Path $dest -Force | Out-Null
    foreach ($f in @("mutation.txt", "build.txt", "source.txt", "case.txt")) {
        Copy-Item -LiteralPath (Join-Path $copy.Dir $f) -Destination $dest -Force
    }
    $ok = ($missing.Count -eq 0)
    if ($ok) { $okCount++ }
    $summary.Add("$($v.Name) $($v.Desc)：构建成功；源码检查退出 $srcCode；场景 $($v.Case) 退出 $caseCode；" + $(if ($ok) { "已检出指定故障" } else { "未通过" }))
    if (-not $ok) { foreach ($m in $missing) { $summary.Add("  " + $m) } }
    $summary.Add("  证据：$($v.Name)")
    $summary.Add("")
}
$summary.Add("故障变体检出：$okCount/$($scan.Count)")
$summaryPath = Join-Path $evidence "反向验证汇总.txt"
Write-Utf8 $summaryPath ($summary -join "`r`n")
$summary | ForEach-Object { Write-Output $_ }
Write-Output "汇总证据：$summaryPath"
$resolvedBase = (Resolve-Path -LiteralPath $base).Path
$tempRoot = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path.TrimEnd('\')
if ((Split-Path -Parent $resolvedBase) -eq $tempRoot -and (Split-Path -Leaf $resolvedBase) -match '^WkControlBoundaryReverse-[0-9a-f]{32}$') {
    Remove-Item -LiteralPath $resolvedBase -Recurse -Force -ErrorAction SilentlyContinue
}
if ($okCount -ne $scan.Count) { exit 1 }
exit 0
