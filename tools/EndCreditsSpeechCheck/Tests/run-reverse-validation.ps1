# EndCreditsSpeechCheck 反向验证：仓库外独立副本每次只注入一处故障。
# 先确认构建成功，再核对源码诊断与指定场景行为；编译失败不算检出。
param(
    [string]$ToolRoot = "",
    [string]$FormalRoot = "",
    [string]$Only = ""
)

$ErrorActionPreference = "Continue"
$toolRoot = if ([string]::IsNullOrWhiteSpace($ToolRoot)) { Split-Path -Parent $PSScriptRoot } else { [IO.Path]::GetFullPath($ToolRoot) }
$repo = Split-Path -Parent (Split-Path -Parent $toolRoot)
if ([string]::IsNullOrWhiteSpace($FormalRoot)) { $FormalRoot = Join-Path $repo "csharp\WkAccess" }
$FormalRoot = [IO.Path]::GetFullPath($FormalRoot)
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$evidence = Join-Path $toolRoot ("reports\reverse-validation-" + $stamp)
$base = Join-Path ([IO.Path]::GetTempPath()) ("WkEndCreditsReverse-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $evidence -Force | Out-Null

$formalFiles = @(
    "ModMain.cs",
    "A11y\SpeechRouter.cs",
    "A11y\PassiveSpeech.cs",
    "A11y\BannerHold.cs",
    "A11y\ReflectCache.cs",
    "A11y\A11yTolk.cs",
    "A11y\NvdaDirect.cs",
    "BM\UI\EndCreditsAnnouncer.cs",
    "BM\UI\EndCreditsCatalog.cs",
    "A11yMod\Patches\GSUIPagePropWatch.cs",
    "A11yMod\GameFrameTick.cs"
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
    $groupTool = Join-Path $dir "tools\EndCreditsSpeechCheck"
    New-Item -ItemType Directory -Path $groupTool -Force | Out-Null
    foreach ($rel in $formalFiles) {
        $src = Join-Path $FormalRoot $rel
        $dst = Join-Path $dir "csharp\WkAccess\$rel"
        New-Item -ItemType Directory -Path (Split-Path -Parent $dst) -Force | Out-Null
        Copy-Item -LiteralPath $src -Destination $dst -Force
    }
    Get-ChildItem -LiteralPath $toolRoot -File | Where-Object { $_.Extension -in @(".cs", ".csproj", ".ps1") } |
        ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $groupTool $_.Name) -Force }
    return @{ Dir = $dir; ModRoot = (Join-Path $dir "csharp\WkAccess"); Tool = $groupTool }
}

