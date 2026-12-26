$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..\..')).Path
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$runId = [Guid]::NewGuid().ToString('N').Substring(0, 8)
$out = Join-Path $root "tools\TerrainHintCheck\reports\reverse-validation-$stamp-$runId"
# MSBuild/生成脚本还要在副本下写 obj 下的生成源；工作副本放在本仓根的短临时名下，避免 Windows 260 路径上限。
$trRoot = Join-Path $root ".tr\$runId"
$work = Join-Path $trRoot 'cases'
New-Item -ItemType Directory -Path $work -Force | Out-Null

$prodFiles = @(
    'csharp\WkAccess\BM\Navigation\RouteFollower.cs',
    'csharp\WkAccess\BM\Navigation\RouteFollower.Matching.cs',
    'csharp\WkAccess\BM\Navigation\RouteFollower.Deviation.cs',
    'csharp\WkAccess\BM\Navigation\RouteFollower.Arrival.cs',
    'csharp\WkAccess\BM\Navigation\RouteFollower.State.cs',
    'csharp\WkAccess\BM\Navigation\BundledPathReader.cs',
    'csharp\WkAccess\BM\Navigation\RoutePlanner.cs',
    'csharp\WkAccess\BM\Navigation\NarrowCenterline.cs',
    'csharp\WkAccess\BM\Navigation\AreasData.cs',
    'csharp\WkAccess\A11y\FailureLog.cs',
    'csharp\WkAccess\BM\Navigation\RouteMarks.cs',
    'csharp\WkAccess\BM\Navigation\TerrainHint.cs',
    'csharp\WkAccess\A11yMod\Features\Travel\TerrainHintPolicy.cs',
    'csharp\WkAccess\bundled-marks.json',
    'csharp\WkAccess\bundled-paths.json',
    'csharp\WkAccess\bundled-narrow.json',
    'tools\TerrainHintCheck\manual-points.json'
)

