# PopupSpeechCheck 反向验证：在仓库外独立临时副本中逐组注入故障。
# 每组从干净迁移后副本开始，先确认构建成功，再要求 migrated 检查退出 3并命中指定源码诊断和场景行为。
param(
    [string]$PopupToolRoot = "",
    [string]$FormalRoot = "",
    [string]$OnlyGroup = "",
    [ValidateSet("S0", "S3", "S4")]
    [string]$SourceSet = "S4"
)

$ErrorActionPreference = "Stop"
$toolRoot = if ([string]::IsNullOrWhiteSpace($PopupToolRoot)) { Split-Path -Parent $PSScriptRoot } else { [IO.Path]::GetFullPath($PopupToolRoot) }
$repo = Split-Path -Parent (Split-Path -Parent $toolRoot)
if ([string]::IsNullOrWhiteSpace($FormalRoot)) { $FormalRoot = Join-Path $repo "csharp\WkAccess" }
$FormalRoot = [IO.Path]::GetFullPath($FormalRoot)
$stamp = (Get-Date -Format "yyyyMMdd-HHmmss") + "-" + [guid]::NewGuid().ToString("N").Substring(0,8)
$evidence = Join-Path $toolRoot ("reports\reverse-validation-" + $stamp)
$base = Join-Path ([IO.Path]::GetTempPath()) ("WkPopupReverse-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $evidence -Force | Out-Null

$formalFiles = @(
    "BM\Features\Reward\RewardRules.cs",
    "A11yMod\Features\Reward\AchievementSpeechPolicy.cs",
    "A11yMod\Features\Reward\ChapterCardSpeechPolicy.cs",
    "A11yMod\Features\Reward\DropSpeechPolicy.cs",
    "A11yMod\Features\Reward\GourdReplyPolicy.cs",
    "A11yMod\Features\Reward\GuideTipSpeechPolicy.cs",
    "A11yMod\Features\Reward\PopupTextPolicy.cs",
    "A11yMod\Features\Reward\ProgressRewardPolicy.cs",
    "A11yMod\Features\Reward\RewardComposition.cs",
    "A11y\ReflectCache.cs",
    "A11y\PassiveSpeech.cs",
    "A11y\BannerHold.cs",
    "A11y\SpeechRouter.cs",
    "BM\Features\Page\PageGuidePopboxReader.cs",
    "A11yMod\Features\Page\PageGuidePopboxPolicy.cs",
    "A11yMod\Features\Page\PageGuidePopboxPresenter.cs",
    "BM\UI\GuidePopboxSpeaker.cs",
    "BM\UI\CommTipsSpeaker.cs",
    "BM\UI\BenchMarkPage.cs", "A11yMod\BenchMarkAnnouncer.cs",
    "A11yMod\SettingsMenu.cs",
    "ModMain.cs"
) + @(
    switch ($SourceSet) {
        "S0" { "BM\UI\PopupSpeaker.cs" }
        "S3" { "BM\UI\PopupSpeaker.cs"; "BM\UI\PopupSpeaker.Progress.cs" }
        "S4" { "BM\UI\PopupSpeaker.cs"; "BM\UI\PopupSpeaker.Progress.cs"; "BM\UI\PopupSpeaker.Drops.cs" }
    }
)

function Assert-FormalSourceSet {
    foreach ($rel in $formalFiles) {
        if (-not (Test-Path -LiteralPath (Join-Path $FormalRoot $rel) -PathType Leaf)) {
            throw "源集合 $SourceSet 缺少正式文件：$rel（$FormalRoot）"
        }
    }
    $popupDir = Join-Path $FormalRoot "BM\UI"
    $actual = @(Get-ChildItem -LiteralPath $popupDir -Filter "PopupSpeaker*.cs" -File | ForEach-Object Name | Sort-Object)
    $expected = @($formalFiles | Where-Object { $_ -like "BM\UI\PopupSpeaker*.cs" } | ForEach-Object { Split-Path -Leaf $_ } | Sort-Object)
    if (($actual -join "|") -ne ($expected -join "|")) {
        throw "源集合 $SourceSet 与正式根中的 PopupSpeaker 文件不一致：实际 $($actual -join ',')；预期 $($expected -join ',')"
    }
}

Assert-FormalSourceSet

function Read-Lf([string]$path) {
    return ([IO.File]::ReadAllText($path)).Replace("`r`n", "`n")
}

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
    $groupTool = Join-Path $dir "tools\PopupSpeechCheck"
    $groupReports = Join-Path $dir "reports"
    New-Item -ItemType Directory -Path $groupTool -Force | Out-Null
    New-Item -ItemType Directory -Path $groupReports -Force | Out-Null
    foreach ($rel in $formalFiles) {
        $src = Join-Path $FormalRoot $rel
        $dst = Join-Path $dir "csharp\WkAccess\$rel"
        New-Item -ItemType Directory -Path (Split-Path -Parent $dst) -Force | Out-Null
        Copy-Item -LiteralPath $src -Destination $dst -Force
    }
    Get-ChildItem -LiteralPath $toolRoot -File | Where-Object { $_.Extension -in @(".cs", ".csproj", ".ps1") } |
        ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $groupTool $_.Name) -Force }
    return @{ Dir = $dir; Tool = $groupTool; ModRoot = (Join-Path $dir "csharp\WkAccess"); Reports = $groupReports }
}