$variants = @(
    @{ Group = "A"; Name = "A-ModMain片尾处理函数绕过路由直接PassiveSpeech"; File = "ModMain.cs";
       Old = "            ??= (text, ticket) => SpeechRouter.Submit(SpeechSource.EndCredits, text, ticket);";
       New = "            ??= (text, ticket) => PassiveSpeech.Announce(text);";
       SourceDiag = @("片尾接线不符：router=False");
       CaseId = 205; CaseMust = @("模块处理实际 SpeechSource 或次数不符") },
    @{ Group = "B"; Name = "B1-片尾来源误写成ItemDrop"; File = "ModMain.cs";
       Old = "SpeechSource.EndCredits"; New = "SpeechSource.ItemDrop";
       SourceDiag = @("片尾接线不符：router=False");
       CaseId = 205; CaseMust = @("source=ItemDrop") },
    @{ Group = "B"; Name = "B2-片尾来源误写成GuidePopbox"; File = "ModMain.cs";
       Old = "SpeechSource.EndCredits"; New = "SpeechSource.GuidePopbox";
       SourceDiag = @("片尾接线不符：router=False");
       CaseId = 205; CaseMust = @("source=GuidePopbox") },
    @{ Group = "C"; Name = "C-去掉Init片尾先退订"; File = "ModMain.cs";
       RemoveLine = "        EndCreditsAnnouncer.OnAnnounce -= endCreditsAnnounce;";
       SourceDiag = @("片尾接线不符：router=True, -= 0, += 1, 先减后加=False");
       CaseId = 213; CaseMust = @("模块处理实际 SpeechSource 或次数不符") },
    @{ Group = "D"; Name = "D-漏掉Init片尾正式订阅"; File = "ModMain.cs";
       RemoveLine = "        EndCreditsAnnouncer.OnAnnounce += endCreditsAnnounce;";
       SourceDiag = @("片尾接线不符：router=True, -= 1, += 0, 先减后加=False");
       CaseId = 205; CaseMust = @("成功送达文本、顺序或次数不符") },
    @{ Group = "E"; Name = "E-片尾整行事件重复发布"; File = "BM\UI\EndCreditsAnnouncer.cs";
       Old = "                OnAnnounce?.Invoke(line, ticket);";
       New = "                OnAnnounce?.Invoke(line, ticket);`n                OnAnnounce?.Invoke(line, ticket);";
       SourceDiag = @("OnAnnounce?.Invoke(line, ticket) 出现 2 次，预期 1");
       CaseId = 205; CaseMust = @("成功送达文本、顺序或次数不符") },
    @{ Group = "F"; Name = "F-删除EndCredits路由映射"; File = "A11y\SpeechRouter.cs";
       RemoveLine = "            case SpeechSource.EndCredits:";
       SourceDiag = @("SelectDelivery 映射不符：cases=GuidePopbox,ItemDrop,BenchMarkResult,ProgressReward,GeneralPopup,ChapterAward,CombatTracker,BossRushSettlement；");
       CaseId = 205; CaseMust = @("成功送达文本、顺序或次数不符") },
    @{ Group = "G"; Name = "G1-卸载漏退订片尾事件"; File = "ModMain.cs";
       RemoveLine = "        if (endCreditsAnnounce != null) EndCreditsAnnouncer.OnAnnounce -= endCreditsAnnounce;";
       SourceDiag = @("DeInit 退订/顺序不符：take=True, sub=False");
       CaseId = 213; CaseMust = @("模块处理实际 SpeechSource 或次数不符") },
    @{ Group = "G"; Name = "G2-卸载先清引用再取片尾委托"; File = "ModMain.cs";
       Old = "        var endCreditsAnnounce = _onEndCreditsAnnounce;`n        if (endCreditsAnnounce != null) EndCreditsAnnouncer.OnAnnounce -= endCreditsAnnounce;`n        _onEndCreditsAnnounce = null;";
       New = "        _onEndCreditsAnnounce = null;`n        var endCreditsAnnounce = _onEndCreditsAnnounce;`n        if (endCreditsAnnounce != null) EndCreditsAnnouncer.OnAnnounce -= endCreditsAnnounce;`n        _onEndCreditsAnnounce = null;";
       SourceDiag = @("DeInit 退订/顺序不符：take=True, sub=True, 同委托=True, 取先于退=True, 退先于清=False");
       CaseId = 213; CaseMust = @("模块处理实际 SpeechSource 或次数不符") },
    @{ Group = "H"; Name = "H-EndCredits模块恢复直接PassiveSpeech"; File = "BM\UI\EndCreditsAnnouncer.cs";
       Old = "                OnAnnounce?.Invoke(line, ticket);";
       New = "                PassiveSpeech.Announce(line);";
       SourceDiag = @("EndCreditsAnnouncer 仍直接调用 PassiveSpeech.Announce", "OnAnnounce?.Invoke(line, ticket) 出现 0 次，预期 1");
       CaseId = 205; CaseMust = @("模块处理实际 SpeechSource 或次数不符") },
    @{ Group = "I"; Name = "I-无直连备用误改为interrupt-true"; File = "BM\UI\EndCreditsAnnouncer.cs";
       Old = "            A11yTolk.Speak(fb, interrupt: false);";
       New = "            A11yTolk.Speak(fb, interrupt: true);";
       SourceDiag = @("无直连备用逐行被改动或误走排队通道");
       CaseId = 207; CaseMust = @("Tolk interrupt 参数不符") },
    @{ Group = "J"; Name = "J-直连忙时偷走下一行"; File = "BM\UI\EndCreditsAnnouncer.cs";
       RemoveLine = "                if (Busy()) return;   // 上一句还没念完：排队播报的规矩就是一句接一句";
       SourceDiag = @();
       CaseId = 206; CaseMust = @("被动忙时不得偷走下一行") },
    @{ Group = "K"; Name = "K-开场首句也走路由"; File = "BM\UI\EndCreditsAnnouncer.cs";
       Old = "        A11yTolk.Speak(First, interrupt: true);   // 抢断式报幕：先把这一句说出去，后面才一条条排队";
       New = "        OnAnnounce?.Invoke(First, new SpeechTicket());   // 抢断式报幕：先把这一句说出去，后面才一条条排队";
       SourceDiag = @("开场 Tolk 立即打断调用被改动");
       CaseId = 205; CaseMust = @("Tolk 实收文本、顺序或次数不符") },
    @{ Group = "L"; Name = "L-跳过后继续发下一行"; File = "BM\UI\EndCreditsAnnouncer.cs";
       Old = "            bool playing = Safe(() => GSB1UIUtil.GetEndingCreditsStat() == EEndingCreditsStat.Playing, false);";
       New = "            bool playing = true;";
       SourceDiag = @();
       CaseId = 209; CaseMust = @("跳过后应注销任务") },
    @{ Group = "M"; Name = "M-停止不退订页面构造"; File = "BM\UI\EndCreditsAnnouncer.cs";
       Old = "        if (handler != null)`n        {`n            try { GSUIPagePropWatch.Unsubscribe(handler); }";
       New = "        if (handler != null)`n        {`n            try { _ = handler; }";
       SourceDiag = @("Stop 的安装失效/对称退订结构不符");
       CaseId = 214; CaseMust = @("Stop两遍应只摘掉自身并保留旁听，实际订阅 2") },
    @{ Group = "N"; Name = "N-旧页面回调不核对安装身份"; File = "BM\UI\EndCreditsAnnouncer.cs";
       Old = "            if (!ReferenceEquals(install, _installToken) || !_installed) return;";
       New = "            if (!_installed) return;";
       SourceDiag = @("OnPageBuilt 缺少安装身份核对");
       CaseId = 221; CaseMust = @("新场登记前旧页面/旧帧回调不得创建任务") },
    @{ Group = "O"; Name = "O-旧帧回调不核对场身份"; File = "BM\UI\EndCreditsAnnouncer.cs";
       Old = "        if (!ReferenceEquals(install, _installToken) || !ReferenceEquals(scene, _sceneToken) || !_installed) return;";
       New = "        if (!ReferenceEquals(install, _installToken) || !_installed) return;";
       SourceDiag = @("Tick 缺少安装身份/场身份核对");
       CaseId = 222; CaseMust = @("换页后旧帧回调不得启动新场") },
    @{ Group = "P"; Name = "P-恢复按文字删第一条"; File = "BM\UI\EndCreditsAnnouncer.cs";
       Old = "            try { if (_lastTicket != null) PassiveSpeech.TryRemoveQueued(_lastTicket); } catch { }";
       New = "            try { PassiveSpeech.TryRemoveQueued(_lastSent); } catch { }";
       SourceDiag = @("StopCore 的凭据撤回/打断/Silence/注销清理缺失或仍按文本撤队");
       CaseId = 215; CaseMust = @("片尾末句已念完时，停止不得删除任何同文或不同文旁听消息") },
    @{ Group = "Q"; Name = "Q-片尾完全不撤回凭据"; File = "BM\UI\EndCreditsAnnouncer.cs";
       Old = "            try { if (_lastTicket != null) PassiveSpeech.TryRemoveQueued(_lastTicket); } catch { }";
       New = "            try { } catch { }";
       SourceDiag = @("StopCore 的凭据撤回/打断/Silence/注销清理缺失或仍按文本撤队");
       CaseId = 223; CaseMust = @("停止后应只移除片尾自己的凭据") },
    @{ Group = "R"; Name = "R-跨两行复用同一凭据"; File = "BM\UI\EndCreditsAnnouncer.cs";
       Old = "                var ticket = new SpeechTicket();";
       New = "                _lastTicket ??= new SpeechTicket();`n                var ticket = _lastTicket!;";
       SourceDiag = @("直连逐行的独立凭据生成/发布，或备用行清空凭据缺失");
       CaseId = 227; CaseMust = @("同一场连续两行必须各有独立凭据") },
    @{ Group = "S"; Name = "S-ModMain丢失片尾凭据"; File = "ModMain.cs";
       Old = "            ??= (text, ticket) => SpeechRouter.Submit(SpeechSource.EndCredits, text, ticket);";
       New = "            ??= (text, ticket) => SpeechRouter.Submit(SpeechSource.EndCredits, text);";
       SourceDiag = @("片尾接线不符：router=False");
       CaseId = 223; CaseMust = @("本场行应带着本次发布的凭据排在中间") },
    @{ Group = "T"; Name = "T-精确撤回时清空整队"; File = "A11y\PassiveSpeech.cs";
       Old = "                    if (ReferenceEquals(_queue[i].Ticket, ticket))`n                    {`n                        _queue.RemoveAt(i);`n                        return true;`n                    }";
       New = "                    if (ReferenceEquals(_queue[i].Ticket, ticket))`n                    {`n                        _queue.Clear();`n                        return true;`n                    }";
       SourceDiag = @();
       CaseId = 223; CaseMust = @("停止后应只移除片尾自己的凭据") },
    @{ Group = "U"; Name = "U-切换备用漏等上一行"; File = "BM\UI\EndCreditsAnnouncer.cs";
       RemoveLine = "            if (PassiveSpeech.IsQueued(_lastTicket)) return;";
       SourceDiag = @("备用分支缺少上一行待播保护或保护顺序不符");
       CaseId = 230; CaseMust = @("停止后仍有片尾待播行") },
    @{ Group = "V"; Name = "V-只保留凭据却抢先送出下一行"; File = "BM\UI\EndCreditsAnnouncer.cs";
       Old = "            if (PassiveSpeech.IsQueued(_lastTicket)) return;`n            var fb = lines[_idx++];`n            _speechChars += fb.Length;`n            _lastSent = fb;`n            // 备用 Tolk 逐行不进入被动队列，不产生可撤回项。`n            _lastTicket = null;";
       New = "            var fb = lines[_idx++];`n            _speechChars += fb.Length;`n            _lastSent = fb;`n            if (!PassiveSpeech.IsQueued(_lastTicket)) _lastTicket = null;";
       SourceDiag = @("备用分支缺少上一行待播保护或保护顺序不符");
       CaseId = 231; CaseMust = @("第一行未出队时就递交了下一行") },
    @{ Group = "W"; Name = "W-误用全队忙判断阻塞备用"; File = "BM\UI\EndCreditsAnnouncer.cs";
       Old = "            if (PassiveSpeech.IsQueued(_lastTicket)) return;";
       New = "            if (PassiveSpeech.IsSpeaking) return;";
       SourceDiag = @("备用分支缺少上一行待播保护或保护顺序不符");
       CaseId = 233; CaseMust = @("其他来源阻塞了备用逐行") }
)