# 单故障清单：文字只在故障副本中替换一次；目标断言名必须出现在该用例日志中。
$faults = @(
    @{ Id='F01'; Case='L01'; Assertion='旧 CheckNearby 不读八个新点';
       File='csharp\WkAccess\BM\Navigation\RouteMarks.cs';
       Old='if (m.Manual) continue;'; New='if (false && m.Manual) continue;';
       Description='新点退回旧宽范围：取消 manual 跳过，让旧 CheckNearby 抢先响。' },
    @{ Id='F02'; Case='G01'; Assertion='高差=180.05cm 刚外不报';
       File='csharp\WkAccess\A11yMod\Features\Travel\TerrainHintPolicy.cs';
       Old='if (horizontal > ApproachHorizontalCm || vertical > ApproachVerticalCm) continue;';
       New='if (horizontal > ApproachHorizontalCm) continue;';
       Description='漏高差：触发只判水平与横向，不再拒绝对应上下层。' },
    @{ Id='F03'; Case='G01'; Assertion='横向=120.1cm 刚外不报（平行路）';
       File='csharp\WkAccess\A11yMod\Features\Travel\TerrainHintPolicy.cs';
       Old='if (!Finite(lateral) || lateral > ApproachLateralCm) continue;';
       New='if (!Finite(lateral)) continue;';
       Description='漏横向：只检查非有限数，平行路旁也提示。' },
    @{ Id='F04'; Case='G01'; Assertion='已越过入口且背向不报';
       File='csharp\WkAccess\A11yMod\Features\Travel\TerrainHintPolicy.cs';
       Old='if (!(dot > 0d) || !Finite(dot)) continue;';
       New='if (!(dot != 0d) || !Finite(dot)) continue;';
       Description='方向反了：只排除零内积，入口在身后仍提示。' },
    @{ Id='F05'; Case='G01'; Assertion='原地停留三轮仍只报一次';
       File='csharp\WkAccess\A11yMod\Features\Travel\TerrainHintPolicy.cs';
       Old='if (_latched.Contains(i)) continue;'; New='/* fault: no latch */';
       Description='停留连报：去掉每点已提示闸，原地每拍重复。' },
    @{ Id='F06'; Case='L01'; Assertion='水帘洞跳仍是原文';
       File='csharp\WkAccess\bundled-marks.json';
       Old='"note":"跳！"'; New='"note":"跳"';
       Description='误改既有 BYS 水帘洞提示：把唯一“跳！”改成“跳”。' },
    @{ Id='F07'; Case='I16'; Assertion='主动重询重算为背离入口的新路径后本轮不报';
       File='csharp\WkAccess\BM\Navigation\RouteFollower.cs';
       Old='TerrainHint.AfterNavigationUpdate(pos, _path, _cumCm, projWalked);';
       New='WkAccess.A11yMod.Features.Travel.TerrainHintPolicy.Observe(GameState.CurrentMapName, pos, new FVector(_goalX, _goalY, _goalZ), true, RouteMarks.ManualPoints);';
       Description='重算后仍用旧方向：忽略本轮重算后的 _path，改拿固定终点当旧信标。' },
    @{ Id='F08'; Case='G01'; Assertion='错图不报';
       File='csharp\WkAccess\A11yMod\Features\Travel\TerrainHintPolicy.cs';
       Old='if (!string.Equals(currentMap, point.Map, StringComparison.Ordinal)';
       New='if (false && !string.Equals(currentMap, point.Map, StringComparison.Ordinal)';
       Description='漏同图门：同坐标跨图也当作本图入口。' },
    @{ Id='F09'; Case='G01'; Assertion='阈外抖动及越过入口不连报';
       File='csharp\WkAccess\A11yMod\Features\Travel\TerrainHintPolicy.cs';
       Old='internal const double RearmHorizontalCm = 500d;';
       New='internal const double RearmHorizontalCm = 250d;';
       Description='无留滞：把水平复位边界降到触发边界，阈外一步即清账、回来连读。' },
    @{ Id='F10'; Case='G01'; Assertion='水平=250cm 相等可报原文一次';
       File='csharp\WkAccess\A11yMod\Features\Travel\TerrainHintPolicy.cs';
       Old='if (horizontal > ApproachHorizontalCm || vertical > ApproachVerticalCm) continue;';
       New='if (horizontal >= ApproachHorizontalCm || vertical > ApproachVerticalCm) continue;';
       Description='边界改为开区间：刚好250cm被错误拒绝。' },
    @{ Id='F12'; Case='R02'; Assertion='从出口侧反向靠近不报';
       File='csharp\WkAccess\A11yMod\Features\Travel\TerrainHintPolicy.cs';
       Old='if (segmentStart.HasValue && FromExit(point.Source, segmentStart.Value, next)) continue;';
       New='/* fault: forget one-way exit */';
       Description='出口侧反走误报。' },
    @{ Id='F11'; Case='I18'; Assertion='换目标复位旧账，新目标本轮方向有效可再报一次';
       File='csharp\WkAccess\BM\Navigation\RouteFollower.State.cs';
       Old='TerrainHint.Reset();   // 新目标/重开即新的一次靠近过程，旧账不跨路线继承。';
       New='/* fault: keep old latch across target switch */';
       Description='换目标漏复位：旧目标已提示账带进新导航，新方向有效也不报。' }
)

function Copy-Rel([string]$fromRoot, [string]$toRoot, [string]$rel) {
    $src = Join-Path $fromRoot $rel
    $dst = Join-Path $toRoot $rel
    $dir = Split-Path -Parent $dst
    if (-not (Test-Path -LiteralPath $dir)) { [IO.Directory]::CreateDirectory($dir) | Out-Null }
    Copy-Item -LiteralPath $src -Destination $dst -Force
}

