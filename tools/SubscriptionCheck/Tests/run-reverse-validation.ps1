param([string]$RepoRoot = "")

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($RepoRoot)) {
    $RepoRoot = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
}
$RepoRoot = [IO.Path]::GetFullPath($RepoRoot)
$toolDir = Split-Path -Parent $PSScriptRoot
$runPs1 = Join-Path $toolDir 'run.ps1'
$sourceRoot = Join-Path $RepoRoot 'csharp\WkAccess'
$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('subscriptioncheck-reverse-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null
$summary = New-Object System.Collections.Generic.List[string]
$failures = 0

function Invoke-Check([string]$label, [string]$modRoot) {
    $report = Join-Path $tempRoot ($label + '-report.txt')
    $log = Join-Path $tempRoot ($label + '-console.log')
    & powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $runPs1 -ModRoot $modRoot -Out $report *> $log
    $code = $LASTEXITCODE
    $text = if (Test-Path -LiteralPath $report) { [IO.File]::ReadAllText($report) } else { "" }
    return [pscustomobject]@{ Label = $label; Code = $code; Report = $report; Log = $log; Text = $text }
}

function Copy-ModRoot([string]$label) {
    $target = Join-Path $tempRoot $label
    foreach ($folder in 'BM', 'A11yMod', 'A11y') {
        $from = Join-Path $sourceRoot $folder
        Get-ChildItem -LiteralPath $from -Filter '*.cs' -File -Recurse | ForEach-Object {
            $path = Join-Path $target $_.FullName.Substring($sourceRoot.Length + 1)
            [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path)) | Out-Null
            [IO.File]::Copy($_.FullName, $path)
        }
    }
    Copy-Item -LiteralPath (Join-Path $sourceRoot 'ModMain.cs') -Destination $target
    if (-not (Test-Path -LiteralPath (Join-Path $target 'ModMain.cs'))) { throw "复制源码失败：$label" }
    return $target
}

function Replace-Once([string]$path, [string]$old, [string]$new) {
    $text = [IO.File]::ReadAllText($path)
    $count = ([regex]::Matches($text, [regex]::Escape($old))).Count
    if ($count -ne 1) { throw "替换锚点应唯一，实际 $count 次：$old" }
    [IO.File]::WriteAllText($path, $text.Replace($old, $new), (New-Object System.Text.UTF8Encoding($false)))
}

$base = Invoke-Check 'base' $sourceRoot
if ($base.Code -ne 0) {
    Write-Host "基线运行失败：退出码=$($base.Code)，报告=$($base.Report)" -ForegroundColor Red
    exit 4
}
$summary.Add("PASS base exit=0")

