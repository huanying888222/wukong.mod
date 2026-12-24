# 从当前源码根 ModMain.cs 提取片尾演职表统一播报的真实接线原文，生成到 obj 供测试编译执行。
# 修前快照没有 EndCredits 事件/字段时生成 Available_EndCredits=false 的空壳。
param(
    [Parameter(Mandatory = $true)][string]$ModRoot,
    [Parameter(Mandatory = $true)][string]$Output
)

$ErrorActionPreference = 'Stop'
$modPath = Join-Path $ModRoot 'ModMain.cs'
if (-not (Test-Path -LiteralPath $modPath)) { throw "找不到 ModMain.cs：$modPath" }
$text = [IO.File]::ReadAllText($modPath)

function Mask-CSharp([string]$source) {
    $chars = $source.ToCharArray(); $n = $source.Length; $i = 0
    while ($i -lt $n) {
        if ($source[$i] -eq '/' -and $i + 1 -lt $n -and $source[$i + 1] -eq '/') {
            while ($i -lt $n -and $source[$i] -ne "`n") { $chars[$i] = [char]' '; $i++ }; continue
        }
        if ($source[$i] -eq '/' -and $i + 1 -lt $n -and $source[$i + 1] -eq '*') {
            $chars[$i] = [char]' '; $chars[$i + 1] = [char]' '; $i += 2
            while ($i -lt $n) {
                if ($source[$i] -eq '*' -and $i + 1 -lt $n -and $source[$i + 1] -eq '/') { $chars[$i] = [char]' '; $chars[$i + 1] = [char]' '; $i += 2; break }
                if ($source[$i] -ne "`n") { $chars[$i] = [char]' ' }; $i++
            }; continue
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
                } else {
                    if ($source[$i] -eq '\') { $chars[$i] = [char]' '; if ($i + 1 -lt $n) { $chars[$i + 1] = [char]' ' }; $i += 2; continue }
                    if ($source[$i] -eq '"') { $chars[$i] = [char]' '; $i++; break }
                }
                if ($source[$i] -ne "`n") { $chars[$i] = [char]' ' }; $i++
            }; continue
        }
        if ($source[$i] -eq "'") {
            $chars[$i] = [char]' '; $i++
            while ($i -lt $n) {
                if ($source[$i] -eq '\') { $chars[$i] = [char]' '; if ($i + 1 -lt $n) { $chars[$i + 1] = [char]' ' }; $i += 2; continue }
                if ($source[$i] -eq "'") { $chars[$i] = [char]' '; $i++; break }
                if ($source[$i] -ne "`n") { $chars[$i] = [char]' ' }; $i++
            }; continue
        }
        $i++
    }
    return (-join $chars)
}

function Find-MethodBounds([string]$masked, [string]$signature) {
    $sig = $masked.IndexOf($signature, [StringComparison]::Ordinal)
    if ($sig -lt 0) { return $null }
    $open = $masked.IndexOf('{', $sig); if ($open -lt 0) { return $null }
    $depth = 0
    for ($i = $open; $i -lt $masked.Length; $i++) {
        if ($masked[$i] -eq '{') { $depth++ }
        elseif ($masked[$i] -eq '}') { $depth--; if ($depth -eq 0) { return @{ Start = ($open + 1); Length = ($i - $open - 1) } } }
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
    $end = $start + $length; $pos = $start; $prevIncluded = $false
    while ($pos -lt $end) {
        $nl = $masked.IndexOf("`n", $pos)
        $lineEnd = if ($nl -ge 0 -and $nl -lt $end) { $nl } else { $end }
        $maskedLine = $masked.Substring($pos, $lineEnd - $pos)
        $origLine = $sourceText.Substring($pos, $lineEnd - $pos).TrimEnd("`r")
        $trim = $maskedLine.Trim(); $hit = $false
        foreach ($tok in $tokens) { if ($trim.Contains($tok)) { $hit = $true; break } }
        if (-not $hit -and $prevIncluded -and $trim.StartsWith('??=', [StringComparison]::Ordinal)) { $hit = $true }
        if ($hit) { $result.Add($origLine) }
        $prevIncluded = $hit; $pos = $lineEnd + 1
    }
    return $result.ToArray()
}

$masked = Mask-CSharp $text
$initBounds = Find-MethodBounds $masked 'public void Init()'
$deinitBounds = Find-MethodBounds $masked 'public void DeInit()'
if ($null -eq $initBounds -or $null -eq $deinitBounds) { throw '找不到 ModMain.Init/DeInit 方法体' }

$passivePath = Join-Path $ModRoot 'A11y\PassiveSpeech.cs'
$hasTicket = (Test-Path -LiteralPath $passivePath) -and ([IO.File]::ReadAllText($passivePath) -match 'public\s+sealed\s+class\s+SpeechTicket')
$fieldPattern = if ($hasTicket) {
    '(?m)^[ \t]*static\s+Action<string,\s*SpeechTicket>\?\s+_onEndCreditsAnnounce\s*;[ \t]*\r?$'
} else {
    '(?m)^[ \t]*static\s+Action<string>\?\s+_onEndCreditsAnnounce\s*;[ \t]*\r?$'
}
$field = Find-FieldLine $masked $text $fieldPattern
$tokens = @('_onEndCreditsAnnounce', 'endCreditsAnnounce', 'EndCreditsAnnouncer.OnAnnounce')
$init = @(Get-LinesByTokens $masked $text $initBounds.Start $initBounds.Length $tokens)
$deinit = @(Get-LinesByTokens $masked $text $deinitBounds.Start $deinitBounds.Length $tokens)
$available = $field.Found

$raw = New-Object System.Text.StringBuilder
[void]$raw.AppendLine('[Field]'); if ($field.Found) { [void]$raw.AppendLine($field.Text) } else { [void]$raw.AppendLine('（无）') }
[void]$raw.AppendLine('[Init]'); if ($init.Count -gt 0) { foreach ($l in $init) { [void]$raw.AppendLine($l) } } else { [void]$raw.AppendLine('（无）') }
[void]$raw.AppendLine('[DeInit]'); if ($deinit.Count -gt 0) { foreach ($l in $deinit) { [void]$raw.AppendLine($l) } } else { [void]$raw.AppendLine('（无）') }
$rawB64 = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($raw.ToString()))
$outDir = Split-Path -Parent $Output
if (-not [string]::IsNullOrWhiteSpace($outDir)) { New-Item -ItemType Directory -Path $outDir -Force | Out-Null }

