# 从当前源码根 ModMain.cs 提取本批（通用弹窗）与既有三批的真实接线原文，
# 生成到 obj 供测试程序集编译执行。不修改正式源码。
# 旧快照缺少通用弹窗标识时生成 Available_GeneralPopup=false 的空壳，供基线模式编译同一套测试代码。
# 定位前先把注释和字符串内容屏蔽为空格（保持长度与换行），避免注释、字符串里的同名标识误命中。
param(
    [Parameter(Mandatory = $true)][string]$ModRoot,
    [Parameter(Mandatory = $true)][string]$Output
)

$ErrorActionPreference = 'Stop'
$modPath = Join-Path $ModRoot 'ModMain.cs'
if (-not (Test-Path -LiteralPath $modPath)) {
    throw "找不到 ModMain.cs：$modPath"
}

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
    if ($sig -lt 0) { return $null }
    $open = $masked.IndexOf('{', $sig)
    if ($open -lt 0) { return $null }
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
    return $null
}

function Find-FieldLine([string]$masked, [string]$sourceText, [string]$pattern) {
    $m = [regex]::Match($masked, $pattern)
    if (-not $m.Success) { return @{ Found = $false; Text = '' } }
    return @{ Found = $true; Text = $sourceText.Substring($m.Index, $m.Length).Trim() }
}

function Get-WiringLines([string]$masked, [string]$sourceText, [int]$start, [int]$length, [string[]]$tokens) {
    $result = New-Object System.Collections.Generic.List[string]
    $end = $start + $length
    $pos = $start
    $prevIncluded = $false
    while ($pos -lt $end) {
        $nl = $masked.IndexOf("`n", $pos)
        $lineEnd = if ($nl -ge 0 -and $nl -lt $end) { $nl } else { $end }
        $maskedLine = $masked.Substring($pos, $lineEnd - $pos)
        $origLine = $sourceText.Substring($pos, $lineEnd - $pos).TrimEnd("`r")
        $trim = $maskedLine.Trim()
        $hit = $false
        foreach ($tok in $tokens) {
            if ($trim.Contains($tok)) { $hit = $true; break }
        }
        if (-not $hit -and $prevIncluded -and $trim.StartsWith('??=', [StringComparison]::Ordinal)) {
            $hit = $true
        }
        if ($hit) { $result.Add($origLine) }
        $prevIncluded = $hit
        $pos = $lineEnd + 1
    }
    return $result.ToArray()
}

$masked = Mask-CSharp $text
$initBounds = Find-MethodBounds $masked 'public void Init()'
$deinitBounds = Find-MethodBounds $masked 'public void DeInit()'
if ($null -eq $initBounds -or $null -eq $deinitBounds) {
    throw '找不到 ModMain.Init/DeInit 方法体'
}

$groups = @(
    @{
        Key = 'GeneralPopup'
        FieldPattern = '(?m)^[ \t]*static\s+Action<string>\?\s+_onPopupAnnounce\s*;[ \t]*\r?$'
        Tokens = @('_onPopupAnnounce', 'popupAnnounce', 'PopupSpeaker.OnPopupAnnounce')
        Fallback = 'static Action<string>? _onPopupAnnounce;'
    },
    @{
        Key = 'GuidePopbox'
        FieldPattern = '(?m)^[ \t]*static\s+Action<string>\?\s+_onGuidePopboxAnnounce\s*;[ \t]*\r?$'
        Tokens = @('_onGuidePopboxAnnounce', 'guidePopboxAnnounce', 'GuidePopboxSpeaker.OnAnnounce')
        Fallback = 'static Action<string>? _onGuidePopboxAnnounce;'
    },
    @{
        Key = 'Drop'
        FieldPattern = '(?m)^[ \t]*static\s+Action<string>\?\s+_onDropAnnounce\s*;[ \t]*\r?$'
        Tokens = @('_onDropAnnounce', 'dropAnnounce', 'PopupSpeaker.OnDropAnnounce')
        Fallback = 'static Action<string>? _onDropAnnounce;'
    },
    @{
        Key = 'Progress'
        FieldPattern = '(?m)^[ \t]*static\s+Action<string>\?\s+_onProgressAnnounce\s*;[ \t]*\r?$'
        Tokens = @('_onProgressAnnounce', 'progressAnnounce', 'PopupSpeaker.OnProgressAnnounce')
        Fallback = 'static Action<string>? _onProgressAnnounce;'
    }
)

