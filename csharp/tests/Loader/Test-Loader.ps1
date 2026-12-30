[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')] [string[]] $Configuration = @('Debug', 'Release'),
    [string] $Loader = (Join-Path $PSScriptRoot '..\..\.route11\CSharpLoader'),
    [string] $GameRefs = (Join-Path $PSScriptRoot '..\..\B1CSharpLoader\GameDll'),
    [string] $GameBinary,
    [switch] $UseLoaderContract
)
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$cecil = (Resolve-Path -LiteralPath (Join-Path $Loader 'Mono.Cecil.dll')).ProviderPath
$sdk = (Resolve-Path -LiteralPath $GameRefs).ProviderPath
$probeArgs = @($sdk)
if ($GameBinary) { $probeArgs += (Resolve-Path -LiteralPath $GameBinary).ProviderPath }
$tests = (Resolve-Path -LiteralPath $PSScriptRoot).ProviderPath
$stage = Join-Path $tests 'obj'
[void](New-Item -ItemType Directory -Path $stage -Force)
if ((Get-Item -LiteralPath $stage -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
    throw "Test staging folder may not be a junction: $stage"
}

# Keep the working directory empty except for Cecil, our probe and the mock loader tree.
# Copy only runtime dependencies that a packaged mod can actually see.
$name = 'check-' + [Guid]::NewGuid().ToString('N')
$work = Join-Path $stage $name
$hostPath = Join-Path $work 'Probe.exe'
$fixture = Join-Path $work 'CSharpLoader'
$mod = Join-Path $fixture 'Mods\WkAccess'
[void](New-Item -ItemType Directory -Path $mod)
try {
    Copy-Item -LiteralPath $cecil -Destination $work
    & $compiler /nologo /target:exe /platform:x64 /warnaserror+ "/reference:$cecil" "/out:$hostPath" (Join-Path $tests 'Probe.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Loader probe compilation failed' }
    foreach ($config in $Configuration) {
        $output = Join-Path $tests "..\..\WkAccess\bin\$config\net472"
        $contract = if ($UseLoaderContract) { $Loader } else { $output }
        foreach ($file in 'CSharpModBase.dll', '0Harmony.dll') {
            Copy-Item -LiteralPath (Join-Path $contract $file) -Destination $fixture -Force
        }
        foreach ($file in 'WkAccess.dll', 'NAudio.Core.dll', 'NAudio.Wasapi.dll', 'NAudio.WinMM.dll', 'NAudio.dll') {
            Copy-Item -LiteralPath (Join-Path $output $file) -Destination $mod -Force
        }
        foreach ($item in 'sounds','surface-21393610.wkm') {
            Copy-Item -LiteralPath (Join-Path $output $item) -Destination $mod -Recurse -Force
        }
        Write-Output "Checking $config, Mono.Cecil $([Reflection.AssemblyName]::GetAssemblyName($cecil).Version)"
        Push-Location -LiteralPath $work
        try {
            foreach ($mode in 'Develop', 'Direct') {
                & $hostPath $mode @probeArgs
                if ($LASTEXITCODE -ne 0) { throw "$config loader check failed in $mode" }
            }
        }
        finally { Pop-Location }
    }
}
finally {
    $created = Get-Item -LiteralPath $work -Force
    if ($created.Parent.FullName -ne $stage -or $created.Name -ne $name -or
        ($created.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Unexpected loader test folder: $work"
    }
    Remove-Item -LiteralPath $created.FullName -Recurse -Force
}
