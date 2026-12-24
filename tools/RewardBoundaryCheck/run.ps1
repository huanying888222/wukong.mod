param(
    [ValidateSet("baseline", "migrated")]
    [string]$Mode = "migrated",
    [ValidateSet("S0", "S3", "S4")]
    [string]$SourceSet = "S4",
    [string]$ModRoot = "",
    [string]$ReportRoot = ""
)

$ErrorActionPreference = "Stop"
$toolDir = $PSScriptRoot
$repo = Split-Path -Parent (Split-Path -Parent $toolDir)
if ([string]::IsNullOrWhiteSpace($ModRoot)) {
    $ModRoot = Join-Path $repo "csharp\WkAccess"
}
if ([string]::IsNullOrWhiteSpace($ReportRoot)) {
    $ReportRoot = Join-Path $toolDir "reports"
}
$ModRoot = [IO.Path]::GetFullPath($ModRoot)
$ReportRoot = [IO.Path]::GetFullPath($ReportRoot)

$popupDir = Join-Path $ModRoot "BM\UI"
$expectedPopup = switch ($SourceSet) {
    "S0" { @("PopupSpeaker.cs") }
    "S3" { @("PopupSpeaker.cs", "PopupSpeaker.Progress.cs") }
    "S4" { @("PopupSpeaker.cs", "PopupSpeaker.Progress.cs", "PopupSpeaker.Drops.cs") }
}
foreach ($name in $expectedPopup) {
    if (-not (Test-Path -LiteralPath (Join-Path $popupDir $name) -PathType Leaf)) {
        Write-Output "源集合 $SourceSet 缺少文件：$(Join-Path $popupDir $name)"
        exit 4
    }
}
$actualPopup = @(Get-ChildItem -LiteralPath $popupDir -Filter "PopupSpeaker*.cs" -File | ForEach-Object Name | Sort-Object)
$expectedNames = @($expectedPopup | Sort-Object)
if (($actualPopup -join "|") -ne ($expectedNames -join "|")) {
    Write-Output "源集合 $SourceSet 与 $popupDir 中的 PopupSpeaker 文件不一致：实际 $($actualPopup -join ',')"
    exit 4
}

# 构建前取样，避免把构建后换入的新源码指纹归到旧程序集。
function Get-RewardFingerprint {
    $projectFile = Join-Path $toolDir "RewardBoundaryCheck.csproj"
    $doc = [xml][IO.File]::ReadAllText($projectFile)
    $names = @("ModMain.cs","BM\UI\CommTipsSpeaker.cs","BM\UI\BenchMarkPage.cs","A11yMod\BenchMarkAnnouncer.cs","A11yMod\SettingsMenu.cs")
    foreach ($entry in $doc.Project.ItemGroup.Compile) {
        $value = [string]$entry.Include
        if ($value.StartsWith('$(ModRoot)\')) { $names += $value.Substring(11) }
    }
    foreach ($name in ($names | Sort-Object -Unique)) {
        $path = Join-Path $ModRoot $name
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "缺少输入：$name" }
        "$name $((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash)"
    }
    foreach ($file in (Get-ChildItem -LiteralPath $toolDir -File | Where-Object { $_.Extension -in @(".cs",".csproj",".ps1") } | Sort-Object Name)) {
        "$($file.Name) $((Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash)"
    }
}
try { $before = @(Get-RewardFingerprint) } catch { Write-Output $_; exit 4 }

# 每次运行都复制工具源码到仓库外独立目录再编译，保证基线与迁移后使用不同的 bin/obj/DLL。
$tempRoot = [IO.Path]::GetTempPath()
if ([string]::IsNullOrWhiteSpace($tempRoot)) { $tempRoot = $env:TEMP }
if ([string]::IsNullOrWhiteSpace($tempRoot)) { $tempRoot = $env:TMP }
if ([string]::IsNullOrWhiteSpace($tempRoot)) {
    $tempRoot = Join-Path $repo "scratch"
    New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null
}
$buildRoot = Join-Path $tempRoot ("WkRewardBoundaryBuild-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $buildRoot -Force | Out-Null
Get-ChildItem -LiteralPath $toolDir -File | Where-Object { $_.Extension -in @(".cs", ".csproj", ".ps1") } |
    ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $buildRoot $_.Name) -Force }

$project = Join-Path $buildRoot "RewardBoundaryCheck.csproj"
$buildLog = Join-Path $buildRoot "build.log"
dotnet build $project -c Release --nologo -v:minimal "-p:ModRoot=$ModRoot" "-p:PopupSourceSet=$SourceSet" -p:NuGetAudit=false -p:UseSharedCompilation=false *> $buildLog
if ($LASTEXITCODE -ne 0) {
    Write-Output "RewardBoundaryCheck 编译失败，退出码 $LASTEXITCODE；日志 $buildLog"
    Get-Content -LiteralPath $buildLog -Tail 40
    exit 4
}

$dll = Join-Path $buildRoot "bin\Release\net8.0\RewardBoundaryCheck.dll"
Write-Output "工具构建目录：$buildRoot"
Write-Output "工具 DLL：$dll"
dotnet $dll --mode $Mode --root $ModRoot --report-root $ReportRoot --source-set $SourceSet
$result = $LASTEXITCODE
try { $after = @(Get-RewardFingerprint) } catch { Write-Output $_; exit 4 }
if (Compare-Object $before $after) { Write-Output "本次结果已过期，构建或运行期间输入发生变化"; exit 4 }
exit $result
