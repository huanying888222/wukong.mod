# 从当前源码根 ModMain.cs 提取通关结算与共享空闲通知的真实接线原文，
# 生成到 obj 供测试程序集编译执行。不修改正式源码。
# 旧快照没有 SpeechSource.ChapterAward 时，提取到的仍是旧版直接 PassiveSpeech 原句，可由同一套测试编译执行。
param(
    [Parameter(Mandatory = $true)][string]$ModRoot,
    [Parameter(Mandatory = $true)][string]$Output
)

$ErrorActionPreference = 'Stop'
$modPath = Join-Path $ModRoot 'ModMain.cs'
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
                    $chars[$i] = [char]' '; $chars[$i + 1] = [char]' '; $i += 2; break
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
                        if ($i + 1 -lt $n -and $source[$i + 1] -eq '"') { $chars[$i] = [char]' '; $chars[$i + 1] = [char]' '; $i += 2; continue }
                        $chars[$i] = [char]' '; $i++; break
                    }
                }
                else {
                    if ($source[$i] -eq '\') { $chars[$i] = [char]' '; if ($i + 1 -lt $n) { $chars[$i + 1] = [char]' ' }; $i += 2; continue }
                    if ($source[$i] -eq '"') { $chars[$i] = [char]' '; $i++; break }
                }
                if ($source[$i] -ne "`n") { $chars[$i] = [char]' ' }
                $i++
            }
            continue
        }
        if ($source[$i] -eq "'") {
            $chars[$i] = [char]' '; $i++
            while ($i -lt $n) {
                if ($source[$i] -eq '\') { $chars[$i] = [char]' '; if ($i + 1 -lt $n) { $chars[$i + 1] = [char]' ' }; $i += 2; continue }
                if ($source[$i] -eq "'") { $chars[$i] = [char]' '; $i++; break }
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
            if ($depth -eq 0) { return @{ Start = ($open + 1); Length = ($i - $open - 1) } }
        }
    }
    return $null
}

function Find-FieldLine([string]$masked, [string]$sourceText, [string]$pattern) {
    $m = [regex]::Match($masked, $pattern)
    if (-not $m.Success) { return @{ Found = $false; Text = '' } }
    return @{ Found = $true; Text = $sourceText.Substring($m.Index, $m.Length).Trim() }
}

function Get-LinesByTokens([string]$masked, [string]$sourceText, [int]$start, [int]$length, [string[]]$tokens) {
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
        foreach ($tok in $tokens) { if ($trim.Contains($tok)) { $hit = $true; break } }
        if (-not $hit -and $prevIncluded -and $trim.StartsWith('??=', [StringComparison]::Ordinal)) { $hit = $true }
        if ($hit) { $result.Add($origLine) }
        $prevIncluded = $hit
        $pos = $lineEnd + 1
    }
    return $result.ToArray()
}

function Get-PassiveIdleInitBlock([string]$masked, [string]$sourceText, [int]$start, [int]$length) {
    $result = New-Object System.Collections.Generic.List[string]
    $end = $start + $length
    $pos = $start
    $inside = $false
    while ($pos -lt $end) {
        $nl = $masked.IndexOf("`n", $pos)
        $lineEnd = if ($nl -ge 0 -and $nl -lt $end) { $nl } else { $end }
        $maskedLine = $masked.Substring($pos, $lineEnd - $pos)
        $origLine = $sourceText.Substring($pos, $lineEnd - $pos).TrimEnd("`r")
        $trim = $maskedLine.Trim()
        if (-not $inside -and ($trim.Contains('_onPassiveIdle') -or $trim.Contains('var passiveIdle'))) {
            $inside = $true
        }
        if ($inside) {
            $result.Add($origLine)
            if ($trim.Contains('PassiveSpeech.OnIdle +=') -and $trim.EndsWith(';')) { break }
        }
        $pos = $lineEnd + 1
    }
    return $result.ToArray()
}

$masked = Mask-CSharp $text
$initBounds = Find-MethodBounds $masked 'public void Init()'
$deinitBounds = Find-MethodBounds $masked 'public void DeInit()'
if ($null -eq $initBounds -or $null -eq $deinitBounds) { throw '找不到 ModMain.Init/DeInit 方法体' }

$fields = @{
    ChapterAward = Find-FieldLine $masked $text '(?m)^[ \t]*static\s+Action<string>\?\s+_onChapterAwardAnnounce\s*;[ \t]*\r?$'
    ItemChanged = Find-FieldLine $masked $text '(?m)^[ \t]*static\s+Action<string>\?\s+_onChapterAwardItemChanged\s*;[ \t]*\r?$'
    PassiveIdle = Find-FieldLine $masked $text '(?m)^[ \t]*static\s+Action\?\s+_onPassiveIdle\s*;[ \t]*\r?$'
}

