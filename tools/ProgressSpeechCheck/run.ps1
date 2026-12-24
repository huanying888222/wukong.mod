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

# 每次运行都复制工具源码到仓库外独立目录再编译，保证基线与迁移后使用不同的 bin/obj/DLL。
$buildRoot = Join-Path ([IO.Path]::GetTempPath()) ("WkProgressBuild-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $buildRoot -Force | Out-Null
Get-ChildItem -LiteralPath $toolDir -File | Where-Object { $_.Extension -in @(".cs", ".csproj", ".ps1") } |
    ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $buildRoot $_.Name) -Force }

$project = Join-Path $buildRoot "ProgressSpeechCheck.csproj"
$buildLog = Join-Path $buildRoot "build.log"
dotnet build $project -c Release --nologo -v:minimal "-p:ModRoot=$ModRoot" "-p:PopupSourceSet=$SourceSet" -p:NuGetAudit=false -p:UseSharedCompilation=false *> $buildLog
if ($LASTEXITCODE -ne 0) {
    Write-Output "ProgressSpeechCheck 编译失败，退出码 $LASTEXITCODE；日志 $buildLog"
    Get-Content -LiteralPath $buildLog -Tail 40
    exit 4
}

$dll = Join-Path $buildRoot "bin\Release\net8.0\ProgressSpeechCheck.dll"
Write-Output "工具构建目录：$buildRoot"
Write-Output "工具 DLL：$dll"
dotnet $dll --mode $Mode --root $ModRoot --report-root $ReportRoot --source-set $SourceSet
exit $LASTEXITCODE
