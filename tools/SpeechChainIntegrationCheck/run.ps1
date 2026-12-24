param([string]$ModRoot = "", [string]$ReportRoot = "")
$ErrorActionPreference = "Stop"
$toolDir = $PSScriptRoot
$repo = Split-Path -Parent (Split-Path -Parent $toolDir)
if ([string]::IsNullOrWhiteSpace($ModRoot)) { $ModRoot = Join-Path $repo "csharp\WkAccess" }
if ([string]::IsNullOrWhiteSpace($ReportRoot)) { $ReportRoot = Join-Path $toolDir "reports" }
$ModRoot = [IO.Path]::GetFullPath($ModRoot); $ReportRoot = [IO.Path]::GetFullPath($ReportRoot)
New-Item -ItemType Directory -Path $ReportRoot -Force | Out-Null
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$out = Join-Path $ReportRoot $stamp
New-Item -ItemType Directory -Path $out -Force | Out-Null
$build = Join-Path ([IO.Path]::GetTempPath()) ("WkSpeechChainBuild-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $build -Force | Out-Null
Get-ChildItem -LiteralPath $toolDir -File | Where-Object { $_.Extension -in @(".cs", ".csproj") } | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $build $_.Name) -Force }
$proj = Join-Path $build "SpeechChainIntegrationCheck.csproj"
dotnet build $proj -c Release --nologo -v:minimal "-p:ModRoot=$ModRoot" -p:NuGetAudit=false -p:UseSharedCompilation=false *> (Join-Path $out "build.log")
if ($LASTEXITCODE -ne 0) { Get-Content -LiteralPath (Join-Path $out "build.log") -Tail 40; exit 4 }
$dll = Join-Path $build "bin\Release\net8.0\SpeechChainIntegrationCheck.dll"
$ErrorActionPreference = "Continue"
$lines = & dotnet $dll 2>&1
$code = $LASTEXITCODE
$lines | ForEach-Object { $_.ToString() } | Set-Content -LiteralPath (Join-Path $out "结果.txt") -Encoding UTF8
$lines | ForEach-Object { Write-Output $_.ToString() }
Write-Output "退出码：$code"
Write-Output "结果证据：$(Join-Path $out '结果.txt')"
exit $code