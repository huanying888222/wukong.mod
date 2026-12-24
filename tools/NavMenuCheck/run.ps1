$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$OutputEncoding = New-Object System.Text.UTF8Encoding($false)

$toolDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$repoRoot = (Resolve-Path (Join-Path $toolDir '..\..')).Path
$project = Join-Path $toolDir 'NavMenuCheck.csproj'
$dll = Join-Path $toolDir 'bin\Release\net8.0\NavMenuCheck.dll'
$exe = Join-Path $toolDir 'bin\Release\net8.0\NavMenuCheck.exe'
$buildLog = Join-Path $env:TEMP ('NavMenuCheck-build-' + [guid]::NewGuid().ToString('N').Substring(0, 8) + '.log')

if (-not (Test-Path -LiteralPath $project)) {
    Write-Error "找不到工程：$project"
    exit 4
}

# 先删旧产物：构建失败时绝不运行上一次成功的 DLL。
foreach ($f in @($dll, $exe)) {
    if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force }
}

$stage = if ($env:NAVMENUCHECK_STAGE) { $env:NAVMENUCHECK_STAGE } else { 'S2' }
$buildArgs = @('build', $project, '-c', 'Release', '--nologo', '-v', 'minimal', ('-p:NavMenuStage=' + $stage))
if ($env:NAVMENUCHECK_STORY_SOURCE) { $buildArgs += @('-p:NavMenuStoryMenuSource=' + $env:NAVMENUCHECK_STORY_SOURCE) }
if ($env:NAVMENUCHECK_TELEPORT_SOURCE) { $buildArgs += @('-p:NavMenuTeleportSource=' + $env:NAVMENUCHECK_TELEPORT_SOURCE) }

$previous = $ErrorActionPreference
try {
    $ErrorActionPreference = 'Continue'
    $lines = & dotnet @buildArgs 2>&1
    $code = $LASTEXITCODE
} finally {
    $ErrorActionPreference = $previous
}
$text = ($lines | Out-String)
[System.IO.File]::WriteAllText($buildLog, $text, (New-Object System.Text.UTF8Encoding($false)))
$text
Write-Output "构建日志：$buildLog"
if ($code -ne 0) {
    Write-Output "构建失败，退出码 $code；未运行旧程序。"
    exit 4
}
if (-not (Test-Path -LiteralPath $dll)) {
    Write-Output "构建未产生 NavMenuCheck.dll；退出码 4。"
    exit 4
}

$runArgs = @($dll, '--all')
if ($env:NAVMENUCHECK_OUTDIR) { $runArgs += @('--outdir', $env:NAVMENUCHECK_OUTDIR) }
& dotnet @runArgs
exit $LASTEXITCODE
