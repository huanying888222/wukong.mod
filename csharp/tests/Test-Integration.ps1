[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $GameBinary,
    [string] $Loader = (Join-Path $PSScriptRoot '..\.route11\CSharpLoader'),
    [ValidateRange(1, 10)] [int] $Rounds = 3
)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\WkAccess')).ProviderPath
$game = (Resolve-Path -LiteralPath $GameBinary).ProviderPath
$contracts = (Resolve-Path -LiteralPath $Loader).ProviderPath
$isolated = Join-Path $PSScriptRoot ('NoDeploy-' + [Guid]::NewGuid().ToString('N'))
$map = 'surface-21393610.wkm'
$expected = 'CB4E5888F8169131D48B3741F9870560D38FFE1C27B52D0142F1C00A9C4848BD'
$checks = 'CombatAssists','LiveCollision','ReviewHistory','CombatFeedback','NativeUI','Routes'

function Invoke-CheckedDotnet {
    param([string[]] $Arguments)
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed ($LASTEXITCODE) $Arguments" }
}

function Test-CompiledResources {
    param([string] $Configuration)
    $folder = Join-Path $project "bin\$Configuration\net472"
    if ((Get-FileHash -LiteralPath (Join-Path $folder $map) -Algorithm SHA256).Hash -ne $expected) {
        throw 'Compiled navigation map does not match 21393610'
    }
    foreach ($sample in 'guide_press.wav','guide_nopath.wav','arrival.wav','turn.wav','reach-in.wav') {
        $file = Join-Path 'sounds' $sample
        if ((Get-FileHash -LiteralPath (Join-Path $folder $file)).Hash -ne
            (Get-FileHash -LiteralPath (Join-Path $project $file)).Hash) { throw "Wrong sample $file" }
    }
    foreach ($legacy in 'story.json','bundled-paths.json','chest-overview.tsv','zhenwan-overview.tsv','rare-materials.tsv') {
        if (Test-Path -LiteralPath (Join-Path $folder $legacy)) { throw "Unexpected legacy resource $legacy" }
    }
}

foreach ($round in 1..$Rounds) {
    Write-Output "Round $round started"
    foreach ($config in 'Debug','Release') {
        Write-Output "Building $config"
        Invoke-CheckedDotnet -Arguments @('build',(Join-Path $project 'WkAccess.csproj'),'-c',$config,
            '-p:Stable=true',"-p:GameFolder=$isolated",'-p:NuGetAudit=false','-warnaserror','-v:q')
        Test-CompiledResources -Configuration $config
        foreach ($suite in $checks) {
            $test = Join-Path $PSScriptRoot $suite
            Invoke-CheckedDotnet -Arguments @('run','--project',$test,'-c',$config,'-p:NuGetAudit=false')
        }
    }
    $probe = Join-Path $PSScriptRoot 'Loader\Test-Loader.ps1'
    & $probe -Loader $contracts -GameBinary $game
    & $probe -Loader $contracts -GameBinary $game -UseLoaderContract
    Write-Output "Round $round passed"
}
