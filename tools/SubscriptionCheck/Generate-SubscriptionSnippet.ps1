# 从真实 ModMain.cs 提取本轮 14 处接线/退订及三个处理方法，供隔离检查编译。
# 事件发布者、游戏对象和读屏由 Stubs.cs 替身。生成物只存在 obj 目录，不改正式源码。
param(
    [Parameter(Mandatory = $true)][string]$ModRoot,
    [Parameter(Mandatory = $true)][string]$Output
)

$ErrorActionPreference = 'Stop'
$modPath = [IO.Path]::GetFullPath((Join-Path $ModRoot 'ModMain.cs'))
if (-not (Test-Path -LiteralPath $modPath)) { throw "找不到 ModMain.cs：$modPath" }
$text = [IO.File]::ReadAllText($modPath)

function Mask-CSharp([string]$source) {
    $chars = $source.ToCharArray()
    $n = $source.Length
    $i = 0
    while ($i -lt $n) {
        if ($source[$i] -eq '/' -and $i + 1 -lt $n -and $source[$i + 1] -eq '/') {
            while ($i -lt $n -and $source[$i] -ne "`n") { $chars[$i] = [char]' '; $i++ }
            continue
        }
        if ($source[$i] -eq '/' -and $i + 1 -lt $n -and $source[$i + 1] -eq '*') {
            $chars[$i] = [char]' '; $chars[$i + 1] = [char]' '; $i += 2
            while ($i -lt $n) {
                if ($source[$i] -eq '*' -and $i + 1 -lt $n -and $source[$i + 1] -eq '/') {
                    $chars[$i] = [char]' '; $chars[$i + 1] = [char]' '; $i += 2
                    break
                }
                if ($source[$i] -ne "`n") { $chars[$i] = [char]' ' }
                $i++
            }
            continue
        }
        if ($source[$i] -eq '"') {
            $verbatim = ($i -gt 0 -and $source[$i - 1] -eq '@')
            $chars[$i] = [char]' '; $i++
            while ($i -lt $n) {
                if ($verbatim) {
                    if ($source[$i] -eq '"') {
                        if ($i + 1 -lt $n -and $source[$i + 1] -eq '"') {
                            $chars[$i] = [char]' '; $chars[$i + 1] = [char]' '; $i += 2; continue
                        }
                        $chars[$i] = [char]' '; $i++; break
                    }
                }
                else {
                    if ($source[$i] -eq '\') {
                        $chars[$i] = [char]' '
                        if ($i + 1 -lt $n) { $chars[$i + 1] = [char]' ' }
                        $i += 2; continue
                    }
                    if ($source[$i] -eq '"') {
                        $chars[$i] = [char]' '; $i++; break
                    }
                }
                if ($source[$i] -ne "`n") { $chars[$i] = [char]' ' }
                $i++
            }
            continue
        }
        if ($source[$i] -eq "'") {
            $chars[$i] = [char]' '; $i++
            while ($i -lt $n) {
                if ($source[$i] -eq '\') {
                    $chars[$i] = [char]' '
                    if ($i + 1 -lt $n) { $chars[$i + 1] = [char]' ' }
                    $i += 2; continue
                }
                if ($source[$i] -eq "'") {
                    $chars[$i] = [char]' '; $i++; break
                }
                if ($source[$i] -ne "`n") { $chars[$i] = [char]' ' }
                $i++
            }
            continue
        }
        $i++
    }
    return (-join $chars)
}

function Find-MethodBounds([string]$masked, [string]$signature) {
    $sig = $masked.IndexOf($signature, [StringComparison]::Ordinal)
    if ($sig -lt 0) { throw "找不到方法：$signature" }
    if ($masked.IndexOf($signature, $sig + 1, [StringComparison]::Ordinal) -ge 0) {
        throw "方法签名不唯一：$signature"
    }
    $open = $masked.IndexOf('{', $sig)
    if ($open -lt 0) { throw "方法缺少方法体：$signature" }
    $depth = 0
    for ($i = $open; $i -lt $masked.Length; $i++) {
        if ($masked[$i] -eq '{') { $depth++ }
        elseif ($masked[$i] -eq '}') {
            $depth--
            if ($depth -eq 0) {
                return @{ Start = ($open + 1); Length = ($i - $open - 1) }
            }
        }
    }
    throw "方法括号不配对：$signature"
}

