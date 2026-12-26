param(
    [string]$OriginalTool = "",
    [string]$OriginalStory = "",
    [string]$OutRoot = ""
)

$ErrorActionPreference = 'Stop'
# 从 PowerShell 7 调用 Windows PowerShell 时也能加载 Get-FileHash。
if ($PSVersionTable.PSEdition -eq 'Desktop') {
    $env:PSModulePath = (Join-Path $PSHOME 'Modules') + ';' + $env:PSModulePath
}
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$OutputEncoding = New-Object System.Text.UTF8Encoding($false)
$toolDir = Split-Path -Parent $PSScriptRoot
$repoRoot = (Resolve-Path (Join-Path $toolDir '..\..')).Path
if ([string]::IsNullOrWhiteSpace($OriginalTool)) {
    $OriginalTool = Join-Path $repoRoot 'delivery\Story\evidence\prechange\NavMenuCheck'
}
if ([string]::IsNullOrWhiteSpace($OriginalStory)) {
    $OriginalStory = Join-Path $repoRoot 'delivery\Story\evidence\prechange\NavMenu.StoryMenu.cs'
}
if ([string]::IsNullOrWhiteSpace($OutRoot)) {
    $OutRoot = Join-Path $repoRoot 'delivery\Story\evidence\prechange-repro'
} elseif (-not [IO.Path]::IsPathRooted($OutRoot)) {
    $OutRoot = Join-Path $repoRoot $OutRoot
}
if (Test-Path -LiteralPath $OutRoot) { throw "输出目录已存在，禁止覆盖：$OutRoot" }
if (-not (Test-Path -LiteralPath $OriginalTool -PathType Container)) { throw "修前工具副本不存在：$OriginalTool" }
if (-not (Test-Path -LiteralPath $OriginalStory -PathType Leaf)) { throw "修前生产源快照不存在：$OriginalStory" }
New-Item -ItemType Directory -Path $OutRoot -Force | Out-Null

function Write-Utf8([string]$Path, [string]$Text) {
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) { [IO.Directory]::CreateDirectory($dir) | Out-Null }
    [IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($false)))
}

function Normalize([string]$Text) {
    return $Text.Replace("`r`n", "`n").Replace("`r", "`n")
}

function Invoke-Cmd([string[]]$Arguments, [string]$LogPath) {
    $prev = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $lines = & $Arguments[0] @($Arguments[1..($Arguments.Length - 1)]) 2>&1
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $prev
    }
    $text = ($lines | Out-String)
    if ($LogPath) { Write-Utf8 $LogPath $text }
    return [pscustomobject]@{ Code = $code; Text = $text }
}