$entries = @{
    ChapterAward = @{
        Init = @(Get-LinesByTokens $masked $text $initBounds.Start $initBounds.Length @('_onChapterAwardAnnounce', 'ChapterAwardAnnouncer.OnAnnounce'))
        DeInit = @(Get-LinesByTokens $masked $text $deinitBounds.Start $deinitBounds.Length @('_onChapterAwardAnnounce', 'ChapterAwardAnnouncer.OnAnnounce'))
    }
    ItemChanged = @{
        Init = @(Get-LinesByTokens $masked $text $initBounds.Start $initBounds.Length @('_onChapterAwardItemChanged', 'ChapterAwardAnnouncer.OnItemChanged'))
        DeInit = @(Get-LinesByTokens $masked $text $deinitBounds.Start $deinitBounds.Length @('_onChapterAwardItemChanged', 'ChapterAwardAnnouncer.OnItemChanged'))
    }
    PassiveIdle = @{
        Init = @(Get-PassiveIdleInitBlock $masked $text $initBounds.Start $initBounds.Length)
        DeInit = @(Get-LinesByTokens $masked $text $deinitBounds.Start $deinitBounds.Length @('_onPassiveIdle', 'PassiveSpeech.OnIdle'))
    }
}

$available = $false
foreach ($line in $entries.ChapterAward.Init) { if ($line.Contains('SpeechSource.ChapterAward') -or $line.Contains('SpeechRouter.Submit') -or $line.Contains('??= (text) =>')) { $available = $true } }

$raw = New-Object System.Text.StringBuilder
foreach ($key in @('ChapterAward', 'ItemChanged', 'PassiveIdle')) {
    [void]$raw.AppendLine("[$key 字段]")
    if ($fields[$key].Found) { [void]$raw.AppendLine($fields[$key].Text) } else { [void]$raw.AppendLine('（无）') }
    [void]$raw.AppendLine("[$key Init 接线]")
    if ($entries[$key].Init.Count -gt 0) { foreach ($l in $entries[$key].Init) { [void]$raw.AppendLine($l) } } else { [void]$raw.AppendLine('（无）') }
    [void]$raw.AppendLine("[$key DeInit 退订]")
    if ($entries[$key].DeInit.Count -gt 0) { foreach ($l in $entries[$key].DeInit) { [void]$raw.AppendLine($l) } } else { [void]$raw.AppendLine('（无）') }
    [void]$raw.AppendLine('')
}
$rawB64 = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($raw.ToString()))

$outDir = Split-Path -Parent $Output
if (-not [string]::IsNullOrWhiteSpace($outDir)) { New-Item -ItemType Directory -Path $outDir -Force | Out-Null }

$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('// <auto-generated> 由 Generate-ModMainChapterSnippet.ps1 从 ModMain.cs 提取，仅供离线测试。')
[void]$sb.AppendLine('#nullable enable')
[void]$sb.AppendLine('using System;')
[void]$sb.AppendLine('using WkAccess.BM.UI;')
[void]$sb.AppendLine()
[void]$sb.AppendLine('namespace WkAccess.A11y.ChapterAwardProbe')
[void]$sb.AppendLine('{')
[void]$sb.AppendLine('    internal static class SpeechRouter')
[void]$sb.AppendLine('    {')
[void]$sb.AppendLine('        public static void Submit(global::WkAccess.A11y.SpeechSource source, string? text)')
[void]$sb.AppendLine('        {')
[void]$sb.AppendLine('            global::WkAccess.A11y.Sim.Record("chapter-route", text: text ?? "", channel: "SpeechRouter", result: source.ToString());')
[void]$sb.AppendLine('            global::WkAccess.A11y.SpeechRouter.Submit(source, text);')
[void]$sb.AppendLine('        }')
[void]$sb.AppendLine('    }')
[void]$sb.AppendLine()
[void]$sb.AppendLine('    internal static class ModMainChapterSnippet')
[void]$sb.AppendLine('    {')
[void]$sb.AppendLine("        public const bool Available_ChapterAward = $($available.ToString().ToLowerInvariant());")
[void]$sb.AppendLine('        public const string ExtractedBase64 = "' + $rawB64 + '";')
[void]$sb.AppendLine('        public static string ExtractedText() => System.Text.Encoding.UTF8.GetString(System.Convert.FromBase64String(ExtractedBase64));')
[void]$sb.AppendLine()
if ($fields.ChapterAward.Found) { [void]$sb.AppendLine('        ' + $fields.ChapterAward.Text) } else { [void]$sb.AppendLine('        static Action<string>? _onChapterAwardAnnounce;') }
if ($fields.ItemChanged.Found) { [void]$sb.AppendLine('        ' + $fields.ItemChanged.Text) } else { [void]$sb.AppendLine('        static Action<string>? _onChapterAwardItemChanged;') }
if ($fields.PassiveIdle.Found) { [void]$sb.AppendLine('        ' + $fields.PassiveIdle.Text) } else { [void]$sb.AppendLine('        static Action? _onPassiveIdle;') }
[void]$sb.AppendLine()
foreach ($key in @('ChapterAward', 'ItemChanged', 'PassiveIdle')) {
    [void]$sb.AppendLine("        public static void Init$key()")
    [void]$sb.AppendLine('        {')
    foreach ($line in $entries[$key].Init) { [void]$sb.AppendLine($line) }
    [void]$sb.AppendLine('        }')
    [void]$sb.AppendLine()
    [void]$sb.AppendLine("        public static void DeInit$key()")
    [void]$sb.AppendLine('        {')
    foreach ($line in $entries[$key].DeInit) { [void]$sb.AppendLine($line) }
    [void]$sb.AppendLine('        }')
    [void]$sb.AppendLine()
}
[void]$sb.AppendLine('    }')
[void]$sb.AppendLine('}')
[IO.File]::WriteAllText($Output, $sb.ToString(), (New-Object System.Text.UTF8Encoding($false)))