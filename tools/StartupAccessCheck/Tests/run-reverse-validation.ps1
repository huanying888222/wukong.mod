param(
    [string]$RepoRoot = "",
    [string]$Out = ""
)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($RepoRoot)) {
    $RepoRoot = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
}
$RepoRoot = [IO.Path]::GetFullPath($RepoRoot)
$toolDir = Split-Path -Parent $PSScriptRoot
$sourceRoot = Join-Path $RepoRoot 'csharp\WkAccess'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$suffix = [guid]::NewGuid().ToString('N').Substring(0, 8)
$workRoot = Join-Path $RepoRoot ".work\sa-$suffix"
if ([string]::IsNullOrWhiteSpace($Out)) {
    $Out = Join-Path $toolDir "reports\reverse-$stamp-$suffix"
}
$Out = [IO.Path]::GetFullPath($Out)
if (Test-Path -LiteralPath $Out) { throw "保留已有反向报告目录：$Out" }
[IO.Directory]::CreateDirectory($Out) | Out-Null
[IO.Directory]::CreateDirectory($workRoot) | Out-Null

$formal = @(
    'BM\UI\StartupAccess.cs',
    'A11yMod\StartupAccessAnnouncer.cs',
    'A11yMod\Patches\StartupAccessPatch.cs',
    'A11y\ReflectCache.cs',
    'BM\UI\LoginNoticeAnnouncer.cs'
)
$before = @{}
foreach ($rel in $formal) {
    $before[$rel] = (Get-FileHash -LiteralPath (Join-Path $sourceRoot $rel) -Algorithm SHA256).Hash
}

function Write-VariantSource {
    param([string]$Destination, [string]$RelativePath, [string]$Text)
    $path = Join-Path $Destination $RelativePath
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path)) | Out-Null
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
}

function Copy-Variant {
    param([string]$Name)
    # Windows PowerShell 的路径长度有限，目录只用唯一短编号，报告保留全名。
    $root = Join-Path $workRoot ($Name.Split('-')[0])
    if (Test-Path -LiteralPath $root) { throw "变体目录重复 $root" }
    $tool = Join-Path $root 'tools\StartupAccessCheck'
    $tests = Join-Path $tool 'Tests'
    [IO.Directory]::CreateDirectory($tests) | Out-Null
    foreach ($file in 'StartupAccessCheck.csproj', 'TestGlobalUsings.cs', 'Program.cs') {
        Copy-Item -LiteralPath (Join-Path $toolDir $file) -Destination $tool -Force
    }
    Get-ChildItem -LiteralPath (Join-Path $toolDir 'Tests') -Filter '*.cs' -File | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $tests -Force
    }
    foreach ($rel in $formal) {
        $target = Join-Path $root ('csharp\WkAccess\' + $rel)
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
        Copy-Item -LiteralPath (Join-Path $sourceRoot $rel) -Destination $target -Force
    }
    return $root
}

function Edit-Once {
    param([string]$Path, [string]$Old, [string]$New)
    $text = [IO.File]::ReadAllText($Path).Replace("`r`n", "`n")
    $count = ([regex]::Matches($text, [regex]::Escape($Old))).Count
    if ($count -ne 1) { throw "反向注入锚点应唯一，实际 $count 次；文件=$Path" }
    [IO.File]::WriteAllText($Path, $text.Replace($Old, $New), [Text.UTF8Encoding]::new($false))
}

