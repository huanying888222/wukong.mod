param(
    [string]$FormalRoot = ""
)

# Reward-R13 ~ Reward-R16：结算行为由既有通关/Boss 专项直接链接正式源码验证。
# 本脚本不修改旧工具用例数量，只按 Reward 编号重新运行对应的既有用例并留下证据。
$ErrorActionPreference = "Stop"
$toolDir = Split-Path -Parent $PSScriptRoot
$repo = Split-Path -Parent (Split-Path -Parent $toolDir)
if ([string]::IsNullOrWhiteSpace($FormalRoot)) { $FormalRoot = Join-Path $repo "csharp\WkAccess" }
$FormalRoot = [IO.Path]::GetFullPath($FormalRoot)
$stamp = (Get-Date -Format "yyyyMMdd-HHmmss") + "-" + [guid]::NewGuid().ToString("N").Substring(0,8)
$evidence = Join-Path (Join-Path $toolDir "reports") ("settlement-replay-" + $stamp)
New-Item -ItemType Directory -Path $evidence -Force | Out-Null

$cases = @(
    @{ Slot = "Reward-R13"; Tool = "ChapterAwardSpeechCheck"; Case = 103; Title = "通关结算翻页" },
    @{ Slot = "Reward-R14"; Tool = "BossRushSettlementSpeechCheck"; Case = 402; Title = "Boss奖励格甲乙甲" },
    @{ Slot = "Reward-R15"; Tool = "ChapterAwardSpeechCheck"; Case = 117; Title = "结算时玩家主动打断" },
    @{ Slot = "Reward-R16"; Tool = "ChapterAwardSpeechCheck"; Case = 109; Title = "页面关掉后才收到空闲通知" }
)

$summary = New-Object System.Collections.Generic.List[string]
$summary.Add("Reward-R13 ~ Reward-R16 结算回放")
$summary.Add("时间：$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')")
$summary.Add("正式源码根：$FormalRoot")
$summary.Add("说明：旧工具用例总数、退出码与既有断言不变；按 Reward 编号重跑对应既有用例。")
$summary.Add("")

$expected = "Reward-R13/ChapterAwardSpeechCheck/103,Reward-R14/BossRushSettlementSpeechCheck/402,Reward-R15/ChapterAwardSpeechCheck/117,Reward-R16/ChapterAwardSpeechCheck/109"
if ((($cases | ForEach-Object { "$($_.Slot)/$($_.Tool)/$($_.Case)" }) -join ",") -ne $expected) { throw "结算回放清单缺失或错位" }
$success = 0
$toolFailure = $false
$built = @{}
foreach ($c in $cases) {
    $toolPath = Join-Path (Join-Path $repo "tools") $c.Tool
    $csproj = Join-Path $toolPath ($c.Tool + ".csproj")
    if (-not $built.ContainsKey($c.Tool)) {
        $buildOut = & dotnet build $csproj -c Release --nologo -v:quiet "-p:ModRoot=$FormalRoot" -p:NuGetAudit=false 2>&1
        $buildCode = $LASTEXITCODE
        [IO.File]::WriteAllText((Join-Path $evidence ("build-" + $c.Tool + ".txt")),
            (($buildOut | ForEach-Object { $_.ToString() }) -join "`r`n"), (New-Object Text.UTF8Encoding($false)))
        $built[$c.Tool] = $buildCode
    }
    if ($built[$c.Tool] -ne 0) {
        $toolFailure = $true
        $summary.Add("$($c.Slot) $($c.Title)：构建失败，退出码 $($built[$c.Tool])")
        $summary.Add("")
        continue
    }
    $dll = Join-Path $toolPath ("bin\Release\net8.0\" + $c.Tool + ".dll")
    $out = & dotnet $dll --case $c.Case --mode migrated --root $FormalRoot 2>&1
    $code = $LASTEXITCODE
    $text = ($out | ForEach-Object { $_.ToString() }) -join "`r`n"
    [IO.File]::WriteAllText((Join-Path $evidence ($c.Slot + ".txt")), $text, (New-Object Text.UTF8Encoding($false)))
    $summary.Add("$($c.Slot) $($c.Title)：$($c.Tool) 用例$($c.Case)，退出码 $code（要求 0）")
    $result = ($text -split "`r?`n" | Where-Object { $_ -like "结果：*" } | Select-Object -Last 1)
    if ($result) { $summary.Add("  $($result.Trim())") }
    if ($text -notmatch "(?m)^用例 $($c.Case)（" -or !$result -or $code -notin @(0,3)) {
        $toolFailure = $true
        $summary.Add("  子进程证据缺失、用例身份不符或工具异常")
    } elseif ($code -eq 0 -and $result.Trim() -eq "结果：通过") { $success++ }
    $summary.Add("")
}

$summary.Add("完整通过：$success/4")
$summaryPath = Join-Path $evidence "结算回放汇总.txt"
[IO.File]::WriteAllText($summaryPath, ($summary -join "`r`n"), (New-Object Text.UTF8Encoding($false)))
$summary | ForEach-Object { Write-Output $_ }
Write-Output "汇总证据：$summaryPath"

if ($toolFailure) { exit 4 }
if ($success -ne 4) { exit 3 }
exit 0
