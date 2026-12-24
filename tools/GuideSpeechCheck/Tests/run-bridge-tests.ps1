$ErrorActionPreference = 'Stop'
$tool = Split-Path $PSScriptRoot
$source = Join-Path $tool '..\..\csharp\WkAccess\A11y'
$stamp = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0,8)
$build = Join-Path $tool "obj\bridge-$stamp"
$report = Join-Path $tool "reports\bridge-$stamp"
New-Item -ItemType Directory -Path $build,$report | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding($false)
[Console]::OutputEncoding = $utf8
$summary = Join-Path $report 'result.txt'
Write-Host "BridgeCheck: $summary"

# Keep all managed code. Replace only the native declarations with test partial classes.
foreach ($name in 'PassiveSpeech','SpeechRouter','A11yTolk','NvdaDirect') {
    $path = Join-Path $source "$name.cs"
    $bytes = [IO.File]::ReadAllBytes($path)
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $hash = [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','') }
    finally { $sha.Dispose() }
    "$name $hash" | Add-Content -LiteralPath $summary -Encoding UTF8
    $text = $utf8.GetString($bytes)
    if ($name -in 'A11yTolk','NvdaDirect') {
        $marker = if ($name -eq 'A11yTolk') { 'static bool _loaded;' } else { 'static readonly object _probeLock' }
        $start = $text.IndexOf('[DllImport(')
        $end = $text.IndexOf($marker)
        if ($start -lt 0 -or $end -le $start -or $text.LastIndexOf('[DllImport(') -ge $end) {
            throw "Native declaration boundaries changed: $name"
        }
        $text = $text.Remove($start, $end - $start).Replace("public static class $name", "public static partial class $name")
    }
    if ($text -match 'DllImport\(|LibraryImport\(|static extern ') { throw "Unexpected native entry: $name" }
    [IO.File]::WriteAllText((Join-Path $build "$name.cs"),$text,$utf8)
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'BridgeCheck.cs') -Destination $build
$project = Join-Path $build 'BridgeCheck.csproj'
@'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net8.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
</Project>
'@ | Set-Content -LiteralPath $project -Encoding UTF8
dotnet build $project -c Release --nologo -v:quiet -p:NuGetAudit=false
if ($LASTEXITCODE -ne 0) { exit 4 }
$dll = Join-Path $build 'bin\Release\net8.0\BridgeCheck.dll'
$result = 0
foreach ($case in 'tolk','retry','register','overlap') {
    $modes = if ($case -eq 'overlap') { 'old','both' } else { 'normal','stop','restart' }
    foreach ($mode in $modes) {
        $log = Join-Path $report "$case-$mode.txt"
        $output = & dotnet $dll $case $mode
        $code = $LASTEXITCODE
        $output | Set-Content -LiteralPath $log -Encoding UTF8
        $line = "$case $mode exit=$code"
        $line | Add-Content -LiteralPath $summary -Encoding UTF8
        Write-Host $line
        if ($code -eq 3 -and $result -eq 0) { $result = 3 }
        if ($code -notin 0,3) { $result = 4 }
    }
}
exit $result