$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('// <auto-generated> 由 Generate-ModMainEndCreditsSnippet.ps1 从 ModMain.cs 提取，仅供离线测试。')
[void]$sb.AppendLine('#nullable enable')
[void]$sb.AppendLine('using System;')
[void]$sb.AppendLine('using WkAccess.A11y;')
[void]$sb.AppendLine('using WkAccess.BM.UI;')
[void]$sb.AppendLine()
[void]$sb.AppendLine('namespace WkAccess.A11y.EndCreditsProbe')
[void]$sb.AppendLine('{')
[void]$sb.AppendLine('    internal static class SpeechRouter')
[void]$sb.AppendLine('    {')
[void]$sb.AppendLine('        public static void Submit(global::WkAccess.A11y.SpeechSource source, string? text)')
[void]$sb.AppendLine('        {')
[void]$sb.AppendLine('            global::WkAccess.A11y.Sim.Record("endcredits-route", text: text ?? "", channel: "SpeechRouter", result: source.ToString());')
[void]$sb.AppendLine('            global::WkAccess.A11y.SpeechRouter.Submit(source, text);')
[void]$sb.AppendLine('        }')
if ($hasTicket) {
    [void]$sb.AppendLine('        public static void Submit(global::WkAccess.A11y.SpeechSource source, string? text, global::WkAccess.A11y.SpeechTicket? ticket)')
    [void]$sb.AppendLine('        {')
    [void]$sb.AppendLine('            global::WkAccess.A11y.Sim.Record("endcredits-route", text: text ?? "", channel: "SpeechRouter", result: source.ToString());')
    [void]$sb.AppendLine('            global::WkAccess.A11y.SpeechRouter.Submit(source, text, ticket);')
    [void]$sb.AppendLine('        }')
}
[void]$sb.AppendLine('    }')
[void]$sb.AppendLine()
[void]$sb.AppendLine('    internal static class ModMainEndCreditsSnippet')
[void]$sb.AppendLine('    {')
[void]$sb.AppendLine("        public const bool Available_EndCredits = $($available.ToString().ToLowerInvariant());")
[void]$sb.AppendLine('        public const string ExtractedBase64 = "' + $rawB64 + '";')
[void]$sb.AppendLine('        public static string ExtractedText() => System.Text.Encoding.UTF8.GetString(System.Convert.FromBase64String(ExtractedBase64));')
[void]$sb.AppendLine()
if ($field.Found) { [void]$sb.AppendLine('        ' + $field.Text) }
elseif ($hasTicket) { [void]$sb.AppendLine('        static Action<string, SpeechTicket>? _onEndCreditsAnnounce;') }
else { [void]$sb.AppendLine('        static Action<string>? _onEndCreditsAnnounce;') }
[void]$sb.AppendLine()
[void]$sb.AppendLine('        public static void InitEndCredits()')
[void]$sb.AppendLine('        {')
foreach ($line in $init) { [void]$sb.AppendLine($line) }
[void]$sb.AppendLine('        }')
[void]$sb.AppendLine()
[void]$sb.AppendLine('        public static void DeInitEndCredits()')
[void]$sb.AppendLine('        {')
foreach ($line in $deinit) { [void]$sb.AppendLine($line) }
[void]$sb.AppendLine('        }')
[void]$sb.AppendLine('    }')
[void]$sb.AppendLine('}')
[IO.File]::WriteAllText($Output, $sb.ToString(), (New-Object System.Text.UTF8Encoding($false)))