# 每个变体只在自己的 workRoot\<Name> 副本里修改；不写正式源码、不触碰其他工具报告。
$variants = @(
    @{ Name = 'R8-wrong-notice'; File = 'A11yMod\StartupAccessAnnouncer.cs'; ExpectedId = 'S33-16'; ExpectedText = '非当前子画面应静默'; Description = '跳过父页、列表和当前位置核对' },
    @{ Name = 'R9-title-input'; File = 'A11yMod\StartupAccessAnnouncer.cs'; ExpectedId = 'S33-17'; ExpectedText = '实际整句不符'; Description = '遗漏恢复输入的标题通知' },
    @{ Name = 'R1-same-value-swallowed'; File = 'A11yMod\StartupAccessAnnouncer.cs'; ExpectedId = 'S35-06'; ExpectedText = '实际整句不符'; Description = '同值被吞：记住上次比例并跳过相等值' },
    @{ Name = 'R2-cancel-reported-success'; File = 'A11yMod\StartupAccessAnnouncer.cs'; ExpectedId = 'S35-14'; ExpectedText = '正常取消路径 WaitUserConfirm→Finish应静默'; Description = '取消当成功：去掉旧态必须为 WaitClearMemoryFinish 的条件' },
    @{ Name = 'R3a-brand-reads-save-prompt'; File = 'A11yMod\StartupAccessAnnouncer.cs'; ExpectedId = 'S33-09'; ExpectedText = '实际整句不符'; Description = '品牌画面误播存档标记的按e确认提示' },
    @{ Name = 'R3b-archive-mark-duplicate-prompt'; File = 'A11yMod\StartupAccessAnnouncer.cs'; ExpectedId = 'S33-10'; ExpectedText = '新策略不读 ArchiveMark'; Description = '新策略在 ArchiveMark 子画面误播存档提示，与原提示重复' },
    @{ Name = 'R4-stale-old-page-keeps-speaking'; File = 'A11yMod\StartupAccessAnnouncer.cs'; ExpectedId = 'S35-18'; ExpectedText = '实际整句不符'; Description = '迟到的旧着色器页面继续通过进度回调播报' },
    @{ Name = 'R5-auto-anykey-in-title'; File = 'A11yMod\StartupAccessAnnouncer.cs'; ExpectedId = 'S33-01'; ExpectedText = '模组对原生任意键入的调用次数: 期望=0，实际=1'; Description = '在第33项标题播报后反射调用原生 OnUIActionAnyKey 自动进入' },
    @{ Name = 'R6-invalid-ratio-not-filtered'; File = 'A11yMod\StartupAccessAnnouncer.cs'; ExpectedId = 'S35-04'; ExpectedText = 'NaN应静默'; Description = '去掉比例有限/0..1 防御过滤' },
    @{ Name = 'R7-missing-ten-second-gate'; File = 'A11yMod\StartupAccessAnnouncer.cs'; ExpectedId = 'S35-05'; ExpectedText = '实际整句不符'; Description = '去掉 MonotonicClock 的 10 秒到期闸，每次 Tick 都读都报' }
)