$tempRoot = Join-Path $env:TEMP ('NavMenuStoryBefore-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$tempTool = Join-Path $tempRoot 'tools\NavMenuCheck'
$tempNav = Join-Path $tempRoot 'csharp\WkAccess\BM\Navigation'
try {
    New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null
    Copy-Item -LiteralPath $OriginalTool -Destination $tempTool -Recurse -Force
    New-Item -ItemType Directory -Path $tempNav -Force | Out-Null
    foreach ($name in @('NavMenu.cs', 'AreasData.cs', 'TeleportHelper.cs', 'NavMenu.Teleport.cs')) {
        Copy-Item -LiteralPath (Join-Path $repoRoot ('csharp\WkAccess\BM\Navigation\' + $name)) `
            -Destination (Join-Path $tempNav $name) -Force
    }
    $tempA11y = Join-Path $tempRoot 'csharp\WkAccess\A11y'
    New-Item -ItemType Directory -Path $tempA11y -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\A11y\FailureLog.cs') -Destination $tempA11y -Force
    Copy-Item -LiteralPath $OriginalStory -Destination (Join-Path $tempNav 'NavMenu.StoryMenu.cs') -Force
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PreChangeRepro.cs') -Destination (Join-Path $tempTool 'PreChangeRepro.cs') -Force

    $scenarioPath = Join-Path $tempTool 'Scenarios.cs'
    $scenarioText = Normalize ([IO.File]::ReadAllText($scenarioPath))
    $anchor = "        return list.ToArray();"
    $count = ([regex]::Matches($scenarioText, [regex]::Escape($anchor))).Count
    if ($count -ne 1) { throw "修前工具 Scenarios.BuildAll 定位失败：count=$count" }
    $scenarioText = $scenarioText.Replace($anchor, "        list.AddRange(PreChangeRepro.Cases);`n" + $anchor)
    Write-Utf8 $scenarioPath $scenarioText

    $beforeHash = (Get-FileHash -LiteralPath (Join-Path $tempNav 'NavMenu.StoryMenu.cs') -Algorithm SHA256).Hash.ToLowerInvariant()
    $project = Join-Path $tempTool 'NavMenuCheck.csproj'
    $dll = Join-Path $tempTool 'bin\Release\net8.0\NavMenuCheck.dll'
    $build = Invoke-Cmd @('dotnet', 'build', $project, '-c', 'Release', '--nologo', '-v', 'minimal') (Join-Path $OutRoot 'build-before.log')
    Write-Utf8 (Join-Path $OutRoot 'build-exit.txt') ("exit=$($build.Code); dllExists=$(Test-Path -LiteralPath $dll); sourceSha256=$beforeHash`n")
    if ($build.Code -ne 0 -or -not (Test-Path -LiteralPath $dll)) { throw "修前源码与修前工具副本构建失败 exit=$($build.Code)" }
    Write-Output "修前副本构建成功 exit=0；生产源 SHA256=$beforeHash"

    $expected = @(
        @{ Id = 'P01-before-only-browse-loses'; Step = 'reenter-main'; Actual = '实际 [进入主线，共3站，1、主线站1，10米]' },
        @{ Id = 'P02-before-lines-share-station'; Step = 'enter-side1'; Actual = '实际 [进入支线一，共3站，3、支线站3，30米]' }
    )
    $rows = @()
    foreach ($item in $expected) {
        $json = Join-Path $OutRoot ($item.Id + '.json')
        $run = Invoke-Cmd @('dotnet', $dll, '--scenario', $item.Id, '--out', $json) (Join-Path $OutRoot ($item.Id + '.stdout.txt'))
        if (-not (Test-Path -LiteralPath $json)) { throw "修前复现未产出案例 JSON：$($item.Id)" }
        $report = Get-Content -LiteralPath $json -Raw -Encoding utf8 | ConvertFrom-Json
        $failed = @($report.Business.Steps | Where-Object { $_.Failure } | Select-Object -First 1)
        $actualStep = if ($failed.Count -gt 0) { [string]$failed[0].Name } else { '' }
        $ok = ($run.Code -eq 3) -and ($actualStep -eq $item.Step) -and
              ($report.Id -eq $item.Id) -and ($report.Status -eq '失败') -and
              ([string]$failed[0].Failure).Contains($item.Actual)
        $rows += [pscustomobject]@{
            Id = $item.Id
            ExitCode = $run.Code
            ExpectedFailedStep = $item.Step
            ActualFailedStep = $actualStep
            Failure = [string]$report.Failure
            Reproduced = $ok
            StateAfterFailedStep = if ($failed.Count -gt 0) { $failed[0].StateAfter } else { $null }
        }
        Write-Output ("[{0}] exit={1} failedStep={2} reproduced={3} failure={4}" -f $item.Id, $run.Code, $actualStep, $ok, $report.Failure)
        if (-not $ok) { throw "修前复现未在预期断言失败：$($item.Id)" }
    }
    [IO.File]::WriteAllText((Join-Path $OutRoot 'before-repro-summary.json'), ($rows | ConvertTo-Json -Depth 20), (New-Object System.Text.UTF8Encoding($false)))
    Write-Output "两组修前复现已由正式菜单入口实际运行并保存失败证据。"
} finally {
    if (Test-Path -LiteralPath $tempRoot) {
        Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}
exit 0