function Get-MethodText([string]$masked, [string]$sourceText, [string]$signature) {
    $sig = $masked.IndexOf($signature, [StringComparison]::Ordinal)
    if ($sig -lt 0) { throw "找不到方法：$signature" }
    $open = $masked.IndexOf('{', $sig)
    $semi = $masked.IndexOf(';', $sig)
    if ($semi -ge 0 -and ($open -lt 0 -or $semi -lt $open)) {
        $lineStart = $masked.LastIndexOf("`n", $sig)
        if ($lineStart -lt 0) { $lineStart = 0 } else { $lineStart++ }
        $lineEnd = $masked.IndexOf("`n", $semi)
        if ($lineEnd -lt 0) { $lineEnd = $masked.Length }
        return $sourceText.Substring($lineStart, $lineEnd - $lineStart).TrimEnd("`r")
    }
    $b = Find-MethodBounds $masked $signature
    $lineStart = $masked.LastIndexOf("`n", $sig)
    if ($lineStart -lt 0) { $lineStart = 0 } else { $lineStart++ }
    $close = $b.Start + $b.Length
    return $sourceText.Substring($lineStart, $close - $lineStart + 1).TrimEnd("`r")
}

function Get-LineByMarker([string]$masked, [string]$sourceText, [string]$marker, [int]$regionStart, [int]$regionLength) {
    $span = $masked.Substring($regionStart, $regionLength)
    $local = $span.IndexOf($marker, [StringComparison]::Ordinal)
    if ($local -lt 0) { throw "找不到行标记：$marker" }
    $abs = $regionStart + $local
    $lineStart = $masked.LastIndexOf("`n", $abs)
    if ($lineStart -lt 0) { $lineStart = 0 } else { $lineStart++ }
    $lineEnd = $masked.IndexOf("`n", $abs)
    if ($lineEnd -lt 0) { $lineEnd = $masked.Length }
    return $sourceText.Substring($lineStart, $lineEnd - $lineStart).TrimEnd("`r")
}

function Get-BlockByMarkers([string]$masked, [string]$sourceText, [string]$startMarker, [string]$endMarker, [int]$regionStart, [int]$regionLength) {
    $span = $masked.Substring($regionStart, $regionLength)
    $startLocal = $span.IndexOf($startMarker, [StringComparison]::Ordinal)
    if ($startLocal -lt 0) { throw "找不到块起点：$startMarker" }
    $endLocal = $span.IndexOf($endMarker, $startLocal, [StringComparison]::Ordinal)
    if ($endLocal -lt 0) { throw "找不到块终点：$endMarker" }
    $startAbs = $regionStart + $startLocal
    $endAbs = $regionStart + $endLocal
    $lineStart = $masked.LastIndexOf("`n", $startAbs)
    if ($lineStart -lt 0) { $lineStart = 0 } else { $lineStart++ }
    $lineEnd = $masked.IndexOf("`n", $endAbs)
    if ($lineEnd -lt 0) { $lineEnd = $masked.Length }
    return $sourceText.Substring($lineStart, $lineEnd - $lineStart).TrimEnd("`r")
}

function Get-BalancedBlockByMarker([string]$masked, [string]$sourceText, [string]$startMarker, [int]$regionStart, [int]$regionLength) {
    $span = $masked.Substring($regionStart, $regionLength)
    $local = $span.IndexOf($startMarker, [StringComparison]::Ordinal)
    if ($local -lt 0) { throw "找不到块标记：$startMarker" }
    $abs = $regionStart + $local
    $lineStart = $masked.LastIndexOf("`n", $abs)
    if ($lineStart -lt 0) { $lineStart = 0 } else { $lineStart++ }
    $open = $masked.IndexOf('{', $abs)
    if ($open -lt 0) { throw "块标记后没有 '{'：$startMarker" }
    $depth = 0
    for ($i = $open; $i -lt $masked.Length; $i++) {
        if ($masked[$i] -eq '{') { $depth++ }
        elseif ($masked[$i] -eq '}') {
            $depth--
            if ($depth -eq 0) {
                $lineEnd = $masked.IndexOf("`n", $i)
                if ($lineEnd -lt 0) { $lineEnd = $masked.Length }
                return $sourceText.Substring($lineStart, $lineEnd - $lineStart).TrimEnd("`r")
            }
        }
    }
    throw "块括号不配对：$startMarker"
}

function Get-FieldLine([string]$masked, [string]$sourceText, [string]$field) {
    $pattern = '(?m)^[ \t]*static\s+Action[^\r\n;]*\s+' + [regex]::Escape($field) + '\s*;[ \t]*\r?$'
    $m = [regex]::Match($masked, $pattern)
    if (-not $m.Success) { throw "找不到事件字段声明：$field" }
    return $sourceText.Substring($m.Index, $m.Length).TrimEnd("`r")
}

