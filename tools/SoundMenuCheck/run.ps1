param(
    [string]$ModRoot = "",
    [string]$OutDir = "",
    [switch]$NoBefore,
    [switch]$Rebuild
)
$ErrorActionPreference = 'Stop'
$env:NuGetAudit = 'false'
$env:PYTHONUTF8 = '1'
$PSModulePath = "$env:SystemRoot\System32\WindowsPowerShell\v1.0\Modules;" + $PSModulePath
$here = $PSScriptRoot
$repo = [IO.Path]::GetFullPath((Join-Path $here '..\..'))
$project = Join-Path $here 'SoundMenuCheck.csproj'
if ([string]::IsNullOrWhiteSpace($ModRoot)) {
    $main = Join-Path $repo 'csharp\WkAccess'
    $mainWired = (Test-Path -LiteralPath (Join-Path $main 'A11yMod\SettingsMenu.cs') -PathType Leaf) -and
        (Select-String -LiteralPath (Join-Path $main 'A11yMod\SettingsMenu.cs') -SimpleMatch 'PreviewCurrentSound' -Quiet)
    $candidate = Join-Path $repo 'work\wired\csharp\WkAccess'
    if ($mainWired) { $ModRoot = $main }
    elseif (Test-Path -LiteralPath (Join-Path $candidate 'A11yMod\SettingsMenu.cs') -PathType Leaf) { $ModRoot = $candidate }
    else { throw 'Main copy keeps public originals. Create and wire work\wired first, or pass -ModRoot to a wired source root.' }
}
$ModRoot = [IO.Path]::GetFullPath($ModRoot)
if (!(Test-Path -LiteralPath (Join-Path $ModRoot 'A11yMod\SettingsMenu.cs') -PathType Leaf)) { throw "Missing SettingsMenu source root: $ModRoot" }
if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $OutDir = Join-Path $here ('reports\' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0,8))
}
$OutDir = [IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
$buildLog = Join-Path $OutDir 'build.log'
$generated = Join-Path $here 'Generated'
if (Test-Path -LiteralPath $generated) {
    $resolvedGenerated = [IO.Path]::GetFullPath($generated)
    if (!$resolvedGenerated.StartsWith([IO.Path]::GetFullPath($here), [StringComparison]::OrdinalIgnoreCase)) { throw 'Generated directory is outside tool directory' }
    Get-ChildItem -LiteralPath $generated -Filter '*.g.cs' -File | Remove-Item -Force
} else { [IO.Directory]::CreateDirectory($generated) | Out-Null }
& python -X utf8 (Join-Path $here 'prepare.py') $ModRoot (Join-Path $generated 'RegistryExtract.g.cs')
if ($LASTEXITCODE -ne 0) { throw 'prepare.py exact extraction failed' }
$buildArgs = @('build', $project, '-c', 'Release', '--nologo', '-v:minimal', "-p:ModRoot=$ModRoot", '-p:NuGetAudit=false', '-p:UseSharedCompilation=false')
if ($Rebuild) { $buildArgs += @('-t:Rebuild') }
& dotnet @buildArgs *> $buildLog
$buildCode = $LASTEXITCODE
if ($buildCode -ne 0) { Write-Host "Build failed exit=$buildCode log=$buildLog"; Get-Content -LiteralPath $buildLog -Tail 50 -Encoding utf8; exit 4 }
$dll = Join-Path $here 'bin\Release\net8.0\SoundMenuCheck.dll'
if (!(Test-Path -LiteralPath $dll -PathType Leaf)) { Write-Host 'Fresh SoundMenuCheck.dll not found'; exit 4 }

$fixtures = Join-Path $here 'bin\Release\net8.0\fixtures'
if (Test-Path -LiteralPath $fixtures) { Remove-Item -LiteralPath $fixtures -Recurse -Force }
$hrtf = Join-Path $fixtures 'hrtf'; $sounds = Join-Path $fixtures 'sounds'
New-Item -ItemType Directory -Path $hrtf -Force | Out-Null
New-Item -ItemType Directory -Path $sounds -Force | Out-Null
$sourceHrtf = Join-Path $repo 'tools\soundtest2\thirdparty\MITfull\elev0'
$hrirFiles = @(Get-ChildItem -LiteralPath $sourceHrtf -Filter '*.wav' -File)
if ($hrirFiles.Count -ne 144) { throw "Unexpected offline HRIR count: $($hrirFiles.Count)" }
foreach ($f in $hrirFiles) { Copy-Item -LiteralPath $f.FullName -Destination (Join-Path $hrtf $f.Name) }
$assets = Join-Path $repo 'csharp\WkAccess'
foreach ($name in 'ypdh.wav','lubiao.wav','1224.wav') {
    Copy-Item -LiteralPath (Join-Path $assets $name) -Destination (Join-Path $fixtures $name)
}
foreach ($name in 'health50.wav','health20.wav','enemy_aura.wav','death.wav','cine_start.wav','cine_end.wav') {
    Copy-Item -LiteralPath (Join-Path $assets "sounds\$name") -Destination (Join-Path $sounds $name)
}
$env:SOUNDMENU_FIXTURES = $fixtures
$env:SOUNDMENU_SOURCE_ROOT = $ModRoot
$report = Join-Path $OutDir 'SoundMenuCheck.json'
$console = Join-Path $OutDir 'console.log'
& dotnet $dll --out $report *> $console
$code = $LASTEXITCODE
Get-Content -LiteralPath $console -Encoding utf8 | Write-Output
Write-Host "report=$report"
Write-Host "build_log=$buildLog"
if ($code -eq 0 -and !$NoBefore) {
    & (Join-Path $here 'Before\run.ps1') -OutDir (Join-Path $OutDir 'before-baseline') -Fixtures $fixtures
    $beforeCode = $LASTEXITCODE
    if ($beforeCode -ne 0) { Write-Host "Before probe failed exit=$beforeCode"; $code = 5 }
}
exit $code