function New-FaultCopy([string]$dst) {
    foreach ($rel in $prodFiles) { Copy-Rel $root $dst $rel }
    $srcTool = Join-Path $root 'tools\TerrainHintCheck'
    $dstTool = Join-Path $dst 'tools\TerrainHintCheck'
    $dstStubs = Join-Path $dstTool 'Stubs'
    [IO.Directory]::CreateDirectory($dstStubs) | Out-Null
    Get-ChildItem -LiteralPath $srcTool -File | Where-Object { $_.Extension -in '.cs','.csproj','.ps1','.bat' } | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $dstTool $_.Name) -Force
    }
    Get-ChildItem -LiteralPath (Join-Path $srcTool 'Stubs') -File -Filter '*.cs' | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $dstStubs $_.Name) -Force
    }
}

function Get-Sha256([string]$path) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($path))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

function Write-MutationDiff([string]$path, [string]$rel, [string]$before, [string]$after) {
    $a = $before -split "`r?`n"
    $b = $after -split "`r?`n"
    $i = 0
    while ($i -lt $a.Length -and $i -lt $b.Length -and $a[$i] -ceq $b[$i]) { $i++ }
    $lines = @("--- a/$rel", "+++ b/$rel", "@@ -$($i + 1),1 +$($i + 1),1 @@", '-' + $a[$i], '+' + $b[$i])
    [IO.File]::WriteAllLines($path, $lines, [Text.UTF8Encoding]::new($false))
}

