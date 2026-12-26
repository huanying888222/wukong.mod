using System.Text.Json;
using UnrealEngine.InputCore;
using WkAccess.A11yMod;

// 仅“修前/未接线”运行时探针：直接链接基线原始 KeyTable/KeyConfig；KeyBindings 的登记
// 只含 before_probe.py 从基线 KeyBindings.cs 实际找到的 F8 相关 KeyTable.Add 行（实际为 0 行）。
KeyTable.Init();
var f8 = KeyTable.Match(EKeys.F8, false, false, false);
var declared = KeyTable.Get("kb.menu.descriptionExport");
var result = new
{
    probe = "baseline-unwired-F8",
    entryCount = KeyTable.Entries.Count,
    f8Matched = f8 != null,
    matchedName = f8?.Name ?? "",
    descriptionExportEntry = declared != null,
    extractionNote = "只编译基线原始键表/配置与从基线实际抽取的 F8 相关登记行；未执行整套 ModMain，不读真实桌面。",
};
Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
return f8 == null && declared == null ? 0 : 3;
