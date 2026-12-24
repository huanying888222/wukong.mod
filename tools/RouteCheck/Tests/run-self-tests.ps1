param()

# RouteCheck 工具自身验证脚本。
# 结果写入 tools\RouteCheck\reports\verification\，临时测试数据放在系统临时目录下的短唯一目录（RC-xxxxxxxx）。
# 正式路线文件只读；脚本在开头和结尾核对它的 SHA256 与 csharp\WkAccess 的 git 状态。
# 脚本明确区分“工具自身测试结果”和“正式路线数据检查结果”：
#   · 工具自身测试通过，只说明工具按预期工作；
#   · 正式路线数据返回 3（新增异常）或 4（工具执行失败）时，完整验收状态不通过，脚本返回非零。

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = New-Object System.Text.UTF8Encoding($false)

$projectDir = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$dll = Join-Path $projectDir 'bin\Release\net8.0\RouteCheck.dll'
$reportsDir = Join-Path $projectDir 'reports'
$verifyDir = Join-Path $reportsDir 'verification'
$formalData = Join-Path $repoRoot 'csharp\WkAccess\bundled-paths.json'
$knownIssuesFile = Join-Path $projectDir 'known-issues.json'
$mainReport = Join-Path $reportsDir '路线检查报告.txt'
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

# 临时数据使用短的唯一系统临时目录，避免临时副本仓库路径较长时嵌套目录超过 Windows 260 字符限制。
$tmpDir = Join-Path ([System.IO.Path]::GetTempPath()) ('RC-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
while (Test-Path -LiteralPath $tmpDir) {
    $tmpDir = Join-Path ([System.IO.Path]::GetTempPath()) ('RC-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
}
New-Item -ItemType Directory -Path $tmpDir -Force | Out-Null
$script:TempDirCleaned = $false
function Remove-SelfTestTemp {
    if ($script:TempDirCleaned) { return }
    $script:TempDirCleaned = $true
    try {
        if (Test-Path -LiteralPath $tmpDir) {
            Remove-Item -LiteralPath $tmpDir -Recurse -Force -ErrorAction Stop
        }
    }
    catch {
        Write-Host ("清理临时目录失败：" + $_.Exception.Message)
    }
}
trap {
    try { Write-Host ("自测因异常终止：" + $_.Exception.Message) } catch { }
    Remove-SelfTestTemp
    exit 1
}

# 每次先清掉旧验证目录和旧主报告，避免旧报告残留造成误判。
if (-not (Test-Path -LiteralPath $reportsDir -PathType Container)) {
    New-Item -ItemType Directory -Path $reportsDir | Out-Null
}
if (Test-Path -LiteralPath $verifyDir) {
    Remove-Item -LiteralPath $verifyDir -Recurse -Force
}
if (Test-Path -LiteralPath $mainReport) {
    Remove-Item -LiteralPath $mainReport -Force
}
New-Item -ItemType Directory -Path $verifyDir | Out-Null

function Write-Utf8([string]$Path, [string]$Text) {
    [System.IO.File]::WriteAllText($Path, $Text, $utf8NoBom)
}

function Read-Text([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return "" }
    return [System.IO.File]::ReadAllText($Path, [System.Text.Encoding]::UTF8)
}

function Normalize-Report([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return "<缺少报告>" }
    $lines = Get-Content -LiteralPath $Path -Encoding UTF8 | Where-Object { $_ -notmatch '^检查时间：' }
    return ($lines -join "`n")
}

function Report-Has([string]$Path, [string]$Needle) {
    return (Read-Text $Path).Contains($Needle)
}

# 在 JSON 路线数组末尾追加一条路线；空数组 [] 时不加前导逗号，避免生成 [,{...}]。
function Add-RouteToJsonArray([string]$JsonText, [string]$RouteJson) {
    $trim = $JsonText.TrimEnd()
    if (-not $trim.EndsWith(']')) { return $null }
    $inner = $trim.Substring(0, $trim.Length - 1).TrimEnd()
    if ($inner.EndsWith('[')) { return $inner + $RouteJson + ']' }
    return $inner + ",`r`n" + $RouteJson + "`r`n]"
}

function Invoke-DotnetTool([string]$DllPath, [string]$LogName, [string[]]$ToolArgs) {
    $consoleFile = Join-Path $verifyDir ($LogName + '.console.txt')
    $oldEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = & dotnet $DllPath @ToolArgs 2>&1
        $code = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $oldEap
    }
    $text = ($output | ForEach-Object { "$_" }) -join "`r`n"
    Write-Utf8 $consoleFile ($text + "`r`n")
    return [pscustomobject]@{ Code = $code; Output = $text; ConsoleFile = $consoleFile }
}

function Invoke-Tool([string]$LogName, [string[]]$ToolArgs) {
    return Invoke-DotnetTool $dll $LogName $ToolArgs
}

function New-ExtractCopy([string]$Name) {
    $root = Join-Path $tmpDir ('extract-' + $Name)
    $nav = Join-Path $root 'csharp\WkAccess\BM\Navigation'
    New-Item -ItemType Directory -Path $nav -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\BM\Navigation\RouteFollower.cs') -Destination $nav
    Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\BM\Navigation\RouteFollower.Matching.cs') -Destination $nav
    Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\BM\Navigation\AreasData.cs') -Destination $nav
    Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\BM\Navigation\BundledPathReader.cs') -Destination $nav
    $toolDir = Join-Path $root 'tools\RouteCheck'
    New-Item -ItemType Directory -Path $toolDir -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $projectDir 'Extract-ModSources.ps1') -Destination $toolDir
    return [pscustomobject]@{
        Root = $root
        Rf = (Join-Path $nav 'RouteFollower.cs')
        Matching = (Join-Path $nav 'RouteFollower.Matching.cs')
        Areas = (Join-Path $nav 'AreasData.cs')
        Reader = (Join-Path $nav 'BundledPathReader.cs')
        Script = (Join-Path $toolDir 'Extract-ModSources.ps1')
    }
}

function Invoke-ExtractCopy($Copy) {
    $oldEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = & powershell -NoProfile -ExecutionPolicy Bypass -File $Copy.Script -RepoRoot $Copy.Root 2>&1
        $code = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $oldEap
    }
    $text = ($output | ForEach-Object { "$_" }) -join "`r`n"
    return [pscustomobject]@{ Code = $code; Output = $text }
}

function New-ChildSelfTestRepo([string]$Name) {
    $childRepo = Join-Path $tmpDir ('selftest-' + $Name + '-repo')
    $childTool = Join-Path $childRepo 'tools\RouteCheck'
    $childNav = Join-Path $childRepo 'csharp\WkAccess\BM\Navigation'
    New-Item -ItemType Directory -Path $childTool -Force | Out-Null
    New-Item -ItemType Directory -Path $childNav -Force | Out-Null
    Get-ChildItem -LiteralPath $projectDir -File | Copy-Item -Destination $childTool -Force
    Copy-Item -LiteralPath (Join-Path $projectDir 'Tests') -Destination $childTool -Recurse -Force
    Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\BM\Navigation\RouteFollower.cs') -Destination $childNav
    Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\BM\Navigation\RouteFollower.Matching.cs') -Destination $childNav
    Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\BM\Navigation\AreasData.cs') -Destination $childNav
    Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\BM\Navigation\BundledPathReader.cs') -Destination $childNav
    $childFormal = Join-Path $childRepo 'csharp\WkAccess\bundled-paths.json'
    Copy-Item -LiteralPath $formalData -Destination $childFormal
    & git -C $childRepo init -q | Out-Null
    return [pscustomobject]@{ Repo = $childRepo; Tool = $childTool; Formal = $childFormal }
}

function Invoke-ChildSelfTest([string]$LogName, $Child) {
    $oldEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $oldGuard = $env:ROUTECHECK_SELFTEST_CHILD
    $env:ROUTECHECK_SELFTEST_CHILD = '1'
    try {
        $output = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $Child.Tool 'Tests\run-self-tests.ps1') 2>&1
        $code = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $oldEap
        if ($null -eq $oldGuard) {
            Remove-Item Env:ROUTECHECK_SELFTEST_CHILD -ErrorAction SilentlyContinue
        }
        else {
            $env:ROUTECHECK_SELFTEST_CHILD = $oldGuard
        }
    }
    $text = ($output | ForEach-Object { "$_" }) -join "`r`n"
    Write-Utf8 (Join-Path $verifyDir ($LogName + '.console.txt')) ($text + "`r`n")
    $summary = Read-Text (Join-Path $Child.Tool 'reports\verification\verification-summary.txt')
    return [pscustomobject]@{ Code = $code; Output = $text; Summary = $summary }
}

$toolChecks = New-Object System.Collections.Generic.List[string]
$formalChecks = New-Object System.Collections.Generic.List[string]
$toolOk = $true
$formalOk = $true

function Add-ToolCheck([string]$Name, [bool]$Ok, [string]$Detail) {
    $script:toolOk = $script:toolOk -and $Ok
    $state = if ($Ok) { "通过" } else { "未通过" }
    $script:toolChecks.Add("$state：$Name。$Detail")
}

function Add-FormalCheck([string]$Name, [bool]$Ok, [string]$Detail) {
    $script:formalOk = $script:formalOk -and $Ok
    $state = if ($Ok) { "通过" } else { "未通过" }
    $script:formalChecks.Add("$state：$Name。$Detail")
}

