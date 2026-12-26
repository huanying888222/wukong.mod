#!/usr/bin/env python3
"""QuickSlotUseCheck 反向故障验证。

每项从干净主生产源复制独立 C# 源副本，只注入该故障；run.py 先真实 Rebuild（exit0），
再只跑目标用例，要求行为退出3并命中指定失败断言。每项之后重新用干净主源全量重跑，
不复用故障 DLL，不屏蔽编译错误。
"""
from __future__ import annotations

import argparse
import datetime as _dt
import json
import secrets
import shutil
import sys
from pathlib import Path

TOOL_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(TOOL_DIR))
import run as runner  # noqa: E402

ROOT = TOOL_DIR.parent.parent
CLEAN_ROOT = ROOT / "csharp" / "WkAccess"
REPORTS = TOOL_DIR / "reports"
WORK_ROOT = ROOT / "_work" / "fault_runs"

QUICK = "A11yMod/QuickSlotAction.cs"
PATCH = "A11yMod/Patches/QuickSlotUsePatch.cs"

FAULTS = [
    {
        "id": "F01", "title": "左右错位：左键指向右槽", "target": "D01",
        "why": "把稳定动作左的原生槽索引从3误写成1；左键会改用到右边的保命丹。",
        "edits": [(QUICK, '("kb.item.left",  "左", 3),', '("kb.item.left",  "左", 1), // FAULT')],
        "expect": "IA_B1UseItem_2",
    },
    {
        "id": "F02", "title": "上下错位：上键指向下槽", "target": "D02",
        "why": "把稳定动作上的原生槽索引从0误写成2；上键会改用到下边的朝元膏。",
        "edits": [(QUICK, '("kb.item.up",    "上", 0),', '("kb.item.up",    "上", 2), // FAULT')],
        "expect": "IA_B1UseItem_3",
    },
    {
        "id": "F03", "title": "退回吃当前选中格", "target": "D07",
        "why": "注入原生总动作 IA_B1UseItem 而不是指定槽动作，并让本次防重不再核对物品/槽，原生会吃当前选中槽。",
        "edits": [
            (QUICK, 'string action = "IA_B1UseItem_" + (position + 1);',
             'string action = "IA_B1UseItem"; // FAULT: current selected instead of targeted slot'),
            (QUICK, 'if (request.Dispatched || request.Item != item || request.Position != position || !request.Valid) return false;',
             'if (request.Dispatched || !request.Valid) return false; // FAULT: accept current slot'),
        ],
        "expect": "实际=(203, 2)",
    },
    {
        "id": "F04", "title": "一次按键重复派发三次", "target": "D01",
        "why": "去掉本次令牌只放行一次的 Dispatched 闸；Started/Triggered/Completed 每阶段都进入原生 Cast，真的扣三次。",
        "edits": [(QUICK, 'if (request.Dispatched || request.Item != item || request.Position != position || !request.Valid) return false;',
                   'if (request.Item != item || request.Position != position || !request.Valid) return false; // FAULT: no once gate')],
        "expect": "每个动作只进入一次原生使用：期望=1 实际=3",
    },
    {
        "id": "F05", "title": "菜单/复查/剧情页误用", "target": "G06",
        "why": "去掉世界闸里 MenuGate.OffBattleMain 那一条；模组设置菜单开着仍会用物品。",
        "edits": [(QUICK, '        if (MenuGate.OffBattleMain(out string off)) { why = off; return false; }\n',
                   '        // FAULT: ignored MenuGate.OffBattleMain(out string off)\n')],
        "expect": "闸下不发 Started/Triggered/Completed：期望=0 实际=3",
    },
    {
        "id": "F06", "title": "沿用旧角色完成注入", "target": "L08",
        "why": "让本次请求只认已挂载和轮次，不核对当前角色/存档根/世界/关卡；换人后旧请求面对同槽同物的新角色仍能 Cast。",
        "edits": [(QUICK,
                   '        if (!ReferenceEquals(GSG.GamePlayer, request.Player)) return false;\n'
                   '        if (!ReferenceEquals(QuickItemResultReader.ReadSessionRoot(), request.Root)) return false;\n'
                   '        if (!ReferenceEquals(QuickItemResultReader.ReadSessionWorld(), request.World)) return false;\n'
                   '        return GameState.CurrentLevelId == request.LevelId;',
                   '        // FAULT: only round/mounted, stale player/root/world/level all ignored\n'
                   '        return true;')],
        "expect": "换人后旧请求所有 Cast 被拒",
    },
    {
        "id": "F07", "title": "读失败报零并朗读", "target": "D14",
        "why": "把 TryReadRemaining=false 当 remaining=0 继续走真实零分支；背包抛异常时误读“回生丹0”。",
        "edits": [(QUICK,
                   '            A11yLog.Info(LogPrefix + "库存读取失败，保持静默；不预报扣减，不调用原生使用。");\n            return;',
                   '            A11yLog.Info(LogPrefix + "库存读取失败，保持静默；不预报扣减，不调用原生使用。");\n            remaining = 0; // FAULT: unreadable stock treated as real zero')],
        "expect": "实际=[回生丹0]",
    },
    {
        "id": "F08", "title": "成功后自行再朗读一次余量", "target": "D02",
        "why": "注入成功后就自行预报 remaining-1；真正背包回调到达时第10项还会按实际余量读一次，同一扣减重复朗读。",
        "edits": [(QUICK,
                   '            A11yLog.Info(LogPrefix + action + " 未进入指定格的原生使用流程；不报成功、不预报扣减。");\n        }\n    }',
                   '            A11yLog.Info(LogPrefix + action + " 未进入指定格的原生使用流程；不报成功、不预报扣减。");\n        }\n'
                   '        if (request.Dispatched) // FAULT: duplicate/predicted success announcement after item 10 already owns it\n'
                   '        {\n'
                   '            var extraName = QuickItemResultReader.ResolveItemName(itemId.Value);\n'
                   '            if (!string.IsNullOrWhiteSpace(extraName))\n'
                   '                A11yTolk.Speak(extraName!.Trim() + "剩余" + (remaining - 1), interrupt: true);\n'
                   '        }\n    }')],
        "expect": "实际=[回生丹剩余4]",
    },
    {
        "id": "F09", "title": "忽略注入中槽被替换，改吃新物品", "target": "L10",
        "why": "去掉本次 Cast 对原始物品编号的核对，只核槽索引；旧请求会接受当前槽里刚换上的朝元膏。",
        "edits": [(QUICK, 'if (request.Dispatched || request.Item != item || request.Position != position || !request.Valid) return false;',
                   'if (request.Dispatched || request.Position != position || !request.Valid) return false; // FAULT: ignore item identity')],
        "expect": "槽已换成朝元膏，旧请求不能改吃新物品：期望=0 实际=1",
    },
    {
        "id": "F10", "title": "忽略原生报来的槽索引，错槽也接受", "target": "V01",
        "why": "去掉本次 Cast 对指定原生槽索引的核对；原生传出别的槽只要物品编号碰巧相同仍进入使用。",
        "edits": [(QUICK, 'if (request.Dispatched || request.Item != item || request.Position != position || !request.Valid) return false;',
                   'if (request.Dispatched || request.Item != item || !request.Valid) return false; // FAULT: ignore slot index')],
        "expect": "原生报槽1而请求是上槽0，本次拒绝：期望=0 实际=1",
    },
    {
        "id": "F11", "title": "原生避让无按键也全局拦截正常玩法", "target": "N07",
        "why": "把 AllowNative 末尾默认放行改成拦下；没按任何快捷动作时正常同键法术也被拦，违反正常输入不受影响。",
        "edits": [(QUICK,
                   '            return false;\n        }\n        return true;\n    }\n\n    static bool ReadPressedKey',
                   '            return false;\n        }\n        return false; // FAULT: normal native spell blocked without any quick-slot hold\n    }\n\n    static bool ReadPressedKey')],
        "expect": "没按快捷时原生照常：期望=1 实际=0",
    },
    {
        "id": "F12", "title": "被游戏拒绝仍预报扣减", "target": "D18",
        "why": "没有进入指定格原生使用流程（冷却/禁用拒绝）时仍按 remaining-1 预报成功，违反只由实际背包通知播报。",
        "edits": [(QUICK,
                   '            A11yLog.Info(LogPrefix + action + " 未进入指定格的原生使用流程；不报成功、不预报扣减。");\n        }',
                   '            A11yLog.Info(LogPrefix + action + " 未进入指定格的原生使用流程；不报成功、不预报扣减。");\n'
                   '            var rejectedName = QuickItemResultReader.ResolveItemName(itemId.Value); // FAULT\n'
                   '            if (!string.IsNullOrWhiteSpace(rejectedName))\n'
                   '                A11yTolk.Speak(rejectedName!.Trim() + "剩余" + (remaining - 1), interrupt: true);\n        }')],
        "expect": "期望=[] 实际=[回生丹剩余4]",
    },
    {
        "id": "F13", "title": "同角色换存档根仍沿用旧请求", "target": "L11",
        "why": "只去掉本次请求的 RoleDataCS 存档根核对；同一玩家对象重读档后旧请求还能进新根的原生使用。",
        "edits": [(QUICK, '        if (!ReferenceEquals(QuickItemResultReader.ReadSessionRoot(), request.Root)) return false;\n',
                   '        // FAULT: stale save root ignored\n')],
        "expect": "根更换后旧请求不可结算：期望=0 实际=1",
    },
]


