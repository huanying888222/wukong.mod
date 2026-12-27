#!/usr/bin/env python3
"""AD659-48/49 反向故障：每个错误各用独立生产源副本、独立重编译，编译成功且指定行为断言失败才算检出。"""
from __future__ import annotations

import argparse
import datetime
import difflib
import json
import shutil
import subprocess
import sys
import uuid
from pathlib import Path

TESTS = Path(__file__).resolve().parent
TOOL = TESTS.parent
ROOT = TOOL.parents[1]
OBS = "BM/Battle/NativeLockObserver.cs"
SUB = "BM/Battle/LockedEnemyHealthSubscription.cs"
sys.path.insert(0, str(TOOL))
from run import PROD, EXTRA, EXPECTED_COUNT

POLICY = "A11yMod/Features/Control/LockHealthPolicy.cs"


def rep(old: str, new: str):
    return old, new


FAULTS = [
    {
        "id": "F01", "target": "B08", "expected_error": "新增发声数不符",
        "name": "自动镜头写Manual被误当玩家原生锁并补报名字",
        "edits": [(OBS, [rep(
            "            try { SynchronizeTarget(true); }\n            catch (Exception ex) { A11yLog.Warning(\"[锁敌血量] 目标变化处理异常: \" + ex.GetType().Name); }",
            "            try\n            {\n                SynchronizeTarget(true);\n                var __wrong = ReadLockedEnemy(_player);\n                if (__wrong != null) _rules.AnnounceLocked(ResolveName(__wrong));\n            }\n            catch (Exception ex) { A11yLog.Warning(\"[锁敌血量] 目标变化处理异常: \" + ex.GetType().Name); }",
        )])],
    },
    {
        "id": "F02", "target": "B17", "expected_error": "新增发声数不符",
        "name": "玩家动作内嵌套MOD程序化改目标，来源隔离丢失而补报",
        "edits": [(OBS, [rep(
            "            if (Volatile.Read(ref _programmaticEpoch) != action.ProgrammaticEpoch) return;\n",
            "            // 故障：不再否决被程序化来源改写的玩家动作。\n",
        )])],
    },
    {
        "id": "F03", "target": "A09", "expected_error": "新增发声数不符",
        "name": "初锁20%不静默记档而把当前档补报",
        "edits": [(OBS, [rep(
            "                _rules.Baseline(target, hp, max);",
            "                { _rules.Observe(target, ResolveName(target), 100f, 100f); _rules.Observe(target, ResolveName(target), hp, max); }",
        )])],
    },
    {
        "id": "F04", "target": "A07", "expected_error": "新增发声数不符",
        "name": "一击跨多档时把跳过的浅档逐档连报",
        "edits": [(POLICY, [rep(
            "            if (stage > Deepest) Deepest = stage;",
            "            if (announce && Deepest == HealthStage.None && stage > HealthStage.Half) SpeakHealth(DisplayName(name) + StageText(HealthStage.Half));\n            if (stage > Deepest) Deepest = stage;",
        )])],
    },
    {
        "id": "F05", "target": "A12", "expected_error": "新增发声数不符",
        "name": "回血时重置已达档位，导致下一轮同一档重复播报",
        "edits": [(POLICY, [rep(
            "if (stage > Deepest) Deepest = stage;",
            "Deepest = stage;",
        )])],
    },
    {
        "id": "F06", "target": "C05", "expected_error": "新增发声数不符",
        "name": "切换后旧监听活门与当前来源核对一并缺失，旧目标迟到回调仍发声",
        "edits": [
            (SUB, [rep(
                "        if (!_active || (attrId != HpId && attrId != HpMaxId)) return;",
                "        if (attrId != HpId && attrId != HpMaxId) return;",
            )]),
            (OBS, [rep(
                "            if (!IsCurrent || !ReferenceEquals(_health, source) || !ReferenceEquals(_observedTarget, target)) return;",
                "            if (!IsCurrent) return;",
            )]),
        ],
    },
    {
        "id": "F07", "target": "C09", "expected_error": "新增发声数不符",
        "name": "绑定后读数失败被当作满血建基线，首个可靠回调被误当受伤",
        "edits": [(OBS, [rep(
            "            if (!subscription.TryRead(out float hp, out float max))\n                A11yLog.Warning(\"[锁敌血量] 绑定时读数失败，不猜满血/零血，等首个可靠通知\");",
            "            if (!subscription.TryRead(out float hp, out float max))\n            {\n                A11yLog.Warning(\"[锁敌血量] 绑定时读数失败，不猜满血/零血，等首个可靠通知\");\n                _rules.Baseline(target, 100f, 100f);\n            }",
        )])],
    },
    {
        "id": "F08", "target": "HP02", "expected_error": "出声文件或次数不符",
        "name": "把危急音误绑到25%的重伤档",
        "edits": [(POLICY, [rep("max <= 0.20, name", "max <= 0.25, name")])],
    },
    {
        "id": "F09", "target": "HP02", "expected_error": "出声文件或次数不符",
        "name": "语音关闭时误吞独立音效",
        "edits": [(POLICY, [rep("if (cue)", "if (cue && EnemyHealthAlerts.SpeechEnabled)")])],
    },
    {
        "id": "F10", "target": "HP01", "expected_error": "新增发声数不符",
        "name": "忽略播报开关",
        "edits": [(POLICY, [rep("if (announce && EnemyHealthAlerts.SpeechEnabled)", "if (announce)")])],
    },
]