$scan = @($variants | Where-Object { [string]::IsNullOrWhiteSpace($Only) -or $_.Group -eq $Only -or $_.Name -eq $Only })
if ($scan.Count -eq 0) { throw "未匹配到故障组 $Only" }
New-Item -ItemType Directory -Path $base -Force | Out-Null

$summary = New-Object System.Collections.Generic.List[string]
$summary.Add("EndCreditsSpeechCheck 反向故障验证")
$summary.Add("时间：$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')")
$summary.Add("每个变体在仓库外独立副本只改一处；先确认构建成功，再核对源码诊断和指定场景失败。")
$summary.Add("")
$okCount = 0
$groupOk = @{}; $groupTotal = @{}
foreach ($v in $scan) {
    if (-not $groupTotal.ContainsKey($v.Group)) { $groupTotal[$v.Group] = 0; $groupOk[$v.Group] = $true }
    $groupTotal[$v.Group]++
    $copy = New-VariantCopy $v.Name
    $target = Join-Path $copy.ModRoot $v.File
    $text = Read-Lf $target
    if ($v.ContainsKey("RemoveLine")) { $text = Remove-Line-One $text $v.RemoveLine $v.Name }
    else { $text = Replace-One $text $v.Old $v.New $v.Name }
    Write-Crlf $target $text
    Write-Utf8 (Join-Path $copy.Dir "mutation.txt") ("文件：$($v.File)`n" + $(if ($v.ContainsKey("RemoveLine")) { "移除行：$($v.RemoveLine)" } else { "替换：$($v.Old)`n为：$($v.New)" }))

    $proj = Join-Path $copy.Tool "EndCreditsSpeechCheck.csproj"
    $buildOut = & dotnet build $proj -c Release --nologo -v:minimal "-p:ModRoot=$($copy.ModRoot)" -p:NuGetAudit=false -p:UseSharedCompilation=false 2>&1
    $buildCode = $LASTEXITCODE
    Write-Utf8 (Join-Path $copy.Dir "build.txt") (($buildOut | ForEach-Object { $_.ToString() }) -join "`n")
    if ($buildCode -ne 0) {
        $summary.Add("$($v.Name)：编译失败，退出码 $buildCode（不能算检出）")
        $groupOk[$v.Group] = $false
        continue
    }
    $dll = Join-Path $copy.Tool "bin\Release\net8.0\EndCreditsSpeechCheck.dll"

    $missing = New-Object System.Collections.Generic.List[string]
    $srcOut = & dotnet $dll --mode migrated --root $copy.ModRoot --source-only 2>&1
    $srcCode = $LASTEXITCODE
    Write-Utf8 (Join-Path $copy.Dir "source.txt") (($srcOut | ForEach-Object { $_.ToString() }) -join "`n")
    $srcText = ($srcOut | ForEach-Object { $_.ToString() }) -join "`n"
    if ($v.SourceDiag.Count -gt 0) {
        if ($srcCode -ne 3) { $missing.Add("源码检查退出码 $srcCode，预期 3") }
        foreach ($d in $v.SourceDiag) { if (-not $srcText.Contains($d)) { $missing.Add("缺少源码诊断：$d") } }
    } else {
        if ($srcCode -ne 0) { $missing.Add("本变体预期源码检查不失败，实际退出 $srcCode") }
    }

    $caseOut = & dotnet $dll --mode migrated --root $copy.ModRoot --case $v.CaseId 2>&1
    $caseCode = $LASTEXITCODE
    Write-Utf8 (Join-Path $copy.Dir "case.txt") (($caseOut | ForEach-Object { $_.ToString() }) -join "`n")
    $caseText = ($caseOut | ForEach-Object { $_.ToString() }) -join "`n"
    if ($caseCode -ne 3) { $missing.Add("场景退出码 $caseCode，预期 3") }
    if (-not $caseText.Contains("结果：失败")) { $missing.Add("场景未报告失败") }
    foreach ($m in $v.CaseMust) { if (-not $caseText.Contains($m)) { $missing.Add("场景输出缺少：$m") } }
    if ($caseText.Contains("执行错误：")) { $missing.Add("场景出现执行错误") }

    $dest = Join-Path $evidence $v.Name
    New-Item -ItemType Directory -Path $dest -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $copy.Dir "mutation.txt") -Destination $dest -Force
    Copy-Item -LiteralPath (Join-Path $copy.Dir "build.txt") -Destination $dest -Force
    Copy-Item -LiteralPath (Join-Path $copy.Dir "source.txt") -Destination $dest -Force
    Copy-Item -LiteralPath (Join-Path $copy.Dir "case.txt") -Destination $dest -Force

    $ok = ($missing.Count -eq 0)
    if ($ok) { $okCount++ } else { $groupOk[$v.Group] = $false }
    $summary.Add("$($v.Name)：构建成功；源码检查退出 $srcCode；场景 $($v.CaseId) 退出 $caseCode；" + $(if ($ok) { "已检出指定故障" } else { "未通过" }))
    if (-not $ok) { foreach ($m in $missing) { $summary.Add("  " + $m) } }
    $summary.Add("  证据：$($v.Name)")
    $summary.Add("")
}
$detectedGroups = 0
foreach ($g in @($groupTotal.Keys | Sort-Object)) { if ($groupOk[$g]) { $detectedGroups++ } }
$summary.Add("指定故障组检出：$detectedGroups/$($groupTotal.Count)")
$summary.Add("指定故障变体检出：$okCount/$($scan.Count)")
$summaryPath = Join-Path $evidence "反向验证汇总.txt"
Write-Utf8 $summaryPath ($summary -join "`r`n")
$summary | ForEach-Object { Write-Output $_ }
Write-Output "汇总证据：$summaryPath"
$resolvedBase = (Resolve-Path -LiteralPath $base).Path
$tempRoot = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path.TrimEnd('\')
if ((Split-Path -Parent $resolvedBase) -eq $tempRoot -and (Split-Path -Leaf $resolvedBase) -match '^WkEndCreditsReverse-[0-9a-f]{32}$') {
    Remove-Item -LiteralPath $resolvedBase -Recurse -Force
}
if ($okCount -ne $scan.Count) { exit 1 }
exit 0
