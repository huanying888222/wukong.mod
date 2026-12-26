#!/usr/bin/env python3
"""QuickItemResultCheck 反向故障验证。

每个故障都从干净正式输入复制出独立临时源码副本，只改该副本；先由 run.py 的
dotnet build 证实编译退出 0，再只跑指定用例要求它退出 3 并命中预期断言；
随后立刻用干净源码复跑全套，要求退出 0／98 通过。绝不复用故障 DLL。
"""
from __future__ import annotations

import argparse
import copy
import datetime as _dt
import json
import secrets
import shutil
import sys
from pathlib import Path

TOOL_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(TOOL_DIR))
import run as runner  # noqa: E402

CLEAN_ROOT = TOOL_DIR.parent.parent / "csharp" / "WkAccess"
REPORTS = TOOL_DIR / "reports"

FAULTS = [
    {
        "id": "F01", "title": "槽位方向映射错一位", "target": "A02",
        "edits": [("A11yMod/Features/Item/QuickItemResultPolicy.cs",
                   "var direction = EquipLayout.ShortcutDirection(position);",
                   "var direction = EquipLayout.ShortcutDirection((position + 1) % 4); // FAULT")],
        "expect": "随身物品下，已配置保命丹。",
        "why": "把 Position 的方向旋转一格；四方向配置/改配的句子必须能检出。",
    },
    {
        "id": "F02", "title": "把任意扣减都当原生使用", "target": "B17",
        "edits": [("A11yMod/Patches/QuickItemResultPatch.cs",
                   "bool eligible = OldValue > NewValue\n                && QuickItemResultReader.IsNativeUse(Reason)\n                && QuickItemResultReader.IsUsableConsumable(itemId);",
                   "bool eligible = OldValue > NewValue; // FAULT")],
        "expect": "播报序列不符",
        "why": "去掉原因/物品类型资格；卖出、丢弃、合成、交付等非使用扣减会误报。",
    },
    {
        "id": "F03", "title": "用完最后一颗漏报", "target": "B02",
        "edits": [("A11yMod/Features/Item/QuickItemResultPolicy.cs",
                   "            if (!eligible) return false;\n            if (_last.TryGetValue(itemId, out var last)",
                   "            if (after == 0) return false; // FAULT\n            if (!eligible) return false;\n            if (_last.TryGetValue(itemId, out var last)")],
        "expect": "实际=[]",
        "why": "把余量 0 误当失败；1→0 必须仍报“回生丹剩余0”。",
    },
    {
        "id": "F04", "title": "补货后相同 1→0 被旧记录吞掉", "target": "B04",
        "edits": [("A11yMod/Features/Item/QuickItemResultPolicy.cs",
                   "                _last.Remove(itemId);\n                return false;",
                   "                return false; // FAULT: replenishment does not clear")],
        "expect": "实际=[回生丹剩余0]",
        "why": "增加数量不再清旧记录；补回后的第二次 1→0 被去重，不再读出。",
    },
    {
        "id": "F05", "title": "使用结果漏掉“剩余”二字", "target": "B01",
        "edits": [("A11yMod/Features/Item/QuickItemResultPolicy.cs",
                   "return $\"{name!.Trim()}剩余{remaining}\";",
                   "return $\"{name!.Trim()}{remaining}\"; // FAULT")],
        "expect": "实际=[回生丹4]",
        "why": "复现协作版摘录 NativeItemUsePatch 只拼 name + after 的文案缺口。",
    },
    {
        "id": "F06", "title": "相信回调新值，不读真实余量", "target": "B11",
        "edits": [("A11yMod/Patches/QuickItemResultPatch.cs",
                   "if (!QuickItemResultReader.TryReadRemaining(itemId, out int actual) || actual != NewValue) return;",
                   "int actual = NewValue; // FAULT: do not read real bag quantity")],
        "expect": "期望=[] 实际=[回生丹剩余4]",
        "why": "不核对背包实际余量；旧回调/异步不一致时会把过时新值念成真实余量。",
    },
    {
        "id": "F07", "title": "背包读取失败当作剩余零", "target": "B10",
        "edits": [("A11yMod/Patches/QuickItemResultPatch.cs",
                   "if (!QuickItemResultReader.TryReadRemaining(itemId, out int actual) || actual != NewValue) return;",
                   "if (!QuickItemResultReader.TryReadRemaining(itemId, out int actual)) actual = 0; // FAULT\n            if (actual != NewValue) return;")],
        "expect": "期望=[] 实际=[回生丹剩余0]",
        "why": "读取抛异常时仍把 actual 伪造为 0；最后一颗读取失败会被误报为已用完。",
    },
    {
        "id": "F08", "title": "去掉背包归属当前玩家的核对", "target": "B22",
        "edits": [("BM/UI/QuickItemResultReader.cs",
                   "return pawn != null && !pawn.IsDestroyed && ReferenceEquals(pawn, controlled);",
                   "return true; // FAULT: ignore controlled-pawn ownership")],
        "expect": "期望=[] 实际=[回生丹剩余4]",
        "why": "其他玩家的 Pawn/PlayerState 数量变化被当成本机使用。",
    },
    {
        "id": "F09", "title": "去掉同一扣减的重复通知判重", "target": "B12",
        "edits": [("A11yMod/Features/Item/QuickItemResultPolicy.cs",
                   "            if (_last.TryGetValue(itemId, out var last) && last.Before == before && last.After == after)\n                return false;",
                   "            // FAULT: no duplicate transition check")],
        "expect": "实际=[回生丹剩余4 | 回生丹剩余4 | 回生丹剩余4]",
        "why": "同一 (Before,After) 重复通知被重复朗读。",
    },
    {
        "id": "F10", "title": "配置成功只信请求编号，不核对真实槽位", "target": "A13",
        "edits": [
            ("A11yMod/Patches/QuickItemResultPatch.cs",
             "if (actual.Value != itemId)", "if (actual.Value == -1) // FAULT: skip actual-slot verification"),
            ("A11yMod/Features/Item/QuickItemResultPolicy.cs",
             "if (actualItemId != requestedItemId) return null;",
             "if (actualItemId == -1) return null; // FAULT: skip actual item identity"),
        ],
        "expect": "实际=[随身物品右，已配置保命丹。",
        "why": "成功回包时实际槽里仍是回生丹/空，却按请求的保命丹报成功。",
    },
    {
        "id": "F11", "title": "配置/取消不看回包成功码", "target": "A10",
        "edits": [("A11yMod/Patches/QuickItemResultPatch.cs",
                   "if (response.Head.Ret != MsgErrCode.ErrSuccess) return;",
                   "// FAULT: ignore response failure return code")],
        "expect": "期望=[] 实际=[随身物品上，已配置回生丹。]",
        "why": "失败回包在真实槽位碰巧已指向该物品时被误当本次成功。",
    },
    {
        "id": "F12", "title": "同一成功回包重复通知不去重", "target": "A16",
        "edits": [("A11yMod/Patches/QuickItemResultPatch.cs",
                   "                if (seen.Txn == txn && ReferenceEquals(seen.Owner, owner)) return false;",
                   "                if (seen.Txn == txn && ReferenceEquals(seen.Owner, owner)) { } // FAULT")],
        "expect": "实际=[随身物品下，已配置朝元膏。 | 随身物品下，已配置朝元膏。 | 随身物品下，已配置朝元膏。]",
        "why": "同一个 Txnid 的三次重复回包各报一次。",
    },
    {
        "id": "F13", "title": "取消成功不看槽位是否真的清空", "target": "A14",
        "edits": [("A11yMod/Patches/QuickItemResultPatch.cs",
                   "if (actual.Value > 0)", "if (actual.Value == -1) // FAULT: skip cleared-slot check")],
        "expect": "期望=[] 实际=[已取消随身物品配置。",
        "why": "回包成功但槽位仍指向回生丹，仍误报已取消。",
    },
    {'id': 'F14', 'title': '流水不匹配', 'target': 'T01', 'why': '流水不匹配', 'edits': [('A11yMod/Patches/QuickItemResultPatch.cs', 'request.Head.Txnid != response.Head.Txnid', 'false')], 'expect': '播报序列不符'},
    {'id': 'F15', 'title': '错答类型', 'target': 'T02', 'why': '错答类型', 'edits': [('A11yMod/Patches/QuickItemResultPatch.cs', 'response.Head.Cmd != (isSet', 'false && response.Head.Cmd != (isSet')], 'expect': '播报序列不符'},
    {'id': 'F16', 'title': '旧轮次', 'target': 'T07', 'why': '旧轮次', 'edits': [('A11yMod/Patches/QuickItemResultPatch.cs', 'ReferenceEquals(_round, _run)', 'true')], 'expect': '播报序列不符'},
    {'id': 'F17', 'title': '旧存档', 'target': 'T09', 'why': '旧存档', 'edits': [('A11yMod/Patches/QuickItemResultPatch.cs', 'ReferenceEquals(_root, QuickItemResultReader.ReadSessionRoot())', 'true')], 'expect': '播报序列不符'},
    {'id': 'F18', 'title': '空槽推断', 'target': 'T04', 'why': '空槽推断', 'edits': [('BM/UI/QuickItemResultReader.cs', 'return value; // 取消操作', 'return value ?? 0; // 取消操作')], 'expect': '播报序列不符'},
]


