param(
    [string]$ModRoot = "",
    [string]$Out = "",
    [string]$HarmonyDll = "",
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$toolDir = $PSScriptRoot
$repo = Split-Path -Parent (Split-Path -Parent $toolDir)
if ([string]::IsNullOrWhiteSpace($ModRoot)) { $ModRoot = Join-Path $repo 'csharp\WkAccess' }
$ModRoot = [IO.Path]::GetFullPath($ModRoot)
if ([string]::IsNullOrWhiteSpace($HarmonyDll)) {
    if (-not [string]::IsNullOrWhiteSpace($env:LIFECYCLECHECK_HARMONY_DLL)) {
        $HarmonyDll = $env:LIFECYCLECHECK_HARMONY_DLL
    } else {
        $HarmonyDll = Join-Path $env:USERPROFILE '.nuget\packages\lib.harmony\2.3.3\lib\net8.0\0Harmony.dll'
    }
}
$HarmonyDll = [IO.Path]::GetFullPath($HarmonyDll)

if ([string]::IsNullOrWhiteSpace($Out)) {
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $suffix = [guid]::NewGuid().ToString('N').Substring(0, 8)
    $Out = Join-Path $toolDir "reports\$stamp-$suffix\专项报告.txt"
}
$Out = [IO.Path]::GetFullPath($Out)
if ([IO.File]::Exists($Out)) { throw "保留已有报告，不覆盖：$Out" }
$outDir = [IO.Path]::GetDirectoryName($Out)
[IO.Directory]::CreateDirectory($outDir) | Out-Null

$project = Join-Path $toolDir 'StartupAccessCheck.csproj'
$dll = Join-Path $toolDir 'bin\Release\net8.0\StartupAccessCheck.dll'
if ($SkipBuild) { Write-Host '请重新构建，旧 DLL 不能证明当前源码。'; exit 4 }
function Get-StartupCheckInputs {
    $inputs = @(
        'BM\UI\StartupAccess.cs','A11yMod\StartupAccessAnnouncer.cs',
        'A11yMod\Patches\StartupAccessPatch.cs','A11y\ReflectCache.cs','BM\UI\LoginNoticeAnnouncer.cs'
    ) | ForEach-Object { Join-Path $ModRoot $_ }
    $inputs += @($project,$HarmonyDll)
    $inputs += @(Get-ChildItem -LiteralPath $toolDir,(Join-Path $toolDir 'Tests') -Filter '*.cs' -File | ForEach-Object { $_.FullName })
    foreach ($path in ($inputs | Sort-Object)) {
        if (-not [IO.File]::Exists($path)) { Write-Host "缺少专项输入 $path"; exit 4 }
        "$path $((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash)"
    }
}
$before = (Get-StartupCheckInputs) -join "`n"
if (Test-Path -LiteralPath $dll) { Remove-Item -LiteralPath $dll -Force }
$buildLog = "$Out.build.log"
$buildArgs = @(
    'build', $project, '-t:Rebuild', '-c', 'Release', '--nologo', '-v:minimal',
    '-p:NuGetAudit=false', '-p:UseSharedCompilation=false',
    "-p:ModRoot=$ModRoot", "-p:HarmonyDll=$HarmonyDll"
)
& dotnet @buildArgs *> $buildLog
$buildCode = $LASTEXITCODE
if ($buildCode -ne 0 -or -not (Test-Path -LiteralPath $dll)) {
    Write-Host "专项工具构建失败，退出码=$buildCode，日志=$buildLog"
    exit 4
}
if (-not (Test-Path -LiteralPath $dll)) { Write-Host "找不到已构建专项工具：$dll"; exit 4 }

$temp = "$Out.$([guid]::NewGuid().ToString('N')).partial"
& dotnet $dll --out $temp --mod-root $ModRoot
$code = $LASTEXITCODE
if ($code -notin 0, 3) { Write-Host "专项工具异常退出 $code，未提交为正式报告"; exit 4 }
if (-not (Test-Path -LiteralPath $temp)) { Write-Host "专项工具未产出报告"; exit 4 }
if (((Get-StartupCheckInputs) -join "`n") -ne $before) { Write-Host "运行中输入变化，报告无效"; exit 4 }
if ($code -eq 0 -and ![IO.File]::ReadAllText($temp).Contains('通过 42/42，失败 0，退出码 0')) {
    Write-Host "用例数量或结论不符，报告无效"; exit 4
}
[IO.File]::Move($temp, $Out)
Write-Host "专项报告：$Out"
exit $code
