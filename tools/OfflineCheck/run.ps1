param(
    [ValidateRange(1, 86400)]
    [int]$SuiteTimeoutSeconds = 1200
)

$ErrorActionPreference = 'Stop'
try {
    [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
    $OutputEncoding = New-Object System.Text.UTF8Encoding($false)
}
catch { }

if ($PSVersionTable.PSEdition -ne 'Desktop' -or $PSVersionTable.PSVersion.Build -lt 10586) {
    Write-Host '请使用 run.bat 或 Windows PowerShell 5.1 运行本工具。'
    exit 1
}

$script:ToolDir = $PSScriptRoot
$script:OfflineCheckEntry = Join-Path $PSScriptRoot 'run.bat'
$script:RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$script:ReportsRoot = Join-Path $script:ToolDir 'reports'
$script:RunDir = $null
$script:TempRoot = $null
$script:TempRootCleaned = $false
$script:StartedAt = Get-Date
$script:CommandLineCwd = (Get-Location).Path
$script:SuiteTimeoutSeconds = $SuiteTimeoutSeconds

. (Join-Path $PSScriptRoot 'Summary.ps1')

$script:OutputEncoding = New-Object System.Text.UTF8Encoding($true)
$script:AllowedTopExtensions = @('.cs', '.csproj', '.ps1', '.json', '.bat', '.props', '.targets')
$script:AllowedSourceExtensions = @('.cs', '.csproj', '.ps1', '.json', '.bat', '.props', '.targets')
$script:ExcludedDirectoryNames = @('.git', 'bin', 'obj', 'generated', 'reports')
$script:ExcludedExtensions = @('.dll', '.pdb', '.exe', '.cache')
$script:SuiteDefinitions = @(
    [pscustomobject]@{
        Id = 'RouteCheck'
        Number = 1
        DisplayName = '路线'
        DisplayWithTool = '路线检查（RouteCheck）'
        ToolRel = 'tools\RouteCheck'
        ProjectRel = 'tools\RouteCheck\RouteCheck.csproj'
        ScriptRel = 'tools\RouteCheck\Tests\run-self-tests.ps1'
        RequiredToolFiles = @('Tests\run-self-tests.ps1', 'RouteCheck.csproj', 'Extract-ModSources.ps1', 'known-issues.json')
        InputFiles = @('csharp\WkAccess\bundled-paths.json', 'csharp\WkAccess\BM\Navigation\RouteFollower.cs', 'csharp\WkAccess\BM\Navigation\RouteFollower.Matching.cs', 'csharp\WkAccess\BM\Navigation\AreasData.cs', 'csharp\WkAccess\BM\Navigation\BundledPathReader.cs')
        NeedsGit = $true
        NeedsGetFileHash = $true
        NeedsHarmony = $false
        SummaryRel = 'reports\verification\verification-summary.txt'
        FirstReportRel = 'reports\verification\01-正式数据-第一次.txt'
        SecondReportRel = 'reports\verification\01-正式数据-第二次.txt'
        MainReportRel = 'reports\路线检查报告.txt'
        SourceGen = $false
    }
    [pscustomobject]@{
        Id = 'SpeechCheck'
        Number = 2
        DisplayName = '语音'
        DisplayWithTool = '语音检查（SpeechCheck）'
        ToolRel = 'tools\SpeechCheck'
        ProjectRel = 'tools\SpeechCheck\SpeechCheck.csproj'
        ScriptRel = 'tools\SpeechCheck\Tests\run-self-tests.ps1'
        RequiredToolFiles = @('Tests\run-self-tests.ps1', 'SpeechCheck.csproj', 'Generate-SourceInfo.ps1', 'known-issues.json')
        InputFiles = @('csharp\WkAccess\A11y\PassiveSpeech.cs')
        NeedsGit = $false
        NeedsGetFileHash = $true
        NeedsHarmony = $false
        SummaryRel = 'reports\verification\verification-summary.txt'
        FirstReportRel = 'reports\verification\formal-1.txt'
        SecondReportRel = 'reports\verification\formal-2.txt'
        MainReportRel = 'reports\语音检查报告.txt'
        SourceGen = $false
    }
    [pscustomobject]@{
        Id = 'LifecycleCheck'
        Number = 3
        DisplayName = '卸载与调度器'
        DisplayWithTool = '卸载隔离与调度器停止检查（LifecycleCheck）'
        ToolRel = 'tools\LifecycleCheck'
        ProjectRel = 'tools\LifecycleCheck\LifecycleCheck.csproj'
        ScriptRel = 'tools\LifecycleCheck\Tests\run-self-tests.ps1'
        RequiredToolFiles = @('Tests\run-self-tests.ps1', 'LifecycleCheck.csproj', 'known-issues.json', 'SourceGen\LifecycleSourceGen.csproj', 'SourceGen\Program.cs')
        InputFiles = @('csharp\WkAccess\ModMain.cs', 'csharp\WkAccess\BuildInfo.cs', 'csharp\WkAccess\A11yMod\GameFrameTick.cs', 'csharp\WkAccess\A11yMod\Patches\GameFrameTickPatch.cs')
        NeedsGit = $false
        NeedsGetFileHash = $false
        NeedsHarmony = $true
        SummaryRel = 'reports\verification\verification-summary.txt'
        FirstReportRel = 'reports\verification\formal-1.txt'
        SecondReportRel = 'reports\verification\formal-2.txt'
        MainReportRel = 'reports\生命周期检查报告.txt'
        SourceGen = $true
    }
    [pscustomobject]@{
        Id = 'TeleportCheck'
        Number = 4
        DisplayName = '传送'
        DisplayWithTool = '传送结果检查（TeleportCheck）'
        ToolRel = 'tools\TeleportCheck'
        ProjectRel = 'tools\TeleportCheck\TeleportCheck.csproj'
        ScriptRel = 'tools\TeleportCheck\Tests\run-self-tests.ps1'
        RequiredToolFiles = @('Tests\run-self-tests.ps1', 'TeleportCheck.csproj', 'known-issues.json', 'samples.json')
    InputFiles = @('csharp\WkAccess\BM\Navigation\TeleportHelper.cs', 'csharp\WkAccess\A11y\FailureLog.cs')
        NeedsGit = $false
        NeedsGetFileHash = $false
        NeedsHarmony = $false
        SummaryRel = 'reports\verification\verification-summary.txt'
        FirstReportRel = 'reports\verification\formal-1.txt'
        SecondReportRel = 'reports\verification\formal-2.txt'
        MainReportRel = 'reports\传送检查报告.txt'
        SourceGen = $false
    }
)
$script:AllFormalInputs = @(
    'csharp\WkAccess\bundled-paths.json',
    'csharp\WkAccess\BM\Navigation\RouteFollower.cs',
    'csharp\WkAccess\BM\Navigation\RouteFollower.Matching.cs',
    'csharp\WkAccess\BM\Navigation\AreasData.cs',
    'csharp\WkAccess\BM\Navigation\BundledPathReader.cs',
    'csharp\WkAccess\A11y\PassiveSpeech.cs',
    'csharp\WkAccess\ModMain.cs',
    'csharp\WkAccess\BuildInfo.cs',
    'csharp\WkAccess\A11yMod\GameFrameTick.cs',
    'csharp\WkAccess\A11yMod\Patches\GameFrameTickPatch.cs',
    'csharp\WkAccess\BM\Navigation\TeleportHelper.cs',
    'csharp\WkAccess\A11y\FailureLog.cs'
)

function Get-Sha256Hex {
    param([string]$Path)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $stream = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
        try { $bytes = $sha.ComputeHash($stream) }
        finally { $stream.Dispose() }
        return ([System.BitConverter]::ToString($bytes)).Replace('-', '')
    }
    finally { $sha.Dispose() }
}

function Test-ReparsePoint {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return $false }
    $item = Get-Item -Force -LiteralPath $Path -ErrorAction Stop
    return [bool]($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint)
}

function Assert-SafeDirectory {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return }
    $item = Get-Item -Force -LiteralPath $Path -ErrorAction Stop
    if (-not $item.PSIsContainer) { throw "需要目录，但路径是文件：$Path" }
    if ($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) {
        throw "拒绝使用目录联接或符号链接：$Path"
    }
}

function Ensure-OutputRootDirectory {
    param([string]$Path)
    if (Test-Path -LiteralPath $Path) {
        Assert-SafeDirectory $Path
    }
    else {
        $parent = Split-Path -Parent $Path
        if ($parent -and (Test-Path -LiteralPath $parent)) { Assert-SafeDirectory $parent }
        [void][System.IO.Directory]::CreateDirectory($Path)
        Assert-SafeDirectory $Path
    }
}