$masked = Mask-CSharp $text
$init = Find-MethodBounds $masked 'public void Init()'
$deinit = Find-MethodBounds $masked 'public void DeInit()'

$groups = @(
    @{ Name='PageHint'; Field=$null; Event='PageHintDetector.OnPageEnter'; InitStart='PageHintDetector.OnPageEnter -= OnPageHintEnter;'; InitEnd='PageHintDetector.OnPageEnter +='; DeinitLine='PageHintDetector.OnPageEnter -= OnPageHintEnter;' },
    @{ Name='BagTab'; Field=$null; Event='BagTabAnnouncer.OnTabEnter'; InitStart='BagTabAnnouncer.OnTabEnter -= OnBagTabEnter;'; InitEnd='BagTabAnnouncer.OnTabEnter +='; DeinitLine='BagTabAnnouncer.OnTabEnter -= OnBagTabEnter;' },
    @{ Name='LearnTalentDetail'; Field='_onLearnTalentDetail'; Event='LearnTalentAnnouncer.OnDetailReady'; InitStart='var previousLearnTalent = _onLearnTalentDetail;'; InitEnd='LearnTalentAnnouncer.OnDetailReady +='; DeinitStart='var learnTalentDetail = _onLearnTalentDetail;'; DeinitEnd='_onLearnTalentDetail = null;' },
    @{ Name='EditionAward'; Field='_onEditionItemChanged'; Event='EditionAwardSpeaker.OnItemChanged'; InitStart='var editionItemChanged = _onEditionItemChanged;'; InitEnd='EditionAwardSpeaker.OnItemChanged +='; DeinitStart='if (_onEditionItemChanged != null)'; DeinitEnd=$null },
    @{ Name='SliderPage'; Field='_onSliderEnter'; Event='SliderPageDetector.OnSliderEnter'; InitStart='var sliderEnter = _onSliderEnter;'; InitEnd='SliderPageDetector.OnSliderEnter +='; DeinitStart='if (_onSliderEnter != null)'; DeinitEnd=$null },
    @{ Name='Shop'; Field='_onShopAnnounce'; Event='ShopAnnouncer.OnAnnounce'; InitStart='var shopAnnounce = _onShopAnnounce;'; InitEnd='ShopAnnouncer.OnAnnounce +='; DeinitStart='if (_onShopAnnounce != null)'; DeinitEnd=$null },
    @{ Name='SoulCollect'; Field='_onSoulCollectAnnounce'; Event='SoulCollectAnnouncer.OnAnnounce'; InitStart='var soulCollectAnnounce = _onSoulCollectAnnounce;'; InitEnd='SoulCollectAnnouncer.OnAnnounce +='; DeinitStart='if (_onSoulCollectAnnounce != null)'; DeinitEnd=$null },
    @{ Name='WeaponBuild'; Field='_onWeaponBuildAnnounce'; Event='WeaponBuildAnnouncer.OnAnnounce'; InitStart='var weaponBuildAnnounce = _onWeaponBuildAnnounce;'; InitEnd='WeaponBuildAnnouncer.OnAnnounce +='; DeinitStart='if (_onWeaponBuildAnnounce != null)'; DeinitEnd=$null },
    @{ Name='EquipBuild'; Field='_onEquipBuildAnnounce'; Event='EquipBuildAnnouncer.OnAnnounce'; InitStart='var equipBuildAnnounce = _onEquipBuildAnnounce;'; InitEnd='EquipBuildAnnouncer.OnAnnounce +='; DeinitStart='if (_onEquipBuildAnnounce != null)'; DeinitEnd=$null },
    @{ Name='Farm'; Field='_onFarmAnnounce'; Event='FarmAnnouncer.OnAnnounce'; InitStart='var farmAnnounce = _onFarmAnnounce;'; InitEnd='FarmAnnouncer.OnAnnounce +='; DeinitStart='if (_onFarmAnnounce != null)'; DeinitEnd=$null },
    @{ Name='SoulSkillStrength'; Field='_onSoulSkillStrengthAnnounce'; Event='SoulSkillStrengthAnnouncer.OnAnnounce'; InitStart='var soulSkillStrengthAnnounce = _onSoulSkillStrengthAnnounce;'; InitEnd='SoulSkillStrengthAnnouncer.OnAnnounce +='; DeinitStart='if (_onSoulSkillStrengthAnnounce != null)'; DeinitEnd=$null },
    @{ Name='Alchemy'; Field='_onAlchemyAnnounce'; Event='AlchemyAnnouncer.OnAnnounce'; InitStart='var alchemyAnnounce = _onAlchemyAnnounce;'; InitEnd='AlchemyAnnouncer.OnAnnounce +='; DeinitStart='if (_onAlchemyAnnounce != null)'; DeinitEnd=$null },
    @{ Name='LearnLegacyTalent'; Field='_onLearnLegacyAnnounce'; Event='LearnLegacyTalentAnnouncer.OnAnnounce'; InitStart='var learnLegacyAnnounce = _onLearnLegacyAnnounce;'; InitEnd='LearnLegacyTalentAnnouncer.OnAnnounce +='; DeinitStart='if (_onLearnLegacyAnnounce != null)'; DeinitEnd=$null },
    @{ Name='BagSubTab'; Field='_onBagSubTabAnnounce'; Event='BagSubTabAnnouncer.OnAnnounce'; InitStart='var bagSubTabAnnounce = _onBagSubTabAnnounce;'; InitEnd='BagSubTabAnnouncer.OnAnnounce +='; DeinitStart='if (_onBagSubTabAnnounce != null)'; DeinitEnd=$null }
)

