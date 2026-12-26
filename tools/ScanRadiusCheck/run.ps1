param(
    [string]$ModRoot = "",
    [string]$WiringRoot = "",
    [switch]$BuildOnly
)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = [IO.Path]::GetFullPath((Join-Path $here '..\..'))
$utf8 = New-Object Text.UTF8Encoding($false)

function Read-Source([string]$path) {
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "缺少生产源文件：$path" }
    return [IO.File]::ReadAllText($path, [Text.Encoding]::UTF8).Replace("`r`n", "`n")
}
function Extract-One([string]$source, [string]$pattern, [string]$label) {
    $hits = [regex]::Matches($source, $pattern)
    if ($hits.Count -ne 1) { throw "精确抽取失败（$label）：命中 $($hits.Count) 处，需要唯一命中" }
    return $hits[0].Value
}

if ($ModRoot -eq "") { $ModRoot = Join-Path $root 'csharp\WkAccess' }
$ModRoot = [IO.Path]::GetFullPath($ModRoot)
if ($WiringRoot -eq "") {
    $main = Join-Path $root 'csharp\WkAccess'
    $registryText = Read-Source (Join-Path $main 'A11yMod\SettingsRegistry.cs')
    if ($registryText.Contains('ScanRadiusSettings.Register(nav);')) {
        $WiringRoot = $main
    } else {
        $candidate = Join-Path $root 'work\wired\csharp\WkAccess'
        if (!(Test-Path -LiteralPath (Join-Path $candidate 'A11yMod\SettingsRegistry.cs'))) {
            throw '主副本的 SettingsRegistry 仍是原件，且找不到已接线的临时镜像 work\wired；请先在镜像应用 patches 后运行，或用 -WiringRoot 指定。'
        }
        $WiringRoot = $candidate
    }
}
$WiringRoot = [IO.Path]::GetFullPath($WiringRoot)

$registry = Read-Source (Join-Path $WiringRoot 'A11yMod\SettingsRegistry.cs')
$menu = Read-Source (Join-Path $WiringRoot 'A11yMod\SettingsMenu.cs')
$scene = Read-Source (Join-Path $WiringRoot 'BM\SceneMonitor.cs')
if (!$registry.Contains('ScanRadiusSettings.Register(nav);')) { throw '接线镜像缺少 SettingsRegistry 的 Register(nav) 最小接线' }
if (!$registry.Contains('d.ValueProvider?.Invoke() ?? CycleText(d)')) { throw '接线镜像缺少 Cycle 实时读句的最小接线' }
if (!$registry.Contains('A11yTolk.Speak(ValueText(d), interrupt: true, bypassSuppress: true);')) { throw '接线镜像缺少 CycleNext 读新值的最小接线' }
if (!$registry.Contains('ScanRadiusSettings.RejectsOutOfRangeCycle(d.Key)')) { throw '接线镜像缺少越界档位白名单校验' }
if (!$menu.Contains('case SettingKind.Cycle: SettingsRegistry.CycleNext(d); break;')) { throw 'SettingsMenu 的 Cycle 回车入口变了，需要复核本检查' }
if (!$scene.Contains('MapBoundsProvider.BeginMapChange(); // 第59项') -or !$scene.Contains('第59项：卸载即丢掉自动建筑范围的整张图测量缓存')) { throw 'SceneMonitor 缺少第59项的换图/卸载缓存失效接线' }

# ── 1. 从接线后的 SettingsRegistry 精确抽取类型定义和真实方法 ──
$typesStart = $registry.IndexOf('public enum SettingKind')
$registryClass = $registry.IndexOf('public static class SettingsRegistry')
if ($typesStart -lt 0 -or $registryClass -le $typesStart) { throw '未能定位 SettingKind..SettingGroup 类型段' }
$docStart = $registry.LastIndexOf('/**', $registryClass, [StringComparison]::Ordinal)
$docLineStart = $registry.LastIndexOf('/// <summary>', $registryClass, [StringComparison]::Ordinal)
if ($docLineStart -lt 0) { throw '未能定位 SettingsRegistry 的文档注释起点' }
$types = $registry.Substring($typesStart, $docLineStart - $typesStart).TrimEnd()
$applyLoaded = Extract-One $registry '(?ms)^    static void ApplyLoaded\(SettingDef d\)\n    \{.*?^    \}\n' 'ApplyLoaded'
$tailStart = $registry.IndexOf('    public static bool ReadBool(SettingDef d)')
$classEnd = $registry.LastIndexOf("`n}")
if ($tailStart -lt 0 -or $classEnd -le $tailStart) { throw '未能定位 ReadBool..CycleNext 段' }
$tail = $registry.Substring($tailStart, $classEnd - $tailStart).TrimEnd()