$extracted = @{}
foreach ($g in $groups) {
    $field = Find-FieldLine $masked $text $g.FieldPattern
    $init = @(Get-WiringLines $masked $text $initBounds.Start $initBounds.Length $g.Tokens)
    $deinit = @(Get-WiringLines $masked $text $deinitBounds.Start $deinitBounds.Length $g.Tokens)
    $extracted[$g.Key] = @{
        Field = $field
        Init = $init
        DeInit = $deinit
        Available = ($field.Found -or ($init.Count -gt 0) -or ($deinit.Count -gt 0))
    }
}

$raw = New-Object System.Text.StringBuilder
foreach ($g in $groups) {
    $e = $extracted[$g.Key]
    [void]$raw.AppendLine("[" + $g.Key + " 字段]")
    if ($e.Field.Found) { [void]$raw.AppendLine($e.Field.Text) } else { [void]$raw.AppendLine('（无）') }
    [void]$raw.AppendLine("[" + $g.Key + " Init 接线]")
    if ($e.Init.Count -gt 0) { foreach ($line in $e.Init) { [void]$raw.AppendLine($line) } } else { [void]$raw.AppendLine('（无）') }
    [void]$raw.AppendLine("[" + $g.Key + " DeInit 退订]")
    if ($e.DeInit.Count -gt 0) { foreach ($line in $e.DeInit) { [void]$raw.AppendLine($line) } } else { [void]$raw.AppendLine('（无）') }
    [void]$raw.AppendLine("")
}
$rawBase64 = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($raw.ToString()))

$outDir = Split-Path -Parent $Output
if (-not [string]::IsNullOrWhiteSpace($outDir)) {
    New-Item -ItemType Directory -Path $outDir -Force | Out-Null
}

$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('// <auto-generated> 由 Generate-ModMainPopupSnippet.ps1 从 ModMain.cs 提取，仅供离线测试。')
[void]$sb.AppendLine('#nullable enable')
[void]$sb.AppendLine('using System;')
[void]$sb.AppendLine('using WkAccess.BM.UI;')
[void]$sb.AppendLine()
[void]$sb.AppendLine('namespace WkAccess.A11y.PopupProbe')
[void]$sb.AppendLine('{')
[void]$sb.AppendLine('    internal static class SpeechRouter')
[void]$sb.AppendLine('    {')
[void]$sb.AppendLine('        public static void Submit(global::WkAccess.A11y.SpeechSource source, string? text)')
[void]$sb.AppendLine('        {')
[void]$sb.AppendLine('            global::WkAccess.A11y.Sim.Record("popup-route", text: text ?? "", channel: "SpeechRouter", result: source.ToString());')
[void]$sb.AppendLine('            global::WkAccess.A11y.SpeechRouter.Submit(source, text);')
[void]$sb.AppendLine('        }')
[void]$sb.AppendLine('    }')
[void]$sb.AppendLine()
[void]$sb.AppendLine('    internal static class ModMainPopupSnippet')
[void]$sb.AppendLine('    {')
foreach ($g in $groups) {
    $a = if ($extracted[$g.Key].Available) { 'true' } else { 'false' }
    [void]$sb.AppendLine("        public const bool Available_$($g.Key) = $a;")
}
[void]$sb.AppendLine('        public const string ExtractedBase64 = "' + $rawBase64 + '";')
[void]$sb.AppendLine('        public static string ExtractedText() => System.Text.Encoding.UTF8.GetString(System.Convert.FromBase64String(ExtractedBase64));')
[void]$sb.AppendLine()
foreach ($g in $groups) {
    $e = $extracted[$g.Key]
    if ($e.Field.Found) { [void]$sb.AppendLine('        ' + $e.Field.Text) }
    else { [void]$sb.AppendLine('        ' + $g.Fallback) }
}
[void]$sb.AppendLine()
foreach ($g in $groups) {
    $e = $extracted[$g.Key]
    [void]$sb.AppendLine("        public static void Init$($g.Key)()")
    [void]$sb.AppendLine('        {')
    foreach ($line in $e.Init) { [void]$sb.AppendLine($line) }
    [void]$sb.AppendLine('        }')
    [void]$sb.AppendLine()
    [void]$sb.AppendLine("        public static void DeInit$($g.Key)()")
    [void]$sb.AppendLine('        {')
    foreach ($line in $e.DeInit) { [void]$sb.AppendLine($line) }
    [void]$sb.AppendLine('        }')
    [void]$sb.AppendLine()
}
[void]$sb.AppendLine('    }')
[void]$sb.AppendLine('}')

[IO.File]::WriteAllText($Output, $sb.ToString(), (New-Object System.Text.UTF8Encoding($false)))