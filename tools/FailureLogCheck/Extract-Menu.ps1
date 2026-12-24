param([Parameter(Mandatory=$true)][string]$Output)
$ErrorActionPreference = 'Stop'
$src = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\..\csharp\WkAccess\A11yMod\SettingsMenu.cs'))
function Get-Fragment([string]$start, [string]$end) {
    $i = $src.IndexOf($start, [StringComparison]::Ordinal)
    if ($i -lt 0 -or $i -ne $src.LastIndexOf($start, [StringComparison]::Ordinal)) { throw "菜单起点不唯一 $start" }
    $j = $src.IndexOf($end, $i, [StringComparison]::Ordinal)
    if ($j -lt 0) { throw "菜单终点缺失 $end" }
    $src.Substring($i, $j + $end.Length - $i)
}
$detail = Get-Fragment 'if (d.DetailProvider != null)' "EnterList(detail);"
$src = $src.Replace([string][char]13, '')
$text = Get-Fragment ("var item = CurrentListItem;" + [char]10 + '                if (item == null || _list == null) return "";') 'return t;'
$enter = Get-Fragment 'public static void EnterList(MenuList list)' 'Speak(msg);'
$close = Get-Fragment 'public static void Close()' 'A11yLog.Info("[SettingsMenu] 关闭（静音闸 OFF）");'
$code = @"
#nullable enable
using WkAccess.A11y;
internal static partial class MenuProbe
{
    static void SelectDetail(Definition d) { $detail return; } }
    static string CurrentText() { $text }
    $enter }
    $close }
}
"@
[IO.File]::WriteAllText($Output, $code, [Text.UTF8Encoding]::new($false))
