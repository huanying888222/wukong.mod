#requires -Version 5.1
# Build 21393610 only. Read local managed references for compilation and loader
# tests. The executable is opened read-only and is never started. The generated
# GameDll directory is local to the checkout and must stay out of source control.
[CmdletBinding()]
param([Parameter(Mandatory)][string] $GameBinary)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ($GameBinary -notmatch '^[A-Za-z]:[\\/]' -or
    [IO.Path]::GetFileName($GameBinary) -ine 'b1-Win64-Shipping.exe') {
    throw 'Pass -GameBinary with an absolute local path to b1-Win64-Shipping.exe.'
}

$manifest = @'
Name,Offset,Length,Sha256
B1UI_GSE.Script,378222144,4228096,96324922FB8CDFB5CCC9456174CFC19A5EAC3D52DAFEBECDC9BC130C42C3E44F
BtlSvr.Main,382450240,37629440,37D21F03714232499EE13F47ED294C9E36E5167B7E5DB39E2AC116B14B8ABDF5
Diana.Common,420086880,43520,7FEF68BF30EDAB02619DCB81DDE4AC8B15A20E6381045FCC8B59C227C8610064
Diana.Server.Common,420130400,7680,F45A65420A27755EF4381CC80EDFE781EC19C66193487EC417BF82714617D87F
GSE.Core,420226144,218112,BA12F8326B79C3883892A27F80044B17E38D42B90D40DF3A9F51970F59CB2E66
GSE.GSNet,420444256,65024,BCCC5F35EB64FB6C7F2B670A2861DB8B54CDCD003064A17D88B0FFE6CE9FECE1
GSE.GSSdk,420509280,350208,1EBD2EA0D9B0CF3AF8EA1BF41499E75B9288E516C8CAF387BA0479B93D3D50AF
GSE.OnlineBase,420859488,14336,630926391CB35BBEAF3FF9B5DAF5205984A1669C7E5224CFCAE52BE7F00BDFAA
GSE.ProtobufDB,-1,1401344,0311D6323A1857EEDF73814A0B7635021357425DC1872DDC8E26D5311684A3B9
GUR.Runtime,424710272,7168,CB6524C06B239B7CCB3C2BE0C063A9A0254A89F2BCBEB1678C9AB22884885D40
Google.Protobuf,420138080,88064,F492F0AEBBDC4A7208B57B968AB6CF3DE1FA918433E37508021F57622E4CCF42
ICSharpCode.SharpZipLib,424717440,198656,2C32B22249CA820844CB40305E6353E8CA2F52737E5F5EE13F6BB8B36ADE7263
LitJSON,425014400,64000,1A990DAA1A53235495BE3BD8FB7F1FD1A3D594AF6EBA333BE48E91957C06FC25
LiteNetLib,424916096,98304,B39C2205FC6B09173928D24455ACAAD92964FD93FD86433AD98F9A26942AE54E
Protobuf.RunTime,431164928,3253760,910F8D2C3D8AA36728BDBFC72E34F4D5DAD0F3742E4AD4CA2EDD6629DF0C4DB4
Sentry,434418720,596480,BE637A88821B8A51FC9B1132AB7D7438975245D8B621845EC16153FAC375226E
System.Memory,442584864,132096,0B120EE62F9AE12ACD9C9994D43579141C5E4AE8EC84ACBF227DD57AFACC42E4
UnrealEngine,455578336,17374720,C37F64DDE9DEDA779D2156BE9779EF1B696E56BC15144866C443364F039E1D77
UnrealEngine.Runtime,472953056,1564160,CBE5D6B3ECDD22EE384F325579B1F8686E9C8B7F4B523A9FA94E0EF15526DF61
b1.Native,370595392,4620288,6EB661E7C46E95C43AD366BB350E2492366685CA518ED1729E84E53CA1D54EBA
b1.NativePlugins,375215680,3006464,DB6328BAF71DFD34212D7F1FB9542FA7CB9159416A38627241C26DA442908671
'@ | ConvertFrom-Csv
if (@($manifest).Count -ne 21) { throw 'Incomplete managed reference manifest.' }

function Assert-Reference([string] $File, $Entry) {
    $item = Get-Item -LiteralPath $File -Force
    if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $item.Length -ne [int]$Entry.Length -or
        (Get-FileHash -LiteralPath $File -Algorithm SHA256).Hash -cne $Entry.Sha256 -or
        [Reflection.AssemblyName]::GetAssemblyName($File).Name -cne $Entry.Name) {
        throw "Reference does not match game build 21393610. No overwrite: $File"
    }
}

$source = [IO.File]::OpenRead($GameBinary)
$reader = [IO.BinaryReader]::new($source)
$hash = [Security.Cryptography.SHA256]::Create()
try {
    if ([BitConverter]::ToString($hash.ComputeHash($source)).Replace('-', '') -cne
        'CBA6127DF85FE6AEDF5A71B398F268C8A963C7B19582C3CAC087462518358E9A') {
        throw 'The game binary does not match verified build 21393610. No references written.'
    }
    $output = $PSScriptRoot
    foreach ($folder in 'B1CSharpLoader','GameDll') {
        $output = Join-Path $output $folder
        $directory = [IO.Directory]::CreateDirectory($output)
        if ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Reference directory may not be a link: $output"
        }
    }
    # Validate all pre-existing files before filling in any missing references.
    $missing = foreach ($entry in $manifest) {
        $file = Join-Path $output ($entry.Name + '.dll')
        if (Test-Path -LiteralPath $file) { Assert-Reference $file $entry }
        else { $entry }
    }
    foreach ($entry in $missing) {
        if ($entry.Name -ceq 'GSE.ProtobufDB') {
            # Metadata-only reference for the compiler. Loader probes read
            # the runtime assembly from the verified local game in memory.
            $reference = Join-Path $PSScriptRoot 'TestSupport/GSE.ProtobufDB.dll'
            Assert-Reference $reference $entry
            $bytes = [IO.File]::ReadAllBytes($reference)
        } else {
            $source.Position = [long]$entry.Offset
            $bytes = $reader.ReadBytes([int]$entry.Length)
        }
        if ($bytes.Length -ne [int]$entry.Length -or
            [BitConverter]::ToString($hash.ComputeHash($bytes)).Replace('-', '') -cne $entry.Sha256) {
            throw "Unexpected managed image: $($entry.Name)"
        }
        $file = Join-Path $output ($entry.Name + '.dll')
        $temp = Join-Path $output ([IO.Path]::GetRandomFileName())
        $writer = [IO.File]::Open($temp, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        try {
            try { $writer.Write($bytes, 0, $bytes.Length) } finally { $writer.Dispose() }
            if ((Get-FileHash -LiteralPath $temp -Algorithm SHA256).Hash -cne $entry.Sha256) {
                throw "Unexpected reference digest for $($entry.Name)"
            }
            try { [IO.File]::Move($temp, $file) }
            catch [IO.IOException] {
                if (-not [IO.File]::Exists($file)) { throw }
            }
            Assert-Reference $file $entry
        }
        finally {
            if ([IO.File]::Exists($temp)) { [IO.File]::Delete($temp) }
        }
    }
    Write-Output "Verified $($manifest.Count) local managed references for build 21393610."
}
finally {
    $hash.Dispose()
    $reader.Dispose()
    $source.Dispose()
}
