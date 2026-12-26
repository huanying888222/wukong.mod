param([string]$Only = "")
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$root = [IO.Path]::GetFullPath((Join-Path $here '..\..\..'))
$clean = Join-Path $root 'csharp\WkAccess'
$tool = Join-Path $root 'tools\ScanRadiusCheck'
$runPs1 = Join-Path $tool 'run.ps1'
$runId = [guid]::NewGuid().ToString('N').Substring(0,8)
$workBase = Join-Path $root ".sr\$runId"
$evidence = Join-Path $tool "reports\reverse-$runId"
$utf8 = New-Object Text.UTF8Encoding($false)
New-Item -ItemType Directory -Force -Path $workBase, $evidence | Out-Null
if (!(Test-Path -LiteralPath (Join-Path $clean 'A11yMod\SettingsRegistry.cs'))) { throw '找不到 clean 接线镜像' }

$variants = @(
    @{
        Id = 'R1'; Expected = 'S59-I-fallback'
        File = 'BM\Navigation\EnvironmentScanner.cs'
        Fault = '漏交互图标兜底：仅把第三路图标兜底仍写死100米，其余两路和交互设置正常'
        Changes = @(@{
            Old = @'
var dist = HorizontalDistance(playerPos.Value, pos);
                            if (dist > radius) continue;

                            result.Add(new ScanTarget
                            {
                                Distance = dist,
                                Azimuth = CalcAzimuth(playerPos.Value, pos),
                                Position = pos,
                                Name = ResolveInteractName(actor, entry.Value),
'@
            New = @'
var dist = HorizontalDistance(playerPos.Value, pos);
                            if (dist > 100.0) continue; // 故障：图标兜底仍写死旧100米

                            result.Add(new ScanTarget
                            {
                                Distance = dist,
                                Azimuth = CalcAzimuth(playerPos.Value, pos),
                                Position = pos,
                                Name = ResolveInteractName(actor, entry.Value),
'@
        })
    },
    @{
        Id = 'R2'; Expected = 'S59-02-enemy-menu'
        File = 'BM\Navigation\EnvironmentScanner.cs'
        Fault = '怪物仍写死60米：怪物只读入口忽略设置，交互/建筑不动'
        Changes = @(@{
            Old = 'public static double EnemyScanRadius => ScanRadiusPolicy.EnemyRadiusMeters;'
            New = 'public static double EnemyScanRadius => 60.0;   // 故障：怪物仍写死60米'
        })
    },
    @{
        Id = 'R3'; Expected = 'S59-11-old-config'
        File = 'BM\Navigation\MapBoundsProvider.cs'
        Fault = '建筑跨图残留：自动半径作废/失败时不回退150，沿用上张图的成功值'
        Changes = @(
            @{
                Old = "        _automaticBuildingRadius = DefaultBuildingRadius;`n        _automaticResolved = false;`n        _automaticAttempted = false;"
                New = "        // 故障：作废标志但保留旧图的自动半径值`n        _automaticResolved = false;`n        _automaticAttempted = false;"
            },
            @{
                Old = "        // 换图失败会停在解析的任一提前返回/异常分支；每次尝试前先清成回退值，绝不沿用上一张图。`n        _automaticBuildingRadius = DefaultBuildingRadius;`n        _automaticResolved = TryResolveAutomaticBuildingRadius(levelId);`n        if (!_automaticResolved) _automaticBuildingRadius = DefaultBuildingRadius;"
                New = "        // 故障：失败不显式回退，沿用上一张图的自动半径`n        _automaticResolved = TryResolveAutomaticBuildingRadius(levelId);"
            },
            @{
                Old = "    static bool TryResolveAutomaticBuildingRadius(int levelId)`n    {`n        _automaticBuildingRadius = DefaultBuildingRadius;`n        try"
                New = "    static bool TryResolveAutomaticBuildingRadius(int levelId)`n    {`n        try"
            }
        )
    },
    @{
        Id = 'R4'; Expected = 'S59-04-building-menu-fallback'
        File = 'BM\Navigation\ScanRadiusPolicy.cs'
        Fault = '固定500被截断：固定档也套用自动上限400'
        Changes = @(@{
            Old = ': BuildingFixedChoicesMeters[_buildingIndex - 1];'
            New = ': Math.Min(BuildingFixedChoicesMeters[_buildingIndex - 1], 400.0);'
        })
    },
    @{
        Id = 'R5'; Expected = 'S59-06-auto-persist'
        File = 'A11yMod\SettingsRegistry.cs'
        Fault = '自动保存成固定：CycleNext把建筑自动档0错存成固定150档索引2（与自动实际140区分）'
        Changes = @(@{
            Old = '        WkConfig.SetInt(d.Key, next);   // 循环型的下标也走 Int 那套持久化（同一个键）'
            New = "        int savedIndex = (d.Key == ScanRadiusSettings.BuildingKey && next == 0) ? 2 : next;   // 故障：自动档错存固定150档`n        WkConfig.SetInt(d.Key, savedIndex);   // 循环型的下标也走 Int 那套持久化（同一个键）"
        })
    },
    @{
        Id = 'R6'; Expected = 'S59-05-building-menu-map'
        File = 'BM\Navigation\ScanRadiusPolicy.cs'
        Fault = '菜单读旧地图距离：第一次自动读句缓存后，换图仍念旧值'
        Changes = @(@{
            Old = @'
    public static string BuildingDisplayText
    {
        get
        {
            double radius = BuildingRadiusMeters;
            return IsBuildingAuto ? $"自动，当前{radius:0}米" : $"固定，当前{radius:0}米";
        }
    }
'@
            New = @'
    static string? _cachedAutoMenuText;   // 故障：缓存“当前多少米”，换图不失效

    public static string BuildingDisplayText
    {
        get
        {
            double radius = BuildingRadiusMeters;
            if (IsBuildingAuto)
            {
                _cachedAutoMenuText ??= $"自动，当前{radius:0}米";
                return _cachedAutoMenuText;
            }
            return $"固定，当前{radius:0}米";
        }
    }
'@
        })
    }
)

function Replace-Once([string]$text, [string]$old, [string]$new, [string]$id) {
    $count = 0; $at = 0
    while (($at = $text.IndexOf($old, $at, [StringComparison]::Ordinal)) -ge 0) { $count++; $at += $old.Length }
    if ($count -ne 1) { throw "$id 故障注入原文命中 $count 次（需要唯一一次）：$($old.Substring(0, [Math]::Min(70, $old.Length)))" }
    return $text.Replace($old, $new)
}

$summary = New-Object System.Collections.Generic.List[string]
$failed = $false
foreach ($v in $variants) {
    $id = $v.Id
    if ($Only -ne '' -and $id -ne $Only) { continue }
    $dest = Join-Path $workBase $id
    $resolvedWork = [IO.Path]::GetFullPath($workBase)
    $resolvedDest = [IO.Path]::GetFullPath($dest)
    if (!$resolvedDest.StartsWith($resolvedWork + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw '变体目录越出 work\reverse' }
    if (Test-Path -LiteralPath $resolvedDest) { Remove-Item -LiteralPath $resolvedDest -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $resolvedDest | Out-Null
    $variantWk = Join-Path $resolvedDest 'csharp\WkAccess'
    robocopy $clean $variantWk /E /XD bin obj /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "$id 复制独立测试输入失败 robocopy=$LASTEXITCODE" }

    $target = Join-Path $variantWk $v.File
    $text = [IO.File]::ReadAllText($target, [Text.Encoding]::UTF8).Replace("`r`n", "`n")
    foreach ($change in $v.Changes) { $text = Replace-Once $text ($change.Old.Replace("`r`n", "`n")) ($change.New.Replace("`r`n", "`n")) $id }
    [IO.File]::WriteAllText($target, $text, $utf8)
    $faultText = @("变体 $id : $($v.Fault)", "唯一修改文件：csharp\WkAccess\$($v.File)", "预期首个失败用例：$($v.Expected)", "变更：") + ($v.Changes | ForEach-Object { "--- old ---`n$($_.Old)`n+++ new +++`n$($_.New)" })
    [IO.File]::WriteAllText((Join-Path $evidence "$id.fault.txt"), ($faultText -join "`n"), $utf8)

    # 1) 只编译：run.ps1 从本变体真实源码生成抽取文件并编译直接链接的生产文件，退出0才继续。
    $buildLog = Join-Path $evidence "$id.build.log"
    $buildOut = & powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $runPs1 -ModRoot $variantWk -WiringRoot $variantWk -BuildOnly 2>&1 | Out-String
    $buildExit = $LASTEXITCODE
    [IO.File]::WriteAllText($buildLog, $buildOut, $utf8)
    if ($buildExit -ne 0) { "BUILD FAILED $id exit=$buildExit"; $failed = $true; break }

    # 2) 运行刚由故障版源码编译出的 DLL，不重建、不复用旧 DLL。
    $dll = Join-Path $tool 'bin\Release\net8.0\ScanRadiusCheck.dll'
    $runOut = & dotnet $dll 2>&1 | Out-String
    $runExit = $LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $evidence "$id.run.log"), $runOut, $utf8)
    $first = ''
    $m = [regex]::Match($runOut, '(?m)^FAIL\s+([^\s:]+):')
    if ($m.Success) { $first = $m.Groups[1].Value }
    $line = "$id`t$($v.File)`t$buildExit`t$runExit`t$($v.Expected)`t$first"
    $summary.Add($line)
    "VARIANT $id build_exit=$buildExit run_exit=$runExit expected=$($v.Expected) first_fail=$first"
    if ($runExit -ne 3 -or $first -ne $v.Expected) { $failed = $true }
}

if ($Only -eq '') {
    [IO.File]::WriteAllText((Join-Path $evidence 'reverse-summary.tsv'), ("id`tfile`tbuild_exit`trun_exit`texpected_first_fail`tobserved_first_fail`n" + ($summary -join "`n") + "`n"), $utf8)
    # 3) 故障验证后必须恢复正式源码的 Generated 指纹并重建干净检查版、跑全量。
    $cleanLog = Join-Path $evidence 'clean-after-reverse.console.log'
    $cleanOut = & powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $runPs1 2>&1 | Out-String
    $cleanExit = $LASTEXITCODE
    [IO.File]::WriteAllText($cleanLog, $cleanOut, $utf8)
    "CLEAN_AFTER_REVERSE exit=$cleanExit"
    if ($cleanExit -ne 0 -or !$cleanOut.Contains('RESULT passed=50 failed=0 exit=0')) { $failed = $true }
}
if ($failed) { exit 5 }
if ((Resolve-Path -LiteralPath $workBase).Path -eq [IO.Path]::GetFullPath((Join-Path $root ".sr\$runId"))) {
    Remove-Item -LiteralPath $workBase -Recurse -Force
}
exit 0