$variants = @(
    @{
        Group = "A"; Name = "A-恢复TryAnnounce直接PassiveSpeech"
        File = "BM\UI\PopupSpeaker.cs"
        Old = "        OnPopupAnnounce?.Invoke(text);"
        New = "        PassiveSpeech.Announce(text);"
        Expect = "声音可能相同，但新事件和路由消失"
        SourceDiagnostics = @("PopupSpeaker 的直接 PassiveSpeech.Announce 数量为 1，预期 0")
        CaseFile = "case-101.txt"
        CaseMustContain = @("事件发布次数或文本不符", "模块处理/实际SpeechSource：（无）")
        CaseCounts = @("popup-event=0", "popup-route=0")
    },
    @{
        Group = "B"; Name = "B1-处理函数来源误写成ItemDrop"
        File = "ModMain.cs"
        Old = "SpeechSource.GeneralPopup"
        New = "SpeechSource.ItemDrop"
        Expect = "实际来源错误，即使最终声音相同也必须检出"
        SourceDiagnostics = @("ModMain.Init 的通用弹窗来源是 SpeechSource.ItemDrop，预期 SpeechSource.GeneralPopup")
        CaseFile = "case-101.txt"
        CaseMustContain = @("模块处理实际 SpeechSource 或文本不符", "source=ItemDrop")
        CaseCounts = @("popup-route=1")
    },
    @{
        Group = "B"; Name = "B2-处理函数来源误写成GuidePopbox"
        File = "ModMain.cs"
        Old = "SpeechSource.GeneralPopup"
        New = "SpeechSource.GuidePopbox"
        Expect = "实际来源错误，即使最终声音相同也必须检出"
        SourceDiagnostics = @("ModMain.Init 的通用弹窗来源是 SpeechSource.GuidePopbox，预期 SpeechSource.GeneralPopup")
        CaseFile = "case-101.txt"
        CaseMustContain = @("模块处理实际 SpeechSource 或文本不符", "source=GuidePopbox")
        CaseCounts = @("popup-route=1")
    },
    @{
        Group = "C"; Name = "C-去掉Init先退订"
        File = "ModMain.cs"
        RemoveLine = "        PopupSpeaker.OnPopupAnnounce -= popupAnnounce;"
        Expect = "Init执行两遍时处理函数叠加，送达两次"
        SourceDiagnostics = @("ModMain.Init 缺少或重复通用弹窗先退订（-=）：实际 0 次，预期 1")
        CaseFile = "case-1201.txt"
        CaseMustContain = @("模块处理实际 SpeechSource 或次数不符")
        CaseCounts = @("popup-route=2")
    },
    @{
        Group = "D"; Name = "D-漏掉Init正式订阅"
        File = "ModMain.cs"
        RemoveLine = "        PopupSpeaker.OnPopupAnnounce += popupAnnounce;"
        Expect = "事件仍发布但模块无处理、无送达"
        SourceDiagnostics = @("ModMain.Init 的通用弹窗正式订阅（+=）次数为 0，预期 1")
        CaseFile = "case-101.txt"
        CaseMustContain = @("成功送达文本、顺序或次数不符", "模块处理/实际SpeechSource：（无）")
        CaseCounts = @("popup-route=0", "tolk-receive=0")
    },
    @{
        Group = "E"; Name = "E-重复发布OnPopupAnnounce"
        File = "BM\UI\PopupSpeaker.cs"
        Old = "        OnPopupAnnounce?.Invoke(text);"
        New = "        OnPopupAnnounce?.Invoke(text);`n        OnPopupAnnounce?.Invoke(text);"
        Expect = "复查一次但事件与送达两次"
        SourceDiagnostics = @("整个 PopupSpeaker 的 OnPopupAnnounce 标识出现 3 次，预期仅为声明加一次发布")
        CaseFile = "case-101.txt"
        CaseMustContain = @("成功送达文本、顺序或次数不符", "事件发布/旁听：提示。继续 | 提示。继续")
        CaseCounts = @("popup-event=2", "popup-route=2")
    },
    @{
        Group = "F"; Name = "F-删除GeneralPopup路由映射"
        File = "A11y\SpeechRouter.cs"
        RemoveLine = "            case SpeechSource.GeneralPopup:"
        Expect = "事件仍发布、路由收到但无送达，映射检查也失败"
        SourceDiagnostics = @("SelectDelivery 未把 GuidePopbox、ItemDrop、BenchMarkResult、ProgressReward、GeneralPopup、ChapterAward、EndCredits、CombatTracker、BossRushSettlement 明确共同映射为 Passive，或默认分支被改动")
        CaseFile = "case-101.txt"
        CaseMustContain = @("成功送达文本、顺序或次数不符", "未登记的播报来源")
        CaseCounts = @("popup-route=1", "tolk-receive=0")
    },
    @{
        Group = "G"; Name = "G1-卸载漏退订"
        File = "ModMain.cs"
        RemoveLine = "        if (popupAnnounce != null) PopupSpeaker.OnPopupAnnounce -= popupAnnounce;"
        Expect = "旁听保留但模块错误接收"
        SourceDiagnostics = @("DeInit 的通用弹窗卸载退订（-=）次数为 0，预期 1")
        CaseFile = "case-1201.txt"
        CaseMustContain = @("模块处理实际 SpeechSource 或次数不符", "source=GeneralPopup text=提示。退订后")
        CaseCounts = @("popup-route=2")
    },
    @{
        Group = "G"; Name = "G2-卸载先清引用再取"
        File = "ModMain.cs"
        Old = "        var popupAnnounce = _onPopupAnnounce;`n        if (popupAnnounce != null) PopupSpeaker.OnPopupAnnounce -= popupAnnounce;`n        _onPopupAnnounce = null;"
        New = "        _onPopupAnnounce = null;`n        var popupAnnounce = _onPopupAnnounce;`n        if (popupAnnounce != null) PopupSpeaker.OnPopupAnnounce -= popupAnnounce;`n        _onPopupAnnounce = null;"
        Expect = "退订语句存在但取到null，旁听保留但模块错误接收"
        SourceDiagnostics = @("DeInit 必须先取出通用弹窗处理函数，再判空退订，最后清空 _onPopupAnnounce")
        CaseFile = "case-1201.txt"
        CaseMustContain = @("模块处理实际 SpeechSource 或次数不符", "source=GeneralPopup text=提示。退订后")
        CaseCounts = @("popup-route=2")
    },
    @{
        Group = "H"; Name = "H-删除MDropMain早退"
        File = "BM\UI\PopupSpeaker.cs"
        RemoveLine = "        if ((EnPageID)page.PageID == EnPageID.MDropMain) return false;"
        Expect = "16号带诱饵文字被通用路径念出"
        SourceDiagnostics = @("通用弹窗 TryAnnounce 缺少 MDropMain 早退")
        CaseFile = "case-801.txt"
        CaseMustContain = @("成功送达文本、顺序或次数不符", "诱饵")
        CaseCounts = @("tolk-receive=2")
    },
    @{
        Group = "I"; Name = "I-移除WasJustAnnounced拦截"
        File = "BM\UI\PopupSpeaker.cs"
        Old = "        if (CommTipsSpeaker.WasJustAnnounced(text)) { _lastSeenText = text; return true; }"
        New = "        CommTipsSpeaker.WasJustAnnounced(text);"
        Expect = "保留查询但移除了拦截，40号同文命中后仍重复发布和送达"
        SourceDiagnostics = @("TryAnnounce 缺少 CommTipsSpeaker.WasJustAnnounced 命中后写防重并返回的拦截")
        CaseFile = "case-701.txt"
        CaseMustContain = @("成功送达文本、顺序或次数不符")
        CaseCounts = @("tolk-receive=3")
    },
    @{
        Group = "J"; Name = "J1-移除TryAnnounce复查"
        File = "BM\UI\PopupSpeaker.cs"
        Old = "        SpeechHistory.Add(text);`n        // 第三阶段第 3 项第四批：只发布整段文本，由 ModMain 接到 SpeechRouter；不在本类选通道。`n        OnPopupAnnounce?.Invoke(text);"
        New = "        // 第三阶段第 3 项第四批：只发布整段文本，由 ModMain 接到 SpeechRouter；不在本类选通道。`n        OnPopupAnnounce?.Invoke(text);"
        Expect = "复查调用为零，送达仍在"
        SourceDiagnostics = @("TryAnnounce 内 SpeechHistory.Add(text) 次数为 0，预期 1")
        CaseFile = "case-101.txt"
        CaseMustContain = @("复查调用/保留次数不符")
        CaseCounts = @("history-call=0", "history-add=0")
    },
    @{
        Group = "J"; Name = "J2-复查挪到发布之后"
        File = "BM\UI\PopupSpeaker.cs"
        Old = "        SpeechHistory.Add(text);`n        // 第三阶段第 3 项第四批：只发布整段文本，由 ModMain 接到 SpeechRouter；不在本类选通道。`n        OnPopupAnnounce?.Invoke(text);"
        New = "        // 第三阶段第 3 项第四批：只发布整段文本，由 ModMain 接到 SpeechRouter；不在本类选通道。`n        OnPopupAnnounce?.Invoke(text);`n        SpeechHistory.Add(text);"
        Expect = "次数相同但顺序错误：得先复查再发布与送达"
        SourceDiagnostics = @("TryAnnounce 必须先 SpeechHistory.Add 再发布 OnPopupAnnounce")
        CaseFile = "case-101.txt"
        CaseMustContain = @("复查必须在发布与送达之前")
        CaseCounts = @("history-call=1", "popup-event=1", "tolk-receive=1")
    },
    @{
        Group = "K"; Name = "K-删掉同文防重"
        File = "BM\UI\PopupSpeaker.cs"
        Old = "        if (text == _lastSeenText) return false;   // 内容没变 → 不重读（防同一条反复念）"
        New = "        // 内容没变 → 不重读（防同一条反复念）"
        Expect = "多入口通知重复发布和送达"
        SourceDiagnostics = @("TryAnnounce 缺少 text == _lastSeenText 同文防重")
        CaseFile = "case-101.txt"
        CaseMustContain = @("成功送达文本、顺序或次数不符")
        CaseCounts = @("popup-event=3", "tolk-receive=3")
    }
)

