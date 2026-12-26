param(
    [string]$WiredModRoot = "",
    [string]$Out = "",
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$env:NuGetAudit = 'false'
$env:PYTHONUTF8 = '1'
$PSModulePath = "$env:SystemRoot\System32\WindowsPowerShell\v1.0\Modules;" + $PSModulePath
$toolDir = $PSScriptRoot
$repo = Split-Path -Parent (Split-Path -Parent $toolDir)
$mainMod = [IO.Path]::GetFullPath((Join-Path $repo 'csharp\WkAccess'))
$project = Join-Path $toolDir 'KillCueCheck.csproj'
$dll = Join-Path $toolDir 'bin\Release\net8.0\KillCueCheck.dll'
$generated = Join-Path $toolDir 'Generated\RegistryModel.g.cs'

try {
    if ([string]::IsNullOrWhiteSpace($WiredModRoot) -and $env:KILLCUE_WIRED_MODROOT) {
        $WiredModRoot = $env:KILLCUE_WIRED_MODROOT
    }
    $wired = ""
    if (-not [string]::IsNullOrWhiteSpace($WiredModRoot)) {
        $wired = [IO.Path]::GetFullPath($WiredModRoot)
        if (-not (Test-Path -LiteralPath (Join-Path $wired 'A11yMod\SettingsRegistry.cs') -PathType Leaf)) {
            throw "WiredModRoot 不含 A11yMod\SettingsRegistry.cs: $wired"
        }
    }

    $sourceRoot = if ($wired -ne "") { $wired } else { $mainMod }
    $menuActual = Join-Path $sourceRoot 'A11yMod\SettingsMenu.cs'
    if (!(Select-String -LiteralPath $menuActual -SimpleMatch 'VisibleGroups' -Quiet)) { throw '设置菜单缺少分组接线' }
    & python (Join-Path $toolDir 'extract_menu.py') $sourceRoot $generated
    if ($LASTEXITCODE -ne 0) { throw 'extract_menu.py 失败' }

    if ([string]::IsNullOrWhiteSpace($Out)) {
        $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
        $suffix = [guid]::NewGuid().ToString('N').Substring(0, 8)
        $Out = Join-Path $toolDir "reports\$stamp-$suffix\KillCueCheck-报告.txt"
    }
    $Out = [IO.Path]::GetFullPath($Out)
    if ([IO.File]::Exists($Out)) { throw "保留已有报告不覆盖: $Out" }
    $reportDir = Split-Path -Parent $Out
    [IO.Directory]::CreateDirectory($reportDir) | Out-Null
    $buildLog = Join-Path $reportDir 'build.log'

    if (-not $SkipBuild) {
        $buildArgs = @('build', $project, '-c', 'Release', '--nologo', '-p:NuGetAudit=false',
            '-p:UseSharedCompilation=false', "-p:ModRoot=$sourceRoot", "-p:ToolRoot=$toolDir")
        & dotnet @buildArgs *> $buildLog
        $buildCode = $LASTEXITCODE
        if ($buildCode -ne 0 -or -not (Test-Path -LiteralPath $dll -PathType Leaf)) {
            Write-Host "构建失败 exit=$buildCode，日志=$buildLog"
            exit 4
        }
    }
    elseif (-not (Test-Path -LiteralPath $dll -PathType Leaf)) { throw 'SkipBuild 但没有已构建 DLL' }

    $temp = "$Out.$([guid]::NewGuid().ToString('N')).partial"
    & dotnet $dll --out $temp --source-root $sourceRoot
    $runCode = $LASTEXITCODE
    if ($runCode -notin 0,3) { throw "KillCueCheck 异常退出 $runCode" }
    if (-not (Test-Path -LiteralPath $temp -PathType Leaf)) { throw '检查未产出报告' }
    $text = [IO.File]::ReadAllText($temp)
    if ($text -notmatch '(?m)^selected=(\d+) passed=(\d+) failed=(\d+) exit=(\d+)\r?$') { throw '报告摘要格式不符' }
    $selected = [int]$Matches[1]; $passed = [int]$Matches[2]; $failed = [int]$Matches[3]; $declared = [int]$Matches[4]
    if ($selected -ne $passed + $failed -or $declared -ne $(if ($failed -eq 0) { 0 } else { 3 }) -or $runCode -ne $declared) {
        throw '报告摘要与退出码不一致'
    }
    [IO.File]::Move($temp, $Out)

    $manifest = New-Object System.Collections.Generic.List[string]
    $manifest.Add("generated_utc=$([DateTime]::UtcNow.ToString('o'))")
    $manifest.Add("menu_source=$menuActual")
    $manifest.Add("source_root=$sourceRoot")
    $manifest.Add("wired_mirror=$($wired -ne '')")
    $inputs = @(
        'A11y\KillCueAudio.cs', 'A11yMod\KillCueSignal.cs', 'A11yMod\KillCueSettings.cs',
        'A11yMod\KillCueRuntime.cs', 'A11yMod\Features\Battle\KillCuePolicy.cs',
        'BM\Battle\KillCueFacts.cs', 'BM\Battle\DefeatSpeaker.cs', 'A11yMod\WkConfig.cs',
        'A11yMod\SettingsRegistry.cs', 'A11yMod\ScanRadiusSettings.cs', 'BM\Navigation\ScanRadiusPolicy.cs'
    )
    foreach ($rel in $inputs) {
        $p = Join-Path $sourceRoot $rel
        if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { throw "缺生产输入 $p" }
        $manifest.Add(((Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLower() + ' ' + $rel))
    }
    $manifest.Add(((Get-FileHash -LiteralPath $menuActual -Algorithm SHA256).Hash.ToLower() + ' SettingsMenu(compiled)'))
    $manifest.Add(((Get-FileHash -LiteralPath $generated -Algorithm SHA256).Hash.ToLower() + ' Generated\RegistryModel.g.cs'))
    $manifest.Add(((Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash.ToLower() + ' bin\Release\net8.0\KillCueCheck.dll'))
    [IO.File]::WriteAllLines((Join-Path $reportDir 'source-inputs.txt'), $manifest, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host "综合退出码：$runCode；selected=$selected passed=$passed failed=$failed"
    Write-Host "报告：$Out"
    exit $runCode
}
catch {
    Write-Host "工具失败：$($_.Exception.Message)" -ForegroundColor Red
    exit 4
}
