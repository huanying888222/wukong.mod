"""AD659 EquipChangeCheck 反向故障：每个故障独立临时生产源码副本，先编译成功，再让目标行为场景命中指定断言。"""
from datetime import datetime
from pathlib import Path
import argparse
import json
import os
import shutil
import subprocess
import sys
import uuid

tool = Path(__file__).resolve().parents[1]
repo = tool.parents[1]
sys.path.insert(0, str(tool))
from run import LINKED, PROVENANCE, snapshot, extract_entry  # noqa: E402

READER = "BM/UI/EquipChangeReader.cs"
POLICY = "A11yMod/Features/Page/EquipChangePolicy.cs"
ANNOUNCER = "A11yMod/EquipChangeAnnouncer.cs"
DECODER = "A11yMod/Patches/EquipChangeResultDecoder.cs"

FAULTS = [
    {
        "id": "F01", "title": "把列表条目一律当成已穿戴（高亮/选中即装备）",
        "file": READER,
        "old": '        return MatchWornList(ReadMember(wear, "EquipList"), itemId, uid);',
        "new": '        return EquipFocusState.Equipped;',
        "target": "E02", "label": "合读",
    },
    {
        "id": "F02", "title": "四件变三件时把仍生效的两件套再次当新增报",
        "file": POLICY,
        "old": '            if (!present) added.Add(tier);',
        "new": '            added.Add(tier);',
        "target": "A04", "label": "整句",
    },
    {
        "id": "F03", "title": "忽略 success=false，换装失败也报",
        "file": ANNOUNCER,
        "old": '        if (timedOut || !success || uid == 0 || !_active) return;',
        "new": '        if (timedOut || uid == 0 || !_active) return;',
        "target": "C03", "label": "失败应答静默",
    },
    {
        "id": "F04", "title": "把主页面槽位也当更换列表追加状态",
        "file": READER,
        "old": '            return pageType == 1 || pageType == 2;',
        "new": '            return pageType == 0 || pageType == 1 || pageType == 2;',
        "target": "E09", "label": "主页面原样",
    },
    {
        "id": "F05", "title": "忽略 IsInRole，给真正兵器铸造页误加已装备/未装备",
        "file": READER,
        "old": '            if (!(inRole is bool roleFlag) || !roleFlag) return false;',
        "new": '            if (!(inRole is bool roleFlag)) return false;',
        "target": "W04", "label": "铸造提示原名原样",
    },
    {
        "id": "F06", "title": "忽略武器树模式，给 WeaponTree 误加状态",
        "file": READER,
        "old": '            if (!TryReadInt(ReadMember(ds, "WeaponBuildPageType"), out int pageType) || pageType != 0) return false;',
        "new": '            if (!TryReadInt(ReadMember(ds, "WeaponBuildPageType"), out int pageType)) return false;',
        "target": "W05", "label": "树视图原样",
    },
    {
        "id": "F07", "title": "穿戴列表读取失败误判成未装备并追加尾缀",
        "file": READER,
        "old": '        if (listObject == null || ReadMember(listObject, "ValueList") is not IEnumerable rows) return EquipFocusState.Unknown;',
        "new": '        if (listObject == null || ReadMember(listObject, "ValueList") is not IEnumerable rows) return EquipFocusState.NotEquipped;',
        "target": "E13", "label": "原样",
    },
    {
        "id": "F08", "title": "游戏线程投递不核对 Stop 轮次，旧回调借新局重新开口",
        "file": ANNOUNCER,
        "old": '        if (!_active || session != Volatile.Read(ref _session)) return;',
        "new": '        if (!_active) return;',
        "expected_count": 2, "target": "B11", "label": "旧回调不开口",
    },
    {
        "id": "F09", "title": "成功应答不核对实际 UID，延迟旧应答抢先用最终状态播报",
        "file": ANNOUNCER,
        "old": 'if (!EquipChangeReader.MatchesReceipt(operation, uid, now))',
        "new": 'if (uid == 0)',
        "target": "C06", "label": "旧应答静默（当前未穿齐天4）",
    },
    {
        "id": "F10", "title": "比较后不推进基线，重复成功应答重复播同一变化",
        "file": ANNOUNCER,
        "old": '            var before = _baseline;\n            _baseline = now;',
        "new": '            var before = _baseline;',
        "target": "C01", "label": "次数",
    },
    {
        "id": "F11", "title": "角色上下文忽略地图身份，换图后的新状态沿旧基线比较",
        "file": READER,
        "old": '&& RoleId == roleId && string.Equals(MapName, map, StringComparison.Ordinal);',
        "new": '&& RoleId == roleId;',
        "target": "B03", "label": "新图第一次真实变化",
    },
    {
        "id": "F12", "title": "原生结果解码把非零返回码也当成功",
        "file": DECODER,
        "old": '            if (code == null || Convert.ToInt32(code) != 0) return false;',
        "new": '            if (code == null) return false;',
        "target": "D02", "label": "拒绝",
    },
    {
        "id": "F13", "title": "原生结果解码接受零实例 UID",
        "file": DECODER,
        "old": '            return equipUid != 0;',
        "new": '            return true;',
        "target": "D07", "label": "拒绝",
    },
    {
        "id": "F14", "title": "只按物品 ID 判穿戴，忽略可靠实例 UID",
        "file": READER,
        "old": '''            if (rowUid != uid) continue;
            return rowId == itemId ? EquipFocusState.Equipped : EquipFocusState.Unknown;''',
        "new": '''            if (rowId == itemId) return EquipFocusState.Equipped;''',
        "target": "E02", "label": "合读",
    },
    dict(id="F15",title="不验同一实例之前状态",file=ANNOUNCER,
         old="if (EquipChangeReader.MatchesReceipt(operation, uid, _baseline)) return;",new="",
         target="T01",label="旧穿戴静默"),
    dict(id="F16",title="遗漏结算后缀",file="A11yMod/Patches/EquipChangeResultPatch.cs",
         old="if (__state.Uid != 0)",new="if (__state.Uid == 0)",target="T03",label="处理后才取穿戴"),
    dict(id="F17",title="把旧轮结果交给新轮",file="A11yMod/Patches/EquipChangeResultPatch.cs",
         old="__state.Uid, __state.Session);",new="__state.Uid);",target="T04",label="旧响应无效"),
    dict(id="F18",title="同款切换只看武器编号",file="BM/UI/WeaponBuildAnnouncer.cs",
         old="selectId == _lastSelectId && (uid == 0 || uid == _lastRoleUid)",new="selectId == _lastSelectId",
         target="T10",label="两次移动各一句"),
    dict(id="F19",title="忽略在顶层的页面实例",file="BM/UI/WeaponBuildAnnouncer.cs",
         old="if (!_active || page == null || !ReferenceEquals(page, GSG.UIMgr?.GetStackTopUIPage())) return;",new="",expected_count=2,
         target="T13",label="旧页静默"),
    dict(id="F20",title="穿戴实例未知却报未穿",file=READER,old="if (rowUid == 0 && rowId == itemId) incomplete = true;",new="",
         target="T06",label="未知不猜"),
    dict(id="F21",title="真实提取器遗漏精魄状态",file="BM/UI/B1WidgetExtractors.cs",
         old="global::WkAccess.A11yMod.Features.Page.EquipChangePolicy.AppendFocusStatus(ds, itemId, soulName)",new="soulName",
         target="T09",label="精魄"),
    dict(id="F22",title="遗漏披挂穿戴应答",file="A11yMod/Patches/EquipChangeResultPatch.cs",
         old="if (__1 || __0 == null) return;",new="if (__1 || __0 == null || __0.CSMsgReq != null) return;",target="T19",label="披挂穿戴回包"),
    dict(id="F23",title="允许其他角色穿戴应答",file="A11yMod/Patches/EquipChangeResultPatch.cs",
         old="player == null || !ReferenceEquals(__instance.GamePlayer, player)",new="player == null",target="T21",label="错误回包静默"),
]