$summary = [Collections.Generic.List[string]]::new()
$failed = 0
foreach ($v in $variants) {
    $name = $v.Name
    $variantRoot = Copy-Variant $name
    $variantTool = Join-Path $variantRoot 'tools\StartupAccessCheck'
    $variantMod = Join-Path $variantRoot 'csharp\WkAccess'
    $target = Join-Path $variantMod $v.File
    $mutationText = [Collections.Generic.List[string]]::new()
    $mutationText.Add($v.Description)
    switch ($name) {
        'R1-same-value-swallowed' {
            $old1 = @'
    static long _nextProgressAt;
'@
            $new1 = @'
    static long _nextProgressAt;
    static float _reverseLastPercent = float.NaN;
'@
            $old2 = @'
        _shaderProgressStarted = true;
        _nextProgressAt = now + ProgressIntervalMs;
        string percent = (ratio * 100f).ToString("0.00", CultureInfo.InvariantCulture);
        Say(ProgressPrefix + percent + PercentSuffix);
'@
            $new2 = @'
        _shaderProgressStarted = true;
        _nextProgressAt = now + ProgressIntervalMs;
        string percent = (ratio * 100f).ToString("0.00", CultureInfo.InvariantCulture);
        if (ratio == _reverseLastPercent) return;
        _reverseLastPercent = ratio;
        Say(ProgressPrefix + percent + PercentSuffix);
'@
            Edit-Once $target $old1 $new1; $mutationText.Add("OLD1:`n$old1`nNEW1:`n$new1")
            Edit-Once $target $old2 $new2; $mutationText.Add("OLD2:`n$old2`nNEW2:`n$new2")
        }
        'R2-cancel-reported-success' {
            $old = '            bool completedNormally = oldState == EFullCompilationState.WaitClearMemoryFinish;'
            $new = '            bool completedNormally = true; // reverse: 只看 Finish，把取消/错误继续也算成功'
            Edit-Once $target $old $new; $mutationText.Add("OLD:`n$old`nNEW:`n$new")
        }
        'R3a-brand-reads-save-prompt' {
            $old = '                Say(LogoSentence);'
            $new = '                Say("登录公告页面，按e键确认。"); // reverse: 品牌画面误用存档提示'
            Edit-Once $target $old $new; $mutationText.Add("OLD:`n$old`nNEW:`n$new")
        }
        'R3b-archive-mark-duplicate-prompt' {
            $old = '            // Declaration / ArchiveMark 不归本策略念；存档标记仍由原 LoginNoticeAnnouncer 负责。'
            $new = @'
            else if (kind == EnLoginNoticeState.ArchiveMark)
            {
                Say("登录公告页面，按e键确认。"); // reverse: 新策略抢读原存档标记提示
            }
            // Declaration / ArchiveMark 不归本策略念；存档标记仍由原 LoginNoticeAnnouncer 负责。
'@.TrimEnd("`r", "`n")
            Edit-Once $target $old $new; $mutationText.Add("OLD:`n$old`nNEW:`n$new")
        }
        'R4-stale-old-page-keeps-speaking' {
            $old = @'
    static void OnShaderTicked(UIShaderCompiling page)
    {
        if (!_active || page == null || !ReferenceEquals(_shader, page)) return;
        try { TryAnnounceShaderProgress(page); }
'@
            $new = @'
    static void OnShaderTicked(UIShaderCompiling page)
    {
        if (!_active || page == null) return; // reverse: 迟到旧页没有身份检查
        try { TryAnnounceShaderProgress(page); }
'@
            Edit-Once $target $old $new; $mutationText.Add("OLD:`n$old`nNEW:`n$new")
        }
        'R5-auto-anykey-in-title' {
            $old = @'
            _titleSpoken = true;
            Say(TitleSentence);
'@
            $new = @'
            _titleSpoken = true;
            Say(TitleSentence);
            // reverse: 第34项禁止的自动按键。只注入到独立验证副本，正式源码没有这一句。
            typeof(UIShaderCompiling).Assembly.GetType("B1UI.GSUI.UIStartGame")!
                .GetMethod("OnUIActionAnyKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(page, new object[] { default(UnrealEngine.InputCore.FKey) });
'@
            Edit-Once $target $old $new; $mutationText.Add("OLD:`n$old`nNEW:`n$new")
        }
        'R6-invalid-ratio-not-filtered' {
            $old = '        if (float.IsNaN(ratio) || ratio < 0f || ratio > 1f) return;'
            $new = '        // reverse: 去掉无效比例过滤，直接格式化播报。'
            Edit-Once $target $old $new; $mutationText.Add("OLD:`n$old`nNEW:`n$new")
        }
        'R7-missing-ten-second-gate' {
            $old = '        if (_shaderProgressStarted && now < _nextProgressAt) return;'
            $new = '        // reverse: 去掉 10 秒节流，每个原生 Tick 都读并报。'
            Edit-Once $target $old $new; $mutationText.Add("OLD:`n$old`nNEW:`n$new")
        }
        'R8-wrong-notice' {
            $old = '            if (!StartupAccess.IsCurrentNotice(page, view)) return;'
            $new = '            // reverse: 跳过当前子画面核对'
            Edit-Once $target $old $new; $mutationText.Add("OLD: $old NEW: $new")
        }
        'R9-title-input' {
            $old = '            page.CanInput.OnValueChanged += handler;'
            $new = '            // reverse: 不再监听标题恢复输入'
            Edit-Once $target $old $new; $mutationText.Add("OLD: $old NEW: $new")
        }
        default { throw "未知变体 $name" }
    }
    [IO.File]::WriteAllLines((Join-Path $Out "$name.mutation.txt"), $mutationText, [Text.UTF8Encoding]::new($false))

    $buildLog = Join-Path $Out "$name.build.console.log"
    & dotnet build (Join-Path $variantTool 'StartupAccessCheck.csproj') -c Release --nologo -v:minimal `
        "-p:ModRoot=$variantMod" -p:NuGetAudit=false -p:UseSharedCompilation=false *> $buildLog
    $buildCode = $LASTEXITCODE
    $variantDll = Join-Path $variantTool 'bin\Release\net8.0\StartupAccessCheck.dll'
    if ($buildCode -ne 0 -or -not (Test-Path -LiteralPath $variantDll)) {
        $line = "FAIL-INFRA $name 编译失败 build_exit=$buildCode，未计作故障检出；日志=$buildLog"
        $summary.Add($line); Write-Host $line -ForegroundColor Red; $failed++; continue
    }

    $report = Join-Path $Out "$name.report.txt"
    $runLog = Join-Path $Out "$name.run.console.log"
    & dotnet $variantDll --out $report --mod-root $variantMod *> $runLog
    $runCode = $LASTEXITCODE
    $text = if (Test-Path -LiteralPath $report) { [IO.File]::ReadAllText($report) } else { '' }
    $lines = if ($text.Length -gt 0) { $text -split "`r?`n" } else { @() }
    $failAt = -1
    for ($i = 0; $i -lt $lines.Length; $i++) {
        if ($lines[$i].StartsWith("FAIL $($v.ExpectedId) ")) { $failAt = $i; break }
    }
    $detail = if ($failAt -ge 0 -and $failAt + 1 -lt $lines.Length) { $lines[$failAt + 1].Trim() } else { '（未找到指定 FAIL 行）' }
    $hit = $buildCode -eq 0 -and $runCode -eq 3 -and $failAt -ge 0 -and $detail.Contains($v.ExpectedText)
    if ($hit) {
        $line = "PASS $name build_exit=$buildCode run_exit=$runCode expected_case=$($v.ExpectedId) expected_assert=[$($v.ExpectedText)] detail=$detail"
        $summary.Add($line); Write-Host $line -ForegroundColor Green
    } else {
        $line = "FAIL $name build_exit=$buildCode run_exit=$runCode expected_case=$($v.ExpectedId) expected_assert=[$($v.ExpectedText)] detail=$detail"
        $summary.Add($line); Write-Host $line -ForegroundColor Red; $failed++
    }
}

# 反向变体全部结束后，再跑正式源码的干净版入口；它的构建报告单独放在本轮目录。
$cleanReport = Join-Path $Out 'final-clean.txt'
$cleanConsole = Join-Path $Out 'final-clean.console.log'
& powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (Join-Path $toolDir 'run.ps1') `
    -ModRoot $sourceRoot -Out $cleanReport *> $cleanConsole
$cleanCode = $LASTEXITCODE
$cleanText = if (Test-Path -LiteralPath $cleanReport) { [IO.File]::ReadAllText($cleanReport) } else { '' }
if ($cleanCode -eq 0 -and $cleanText.Contains('通过 42/42，失败 0，退出码 0')) {
    $summary.Add('PASS final-clean build_exit=0 run_exit=0 passed=42/42')
} else {
    $summary.Add("FAIL final-clean run_exit=$cleanCode；报告=$cleanReport"); $failed++
}

foreach ($rel in $formal) {
    $after = (Get-FileHash -LiteralPath (Join-Path $sourceRoot $rel) -Algorithm SHA256).Hash
    if ($after -ne $before[$rel]) { $summary.Add("FAIL formal-source-mutated $rel"); $failed++ }
}

$summaryPath = Join-Path $Out '反向验证汇总.txt'
[IO.File]::WriteAllLines($summaryPath, $summary, [Text.UTF8Encoding]::new($false))
Write-Host "汇总：$summaryPath"
Write-Host "独立验证工作根：$workRoot"
if ($failed -gt 0) { exit 4 }
exit 0