function Write-Summary([string]$ExtraTail) {
    $finalOk = $script:toolOk -and $script:formalOk
    $header = @(
        "RouteCheck 验证记录",
        ("检查时间：" + (Get-Date).ToString('yyyy-MM-dd HH:mm:ss')),
        "仓库根目录：$repoRoot",
        "正式数据文件：$formalData",
        "工具构建与各次运行的控制台输出保存在本目录的 *.console.txt，报告保存在本目录的 *.txt。"
    )
    $body = @(
        "",
        "工具自身测试结果：",
        $(if ($script:toolChecks.Count -eq 0) { "  未执行" } else { $script:toolChecks -join "`r`n" }),
        "",
        "正式路线数据检查结果：",
        $(if ($script:formalChecks.Count -eq 0) { "  未执行" } else { $script:formalChecks -join "`r`n" }),
        "",
        ("工具自身测试状态：" + $(if ($script:toolOk) { "通过" } else { "未通过" })),
        ("正式路线数据检查状态：" + $(if ($script:formalOk) { "通过（没有新增异常，且不是工具执行失败）" } else { "未通过（存在新增异常或工具执行失败，或尚未运行）" })),
        ("最终验收状态：" + $(if ($finalOk) { "通过" } else { "不通过" })),
        ("本脚本自身退出状态：" + $(if ($finalOk) { "0" } else { "1" }))
    )
    $summary = ($header -join "`r`n") + "`r`n" + ($body -join "`r`n") + "`r`n"
    if (-not [string]::IsNullOrEmpty($ExtraTail)) { $summary += "`r`n$ExtraTail`r`n" }
    Write-Utf8 (Join-Path $verifyDir 'verification-summary.txt') $summary
    Write-Host $summary
    return $finalOk
}

# ── 0. 构建（同时验证源码提取）────────────────────────────────────────
$oldEap = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
try {
    $buildOutput = & dotnet build (Join-Path $projectDir 'RouteCheck.csproj') -c Release --nologo -v minimal 2>&1
    $buildCode = $LASTEXITCODE
}
finally {
    $ErrorActionPreference = $oldEap
}
$buildText = ($buildOutput | ForEach-Object { "$_" }) -join "`r`n"
Write-Utf8 (Join-Path $verifyDir '00-build.console.txt') ($buildText + "`r`n")
Add-ToolCheck "源码提取与编译" ($buildCode -eq 0 -and (Test-Path -LiteralPath $dll) -and $buildText.Contains("源码提取成功")) "退出状态 $buildCode，构建日志 00-build.console.txt"
if ($buildCode -ne 0 -or -not (Test-Path -LiteralPath $dll)) {
    Add-ToolCheck "工具自身验证无法继续" $false "构建失败或找不到 RouteCheck.dll"
    Add-FormalCheck "正式路线数据检查" $false "因构建失败未执行"
    $null = Write-Summary ""
    Remove-SelfTestTemp
    exit 1
}

# ── 准备：正式数据哈希、git 状态、游戏进程 ─────────────────────────────
$dataHashBefore = (Get-FileHash -LiteralPath $formalData -Algorithm SHA256).Hash
$gitBefore = (& git -C $repoRoot status --porcelain -- csharp/WkAccess 2>&1 | ForEach-Object { "$_" }) -join "`n"
$gameProcs = @(Get-Process -ErrorAction SilentlyContinue | Where-Object {
    $_.ProcessName -match '^(b1-Win64-Shipping|BlackMythWukong)'
})
$gameRunning = $gameProcs.Count -gt 0

# ── 1. 使用当前正式路线数据运行两次 ───────────────────────────────────
$report1 = Join-Path $verifyDir '01-正式数据-第一次.txt'
$report2 = Join-Path $verifyDir '01-正式数据-第二次.txt'
$r1 = Invoke-Tool '01-正式数据-第一次' @('--out', $report1)
$r2 = Invoke-Tool '01-正式数据-第二次' @('--out', $report2)
Add-ToolCheck "使用当前正式路线数据运行" (($r1.Code -ne 4) -and (Test-Path -LiteralPath $report1)) "第一次退出状态 $($r1.Code)，已生成报告 01-正式数据-第一次.txt"
Add-ToolCheck "连续运行两次结果一致（忽略检查时间）" ((Normalize-Report $report1) -eq (Normalize-Report $report2)) "两次报告除「检查时间」外的内容相同"
Add-ToolCheck "正式数据报告包含正向/反向/单向/边界检查" ((Report-Has $report1 "三、正向端点匹配") -and (Report-Has $report1 "四、反向端点匹配") -and (Report-Has $report1 "五、单向路线限制") -and (Report-Has $report1 "六、高度差与边界条件")) "报告章节齐全"
if (Test-Path -LiteralPath $report1) { Copy-Item -LiteralPath $report1 -Destination $mainReport -Force }

$knownDoc = ConvertFrom-Json -InputObject (Read-Text $knownIssuesFile)
$knownRouteIssues = @($knownDoc.issues | Where-Object { $_.type -eq 'route-not-loaded' })
$knownIssueCount = $knownRouteIssues.Count
if ($knownIssueCount -eq 0) {
    Add-FormalCheck "已知问题清单非空" $false "known-issues.json 中没有 route-not-loaded 条目，无法核对已知问题识别"
}
foreach ($ki in $knownRouteIssues) {
    $ok = Report-Has $report1 ("状态：已知问题（" + $ki.id + "）")
    if ($ki.map) { $ok = $ok -and (Report-Has $report1 ([string]$ki.map)) }
    foreach ($kw in @($ki.noteContains)) {
        if ($kw) { $ok = $ok -and (Report-Has $report1 ([string]$kw)) }
    }
    Add-FormalCheck ("识别已知未加载路线 " + $ki.id) $ok "按 known-issues.json 的地图、路线名称关键词与已知状态标识核对"
}
$formalDataHealthy = ($r1.Code -eq 0) -or ($r1.Code -eq 2)
Add-FormalCheck "正式路线数据检查无新增异常且非工具失败" $formalDataHealthy "正式数据检查退出状态 $($r1.Code)；0=通过，2=仅有已知异常或警告，3=发现新增异常，4=工具执行失败"

# ── 2. 临时测试数据：缺失坐标 ─────────────────────────────────────────
$missingJson = @'
[
  {"map":"/Game/RouteCheckTests/Missing/Missing_PersistentLevel","note":"缺失坐标测试路线","from":{"x":1000,"y":2000},"to":{"x":4000,"y":2000,"z":0},"points":[{"x":1000,"y":2000,"z":0},{"x":2500,"y":2000,"z":0},{"x":4000,"y":2000,"z":0}]}
]
'@
$missingFile = Join-Path $tmpDir 'missing-coordinates.json'
$missingReport = Join-Path $verifyDir '02-缺失坐标.txt'
Write-Utf8 $missingFile $missingJson
$rMissing = Invoke-Tool '02-缺失坐标' @('--data', $missingFile, '--out', $missingReport)
Add-ToolCheck "临时数据模拟缺失坐标" ($rMissing.Code -eq 3 -and (Report-Has $missingReport "缺少 z 坐标") -and (Report-Has $missingReport "新增异常")) "退出状态 $($rMissing.Code)，报告包含「缺少 z 坐标」与「新增异常」"

# ── 3. 临时测试数据：错误的单向路线（过短，反向会绕过单向限制）────────
$onewayJson = @'
[
  {"map":"/Game/RouteCheckTests/OneWay/OneWay_PersistentLevel","note":"错误的单向短路线测试（约3米，低于动态端点闸门）","oneway":true,"from":{"x":0,"y":0,"z":0},"to":{"x":300,"y":0,"z":0},"points":[{"x":0,"y":0,"z":0},{"x":150,"y":0,"z":0},{"x":300,"y":0,"z":0}]}
]
'@
$onewayFile = Join-Path $tmpDir 'wrong-oneway.json'
$onewayReport = Join-Path $verifyDir '03-错误单向路线.txt'
Write-Utf8 $onewayFile $onewayJson
$rOneway = Invoke-Tool '03-错误单向路线' @('--data', $onewayFile, '--out', $onewayReport)
Add-ToolCheck "临时数据模拟错误的单向路线" ($rOneway.Code -eq 3 -and (Report-Has $onewayReport "单向限制未生效")) "退出状态 $($rOneway.Code)，报告包含「单向限制未生效」"

# ── 4. 存在其他合法返回路线时不得误判为单向失效 ──────────────────────
$legalJson = @'
[
  {"map":"/Game/RouteCheckTests/LegalReturn/LegalReturn_PersistentLevel","note":"合法返回路线测试：去程单向","oneway":true,"from":{"x":0,"y":0,"z":0},"to":{"x":50000,"y":0,"z":0},"points":[{"x":0,"y":0,"z":0},{"x":25000,"y":0,"z":0},{"x":50000,"y":0,"z":0}]},
  {"map":"/Game/RouteCheckTests/LegalReturn/LegalReturn_PersistentLevel","note":"合法返回路线测试：回程单向","oneway":true,"from":{"x":50000,"y":0,"z":0},"to":{"x":0,"y":0,"z":0},"points":[{"x":50000,"y":0,"z":0},{"x":25000,"y":0,"z":0},{"x":0,"y":0,"z":0}]}
]
'@
$legalFile = Join-Path $tmpDir 'legal-return.json'
$legalReport = Join-Path $verifyDir '04-合法返回路线.txt'
Write-Utf8 $legalFile $legalJson
$rLegal = Invoke-Tool '04-合法返回路线' @('--data', $legalFile, '--out', $legalReport)
Add-ToolCheck "其他合法返回路线单独记录且不误判" ($rLegal.Code -eq 0 -and (Report-Has $legalReport "同地图合法返回路线") -and (Report-Has $legalReport "命中其他合法返回路线 2 条")) "退出状态 $($rLegal.Code)，报告记录 2 条同地图合法返回路线"