def main(argv):
    ap = argparse.ArgumentParser()
    ap.add_argument("--run-id", default="")
    ap.add_argument("--only", default="")
    args = ap.parse_args(argv)
    run = args.run_id or (datetime.datetime.now().strftime("%Y%m%d-%H%M%S") + "-" + uuid.uuid4().hex[:8])
    base = TOOL / "reports" / ("reverse-" + run)
    work = TOOL / ".work" / ("faults-" + run)
    if base.exists() and any(base.iterdir()):
        print("拒绝写入已有反向报告 " + str(base), file=sys.stderr)
        return 4
    base.mkdir(parents=True, exist_ok=True)
    work.mkdir(parents=True, exist_ok=True)
    summary = []
    for fault in FAULTS:
        fid = fault["id"]
        if args.only and fid not in args.only.split(","):
            continue
        out = base / fid
        report = out / "report"
        out.mkdir(parents=True, exist_ok=True)
        copy = work / fid / "WkAccess"
        for rel in PROD + EXTRA:
            (copy / rel).parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(ROOT / "csharp" / "WkAccess" / rel, copy / rel)
        diff_chunks = []
        for rel, edits in fault["edits"]:
            path = copy / rel
            before = path.read_text(encoding="utf-8")
            after = before
            for old, new in edits:
                count = after.count(old)
                if count != 1:
                    print(f"{fid} 注入定位失败 {rel} 命中{count}次：{old[:70]!r}", file=sys.stderr)
                    return 4
                after = after.replace(old, new, 1)
            path.write_text(after, encoding="utf-8", newline="")
            diff_chunks.extend(difflib.unified_diff(before.splitlines(True), after.splitlines(True), fromfile="a/" + rel, tofile="b/" + rel))
        (out / "mutation.diff").write_text("".join(diff_chunks), encoding="utf-8")
        (out / "fault.json").write_text(json.dumps(fault, ensure_ascii=False, indent=2), encoding="utf-8")
        cmd = [sys.executable, "-X", "utf8", str(TOOL / "run.py"), "--mod-root", str(copy), "--report-dir", str(report), "--run-id", f"{run}-{fid}", "--label", fid]
        log = out / "runner.log"
        with log.open("w", encoding="utf-8", errors="replace") as f:
            code = subprocess.call(cmd, cwd=str(ROOT), stdout=f, stderr=subprocess.STDOUT)
        meta_path = report / "meta.json"
        results_path = report / "results.json"
        meta = json.loads(meta_path.read_text(encoding="utf-8")) if meta_path.is_file() else {}
        failed = None
        results = {}
        if results_path.is_file():
            results = json.loads(results_path.read_text(encoding="utf-8"))
            failed = next((c for c in results.get("Cases", []) if c.get("Id") == fault["target"]), None)
        hit = (
            meta.get("build_exit") == 0
            and meta.get("test_exit") == 3
            and code == 3
            and failed is not None
            and failed.get("Passed") is False
            and fault["expected_error"] in (failed.get("Error") or "")
            and results.get("Result") == "FAIL"
        )
        item = {
            "id": fid, "name": fault["name"], "target": fault["target"], "expected_error": fault["expected_error"],
            "build_exit": meta.get("build_exit"), "test_exit": meta.get("test_exit"), "runner_exit": code,
            "target_passed": None if failed is None else failed.get("Passed"),
            "target_error": None if failed is None else failed.get("Error"),
            "hit": hit,
        }
        summary.append(item)
        (out / "verdict.json").write_text(json.dumps(item, ensure_ascii=False, indent=2), encoding="utf-8")
        print(f"{fid} target={fault['target']} build={item['build_exit']} test={item['test_exit']} hit={hit} :: {item['target_error']}")
        if not hit:
            text = log.read_text(encoding="utf-8", errors="replace")
            print(text[-4000:], file=sys.stderr)
            return 4
    # 反向全部之后，重新从正式源（未注入副本）跑全量，证明干净版仍通过。
    clean_report = base / "clean-after-faults"
    cmd = [sys.executable, "-X", "utf8", str(TOOL / "run.py"), "--report-dir", str(clean_report), "--run-id", f"{run}-clean", "--label", "clean-after-faults"]
    with (base / "clean-after-faults.log").open("w", encoding="utf-8", errors="replace") as f:
        clean_code = subprocess.call(cmd, cwd=str(ROOT), stdout=f, stderr=subprocess.STDOUT)
    clean_results = json.loads((clean_report / "results.json").read_text(encoding="utf-8")) if (clean_report / "results.json").is_file() else {}
    clean_ok = clean_code == 0 and clean_results.get("Result") == "PASS" and clean_results.get("Passed") == clean_results.get("Total") == EXPECTED_COUNT
    lines = [f"AD659-48/49 反向故障验证 {run}", f"faults={len(summary)} all_hit={all(i['hit'] for i in summary)} clean_after_exit={clean_code} clean_after={clean_ok}", ""]
    for item in summary:
        lines.append(f"{item['id']} hit={item['hit']} target={item['target']} build_exit={item['build_exit']} test_exit={item['test_exit']}")
        lines.append("  defect=" + item["name"])
        lines.append("  target_error=" + str(item["target_error"]))
    (base / "summary.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    (base / "summary.json").write_text(json.dumps({"run": run, "faults": summary, "clean_after_exit": clean_code, "clean_after_ok": clean_ok}, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"反向故障 {sum(i['hit'] for i in summary)}/{len(summary)} 检出；清除后干净全量退出={clean_code} {clean_results.get('Passed')}/{clean_results.get('Total')}")
    if not clean_ok or not all(i["hit"] for i in summary):
        return 4
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main(sys.argv[1:]))
    except Exception as exc:
        print("反向故障工具失败: " + repr(exc), file=sys.stderr)
        sys.exit(4)