def _apply_edits(root: Path, edits: list[tuple[str, str, str]]) -> None:
    for rel, old, new in edits:
        path = root / rel
        text = path.read_text(encoding="utf-8")
        count = text.count(old)
        if count != 1:
            raise RuntimeError(f"注入锚点不唯一：{rel} count={count} old={old[:48]!r}")
        path.write_text(text.replace(old, new, 1), encoding="utf-8", newline="\n")


def _copy_prod(dst_root: Path) -> None:
    for rel in runner.PROD_INPUTS:
        src = CLEAN_ROOT / rel
        dst = dst_root / rel
        dst.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(src, dst)


def _extract_target(report: Path) -> tuple[dict, dict, str]:
    inputs = json.loads((report / "inputs.json").read_text(encoding="utf-8"))
    results = json.loads((report / "results.json").read_text(encoding="utf-8"))
    runlog = (report / "run.log").read_text(encoding="utf-8", errors="replace")
    return inputs, results, runlog


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--evidence-dir", default=None)
    ns = ap.parse_args()
    evidence = Path(ns.evidence_dir).resolve() if ns.evidence_dir else None
    if evidence:
        evidence.mkdir(parents=True, exist_ok=True)
    stamp = _dt.datetime.now().strftime("%Y%m%d-%H%M%S")
    fault_run_id = stamp + "-" + secrets.token_hex(3)
    temp_root = TOOL_DIR / "_fault_runs" / fault_run_id
    temp_root.mkdir(parents=True, exist_ok=False)
    summary = {"runId": fault_run_id, "faults": []}
    clean_before = runner.snapshot(CLEAN_ROOT)
    ok = True
    try:
        for fault in FAULTS:
            fid = fault["id"]
            variant = temp_root / fid / "csharp" / "WkAccess"
            _copy_prod(variant)
            _apply_edits(variant, fault["edits"])
            print(f"=== {fid} {fault['title']} -> 目标 {fault['target']}")
            rc, report = runner.run(variant, REPORTS, "fault-" + fid, fault["target"])
            inputs, results, runlog = _extract_target(report)
            entry = {
                "id": fid, "title": fault["title"], "target": fault["target"],
                "why": fault["why"], "expectedFragment": fault["expect"],
                "buildExit": inputs.get("artifact", {}).get("buildExit"),
                "runExit": rc,
                "report": str(report), "detected": False, "message": "",
            }
            rows = results.get("results", []) if isinstance(results, dict) else []
            if len(rows) == 1 and rows[0].get("id") == fault["target"]:
                entry["message"] = rows[0].get("message", "")
                entry["detected"] = (rc == 3 and entry["buildExit"] == 0 and rows[0].get("status") == "FAIL"
                                     and fault["expect"] in entry["message"])
            if not entry["detected"]:
                ok = False
                print(f"未按预期检出：{json.dumps(entry, ensure_ascii=False)}")
            else:
                print(f"检出：buildExit=0 runExit=3 目标={fault['target']} 断言命中 -> {entry['message']}")
            if evidence:
                (evidence / f"{fid}-injection.txt").write_text(
                    f"{fid} {fault['title']}\n目标用例：{fault['target']}\n预期断言片段：{fault['expect']}\n"
                    f"故障说明：{fault['why']}\n\n" +
                    "\n\n".join(f"[{rel}]\n--- 原文 ---\n{old}\n+++ 注入后 +++\n{new}" for rel, old, new in fault["edits"]) + "\n",
                    encoding="utf-8", newline="\n")
                shutil.copyfile(report / "build.log", evidence / f"{fid}-build.log")
                shutil.copyfile(report / "run.log", evidence / f"{fid}-run.log")
                (evidence / f"{fid}-summary.txt").write_text(
                    f"buildExit={entry['buildExit']}\nrunExit={rc}\ndetected={entry['detected']}\n"
                    f"target={entry['target']}\nmessage={entry['message']}\nreport={report}\n", encoding="utf-8", newline="\n")

            # 每个故障后都从干净正式输入重新构建并复跑完整 98 例，不能复用故障 DLL。
            restore_rc, restore_report = runner.run(CLEAN_ROOT, REPORTS, fid + "-restored", None)
            rinputs, rresults, _ = _extract_target(restore_report)
            passed = rresults.get("passed") if isinstance(rresults, dict) else None
            total = rresults.get("total") if isinstance(rresults, dict) else None
            cleared = restore_rc == 0 and rinputs.get("artifact", {}).get("buildExit") == 0 and passed == total == 98
            entry["restored"] = {"report": str(restore_report), "exit": restore_rc,
                                 "passed": passed, "total": total, "cleared": cleared}
            if evidence:
                (evidence / f"{fid}-restored-summary.txt").write_text(
                    f"clean rebuild exit={rinputs.get('artifact', {}).get('buildExit')}\nclean full run exit={restore_rc}\n"
                    f"total={total} passed={passed}\nreport={restore_report}\ncleared={cleared}\n",
                    encoding="utf-8", newline="\n")
            if not cleared:
                ok = False
                print(f"恢复复跑失败：{entry['restored']}")
            else:
                print(f"干净源码复跑：exit=0 {passed}/{total}；报告 {restore_report}")
            summary["faults"].append(entry)
        clean_after = runner.snapshot(CLEAN_ROOT)
        summary["cleanSourcesUnchanged"] = clean_before == clean_after
        summary["ok"] = bool(ok and summary["cleanSourcesUnchanged"])
        summary["allDetected"] = sum(1 for f in summary["faults"] if f["detected"])
        summary["allRestored"] = sum(1 for f in summary["faults"] if f.get("restored", {}).get("cleared"))
    finally:
        # 只清理本脚本创建的本次临时副本（绝对目录经 TOOL_DIR/_fault_runs 生成）。
        expected_parent = (TOOL_DIR / "_fault_runs").resolve()
        if temp_root.resolve().parent == expected_parent and temp_root.exists():
            shutil.rmtree(temp_root)
        try:
            if expected_parent.exists() and not any(expected_parent.iterdir()):
                expected_parent.rmdir()
        except OSError:
            pass
    out_dir = REPORTS / ("faults-" + fault_run_id)
    out_dir.mkdir(parents=True, exist_ok=True)
    summary_text = json.dumps(summary, ensure_ascii=False, indent=2) + "\n"
    (out_dir / "faults-summary.json").write_text(summary_text, encoding="utf-8", newline="\n")
    if evidence:
        (evidence / "faults-summary.json").write_text(summary_text, encoding="utf-8", newline="\n")
    print(f"反向汇总：检出 {summary.get('allDetected', 0)}/{len(FAULTS)}；恢复复跑 {summary.get('allRestored', 0)}/{len(FAULTS)}；干净源码未变={summary.get('cleanSourcesUnchanged')}；ok={summary.get('ok')}")
    print(f"报告：{out_dir}")
    return 0 if summary.get("ok") else 3


if __name__ == "__main__":
    raise SystemExit(main())
