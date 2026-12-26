"""静态接线/边界核对（只补充行为回放，不代替行为断言）。"""
from pathlib import Path
import re
import sys

tool = Path(__file__).resolve().parents[1]
repo = tool.parents[1]
prod = repo / "csharp" / "WkAccess"
results = []


def check(name: str, ok: bool, detail: str = "") -> None:
    results.append((name, bool(ok), detail))


def text(rel: str) -> str:
    return (prod / rel).read_text(encoding="utf-8")


new_files = [
    "BM/UI/EquipChangeReader.cs",
    "A11yMod/Features/Page/EquipChangePolicy.cs",
    "A11yMod/EquipChangeAnnouncer.cs",
    "A11yMod/Patches/EquipChangeResultDecoder.cs",
    "A11yMod/Patches/EquipChangeResultPatch.cs",
]
joined = "\n".join(text(rel) for rel in new_files)
check("新增生产文件无轮询/定时器/延时补查", not re.search(
    r"new\s+(?:System\.)?Timer\b|Task\.Delay|Thread\.Sleep|GameFrameTick|while\s*\(\s*true\s*\)|for\s*\(\s*;\s*;\s*\)",
    joined))
check("新增生产文件不在底层直接调 A11yTolk.Speak", "A11yTolk.Speak" not in joined)
patch = text("A11yMod/Patches/EquipChangeResultPatch.cs")
check("只登记 ActorWearEquip 生成回调名", patch.count("<CreateOnActorWearEquipCallBack>") == 1)
check("只登记 ActorUnWearEquip 生成回调名", patch.count("<CreateOnActorUnWearEquipCallBack>") == 1)
check("不挂配饰/快捷/法术/天赋/铸造等其他结果", not any(
    name in patch for name in ["ActorWearAccessory", "ActorUnWearAccessory", "ActorSetShortCut",
                              "ActorUnSetShortCut", "ActorSetSpell", "ActorUnLockTalent",
                              "BagWeaponBuild", "BagWeaponReBuild", "ShopPayBuyItem"]))

main = text("ModMain.cs")
check("ModMain 只加一个 EquipChange 订阅字段", main.count("static Action<string>? _onEquipChangeAnnounce;") == 1)
check("ModMain 先 -= 再 += 幂等", main.count("EquipChangeAnnouncer.OnAnnounce -= equipChangeAnnounce;") == 1
      and main.count("EquipChangeAnnouncer.OnAnnounce += equipChangeAnnounce;") == 1)
check("ModMain 使用非抢断既有主读屏出口", main.count("??= (text) => A11yTolk.Speak(text, interrupt: false);") == 1)
check("ModMain Init 启动本轮状态一次", main.count("EquipChangeAnnouncer.Start();") == 1)
check("ModMain DeInit 退订并 Stop 一次", main.count("EquipChangeAnnouncer.OnAnnounce -= _onEquipChangeAnnounce;") == 1
      and main.count("EquipChangeAnnouncer.Stop();") == 1)
check("ModMain 挂换装结算补丁一次", main.count("EquipChangeResultPatch.Apply(_harmony);") == 1)
check("现有焦点出口仍为抢断式", "A11yTolk.Speak(text!, interrupt: true);" in text("A11yMod/UIFocusSpeaker.cs"))

extractors = text("BM/UI/B1WidgetExtractors.cs")
check("提取器只加一次焦点前基线观察", extractors.count("EquipChangeAnnouncer.ObserveFocusBaseline();") == 1)
check("提取器只加两处列表合读（普通条目+精魄条目）", extractors.count("EquipChangePolicy.AppendFocusStatus(ds, itemId,") == 2)
start = extractors.index("static string? Extract_EquipItem(UUserWidget w)")
end = extractors.index("static string? Extract_Interact(UUserWidget w)", start)
body = extractors[start:end]
list_branch = body.index("// 二级替换页/列表条目", body.index("var idx = name.Contains") )
check("主页面槽位分支没有追加状态", "AppendFocusStatus" not in body[:list_branch])
check("主页面槽位原有三类返回保留", all(s in body[:list_branch] for s in [
    'return inEquipPage ? $"{EquipLayout.SlotName(idx)}：{soulName}，{EquipLayout.PositionText(idx)}" : soulName;',
    'return inEquipPage ? $"{EquipLayout.SlotName(idx)}（空），{EquipLayout.PositionText(idx)}" : "精魄 (空)";',
    'return inEquipPage ? $"{EquipLayout.SlotName(idx)}：{itemName}，{EquipLayout.PositionText(idx)}" : itemName;',
    'return inEquipPage ? $"{EquipLayout.SlotName(idx)}（空），{EquipLayout.PositionText(idx)}" : "装备 (空)";',
]))
check("空格/未知名称路径没有追加", 'return "精魄 [??]";' in body[list_branch:]
      and 'return "装备 [??]";' in body[list_branch:])
weapon = text("BM/UI/WeaponBuildAnnouncer.cs")
check("武器更换与名称同一出口",weapon.count("AppendWeaponSwitchStatus(page, selectId, nm!)")==1)
check("同款实例变化接入原生入口",text("A11yMod/Patches/UIWeaponBuild.cs").count('Hook(harmony, "OnChangeSelectDetailEquipUid"')==1)
check("游戏应答先取值后处理", "out Receipt __state" in patch and "Postfix(Receipt __state)" in patch)
check("仅一处详情完成后置",text("A11yMod/Patches/UIWeaponBuild.cs").count('ok &= HookDetailUpdated(harmony);')==1)
check("真实铸造独立合读",weapon.count("CraftFocusPolicy.AppendStatus(_pendingName!, facts)")==1)
check("共用补丁不依赖交付临时目录", "_work" not in weapon and "_work" not in patch)

for name, ok, detail in results:
    print(("通过 " if ok else "失败 ") + name + (("：" + detail) if detail else ""))
print(f"contracts：{sum(ok for _,ok,_ in results)}/{len(results)} 通过")
sys.exit(0 if all(ok for _, ok, _ in results) else 3)