# ── 5. 临时测试数据：高度超限的折线首尾 ───────────────────────────────
$heightJson = @'
[
  {"map":"/Game/RouteCheckTests/Height/Height_PersistentLevel","note":"高度超限测试路线：首点比起点高6米","from":{"x":0,"y":0,"z":0},"to":{"x":6000,"y":0,"z":0},"points":[{"x":0,"y":0,"z":600},{"x":3000,"y":0,"z":600},{"x":6000,"y":0,"z":0}]}
]
'@
$heightFile = Join-Path $tmpDir 'height-overlimit.json'
$heightReport = Join-Path $verifyDir '05-高度超限.txt'
Write-Utf8 $heightFile $heightJson
$rHeight = Invoke-Tool '05-高度超限' @('--data', $heightFile, '--out', $heightReport)
Add-ToolCheck "临时数据模拟高度超限" ($rHeight.Code -eq 2 -and (Report-Has $heightReport "起终点与折线首尾明显偏离") -and (Report-Has $heightReport "高差 600")) "退出状态 $($rHeight.Code)，报告包含首点高差 600 厘米的警告"

# ── 6. 临时测试数据：文件损坏 ─────────────────────────────────────────
$corruptFile = Join-Path $tmpDir 'corrupt.json'
$corruptReport = Join-Path $verifyDir '06-文件损坏.txt'
Write-Utf8 $corruptFile '[{"map": "broken"'
$rCorrupt = Invoke-Tool '06-文件损坏' @('--data', $corruptFile, '--out', $corruptReport)
Add-ToolCheck "临时数据模拟文件损坏" ($rCorrupt.Code -eq 4 -and (Report-Has $corruptReport "工具执行失败") -and ($rCorrupt.Output -match '不是合法的 JSON')) "退出状态 $($rCorrupt.Code)，报告与错误输出明确写明 JSON 无法解析"

# ── 7. 空路线库与“原始非空但一条也没加载”必须报异常 ─────────────────
$emptyFile = Join-Path $tmpDir 'empty-library.json'
$emptyReport = Join-Path $verifyDir '07-空路线库.txt'
Write-Utf8 $emptyFile '[]'
$rEmpty = Invoke-Tool '07-空路线库' @('--data', $emptyFile, '--out', $emptyReport)
Add-ToolCheck "原始路线数量为零时明确报异常" ($rEmpty.Code -eq 3 -and (Report-Has $emptyReport "原始路线文件是空数组（0 条）") -and (Report-Has $emptyReport "新增异常")) "退出状态 $($rEmpty.Code)，报告包含空数组异常且不是通过状态"

$noLoadJson = @'
[
  {"map":"/Game/RouteCheckTests/NoLoad/NoLoad_PersistentLevel","note":"原始非空但无法加载的测试路线：同坐标站点","from":{"x":0,"y":0,"z":0},"to":{"x":0,"y":0,"z":0},"points":[{"x":0,"y":0,"z":0},{"x":1000,"y":0,"z":0}]}
]
'@
$noLoadFile = Join-Path $tmpDir 'nonempty-but-not-loaded.json'
$noLoadReport = Join-Path $verifyDir '08-原始非空但加载为零.txt'
Write-Utf8 $noLoadFile $noLoadJson
$rNoLoad = Invoke-Tool '08-原始非空但加载为零' @('--data', $noLoadFile, '--out', $noLoadReport)
Add-ToolCheck "原始路线非空但实际加载为零时明确报异常" ($rNoLoad.Code -eq 3 -and (Report-Has $noLoadReport "原始路线有 1 条，但模组实际加载 0 条") -and (Report-Has $noLoadReport "新增异常")) "退出状态 $($rNoLoad.Code)，报告包含「实际加载 0 条」异常且不是通过状态"

# ── 8. 正式数据临时副本注入一条新增错误 ──────────────────────────────
$formalText = Read-Text $formalData
$trimmedFormal = $formalText.TrimEnd()
if (-not $trimmedFormal.EndsWith(']')) {
    Add-ToolCheck "构造正式数据临时副本（注入新增错误）" $false "正式数据文件不以 ] 结尾，无法构造副本"
}
else {
    $injectedRoute = '{"map":"/Game/RouteCheckTests/FormalCopy/FormalCopy_PersistentLevel","note":"正式数据副本新增错误测试：缺少起点 z 坐标","from":{"x":12345,"y":6789},"to":{"x":22345,"y":6789,"z":0},"points":[{"x":12345,"y":6789,"z":0},{"x":17345,"y":6789,"z":0},{"x":22345,"y":6789,"z":0}]}'
    $injectedJson = Add-RouteToJsonArray $formalText $injectedRoute
    if ($null -eq $injectedJson) {
        Add-ToolCheck "构造正式数据临时副本（注入新增错误）" $false "正式数据文件不以 ] 结尾，无法构造副本；实际读取长度 $($formalText.Length)"
    }
    else {
        $injectedFile = Join-Path $tmpDir 'formal-copy-with-new-error.json'
        $injectedReport = Join-Path $verifyDir '09-正式副本注入新增错误.txt'
        Write-Utf8 $injectedFile $injectedJson
        $rInjected = Invoke-Tool '09-正式副本注入新增错误' @('--data', $injectedFile, '--out', $injectedReport)
        $hasMissingZ = Report-Has $injectedReport "缺少 z 坐标"
        $hasNew = Report-Has $injectedReport "新增异常"
        Add-ToolCheck "正式数据临时副本出现新增错误时能检出" ($rInjected.Code -eq 3 -and $hasMissingZ -and $hasNew) "退出状态 $($rInjected.Code)，报告含缺少z坐标=$hasMissingZ，含新增异常=$hasNew"
    }
}

# ── 9. 已知异常与新增异常混合统计（完全自造临时数据，不依赖正式数据健康）──
$mixedDataJson = @'
[
  {"map":"/Game/RouteCheckTests/Mixed/Mixed_PersistentLevel","note":"自测已知路线：同时含已知加载问题和新增坐标缺失","from":{"x":1000,"y":2000,"z":0},"to":{"x":1000,"y":2000,"z":0},"points":[{"x":1000,"y":2000,"z":0},{"x":1000,"y":2000}]},
  {"map":"/Game/RouteCheckTests/Mixed/Mixed_PersistentLevel","note":"混合测试的合法对照路线","from":{"x":0,"y":0,"z":0},"to":{"x":2000,"y":0,"z":0},"points":[{"x":0,"y":0,"z":0},{"x":1000,"y":0,"z":0},{"x":2000,"y":0,"z":0}]}
]
'@
$mixedKnownJson = @'
{
  "issues": [
    {"id":"self-test-known-mixed","type":"route-not-loaded","map":"/Game/RouteCheckTests/Mixed/Mixed_PersistentLevel","from":{"x":1000,"y":2000,"z":0},"to":{"x":1000,"y":2000,"z":0},"pointCount":2,"noteContains":["自测已知路线"]}
  ]
}
'@
$mixedDataFile = Join-Path $tmpDir 'mixed-self-made.json'
$mixedKnownFile = Join-Path $tmpDir 'mixed-self-made-known.json'
$mixedReport = Join-Path $verifyDir '10-已知与新增混合统计.txt'
Write-Utf8 $mixedDataFile $mixedDataJson
Write-Utf8 $mixedKnownFile $mixedKnownJson
$rMixed = Invoke-Tool '10-已知与新增混合统计' @('--data', $mixedDataFile, '--known', $mixedKnownFile, '--out', $mixedReport)
$mixedOk = ($rMixed.Code -eq 3) -and (Report-Has $mixedReport "问题条目共 2 条（已知 1 条、新增 1 条）") -and (Report-Has $mixedReport "含已知问题 1 条、含新增问题 1 条") -and (Report-Has $mixedReport "同时存在新增问题") -and (Report-Has $mixedReport "缺少 z 坐标") -and (Report-Has $mixedReport "self-test-known-mixed")
Add-ToolCheck "同一条路线同时含已知问题和新增问题时的统计" $mixedOk "退出状态 $($rMixed.Code)，使用自造临时路线与临时已知清单，问题条目与涉及路线分别统计且可重叠"

# ── 10. 跨地图路线身份识别 ────────────────────────────────────────────
$crossMapJson = @'
[
  {"map":"/Game/RouteCheckTests/CrossMapA/CrossMapA_PersistentLevel","note":"跨地图测试：地图A去程单向","oneway":true,"from":{"x":0,"y":0,"z":0},"to":{"x":50000,"y":0,"z":0},"points":[{"x":0,"y":0,"z":0},{"x":25000,"y":0,"z":0},{"x":50000,"y":0,"z":0}]},
  {"map":"/Game/RouteCheckTests/CrossMapB/CrossMapB_PersistentLevel","note":"跨地图测试：地图B几何相同路线","from":{"x":50000,"y":0,"z":0},"to":{"x":0,"y":0,"z":0},"points":[{"x":50000,"y":0,"z":0},{"x":25000,"y":0,"z":0},{"x":0,"y":0,"z":0}]},
  {"map":"/Game/RouteCheckTests/CrossMapA/CrossMapA_PersistentLevel","note":"跨地图测试：地图A回程双向","from":{"x":50000,"y":0,"z":0},"to":{"x":0,"y":0,"z":0},"points":[{"x":50000,"y":0,"z":0},{"x":25000,"y":0,"z":0},{"x":0,"y":0,"z":0}]}
]
'@
$crossMapFile = Join-Path $tmpDir 'cross-map-identity.json'
$crossMapReport = Join-Path $verifyDir '11-跨地图路线身份.txt'
Write-Utf8 $crossMapFile $crossMapJson
$rCrossMap = Invoke-Tool '11-跨地图路线身份' @('--data', $crossMapFile, '--out', $crossMapReport)
Add-ToolCheck "不同地图相同几何路线不会认错身份" ($rCrossMap.Code -eq 0 -and (Report-Has $crossMapReport "第 1 条单向路线反向请求命中第 3 条路线") -and (-not (Report-Has $crossMapReport "命中第 2 条路线"))) "退出状态 $($rCrossMap.Code)，同地图合法返回路线是第 3 条而不是地图B的第 2 条"