# 生命周期变体以完整行为证据判定，不能用源码匹配或任意非零退出代替。
$tickGuard = "if (!_running || !ReferenceEquals(_popupRun, run) || !IsSlotOwner()) return;"
$startGuard = "if (_running && ReferenceEquals(_popupRun, run) && IsSlotOwner())"
$lifetime = @(
    @{
        Group = "L"; Name = "L-激活不查归属"; Id = 2101
        Old = "if (run == null || !_running || !IsSlotOwner()) return;"
        New = "if (run == null || !_running) return;"
        Proof = @("开窗=True", "新玩家经验订阅=1", "Tolk:新消息")
    },
    @{
        Group = "M"; Name = "M-晚显示不查归属"; Id = 2102
        Old = "if (!_running || !IsSlotOwner() || page == null) return;"
        New = "if (!_running || page == null) return;"
        Proof = @("奖励订阅=1", "Tolk:新奖励")
    },
    @{
        Group = "N"; Name = "N-窗口委托不查归属"; Id = 2013
        Old = $tickGuard; New = "if (!_running || !ReferenceEquals(_popupRun, run)) return;"
        Proof = @("game-executed detail=OnWindowTick", "Tolk:旧实例文字")
    },
    @{
        Group = "O"; Name = "O-窗口委托不查启动轮次"; Id = 2104
        Old = $tickGuard; New = "if (!_running || !IsSlotOwner()) return;"
        Proof = @("game-executed detail=OnWindowTick", "Tolk:本轮新文字")
    },
    @{
        Group = "P"; Name = "P-启动委托不查归属"; Id = 2108
        Old = $startGuard; New = "if (_running && ReferenceEquals(_popupRun, run))"
        Proof = @("game-executed detail=Start", "经验、等级、灵光点订阅=1/1/1")
    },
    @{
        Group = "Q"; Name = "Q-启动委托不查轮次"; Id = 2109
        Old = $startGuard; New = "if (_running && IsSlotOwner())"
        Proof = @("game-executed detail=Start", "经验、等级、灵光点订阅=1/1/1")
    }
)
foreach ($v in $lifetime) {
    $v.File = "BM\UI\PopupSpeaker.cs"
    $v.SourceDiagnostics = @()
    $v.CaseFile = "case-$($v.Id).txt"
    if ($v.Id -in 2108,2109) {
        $v.CaseMustContain = $v.Proof + "结果：失败 - 启动任务订阅次数异常"
        $v.CaseCounts = @("history-call=0", "game-executed=1")
    } else {
        $v.CaseMustContain = $v.Proof + "结果：失败 - 复查调用/保留次数不符"
        $v.CaseCounts = @("history-call=1", "popup-event=1", "popup-route=1", "tolk-receive=1")
    }
    $v.Expect = "$($v.CaseFile) 应命中 $($v.CaseMustContain -join ',')"
}
$variants += $lifetime