$variants = @(
    @{ Name='A-漏退订 Shop Init'; Path='ModMain.cs'; Old='        if (shopAnnounce != null) ShopAnnouncer.OnAnnounce -= shopAnnounce;'; New='        // 反向注入：漏退旧订阅'; Expect='Shop Init -= 恰好一次（0）' },
    @{ Name='B-重复订阅 PageHint'; Path='ModMain.cs'; Old='        PageHintDetector.OnPageEnter += OnPageHintEnter;'; New="        PageHintDetector.OnPageEnter += OnPageHintEnter;`r`n        PageHintDetector.OnPageEnter += OnPageHintEnter;"; Expect='PageHint Init += 恰好一次（2）' },
    @{ Name='C-漏接首条 BagTab'; Path='ModMain.cs'; Old='        BagTabAnnouncer.OnTabEnter += OnBagTabEnter;'; New='        BagTabAnnouncer.OnTabEnter += _ => { };'; Expect='首次 BagTab: 业务响应=0' },
    @{ Name='D-先清引用后退订 Shop'; Path='ModMain.cs'; Old='        var shopAnnounce = _onShopAnnounce;'; New="        _onShopAnnounce = null;`r`n        var shopAnnounce = _onShopAnnounce;"; Expect='Shop 不先覆盖旧委托引用再退订' },
    @{ Name='E-错误对象 SoulCollect'; Path='ModMain.cs'; Old='        ShopAnnouncer.OnAnnounce += _onShopAnnounce;'; New="        ShopAnnouncer.OnAnnounce += _onShopAnnounce;`r`n        SoulCollectAnnouncer.OnAnnounce += _onShopAnnounce;"; Expect='SoulCollect Init += 恰好一次（2）' },
    @{ Name='F-清空旁听 Guide Stop'; Path='BM\UI\GuidePopboxSpeaker.cs'; Old="        _active = false;`r`n        _reset?.Invoke();`r`n    }"; New="        _active = false;`r`n        _reset?.Invoke();`r`n        OnAnnounce = null;`r`n    }"; Expect='GuidePopboxSpeaker.Stop 不再清空整个 OnAnnounce' },
    @{ Name='G-旧延时借新轮存活标志'; Path='ModMain.cs'; Old='=> _alive && Volatile.Read(ref _lifecycleVersion) == version;'; New='=> _alive;'; Expect='旧详情委托借新轮存活标志出声' },
    @{ Name='H-漏退订 Shop DeInit'; Path='ModMain.cs'; Old='            ShopAnnouncer.OnAnnounce -= _onShopAnnounce;'; New='            // 反向注入：卸载漏退订'; Expect='Shop DeInit -= 恰好一次（0）' },
    @{ Name='I-旧公告误读'; Path='BM\UI\LoginNoticeAnnouncer.cs'; Old='return !_stopped && ReferenceEquals(_timer, owner);'; New='return !_stopped;'; Expect='旧公告读到新页面' },
    @{ Name='J-旧店回调'; Path='BM\UI\ShopAnnouncer.cs'; Old='System.Threading.Interlocked.Increment(ref _openVersion);'; New='// 未撤销旧商店'; Expect='旧商店抢先确认新页面' },
    @{ Name='K-战斗备用失效'; Path='BM\Battle\AttackAlertMonitor.cs'; Old='_eventDriven = false;'; New='// 遗留旧事件状态'; Expect='换图重订失败未恢复备用扫描' },
    @{ Name='L-旧天赋详情进入新页'; Path='ModMain.cs'; Old='                        if (!IsLifecycleCurrent(lifecycleVersion) || LearnTalentAnnouncer.PageVersion != pageVersion) return;'; New='                        if (!IsLifecycleCurrent(lifecycleVersion)) return;'; Expect='同轮关页应只读 B，实际 A,B' }
)

foreach ($v in $variants) {
    $mod = Copy-ModRoot $v.Name
    $file = Join-Path $mod $v.Path
    Replace-Once $file $v.Old $v.New
    $r = Invoke-Check $v.Name $mod
    $hit = $r.Code -eq 3 -and $r.Text.IndexOf($v.Expect, [StringComparison]::Ordinal) -ge 0
    if ($hit) {
        $summary.Add("PASS $($v.Name) exit=$($r.Code) expected=[$($v.Expect)]")
        Write-Host "PASS $($v.Name) exit=$($r.Code)" -ForegroundColor Green
    }
    else {
        $failures++
        $summary.Add("FAIL $($v.Name) exit=$($r.Code) expected=[$($v.Expect)] report=$($r.Report)")
        Write-Host "FAIL $($v.Name) exit=$($r.Code) expected=[$($v.Expect)] report=$($r.Report)" -ForegroundColor Red
    }
}

$final = Invoke-Check 'final-normal' $sourceRoot
if ($final.Code -eq 0) { $summary.Add("PASS final-normal exit=0") }
else {
    $failures++
    $summary.Add("FAIL final-normal exit=$($final.Code)")
}

$summaryPath = Join-Path $toolDir ('reports\reverse-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0, 6) + '\反向验证汇总.txt')
$dir = Split-Path -Parent $summaryPath
New-Item -ItemType Directory -Path $dir -Force | Out-Null
[IO.File]::WriteAllLines($summaryPath, $summary, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "汇总：$summaryPath"
Write-Host "证据根：$tempRoot"
if ($failures -gt 0) { exit 4 }
exit 0