# 同地图多条候选几何完全相同时，不能随便挑第一条，必须明确“无法唯一确定”。
$ambiguousJson = @'
[
  {"map":"/Game/RouteCheckTests/Ambiguous/Ambiguous_PersistentLevel","note":"歧义测试：去程单向","oneway":true,"from":{"x":0,"y":0,"z":0},"to":{"x":50000,"y":0,"z":0},"points":[{"x":0,"y":0,"z":0},{"x":25000,"y":0,"z":0},{"x":50000,"y":0,"z":0}]},
  {"map":"/Game/RouteCheckTests/Ambiguous/Ambiguous_PersistentLevel","note":"歧义测试：回程候选一","from":{"x":50000,"y":0,"z":0},"to":{"x":0,"y":0,"z":0},"points":[{"x":50000,"y":0,"z":0},{"x":25000,"y":0,"z":0},{"x":0,"y":0,"z":0}]},
  {"map":"/Game/RouteCheckTests/Ambiguous/Ambiguous_PersistentLevel","note":"歧义测试：回程候选二（与候选一几何完全相同）","from":{"x":50000,"y":0,"z":0},"to":{"x":0,"y":0,"z":0},"points":[{"x":50000,"y":0,"z":0},{"x":25000,"y":0,"z":0},{"x":0,"y":0,"z":0}]}
]
'@
$ambiguousFile = Join-Path $tmpDir 'ambiguous-same-map.json'
$ambiguousReport = Join-Path $verifyDir '11b-同地图多条候选.txt'
Write-Utf8 $ambiguousFile $ambiguousJson
$rAmbiguous = Invoke-Tool '11b-同地图多条候选' @('--data', $ambiguousFile, '--out', $ambiguousReport)
Add-ToolCheck "同地图多条候选无法唯一确定时明确记录" ($rAmbiguous.Code -eq 3 -and (Report-Has $ambiguousReport "无法唯一确定")) "退出状态 $($rAmbiguous.Code)，报告明确记录无法唯一确定而不是随意选取第一条"

# 同地图重复的单向去程候选不能被 TryCacheRoute 在反向下返回，不能制造歧义；应识别唯一的合法回程。
$onewayDuplicateJson = @'
[
  {"map":"/Game/RouteCheckTests/OneWayDup/OneWayDup_PersistentLevel","note":"重复单向去程测试：去程一","oneway":true,"from":{"x":0,"y":0,"z":0},"to":{"x":50000,"y":0,"z":0},"points":[{"x":0,"y":0,"z":0},{"x":25000,"y":0,"z":0},{"x":50000,"y":0,"z":0}]},
  {"map":"/Game/RouteCheckTests/OneWayDup/OneWayDup_PersistentLevel","note":"重复单向去程测试：去程二（与去程一完全相同）","oneway":true,"from":{"x":0,"y":0,"z":0},"to":{"x":50000,"y":0,"z":0},"points":[{"x":0,"y":0,"z":0},{"x":25000,"y":0,"z":0},{"x":50000,"y":0,"z":0}]},
  {"map":"/Game/RouteCheckTests/OneWayDup/OneWayDup_PersistentLevel","note":"重复单向去程测试：唯一合法双向回程","from":{"x":50000,"y":0,"z":0},"to":{"x":0,"y":0,"z":0},"points":[{"x":50000,"y":0,"z":0},{"x":25000,"y":0,"z":0},{"x":0,"y":0,"z":0}]}
]
'@
$onewayDuplicateFile = Join-Path $tmpDir 'oneway-duplicate-no-ambiguity.json'
$onewayDuplicateReport = Join-Path $verifyDir '11c-重复单向候选不制造歧义.txt'
Write-Utf8 $onewayDuplicateFile $onewayDuplicateJson
$rOnewayDuplicate = Invoke-Tool '11c-重复单向候选不制造歧义' @('--data', $onewayDuplicateFile, '--out', $onewayDuplicateReport)
Add-ToolCheck "重复的单向去程候选不会制造反向歧义" ($rOnewayDuplicate.Code -eq 2 -and (Report-Has $onewayDuplicateReport "第 1 条单向路线反向请求命中第 3 条路线") -and (Report-Has $onewayDuplicateReport "第 2 条单向路线反向请求命中第 3 条路线") -and (-not (Report-Has $onewayDuplicateReport "无法唯一确定")) -and (Report-Has $onewayDuplicateReport "完全重复")) "退出状态 $($rOnewayDuplicate.Code)（重复路线警告使退出状态为 2），第 3 条被识别为唯一合法返回路线且没有“无法唯一确定”"

# 同地图双向路线共享完全相同的路径点，但端点相差 30 厘米：不能只看路径点就判命中本条。
$differentEndpointsJson = @'
[
  {"map":"A","note":"AFalse","from":{"x":1000,"y":350,"z":32},"to":{"x":31000,"y":350,"z":32},"points":[{"x":1000,"y":350,"z":32},{"x":16000,"y":840,"z":32},{"x":31000,"y":350,"z":32}],"oneway":false},
  {"map":"A","note":"independent endpoints","from":{"x":1030,"y":350,"z":32},"to":{"x":31030,"y":350,"z":32},"points":[{"x":1000,"y":350,"z":32},{"x":16000,"y":840,"z":32},{"x":31000,"y":350,"z":32}],"oneway":false}
]
'@
$differentEndpointsSwappedJson = @'
[
  {"map":"A","note":"independent endpoints","from":{"x":1030,"y":350,"z":32},"to":{"x":31030,"y":350,"z":32},"points":[{"x":1000,"y":350,"z":32},{"x":16000,"y":840,"z":32},{"x":31000,"y":350,"z":32}],"oneway":false},
  {"map":"A","note":"AFalse","from":{"x":1000,"y":350,"z":32},"to":{"x":31000,"y":350,"z":32},"points":[{"x":1000,"y":350,"z":32},{"x":16000,"y":840,"z":32},{"x":31000,"y":350,"z":32}],"oneway":false}
]
'@
$differentEndpointsFile = Join-Path $tmpDir 'different-endpoints.json'
$differentEndpointsSwappedFile = Join-Path $tmpDir 'different-endpoints-swapped.json'
$differentEndpointsReport = Join-Path $verifyDir '11d-共享路径点不同端点.txt'
$differentEndpointsSwappedReport = Join-Path $verifyDir '11e-共享路径点不同端点-交换顺序.txt'
Write-Utf8 $differentEndpointsFile $differentEndpointsJson
Write-Utf8 $differentEndpointsSwappedFile $differentEndpointsSwappedJson
$rDifferent = Invoke-Tool '11d-共享路径点不同端点' @('--data', $differentEndpointsFile, '--out', $differentEndpointsReport)
Add-ToolCheck "共享路径点但端点不同时识别未命中预期路线" ($rDifferent.Code -eq 3 -and (Report-Has $differentEndpointsReport "正向端点匹配 第2条：匹配到其他路线 第1条") -and (Report-Has $differentEndpointsReport "反向端点匹配 第2条：匹配到其他路线 第1条")) "退出状态 $($rDifferent.Code)，正向/反向均报告第 2 条未命中、实际选中第 1 条"
$rDifferentSwapped = Invoke-Tool '11e-共享路径点不同端点-交换顺序' @('--data', $differentEndpointsSwappedFile, '--out', $differentEndpointsSwappedReport)
Add-ToolCheck "交换顺序后仍识别未命中预期路线" ($rDifferentSwapped.Code -eq 3 -and (Report-Has $differentEndpointsSwappedReport "正向端点匹配 第2条：匹配到其他路线 第1条") -and (Report-Has $differentEndpointsSwappedReport "反向端点匹配 第2条：匹配到其他路线 第1条")) "退出状态 $($rDifferentSwapped.Code)，交换顺序后实际选中的仍是文件第一条"

# ── 11. 输出路径保护（成功报告与失败报告写入路径）────────────────────
$guardData = Join-Path $tmpDir 'guard-data.json'
Write-Utf8 $guardData '[{"map":"/Game/RouteCheckTests/Guard/Guard_PersistentLevel","note":"输出路径保护测试","from":{"x":0,"y":0,"z":0},"to":{"x":2000,"y":0,"z":0},"points":[{"x":0,"y":0,"z":0},{"x":1000,"y":0,"z":0},{"x":2000,"y":0,"z":0}]}]'
$guardHash = (Get-FileHash -LiteralPath $guardData -Algorithm SHA256).Hash
$rOutData = Invoke-Tool '12-输出与输入相同' @('--data', $guardData, '--out', $guardData)
$guardHashAfter = (Get-FileHash -LiteralPath $guardData -Algorithm SHA256).Hash
Add-ToolCheck "输出文件不得与路线输入文件相同" ($rOutData.Code -eq 4 -and $guardHash -eq $guardHashAfter -and $rOutData.Output.Contains("输出文件与路线输入文件相同")) "退出状态 $($rOutData.Code)，拒绝写入且输入文件哈希不变"

