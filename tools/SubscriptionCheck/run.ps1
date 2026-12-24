param(
    [string]$ModRoot = "",
    [string]$Out = "",
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$toolDir = $PSScriptRoot
$repo = Split-Path -Parent (Split-Path -Parent $toolDir)
if ([string]::IsNullOrWhiteSpace($ModRoot)) { $ModRoot = Join-Path $repo 'csharp\WkAccess' }
$ModRoot = [IO.Path]::GetFullPath($ModRoot)

$project = Join-Path $toolDir 'SubscriptionCheck.csproj'
$dll = Join-Path $toolDir 'bin\Release\net8.0\SubscriptionCheck.dll'
$buildLog = Join-Path ([IO.Path]::GetTempPath()) ('subscriptioncheck-build-' + [guid]::NewGuid().ToString('N') + '.log')

# 仅允许复用与当前脚本、正式源码、模块目录和 DLL 同时匹配的构建。
function Get-InputStamp {
    $files = @('ModMain.cs', 'BM\UI\LoginNoticeAnnouncer.cs', 'BM\UI\ShopAnnouncer.cs', 'A11yMod\Features\Page\PageShopCellPolicy.cs', 'BM\Features\Page\PageContracts.cs',
        'BM\Battle\AttackAlertMonitor.cs', 'BM\UI\GuidePopboxSpeaker.cs', 'BM\Battle\CombatGate.cs',
        'BM\Navigation\TeleportPreloader.cs', 'A11yMod\Patches\CloudMoveGate.cs', 'BM\Battle\DaShengMode.cs',
        'BM\UI\LearnTalentAnnouncer.cs', 'BM\UI\B1WidgetExtractors.cs', 'A11yMod\TalentSpellLayout.cs',
        'A11yMod\EnvironmentScanSpeaker.cs', 'BM\UI\TalentOverviewSpeaker.cs', 'BM\Navigation\NavMenu.cs')
    $paths = @($files | ForEach-Object { Join-Path $ModRoot $_ })
    $paths += @(Get-ChildItem -LiteralPath $toolDir -File | Where-Object { $_.Extension -in '.cs','.ps1','.csproj' } |
        Sort-Object Name | ForEach-Object { $_.FullName })
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $items = foreach ($path in $paths) {
            $path + ' ' + [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($path)))
        }
        return [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes(($items -join '|'))))
    } finally { $sha.Dispose() }
}

function Get-BuildStamp {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return (Get-InputStamp) + ':' + [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($dll))) }
    finally { $sha.Dispose() }
}

$stampFile = "$dll.inputs"
try {
    $before = Get-InputStamp
    if (-not $SkipBuild) {
        if (Test-Path -LiteralPath $dll) { Remove-Item -LiteralPath $dll -Force }
        $buildArgs = @(
            'build', $project, '-c', 'Release', '--nologo', '-p:NuGetAudit=false', '-p:UseSharedCompilation=false',
            "-p:ModRoot=$ModRoot"
        )
        & dotnet @buildArgs *> $buildLog
        $buildCode = $LASTEXITCODE
        if ($buildCode -ne 0 -or -not (Test-Path -LiteralPath $dll)) {
            Write-Host "构建失败，退出码=$buildCode，日志=$buildLog" -ForegroundColor Red
            exit 4
        }
        if ($before -ne (Get-InputStamp)) { throw '构建期间输入改变' }
        [IO.File]::WriteAllText($stampFile, (Get-BuildStamp))
    }
    $expected = [IO.File]::ReadAllText($stampFile)
    if ($expected -ne (Get-BuildStamp)) { throw '旧构建不对应本次输入' }

    if ([string]::IsNullOrWhiteSpace($Out)) {
        $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
        $suffix = [guid]::NewGuid().ToString('N').Substring(0, 8)
        $Out = Join-Path $toolDir "reports\$stamp-$suffix\订阅检查报告.txt"
    }

    $Out = [IO.Path]::GetFullPath($Out)
    if ([IO.File]::Exists($Out)) { throw "保留已有报告，不覆盖 $Out" }
    $temp = "$Out.$([guid]::NewGuid().ToString('N')).partial"
    & dotnet $dll --out $temp
    $code = $LASTEXITCODE
    if ($code -notin 0,3) { throw "检查程序退出 $code" }
    if ($before -ne (Get-InputStamp) -or $expected -ne (Get-BuildStamp)) { throw '执行期间输入改变，报告已过期' }
    $report = [IO.File]::ReadAllText($temp)
    foreach ($id in 1..13) {
        $prefix = '(?m)^(?:PASS|FAIL|  FAIL) S' + $id.ToString('00') + ' '
        if ($report -notmatch $prefix) { throw "缺少场景结果 S$id" }
        if ($code -eq 0 -and $report -notmatch ('(?m)^PASS S' + $id.ToString('00') + ' ')) { throw "场景未通过 S$id" }
    }
    [IO.File]::Move($temp, $Out)
    Write-Host "正式报告：$Out"
    exit $code
} catch {
    Write-Host "工具失败：$($_.Exception.Message)" -ForegroundColor Red
    exit 4
}