# R-X 必须命中指定原文、次数和完整失败集合，且不能靠源码检查失败来过关。
$details = @(
    @{
        Group = "R"; Name = "R-重开不复位"; Id = 2008
        RemoveLine = "        if (_seenPageClosed && _seenPageId == (int)pageId) ResetPopupText();"
        Proof = "实际 提示。继续"; Receives = 1; Failures = @(2008,2202,2211,2218)
    },
    @{
        Group = "S"; Name = "S-枚举漏查隐藏"; Id = 2009
        Old = "v is not UnrealEngine.UMG.UWidget w || !CanReadPopupWidget(w)"
        New = "v is not UnrealEngine.UMG.UWidget w || !w.IsValidLowLevel()"
        Proof = "实际 提示。继续。旧按键"; Receives = 1; Failures = @(2009,2208)
    },
    @{
        Group = "T"; Name = "T-读失效字段"; Id = 2010
        Old = "return CanReadPopupWidget(widget) ? ReadWidgetText(widget) : null;"
        New = "return (!widget.IsValidLowLevel() || CanReadPopupWidget(widget)) ? ReadWidgetText(widget) : null;"
        Proof = "实际 提示。继续。失效按键"; Receives = 1; Failures = @(2010,2207,2213)
    },
    @{
        Group = "U"; Name = "U-空文清防重"; Id = 2011
        Old = "if ((EnPageID)page.PageID == EnPageID.Award) _lastSeenText = null;"
        New = "_lastSeenText = null;"
        Proof = "实际 提示。继续 | 提示。继续"; Receives = 2; Failures = @(2011)
    },
    @{
        Group = "V"; Name = "V-补全重报名"; Id = 2012
        Old = "if (!matches) return fullText;"
        New = "if (matches || !matches) return fullText;"
        Proof = "实际 获得灵蕴 | 灵蕴。材料。可供使用"; Receives = 2; Failures = @(2012,2210,2212,2214,2215)
    },
    @{
        Group = "W"; Name = "W-当前物品漏数量"; Id = 2209
        Old = "id == _id && count > 1"; New = "id == _id && count > 99"
        Proof = "实际 获得灵蕴"; Receives = 1; Failures = @(2209,2210,2215)
    },
    @{
        Group = "X"; Name = "X-静音首句也扣名"; Id = 2216
        Old = "previous == null || (previous._muted && !_muted)"; New = "previous == null"
        Proof = "实际 材料。可供使用"; Receives = 1; Failures = @(2216)
    }
)
foreach ($v in $details) {
    $v.File = "BM\UI\PopupSpeaker.cs"
    $v.SourceDiagnostics = @()
    $v.CaseFile = "case-$($v.Id).txt"
    $v.CaseMustContain = @("结果：失败 - 成功送达文本、顺序或次数不符", $v.Proof)
    $v.CaseCounts = @("tolk-receive=$($v.Receives)")
    $v.Expect = "$($v.CaseFile) 应命中 $($v.Proof)，失败集合 $($v.Failures -join ',')"
}
$variants += $details
if ($SourceSet -eq 'S4') {
    foreach ($timer in @(
        @{ Group = 'Y'; Name = 'Y-旧合句提前发布'; Field = '_dropCoalesceTicket'; Id = 3101; Count = 1; Failures = @(3101,3103) },
        @{ Group = 'Z'; Name = 'Z-旧保险越过新横幅'; Field = '_dropGuardTicket'; Id = 3102; Count = 2; Failures = @(3102,3105) }
    )) {
        $variants += @{
            Group = $timer.Group; Name = $timer.Name; Id = $timer.Id; Failures = $timer.Failures
            File = 'BM\UI\PopupSpeaker.Drops.cs'
            Old = "if (!ReferenceEquals(System.Threading.Interlocked.CompareExchange(ref $($timer.Field), null, ticket), ticket)) return;"
            New = '// 故障注入：错误地接受旧任务'
            Expect = "旧任务提前发布，失败集合 $($timer.Failures -join ',')"
            SourceDiagnostics = @()
            CaseFile = "case-$($timer.Id).txt"
            CaseMustContain = @('结果：失败 - 旧任务不能提前发布或绕过横幅', '获得甘草×1')
            CaseCounts = @("drop-publish=$($timer.Count)", "tolk-receive=$($timer.Count)")
        }
    }
}
$expectedGroups = if ($SourceSet -eq 'S4') { 26 } else { 24 }
$expectedVariants = if ($SourceSet -eq 'S4') { 29 } else { 27 }
$scan = @($variants | Where-Object {
    [string]::IsNullOrWhiteSpace($OnlyGroup) -or $_.Group -eq $OnlyGroup -or $_.Name -eq $OnlyGroup
})
if ($scan.Count -eq 0) { throw "未匹配到故障组 $OnlyGroup，未执行反向验证" }
New-Item -ItemType Directory -Path $base -Force | Out-Null