$generated = Join-Path $here 'Generated'
if (Test-Path -LiteralPath $generated) {
    $resolvedGenerated = [IO.Path]::GetFullPath($generated)
    if (!$resolvedGenerated.StartsWith([IO.Path]::GetFullPath($here), [StringComparison]::OrdinalIgnoreCase)) { throw '生成目录超出检查目录' }
    Get-ChildItem -LiteralPath $generated -Filter '*.g.cs' -File | Remove-Item -Force
} else { [IO.Directory]::CreateDirectory($generated) | Out-Null }

$typesCs = @(
    '// 由 run.ps1 从接线后的正式 SettingsRegistry.cs 精确抽取（未改写语义）。',
    '#nullable enable',
    'namespace WkAccess.A11yMod',
    '{',
    $types,
    '}'
) -join "`n"
[IO.File]::WriteAllText((Join-Path $generated 'SettingsTypes.g.cs'), $typesCs, $utf8)

$engineCs = @(
    '// 由 run.ps1 从接线后的正式 SettingsRegistry.cs 精确抽取的真实设置引擎方法。',
    '#nullable enable',
    'using WkAccess.BM.Navigation;',
    '',
    'namespace WkAccess.A11yMod',
    '{',
    'public static partial class SettingsRegistry',
    '{',
    '    // ---- 从正式文件精确抽取：ApplyLoaded ----',
    $applyLoaded.TrimEnd(),
    '',
    '    // ---- 从正式文件精确抽取：ReadBool .. CycleNext（含 ValueText、SetInt、CycleNext） ----',
    $tail,
    '}',
    '}'
) -join "`n"
[IO.File]::WriteAllText((Join-Path $generated 'SettingsRegistryExtract.g.cs'), $engineCs, $utf8)

# ── 2. 从正式 SettingsMenu 精确抽取 CurrentText，原样用于读句回放 ──
$current = Extract-One $menu '(?ms)^    static string CurrentText\(\)\n    \{.*?^    \}\n' 'SettingsMenu.CurrentText'
$menuReplay = @(
    '// 由 run.ps1 从正式 SettingsMenu.cs 精确抽取 CurrentText；下面只补同名的选中态字段/属性供回放。',
    '#nullable enable',
    'using WkAccess.BM.Navigation;',
    '',
    'namespace WkAccess.A11yMod',
    '{',
    'public static partial class SettingsMenuTextReplay',
    '{',
    '    const int LEVEL_ENTRY = 4;',
    '    public static int _level;',
    '    public static int _groupIdx;',
    '    public static int _itemIdx;',
    '    public static MenuList? _list;',
    '    public static List<string>? _entries;',
    '    public static int _entryIdx;',
    '    public static int _actionIdx;',
    '    static readonly List<SettingGroup> _groupTrail = new();',
    '    static IReadOnlyList<SettingGroup> VisibleGroups => _groupTrail.Count == 0',
    '        ? SettingsRegistry.Groups',
    '        : _groupTrail[_groupTrail.Count - 1].Children;',
    '',
    '    static SettingGroup CurrentGroup => VisibleGroups[_groupIdx];',
    '    static List<SettingDef> CurrentItems => CurrentGroup.Items;',
    '    static SettingDef? CurrentItem => _level == 1 && _itemIdx >= 0 && _itemIdx < CurrentItems.Count ? CurrentItems[_itemIdx] : null;',
    '    static MenuListItem? CurrentListItem => _list != null && _itemIdx >= 0 && _itemIdx < _list.Items.Count ? _list.Items[_itemIdx] : null;',
    '    public static void SelectItem(int groupIndex, int itemIndex) { _level = 1; _groupIdx = groupIndex; _itemIdx = itemIndex; _list = null; _entries = null; _entryIdx = 0; _actionIdx = 0; }',
    '',
    $current.TrimEnd(),
    '}',
    '}'
) -join "`n"
[IO.File]::WriteAllText((Join-Path $generated 'MenuTextReplay.g.cs'), $menuReplay, $utf8)

