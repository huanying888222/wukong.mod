param(
    [ValidateSet("baseline", "migrated")]
    [string]$Mode = "migrated",
    [ValidateSet("S0", "S3", "S4")]
    [string]$SourceSet = "S4",
    [string]$ModRoot = ""
)

$ErrorActionPreference = "Stop"
$toolDir = $PSScriptRoot
$repo = Split-Path -Parent (Split-Path -Parent $toolDir)
if ([string]::IsNullOrWhiteSpace($ModRoot)) {
    $ModRoot = Join-Path $repo "csharp\WkAccess"
}
$ModRoot = [IO.Path]::GetFullPath($ModRoot)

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

$project = Join-Path $toolDir "DropSpeechCheck.csproj"
dotnet build $project -c Release --nologo -v:minimal "-p:ModRoot=$ModRoot" "-p:PopupSourceSet=$SourceSet" -p:NuGetAudit=false
if ($LASTEXITCODE -ne 0) {
    Write-Output "DropSpeechCheck 编译失败，退出码 $LASTEXITCODE"
    exit 4
}

$dll = Join-Path $toolDir "bin\Release\net8.0\DropSpeechCheck.dll"
dotnet $dll --mode $Mode --root $ModRoot --source-set $SourceSet
exit $LASTEXITCODE