$summary = New-Object System.Collections.Generic.List[string]
$summary.Add("PopupSpeechCheck 反向故障验证")
$summary.Add("时间：$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')")
$summary.Add("每个变体都在仓库外独立副本中只改一处；先确认构建成功，再运行完整 migrated 检查。")
$summary.Add("要求：退出码 3、命中指定场景失败证据（A-K 还要求指定源码诊断）、无执行错误。编译失败不算检出。")
$summary.Add("")

$groupOk = @{}
$groupTotal = @{}
$detectedVariants = 0
foreach ($v in $scan) {
    if (-not $groupTotal.ContainsKey($v.Group)) { $groupTotal[$v.Group] = 0; $groupOk[$v.Group] = $true }
    $groupTotal[$v.Group]++
    $copy = New-VariantCopy $v.Name
    $target = Join-Path $copy.ModRoot $v.File
    $text = Read-Lf $target
    if ($v.ContainsKey("RemoveLine")) {
        $text = Remove-Line-One $text $v.RemoveLine $v.Name
    }
    else {
        $text = Replace-One $text $v.Old $v.New $v.Name
    }
    Write-Crlf $target $text
    Write-Utf8 (Join-Path $copy.Dir "mutation.txt") ("文件：$($v.File)`n" + $(if ($v.ContainsKey("RemoveLine")) { "移除行：$($v.RemoveLine)" } else { "替换：$($v.Old)`n为：$($v.New)" }))

    $buildLog = Join-Path $copy.Dir "build.txt"
    $proj = Join-Path $copy.Tool "PopupSpeechCheck.csproj"
    $buildOut = & dotnet build $proj -c Release --nologo -v:minimal "-p:ModRoot=$($copy.ModRoot)" "-p:PopupSourceSet=$SourceSet" -p:NuGetAudit=false -p:UseSharedCompilation=false 2>&1
    $buildCode = $LASTEXITCODE
    Write-Utf8 $buildLog (($buildOut | ForEach-Object { $_.ToString() }) -join "`n")
    if ($buildCode -ne 0) {
        $summary.Add("$($v.Name)：编译失败，退出码 $buildCode（不能算检出）")
        $groupOk[$v.Group] = $false
        continue
    }

    $dll = Join-Path $copy.Tool "bin\Release\net8.0\PopupSpeechCheck.dll"
    $runOut = & dotnet $dll --mode migrated --root $copy.ModRoot --report-root $copy.Reports --source-set $SourceSet 2>&1
    $runCode = $LASTEXITCODE
    Write-Utf8 (Join-Path $copy.Dir "console.txt") (($runOut | ForEach-Object { $_.ToString() }) -join "`n")

    $reportDir = Get-ChildItem -LiteralPath $copy.Reports -Directory | Sort-Object Name | Select-Object -Last 1
    if ($null -eq $reportDir) {
        $summary.Add("$($v.Name)：构建成功但未生成报告，退出码 $runCode")
        $groupOk[$v.Group] = $false
        continue
    }

    $dest = Join-Path $evidence $v.Name
    New-Item -ItemType Directory -Path $dest -Force | Out-Null
    Copy-Item -LiteralPath $reportDir.FullName -Destination (Join-Path $dest "report") -Recurse -Force
    Copy-Item -LiteralPath (Join-Path $copy.Dir "console.txt") -Destination (Join-Path $dest "console.txt") -Force
    Copy-Item -LiteralPath $buildLog -Destination (Join-Path $dest "build.txt") -Force
    Copy-Item -LiteralPath (Join-Path $copy.Dir "mutation.txt") -Destination (Join-Path $dest "mutation.txt") -Force

    $reportText = [IO.File]::ReadAllText((Join-Path $reportDir.FullName "通用弹窗统一播报检查报告.txt"))
    $missingSource = New-Object System.Collections.Generic.List[string]
    foreach ($d in $v.SourceDiagnostics) {
        if (-not $reportText.Contains("失败：" + $d)) { $missingSource.Add($d) }
    }
    $casePath = Join-Path $reportDir.FullName $v.CaseFile
    $caseText = if (Test-Path -LiteralPath $casePath) { [IO.File]::ReadAllText($casePath) } else { "" }
    $missingCase = New-Object System.Collections.Generic.List[string]
    if (-not (Test-Path -LiteralPath $casePath)) { $missingCase.Add("缺少场景文件 $($v.CaseFile)") }
    elseif (-not $caseText.Contains("结果：失败")) { $missingCase.Add("场景未失败") }
    foreach ($m in $v.CaseMustContain) { if (-not $caseText.Contains($m)) { $missingCase.Add("场景文本未命中：$m") } }
    foreach ($c in $v.CaseCounts) { if (-not $caseText.Contains($c)) { $missingCase.Add("场景计数未命中：$c") } }

    if ($v.ContainsKey("Id")) {
        if ($reportText.Contains("等待超时") -or $reportText.Contains("  失败：")) {
            $missingCase.Add("行为变体出现无关超时或源码失败")
        }
        $expectedFailures = if ($v.ContainsKey("Failures")) { $v.Failures } elseif ($v.Group -eq "O") { @(2104,2106,2107) } else { @($v.Id) }
        $failures = @([regex]::Matches($reportText, '用例 (\d+) \[失败\]') | ForEach-Object { [int]$_.Groups[1].Value })
        if (($failures -join ",") -ne ($expectedFailures -join ",")) {
            $missingCase.Add("失败集合不符，实际 $($failures -join ',')，预期 $($expectedFailures -join ',')")
        }
    }
    $ok = ($runCode -eq 3) -and ($missingSource.Count -eq 0) -and ($missingCase.Count -eq 0) -and (-not $reportText.Contains("执行错误："))
    $summary.Add("$($v.Name)：构建成功，检查退出码 $runCode")
    $summary.Add("  预期：$($v.Expect)")
    if ($ok) {
        $detectedVariants++
        $summary.Add("  已检出指定故障")
    }
    else {
        $groupOk[$v.Group] = $false
        $summary.Add("  未通过反向验证。要求退出3并命中指定源码诊断和场景行为。")
        if ($runCode -ne 3) { $summary.Add("  退出码异常：$runCode") }
        if ($reportText.Contains("执行错误：")) { $summary.Add("  报告含执行错误") }
    }
    if ($missingSource.Count -gt 0) {
        $summary.Add("  缺少源码诊断：")
        foreach ($x in $missingSource) { $summary.Add("    $x") }
    }
    if ($missingCase.Count -gt 0) {
        $summary.Add("  缺少场景证据：")
        foreach ($x in $missingCase) { $summary.Add("    $x") }
    }
    $summary.Add("  证据：$(Join-Path $v.Name 'report')")
    $summary.Add("")
}