$summary = New-Object System.Collections.Generic.List[string]
$summary.Add("反向故障验证：每个故障在独立副本只改一处；先 Release 重新编译成功，再用新 DLL 跑指定用例；期望 test_exit=3 且命中指定行为断言。")
$summary.Add("源根目录：$root")
$summary.Add("故障数：$($faults.Count)")
$summary.Add("")
$allDetected = $true
foreach ($f in $faults) {
    $caseDir = Join-Path $work $f.Id
    $copy = Join-Path $caseDir 'repo'
    New-Item -ItemType Directory -Path $caseDir -Force | Out-Null
    New-FaultCopy $copy
    $target = Join-Path $copy $f.File
    $before = [IO.File]::ReadAllText($target, [Text.UTF8Encoding]::new($false))
    $count = ([regex]::Matches($before, [regex]::Escape($f.Old))).Count
    if ($count -ne 1) { throw "$($f.Id) 故障替换点应恰好一次，实际 $count：$($f.Old)" }
    $after = $before.Replace($f.Old, $f.New)
    [IO.File]::WriteAllText($target, $after, [Text.UTF8Encoding]::new($false))
    $mutatedDir = Join-Path $caseDir 'mutated'
    [IO.Directory]::CreateDirectory($mutatedDir) | Out-Null
    Copy-Item -LiteralPath $target -Destination (Join-Path $mutatedDir ([IO.Path]::GetFileName($target))) -Force
    Copy-Item -LiteralPath $target -Destination (Join-Path $caseDir 'source.after') -Force
    [IO.File]::WriteAllText((Join-Path $caseDir 'source.before'), $before, [Text.UTF8Encoding]::new($false))
    Write-MutationDiff (Join-Path $caseDir 'mutation.diff') $f.File $before $after

    Push-Location $copy
    try {
        $buildLog = Join-Path $caseDir 'build.log'
        & dotnet build 'tools\TerrainHintCheck\TerrainHintCheck.csproj' -c Release --no-incremental --nologo -v minimal -p:UseSharedCompilation=false -p:NuGetAudit=false *> $buildLog
        $buildExit = $LASTEXITCODE
        $dll = Join-Path $copy 'tools\TerrainHintCheck\bin\Release\net8.0\TerrainHintCheck.dll'
        $dllExists = Test-Path -LiteralPath $dll
        $testLog = Join-Path $caseDir 'test.log'
        $testExit = -1
        if ($buildExit -eq 0 -and $dllExists) {
            & dotnet $dll --case $f.Case *> $testLog
            $testExit = $LASTEXITCODE
        } else {
            Set-Content -LiteralPath $testLog -Value '未运行：故障副本没有编译出本次 DLL。' -Encoding utf8
        }
    } finally { Pop-Location }

    $testText = [IO.File]::ReadAllText($testLog, [Text.UTF8Encoding]::new($false))
    $hit = $testText.Contains("[FAIL] $($f.Assertion) ::")
    $detected = $buildExit -eq 0 -and $dllExists -and $testExit -eq 3 -and $hit -and -not $testText.Contains('[FAIL] 顶层执行')
    if (-not $detected) { $allDetected = $false }
    [IO.File]::WriteAllText((Join-Path $caseDir 'mutation.txt'),
        "故障 $($f.Id)：$($f.Description)`r`n源码相对路径：$($f.File)`r`n目标用例：$($f.Case)`r`n目标断言：$($f.Assertion)`r`n替换次数：1`r`n原 SHA256：$(Get-Sha256 (Join-Path $caseDir 'source.before'))`r`n改 SHA256：$(Get-Sha256 (Join-Path $caseDir 'source.after'))`r`n编译退出码：$buildExit`r`n新 DLL：$dllExists`r`n测试退出码：$testExit`r`n目标断言失败命中：$hit`r`n判定：$(if ($detected) {'检出'} else {'不合格'})`r`n",
        [Text.UTF8Encoding]::new($false))
    $evidenceCase = Join-Path $out "work\$($f.Id)"
    [IO.Directory]::CreateDirectory($evidenceCase) | Out-Null
    foreach ($name in 'build.log','test.log','mutation.txt','mutation.diff','source.before','source.after') {
        Copy-Item -LiteralPath (Join-Path $caseDir $name) -Destination (Join-Path $evidenceCase $name) -Force
    }
    Copy-Item -LiteralPath (Join-Path $caseDir ("mutated\" + [IO.Path]::GetFileName($target))) -Destination (Join-Path $evidenceCase ("mutated-" + [IO.Path]::GetFileName($target))) -Force
    $summary.Add("$($f.Id) case=$($f.Case) build_exit=$buildExit dll=$dllExists test_exit=$testExit target_fail=$hit detected=$detected :: $($f.Description)")
    Write-Host "$($f.Id) build=$buildExit test=$testExit target=$hit"
}

$cleanLog = Join-Path $out 'clean-rerun.log'
Push-Location $root
try {
    & .\tools\TerrainHintCheck\run.bat *> $cleanLog
    $cleanExit = $LASTEXITCODE
} finally { Pop-Location }
$cleanText = [IO.File]::ReadAllText($cleanLog, [Text.UTF8Encoding]::new($false))
$cleanLine = ($cleanText -split "`r?`n" | Where-Object { $_ -like '汇总：*' } | Select-Object -Last 1)
$cleanReport = ($cleanText -split "`r?`n" | Where-Object { $_ -like '报告目录：*' } | Select-Object -Last 1)
$summary.Add("")
$summary.Add("最终重建干净版本并全量复跑：clean_exit=$cleanExit；$cleanLine；$cleanReport")
$summary.Add("反向总计：目标故障 $($faults.Count)，检出 $(@($summary | Where-Object { $_ -match 'detected=True' }).Count)，是否全部检出：$allDetected")
$summaryPath = Join-Path $out 'summary.txt'
[IO.File]::WriteAllLines($summaryPath, $summary, [Text.UTF8Encoding]::new($false))
[IO.File]::WriteAllText((Join-Path $root 'tools\TerrainHintCheck\reports\reverse-latest.txt'), $summaryPath, [Text.UTF8Encoding]::new($false))
if (Test-Path -LiteralPath $trRoot) { Remove-Item -LiteralPath $trRoot -Recurse -Force }
Write-Host "报告目录：$out"
Write-Host $summary[-1]
if ($allDetected -and $cleanExit -eq 0) { exit 0 } else { exit 3 }