$guardKnown = Join-Path $tmpDir 'guard-known.json'
Copy-Item -LiteralPath $knownIssuesFile -Destination $guardKnown -Force
$knownHash = (Get-FileHash -LiteralPath $guardKnown -Algorithm SHA256).Hash
$rOutKnown = Invoke-Tool '13-输出与已知清单相同' @('--data', $guardData, '--known', $guardKnown, '--out', $guardKnown)
$knownHashAfter = (Get-FileHash -LiteralPath $guardKnown -Algorithm SHA256).Hash
Add-ToolCheck "输出文件不得与已知问题清单相同" ($rOutKnown.Code -eq 4 -and $knownHash -eq $knownHashAfter -and $rOutKnown.Output.Contains("输出文件与已知问题清单相同")) "退出状态 $($rOutKnown.Code)，拒绝写入且清单哈希不变"

$subDir = Join-Path $tmpDir 'guard-sub'
New-Item -ItemType Directory -Path $subDir -Force | Out-Null
$dotDotOut = Join-Path $tmpDir 'guard-sub\..\guard-data.json'
$rDotDot = Invoke-Tool '14-含目录跳转的输出路径' @('--data', $guardData, '--out', $dotDotOut)
$hashAfterDotDot = (Get-FileHash -LiteralPath $guardData -Algorithm SHA256).Hash
Add-ToolCheck "输出路径经目录跳转仍识别为输入文件" ($rDotDot.Code -eq 4 -and $hashAfterDotDot -eq $guardHash -and $rDotDot.Output.Contains("输出文件与路线输入文件相同")) "退出状态 $($rDotDot.Code)，输入文件哈希不变"

$junctionTarget = Join-Path $tmpDir 'guard-junction-target'
New-Item -ItemType Directory -Path $junctionTarget -Force | Out-Null
$junctionData = Join-Path $junctionTarget 'guard-data.json'
Copy-Item -LiteralPath $guardData -Destination $junctionData -Force
$junction = Join-Path $tmpDir 'guard-junction'
New-Item -ItemType Junction -Path $junction -Target $junctionTarget | Out-Null
$junctionHash = (Get-FileHash -LiteralPath $junctionData -Algorithm SHA256).Hash
$rJunction = Invoke-Tool '15-目录联接别名' @('--data', $junctionData, '--out', (Join-Path $junction 'guard-data.json'))
$junctionHashAfter = (Get-FileHash -LiteralPath $junctionData -Algorithm SHA256).Hash
Add-ToolCheck "输出路径经目录联接别名仍识别为输入文件" ($rJunction.Code -eq 4 -and $junctionHash -eq $junctionHashAfter -and $rJunction.Output.Contains("输出文件与路线输入文件相同")) "退出状态 $($rJunction.Code)，输入文件哈希不变"

$hardLink = Join-Path $tmpDir 'guard-hardlink.json'
New-Item -ItemType HardLink -Path $hardLink -Target $guardData | Out-Null
$hardHash = (Get-FileHash -LiteralPath $guardData -Algorithm SHA256).Hash
$rHard = Invoke-Tool '16-已有文件硬链接别名' @('--data', $guardData, '--out', $hardLink)
$hardHashAfter = (Get-FileHash -LiteralPath $guardData -Algorithm SHA256).Hash
Add-ToolCheck "输出路径是已有文件的硬链接别名时仍拒绝" ($rHard.Code -eq 4 -and $hardHash -eq $hardHashAfter -and $rHard.Output.Contains("输出文件与路线输入文件相同")) "退出状态 $($rHard.Code)，输入文件哈希不变"

# 用临时 fake 仓库验证“禁止向正式模组源码/数据目录输出报告”，不触碰真实正式目录。
$fakeRoot = Join-Path $tmpDir 'guard-repo'
$fakeNav = Join-Path $fakeRoot 'csharp\WkAccess\BM\Navigation'
New-Item -ItemType Directory -Path $fakeNav -Force | Out-Null
Copy-Item -LiteralPath $formalData -Destination (Join-Path $fakeRoot 'csharp\WkAccess\bundled-paths.json')
Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\BM\Navigation\RouteFollower.cs') -Destination $fakeNav
Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\BM\Navigation\RouteFollower.Matching.cs') -Destination $fakeNav
Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\BM\Navigation\AreasData.cs') -Destination $fakeNav
Copy-Item -LiteralPath (Join-Path $repoRoot 'csharp\WkAccess\BM\Navigation\BundledPathReader.cs') -Destination $fakeNav
$fakeTool = Join-Path $fakeRoot 'tools\RouteCheck'
New-Item -ItemType Directory -Path $fakeTool -Force | Out-Null
Copy-Item -LiteralPath $knownIssuesFile -Destination $fakeTool
$fakeBin = Join-Path $fakeTool 'bin\Release\net8.0'
New-Item -ItemType Directory -Path $fakeBin -Force | Out-Null
Copy-Item -Path (Join-Path $projectDir 'bin\Release\net8.0\*') -Destination $fakeBin -Recurse -Force
$fakeDll = Join-Path $fakeBin 'RouteCheck.dll'
$protectedOut = Join-Path $fakeRoot 'csharp\WkAccess\should-not-write.txt'
$rProtected = Invoke-DotnetTool $fakeDll '17-输出进受保护目录' @('--out', $protectedOut)
Add-ToolCheck "禁止向正式模组源码/数据目录输出报告" ($rProtected.Code -eq 4 -and (-not (Test-Path -LiteralPath $protectedOut)) -and $rProtected.Output.Contains("正式模组源码/数据目录")) "退出状态 $($rProtected.Code)，未在受保护目录创建文件"

$protectedLink = Join-Path $tmpDir 'guard-protected-link'
New-Item -ItemType Junction -Path $protectedLink -Target (Join-Path $fakeRoot 'csharp\WkAccess') | Out-Null
$rProtectedLink = Invoke-DotnetTool $fakeDll '18-经联接输出进受保护目录' @('--out', (Join-Path $protectedLink 'should-not-write.txt'))
Add-ToolCheck "经目录联接指向受保护目录时仍拒绝输出" ($rProtectedLink.Code -eq 4 -and (-not (Test-Path -LiteralPath (Join-Path $fakeRoot 'csharp\WkAccess\should-not-write.txt'))) -and $rProtectedLink.Output.Contains("正式模组源码/数据目录")) "退出状态 $($rProtectedLink.Code)，未在受保护目录创建文件"

# 受保护目录里已存在的文件：经目录联接输出、以及仓库外硬链接输出，都必须拒绝且哈希不变。
$protectedExisting = Join-Path $fakeRoot 'csharp\WkAccess\existing-protected-file.txt'
Write-Utf8 $protectedExisting "protected original content`r`n"
$protectedExistingHash = (Get-FileHash -LiteralPath $protectedExisting -Algorithm SHA256).Hash
$rProtectedExisting = Invoke-DotnetTool $fakeDll '18b-经联接覆盖受保护已有文件' @('--out', (Join-Path $protectedLink 'existing-protected-file.txt'))
$protectedExistingHashAfter = (Get-FileHash -LiteralPath $protectedExisting -Algorithm SHA256).Hash
Add-ToolCheck "经目录联接输出到受保护目录内已有文件时拒绝" ($rProtectedExisting.Code -eq 4 -and $protectedExistingHash -eq $protectedExistingHashAfter -and $rProtectedExisting.Output.Contains("正式模组源码/数据目录")) "退出状态 $($rProtectedExisting.Code)，受保护文件哈希不变"

$protectedHardLink = Join-Path $tmpDir 'outside-hardlink-to-protected.txt'
New-Item -ItemType HardLink -Path $protectedHardLink -Target $protectedExisting | Out-Null
$rProtectedHardLink = Invoke-DotnetTool $fakeDll '18c-仓库外硬链接覆盖受保护文件' @('--out', $protectedHardLink)
$protectedExistingHashAfterHard = (Get-FileHash -LiteralPath $protectedExisting -Algorithm SHA256).Hash
Add-ToolCheck "仓库外硬链接指向受保护目录已有文件时拒绝" ($rProtectedHardLink.Code -eq 4 -and $protectedExistingHash -eq $protectedExistingHashAfterHard -and $rProtectedHardLink.Output.Contains("硬链接")) "退出状态 $($rProtectedHardLink.Code)，受保护文件哈希不变"

# 失败报告写入路径同样受保护：损坏数据且 --out 与输入相同，必须先报冲突而不是覆盖。
$corruptGuard = Join-Path $tmpDir 'corrupt-guard.json'
$corruptGuardReport = $corruptGuard
Write-Utf8 $corruptGuard '[{"map": "broken"'
$corruptGuardHash = (Get-FileHash -LiteralPath $corruptGuard -Algorithm SHA256).Hash
$rCorruptGuard = Invoke-Tool '19-失败报告不覆盖输入' @('--data', $corruptGuard, '--out', $corruptGuardReport)
$corruptGuardHashAfter = (Get-FileHash -LiteralPath $corruptGuard -Algorithm SHA256).Hash
Add-ToolCheck "失败报告路径也受输出冲突保护" ($rCorruptGuard.Code -eq 4 -and $corruptGuardHash -eq $corruptGuardHashAfter -and $rCorruptGuard.Output.Contains("输出文件与路线输入文件相同")) "退出状态 $($rCorruptGuard.Code)，损坏输入未被失败报告覆盖"

