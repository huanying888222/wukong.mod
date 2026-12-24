param([string]$RepoRoot = "")

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($RepoRoot)) {
    $RepoRoot = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
}
$RepoRoot = [IO.Path]::GetFullPath($RepoRoot)
$toolDir = Split-Path -Parent $PSScriptRoot
$runPs1 = Join-Path $toolDir 'run.ps1'
$source = Join-Path $RepoRoot 'csharp\WkAccess\A11y\FailureLog.cs'
$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('failurelog-reverse-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null
$summary = New-Object System.Collections.Generic.List[string]
$failures = 0

function Invoke-Check([string]$label, [string]$sourcePath) {
    $report = Join-Path $tempRoot ($label + '-report.txt')
    $log = Join-Path $tempRoot ($label + '-console.log')
    & powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $runPs1 -FailureLogSource $sourcePath -Out $report *> $log
    $code = $LASTEXITCODE
    $text = if (Test-Path -LiteralPath $report) { [IO.File]::ReadAllText($report) } else { "" }
    return [pscustomobject]@{ Label = $label; Code = $code; Report = $report; Log = $log; Text = $text }
}

function Replace-Once([string]$path, [string]$old, [string]$new) {
    $text = [IO.File]::ReadAllText($path)
    $count = ([regex]::Matches($text, [regex]::Escape($old))).Count
    if ($count -ne 1) { throw "替换锚点应唯一，实际 $count 次：$old" }
    [IO.File]::WriteAllText($path, $text.Replace($old, $new), (New-Object System.Text.UTF8Encoding($false)))
}

$base = Invoke-Check 'base' $source
if ($base.Code -ne 0) {
    Write-Host "基线运行失败：退出码=$($base.Code)，报告=$($base.Report)" -ForegroundColor Red
    exit 4
}
$summary.Add("PASS base exit=0")

$variants = @(
    @{ Name='A-去掉首条'; Old='            A11yLog.Warning($"[故障] 模块={module} 动作={action} 阶段={stage} 类型={kind} 备用={fallback}");'; New='            // 反向注入：去掉首条'; Expect='编译所用 FailureLog 保留首条日志' },
    @{ Name='B-关闭限频'; Old='=> unchecked((uint)(now - start)) < WindowMs;'; New='=> false;'; Expect='100 次同类只产生 1 条首记' },
    @{ Name='C-错误按功能合并'; Old='        => module + "\u001f" + action + "\u001f" + stage + "\u001f" + kind;'; New='        => module + "\u001f" + action;'; Expect='四个不同键各自留有首条' },
    @{ Name='D-丢失旧汇总'; Old='if (entry.Suppressed > 0)'; New='if (entry.Suppressed < 0)'; Expect='另一类错误跨窗不丢前一类汇总' },
    @{ Name='E-时钟在锁外'; Old='int now = _clock();'; New='System.Threading.Monitor.Exit(Lock); int now; try { now = _clock(); } finally { System.Threading.Monitor.Enter(Lock); }'; Expect='相隔一毫秒的并发错误只记一次' },
    @{ Name='F-错误淘汰最新'; Old='age > maxAge'; New='age < maxAge'; Expect='满容量淘汰最旧键而非最新键' }
)

foreach ($v in $variants) {
    $copy = Join-Path $tempRoot ($v.Name + '.cs')
    Copy-Item -LiteralPath $source -Destination $copy -Force
    Replace-Once $copy $v.Old $v.New
    $r = Invoke-Check $v.Name $copy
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

$final = Invoke-Check 'final-normal' $source
if ($final.Code -eq 0) { $summary.Add("PASS final-normal exit=0") }
else { $failures++; $summary.Add("FAIL final-normal exit=$($final.Code)") }

$summaryPath = Join-Path $toolDir ('reports\reverse-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0, 6) + '\反向验证汇总.txt')
New-Item -ItemType Directory -Path (Split-Path -Parent $summaryPath) -Force | Out-Null
[IO.File]::WriteAllLines($summaryPath, $summary, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "汇总：$summaryPath"
Write-Host "证据根：$tempRoot"
if ($failures -gt 0) { exit 4 }
exit 0