# ── 3. 源指纹（运行前后都校验）──
$sources = @(
    @('M', 'BM\Navigation\ScanRadiusPolicy.cs'),
    @('M', 'BM\Navigation\MapBoundsProvider.cs'),
    @('M', 'BM\Navigation\EnvironmentScanner.cs'),
    @('M', 'A11yMod\ScanRadiusSettings.cs'),
    @('M', 'A11yMod\WkConfig.cs'),
    @('W', 'A11yMod\SettingsRegistry.cs'),
    @('W', 'A11yMod\SettingsMenu.cs'),
    @('W', 'BM\SceneMonitor.cs'),
    @('W', 'ModMain.cs')
)
$sha = [Security.Cryptography.SHA256]::Create()
try {
    $rows = foreach ($item in $sources) {
        $scope = $item[0]; $rel = $item[1]
        $base = if ($scope -eq 'M') { $ModRoot } else { $WiringRoot }
        $path = Join-Path $base $rel
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "源指纹缺少：$path" }
        $hash = [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($path))).Replace('-', '')
        '        new SourceRow("' + $scope + '", "' + $rel.Replace('\', '/') + '", "' + $hash + '"),'
    }
} finally { $sha.Dispose() }
function B64([string]$s) { return [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($s)) }
$modLine = '    public static string ModRoot => System.Text.Encoding.UTF8.GetString(System.Convert.FromBase64String("' + (B64 $ModRoot) + '"));'
$wiringLine = '    public static string WiringRoot => System.Text.Encoding.UTF8.GetString(System.Convert.FromBase64String("' + (B64 $WiringRoot) + '"));'
$inputsCs = @(
    '// 由 run.ps1 生成：每次构建的源指纹与根路径。正式源码变化必须重新生成并在运行前后核对。',
    'internal static class SourceInputs',
    '{',
    $modLine,
    $wiringLine,
    '    public readonly record struct SourceRow(string Scope, string Path, string Sha256);',
    '    public static readonly SourceRow[] Sources =',
    '    {',
    ($rows -join "`n"),
    '    };',
    '}'
) -join "`n"
[IO.File]::WriteAllText((Join-Path $generated 'Inputs.g.cs'), $inputsCs, $utf8)

Write-Host "[ScanRadiusCheck] ModRoot=$ModRoot"
Write-Host "[ScanRadiusCheck] WiringRoot=$WiringRoot"
$project = Join-Path $here 'ScanRadiusCheck.csproj'
$env:NuGetAudit = 'false'
& dotnet build $project -c Release --nologo -v:minimal "-p:ModRoot=$ModRoot" "-p:NuGetAudit=false"
if ($LASTEXITCODE -ne 0) { Write-Host "[ScanRadiusCheck] 编译失败 exit=$LASTEXITCODE"; exit $LASTEXITCODE }
$dll = Join-Path $here 'bin\Release\net8.0\ScanRadiusCheck.dll'
if (!(Test-Path -LiteralPath $dll -PathType Leaf)) { Write-Host '[ScanRadiusCheck] 找不到刚编译的测试 DLL'; exit 4 }
if ($BuildOnly) { Write-Host '[ScanRadiusCheck] BUILD_OK exit=0'; exit 0 }
& dotnet $dll @args
$runCode = $LASTEXITCODE
if ($runCode -eq 0 -or $runCode -eq 3 -or $runCode -eq 4) { exit $runCode }
Write-Host "[ScanRadiusCheck] 程序异常退出 $runCode"
exit $runCode