$initPieces = New-Object System.Collections.Generic.List[string]
$deinitPieces = New-Object System.Collections.Generic.List[string]
$fieldLines = New-Object System.Collections.Generic.List[string]
foreach ($g in $groups) {
    if ($g.Field) { $fieldLines.Add((Get-FieldLine $masked $text $g.Field)) }
    $initBlock = Get-BlockByMarkers $masked $text $g.InitStart $g.InitEnd $init.Start $init.Length
    $initPieces.Add("        // ---- $($g.Name) ----")
    $initPieces.Add($initBlock)
    if ($g.DeinitLine) {
        $de = Get-LineByMarker $masked $text $g.DeinitLine $deinit.Start $deinit.Length
    }
    elseif ($g.DeinitEnd) {
        $de = Get-BlockByMarkers $masked $text $g.DeinitStart $g.DeinitEnd $deinit.Start $deinit.Length
    }
    else {
        $de = Get-BalancedBlockByMarker $masked $text $g.DeinitStart $deinit.Start $deinit.Length
    }
    $deinitPieces.Add("        // ---- $($g.Name) ----")
    $deinitPieces.Add($de)
}

$lifecycleInit = Get-LineByMarker $masked $text 'var lifecycleVersion = BeginLifecycle();' $init.Start $init.Length
$lifecycleStop = Get-LineByMarker $masked $text 'EndLifecycle();' $deinit.Start $deinit.Length
$methods = @(
    (Get-MethodText $masked $text 'static int BeginLifecycle()'),
    (Get-MethodText $masked $text 'static void EndLifecycle()'),
    (Get-MethodText $masked $text 'static bool IsLifecycleCurrent(int version)'),
    (Get-MethodText $masked $text 'static void OnLearnTalentDetail(string detail, int lifecycleVersion)'),
    (Get-MethodText $masked $text 'static void OnBagTabEnter(string tab)'),
    (Get-MethodText $masked $text 'static void OnPageHintEnter(EnPageID page)')
)

$sha = [Security.Cryptography.SHA256]::Create()
try { $hash = [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($modPath))).Replace('-', '') }
finally { $sha.Dispose() }
$outDir = Split-Path -Parent $Output
if (-not [string]::IsNullOrWhiteSpace($outDir)) { New-Item -ItemType Directory -Path $outDir -Force | Out-Null }

