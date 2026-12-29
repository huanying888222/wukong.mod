# 从仓库根目录运行 pwsh -NoProfile -File tools/StationMapCheck.ps1。
# 先构建 Debug 稳定版。独立进程只读取构建产物和地图表，在内存中模拟土地庙加载顺序。
# 不初始化游戏、日志或存档。兼容旧版单值索引，便于对比修前结果。
$ErrorActionPreference = 'Stop'
$bin = (Resolve-Path 'csharp/WkAccess/bin/Debug/net472').Path
$refs = (Resolve-Path 'csharp/B1CSharpLoader/GameDll').Path
foreach($name in 'UnrealEngine.Runtime','UnrealEngine','b1.Native','b1.NativePlugins','BtlSvr.Main','Google.Protobuf','GSE.ProtobufDB','GSE.Core','B1UI_GSE.Script') { [void][Reflection.Assembly]::LoadFrom("$refs/$name.dll") }
$asm = [Reflection.Assembly]::LoadFrom("$bin/WkAccess.dll")
$flags = [Reflection.BindingFlags]'NonPublic,Static'
$a = $asm.GetType('WkAccess.BM.Navigation.AreasData')
$lib = $asm.GetType('WkAccess.BM.Navigation.RebirthPointLibrary')
$bounds = $asm.GetType('WkAccess.BM.Navigation.MapBoundsProvider')
$all = $a.GetMethod('ParseAreas',$flags).Invoke($null,@([IO.File]::ReadAllText("$bin/areas.json")))
$a.GetField('_areas',$flags).SetValue($null,$all)
$story = $asm.GetType('WkAccess.BM.Navigation.StoryData')
$chapters = $story.GetMethod('ParseStory',$flags).Invoke($null,@([IO.File]::ReadAllText("$bin/story.json")))
$byId = $lib.GetField('_byId',$flags).GetValue($null)
$legacy = $lib.GetField('_idByName',$flags)
if ($legacy) { $index = $legacy.GetValue($null) }

$level = $asm.GetType('WkAccess.BM.GameState').GetField('_currentLevelId',$flags)
$entryType = $lib.GetNestedType('Entry')
$vector = [Nullable]::GetUnderlyingType($entryType.GetField('Pos').FieldType)
function Add-TestShrine([int]$id, [string]$name, [int]$map, [float]$x) {
    $entry = [Activator]::CreateInstance($entryType)
    $entry.Name = $name
    $entry.MapId = $map
    $v = [Activator]::CreateInstance($vector)
    $v.X = $x
    $entry.Pos = $v
    $byId.Add($id,$entry)
    if ($legacy) { $index[$name] = $id }
}
$checks = 0
$failures = 0
function Assert-Result($ok, [string]$label) {
    $script:checks++
    if (!$ok) { $script:failures++; Write-Output "FAIL $label" }
}
Assert-Result ($chapters.Count -ge 6) 'story data'
Assert-Result ($all.Count -gt 0) 'areas data'
$cases = @(
    @('浮屠界-上层',30,40), @('盘丝洞-上层（建议传送）',40,30),
    @('卧虎寺-寺门',20,30), @('小雷音寺-寺门',30,20),
    @('浮屠界-下层',30,40), @('沙门村-村口',20,40),
    @('苍狼林-林外',10,50), @('灰烬林-林外',50,10),
    @('浮屠界－上层',30,40), @('小雷音寺 · 寺门',30,20)
)
foreach ($case in $cases) {
    $name,$map,$other = $case
    $short = $a::NormalizeName($name).Split('·')[-1]
    $point = $a::FindPointByName($name,[string[]]@('teleport'))
    # 灰烬林的“林外”只在剧情表出现，借用模拟坐标，不使用苍狼林的点。
    if (!$point -and $name -ne '灰烬林-林外') { throw "missing point $name" }
    $pos = [Activator]::CreateInstance($vector)
    if ($point) { $pos.X = $point.X; $pos.Y = $point.Y; $pos.Z = $point.Z }
    else { $pos.X = 1000 }
    # 本图先加载、本图后加载、只加载了异图的同名坐标。
    foreach ($order in 0,1,2) {
        $byId.Clear()
        if ($legacy) { $index.Clear() }
        if ($order -eq 0) { Add-TestShrine 1 $short $map 1000 }
        Add-TestShrine 2 $short $other 2000
        if ($order -eq 1) { Add-TestShrine 1 $short $map 1000 }
        $got = $lib::FindMapIdByStationName($name)
        Assert-Result ($got -eq $map) "$name order=$order map=$got want=$map"
        $value = $lib::FindPosByStationName($name)
        Assert-Result ($(if ($order -eq 2) { $null -eq $value } else { $value.X -eq 1000 })) "$name order=$order native X=$($value.X)"
        $level.SetValue($null,$map)
        Assert-Result ($bounds::IsSameMap($pos,$name,$false,$false)) "$name blocked on $map"
        $level.SetValue($null,$other)
        Assert-Result (!$bounds::IsSameMap($pos,$name,$false,$true)) "$name allowed from $other"
    }
}
$byId.Clear()
if ($legacy) { $index.Clear() }
foreach ($area in $all) {
    foreach ($p in $area.Points) {
        if ($p.Category -ne 'teleport') { continue }
        Assert-Result ($lib::FindMapIdByStationName($p.Name) -eq $area.Map) "registry $($p.Name)"
    }
}
Add-TestShrine 10 '上层' 30 1000
Add-TestShrine 20 '上层' 40 2000
Assert-Result ($null -eq $lib::FindPosByStationName('上层')) 'ambiguous unqualified name'
Assert-Result ($lib::FindMapIdByStationName('上层') -eq -1) 'ambiguous native map'
Assert-Result ($lib::FindMapIdByStationName('灰烬林-随便一个路口') -eq -1) 'unregistered target'
Add-TestShrine 30 '唯一庙名' 70 3000
Assert-Result ($lib::FindMapIdByStationName('其他地区-唯一庙名') -eq 70) 'unique native name'
Assert-Result ($lib::FindPosByStationName('其他地区-唯一庙名').X -eq 3000) 'unique native position'
Add-TestShrine 40 '上层' 30 4000
Assert-Result ($null -eq $lib::FindPosByStationName('浮屠界-上层')) 'ambiguous same map coordinates'
Write-Output "StationMapCheck $($checks-$failures)/$checks failures=$failures"
if ($failures) { exit 1 }