def _apply_edits(root: Path, edits: list[tuple[str, str, str]]) -> None:
    for rel, old, new in edits:
        path = root / rel
        text = path.read_text(encoding="utf-8")
        count = text.count(old)
        if count != 1:
            raise RuntimeError(f"注入锚点不唯一：{rel} count={count} old={old[:70]!r}")
        path.write_text(text.replace(old, new, 1), encoding="utf-8", newline="\n")


def _copy_variant(dst_root: Path) -> None:
    for src in CLEAN_ROOT.rglob("*.cs"):
        rel = src.relative_to(CLEAN_ROOT)
        if any(part.lower() in ("bin", "obj") for part in rel.parts):
            continue
        dst = dst_root / rel
        dst.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(src, dst)


def _extract(report: Path):
    inputs = json.loads((report / "inputs.json").read_text(encoding="utf-8"))
    results = json.loads((report / "results.json").read_text(encoding="utf-8"))
    return inputs, results


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--evidence-dir", default=None)
    ns = ap.parse_args()
    evidence = Path(ns.evidence_dir).resolve() if ns.evidence_dir else None
    if evidence:
        evidence.mkdir(parents=True, exist_ok=True)
    stamp = _dt.datetime.now().strftime("%Y%m%d-%H%M%S")
    run_id = stamp + "-" + secrets.token_hex(3)
    temp_root = WORK_ROOT / run_id
    temp_root.mkdir(parents=True, exist_ok=False)
    summary = {"runId": run_id, "faults": []}
    clean_before = runner.snapshot(CLEAN_ROOT)
    ok = True
    final_clean_report = None
    try:
        for fault in FAULTS:
            fid = fault["id"]
            variant = temp_root / fid / "csharp" / "WkAccess"
            _copy_variant(variant)
            _apply_edits(variant, fault["edits"])
            print(f"=== {fid} {fault['title']} -> {fault['target']}")
            rc, report = runner.run(variant, REPORTS, "fault-" + fid, fault["target"])
            entry = {
                "id": fid, "title": fault["title"], "target": fault["target"],
                "why": fault["why"], "expectedFragment": fault["expect"],
                "report": str(report), "detected": False, "message": "",
            }
            rows = []
            if (report / "inputs.json").is_file() and (report / "results.json").is_file():
                inputs, results = _extract(report)
                rows = results.get("results", [])
                entry["buildExit"] = inputs.get("artifact", {}).get("buildExit")
                entry["inputsUnchanged"] = inputs.get("unchangedAfterRun")
            entry["runExit"] = rc
            if len(rows) == 1 and rows[0].get("id") == fault["target"]:
                entry["message"] = rows[0].get("message", "")
                entry["detected"] = (rc == 3 and entry.get("buildExit") == 0
                                     and rows[0].get("status") == "FAIL"
                                     and fault["expect"] in entry["message"])
            if not entry["detected"]:
                ok = False
                print("未按预期检出：" + json.dumps(entry, ensure_ascii=False))
            else:
                print(f"检出：buildExit=0 runExit=3 target={fault['target']} -> {entry['message']}")
            summary["faults"].append(entry)
            if evidence:
                fd = evidence / fid
                fd.mkdir(parents=True, exist_ok=True)
                (fd / "fault-injection.txt").write_text(
                    f"{fid} {fault['title']}\n目标用例：{fault['target']}\n预期断言片段：{fault['expect']}\n"
                    f"故障说明：{fault['why']}\n\n" +
                    "\n\n".join(f"[{rel}]\n--- 原文 ---\n{old}\n+++ 注入后 +++\n{new}"
                                  for rel, old, new in fault["edits"]) + "\n",
                    encoding="utf-8", newline="\n")
                for name in ("build.log", "run.log", "results.json", "summary.txt"):
                    if (report / name).is_file():
                        shutil.copyfile(report / name, fd / name)
                (fd / "verdict.json").write_text(json.dumps(entry, ensure_ascii=False, indent=2) + "\n",
                                                  encoding="utf-8", newline="\n")

            # 每个故障后从干净主源重新构建并全量复跑；不复用任何故障产物。
            restore_rc, restore_report = runner.run(CLEAN_ROOT, REPORTS, fid + "-restored", None)
            if restore_rc != 0:
                ok = False
                print(f"故障 {fid} 后干净重建回归未通过：exit={restore_rc} report={restore_report}")
            final_clean_report = restore_report
            if evidence and (restore_report / "summary.txt").is_file():
                shutil.copyfile(restore_report / "summary.txt",
                                evidence / f"{fid}-after-clean-summary.txt")
        clean_after = runner.snapshot(CLEAN_ROOT)
        clean_unchanged = clean_before == clean_after
        summary.update({
            "allDetected": ok, "cleanBeforeEqualCleanAfter": clean_unchanged,
            "cleanFinalReport": str(final_clean_report) if final_clean_report else None,
        })
        if final_clean_report and (final_clean_report / "results.json").is_file():
            final_results = json.loads((final_clean_report / "results.json").read_text(encoding="utf-8"))
            summary["cleanFinal"] = {k: final_results.get(k) for k in ("total", "passed", "failed")}
        if evidence:
            (evidence / "reverse-summary.json").write_text(
                json.dumps(summary, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
            if final_clean_report and (final_clean_report / "summary.txt").is_file():
                shutil.copyfile(final_clean_report / "summary.txt", evidence / "final-clean-summary.txt")
                shutil.copyfile(final_clean_report / "results.json", evidence / "final-clean-results.json")
        print(json.dumps({k: summary[k] for k in ("allDetected", "cleanBeforeEqualCleanAfter", "cleanFinal")},
                         ensure_ascii=False))
        if not clean_unchanged:
            ok = False
        return 0 if ok else 1
    except Exception as exc:
        summary["toolError"] = f"{type(exc).__name__}: {exc}"
        if evidence:
            (evidence / "reverse-summary.json").write_text(
                json.dumps(summary, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
        print(f"反向工具异常：{type(exc).__name__}: {exc}", file=sys.stderr)
        return 4
    finally:
        # 临时故障源副本不进入交付；报告已保留。
        try:
            shutil.rmtree(temp_root)
        except OSError:
            pass


if __name__ == "__main__":
    raise SystemExit(main())