$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('// <auto-generated> 由 Generate-SubscriptionSnippet.ps1 从当前 ModMain.cs 提取，仅供离线测试。')
[void]$sb.AppendLine('#nullable enable')
[void]$sb.AppendLine('using System;')
[void]$sb.AppendLine('using System.Collections.Generic;')
[void]$sb.AppendLine('using System.Threading;')
[void]$sb.AppendLine('using System.Threading.Tasks;')
[void]$sb.AppendLine('using b1;')
[void]$sb.AppendLine('using WkAccess.A11y;')
[void]$sb.AppendLine('using WkAccess.A11yMod;')
[void]$sb.AppendLine('using WkAccess.BM.UI;')
[void]$sb.AppendLine()
[void]$sb.AppendLine('namespace WkAccess')
[void]$sb.AppendLine('{')
[void]$sb.AppendLine('    internal static class SubscriptionSnippet')
[void]$sb.AppendLine('    {')
[void]$sb.AppendLine('        public const string ModMainPath = "' + $modPath.Replace('\', '\\').Replace('"', '\"') + '";')
[void]$sb.AppendLine('        public const string ModMainSha256 = "' + $hash + '";')
[void]$sb.AppendLine('        static volatile bool _alive = true;')
[void]$sb.AppendLine('        static int _lifecycleVersion;')
foreach ($line in ($fieldLines | Select-Object -Unique)) { [void]$sb.AppendLine('        ' + $line) }
[void]$sb.AppendLine()
[void]$sb.AppendLine('        public static void ResetHarness()')
[void]$sb.AppendLine('        {')
[void]$sb.AppendLine('            BeginLifecycle();')
[void]$sb.AppendLine('            _alive = true;')
foreach ($line in ($fieldLines | Select-Object -Unique)) {
    $name = [regex]::Match($line, '(_on\w+)').Groups[1].Value
    [void]$sb.AppendLine("            $name = null;")
}
[void]$sb.AppendLine('        }')
[void]$sb.AppendLine()
[void]$sb.AppendLine('        public static void InitAll()')
[void]$sb.AppendLine('        {')
[void]$sb.AppendLine('            ' + $lifecycleInit)
foreach ($p in $initPieces) { [void]$sb.AppendLine($p) }
[void]$sb.AppendLine('        }')
[void]$sb.AppendLine()
[void]$sb.AppendLine('        public static void DeInitAll()')
[void]$sb.AppendLine('        {')
[void]$sb.AppendLine('            ' + $lifecycleStop)
foreach ($p in $deinitPieces) { [void]$sb.AppendLine($p) }
[void]$sb.AppendLine('        }')
[void]$sb.AppendLine()
foreach ($m in $methods) { [void]$sb.AppendLine('        ' + $m); [void]$sb.AppendLine() }
[void]$sb.AppendLine('    }')
[void]$sb.AppendLine('}')

# 额外生成延时可控的接线副本，原版仍用于真实入队测试。
$delayCopy = $sb.ToString()
$delayCopy = $delayCopy.Substring($delayCopy.IndexOf('namespace WkAccess'))
foreach ($marker in @('Task.Run(async () =>', 'await Task.Delay(500);')) {
    if ([regex]::Matches($delayCopy, [regex]::Escape($marker)).Count -ne 1) { throw "详情延时标记不唯一：$marker" }
}
[void]$sb.AppendLine($delayCopy.Replace('class SubscriptionSnippet', 'class DelaySnippet').Replace('Task.Run(async () =>','DetailGate.Start(async () =>').Replace('await Task.Delay(500);','await DetailGate.Delay(500);'))

$shop = [IO.File]::ReadAllText((Join-Path $ModRoot 'BM\UI\ShopAnnouncer.cs'))
$attack = [IO.File]::ReadAllText((Join-Path $ModRoot 'BM\Battle\AttackAlertMonitor.cs'))
$sm = Mask-CSharp $shop
$am = Mask-CSharp $attack
[void]$sb.AppendLine('internal static partial class ShopTests {')
foreach ($sig in 'static void TryStart()', 'public static void Stop()', 'static void StopListening()', 'static void ScheduleOpenAnnounce()') {
    [void]$sb.AppendLine((Get-MethodText $sm $shop $sig))
}
[void]$sb.AppendLine('}')
[void]$sb.AppendLine('internal static partial class AttackTests {')
[void]$sb.AppendLine((Get-MethodText $am $attack 'static void UnsubscribeUnitInBattle()'))
[void]$sb.AppendLine((Get-MethodText $am $attack 'static void SubscribeUnitInBattle(UObject context)'))
# 保留到实际调用全场枚举的分支为止。设备替身只计数，不遍历游戏对象。
$scan = Get-MethodText $am $attack 'static void RefreshUnitSubs()'
$end = $scan.IndexOf('var alive = new HashSet<long>();', [StringComparison]::Ordinal)
if ($end -lt 0 -or $scan.IndexOf('WorldEntityScanner.GetEnemyActors()') -lt 0) { throw '战斗扫描边界改变' }
[void]$sb.AppendLine($scan.Substring(0, $end) + '}')
[void]$sb.AppendLine('}')
[IO.File]::WriteAllText($Output, $sb.ToString(), (New-Object System.Text.UTF8Encoding($false)))