# ── 12. 加载入口加载逻辑校验（临时副本）──────────────────────────────
$copyRename = New-ExtractCopy 'signature-rename'
$rfText = Read-Text $copyRename.Rf
$rfText = $rfText.Replace('static List<CachedPath> ParsePathFile(string filePath)', 'static List<CachedPath> ParsePathFileRenamed(string filePath)')
Write-Utf8 $copyRename.Rf $rfText
$eRename = Invoke-ExtractCopy $copyRename
Write-Utf8 (Join-Path $verifyDir '20-提取-签名改名.console.txt') ($eRename.Output + "`r`n")
Add-ToolCheck "源码签名变化时提取器明确报错" ($eRename.Code -ne 0 -and $eRename.Output.Contains("源码提取失败") -and $eRename.Output.Contains("ParsePathFile")) "退出状态 $($eRename.Code)，错误信息指出找不到 ParsePathFile 签名"

$copyNoCall = New-ExtractCopy 'load-no-call'
$rfText = Read-Text $copyNoCall.Rf
$rfText = $rfText.Replace('var loaded = ParsePathFile(BundledPathFile);', 'var loaded = new List<CachedPath>();')
Write-Utf8 $copyNoCall.Rf $rfText
$eNoCall = Invoke-ExtractCopy $copyNoCall
Write-Utf8 (Join-Path $verifyDir '21-提取-入口移除解析调用.console.txt') ($eNoCall.Output + "`r`n")
Add-ToolCheck "加载入口保留签名但移除解析调用时停止检查" ($eNoCall.Code -ne 0 -and $eNoCall.Output.Contains("源码提取失败") -and $eNoCall.Output.Contains("ParsePathFile(BundledPathFile)")) "退出状态 $($eNoCall.Code)，提取器识别为入口变化"

$copyNoAdd = New-ExtractCopy 'load-no-add'
$rfText = Read-Text $copyNoAdd.Rf
$rfText = $rfText.Replace('_bundledPaths.AddRange(loaded);', '_ = loaded;')
Write-Utf8 $copyNoAdd.Rf $rfText
$eNoAdd = Invoke-ExtractCopy $copyNoAdd
Write-Utf8 (Join-Path $verifyDir '22-提取-入口移除加入正式集合.console.txt') ($eNoAdd.Output + "`r`n")
Add-ToolCheck "加载入口保留解析调用但结果不加入正式集合时停止检查" ($eNoAdd.Code -ne 0 -and $eNoAdd.Output.Contains("源码提取失败") -and $eNoAdd.Output.Contains("_bundledPaths")) "退出状态 $($eNoAdd.Code)，提取器识别为解析结果未进入 _bundledPaths"

$copyComment = New-ExtractCopy 'load-comment'
$rfText = Read-Text $copyComment.Rf
$rfText = $rfText.Replace('var loaded = ParsePathFile(BundledPathFile);', '// var loaded = ParsePathFile(BundledPathFile);')
Write-Utf8 $copyComment.Rf $rfText
$eComment = Invoke-ExtractCopy $copyComment
Write-Utf8 (Join-Path $verifyDir '23-提取-入口解析调用被注释.console.txt') ($eComment.Output + "`r`n")
Add-ToolCheck "加载入口的解析调用被注释时停止检查" ($eComment.Code -ne 0 -and $eComment.Output.Contains("源码提取失败") -and $eComment.Output.Contains("ParsePathFile(BundledPathFile)")) "退出状态 $($eComment.Code)，注释中的调用未被当作真实调用"

# 加载入口在 ParsePathFile 之后、加入 _bundledPaths 之前插入 Clear/重新赋值/改加其他集合，都必须停止提取。
$copyClear = New-ExtractCopy 'load-clear'
$staleDir = Join-Path $copyClear.Root 'tools\RouteCheck\generated'
New-Item -ItemType Directory -Path $staleDir -Force | Out-Null
Write-Utf8 (Join-Path $staleDir 'ModSources.g.cs') '// stale generated file'
Write-Utf8 (Join-Path $staleDir 'extraction-manifest.txt') 'stale'
$rfText = Read-Text $copyClear.Rf
$rfText = $rfText.Replace('var loaded = ParsePathFile(BundledPathFile);', 'var loaded = ParsePathFile(BundledPathFile); loaded.Clear();')
Write-Utf8 $copyClear.Rf $rfText
$eClear = Invoke-ExtractCopy $copyClear
Write-Utf8 (Join-Path $verifyDir '25-提取-入口清空解析结果.console.txt') ($eClear.Output + "`r`n")
$staleGone = (-not (Test-Path -LiteralPath (Join-Path $staleDir 'ModSources.g.cs'))) -and (-not (Test-Path -LiteralPath (Join-Path $staleDir 'extraction-manifest.txt')))
Add-ToolCheck "加载入口在解析后清空结果时停止检查" ($eClear.Code -ne 0 -and $eClear.Output.Contains("源码提取失败") -and $eClear.Output.Contains("ParsePathFile(BundledPathFile)") -and $staleGone) "退出状态 $($eClear.Code)，旧生成文件已清理=$staleGone"

$copyReassign = New-ExtractCopy 'load-reassign'
$rfText = Read-Text $copyReassign.Rf
$rfText = $rfText.Replace('var loaded = ParsePathFile(BundledPathFile);', 'var loaded = ParsePathFile(BundledPathFile); loaded = new List<CachedPath>();')
Write-Utf8 $copyReassign.Rf $rfText
$eReassign = Invoke-ExtractCopy $copyReassign
Write-Utf8 (Join-Path $verifyDir '26-提取-入口重新赋值解析结果.console.txt') ($eReassign.Output + "`r`n")
Add-ToolCheck "加载入口在解析后重新赋值结果时停止检查" ($eReassign.Code -ne 0 -and $eReassign.Output.Contains("源码提取失败") -and $eReassign.Output.Contains("ParsePathFile(BundledPathFile)")) "退出状态 $($eReassign.Code)，提取器识别为入口变化"

$copyOldSet = New-ExtractCopy 'load-old-set'
$rfText = Read-Text $copyOldSet.Rf
$rfText = $rfText.Replace('_bundledPaths.AddRange(loaded);', 'var old_bundledPaths = new List<CachedPath>(); old_bundledPaths.AddRange(loaded);')
Write-Utf8 $copyOldSet.Rf $rfText
$eOldSet = Invoke-ExtractCopy $copyOldSet
Write-Utf8 (Join-Path $verifyDir '27-提取-入口改加其他集合.console.txt') ($eOldSet.Output + "`r`n")
Add-ToolCheck "加载入口把结果加入其他集合时停止检查" ($eOldSet.Code -ne 0 -and $eOldSet.Output.Contains("源码提取失败") -and $eOldSet.Output.Contains("ParsePathFile(BundledPathFile)")) "退出状态 $($eOldSet.Code)，提取器识别为解析结果未进入 _bundledPaths"

# 新读取实现及转发约束：缺失新文件、注释掉转发、转发中混入业务规则都必须失败。
$copyNoReader = New-ExtractCopy 'missing-reader'
$staleReaderDir = Join-Path $copyNoReader.Root 'tools\RouteCheck\generated'
New-Item -ItemType Directory -Path $staleReaderDir -Force | Out-Null
Write-Utf8 (Join-Path $staleReaderDir 'ModSources.g.cs') '// stale generated file'
Write-Utf8 (Join-Path $staleReaderDir 'extraction-manifest.txt') 'stale'
Remove-Item -LiteralPath $copyNoReader.Reader -Force
$eNoReader = Invoke-ExtractCopy $copyNoReader
Write-Utf8 (Join-Path $verifyDir '28-提取-缺少读取实现.console.txt') ($eNoReader.Output + "`r`n")
$staleReaderGone = (-not (Test-Path -LiteralPath (Join-Path $staleReaderDir 'ModSources.g.cs'))) -and (-not (Test-Path -LiteralPath (Join-Path $staleReaderDir 'extraction-manifest.txt')))
Add-ToolCheck "删除 BundledPathReader.cs 时提取器明确报错" ($eNoReader.Code -ne 0 -and $eNoReader.Output.Contains("源码提取失败") -and $eNoReader.Output.Contains("BundledPathReader.cs") -and $staleReaderGone) "退出状态 $($eNoReader.Code)，旧生成文件已清理=$staleReaderGone"

$copyNoMatching = New-ExtractCopy 'missing-matching'
$staleMatchingDir = Join-Path $copyNoMatching.Root 'tools\RouteCheck\generated'
New-Item -ItemType Directory -Path $staleMatchingDir -Force | Out-Null
Write-Utf8 (Join-Path $staleMatchingDir 'ModSources.g.cs') '// stale generated file'
Write-Utf8 (Join-Path $staleMatchingDir 'extraction-manifest.txt') 'stale'
Remove-Item -LiteralPath $copyNoMatching.Matching -Force
$eNoMatching = Invoke-ExtractCopy $copyNoMatching
Write-Utf8 (Join-Path $verifyDir '28b-提取-缺少匹配实现.console.txt') ($eNoMatching.Output + "`r`n")
$staleMatchingGone = (-not (Test-Path -LiteralPath (Join-Path $staleMatchingDir 'ModSources.g.cs'))) -and (-not (Test-Path -LiteralPath (Join-Path $staleMatchingDir 'extraction-manifest.txt')))
Add-ToolCheck "删除 RouteFollower.Matching.cs 时提取器明确报错" ($eNoMatching.Code -ne 0 -and $eNoMatching.Output.Contains("源码提取失败") -and $eNoMatching.Output.Contains("RouteFollower.Matching.cs") -and $staleMatchingGone) "退出状态 $($eNoMatching.Code)，旧生成文件已清理=$staleMatchingGone"