function Ensure-DescendantDirectory {
    param([string]$BasePath, [string]$Path)
    $baseFull = [System.IO.Path]::GetFullPath($BasePath).TrimEnd('\')
    $full = [System.IO.Path]::GetFullPath($Path).TrimEnd('\')
    if ($baseFull -eq '') { throw '输出根目录为空。' }
    if (-not [string]::Equals($full, $baseFull, [System.StringComparison]::OrdinalIgnoreCase) -and
        -not $full.StartsWith($baseFull + '\', [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "拒绝写出到本轮目录之外：$Path"
    }
    if (Test-ReparsePoint $baseFull) { throw "本轮输出根目录是目录联接或符号链接：$BasePath" }
    if ($full -eq $baseFull) { return }
    $relative = $full.Substring($baseFull.Length).TrimStart('\')
    $current = $baseFull
    foreach ($part in $relative.Split([char[]]'\/')) {
        if ($part -eq '') { continue }
        $current = Join-Path $current $part
        if (Test-Path -LiteralPath $current) {
            $item = Get-Item -Force -LiteralPath $current -ErrorAction Stop
            if (-not $item.PSIsContainer) { throw "输出路径中的文件挡住了目录：$current" }
            if ($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) {
                throw "输出路径包含目录联接或符号链接：$current"
            }
        }
        else {
            [void][System.IO.Directory]::CreateDirectory($current)
        }
    }
}

function Write-NewTextFile {
    param([string]$BasePath, [string]$Path, [string]$Text, [bool]$Bom = $true)
    $parent = Split-Path -Parent $Path
    if ($parent) { Ensure-DescendantDirectory $BasePath $parent }
    if (Test-Path -LiteralPath $Path) { throw "拒绝覆盖已存在的文件：$Path" }
    $encoding = New-Object System.Text.UTF8Encoding($Bom)
    $stream = [System.IO.File]::Open($Path, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
    try {
        $writer = New-Object System.IO.StreamWriter($stream, $encoding)
        try { $writer.Write($Text) } finally { $writer.Dispose() }
    }
    finally { $stream.Dispose() }
}

function Get-RelativeFilesSafe {
    param(
        [string]$Root,
        [string[]]$ExcludeDirectoryNames = @(),
        [string[]]$ExcludeExtensions = @()
    )
    if (-not (Test-Path -LiteralPath $Root -PathType Container)) { return @() }
    if (Test-ReparsePoint $Root) { throw "输入目录是目录联接或符号链接：$Root" }
    $excludedDirs = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    foreach ($name in $ExcludeDirectoryNames) { [void]$excludedDirs.Add($name) }
    $excludedExt = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    foreach ($ext in $ExcludeExtensions) { [void]$excludedExt.Add($ext) }
    $result = New-Object System.Collections.ArrayList
    $stack = New-Object System.Collections.Stack
    $stack.Push('')
    while ($stack.Count -gt 0) {
        $relativeDir = [string]$stack.Pop()
        $dir = if ($relativeDir -eq '') { $Root } else { Join-Path $Root $relativeDir }
        foreach ($entry in [System.IO.Directory]::GetFileSystemEntries($dir)) {
            $attr = [System.IO.File]::GetAttributes($entry)
            if ($attr -band [System.IO.FileAttributes]::ReparsePoint) {
                throw "输入目录包含目录联接或符号链接：$entry"
            }
            $name = [System.IO.Path]::GetFileName($entry)
            $relative = if ($relativeDir -eq '') { $name } else { $relativeDir + '\' + $name }
            if ($attr -band [System.IO.FileAttributes]::Directory) {
                if (-not $excludedDirs.Contains($name)) { $stack.Push($relative) }
                continue
            }
            if ($excludedExt.Contains([System.IO.Path]::GetExtension($name))) { continue }
            [void]$result.Add($relative)
        }
    }
    return @($result.ToArray())
}

function Get-ReportSnapshot {
    param([string[]]$Roots, [string]$ExcludePath)
    $files = New-Object 'System.Collections.Generic.Dictionary[string,string]' ([System.StringComparer]::OrdinalIgnoreCase)
    $excludeFull = ''
    if (-not [string]::IsNullOrWhiteSpace($ExcludePath)) {
        $excludeFull = [System.IO.Path]::GetFullPath($ExcludePath).TrimEnd('\')
    }
    foreach ($root in $Roots) {
        if (-not (Test-Path -LiteralPath $root)) { continue }
        if (Test-ReparsePoint $root) { throw "报告目录是目录联接或符号链接，拒绝继续：$root" }
        if (-not (Test-Path -LiteralPath $root -PathType Container)) { throw "报告路径不是目录：$root" }
        $rootFull = [System.IO.Path]::GetFullPath($root).TrimEnd('\')
        $relFiles = @(Get-RelativeFilesSafe -Root $rootFull)
        foreach ($relative in $relFiles) {
            $full = [System.IO.Path]::GetFullPath((Join-Path $rootFull $relative))
            if ($excludeFull -ne '' -and
                ([string]::Equals($full, $excludeFull, [System.StringComparison]::OrdinalIgnoreCase) -or
                 $full.StartsWith($excludeFull + '\', [System.StringComparison]::OrdinalIgnoreCase))) {
                continue
            }
            $files[$full] = Get-Sha256Hex $full
        }
    }
    return [pscustomobject]@{ Files = $files; Roots = $Roots }
}

function Compare-ReportSnapshots {
    param($Before, $After)
    $problems = New-Object System.Collections.ArrayList
    foreach ($key in @($Before.Files.Keys)) {
        if (-not $After.Files.ContainsKey($key)) {
            [void]$problems.Add("原有报告被删除：$key")
        }
        elseif ($After.Files[$key] -cne $Before.Files[$key]) {
            [void]$problems.Add("原有报告内容发生变化：$key")
        }
    }
    foreach ($key in @($After.Files.Keys)) {
        if (-not $Before.Files.ContainsKey($key)) {
            [void]$problems.Add("原有报告目录出现非本轮文件：$key")
        }
    }
    return [pscustomobject]@{ Ok = ($problems.Count -eq 0); Problems = @($problems.ToArray()) }
}

function Copy-DirectoryTreeSafe {
    param([string]$SourceDir, [string]$DestinationBase, [string]$DestinationDir)
    if (-not (Test-Path -LiteralPath $SourceDir)) { return }
    if (Test-ReparsePoint $SourceDir) { throw "报告来源目录是目录联接或符号链接：$SourceDir" }
    if (-not (Test-Path -LiteralPath $SourceDir -PathType Container)) { throw "报告来源不是目录：$SourceDir" }
    Ensure-DescendantDirectory $DestinationBase $DestinationDir
    $relativeFiles = @(Get-RelativeFilesSafe -Root $SourceDir)
    foreach ($relative in $relativeFiles) {
        $sourceFile = Join-Path $SourceDir $relative
        $targetFile = Join-Path $DestinationDir $relative
        $targetParent = Split-Path -Parent $targetFile
        if ($targetParent) { Ensure-DescendantDirectory $DestinationBase $targetParent }
        if (Test-Path -LiteralPath $targetFile) { throw "拒绝覆盖已保留的证据文件：$targetFile" }
        [System.IO.File]::Copy($sourceFile, $targetFile, $false)
    }
}

function Remove-OwnedTempRoot {
    param([string]$Root)
    if ([string]::IsNullOrWhiteSpace($Root)) {
        return [pscustomobject]@{ Success = $true; Message = '没有创建临时目录。' }
    }
    try {
        $full = [System.IO.Path]::GetFullPath($Root).TrimEnd('\')
        $tempBase = [System.IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
        if (-not [string]::Equals([System.IO.Path]::GetDirectoryName($full), $tempBase, [System.StringComparison]::OrdinalIgnoreCase) -or
            [System.IO.Path]::GetFileName($full) -notmatch '^OC-[0-9a-fA-F]{8}$') {
            throw "拒绝清理不是本工具创建的临时目录：$Root"
        }
        if (-not (Test-Path -LiteralPath $full)) {
            return [pscustomobject]@{ Success = $true; Message = '临时目录已经不存在。' }
        }
        if (Test-PathIsReparsePoint $full) { throw "临时根目录是目录联接或符号链接：$full" }
        [void](Get-RelativeFilesSafe -Root $full)
        Get-ChildItem -LiteralPath $full -Recurse -Force -ErrorAction Stop | ForEach-Object {
            if (-not $_.PSIsContainer -and $_.IsReadOnly) { $_.IsReadOnly = $false }
        }
        Remove-Item -LiteralPath $full -Recurse -Force -ErrorAction Stop
        return [pscustomobject]@{ Success = $true; Message = '本次临时目录已删除。' }
    }
    catch {
        return [pscustomobject]@{ Success = $false; Message = $_.Exception.Message }
    }
}

function Test-PathIsReparsePoint {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return $false }
    $item = Get-Item -Force -LiteralPath $Path -ErrorAction Stop
    return [bool]($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint)
}

function Invoke-NativeCommand {
    param([string]$FilePath, [string[]]$Arguments)
    $old = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $lines = & $FilePath @Arguments 2>&1
        $code = $LASTEXITCODE
        $text = (($lines | ForEach-Object { "$_" }) -join "`n").TrimEnd()
        return [pscustomobject]@{ Code = $code; Text = $text }
    }
    catch {
        return [pscustomobject]@{ Code = -1; Text = $_.Exception.Message }
    }
    finally { $ErrorActionPreference = $old }
}

function Get-DependencyInfo {
    $psExe = Join-Path $PSHOME 'powershell.exe'
    $dotnetCommand = Get-Command dotnet -ErrorAction SilentlyContinue
    $gitCommand = Get-Command git -ErrorAction SilentlyContinue
    $hashCommand = Get-Command Get-FileHash -ErrorAction SilentlyContinue
    $dotnetPath = if ($null -ne $dotnetCommand) { $dotnetCommand.Source } else { '' }
    $gitPath = if ($null -ne $gitCommand) { $gitCommand.Source } else { '' }
    $sdkLines = @()
    $dotnetVersion = ''
    if ($dotnetPath -ne '') {
        $v = Invoke-NativeCommand $dotnetPath @('--version')
        if ($v.Code -eq 0) { $dotnetVersion = $v.Text.Trim() }
        $s = Invoke-NativeCommand $dotnetPath @('--list-sdks')
        if ($s.Text -ne '') { $sdkLines = @($s.Text -split "`n") }
    }
    $hasSdk8 = $false
    foreach ($line in $sdkLines) { if ($line -match '^8\.') { $hasSdk8 = $true; break } }
    if ($env:LIFECYCLECHECK_HARMONY_DLL) {
        $harmonyPath = $env:LIFECYCLECHECK_HARMONY_DLL
    }
    else {
        $harmonyPath = Join-Path $env:USERPROFILE '.nuget\packages\lib.harmony\2.3.3\lib\net8.0\0Harmony.dll'
    }
    $harmonyExists = Test-Path -LiteralPath $harmonyPath -PathType Leaf
    $harmonyVersion = ''
    if ($harmonyExists) {
        try { $harmonyVersion = (Get-Item -LiteralPath $harmonyPath).VersionInfo.FileVersion } catch { $harmonyVersion = '' }
    }
    $harmonyOk = $harmonyExists -and ($harmonyVersion -match '^2\.3\.3')
    $gitVersion = ''
    if ($gitPath -ne '') {
        $g = Invoke-NativeCommand $gitPath @('--version')
        if ($g.Code -eq 0) { $gitVersion = $g.Text.Trim() }
    }
    $gameRunning = $false
    try {
        $gameRunning = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -match '^(b1-Win64-Shipping|BlackMythWukong)' }).Count -gt 0
    }
    catch { $gameRunning = $false }

    return [pscustomobject]@{
        PowerShellVersion = $PSVersionTable.PSVersion.ToString()
        PowerShellEdition = $PSVersionTable.PSEdition
        PowerShellExe = $psExe
        PowerShellExeExists = (Test-Path -LiteralPath $psExe -PathType Leaf)
        DotnetAvailable = ($dotnetPath -ne '')
        DotnetPath = $dotnetPath
        DotnetVersion = $dotnetVersion
        DotnetSdks = @($sdkLines)
        DotnetSdk8Ok = ($dotnetPath -ne '' -and $hasSdk8)
        GitAvailable = ($gitPath -ne '')
        GitPath = $gitPath
        GitVersion = $gitVersion
        GetFileHashAvailable = ($null -ne $hashCommand)
        HarmonyPath = $harmonyPath
        HarmonyExists = $harmonyExists
        HarmonyVersion = $harmonyVersion
        HarmonyOk = $harmonyOk
        GameRunning = $gameRunning
    }
}

function Get-RepositoryInfo {
    param($Dependencies)
    $result = [pscustomobject]@{
        Available = $false
        Branch = '未知'
        Commit = '未知'
        StatusText = '未知'
        Problems = @()
    }
    if (-not $Dependencies.GitAvailable) {
        $result.Problems = @('找不到 git 命令，无法读取原仓库分支、提交和工作区状态。')
        return $result
    }
    $problems = New-Object System.Collections.ArrayList
    $branchResult = Invoke-NativeCommand $Dependencies.GitPath @('-C', $script:RepoRoot, 'rev-parse', '--abbrev-ref', 'HEAD')
    if ($branchResult.Code -eq 0 -and $branchResult.Text -ne '') {
        $result.Branch = $branchResult.Text.Trim()
        if ($result.Branch -ceq 'HEAD') { $result.Branch = '游离 HEAD' }
    }
    else {
        $symbolic = Invoke-NativeCommand $Dependencies.GitPath @('-C', $script:RepoRoot, 'symbolic-ref', '--short', 'HEAD')
        if ($symbolic.Code -eq 0 -and $symbolic.Text -ne '') { $result.Branch = $symbolic.Text.Trim() }
        else { [void]$problems.Add('无法读取原仓库分支。') }
    }
    $commitResult = Invoke-NativeCommand $Dependencies.GitPath @('-C', $script:RepoRoot, 'rev-parse', 'HEAD')
    if ($commitResult.Code -eq 0 -and $commitResult.Text -ne '') { $result.Commit = $commitResult.Text.Trim() }
    else {
        $result.Commit = '（尚无提交）'
        [void]$problems.Add('原仓库没有可读取的提交。')
    }
    $statusResult = Invoke-NativeCommand $Dependencies.GitPath @('-C', $script:RepoRoot, 'status', '--short')
    if ($statusResult.Code -eq 0) {
        $result.StatusText = $statusResult.Text
        $result.Available = $true
    }
    else {
        [void]$problems.Add('无法读取原仓库工作区状态：' + $statusResult.Text)
    }
    $result.Problems = @($problems.ToArray())
    return $result
}

function Get-ToolFileList {
    param($Suite)
    $toolDir = Join-Path $script:RepoRoot $Suite.ToolRel
    if (-not (Test-Path -LiteralPath $toolDir -PathType Container)) {
        throw "工具目录不存在：$($Suite.ToolRel)"
    }
    if (Test-ReparsePoint $toolDir) { throw "工具目录是目录联接或符号链接：$($Suite.ToolRel)" }
    $files = New-Object System.Collections.ArrayList
    foreach ($entry in [System.IO.Directory]::GetFiles($toolDir)) {
        if (Test-ReparsePoint $entry) { throw "工具目录包含符号链接文件：$entry" }
        $name = [System.IO.Path]::GetFileName($entry)
        $ext = [System.IO.Path]::GetExtension($name).ToLowerInvariant()
        if ($name -ceq '.gitignore' -or $script:AllowedTopExtensions -contains $ext) {
            [void]$files.Add($Suite.ToolRel + '\' + $name)
        }
    }
    $testsDir = Join-Path $toolDir 'Tests'
    if (Test-Path -LiteralPath $testsDir) {
        foreach ($relative in @(Get-RelativeFilesSafe -Root $testsDir -ExcludeDirectoryNames $script:ExcludedDirectoryNames -ExcludeExtensions $script:ExcludedExtensions)) {
            [void]$files.Add($Suite.ToolRel + '\Tests\' + $relative)
        }
    }
    if ($Suite.SourceGen) {
        $sourceGenDir = Join-Path $toolDir 'SourceGen'
        if (Test-Path -LiteralPath $sourceGenDir) {
            foreach ($relative in @(Get-RelativeFilesSafe -Root $sourceGenDir -ExcludeDirectoryNames $script:ExcludedDirectoryNames -ExcludeExtensions $script:ExcludedExtensions)) {
                $ext = [System.IO.Path]::GetExtension($relative).ToLowerInvariant()
                if ($script:AllowedSourceExtensions -contains $ext) {
                    [void]$files.Add($Suite.ToolRel + '\SourceGen\' + $relative)
                }
            }
        }
    }
    return @($files.ToArray())
}

function Get-SuiteDependencyProblems {
    param($Suite, $Dependencies)
    $problems = New-Object System.Collections.ArrayList
    if (-not $Dependencies.PowerShellExeExists) {
        [void]$problems.Add("找不到 Windows PowerShell 子进程：$($Dependencies.PowerShellExe)")
    }
    if (-not $Dependencies.DotnetAvailable) {
        [void]$problems.Add('找不到 dotnet 命令。')
    }
    elseif (-not $Dependencies.DotnetSdk8Ok) {
        [void]$problems.Add('缺少 .NET 8 SDK；当前 dotnet --list-sdks 为：' + ($Dependencies.DotnetSdks -join '; '))
    }
    if ($Suite.NeedsGit -and -not $Dependencies.GitAvailable) {
        [void]$problems.Add('找不到 git 命令（RouteCheck 完整自测需要 Git 仓库操作）。')
    }
    if ($Suite.NeedsGetFileHash -and -not $Dependencies.GetFileHashAvailable) {
        [void]$problems.Add('当前 Windows PowerShell 找不到 Get-FileHash 命令。')
    }
    if ($Suite.NeedsHarmony) {
        if (-not $Dependencies.HarmonyExists) {
            [void]$problems.Add("找不到 Harmony 2.3.3 程序集：$($Dependencies.HarmonyPath)")
        }
        elseif (-not $Dependencies.HarmonyOk) {
            [void]$problems.Add("Harmony 程序集版本不是 2.3.3：$($Dependencies.HarmonyPath)，实际版本 $($Dependencies.HarmonyVersion)")
        }
    }
    return @($problems.ToArray())
}

# 每套使用独立 Windows 作业对象。超时按句柄清理本轮后代，无需枚举系统进程。
# 若机器不支持嵌套作业或禁用了 Add-Type，保留按子进程 PID 终止树的方式。
try {
    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class OfflineCheckJob {
    [DllImport("kernel32.dll", EntryPoint="CreateJobObjectW")]
    public static extern IntPtr Create(IntPtr attributes, IntPtr name);
    [DllImport("kernel32.dll", EntryPoint="AssignProcessToJobObject")]
    public static extern bool Assign(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll", EntryPoint="TerminateJobObject")]
    public static extern bool Terminate(IntPtr job, uint exitCode);
    [DllImport("kernel32.dll", EntryPoint="CloseHandle")]
    public static extern bool Close(IntPtr handle);
}
"@
} catch { Write-Host '作业对象不可用，超时将按本次子进程 PID 处理。' }

function Invoke-ChildSelfTest {
    param([string]$ScriptPath, [string]$WorkingDirectory, [int]$TimeoutSeconds)
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $result = [pscustomobject]@{
        Started = $false
        ProcessId = $null
        ExitCode = $null
        TimedOut = $false
        TimeoutSeconds = $TimeoutSeconds
        LaunchError = ''
        StdOut = ''
        StdErr = ''
        StopResult = ""
        DurationSeconds = 0
    }
    $proc = $null
    $job = [IntPtr]::Zero
    $assigned = $false
    try {
        if (-not (Test-Path -LiteralPath $script:PowerShellExe -PathType Leaf)) { throw "找不到 Windows PowerShell：$($script:PowerShellExe)" }
        $escaped = $ScriptPath.Replace("'", "''")
        # 前一个工具可能将控制台切到 UTF-8。Windows PowerShell 写入管道时可能带 BOM，
        # 隐藏的子进程却仍按系统代码页读取。用 UTF-8 识别带或不带 BOM 的同一条放行指令。
        $wrapper = "`$gate = [IO.StreamReader]::new([Console]::OpenStandardInput(), [Text.Encoding]::UTF8, `$true); " +
                   "if (`$gate.ReadLine() -cne 'run') { [Console]::Error.WriteLine('Invalid OfflineCheck start signal'); exit 1 }; " +
                   "[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding(`$false); " +
                   "`$OutputEncoding = New-Object System.Text.UTF8Encoding(`$false); " +
                   "`$ErrorActionPreference = 'Stop'; " +
                   "try { & '$escaped'; `$code = `$LASTEXITCODE; if (`$null -eq `$code) { `$code = 0 } } " +
                   "catch { Write-Error `$_; `$code = 1 }; exit `$code"
        $psi = New-Object System.Diagnostics.ProcessStartInfo
        $psi.FileName = $script:PowerShellExe
        $psi.Arguments = '-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command "' + $wrapper + '"'
        $psi.WorkingDirectory = $WorkingDirectory
        $psi.RedirectStandardInput = $true
        $psi.UseShellExecute = $false
        $psi.RedirectStandardOutput = $true
        $psi.RedirectStandardError = $true
        $psi.CreateNoWindow = $true
        $psi.StandardOutputEncoding = New-Object System.Text.UTF8Encoding($false)
        $psi.StandardErrorEncoding = New-Object System.Text.UTF8Encoding($false)
        $proc = New-Object System.Diagnostics.Process
        $proc.StartInfo = $psi
        [void]$proc.Start()
        $result.Started = $true
        $result.ProcessId = $proc.Id

        $outTask = $proc.StandardOutput.ReadToEndAsync()
        $errTask = $proc.StandardError.ReadToEndAsync()
        # 先让子进程加入作业，再放行脚本，防止它抢先启动孙进程。
        if ('OfflineCheckJob' -as [type]) {
            $job = [OfflineCheckJob]::Create([IntPtr]::Zero, [IntPtr]::Zero)
            if ($job -ne [IntPtr]::Zero) { $assigned = [OfflineCheckJob]::Assign($job, $proc.Handle) }
        }
        $proc.StandardInput.WriteLine('run')
        $proc.StandardInput.Close()
        $milliseconds = [int]($TimeoutSeconds * 1000)
        if (-not $proc.WaitForExit($milliseconds)) {
            $result.TimedOut = $true
            $stopped = $assigned -and [OfflineCheckJob]::Terminate($job, 1)
            if (-not $stopped -and -not $proc.HasExited) {
                try {
                    $taskKill = Join-Path $env:SystemRoot 'System32\taskkill.exe'
                    $killProc = Start-Process -FilePath $taskKill -ArgumentList @('/PID', [string]$proc.Id, '/T', '/F') -WindowStyle Hidden -PassThru
                    $stopped = $killProc.WaitForExit(5000) -and $killProc.ExitCode -eq 0
                    $killProc.Dispose()
                } catch { $stopped = $false }
            }
            if (-not $stopped -or -not $proc.WaitForExit(5000)) {
                if (-not $proc.HasExited) { try { $proc.Kill() } catch { } }
                $result.StopResult = '未能确认本次子进程树全部终止，请核对残留进程'
            } else { $result.StopResult = '已终止本次子进程树' }
        }
        # 若子进程退出而后代仍占用管道，不得无限等待或声称日志完整。
        if ($outTask.Wait(5000) -and $errTask.Wait(5000)) {
            $result.StdOut = $outTask.GetAwaiter().GetResult()
            $result.StdErr = $errTask.GetAwaiter().GetResult()
        } else {
            $result.LaunchError = '子进程日志未能在限定时间内读完。'
        }
        if ($proc.HasExited) { $result.ExitCode = $proc.ExitCode }
    }
    catch {
        $result.LaunchError = $_.Exception.Message
    }
    finally {
        if ($job -ne [IntPtr]::Zero) { [void][OfflineCheckJob]::Close($job) }
        if ($null -ne $proc) { $proc.Dispose() }
        $sw.Stop()
        $result.DurationSeconds = $sw.Elapsed.TotalSeconds
    }
    return $result
}

function Format-DurationText {
    param([double]$Seconds)
    if ($Seconds -lt 60) { return ("{0:0.0} 秒" -f $Seconds) }
    $minutes = [int][Math]::Floor($Seconds / 60)
    $remain = $Seconds - $minutes * 60
    if ($remain -lt 0) { $remain = 0 }
    return ("{0} 分 {1:0.0} 秒" -f $minutes, $remain)
}

function Format-StatusText {
    param([int]$Status)
    return "$Status（$(Get-StatusDescription $Status)）"
}

function Format-MultilineField {
    param([string]$Text, [string]$Prefix = '    ')
    if ([string]::IsNullOrEmpty($Text)) { return @("$Prefix（无改动）") }
    return @($Text -split "`n" | ForEach-Object { $Prefix + $_.TrimEnd() })
}

function New-SuiteOutcome {
    param($Definition)
    return [pscustomobject]@{
        Definition = $Definition
        Executed = $false
        SkipReasons = @()
        ChildStarted = $false
        TimedOut = $false
        ExitCode = $null
        StartTime = $null
        EndTime = $null
        DurationSeconds = 0
        LaunchError = ''
        StdOut = ''
        StdErr = ''
        StdOutPath = ''
        StdErrPath = ''
        LogWriteProblems = @()
        EvidenceDir = ''
        EvidenceProblems = @()
        Summary = $null
        FirstReport = $null
        SecondReport = $null
        Pair = $null
        BehaviorStatus = 4
        FormalReliable = $false
        FormalAcceptable = $false
        ReportedFormalMismatch = ''
        AcceptanceProblems = @()
    }
}

function Get-BriefListText {
    param([object[]]$Items, [int]$Limit = 3)
    $arr = @($Items)
    if ($arr.Count -eq 0) { return '无' }
    $shown = @($arr | Select-Object -First $Limit)
    $text = ($shown -join '；')
    if ($arr.Count -gt $Limit) { $text += "；另有 $($arr.Count - $Limit) 项，详见对应完整自测汇总。" }
    return $text
}

# 主流程
$dependencies = $null
$repoBefore = $null
$repoAfter = $null
$oldReportSnapshotBefore = $null
$oldReportSnapshotAfter = $null
$globalProblems = New-Object System.Collections.ArrayList
$topOutcomeLines = @()
$suiteOutcomes = New-Object System.Collections.ArrayList
$fileRecords = New-Object System.Collections.ArrayList
$prepProblems = @{
    'RouteCheck' = New-Object System.Collections.ArrayList
    'SpeechCheck' = New-Object System.Collections.ArrayList
    'LifecycleCheck' = New-Object System.Collections.ArrayList
    'TeleportCheck' = New-Object System.Collections.ArrayList
}
$fileLookup = New-Object 'System.Collections.Generic.Dictionary[string,object]' ([System.StringComparer]::OrdinalIgnoreCase)
$cleanupResult = [pscustomobject]@{ Success = $true; Message = '尚未创建临时目录。' }
$reportText = ''
$reportPath = ''
$accepted = $false
$combinedStatus = 4
$entryExitCode = 1
$topSummaryLines = @()
$runDirectoryName = ''
$reportRoots = @(
    (Join-Path $script:ToolDir 'reports'),
    (Join-Path $script:RepoRoot 'tools\RouteCheck\reports'),
    (Join-Path $script:RepoRoot 'tools\SpeechCheck\reports'),
    (Join-Path $script:RepoRoot 'tools\LifecycleCheck\reports'),
    (Join-Path $script:RepoRoot 'tools\TeleportCheck\reports')
)

try {
    Ensure-OutputRootDirectory $script:ReportsRoot
    $dependencies = Get-DependencyInfo
    $script:PowerShellExe = $dependencies.PowerShellExe
    $repoBefore = Get-RepositoryInfo $dependencies

    # 本轮开始前先核对并记录既有报告，之后只在新建目录中写本轮结果。
    $oldReportSnapshotBefore = Get-ReportSnapshot -Roots $reportRoots
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $suffix = [Guid]::NewGuid().ToString('N').Substring(0, 8)
    $runDirectoryName = "$stamp-$suffix"
    $script:RunDir = Join-Path $script:ReportsRoot $runDirectoryName
    while (Test-Path -LiteralPath $script:RunDir) {
        $suffix = [Guid]::NewGuid().ToString('N').Substring(0, 8)
        $runDirectoryName = "$stamp-$suffix"
        $script:RunDir = Join-Path $script:ReportsRoot $runDirectoryName
    }
    Ensure-DescendantDirectory $script:ReportsRoot $script:RunDir

    $script:TempRoot = Join-Path $env:TEMP ('OC-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    while (Test-Path -LiteralPath $script:TempRoot) {
        $script:TempRoot = Join-Path $env:TEMP ('OC-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    }
    [void][System.IO.Directory]::CreateDirectory($script:TempRoot)

    foreach ($suite in $script:SuiteDefinitions) {
        $outcome = New-SuiteOutcome $suite
        [void]$suiteOutcomes.Add($outcome)
    }

    # 每套的依赖和工具清单。
    foreach ($outcome in $suiteOutcomes) {
        $suite = $outcome.Definition
        foreach ($problem in @(Get-SuiteDependencyProblems $suite $dependencies)) {
            [void]$prepProblems[$suite.Id].Add($problem)
        }
        $toolDir = Join-Path $script:RepoRoot $suite.ToolRel
        if (-not (Test-Path -LiteralPath $toolDir -PathType Container)) {
            [void]$prepProblems[$suite.Id].Add("缺少工具目录：$($suite.ToolRel)")
            continue
        }
        foreach ($required in $suite.RequiredToolFiles) {
            if (-not (Test-Path -LiteralPath (Join-Path $toolDir $required) -PathType Leaf)) {
                [void]$prepProblems[$suite.Id].Add("缺少工具文件：$($suite.ToolRel)\$required")
            }
        }
        foreach ($sourceRel in $suite.InputFiles) {
            if (-not (Test-Path -LiteralPath (Join-Path $script:RepoRoot $sourceRel) -PathType Leaf)) {
                [void]$prepProblems[$suite.Id].Add("缺少正式输入：$sourceRel")
            }
        }
        try {
            foreach ($rel in @(Get-ToolFileList $suite)) {
                if (-not $fileLookup.ContainsKey($rel)) {
                    $fileLookup[$rel] = [pscustomobject]@{ RelPath = $rel; Suites = @($suite.Id); Category = '工具文件' }
                }
            }
        }
        catch {
            [void]$prepProblems[$suite.Id].Add("无法读取工具文件：$($_.Exception.Message)")
        }
        foreach ($sourceRel in $suite.InputFiles) {
            if ($fileLookup.ContainsKey($sourceRel)) {
                if (@($fileLookup[$sourceRel].Suites) -notcontains $suite.Id) {
                    $fileLookup[$sourceRel].Suites = @($fileLookup[$sourceRel].Suites) + $suite.Id
                }
            }
            else {
                $fileLookup[$sourceRel] = [pscustomobject]@{ RelPath = $sourceRel; Suites = @($suite.Id); Category = '正式输入' }
            }
        }
    }

    # 复制当前工作区内容，不取 HEAD，不复制 .git、bin、obj、generated、reports。
    $copyRoot = $script:TempRoot
    foreach ($spec in $fileLookup.Values) {
        $sourceFull = Join-Path $script:RepoRoot $spec.RelPath
        $targetFull = Join-Path $copyRoot $spec.RelPath
        $record = [pscustomobject]@{
            RelPath = $spec.RelPath
            Category = $spec.Category
            Suites = @($spec.Suites)
            SourcePath = $sourceFull
            TargetPath = $targetFull
            BeforeHash = ''
            CopyHash = ''
            AfterCopySourceHash = ''
            AfterRunSourceHash = ''
            CopyOk = $false
        }
        try {
            if (Test-ReparsePoint $sourceFull) { throw '源文件是目录联接或符号链接' }
            $parent = Split-Path -Parent $targetFull
            if ($parent) { [void][System.IO.Directory]::CreateDirectory($parent) }
            if (Test-Path -LiteralPath $targetFull) { throw '目标文件已存在' }
            $before = Get-Sha256Hex $sourceFull
            [System.IO.File]::Copy($sourceFull, $targetFull, $false)
            $copyHash = Get-Sha256Hex $targetFull
            $after = Get-Sha256Hex $sourceFull
            $record.BeforeHash = $before
            $record.CopyHash = $copyHash
            $record.AfterCopySourceHash = $after
            $record.CopyOk = ($before -eq $copyHash -and $after -eq $copyHash)
            if (-not $record.CopyOk) {
                foreach ($suiteId in $spec.Suites) { [void]$prepProblems[$suiteId].Add("复制前后内容不一致：$($spec.RelPath)") }
                [void]$globalProblems.Add("复制正式输入或工具文件时内容发生变化：$($spec.RelPath)")
            }
        }
        catch {
            $record.CopyOk = $false
            foreach ($suiteId in $spec.Suites) { [void]$prepProblems[$suiteId].Add("无法复制 $($spec.RelPath)：$($_.Exception.Message)") }
            [void]$globalProblems.Add("复制 $($spec.RelPath) 失败：$($_.Exception.Message)")
        }
        [void]$fileRecords.Add($record)
    }

    foreach ($outcome in $suiteOutcomes) {
        $suite = $outcome.Definition
        $outcome.SkipReasons = @($prepProblems[$suite.Id].ToArray())
        if ($suite.NeedsGit -and $dependencies.GitAvailable) {
            $gitInit = Invoke-NativeCommand $dependencies.GitPath @('-C', $script:TempRoot, 'init', '-q')
            if ($gitInit.Code -ne 0) {
                $outcome.SkipReasons = @($outcome.SkipReasons) + "无法在运行副本中初始化临时 Git 仓库：$($gitInit.Text)"
            }
        }
    }

    # 逐套串行运行，使用独立 Windows PowerShell 子进程。
    foreach ($outcome in $suiteOutcomes) {
        $suite = $outcome.Definition
        Write-Host ("[{0}/{1}] {2} 开始。" -f $suite.Number, $script:SuiteDefinitions.Count, $suite.DisplayWithTool)
        if ($outcome.SkipReasons.Count -gt 0) {
            Write-Host ("    未执行：{0}" -f ($outcome.SkipReasons -join '；'))
            Write-Host ("[{0}/{1}] {2} 结束：未执行。" -f $suite.Number, $script:SuiteDefinitions.Count, $suite.DisplayWithTool)
            $outcome.AcceptanceProblems = @($outcome.AcceptanceProblems) + ('未执行：' + ($outcome.SkipReasons -join '；'))
            continue
        }
        $suiteDir = Join-Path $script:RunDir $suite.Id
        Ensure-DescendantDirectory $script:RunDir $suiteDir
        $outcome.Executed = $true
        $outcome.StartTime = Get-Date
        $scriptPath = Join-Path $script:TempRoot $suite.ScriptRel
        $child = Invoke-ChildSelfTest -ScriptPath $scriptPath -WorkingDirectory $script:TempRoot -TimeoutSeconds $script:SuiteTimeoutSeconds
        $outcome.EndTime = Get-Date
        $outcome.ChildStarted = $child.Started
        $outcome.TimedOut = $child.TimedOut
        $outcome.ExitCode = $child.ExitCode
        $outcome.DurationSeconds = $child.DurationSeconds
        $outcome.LaunchError = $child.LaunchError
        if ($child.TimedOut) { $outcome.AcceptanceProblems += "完整自测脚本超过 $($script:SuiteTimeoutSeconds) 秒未结束，$($child.StopResult)。" }
        if ($child.Started -and $child.LaunchError) { $outcome.AcceptanceProblems += $child.LaunchError }
        $outcome.StdOut = $child.StdOut
        $outcome.StdErr = $child.StdErr
        $outcome.StdOutPath = Join-Path $suiteDir '完整自测标准输出.txt'
        $outcome.StdErrPath = Join-Path $suiteDir '完整自测标准错误.txt'
        try { Write-NewTextFile $script:RunDir $outcome.StdOutPath $child.StdOut $true }
        catch { $outcome.LogWriteProblems = @($outcome.LogWriteProblems) + "标准输出日志写入失败：$($_.Exception.Message)" }
        try { Write-NewTextFile $script:RunDir $outcome.StdErrPath $child.StdErr $true }
        catch { $outcome.LogWriteProblems = @($outcome.LogWriteProblems) + "标准错误日志写入失败：$($_.Exception.Message)" }

        if (-not $child.Started) {
            Write-Host ("    未启动：{0}" -f $child.LaunchError)
        }
        elseif ($child.TimedOut) {
            Write-Host ("    超时：超过 {0} 秒，$($child.StopResult)；耗时 {1}。" -f $script:SuiteTimeoutSeconds, (Format-DurationText $child.DurationSeconds))
        }
        else {
            Write-Host ("    结束：退出码 {0}，耗时 {1}。" -f $child.ExitCode, (Format-DurationText $child.DurationSeconds))
        }

        $sourceReports = Join-Path $script:TempRoot ($suite.ToolRel + '\reports')
        $outcome.EvidenceDir = Join-Path $suiteDir 'reports'
        try {
            if (Test-Path -LiteralPath $sourceReports) {
                Copy-DirectoryTreeSafe -SourceDir $sourceReports -DestinationBase $script:RunDir -DestinationDir $outcome.EvidenceDir
            }
        }
        catch {
            $outcome.EvidenceProblems = @($outcome.EvidenceProblems) + "复制本轮报告证据失败：$($_.Exception.Message)"
        }
    }

    # 读取本轮证据并形成两层结论；不读取完整自测控制台日志来做判断。
    foreach ($outcome in $suiteOutcomes) {
        $suite = $outcome.Definition
        $suiteDir = Join-Path $script:RunDir $suite.Id
        if (-not $outcome.Executed) {
            $outcome.BehaviorStatus = 4
            continue
        }
        $summaryPath = Join-Path $suiteDir $suite.SummaryRel
        $firstPath = Join-Path $suiteDir $suite.FirstReportRel
        $secondPath = Join-Path $suiteDir $suite.SecondReportRel
        try {
            $outcome.Summary = Get-SummaryReport -Tool $suite.Id -Path $summaryPath -ExpectedRepoRoot $script:TempRoot -ExpectedToolDir (Join-Path $script:TempRoot $suite.ToolRel) -ActualExitCode $outcome.ExitCode
            $outcome.FirstReport = Get-FormalReport -Tool $suite.Id -Path $firstPath
            $outcome.SecondReport = Get-FormalReport -Tool $suite.Id -Path $secondPath
            $outcome.Pair = Get-FormalPairAssessment -Tool $suite.Id -First $outcome.FirstReport -Second $outcome.SecondReport -CopyRoot $script:TempRoot
        }
        catch {
            $outcome.FirstReport = $null
            $outcome.BehaviorStatus = 4
            $outcome.AcceptanceProblems += "本套报告解析失败：$($_.Exception.Message)"
            continue
        }
        $outcome.BehaviorStatus = if ($outcome.Pair.Reliable) { $outcome.Pair.BehaviorStatus } else { 4 }
        $outcome.FormalReliable = $outcome.Pair.Reliable
        $outcome.FormalAcceptable = $outcome.Pair.AcceptFormal

        if (-not $outcome.ChildStarted) {
            $outcome.AcceptanceProblems = @($outcome.AcceptanceProblems) + ("完整自测脚本未启动：$($outcome.LaunchError)")
        }
        elseif (-not $outcome.TimedOut -and $outcome.ExitCode -ne 0) {
            $outcome.AcceptanceProblems = @($outcome.AcceptanceProblems) + ("完整自测脚本退出码 $($outcome.ExitCode)（验收期望 0）。")
        }
        foreach ($problem in $outcome.LogWriteProblems) { $outcome.AcceptanceProblems = @($outcome.AcceptanceProblems) + $problem }
        foreach ($problem in $outcome.EvidenceProblems) { $outcome.AcceptanceProblems = @($outcome.AcceptanceProblems) + $problem }

        $summary = $outcome.Summary
        if ($null -ne $summary) {
            foreach ($problem in $summary.InconsistencyProblems) {
                $outcome.AcceptanceProblems = @($outcome.AcceptanceProblems) + ("自测汇总：$problem")
            }
            if (-not $summary.FinalPassed) {
                $outcome.AcceptanceProblems = @($outcome.AcceptanceProblems) + ("自测汇总最终验收未通过：$($summary.FinalState)")
            }
            if ($null -ne $summary.ReportedFormalStatus -and $outcome.Pair.Reliable -and
                $summary.ReportedFormalStatus -ne $outcome.Pair.BehaviorStatus) {
                $outcome.ReportedFormalMismatch = "自测汇总记录主程序退出 $($summary.ReportedFormalStatus)，正式报告状态为 $($outcome.Pair.BehaviorStatus)。"
                $outcome.AcceptanceProblems = @($outcome.AcceptanceProblems) + $outcome.ReportedFormalMismatch
            }
        }

        foreach ($problem in $outcome.Pair.Problems) {
            $outcome.AcceptanceProblems = @($outcome.AcceptanceProblems) + ("正式报告：$problem")
        }
        if ($outcome.Pair.Reliable) {
            if ($outcome.Pair.BehaviorStatus -eq 3) {
                $labels = @($outcome.Pair.NewIssueLabels)
                $text = "正式检查状态 3（发现新增异常）"
                if ($labels.Count -gt 0) { $text += '：' + ($labels -join '、') }
                $outcome.AcceptanceProblems = @($outcome.AcceptanceProblems) + $text
                if ($outcome.ExitCode -eq 1 -and $summary -and -not $summary.FinalPassed) {
                    $outcome.AcceptanceProblems = @($outcome.AcceptanceProblems) + '完整自测脚本因正式检查新增异常而未以 0 退出；仍保留正式状态 3。'
                }
            }
            elseif (-not $outcome.Pair.AcceptFormal) {
                $outcome.AcceptanceProblems = @($outcome.AcceptanceProblems) + "正式检查状态 $($outcome.Pair.BehaviorStatus) 不属于可接受的 0 或 2。"
            }
        }
        else {
            $outcome.AcceptanceProblems = @($outcome.AcceptanceProblems) + '两次正式报告没有形成完整、身份正确且一致的可信结论。'
        }
    }

    # 结束后重新核对输入和原仓库，保护原有报告。
    $repoAfter = Get-RepositoryInfo $dependencies
    $oldReportSnapshotAfter = Get-ReportSnapshot -Roots $reportRoots -ExcludePath $script:RunDir
    $oldReportsCompare = Compare-ReportSnapshots -Before $oldReportSnapshotBefore -After $oldReportSnapshotAfter
    foreach ($problem in $oldReportsCompare.Problems) { [void]$globalProblems.Add($problem) }

    foreach ($record in $fileRecords) {
        if ($record.CopyOk) {
            try {
                if (Test-Path -LiteralPath $record.SourcePath) {
                    $record.AfterRunSourceHash = Get-Sha256Hex $record.SourcePath
                }
            }
            catch { $record.AfterRunSourceHash = '' }
            if ($record.AfterRunSourceHash -ne $record.BeforeHash) {
                [void]$globalProblems.Add("本批结果已过期：原仓库输入在运行期间发生变化：$($record.RelPath)")
            }
        }
    }
    if ($repoBefore.Available -and $repoAfter.Available) {
        if ($repoBefore.Branch -cne $repoAfter.Branch) { [void]$globalProblems.Add("原仓库分支在运行期间发生变化：$($repoBefore.Branch) -> $($repoAfter.Branch)") }
        if ($repoBefore.Commit -cne $repoAfter.Commit) { [void]$globalProblems.Add("原仓库提交在运行期间发生变化：$($repoBefore.Commit) -> $($repoAfter.Commit)") }
        if ($repoBefore.StatusText -cne $repoAfter.StatusText) { [void]$globalProblems.Add('原仓库工作区状态在运行期间发生变化。') }
    }

    # 汇总第一层和第二层。
    $reliableStatuses = @()
    foreach ($outcome in $suiteOutcomes) {
        if ($outcome.Pair -and $outcome.Pair.Reliable) { $reliableStatuses += [int]$outcome.Pair.BehaviorStatus }
        else { $reliableStatuses += 4 }
    }
    $combinedStatus = Get-CombinedFormalStatus -Statuses $reliableStatuses
    $accepted = $true
    foreach ($outcome in $suiteOutcomes) {
        if (-not $outcome.Executed -or $outcome.TimedOut -or $outcome.ExitCode -ne 0 -or
            $outcome.LogWriteProblems.Count -gt 0 -or $outcome.EvidenceProblems.Count -gt 0 -or
            -not $outcome.Pair -or -not $outcome.Pair.Reliable -or -not $outcome.Pair.AcceptFormal -or
            -not $outcome.Summary -or -not $outcome.Summary.AllGood) {
            $accepted = $false
        }
        if ($outcome.AcceptanceProblems.Count -gt 0) { $accepted = $false }
    }
    $cleanupResult = Remove-OwnedTempRoot $script:TempRoot
    if ($cleanupResult.Success) { $script:TempRootCleaned = $true }
    else { [void]$globalProblems.Add("临时副本清理失败：$($cleanupResult.Message)") }
    if ($globalProblems.Count -gt 0) { $accepted = $false }
    if (-not $oldReportsCompare.Ok) { $accepted = $false }
    $entryExitCode = if ($accepted) { 0 } else { 1 }

    # 生成本轮总报告。
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.AppendLine('WkAccess 统一离线检查总报告')
    $allFullTestsRan = @($suiteOutcomes | Where-Object { $_.Executed -and $_.ChildStarted -and -not $_.TimedOut }).Count -eq $suiteOutcomes.Count
    $confirmedNew = @()
    $confirmedNewCount = 0
    foreach ($outcome in $suiteOutcomes) {
        if ($outcome.Pair -and $outcome.Pair.Reliable -and $outcome.Pair.BehaviorStatus -eq 3) {
            $confirmedNewCount += [int]$outcome.FirstReport.NewCount
            foreach ($label in $outcome.Pair.NewIssueLabels) { $confirmedNew += "$($outcome.Definition.Id)：$label" }
        }
    }
    if ($accepted) {
        [void]$sb.AppendLine('本轮验收通过，四套检查均已完成，没有发现新增异常。')
    }
    elseif ($allFullTestsRan -and $confirmedNew.Count -gt 0) {
        [void]$sb.AppendLine('本轮验收未通过，四套完整自测均已执行，发现新增异常。')
    }
    elseif ($allFullTestsRan) {
        [void]$sb.AppendLine('本轮验收未通过，四套完整自测均已执行，但自测结论或证据一致性未通过。')
    }
    elseif ($confirmedNew.Count -gt 0) {
        [void]$sb.AppendLine('本轮验收未通过，部分完整自测未执行或未完成，同时已确认发现新增异常。')
    }
    else {
        [void]$sb.AppendLine('本轮验收未通过，部分完整自测未执行或未完成。')
    }

    $knownTotal = 0
    $warningTotal = 0
    foreach ($outcome in $suiteOutcomes) {
        if ($outcome.Pair -and $outcome.Pair.Reliable -and $outcome.FirstReport.Complete) {
            $report = $outcome.FirstReport
            if ($report.Kind -eq 'RouteCheck') {
                $knownTotal += [int]$report.KnownCount
                $warningTotal += [int]$report.WarningCount
            }
            else { $knownTotal += [int]$report.KnownCount }
        }
    }
    $behaviorPrefix = ''
    if ($combinedStatus -eq 0) { $behaviorPrefix = '模组当前没有已知问题或警告。' }
    elseif ($combinedStatus -eq 2) {
        if ($knownTotal -gt 0 -and $warningTotal -gt 0) { $behaviorPrefix = '模组仍有已知问题和路线警告。' }
        elseif ($knownTotal -gt 0) { $behaviorPrefix = '模组仍有已知问题。' }
        elseif ($warningTotal -gt 0) { $behaviorPrefix = '模组仍有路线警告。' }
        else { $behaviorPrefix = '模组仍有已知问题或警告。' }
    }
    elseif ($combinedStatus -eq 3) { $behaviorPrefix = '模组出现新增异常。' }
    else { $behaviorPrefix = '至少一套未能完成可信检查。' }
    [void]$sb.AppendLine($behaviorPrefix + "正式检查综合状态 $combinedStatus（$(Get-StatusDescription $combinedStatus)），统一入口退出 $entryExitCode。")

    foreach ($outcome in $suiteOutcomes) {
        $suite = $outcome.Definition
        if ($outcome.Pair -and $outcome.Pair.Reliable) {
            $report = $outcome.FirstReport
            if ($report.Kind -eq 'RouteCheck') {
                $line = "路线　$($report.RawCount) 条中加载 $($report.LoadedCount) 条，未加载 $($report.UnloadedCount) 条，警告 $($report.WarningCount) 条。"
                if ($report.NewCount -gt 0) { $line += "新增异常 $($report.NewCount) 项。" }
                [void]$sb.AppendLine($line)
            }
            elseif ($report.Kind -eq 'SpeechCheck') {
                $line = "语音　$($report.ScenarioExecuted) 个场景已完成，"
                if ($report.KnownCount -gt 0) {
                    $knownIds = @($report.KnownIssues | ForEach-Object { $_.Id })
                    if ($knownIds -contains 'PS-DIRECT-CURRENT-LOST') { $line += '直连失败时当前句 B 仍会漏送。' }
                    else { $line += "仍有已知问题 $($report.KnownCount) 项。" }
                }
                elseif ($report.NewCount -gt 0) { $line += "发现新增异常 $($report.NewCount) 项。" }
                else { $line += '未发现已知问题或新增异常。' }
                if ($report.KnownCount -gt 0 -and $report.NewCount -gt 0) { $line = $line.TrimEnd('。') + "，并发现新增异常 $($report.NewCount) 项。" }
                [void]$sb.AppendLine($line)
            }
            elseif ($report.Kind -eq 'TeleportCheck') {
                $line = "传送　$($report.ScenarioExecuted) 个场景已完成，"
                if ($report.NewCount -gt 0) { $line += "发现新增异常 $($report.NewCount) 项。" }
                else { $line += '未发现已知问题或新增异常。' }
                [void]$sb.AppendLine($line)
            }
            else {
                $line = "卸载与调度器　$($report.ScenarioExecuted) 个场景已完成，"
                $phrases = @()
                $knownIds = @($report.KnownIssues | ForEach-Object { $_.Id })
                if ($knownIds -contains 'LC-UNPATCH-OTHER') { $phrases += '仍会误删其他模组补丁' }
                if ($knownIds -contains 'LC-PUMP-AFTER-STOP') { $phrases += '停止后旧任务仍可能运行' }
                if ($report.KnownCount -gt 0 -and -not ($knownIds -contains 'LC-UNPATCH-OTHER') -and -not ($knownIds -contains 'LC-PUMP-AFTER-STOP')) {
                    $phrases += "仍有已知问题 $($report.KnownCount) 项"
                }
                if ($report.NewCount -gt 0) { $phrases += "发现新增异常 $($report.NewCount) 项" }
                if ($phrases.Count -eq 0) { $line += '未发现已知问题或新增异常。' }
                else { $line += ($phrases -join '，') + '。' }
                [void]$sb.AppendLine($line)
            }
        }
        elseif ($suite.Id -eq 'RouteCheck') { [void]$sb.AppendLine('路线　本次未完成，路线数量、已知未加载数量和警告数量未知。') }
        elseif ($suite.Id -eq 'SpeechCheck') { [void]$sb.AppendLine('语音　本次未完成，场景结果和已知问题数量未知。') }
        elseif ($suite.Id -eq 'TeleportCheck') { [void]$sb.AppendLine('传送　本次未完成，场景结果和问题数量未知。') }
        else { [void]$sb.AppendLine('卸载与调度器　本次未完成，场景结果和已知问题数量未知。') }
    }

    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('检查时间：' + $script:StartedAt.ToString('yyyy-MM-dd HH:mm:ss zzz'))
    [void]$sb.AppendLine('本轮结束：' + (Get-Date).ToString('yyyy-MM-dd HH:mm:ss zzz'))
    [void]$sb.AppendLine('本轮总耗时：' + (Format-DurationText ((Get-Date) - $script:StartedAt).TotalSeconds))
    [void]$sb.AppendLine('运行入口：' + $script:OfflineCheckEntry)
    [void]$sb.AppendLine('调用时工作目录：' + $script:CommandLineCwd)
    [void]$sb.AppendLine('原仓库根目录：' + $script:RepoRoot)
    [void]$sb.AppendLine('本轮运行副本：' + $script:TempRoot + '（' + $cleanupResult.Message + '）')
    [void]$sb.AppendLine('本轮证据目录：' + $script:RunDir)
    [void]$sb.AppendLine('本报告：' + (Join-Path $script:RunDir '离线检查总报告.txt'))
    [void]$sb.AppendLine('单项超时：' + $script:SuiteTimeoutSeconds + ' 秒。')
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('原仓库版本（来自原仓库本身，不是运行副本）：')
    [void]$sb.AppendLine('  分支：' + $repoBefore.Branch)
    [void]$sb.AppendLine('  提交：' + $repoBefore.Commit)
    [void]$sb.AppendLine('  运行前工作区状态：')
    foreach ($line in (Format-MultilineField $repoBefore.StatusText '    ')) { [void]$sb.AppendLine($line) }
    [void]$sb.AppendLine('  运行后工作区状态：')
    foreach ($line in (Format-MultilineField $repoAfter.StatusText '    ')) { [void]$sb.AppendLine($line) }
    $repoStable = ($repoBefore.Branch -ceq $repoAfter.Branch -and $repoBefore.Commit -ceq $repoAfter.Commit -and $repoBefore.StatusText -ceq $repoAfter.StatusText)
    [void]$sb.AppendLine('  分支、提交与工作区状态前后一致：' + ($(if ($repoStable) { '是' } else { '否' })))
    [void]$sb.AppendLine('说明：四套完整自测都在本轮隔离副本中运行。子报告里的“仓库根目录”“工具目录”“正式编译源码”等路径指向该运行副本，而不是原仓库；本报告和证据路径指向原仓库下的本轮证据目录。')
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('一、两层结果')
    [void]$sb.AppendLine('模组当前行为（第一层）：正式检查综合状态 ' + (Format-StatusText $combinedStatus))
    [void]$sb.AppendLine('统一验收（第二层）：' + ($(if ($accepted) { '通过' } else { '未通过' })))
    [void]$sb.AppendLine('统一入口退出码：' + $entryExitCode)
    $scriptExitText = @()
    foreach ($outcome in $suiteOutcomes) {
        $suite = $outcome.Definition
        $value = if (-not $outcome.Executed) { '未执行' } elseif ($outcome.TimedOut) { '超时' } elseif ($null -ne $outcome.ExitCode) { "$($outcome.ExitCode)" } else { '未启动' }
        $scriptExitText += "$($suite.DisplayName) $value"
    }
    [void]$sb.AppendLine('完整自测脚本实际退出码：' + ($scriptExitText -join '；') + '。')
    if ($confirmedNew.Count -eq 0) { [void]$sb.AppendLine('已确认的新增异常：无。') }
    else {
        [void]$sb.AppendLine('已确认的新增异常（按问题标识去重；正式报告计数共 ' + $confirmedNewCount + ' 项）：')
        foreach ($item in $confirmedNew) { [void]$sb.AppendLine('  ' + $item) }
    }
    [void]$sb.AppendLine('')

    [void]$sb.AppendLine('二、未通过原因')
    $allReasons = New-Object System.Collections.ArrayList
    foreach ($reason in $globalProblems) { [void]$allReasons.Add([string]$reason) }
    foreach ($outcome in $suiteOutcomes) {
        foreach ($reason in $outcome.AcceptanceProblems) { [void]$allReasons.Add("$($outcome.Definition.DisplayName)：$reason") }
    }
    $deDupReasons = @($allReasons | Select-Object -Unique)
    if ($deDupReasons.Count -eq 0) { [void]$sb.AppendLine('无。') }
    else {
        $index = 1
        foreach ($reason in $deDupReasons) { [void]$sb.AppendLine("$index. $reason"); $index++ }
    }
    [void]$sb.AppendLine('')

    [void]$sb.AppendLine('三、依赖与运行环境')
    [void]$sb.AppendLine('  Windows PowerShell：' + $dependencies.PowerShellVersion + '（' + $dependencies.PowerShellEdition + '）；实际启动的子进程：' + $dependencies.PowerShellExe + '（存在=' + $dependencies.PowerShellExeExists + '）')
    [void]$sb.AppendLine('  .NET SDK：' + $(if ($dependencies.DotnetSdk8Ok) { '已有 .NET 8 SDK' } else { '缺少 .NET 8 SDK' }) + '；dotnet：' + $dependencies.DotnetPath + '；版本：' + $dependencies.DotnetVersion)
    [void]$sb.AppendLine('  dotnet --list-sdks：')
    foreach ($line in $dependencies.DotnetSdks) { [void]$sb.AppendLine('    ' + $line) }
    [void]$sb.AppendLine('  Git：' + $(if ($dependencies.GitAvailable) { '可用' } else { '缺失' }) + '；路径：' + $dependencies.GitPath + '；版本：' + $dependencies.GitVersion)
    [void]$sb.AppendLine('  Get-FileHash（当前 Windows PowerShell）：' + $(if ($dependencies.GetFileHashAvailable) { '可用' } else { '缺失' }))
    [void]$sb.AppendLine('  Harmony 2.3.3：' + $(if ($dependencies.HarmonyOk) { '可用' } else { '缺失或版本不符' }) + '；路径：' + $dependencies.HarmonyPath + '；版本：' + $dependencies.HarmonyVersion)
    [void]$sb.AppendLine('  游戏进程：' + $(if ($dependencies.GameRunning) { '检测到游戏正在运行；本工具没有启动或关闭游戏，RouteCheck 的“未启动游戏时正常运行”检查可能因此失败。' } else { '未检测到游戏进程。' }))
    [void]$sb.AppendLine('')

    [void]$sb.AppendLine('四、原仓库输入与原有报告保护')
    [void]$sb.AppendLine('  原仓库分支、提交和工作区状态均来自原仓库的 Git 查询；子报告中的路径属于本轮隔离副本。')
    [void]$sb.AppendLine('  原有报告保护：' + $(if ($oldReportsCompare.Ok) { '通过' } else { '未通过' }) + '；检查前既有文件 ' + $oldReportSnapshotBefore.Files.Count + ' 个；本轮只新增独立运行目录，未清空旧 reports。')
    if (-not $oldReportsCompare.Ok) {
        foreach ($problem in $oldReportsCompare.Problems) { [void]$sb.AppendLine('    ' + $problem) }
    }
    [void]$sb.AppendLine('  正式输入与工具文件复制核对：')
    $copyBad = @($fileRecords | Where-Object { -not $_.CopyOk })
    [void]$sb.AppendLine('    源文件复制时与副本内容一致=' + $(if ($copyBad.Count -eq 0) { '是' } else { '否' }) + '；参与复制文件 ' + $fileRecords.Count + ' 个。')
    if ($copyBad.Count -gt 0) { foreach ($bad in $copyBad) { [void]$sb.AppendLine('    复制不一致：' + $bad.RelPath) } }
    [void]$sb.AppendLine('  正式输入核对（运行前哈希与运行后哈希）：')
    foreach ($rel in $script:AllFormalInputs) {
        $record = $fileRecords | Where-Object { $_.RelPath -ceq $rel } | Select-Object -First 1
        if ($null -eq $record) { [void]$sb.AppendLine('    ' + $rel + '：未参与本轮复制。') }
        else {
            [void]$sb.AppendLine('    ' + $rel)
            [void]$sb.AppendLine('      运行前=' + $(if ($record.BeforeHash) { $record.BeforeHash } else { '不可用' }) + '；复制时=' + $(if ($record.CopyHash) { $record.CopyHash } else { '不可用' }) + '；运行后=' + $(if ($record.AfterRunSourceHash) { $record.AfterRunSourceHash } else { '不可用' }) + '；一致=' + ($record.CopyOk -and $record.AfterRunSourceHash -eq $record.BeforeHash))
        }
    }
    [void]$sb.AppendLine('  原仓库输入变化：' + $(if (@($globalProblems | Where-Object { $_ -match '本批结果已过期' }).Count -eq 0) { '未发现' } else { '有，本批结果已过期，详见未通过原因' }))
    [void]$sb.AppendLine('')

    foreach ($outcome in $suiteOutcomes) {
        $suite = $outcome.Definition
        [void]$sb.AppendLine((@('五', '六', '七', '八')[$suite.Number - 1]) + '、' + $suite.DisplayWithTool)
        if (-not $outcome.Executed) {
            [void]$sb.AppendLine('执行情况：未执行。')
            if ($outcome.SkipReasons.Count -gt 0) { [void]$sb.AppendLine('未执行原因：' + ($outcome.SkipReasons -join '；')) }
            else { [void]$sb.AppendLine('未执行原因：前置条件不满足。') }
            [void]$sb.AppendLine('本轮没有产生该套正式报告，未使用旧报告或输出目录外的同名文件。')
            [void]$sb.AppendLine('')
            continue
        }
        [void]$sb.AppendLine('执行情况：已执行；开始 ' + $outcome.StartTime.ToString('yyyy-MM-dd HH:mm:ss') + '；耗时 ' + (Format-DurationText $outcome.DurationSeconds) + '；完整自测脚本退出码：' + $(if ($outcome.TimedOut) { '超时（无有效退出码）' } elseif ($null -ne $outcome.ExitCode) { "$($outcome.ExitCode)" } else { '未启动' }) + '。')
        [void]$sb.AppendLine('启动方式：独立 Windows PowerShell 子进程，-NoProfile -NonInteractive -ExecutionPolicy Bypass；为统一日志编码，外层设置 UTF-8 后调用下列脚本；脚本自身路径不变。')
        [void]$sb.AppendLine('脚本：' + (Join-Path $script:TempRoot $suite.ScriptRel))
        [void]$sb.AppendLine('标准输出日志：' + $outcome.StdOutPath)
        [void]$sb.AppendLine('标准错误日志：' + $outcome.StdErrPath)
        [void]$sb.AppendLine('自测汇总：' + (Join-Path (Join-Path $script:RunDir $suite.Id) $suite.SummaryRel))
        [void]$sb.AppendLine('该套本轮 reports 完整保留目录（含 verification、原始事件和故障对照证据）：' + (Join-Path (Join-Path $script:RunDir $suite.Id) 'reports'))
        if ($null -ne $outcome.Summary) {
            $s = $outcome.Summary
            [void]$sb.AppendLine('  工具自身测试状态：' + $s.ToolState)
            [void]$sb.AppendLine('  工具自身检查：' + $s.ToolCheckPassCount + ' 项通过，' + $s.ToolCheckFailCount + ' 项未通过。')
            [void]$sb.AppendLine('  正式检查汇总行：' + $s.FormalCheckPassCount + ' 项通过，' + $s.FormalCheckFailCount + ' 项未通过。')
            [void]$sb.AppendLine('  自测汇总记录的自身退出状态：' + $s.RecordedExitCode + '；最终验收状态：' + $s.FinalState + '。')
            if ($s.ReportedFormalStatus -ne $null) { [void]$sb.AppendLine('  自测汇总记录的主程序正式退出码：' + $s.ReportedFormalStatus + '。') }
            if (@($s.FailedToolRows).Count -gt 0 -or @($s.FailedFormalRows).Count -gt 0) {
                [void]$sb.AppendLine('  未通过检查行：' + (Get-BriefListText (@($s.FailedToolRows) + @($s.FailedFormalRows)) 5))
            }
        }
        else { [void]$sb.AppendLine('自测汇总：未能读取。') }
        [void]$sb.AppendLine('两次正式报告：')
        [void]$sb.AppendLine('  第一次：' + (Join-Path (Join-Path $script:RunDir $suite.Id) $suite.FirstReportRel))
        [void]$sb.AppendLine('  第二次：' + (Join-Path (Join-Path $script:RunDir $suite.Id) $suite.SecondReportRel))
        if ($null -ne $outcome.FirstReport) {
            [void]$sb.AppendLine('    第一次读取：存在=' + $outcome.FirstReport.ReadOk + '；退出码=' + $(if ($outcome.FirstReport.ExitCodeKnown) { $outcome.FirstReport.ExitCode } else { '未知' }) + '；完整=' + $outcome.FirstReport.Complete + '。')
            [void]$sb.AppendLine('    第二次读取：存在=' + $outcome.SecondReport.ReadOk + '；退出码=' + $(if ($outcome.SecondReport.ExitCodeKnown) { $outcome.SecondReport.ExitCode } else { '未知' }) + '；完整=' + $outcome.SecondReport.Complete + '。')
        }
        if ($outcome.FormalReliable) {
            $report = $outcome.FirstReport
            [void]$sb.AppendLine('两次正式报告的一致性：关键结论、问题分类和关键场景状态一致（忽略检查时间、线程编号、精确回调次数等动态记录）。')
            if ($suite.Id -eq 'RouteCheck') {
                [void]$sb.AppendLine('正式数字：原始路线 ' + $report.RawCount + ' 条；实际加载 ' + $report.LoadedCount + ' 条；未加载 ' + $report.UnloadedCount + ' 条；失败 ' + $report.FailedCount + ' 项（已知 ' + $report.KnownCount + '，新增 ' + $report.NewCount + '）；警告 ' + $report.WarningCount + ' 条。')
                [void]$sb.AppendLine('关键结果：正向 ' + $report.ForwardSuccess + '/' + $report.ForwardTested + '；双向反向 ' + $report.ReverseSuccess + '/' + $report.ReverseTested + '；单向 ' + $report.OneWayForwardSuccess + '/' + $report.OneWayForwardTotal + '，完整库未误用 ' + $report.OneWayLibrarySafe + '/' + $report.OneWayLibraryTotal + '；边界 ' + $report.BoundaryPass + '/' + $report.BoundaryTotal + '。')
                [void]$sb.AppendLine('警告说明：' + $report.WarningCount + ' 条是几何/结构警告，不等同于 ' + $report.WarningCount + ' 个已确认缺陷；详见正式报告。')
            }
            elseif ($suite.Id -eq 'SpeechCheck') {
                [void]$sb.AppendLine('正式数字：场景 ' + $report.ScenarioExecuted + '/' + $report.ScenarioTotal + '；已知问题 ' + $report.KnownCount + ' 项；新增问题 ' + $report.NewCount + ' 项；未执行 ' + $report.UnexecutedCount + ' 项。')
                [void]$sb.AppendLine('场景状态：')
                foreach ($sr in @($report.ScenarioResults | Sort-Object Id)) { [void]$sb.AppendLine('    ' + $sr.Id + '：' + $sr.Status) }
            }
            else {
                [void]$sb.AppendLine('正式数字：场景 ' + $report.ScenarioExecuted + '/' + $report.ScenarioTotal + '；健康 ' + $report.HealthyCount + '；已知问题 ' + $report.KnownCount + ' 项（' + $report.KnownScenarioCount + ' 个场景）；新增问题 ' + $report.NewCount + ' 项（' + $report.NewScenarioCount + ' 个场景）；未完成 ' + $report.UnexecutedCount + ' 项。')
                [void]$sb.AppendLine('场景状态：')
                foreach ($sr in @($report.ScenarioResults | Sort-Object Id)) { [void]$sb.AppendLine('    ' + $sr.Id + '：' + $sr.Status) }
                if (@($report.KnownIssues | Where-Object { $_.Id -eq 'LC-UNPATCH-OTHER' }).Count -gt 0) {
                    [void]$sb.AppendLine('根因说明：H01 的 Shared 与 OtherOnly 两处补丁丢失合并为同一个已知根因 LC-UNPATCH-OTHER，不按补丁个数重复计数。')
                }
                if (@($report.KnownIssues | Where-Object { $_.Id -eq 'LC-PUMP-AFTER-STOP' }).Count -gt 0) {
                    [void]$sb.AppendLine('根因说明：T03 停止后可能出现的多次旧回调合并为同一个已知根因 LC-PUMP-AFTER-STOP，不按回调次数重复计数。')
                }
            }
            if ($report.KnownIssues.Count -eq 0) { [void]$sb.AppendLine('已知问题：无。') }
            else {
                [void]$sb.AppendLine('已知问题：')
                foreach ($issue in $report.KnownIssues) {
                    if ($issue.PSObject.Properties['Identity']) {
                        [void]$sb.AppendLine('    第' + $issue.Index + '条（' + $issue.Name + '）：' + $issue.Identity)
                    }
                    elseif ($issue.PSObject.Properties['Description'] -and $issue.PSObject.Properties['Id']) {
                        [void]$sb.AppendLine('    ' + $issue.Id + '（' + $issue.Description + '）')
                    }
                    else { [void]$sb.AppendLine('    ' + $issue.Id) }
                }
            }
            if ($report.NewIssues.Count -eq 0) { [void]$sb.AppendLine('新增问题：无。') }
            else {
                [void]$sb.AppendLine('新增问题：')
                foreach ($issue in $report.NewIssues) {
                    if ($issue.PSObject.Properties['Text']) { [void]$sb.AppendLine('    ' + $issue.Text) }
                    elseif ($issue.PSObject.Properties['Name']) { [void]$sb.AppendLine('    第' + $issue.Index + '条（' + $issue.Name + '）') }
                }
                $uniqueNew = @($report.NewIssues | ForEach-Object { if ($_.PSObject.Properties['Identity']) { $_.Identity } else { $_.Name } } | Select-Object -Unique)
                if ($uniqueNew.Count -lt $report.NewIssues.Count) {
                    [void]$sb.AppendLine('    说明：正式报告按出现次数列出 ' + $report.NewIssues.Count + ' 项；按问题标识去重后为 ' + $uniqueNew.Count + ' 类，本汇总不按同一标识重复计算根因。')
                }
            }
            if ($suite.Id -eq 'SpeechCheck') {
                if (@($report.KnownIssues | Where-Object { $_.Id -eq 'PS-DIRECT-CURRENT-LOST' }).Count -gt 0) {
                    [void]$sb.AppendLine('已知问题说明：直连在开口前失败时，当前句 B 仍可能漏送；该现象按一个根因记录。')
                }
            }
            if ($report.UnexecutedItems.Count -gt 0) {
                [void]$sb.AppendLine('未执行项：')
                foreach ($item in $report.UnexecutedItems) { [void]$sb.AppendLine('    ' + $item) }
            }
            else {
                [void]$sb.AppendLine('未执行项：无。')
            }
        }
        else {
            [void]$sb.AppendLine('两次正式报告的一致性：未确认。正式数量、已知问题、新增问题和关键状态均为未知，不能把缺失或矛盾结果当作 0。')
            if ($outcome.Pair -and $outcome.Pair.Problems.Count -gt 0) {
                foreach ($problem in $outcome.Pair.Problems) { [void]$sb.AppendLine('    ' + $problem) }
            }
        }
        [void]$sb.AppendLine('')
    }

    [void]$sb.AppendLine('九、建议先看')
    if ($accepted) {
        [void]$sb.AppendLine('本轮无需排查失败。若只想了解当前已知问题，先看四套的正式报告：路线、语音、卸载与调度器、传送各自的第一次报告路径见上文。')
        [void]$sb.AppendLine('若要看完整自测做了什么，先看各套的 verification-summary.txt 和 完整自测标准输出.txt；故障对照产生的退出码 3、4 属于自测内部对照，不是正式检查失败。')
    }
    else {
        [void]$sb.AppendLine('1. 先看本报告“二、未通过原因”，按其中的套名和文件定位。')
        [void]$sb.AppendLine('2. 依赖缺失或未执行：先看“三、依赖与运行环境”和该套“未执行原因”，不要把它误判为正式模组的新缺陷。')
        [void]$sb.AppendLine('3. 完整自测失败：先看该套的 完整自测标准错误.txt，再看 完整自测标准输出.txt 和 verification-summary.txt。')
        [void]$sb.AppendLine('4. 正式报告缺失、截断、矛盾或出现新增异常：看该套的两次正式报告和本报告对应小节；正式状态 3 或 4 的具体原因以正式报告为准。')
    }
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('十、汇总口径与离线边界')
    [void]$sb.AppendLine('本工具只调度和汇总，不重写路线匹配、语音送达、补丁所有权或回调时序规则。')
    [void]$sb.AppendLine('只读取本轮隔离副本中的 verification-summary.txt 与指定的两次正式报告；不根据完整自测控制台日志搜“通过”“异常”或数字来判断。fault-* 等故障对照输出不参与正式结论。')
    [void]$sb.AppendLine('四套正式状态按 4、3、2、0 的优先级汇总。已知问题是否减少不作为拒绝条件，只要两次正式报告完整一致、主程序状态为 0 或 2 且没有新增异常即可通过。')
    [void]$sb.AppendLine('完整自测的工具自身测试数量已包含其判断逻辑自测，不再重复相加。')
    [void]$sb.AppendLine('离线检查不能证明游戏内路线实际可走、真实读屏听感、真实 NVDA/Tolk 行为、热重载或 Mono/net472 运行正常。')
    [void]$sb.AppendLine('未执行完整 ModMain.Init/DeInit、未部署、未启动或关闭游戏、未访问存档、未修改正式源码或原有三套工具。')
    [void]$sb.AppendLine('临时副本已按本次创建路径核对后清理；若清理失败，会在本轮运行副本一行注明。')
    [void]$sb.AppendLine('')

    $topSummaryLines = @($sb.ToString() -split "`r?`n" | Where-Object { $_ -ne '' } | Select-Object -First 6)

    $reportPath = Join-Path $script:RunDir '离线检查总报告.txt'
    Write-NewTextFile $script:RunDir $reportPath $sb.ToString() $true
    $reportText = $sb.ToString()

    Write-Host ''
    Write-Host '================ 本轮结果 ================'
    foreach ($line in $topSummaryLines) { Write-Host $line }
    Write-Host ('统一入口退出码：' + $entryExitCode)
    Write-Host ('总报告：' + $reportPath)
}
catch {
    $failure = $_.Exception.Message
    try { Write-Host ('统一离线检查未完成：' + $failure) } catch { }
    if ($null -ne $script:TempRoot -and -not $script:TempRootCleaned) {
        $lateCleanup = Remove-OwnedTempRoot $script:TempRoot
        if ($lateCleanup.Success) { $script:TempRootCleaned = $true }
    }
    exit 1
}
finally {
    if ($null -ne $script:TempRoot -and -not $script:TempRootCleaned) {
        [void](Remove-OwnedTempRoot $script:TempRoot)
    }
}

exit $entryExitCode
