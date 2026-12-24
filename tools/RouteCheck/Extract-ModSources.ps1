param(
    [string]$RepoRoot = ""
)

# 从正式模组源码中按“类名 + 方法名 + 方法签名”提取路线解析/匹配所需的最小真实源码，
# 生成 generated\ModSources.g.cs 供 RouteCheck 编译。绝不修改正式源码。
# 任何定位失败都会以中文报错并返回非零，阻止构建继续。

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($RepoRoot)) {
    $RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
}
$RepoRoot = (Resolve-Path $RepoRoot).Path

$rfPath = Join-Path $RepoRoot 'csharp\WkAccess\BM\Navigation\RouteFollower.cs'
$matchingPath = Join-Path $RepoRoot 'csharp\WkAccess\BM\Navigation\RouteFollower.Matching.cs'
$adPath = Join-Path $RepoRoot 'csharp\WkAccess\BM\Navigation\AreasData.cs'
$readerPath = Join-Path $RepoRoot 'csharp\WkAccess\BM\Navigation\BundledPathReader.cs'
$rfLabel = 'csharp\WkAccess\BM\Navigation\RouteFollower.cs'
$matchingLabel = 'csharp\WkAccess\BM\Navigation\RouteFollower.Matching.cs'
$adLabel = 'csharp\WkAccess\BM\Navigation\AreasData.cs'
$readerLabel = 'csharp\WkAccess\BM\Navigation\BundledPathReader.cs'

$outDir = Join-Path $PSScriptRoot 'generated'
$outFile = Join-Path $outDir 'ModSources.g.cs'
$manifestFile = Join-Path $outDir 'extraction-manifest.txt'

# 先移除上一次的生成文件：本次提取或入口校验一旦失败，不能留下旧文件给后续编译/运行误用。
foreach ($stale in @($outFile, $manifestFile)) {
    if (Test-Path -LiteralPath $stale -PathType Leaf) {
        Remove-Item -LiteralPath $stale -Force
    }
}

function Fail([string]$Message) {
    [Console]::Error.WriteLine("源码提取失败：$Message")
    exit 1
}

if (-not (Test-Path -LiteralPath $rfPath -PathType Leaf)) {
    Fail "找不到正式源码 $rfLabel（$rfPath）"
}
if (-not (Test-Path -LiteralPath $matchingPath -PathType Leaf)) {
    Fail "找不到正式源码 $matchingLabel（$matchingPath）"
}
if (-not (Test-Path -LiteralPath $adPath -PathType Leaf)) {
    Fail "找不到正式源码 $adLabel（$adPath）"
}
if (-not (Test-Path -LiteralPath $readerPath -PathType Leaf)) {
    Fail "找不到正式源码 $readerLabel（$readerPath）"
}

$utf8 = New-Object System.Text.UTF8Encoding($false)
$rf = [System.IO.File]::ReadAllText($rfPath, [System.Text.Encoding]::UTF8)
$matching = [System.IO.File]::ReadAllText($matchingPath, [System.Text.Encoding]::UTF8)
$ad = [System.IO.File]::ReadAllText($adPath, [System.Text.Encoding]::UTF8)
$reader = [System.IO.File]::ReadAllText($readerPath, [System.Text.Encoding]::UTF8)
$regexOptions = [System.Text.RegularExpressions.RegexOptions]::Multiline
$routeSources = @(
    [pscustomobject]@{ Text = $rf; Label = $rfLabel; Path = $rfPath },
    [pscustomobject]@{ Text = $matching; Label = $matchingLabel; Path = $matchingPath }
)

function Find-Signature([string]$Text, [string]$Pattern, [string]$Label, [string]$FileLabel) {
    $m = [regex]::Match($Text, $Pattern, $regexOptions)
    if (-not $m.Success) {
        Fail "在 $FileLabel 中按类名/方法名/签名找不到 $Label。期望匹配的正则：$Pattern"
    }
    return $m
}