$copyDuplicate = New-ExtractCopy 'duplicate-matching'
$matchingText = Read-Text $copyDuplicate.Matching
Write-Utf8 $copyDuplicate.Matching ($matchingText + "`r`n    static float EndpointGateCm(float lenCm)`r`n    {`r`n        return 0f;`r`n    }`r`n")
$eDuplicate = Invoke-ExtractCopy $copyDuplicate
Write-Utf8 (Join-Path $verifyDir '28c-提取-重复定义.console.txt') ($eDuplicate.Output + "`r`n")
Add-ToolCheck "同一匹配成员出现重复定义时提取器停止" ($eDuplicate.Code -ne 0 -and $eDuplicate.Output.Contains("源码提取失败") -and $eDuplicate.Output.Contains("重复定义")) "退出状态 $($eDuplicate.Code)，提取器拒绝重复实现"

$copyComment = New-ExtractCopy 'matching-comment-only'
$ratio = 'const float CacheGateRatio = 0.45f;'
Write-Utf8 $copyComment.Matching ($matchingText.Replace($ratio, "/*`r`n    $ratio`r`n*/"))
$eCommentOnly = Invoke-ExtractCopy $copyComment
Write-Utf8 (Join-Path $verifyDir '28d-提取-匹配常量只在注释中.console.txt') $eCommentOnly.Output
Add-ToolCheck '注释中的匹配常量不能代替真实定义' ($eCommentOnly.Code -ne 0 -and $eCommentOnly.Output.Contains('找不到 常量 RouteFollower.CacheGateRatio')) "退出状态 $($eCommentOnly.Code)"

$copyReal = New-ExtractCopy 'matching-comment-and-code'
$assignment = 'path = new List<FVector>(best.Points);'
Write-Utf8 $copyReal.Matching ("/*`r`n    $ratio`r`n*/`r`n" + $matchingText.Replace($assignment, "// $assignment`r`n        $assignment"))
$eReal = Invoke-ExtractCopy $copyReal
Write-Utf8 (Join-Path $verifyDir '28e-提取-注释与真实匹配共存.console.txt') $eReal.Output
Add-ToolCheck '同名注释不干扰真实匹配常量和方向观察位置' ($eReal.Code -eq 0 -and $matchingText.Contains($assignment)) "退出状态 $($eReal.Code)"

$copyCross = New-ExtractCopy 'matching-cross-duplicate'
$mainText = Read-Text $copyCross.Rf
Write-Utf8 $copyCross.Rf ($mainText.Insert($mainText.LastIndexOf('}'), "    $ratio`r`n"))
$eCross = Invoke-ExtractCopy $copyCross
Write-Utf8 (Join-Path $verifyDir '28f-提取-跨文件重复匹配常量.console.txt') $eCross.Output
Add-ToolCheck '主文件与匹配文件重复定义同一常量时拒绝提取' ($eCross.Code -ne 0 -and $eCross.Output.Contains('重复定义') -and $eCross.Output.Contains('CacheGateRatio')) "退出状态 $($eCross.Code)"

$copyForwardComment = New-ExtractCopy 'forward-comment'
$rfText = Read-Text $copyForwardComment.Rf
$forwardText = 'return BundledPathReader.ParsePathFile(filePath);'
if ([regex]::Matches($rfText, [regex]::Escape($forwardText)).Count -ne 1) {
    Add-ToolCheck "ParsePathFile 转发调用被注释时停止检查" $false '无法唯一定位转发调用'
}
else {
    $rfText = $rfText.Replace($forwardText, '/* ' + $forwardText + ' */')
    Write-Utf8 $copyForwardComment.Rf $rfText
    $eForwardComment = Invoke-ExtractCopy $copyForwardComment
    Write-Utf8 (Join-Path $verifyDir '29-提取-转发调用被注释.console.txt') ($eForwardComment.Output + "`r`n")
    Add-ToolCheck "ParsePathFile 转发调用被注释时停止检查" ($eForwardComment.Code -ne 0 -and $eForwardComment.Output.Contains("源码提取失败") -and $eForwardComment.Output.Contains("BundledPathReader")) "退出状态 $($eForwardComment.Code)，提取器要求只转发到新读取实现"
}

$copyForwardRule = New-ExtractCopy 'forward-rule'
$rfText = Read-Text $copyForwardRule.Rf
if ([regex]::Matches($rfText, [regex]::Escape($forwardText)).Count -ne 1) {
    Add-ToolCheck "ParsePathFile 转发方法混入业务规则时停止检查" $false '无法唯一定位转发调用'
}
else {
    $rfText = $rfText.Replace($forwardText, 'if (filePath.Length == 0) return new List<CachedPath>(); ' + $forwardText)
    Write-Utf8 $copyForwardRule.Rf $rfText
    $eForwardRule = Invoke-ExtractCopy $copyForwardRule
    Write-Utf8 (Join-Path $verifyDir '30-提取-转发混入业务规则.console.txt') ($eForwardRule.Output + "`r`n")
    Add-ToolCheck "ParsePathFile 转发方法混入业务规则时停止检查" ($eForwardRule.Code -ne 0 -and $eForwardRule.Output.Contains("源码提取失败") -and $eForwardRule.Output.Contains("业务规则")) "退出状态 $($eForwardRule.Code)，转发方法不是单行转发时拒绝继续"
}

$copyHashChange = New-ExtractCopy 'reader-hash-change'
$eHashBefore = Invoke-ExtractCopy $copyHashChange
$manifestBefore = Read-Text (Join-Path $copyHashChange.Root 'tools\RouteCheck\generated\extraction-manifest.txt')
$hashBefore = [regex]::Match($manifestBefore, 'BundledPathReader\.cs SHA256=([0-9A-F]+)').Groups[1].Value
Add-Content -LiteralPath $copyHashChange.Reader -Value "`r`n// self-test: reader source changed"
$eHashAfter = Invoke-ExtractCopy $copyHashChange
$manifestAfter = Read-Text (Join-Path $copyHashChange.Root 'tools\RouteCheck\generated\extraction-manifest.txt')
$hashAfter = [regex]::Match($manifestAfter, 'BundledPathReader\.cs SHA256=([0-9A-F]+)').Groups[1].Value
Add-ToolCheck "改变新读取文件后来源指纹随之改变" ($eHashBefore.Code -eq 0 -and $eHashAfter.Code -eq 0 -and $hashBefore.Length -eq 64 -and $hashAfter.Length -eq 64 -and $hashBefore -ne $hashAfter) "提取前哈希=$hashBefore；改变文件后哈希=$hashAfter"

$copyMatchingHash = New-ExtractCopy 'matching-hash-change'
$eMatchHashBefore = Invoke-ExtractCopy $copyMatchingHash
$manifestMatchBefore = Read-Text (Join-Path $copyMatchingHash.Root 'tools\RouteCheck\generated\extraction-manifest.txt')
$matchHashBefore = [regex]::Match($manifestMatchBefore, 'RouteFollower\.Matching\.cs SHA256=([0-9A-F]+)').Groups[1].Value
Add-Content -LiteralPath $copyMatchingHash.Matching -Value "`r`n// self-test: matching source changed"
$eMatchHashAfter = Invoke-ExtractCopy $copyMatchingHash
$manifestMatchAfter = Read-Text (Join-Path $copyMatchingHash.Root 'tools\RouteCheck\generated\extraction-manifest.txt')
$matchHashAfter = [regex]::Match($manifestMatchAfter, 'RouteFollower\.Matching\.cs SHA256=([0-9A-F]+)').Groups[1].Value
Add-ToolCheck "改变匹配职责文件后来源指纹随之改变" ($eMatchHashBefore.Code -eq 0 -and $eMatchHashAfter.Code -eq 0 -and $matchHashBefore.Length -eq 64 -and $matchHashAfter.Length -eq 64 -and $matchHashBefore -ne $matchHashAfter) "提取前哈希=$matchHashBefore；改变文件后哈希=$matchHashAfter"