$detectedGroups = 0
foreach ($g in @($groupTotal.Keys | Sort-Object)) {
    if ($groupOk[$g]) { $detectedGroups++ }
}
$summary.Add("指定故障组检出：$detectedGroups/$($groupTotal.Count)（全量 $expectedGroups 组）")
$summary.Add("指定故障变体检出：$detectedVariants/$($scan.Count)")
$summaryPath = Join-Path $evidence "反向验证汇总.txt"
Write-Utf8 $summaryPath ($summary -join "`r`n")
$summary | ForEach-Object { Write-Output $_ }
Write-Output "汇总证据：$summaryPath"

$resolvedBase = (Resolve-Path -LiteralPath $base).Path
$tempRoot = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path.TrimEnd('\')
if ((Split-Path -Parent $resolvedBase) -ne $tempRoot -or
    (Split-Path -Leaf $resolvedBase) -notmatch '^WkPopupReverse-[0-9a-f]{32}$') {
    throw "临时目录路径异常，已保留：$resolvedBase"
}
Remove-Item -LiteralPath $resolvedBase -Recurse -Force
if ($detectedVariants -ne $scan.Count) { exit 1 }
if (-not [string]::IsNullOrWhiteSpace($OnlyGroup) -and $detectedGroups -ne $groupTotal.Count) { exit 1 }
if (($detectedGroups -ne $expectedGroups -or $detectedVariants -ne $expectedVariants) -and [string]::IsNullOrWhiteSpace($OnlyGroup)) { exit 1 }
exit 0