def msg(line: str) -> None:
    print(line, flush=True)


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--evidence", default="")
    args = parser.parse_args()
    evidence = Path(args.evidence).resolve() if args.evidence else None
    if evidence:
        evidence.mkdir(parents=True, exist_ok=True)
    prod_source = repo / "csharp" / "WkAccess"
    before = snapshot(prod_source)
    run_id = datetime.now().strftime("%Y%m%d-%H%M%S") + "-" + uuid.uuid4().hex[:8]
    run_root = tool / "obj" / ("f-" + run_id[-8:])
    run_root.mkdir(parents=True)
    env = dict(os.environ)
    env["DOTNET_CLI_UI_LANGUAGE"] = "zh-CN"
    env["PYTHONUTF8"] = "1"
    project = tool / "EquipChangeCheck.csproj"
    summary = []
    all_ok = True

    for fault in FAULTS:
        fid = fault["id"]
        fault_dir = run_root / fid
        prod = fault_dir / "prod"
        for rel in [*LINKED, *PROVENANCE]:
            src = prod_source / rel
            dst = prod / rel
            dst.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(src, dst)
        target_file = prod / fault["file"]
        text = target_file.read_text(encoding="utf-8")
        occurrences = text.count(fault["old"])
        expected_count = fault.get("expected_count", 1)
        if occurrences != expected_count:
            msg(f"{fid} 注入锚点出现 {occurrences} 次（必须恰好 {expected_count} 次），拒绝把未注入当检出")
            all_ok = False
            continue
        target_file.write_text(text.replace(fault["old"], fault["new"]), encoding="utf-8", newline="")

        entry = fault_dir / "ExtractEquip.cs"
        extract_entry(prod,entry)
        injected = snapshot(prod)
        out = fault_dir / "out"
        cfg = fault_dir / "NuGet.Config"
        cfg.write_text("<configuration><packageSources><clear /></packageSources></configuration>", encoding="utf8")
        build_log = fault_dir / "build.log"
        build_args = [
            "dotnet", "build", str(project), "-c", "Release", "--nologo",
            "-p:NuGetAudit=false",
            "-p:RestoreConfigFile=" + str(cfg),
            "-p:UseSharedCompilation=false",
            "-p:OutputPath=" + str(out) + "/",
            "-p:IntermediateOutputPath=" + str(fault_dir / "build") + "/",
            "-p:MSBuildProjectExtensionsPath=" + str(fault_dir / "restore") + "/",
            "-p:EntrySource=" + str(entry),
            "-p:ProdRoot=" + str(prod),
        ]
        with open(build_log, "wb") as log:
            build_code = subprocess.call(build_args, cwd=tool, stdout=log, stderr=subprocess.STDOUT, env=env)
        dll = out / "EquipChangeCheck.dll"
        if build_code != 0 or not dll.exists():
            msg(f"{fid} 故障版本编译失败（exit={build_code}），不算检出")
            all_ok = False
            continue

        run_log = fault_dir / "run.log"
        results_path = fault_dir / "results.json"
        run_args = ["dotnet", str(dll), "--out", str(results_path), "--case", fault["target"]]
        with open(run_log, "wb") as log:
            run_code = subprocess.call(run_args, cwd=tool, stdout=log, stderr=subprocess.STDOUT, env=env)
        hit = []
        try:
            report = json.loads(results_path.read_text(encoding="utf8"))
            cases = report.get("cases", [])
            case = cases[0] if len(cases) == 1 else None
            if case is not None and case.get("id") == fault["target"] and case.get("pass") is False:
                for check in case.get("checks", []):
                    if check.get("pass") is False and check.get("label") == fault["label"]:
                        hit.append(check)
        except Exception as exc:
            msg(f"{fid} 读取故障报告失败：{exc}")
        detected = run_code == 3 and bool(hit) and injected == snapshot(prod)
        if not detected:
            all_ok = False
        block = [f"{fid} {fault['title']}",
                 f"  注入文件：{fault['file']}；独立副本：{prod}",
                 f"  故障版本编译 exit={build_code}；目标场景={fault['target']}；目标测试 exit={run_code}；检出={'是' if detected else '否'}",
                 "  命中输出：" + " ｜ ".join(f"{h.get('label')} 期望={h.get('expected')} 实际={h.get('actual')}" for h in hit)]
        msg("\n".join(block))
        summary.extend(block + [""])
        (fault_dir / "summary.txt").write_text("\n".join(block) + "\n", encoding="utf8")
        (fault_dir / "injection.txt").write_text(
            f"文件: {fault['file']}\n旧片段:\n{fault['old']}\n新片段:\n{fault['new']}\n", encoding="utf8")
        if evidence:
            shutil.copy2(build_log, evidence / f"{fid}-build.log")
            shutil.copy2(run_log, evidence / f"{fid}-run.log")
            shutil.copy2(results_path, evidence / f"{fid}-results.json")
            shutil.copy2(fault_dir / "injection.txt", evidence / f"{fid}-injection.txt")

    restored_log = evidence / "normal-after-faults.log" if evidence else run_root / "normal-after-faults.log"
    with open(restored_log, "wb") as log:
        restored_code = subprocess.call([sys.executable, "-X", "utf8", str(tool / "run.py")],
                                        cwd=tool, stdout=log, stderr=subprocess.STDOUT, env=env)
    if restored_code != 0:
        all_ok = False
    restored_tail = restored_log.read_text(encoding="utf-8", errors="replace").strip().splitlines()[-2:]
    summary.append(f"清除全部故障、对当前干净副本完整复跑 exit={restored_code}；{' / '.join(restored_tail)}")
    msg(summary[-1])
    summary_text = "\n".join(summary) + "\n"
    (run_root / "faults-summary.txt").write_text(summary_text, encoding="utf8")
    if evidence:
        (evidence / "faults-summary.txt").write_text(summary_text, encoding="utf8")
    if snapshot(prod_source) != before:
        msg("正式工具/源码在故障验证期间发生变化")
        all_ok = False
    return 0 if all_ok else 3


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception as exc:
        print("故障验证脚本失败", exc, file=sys.stderr)
        sys.exit(4)