# 只在最外层跑，避免三个子自测各自重复构建故障副本。
if ([string]::IsNullOrEmpty($env:ROUTECHECK_SELFTEST_CHILD)) {
    $fixtures = Join-Path $PSScriptRoot 'Fixtures'
    function Test-PathFixture([string]$Name, [int]$Code, [string]$Fwd,
                              [string]$Rev, [string[]]$Needles, [string]$ToolDll, [string]$Fixture = $Name) {
        $tag = 'path-' + $Name
        $file = Join-Path $fixtures ($Fixture + '.json')
        $reportFile = Join-Path $verifyDir ($tag + '.txt')
        $r = Invoke-DotnetTool $ToolDll $tag @('--data', $file, '--out', $reportFile)
        $body = Read-Text $reportFile
        $rows = [regex]::Matches($body, '(?m)^成功(\d+)条，失败(\d+)条，')
        $actualFwd = '?'
        $actualRev = '?'
        if ($rows.Count -eq 2) {
            $actualFwd = $rows[0].Groups[1].Value + '/' + $rows[0].Groups[2].Value
            $actualRev = $rows[1].Groups[1].Value + '/' + $rows[1].Groups[2].Value
        }
        $missing = @($Needles | Where-Object { -not $body.Contains($_) })
        $ok = ($r.Code -eq $Code -and $actualFwd -eq $Fwd -and $actualRev -eq $Rev -and $missing.Count -eq 0)
        Add-ToolCheck $tag $ok "实际退出 $($r.Code)，正向成功/失败 $actualFwd，反向成功/失败 $actualRev，缺失文字 $($missing -join '、')"
    }

    # 每对数字是成功条数/失败条数，不是成功条数/总条数。
    $other = @('正向端点匹配 第2条：匹配到其他路线 第1条', '反向端点匹配 第2条：匹配到其他路线 第1条')
    Test-PathFixture 'single' 0 '1/0' '1/0' @() $dll
    Test-PathFixture 'mirror-offset' 3 '1/1' '1/1' $other $dll
    Test-PathFixture 'mirror-offset-swapped' 3 '1/1' '1/1' $other $dll
    Test-PathFixture 'mirror-equal' 0 '2/0' '2/0' @() $dll
    Test-PathFixture 'legitimate' 0 '2/0' '1/0' @('第 1 条单向路线反向请求命中第 2 条路线') $dll
    Test-PathFixture 'duplicate' 2 '2/0' '2/0' @('完全重复') $dll

    function Test-RouteFault([string]$Name, [string]$Change, [string]$Fwd, [string[]]$Needles,
                             [string]$FileName = 'RouteFollower.Matching.cs', [string]$Key = 'if (bestReverse) path.Reverse();',
                             [string]$Fixture = 'single', [string]$Rev = '0/1') {
        $copy = New-ChildSelfTestRepo $Name
        $rf = Join-Path $copy.Repo ('csharp\WkAccess\BM\Navigation\' + $FileName)
        $source = Read-Text $rf
        if ([regex]::Matches($source, [regex]::Escape($key)).Count -ne 1) {
            Add-ToolCheck $Name $false '无法唯一定位故障注入位置，请检查临时源码'
            return
        }
        Write-Utf8 $rf ($source.Replace($key, $Change))
        $proj = Join-Path $copy.Tool 'RouteCheck.csproj'
        $build = & dotnet build $proj -c Release --nologo -v minimal
        $code = $LASTEXITCODE
        Write-Utf8 (Join-Path $verifyDir ($Name + '-build.txt')) ($build -join [Environment]::NewLine)
        $copyDll = Join-Path $copy.Tool 'bin\Release\net8.0\RouteCheck.dll'
        if ($code -ne 0 -or -not (Test-Path -LiteralPath $copyDll)) {
            Add-ToolCheck $Name $false "临时构建失败，退出 $code"
            return
        }
        Test-PathFixture $Name 3 $Fwd $Rev $Needles $copyDll $Fixture
    }

    $reverse = 'if (bestReverse) path.Reverse();'
    Test-RouteFault 'no-reverse' '/* test: skip reverse */' '1/0' @('反向端点匹配 第1条：路径顺序错误')
    Test-RouteFault 'missing-middle' ($reverse + ' if (!best.OneWay && path.Count > 2) path.RemoveAt(1);') '0/1' @('正向端点匹配 第1条：路径点数量不符','反向端点匹配 第1条：路径点数量不符')
    Test-RouteFault 'wrong-z' ($reverse + ' if (!best.OneWay && path.Count > 2) { var v = path[1]; path[1] = new FVector(v.X, v.Y, v.Z + 1f); }') '0/1' @('正向端点匹配 第1条：路径内容不符','反向端点匹配 第1条：路径内容不符')

    # 只改变读取结果。匹配统计保持正常时，仍须由相应的读取断言报错。
    $reader = 'BundledPathReader.cs'
    $swap = 'if (result.Count == 2 && result[0].Map == "A") result.Reverse(); return result;'
    Test-RouteFault 'reader-order' $swap '2/0' @('加载顺序错误') $reader '            return result;' 'mirror-equal' '2/0'
    Test-RouteFault 'reader-ignore-z' '' '1/0' @('失败：边界测试 文件读取 仅高度不同') $reader ' && from.Z == to.Z' 'single' '1/0'
    Test-RouteFault 'reader-require-points' 'bool hasRelays = pts != null && relays != null' '1/0' @('失败：边界测试 文件读取 仅有接力点且省略 points 字段') $reader 'bool hasRelays = relays != null' 'single' '1/0'
}

# ── 13. 未启动游戏即可运行 ─────────────────────────────────────────────
Add-ToolCheck "未启动游戏时正常运行" ((-not $gameRunning) -and ($r1.Code -ne 4)) $(if ($gameRunning) { "检测到游戏进程：" + (($gameProcs | ForEach-Object { $_.ProcessName }) -join ', ') } else { "检查时未发现游戏进程（b1-Win64-Shipping / BlackMythWukong），工具仍完成检查" })

# ── 14. 检查前后正式路线文件与正式源码状态一致 ─────────────────────────
$dataHashAfter = (Get-FileHash -LiteralPath $formalData -Algorithm SHA256).Hash
$gitAfter = (& git -C $repoRoot status --porcelain -- csharp/WkAccess 2>&1 | ForEach-Object { "$_" }) -join "`n"
Add-ToolCheck "正式路线文件检查前后内容一致" ($dataHashBefore -eq $dataHashAfter) "SHA256 前后一致：$dataHashBefore"
Add-ToolCheck "正式源码工作区状态检查前后一致" ($gitBefore -eq $gitAfter) $(if ($gitAfter.Length -eq 0) { "csharp\WkAccess 无改动" } else { "csharp\WkAccess 的 git 状态前后一致（存在既有改动）" })

# 正式数据副本的哈希也应在测试前后保持一致（仅核对原始正式数据文件；副本本来就是临时文件）。
$formalTextAfter = Read-Text $formalData
Add-ToolCheck "正式数据内容在测试中未被改写" ($formalText -eq $formalTextAfter) "读取内容前后一致"

# ── 15. 元测试：正式数据新增错误时，工具自身测试仍通过、正式数据检查失败、脚本返回非零 ──
if ([string]::IsNullOrEmpty($env:ROUTECHECK_SELFTEST_CHILD)) {
    # 24：默认数据末尾追加一条缺少 from.z 的路线（子自测正式数据本身带新增错误）
    $childA = New-ChildSelfTestRepo 'append-error'
    $childNewRoute = '{"map":"/Game/RouteCheckTests/ChildFormal/ChildFormal_PersistentLevel","note":"子自测正式数据副本新增错误：缺少起点z","from":{"x":111,"y":222},"to":{"x":222,"y":222,"z":0},"points":[{"x":111,"y":222,"z":0},{"x":166,"y":222,"z":0},{"x":222,"y":222,"z":0}]}'
    $childJson = Add-RouteToJsonArray (Read-Text $childA.Formal) $childNewRoute
    if ($null -eq $childJson) {
        Add-ToolCheck "正式数据新增错误时工具自测仍通过而验收不通过" $false "无法在子自测正式数据副本末尾追加路线（文件不是合法 JSON 数组）"
    }
    else {
        Write-Utf8 $childA.Formal $childJson
        $resA = Invoke-ChildSelfTest '24-子自测正式数据新增错误' $childA
        $toolPassA = $resA.Summary.Contains("工具自身测试状态：通过")
        $formalFailA = $resA.Summary.Contains("正式路线数据检查状态：未通过")
        $finalFailA = $resA.Summary.Contains("最终验收状态：不通过")
        $mixedPassA = $resA.Summary.Contains("通过：同一条路线同时含已知问题和新增问题时的统计")
        $metaOk = ($resA.Code -eq 1) -and $toolPassA -and $formalFailA -and $finalFailA -and $mixedPassA
        Add-ToolCheck "正式数据新增错误时工具自测仍通过而验收不通过" $metaOk "子自测退出状态 $($resA.Code)；工具自身测试通过=$toolPassA，正式数据检查未通过=$formalFailA，最终验收不通过=$finalFailA，混合统计通过=$mixedPassA"
    }

    # 24b：默认数据为空数组
    $childB = New-ChildSelfTestRepo 'empty-data'
    Write-Utf8 $childB.Formal '[]'
    $resB = Invoke-ChildSelfTest '24b-子自测默认数据为空' $childB
    $toolPassB = $resB.Summary.Contains("工具自身测试状态：通过")
    $formalFailB = $resB.Summary.Contains("正式路线数据检查状态：未通过")
    $finalFailB = $resB.Summary.Contains("最终验收状态：不通过")
    $injectionPassB = $resB.Summary.Contains("通过：正式数据临时副本出现新增错误时能检出")
    $emptyOk = ($resB.Code -eq 1) -and $toolPassB -and $formalFailB -and $finalFailB -and $injectionPassB
    Add-ToolCheck "默认数据为空时工具自身测试通过而正式数据检查不通过" $emptyOk "子自测退出状态 $($resB.Code)；工具自身测试通过=$toolPassB，正式数据检查未通过=$formalFailB，最终验收不通过=$finalFailB，空数组追加路线用例通过=$injectionPassB"

    # 24c：默认数据损坏（JSON 不完整）
    $childC = New-ChildSelfTestRepo 'corrupt-data'
    Write-Utf8 $childC.Formal '[{"map": "broken"'
    $resC = Invoke-ChildSelfTest '24c-子自测默认数据损坏' $childC
    $formalFailC = $resC.Summary.Contains("正式路线数据检查状态：未通过")
    $finalFailC = $resC.Summary.Contains("最终验收状态：不通过")
    $mainExit4C = $resC.Summary.Contains("第一次退出状态 4")
    $corruptOk = ($resC.Code -ne 0) -and $formalFailC -and $finalFailC -and $mainExit4C
    Add-ToolCheck "默认数据损坏时脚本非零且不误报正式数据通过" $corruptOk "子自测退出状态 $($resC.Code)；正式数据检查未通过=$formalFailC，最终验收不通过=$finalFailC，主程序第一次退出状态为4=$mainExit4C"
}

# ── 汇总 ──────────────────────────────────────────────────────────────
$tail = "说明：临时测试用例按预期返回 3（新增异常）或 4（工具执行失败）时，属于工具自身测试通过；正式路线数据返回 3 或 4 时，属于完整验收不通过。"
$finalOk = Write-Summary $tail
Remove-SelfTestTemp
if ($finalOk) { exit 0 } else { exit 1 }
