param([string]$RunName = '')
# ASCII only: Windows PowerShell 5 reads BOM-less scripts in the ANSI code page.
$ErrorActionPreference = 'Continue'
$env:NuGetAudit = 'false'
$env:PYTHONUTF8 = '1'
$tool = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = [IO.Path]::GetFullPath((Join-Path $tool '..\..'))
Set-Location -LiteralPath $root
if ([string]::IsNullOrWhiteSpace($RunName)) { $RunName = Get-Date -Format 'yyyyMMdd-HHmmss' }
$reportDir = Join-Path $tool "reports\$RunName"
$suffix = 1
$baseName = $RunName
while (Test-Path -LiteralPath $reportDir) { $RunName = "$baseName-$suffix"; $suffix++; $reportDir = Join-Path $tool "reports\$RunName" }
New-Item -ItemType Directory -Force -Path $reportDir | Out-Null
$proj = Join-Path $tool 'BossDistanceCheck.csproj'
Write-Host "BossDistanceCheck run dir: $reportDir"

function Invoke-Step {
    param([string]$Name, [string]$FilePath, [string[]]$Arguments, [string]$Log, [int[]]$Allowed)
    & $FilePath @Arguments 2>&1 | Tee-Object -FilePath $Log | Out-Host
    $code = $LASTEXITCODE
    if ($Allowed -notcontains $code) {
        Write-Host "FAILED step=$Name exit=$code log=$Log"
        exit $code
    }
    Write-Host "OK step=$Name exit=$code"
}

# The two phases have separate obj/bin folders. Before compiles only byte-identical baseline snapshots;
# After compiles current production sources without the former estimator. Never reuse a before binary as after.
Invoke-Step -Name 'build-before' -FilePath 'dotnet' -Arguments @('build', $proj, '-c', 'Release', '-p:Phase=Before', '-v:minimal', '--nologo') -Log (Join-Path $reportDir 'build-before.log') -Allowed @(0)
$beforeExe = Join-Path $tool 'bin\Before\net8.0\BossDistanceCheck.exe'
$beforeReport = Join-Path $reportDir 'before-behavior.txt'
Invoke-Step -Name 'run-before' -FilePath $beforeExe -Arguments @('--out', $beforeReport) -Log (Join-Path $reportDir 'run-before.log') -Allowed @(0)

Invoke-Step -Name 'build-after' -FilePath 'dotnet' -Arguments @('build', $proj, '-c', 'Release', '-p:Phase=After', '-v:minimal', '--nologo') -Log (Join-Path $reportDir 'build-after.log') -Allowed @(0)
$afterExe = Join-Path $tool 'bin\After\net8.0\BossDistanceCheck.exe'
$afterReport = Join-Path $reportDir 'report.txt'
Invoke-Step -Name 'run-after' -FilePath $afterExe -Arguments @('--out', $afterReport) -Log (Join-Path $reportDir 'run-after.log') -Allowed @(0)

# Merge the two independent executables' rows by scenario id; do not rewrite either original.
$rows = @{}
$order = New-Object System.Collections.Generic.List[string]
foreach ($line in [IO.File]::ReadAllLines($beforeReport, [Text.Encoding]::UTF8)) {
    if (-not $line.StartsWith('COMPARE|')) { continue }
    $p = $line.Split([char]'|', 5)
    if ($p.Length -lt 5) { continue }
    if (-not $rows.ContainsKey($p[1])) { $order.Add($p[1]); $rows[$p[1]] = @{} }
    $rows[$p[1]][$p[2]] = $p[3] + ' | ' + $p[4]
}
foreach ($line in [IO.File]::ReadAllLines($afterReport, [Text.Encoding]::UTF8)) {
    if (-not $line.StartsWith('COMPARE|')) { continue }
    $p = $line.Split([char]'|', 5)
    if ($p.Length -lt 5) { continue }
    if (-not $rows.ContainsKey($p[1])) { $order.Add($p[1]); $rows[$p[1]] = @{} }
    $rows[$p[1]][$p[2]] = $p[3] + ' | ' + $p[4]
}
$merged = New-Object System.Collections.Generic.List[string]
$merged.Add('BossDistanceCheck before/after same-input comparison')
$merged.Add('Before = byte-identical baseline snapshots compiled separately; After = current production source compiled separately.')
$merged.Add('These are observations from the two executables; After assertions are in report.txt.')
$merged.Add('')
foreach ($id in $order) {
    $merged.Add("[$id]")
    if ($rows[$id].ContainsKey('Before')) { $merged.Add('  BEFORE ' + $rows[$id]['Before']) } else { $merged.Add('  BEFORE <missing>') }
    if ($rows[$id].ContainsKey('After')) { $merged.Add('  AFTER  ' + $rows[$id]['After']) } else { $merged.Add('  AFTER  <missing>') }
    $merged.Add('')
}
$mergedPath = Join-Path $reportDir 'before-after.txt'
[IO.File]::WriteAllLines($mergedPath, $merged.ToArray(), (New-Object System.Text.UTF8Encoding($false)))
$different = @($order | Where-Object { $rows[$_]['Before'] -cne $rows[$_]['After'] })
if ($order.Count -ne 11 -or $different.Count) {
    Write-Host "Mismatch: cases=$($order.Count) different=$different report=$mergedPath"
    exit 1
}
Write-Host "OK 11 comparisons: $mergedPath"
Write-Host "REPORT_DIR=$reportDir"
exit 0