# 从开括号开始做括号配对，跳过注释、普通/逐字/插值字符串和字符字面量。
function Get-BlockEnd([string]$Text, [int]$OpenIndex, [string]$Label) {
    $depth = 0
    $i = $OpenIndex
    $len = $Text.Length
    while ($i -lt $len) {
        $c = $Text[$i]
        $n = [char]0
        if ($i + 1 -lt $len) { $n = $Text[$i + 1] }

        if ($c -eq '/' -and $n -eq '/') {
            $i += 2
            while ($i -lt $len -and $Text[$i] -ne "`n") { $i++ }
            continue
        }
        if ($c -eq '/' -and $n -eq '*') {
            $i += 2
            while ($i + 1 -lt $len -and -not ($Text[$i] -eq '*' -and $Text[$i + 1] -eq '/')) { $i++ }
            $i += 2
            continue
        }
        if ($c -eq '"') {
            $verbatim = ($i -gt 0 -and $Text[$i - 1] -eq '@')
            $i++
            if ($verbatim) {
                while ($i -lt $len) {
                    if ($Text[$i] -eq '"') {
                        if ($i + 1 -lt $len -and $Text[$i + 1] -eq '"') { $i += 2; continue }
                        $i++
                        break
                    }
                    $i++
                }
            }
            else {
                while ($i -lt $len) {
                    if ($Text[$i] -eq '\') { $i += 2; continue }
                    if ($Text[$i] -eq '"') { $i++; break }
                    $i++
                }
            }
            continue
        }
        if ($c -eq "'") {
            $i++
            while ($i -lt $len) {
                if ($Text[$i] -eq '\') { $i += 2; continue }
                if ($Text[$i] -eq "'") { $i++; break }
                $i++
            }
            continue
        }
        if ($c -eq '{') { $depth++ }
        elseif ($c -eq '}') {
            $depth--
            if ($depth -eq 0) { return $i }
        }
        $i++
    }
    Fail "$Label 的大括号没有配对（源码可能被截断或格式超出提取器支持范围）"
}

# 把注释、字符串、字符字面量替换为空格（保留换行），只留下可匹配的真实代码。
# 这样注释里写 ParsePathFile(BundledPathFile) 或日志字符串里出现同名文字都不会被误判。
function Remove-CommentsAndStrings([string]$Text) {
    $sb = New-Object System.Text.StringBuilder
    $i = 0
    $len = $Text.Length
    function Add-Spaces([int]$Count) {
        for ($k = 0; $k -lt $Count; $k++) { [void]$sb.Append(' ') }
    }
    while ($i -lt $len) {
        $c = $Text[$i]
        $n = [char]0
        if ($i + 1 -lt $len) { $n = $Text[$i + 1] }
        if ($c -eq '/' -and $n -eq '/') {
            while ($i -lt $len -and $Text[$i] -ne "`n") {
                [void]$sb.Append(' ')
                $i++
            }
            if ($i -lt $len -and $Text[$i] -eq "`n") { [void]$sb.Append("`n"); $i++ }
            continue
        }
        if ($c -eq '/' -and $n -eq '*') {
            [void]$sb.Append(' ').Append(' ')
            $i += 2
            while ($i + 1 -lt $len -and -not ($Text[$i] -eq '*' -and $Text[$i + 1] -eq '/')) {
                if ($Text[$i] -eq "`n") { [void]$sb.Append("`n") } else { [void]$sb.Append(' ') }
                $i++
            }
            if ($i + 1 -lt $len) { [void]$sb.Append(' ').Append(' '); $i += 2 }
            else { $i = $len }
            continue
        }
        if ($c -eq '"') {
            $verbatim = ($i -gt 0 -and $Text[$i - 1] -eq '@')
            [void]$sb.Append(' ')
            $i++
            if ($verbatim) {
                while ($i -lt $len) {
                    if ($Text[$i] -eq '"') {
                        if ($i + 1 -lt $len -and $Text[$i + 1] -eq '"') {
                            [void]$sb.Append(' ').Append(' ')
                            $i += 2
                            continue
                        }
                        [void]$sb.Append(' ')
                        $i++
                        break
                    }
                    if ($Text[$i] -eq "`n") { [void]$sb.Append("`n") } else { [void]$sb.Append(' ') }
                    $i++
                }
            }
            else {
                while ($i -lt $len) {
                    if ($Text[$i] -eq '\') {
                        [void]$sb.Append(' ')
                        if ($i + 1 -lt $len) {
                            if ($Text[$i + 1] -eq "`n") { [void]$sb.Append("`n") } else { [void]$sb.Append(' ') }
                            $i += 2
                        }
                        else { $i++ }
                        continue
                    }
                    if ($Text[$i] -eq "`n") { [void]$sb.Append("`n") } else { [void]$sb.Append(' ') }
                    if ($Text[$i] -eq '"') { $i++; break }
                    $i++
                }
            }
            continue
        }
        if ($c -eq "'") {
            [void]$sb.Append(' ')
            $i++
            while ($i -lt $len) {
                if ($Text[$i] -eq '\') {
                    [void]$sb.Append(' ')
                    if ($i + 1 -lt $len) {
                        if ($Text[$i + 1] -eq "`n") { [void]$sb.Append("`n") } else { [void]$sb.Append(' ') }
                        $i += 2
                    }
                    else { $i++ }
                    continue
                }
                [void]$sb.Append(' ')
                if ($Text[$i] -eq "'") { $i++; break }
                $i++
            }
            continue
        }
        [void]$sb.Append($c)
        $i++
    }
    return $sb.ToString()
}

function Extract-BodyBlock([string]$Text, [string]$Pattern, [string]$Label, [string]$FileLabel) {
    $m = Find-Signature $Text $Pattern $Label $FileLabel
    $brace = $Text.IndexOf('{', $m.Index + $m.Length)
    if ($brace -lt 0) { Fail "在 $FileLabel 中提取 $Label 时找不到方法/类体的左花括号" }
    $semi = $Text.IndexOf(';', $m.Index + $m.Length)
    if ($semi -ge 0 -and $semi -lt $brace) { Fail "在 $FileLabel 中提取 $Label 时签名后先出现了分号，不是预期的块体" }
    $end = Get-BlockEnd $Text $brace $Label
    return $Text.Substring($m.Index, $end - $m.Index + 1)
}

function Extract-ExpressionBody([string]$Text, [string]$Pattern, [string]$Label, [string]$FileLabel) {
    $m = Find-Signature $Text $Pattern $Label $FileLabel
    $semi = $Text.IndexOf(';', $m.Index + $m.Length)
    if ($semi -lt 0) { Fail "在 $FileLabel 中提取表达式体成员 $Label 时找不到结尾分号" }
    return $Text.Substring($m.Index, $semi - $m.Index + 1)
}

function Extract-Line([string]$Text, [string]$Pattern, [string]$Label, [string]$FileLabel) {
    $m = Find-Signature $Text $Pattern $Label $FileLabel
    return $m.Value.Trim()
}

function Find-RouteMember([string]$Pattern, [string]$Label) {
    $hits = @()
    foreach ($src in $routeSources) {
        $matches = [regex]::Matches($src.Code, $Pattern, $regexOptions)
        foreach ($m in $matches) {
            $hits += [pscustomobject]@{ Match = $m; Source = $src }
        }
    }
    if ($hits.Count -eq 0) {
        Fail "在 RouteFollower 主文件及职责文件中按类名/方法名/签名找不到 $Label。期望匹配的正则：$Pattern"
    }
    if ($hits.Count -gt 1) {
        $labels = ($hits | ForEach-Object { $_.Source.Label }) -join '、'
        Fail "RouteFollower 成员 $Label 重复定义：$labels。每个成员只能有一个真实实现。"
    }
    return $hits[0]
}

function Extract-RouteBodyBlock([string]$Pattern, [string]$Label) {
    $hit = Find-RouteMember $Pattern $Label
    $text = $hit.Source.Text
    $m = $hit.Match
    $brace = $hit.Source.Code.IndexOf('{', $m.Index + $m.Length)
    if ($brace -lt 0) { Fail "在 $($hit.Source.Label) 中提取 $Label 时找不到方法/类体的左花括号" }
    $semi = $hit.Source.Code.IndexOf(';', $m.Index + $m.Length)
    if ($semi -ge 0 -and $semi -lt $brace) { Fail "在 $($hit.Source.Label) 中提取 $Label 时签名后先出现了分号，不是预期的块体" }
    $end = Get-BlockEnd $text $brace $Label
    return $text.Substring($m.Index, $end - $m.Index + 1)
}

function Extract-RouteExpressionBody([string]$Pattern, [string]$Label) {
    $hit = Find-RouteMember $Pattern $Label
    $text = $hit.Source.Text
    $m = $hit.Match
    $semi = $hit.Source.Code.IndexOf(';', $m.Index + $m.Length)
    if ($semi -lt 0) { Fail "在 $($hit.Source.Label) 中提取表达式体成员 $Label 时找不到结尾分号" }
    return $text.Substring($m.Index, $semi - $m.Index + 1)
}

function Extract-RouteLine([string]$Pattern, [string]$Label) {
    $hit = Find-RouteMember $Pattern $Label
    return $hit.Match.Value.Trim()
}

# ── 定位类与成员（按名字和签名，不依赖行号）───────────────────────────
$routeClassPattern = '(?m)^[ \t]*internal\s+static\s+partial\s+class\s+RouteFollower\b'
$areasClassPattern = '(?m)^[ \t]*public\s+static\s+class\s+AreasData\b'
$cachedClassPattern = '(?m)^[ \t]*internal\s+class\s+CachedPath\b'
$jsonClassPattern = '(?m)^[ \t]*internal\s+class\s+JsonParser\b'

foreach ($src in $routeSources) {
    # 等长遮掉注释和字面量，用有效代码定位，再按相同下标取原方法体。
    $src | Add-Member -MemberType NoteProperty -Name Code -Value (Remove-CommentsAndStrings $src.Text)
    if ($src.Code.Length -ne $src.Text.Length) { Fail "$($src.Label) 的源码定位下标不可靠。" }
    if (-not [regex]::IsMatch($src.Code, $routeClassPattern)) {
        Fail "$($src.Label) 中找不到 partial RouteFollower 声明。"
    }
}
$areasClass = Extract-BodyBlock $ad $areasClassPattern '类 AreasData' $adLabel
$cachedClass = Extract-RouteBodyBlock $cachedClassPattern '嵌套类 RouteFollower.CachedPath'
$jsonClass = Extract-BodyBlock $ad $jsonClassPattern '嵌套类 AreasData.JsonParser' $adLabel

$bundledField = Extract-RouteLine '(?m)^[ \t]*static\s+readonly\s+List<CachedPath>\s+_bundledPaths\s*=\s*new(?:\s+List<CachedPath>)?\s*\(\s*\)\s*;' '字段 RouteFollower._bundledPaths'
$bundledLoadedField = Extract-RouteLine '(?m)^[ \t]*static\s+bool\s+_bundledLoaded\s*;' '字段 RouteFollower._bundledLoaded'
$constMatchCm = Extract-RouteLine '(?m)^[ \t]*const\s+float\s+CacheMatchCm\s*=\s*[^;]+;' '常量 RouteFollower.CacheMatchCm'
$constMatchZCm = Extract-RouteLine '(?m)^[ \t]*const\s+float\s+CacheMatchZCm\s*=\s*[^;]+;' '常量 RouteFollower.CacheMatchZCm'
$constGateRatio = Extract-RouteLine '(?m)^[ \t]*const\s+float\s+CacheGateRatio\s*=\s*[^;]+;' '常量 RouteFollower.CacheGateRatio'
$constMinGateCm = Extract-RouteLine '(?m)^[ \t]*const\s+float\s+CacheMinGateCm\s*=\s*[^;]+;' '常量 RouteFollower.CacheMinGateCm'

$parsePathFile = Extract-RouteBodyBlock '(?m)^[ \t]*static\s+List<CachedPath>\s+ParsePathFile\s*\(\s*string\s+filePath\s*\)' '方法 RouteFollower.ParsePathFile(string filePath)'
$tryCacheRoute = Extract-RouteBodyBlock '(?m)^[ \t]*static\s+bool\s+TryCacheRoute\s*\(\s*FVector\s+origin\s*,\s*FVector\s+goal\s*,\s*out\s+List<FVector>\s+path\s*\)' '方法 RouteFollower.TryCacheRoute(FVector origin, FVector goal, out List<FVector> path)'

# 在不改变 TryCacheRoute 选择逻辑的前提下，记录它最终选中的 CachedPath 与方向，
# 供检查器核对“真实选中的是不是预期路线”。只在 path 赋值前插入两行观察赋值。
$matchMarkerPattern = '\bpath\s*=\s*new\s+List<FVector>\s*\(\s*best\.Points\s*\)\s*;'
$matchMarkers = [regex]::Matches((Remove-CommentsAndStrings $tryCacheRoute), $matchMarkerPattern)
if ($matchMarkers.Count -ne 1) {
    Fail "TryCacheRoute() 中找不到唯一的 'path = new List<FVector>(best.Points);' 选择结果赋值，无法加装路线身份观察字段。请开发者更新 RouteCheck。"
}
$markerIndex = $matchMarkers[0].Index
$observation = "TestLastMatchedRoute = best; TestLastMatchedReversed = bestReverse;`r`n        "
$tryCacheRoute = $tryCacheRoute.Substring(0, $markerIndex) + $observation + $tryCacheRoute.Substring($markerIndex)
$endpointHit2 = Extract-RouteExpressionBody '(?m)^[ \t]*static\s+bool\s+EndpointHit\s*\(\s*FVector\s+a\s*,\s*FVector\s+b\s*\)\s*=>' '方法 RouteFollower.EndpointHit(FVector a, FVector b)'
$endpointHit3 = Extract-RouteExpressionBody '(?m)^[ \t]*static\s+bool\s+EndpointHit\s*\(\s*FVector\s+a\s*,\s*FVector\s+b\s*,\s*float\s+gateCm\s*\)\s*=>' '方法 RouteFollower.EndpointHit(FVector a, FVector b, float gateCm)'
$endpointGateCm = Extract-RouteBodyBlock '(?m)^[ \t]*static\s+float\s+EndpointGateCm\s*\(\s*float\s+lenCm\s*\)' '方法 RouteFollower.EndpointGateCm(float lenCm)'
$distanceCm = Extract-RouteBodyBlock '(?m)^[ \t]*static\s+float\s+DistanceCm\s*\(\s*FVector\s+a\s*,\s*FVector\s+b\s*\)' '方法 RouteFollower.DistanceCm(FVector a, FVector b)'
$num = Extract-RouteBodyBlock '(?m)^[ \t]*static\s+long\s+Num\s*\(\s*object\s+v\s*\)' '方法 RouteFollower.Num(object v)'

# 读取职责已移到 BundledPathReader.cs。原入口必须保留同名同签名，并且只做转发；
# 不能把旧解析实现复制回转发方法。新实现由 RouteCheck.csproj 直接链接参加编译。
$parsePathCode = Remove-CommentsAndStrings $parsePathFile
$forwardPattern = '(?s)^\s*static\s+List<CachedPath>\s+ParsePathFile\s*\(\s*string\s+filePath\s*\)\s*\{\s*return\s+BundledPathReader\.ParsePathFile\s*\(\s*filePath\s*\)\s*;\s*\}\s*$'
if (-not [regex]::IsMatch($parsePathCode, $forwardPattern)) {
    Fail "RouteFollower.ParsePathFile(string filePath) 必须保留带花括号的单行转发，只调用 BundledPathReader.ParsePathFile(filePath)。转发方法中出现业务规则或指到了其他实现，停止提取。"
}

$readerCode = Remove-CommentsAndStrings $reader
if (-not [regex]::IsMatch($readerCode, '(?m)^[ \t]*internal\s+static\s+partial\s+class\s+RouteFollower\b')) {
    Fail "$readerLabel 中找不到 partial RouteFollower 声明。"
}
if (-not [regex]::IsMatch($readerCode, '\bclass\s+BundledPathReader\b')) {
    Fail "$readerLabel 中找不到 BundledPathReader 读取类。"
}
if (-not [regex]::IsMatch($readerCode, '\bstatic\s+List<CachedPath>\s+ParsePathFile\s*\(\s*string\s+filePath\s*\)')) {
    Fail "$readerLabel 中找不到读取方法 BundledPathReader.ParsePathFile(string filePath)。"
}
if ((-not [regex]::IsMatch($readerCode, '\bFile\s*\.\s*ReadAllText\s*\(')) -or
    (-not [regex]::IsMatch($readerCode, '\bnew\s+AreasData\s*\.\s*JsonParser\s*\('))) {
    Fail "$readerLabel 中找不到真实文件读取和 AreasData.JsonParser 调用，停止提取。"
}

# 加载入口：提取真实方法体，去掉注释/字符串后确认
#   ① 仍在调用 ParsePathFile(BundledPathFile)；
#   ② 解析结果仍紧接着通过 AddRange 加入 _bundledPaths（中间不能插入 Clear/重新赋值/改加其他集合）；
#   ③ 方法体会参与编译并由工具真实调用，而不是由工具自行填充集合。
# 入口无法可靠识别时停止检查，提示更新工具；不继续使用旧生成文件。
$loadMethod = Extract-RouteBodyBlock '(?m)^[ \t]*public\s+static\s+void\s+LoadBundledPaths\s*\(\s*\)' '方法 RouteFollower.LoadBundledPaths()'
$loadCode = Remove-CommentsAndStrings $loadMethod
$callPattern = '\bParsePathFile\s*\(\s*BundledPathFile\s*\)'
if (-not [regex]::IsMatch($loadCode, $callPattern)) {
    Fail "LoadBundledPaths() 的方法体中找不到未处于注释/字符串中的真实调用 ParsePathFile(BundledPathFile)。加载入口可能已改动，请开发者更新 RouteCheck 的提取与校验逻辑。"
}
$directAddPattern = '_bundledPaths\s*\.\s*AddRange\s*\(\s*ParsePathFile\s*\(\s*BundledPathFile\s*\)\s*\)\s*;'
$contiguousPattern = '\b(?:var|List<CachedPath>)\s+([A-Za-z_][A-Za-z0-9_]*)\s*=\s*ParsePathFile\s*\(\s*BundledPathFile\s*\)\s*;\s*_bundledPaths\s*\.\s*AddRange\s*\(\s*([A-Za-z_][A-Za-z0-9_]*)\s*\)\s*;'
$loadVerified = $false
if ([regex]::IsMatch($loadCode, $directAddPattern)) {
    $loadVerified = $true
}
else {
    $contiguousMatch = [regex]::Match($loadCode, $contiguousPattern)
    if (-not $contiguousMatch.Success -or $contiguousMatch.Groups[1].Value -ne $contiguousMatch.Groups[2].Value) {
        Fail "LoadBundledPaths() 中 ParsePathFile(BundledPathFile) 与把结果加入 _bundledPaths 的 AddRange 之间出现了无法确认的语句、重新赋值或其他集合，或加入目标不是 _bundledPaths。加载入口可能已改动，停止提取并请开发者更新 RouteCheck。"
    }
    $loadVerified = $true
}
if (-not $loadVerified) {
    Fail "LoadBundledPaths() 的加载入口校验未通过，请开发者更新 RouteCheck。"
}

# ── 生成代码 ─────────────────────────────────────────────────────────
$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('// <auto-generated>')
[void]$sb.AppendLine('// 由 tools\RouteCheck\Extract-ModSources.ps1 在构建前从正式模组源码提取生成，请勿手工编辑。')
[void]$sb.AppendLine('// 来源：csharp\WkAccess\BM\Navigation\RouteFollower.cs、RouteFollower.Matching.cs、AreasData.cs、BundledPathReader.cs')
[void]$sb.AppendLine('// </auto-generated>')
[void]$sb.AppendLine('#pragma warning disable')
[void]$sb.AppendLine('using System;')
[void]$sb.AppendLine('using System.Collections.Generic;')
[void]$sb.AppendLine('using System.IO;')
[void]$sb.AppendLine('')
[void]$sb.AppendLine('namespace WkAccess.BM.Navigation')
[void]$sb.AppendLine('{')
[void]$sb.AppendLine('    public static class AreasData')
[void]$sb.AppendLine('    {')
[void]$sb.AppendLine('        // 提取自正式源码 AreasData.JsonParser（嵌套类，按类名定位）。')
[void]$sb.AppendLine($jsonClass)
[void]$sb.AppendLine('    }')
[void]$sb.AppendLine('')
[void]$sb.AppendLine('    internal static partial class RouteFollower')
[void]$sb.AppendLine('    {')
[void]$sb.AppendLine('        // 提取自正式源码 RouteFollower.CachedPath（嵌套类，按类名定位）。')
[void]$sb.AppendLine($cachedClass)
[void]$sb.AppendLine('')
[void]$sb.AppendLine('        // 提取自正式源码 RouteFollower 的字段与常量（按名字定位）。')
[void]$sb.AppendLine($bundledField)
[void]$sb.AppendLine($bundledLoadedField)
[void]$sb.AppendLine($constMatchCm)
[void]$sb.AppendLine($constMatchZCm)
[void]$sb.AppendLine($constGateRatio)
[void]$sb.AppendLine($constMinGateCm)
[void]$sb.AppendLine('')
[void]$sb.AppendLine('        // 离线检查替身：可配置的路线文件位置、日志/窄桥空实现，以及路线身份观察字段。')
[void]$sb.AppendLine('        public static string TestBundledPathFile = "";')
[void]$sb.AppendLine('        public static string TestBundledNarrowFile = "";')
[void]$sb.AppendLine('        public static CachedPath? TestLastMatchedRoute;')
[void]$sb.AppendLine('        public static bool TestLastMatchedReversed;')
[void]$sb.AppendLine('        static string BundledPathFile => TestBundledPathFile;')
[void]$sb.AppendLine('        static string BundledNarrowFile => TestBundledNarrowFile;')
[void]$sb.AppendLine('        static List<(string map, string label, bool silent, float goalAboveZ, List<FVector> pts)> ParseNarrowFile(string filePath)')
[void]$sb.AppendLine('        {')
[void]$sb.AppendLine('            TestObservations.NarrowParseCount++;')
[void]$sb.AppendLine('            TestObservations.Sequence.Add("narrow-parse");')
[void]$sb.AppendLine('            TestObservations.NarrowSawRouteCount = _bundledPaths.Count;')
[void]$sb.AppendLine('            if (TestObservations.NarrowThrow) throw new IOException("RouteCheck narrow test failure");')
[void]$sb.AppendLine('            return new();')
[void]$sb.AppendLine('        }')
[void]$sb.AppendLine('')
[void]$sb.AppendLine('        // 以下成员逐字提取自 RouteFollower.cs / RouteFollower.Matching.cs（按名称与完整签名定位，重复定义即失败）；')
[void]$sb.AppendLine('        // ParsePathFile 为单行转发，实际读取实现由 RouteCheck.csproj 链接 BundledPathReader.cs。')
[void]$sb.AppendLine($parsePathFile)
[void]$sb.AppendLine('')
[void]$sb.AppendLine($tryCacheRoute)
[void]$sb.AppendLine('')
[void]$sb.AppendLine($endpointHit2)
[void]$sb.AppendLine('')
[void]$sb.AppendLine($endpointHit3)
[void]$sb.AppendLine('')
[void]$sb.AppendLine($endpointGateCm)
[void]$sb.AppendLine('')
[void]$sb.AppendLine($distanceCm)
[void]$sb.AppendLine('')
[void]$sb.AppendLine($num)
[void]$sb.AppendLine('')
[void]$sb.AppendLine('        // 提取自正式源码的加载入口，工具会真实调用它来填充 _bundledPaths。')
[void]$sb.AppendLine($loadMethod)
[void]$sb.AppendLine('    }')
[void]$sb.AppendLine('')
[void]$sb.AppendLine('    internal static class TestObservations')
[void]$sb.AppendLine('    {')
[void]$sb.AppendLine('        public static readonly List<string> Logs = new();')
[void]$sb.AppendLine('        public static readonly List<string> Sequence = new();')
[void]$sb.AppendLine('        public static int NarrowParseCount;')
[void]$sb.AppendLine('        public static int NarrowSetLinesCount;')
[void]$sb.AppendLine('        public static int NarrowSawRouteCount;')
[void]$sb.AppendLine('        public static bool NarrowThrow;')
[void]$sb.AppendLine('')
[void]$sb.AppendLine('        public static void Reset()')
[void]$sb.AppendLine('        {')
[void]$sb.AppendLine('            Logs.Clear();')
[void]$sb.AppendLine('            Sequence.Clear();')
[void]$sb.AppendLine('            NarrowParseCount = 0;')
[void]$sb.AppendLine('            NarrowSetLinesCount = 0;')
[void]$sb.AppendLine('            NarrowSawRouteCount = 0;')
[void]$sb.AppendLine('            NarrowThrow = false;')
[void]$sb.AppendLine('        }')
[void]$sb.AppendLine('    }')
[void]$sb.AppendLine('')
[void]$sb.AppendLine('    internal static class A11yLog')
[void]$sb.AppendLine('    {')
[void]$sb.AppendLine('        public static void Info(string message) { TestObservations.Logs.Add(message); }')
[void]$sb.AppendLine('        public static void Warning(string message) { TestObservations.Logs.Add(message); }')
[void]$sb.AppendLine('    }')
[void]$sb.AppendLine('')
[void]$sb.AppendLine('    internal static class NarrowCenterline')
[void]$sb.AppendLine('    {')
[void]$sb.AppendLine('        public static void SetLines(List<(string map, string label, bool silent, float goalAboveZ, List<FVector> pts)>? lines)')
[void]$sb.AppendLine('        {')
[void]$sb.AppendLine('            TestObservations.NarrowSetLinesCount++;')
[void]$sb.AppendLine('            TestObservations.Sequence.Add("narrow-set-lines");')
[void]$sb.AppendLine('        }')
[void]$sb.AppendLine('    }')
[void]$sb.AppendLine('}')
[void]$sb.AppendLine('#pragma warning restore')

if (-not (Test-Path -LiteralPath $outDir -PathType Container)) {
    New-Item -ItemType Directory -Path $outDir | Out-Null
}
[System.IO.File]::WriteAllText($outFile, $sb.ToString(), $utf8)

# 记录来源文件哈希与提取清单，便于报告核对。当前离线环境可能没有
# Get-FileHash cmdlet，直接使用 .NET SHA256，和其他检查工具保持一致。
$sha256 = [System.Security.Cryptography.SHA256]::Create()
try {
    $rfHash = ([BitConverter]::ToString($sha256.ComputeHash([System.IO.File]::ReadAllBytes($rfPath)))).Replace('-', '')
    $matchingHash = ([BitConverter]::ToString($sha256.ComputeHash([System.IO.File]::ReadAllBytes($matchingPath)))).Replace('-', '')
    $adHash = ([BitConverter]::ToString($sha256.ComputeHash([System.IO.File]::ReadAllBytes($adPath)))).Replace('-', '')
    $readerHash = ([BitConverter]::ToString($sha256.ComputeHash([System.IO.File]::ReadAllBytes($readerPath)))).Replace('-', '')
}
finally {
    $sha256.Dispose()
}
$manifest = New-Object System.Text.StringBuilder
[void]$manifest.AppendLine('RouteCheck 源码提取清单')
[void]$manifest.AppendLine('生成时间：' + (Get-Date).ToString('yyyy-MM-dd HH:mm:ss'))
[void]$manifest.AppendLine('来源：' + $rfLabel + ' SHA256=' + $rfHash)
[void]$manifest.AppendLine('来源：' + $matchingLabel + ' SHA256=' + $matchingHash)
[void]$manifest.AppendLine('来源：' + $adLabel + ' SHA256=' + $adHash)
[void]$manifest.AppendLine('来源（链接编译，不复制实现）：' + $readerLabel + ' SHA256=' + $readerHash)
[void]$manifest.AppendLine('提取成员：')
[void]$manifest.AppendLine('  类 RouteFollower（RouteFollower.cs 与 RouteFollower.Matching.cs 均为 partial；仅签名存在性校验，不整体编译）')
[void]$manifest.AppendLine('  类 RouteFollower.CachedPath')
[void]$manifest.AppendLine('  字段 RouteFollower._bundledPaths')
[void]$manifest.AppendLine('  字段 RouteFollower._bundledLoaded')
[void]$manifest.AppendLine('  常量 RouteFollower.CacheMatchCm')
[void]$manifest.AppendLine('  常量 RouteFollower.CacheMatchZCm')
[void]$manifest.AppendLine('  常量 RouteFollower.CacheGateRatio')
[void]$manifest.AppendLine('  常量 RouteFollower.CacheMinGateCm')
[void]$manifest.AppendLine('  方法 RouteFollower.ParsePathFile(string filePath)（保留同名同签名，单行转发到 BundledPathReader.ParsePathFile）')
[void]$manifest.AppendLine('  方法 RouteFollower.TryCacheRoute(FVector origin, FVector goal, out List<FVector> path)')
[void]$manifest.AppendLine('  方法 RouteFollower.EndpointHit(FVector a, FVector b)')
[void]$manifest.AppendLine('  方法 RouteFollower.EndpointHit(FVector a, FVector b, float gateCm)')
[void]$manifest.AppendLine('  方法 RouteFollower.EndpointGateCm(float lenCm)')
[void]$manifest.AppendLine('  方法 RouteFollower.DistanceCm(FVector a, FVector b)')
[void]$manifest.AppendLine('  方法 RouteFollower.Num(object v)')
[void]$manifest.AppendLine('  方法 RouteFollower.LoadBundledPaths()（提取并编译真实方法体：ParsePathFile(BundledPathFile) 的结果紧接着 AddRange 到 _bundledPaths；工具真实调用它）')
[void]$manifest.AppendLine('  TryCacheRoute 选择结果观察：在 path 赋值前记录 TestLastMatchedRoute / TestLastMatchedReversed（不改选择逻辑）')
[void]$manifest.AppendLine('  类 AreasData.JsonParser')
[void]$manifest.AppendLine('  类 RouteFollower.BundledPathReader（从 BundledPathReader.cs 链接编译，实际读取实现，非复制代码）')
[void]$manifest.AppendLine('校验结果：通过')
[System.IO.File]::WriteAllText($manifestFile, $manifest.ToString(), $utf8)

Write-Host "RouteCheck 源码提取成功：RouteFollower.ParsePathFile（转发）→ BundledPathReader.ParsePathFile / TryCacheRoute / EndpointHit / EndpointGateCm / DistanceCm / Num，AreasData.JsonParser"
Write-Host "  已生成 $outFile"
