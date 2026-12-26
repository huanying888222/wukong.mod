#!/usr/bin/env python3
"""Run each reverse fault in an independent compiled copy, then rerun the clean source.

Exit 0: every variant compiled (build_exit=0), its named assertion failed (test_exit=3),
and the clean rerun passed (test_exit=0). Other outcomes are validation/tool failures (4).
"""
from __future__ import annotations

import datetime
import difflib
import hashlib
import json
import os
import subprocess
import sys
import uuid
from pathlib import Path

TESTS = Path(__file__).resolve().parent
TOOL = TESTS.parent
ROOT = TOOL.parents[1]
PROD = ROOT / "csharp" / "WkAccess" / "BM" / "Battle" / "StatusOnset.cs"
RUNNER = TOOL / "run.py"


def fault(fid, title, target_case, expected_error, replacements, policy):
    return {
        "id": fid, "title": title, "target_case": target_case,
        "expected_error": expected_error, "replacements": replacements, "policy": policy,
    }


POLICY = ROOT / "csharp/WkAccess/A11yMod/Features/Control/StatusOnsetPolicy.cs"
FAULTS = [
    fault('R01-refresh-abnormal', '四灾刷新重复播报', 'F43-Abnormal_Poison',
          '重复：同一最终效果再次触发（刷新） 输出不符', [('if (!_activeAbnormal.Add(type) || baseline) return;', '_activeAbnormal.Add(type); if (baseline) return;')], True),
    fault('R02-refresh-special', '特殊状态重复通知重报', 'F45-Voice',
          '重复：即使重送字典新增通知也不重报 输出不符', [('if (baseline || alreadyActive) return;', 'if (baseline) return;')], True),
    fault('R03-speak-abnormal-removal', '四灾解除时误开口', 'F43-Abnormal_Poison',
          '解除：AbnormalRemoved 不播报 输出不符', [('_activeAbnormal.Remove(type);', '_activeAbnormal.Remove(type); Announce("中毒");')], True),
    fault('R04-abnormal-forget-clear', '四灾解除后未重置，再生效不再报', 'F43-Abnormal_Poison',
          '解除后再次进入最终效果 输出不符', [('_activeAbnormal.Remove(type);', '_ = type;')], True),
    fault('R05-speak-special-removal', '特殊状态解除时误开口', 'F45-Voice',
          '解除：最后一份实际移除不播报 输出不符', [('=> _activeSpecial.Remove(id);', '{ _activeSpecial.Remove(id); Announce("魔音"); }')], True),
    fault('R06-special-forget-clear', '特殊状态最后解除未清账，再生效不再报', 'F45-Voice',
          '解除后再次实际新增 输出不符', [('=> _activeSpecial.Remove(id);', '{ }')], True),
    fault('R07-old-actor-still-speaks', '旧角色迟到回调仍能播', 'L-MapChange',
          '旧A已排队的异常/效果回调迟到 输出不符', [('bool Current => !_disposed && _subscribed && _owner.IsCurrent && ReferenceEquals(_owner.Bound, this) &&\n            !Actor.IsDestroyed && ReferenceEquals(WkUtils.GetControlledPawn(), Actor) &&\n            ReferenceEquals(_events, BUS_EventCollectionCS.Get(Actor));', 'bool Current => _owner.IsCurrent;')], False),
    fault('R08-immune-abnormal-false-report', '四灾未最终生效/免疫时误报', 'I-Abnormal',
          '免疫/未生效 中毒：仅有通知、最终状态 false 输出不符', [('if (!BGUFuncLib_AbnormalState.IsInFinalAbnormalState(Actor, type)) return;', '')], False),
    fault('R09-inactive-special-false-report', '非激活/延迟未到/过期实例误报', 'N-Special',
          'bActive=false 的字典项 输出不符', [('if (!IsCandidate(inst)) return;', '')], False),
    fault('R10-notification-only-false-report', '无实际实例的添加通知误报（免疫/未生效）', 'I-Special',
          '误导性字典新增通知但无实例 输出不符', [('if (buffs == null || !buffs.GetBuffInstData(buffId, out var inst) || inst == null ||\n                    inst.BuffID != buffId) return;', 'if (buffs == null) return;\n                var inst = new BuffInstData { BuffID=buffId, bActive=true, Layer=1, BuffSourceType=source };')], False),
    fault('R11-baseline-ignored', '初始化已有状态被当作新发生补报', 'B-Abnormal',
          '初始化后四种刷新通知全部静默 输出不符', [('                SeedAbnormalBaseline();\n                SeedSpecialBaseline();', '')], False),
    fault('R12-repeated-init-stacks', '同对象重复初始化叠加订阅', 'R-RepeatedInit',
          '重复初始化叠加/丢失角色监听', [('if (_root == null) _root = new Root(create);', '_root = new Root(create);')], False),
    fault('R13-partial-no-rollback', '部分角色订阅成功后异常，未撤回已装处理器', 'P-Actor-3',
          '角色四类通知未全部撤回', [('                A11yLog.Warning($"[StatusOnset] 角色通知仅部分订阅成功，正在全部撤回: {ex.GetType().Name}");\n                Dispose();\n                return false;\n', '                A11yLog.Warning($"[StatusOnset] injected: 部分失败但不撤回: {ex.GetType().Name}");\n                _subscribed = true;\n                return true;\n')], False),
    fault('R14-stop-does-not-detach', 'Stop后没有退订，有效监听残留', 'S-StopRestart',
          'Stop 后仍有有效监听', [('        try { root.Dispose(); }\n', '        try { /* injected: 停止时故意不拆线 */ }\n')], False),
    fault('R15-map-leave-keeps-old', '换图开始不退旧角色订阅', 'L-MapChange',
          '换图开始未退净旧角色监听', [('void OnLeaving(string _) => Leave();', 'void OnLeaving(string _) { }')], False),
    fault('R16-partial-instance-removal-clears', '同类仍有实例时，部分移除过早清语义账', 'M-Voice',
          'A解除后B仍有效，重送B的重复通知也不重报 输出不符', [('=> _activeSpecial.Remove(id);', '=> _activeSpecial.Clear();')], True),
    fault('R17-semantic-lookalike-false-report', '只凭相似减益组把无关状态猜成魔音', 'U-Unrelated',
          '没有魔音身份 输出不符', [('        if (tip.Contains("魔音") && life && (attack || restrict))\n', '        if (life && (attack || restrict)) // injected: 只凭相似效果猜身份\n')], False),
    fault('R18-mention', '说明文字误判', 'J-Mention',
          '抗性说明 输出不符', [('Named(tip, "熔岩灼伤")', 'tip.Contains("熔岩灼伤")')], False),
    fault('R19-clear', '整表清空未重置', 'J-Clear',
          '清空后重新获得 输出不符', [('_listener.Cleared();', '')], False),
    fault('R20-leaving', '过图期间重新绑定', 'J-Leaving',
          '旧角色不能重挂 输出不符', [('_leaving = true;', '_leaving = false;')], False),
    fault('R21-periodic', '持续伤害当成首次效果', 'J-PendingPair',
          '持续伤害不是首次通知 输出不符', [('if (!_pending.TryGetValue(id, out var expected) || periodical ||', 'if (!_pending.TryGetValue(id, out var expected) ||')], False),
    fault('R22-layer', '零层误报', 'J-Invalid',
          '零层 输出不符', [('inst.Layer <= 0', 'inst.Layer < 0')], False),
    fault('R23-bus', '未切换事件集', 'J-Bus',
          '未切换角色事件集', [('if (Bound != null && Bound.Matches(actor))', 'if (Bound != null && ReferenceEquals(Bound.Actor, actor))')], False),
    fault('R24-cancel', '取消一项导致其他项不再接收', 'J-PendingPair',
          '第二种效果仍要监听且仅一份', [('if (!_watchEffect || _pending.Count != 0) return;', 'if (!_watchEffect) return;')], False),
]


def sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def main() -> int:
    originals = {p: p.read_text(encoding="utf-8") for p in (PROD,POLICY)}
    hashes = {p: sha(p) for p in originals}
    run_id = datetime.datetime.now().strftime("%Y%m%d-%H%M%S") + "-" + uuid.uuid4().hex[:8]
    reports = TOOL / "reports" / ("reverse-validation-" + run_id)
    reports.mkdir(parents=True)
    copies = TOOL / ".work" / ("faults-" + run_id)
    copies.mkdir(parents=True)
    summary = {
        "run_id": run_id, "production_source": str(PROD), "production_sha256": sha(PROD), "policy_sha256": sha(POLICY),
        "generated_at": datetime.datetime.now().isoformat(timespec="seconds"),
        "faults": [], "clean_rerun": {},
    }
    all_ok = True
    for f in FAULTS:
        fid = f["id"]
        source = POLICY if f["policy"] else PROD
        original = originals[source]
        mutated = original
        overrides = []
        for old, new in f["replacements"]:
            count = mutated.count(old)
            if count != 1:
                raise RuntimeError(f"{fid}: replacement anchor count={count}: {old[:80]!r}")
            mutated = mutated.replace(old, new, 1)
            overrides.append((old, new))
        if mutated == original:
            raise RuntimeError(fid + ": mutation produced no change")
        mod_root = copies / fid[:3] / "WkAccess"
        for p in originals:
            dst = mod_root / p.relative_to(ROOT / "csharp/WkAccess")
            dst.parent.mkdir(parents=True, exist_ok=True)
            dst.write_text(originals[p], encoding="utf-8", newline="\n")
        target = mod_root / source.relative_to(ROOT / "csharp/WkAccess")
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_text(mutated, encoding="utf-8", newline="\n")
        fault_dir = reports / fid
        fault_dir.mkdir()
        fault_reports = fault_dir / "report"
        diff = "".join(difflib.unified_diff(
            original.splitlines(keepends=True), mutated.splitlines(keepends=True),
            fromfile=source.relative_to(ROOT).as_posix(),
            tofile="injected/" + fid + "/" + source.name, n=2,
        ))
        (fault_dir / "mutation.diff").write_text(diff, encoding="utf-8")
        cmd = [
            sys.executable, "-X", "utf8", str(RUNNER), "--mod-root", str(mod_root),
            "--report-dir", str(fault_reports), "--run-id", run_id + "-" + fid, "--label", fid,
        ]
        proc = subprocess.run(cmd, cwd=str(ROOT), capture_output=True, text=True, encoding="utf-8", errors="replace")
        (fault_reports / "driver.log").write_text(proc.stdout + ("\n[stderr]\n" + proc.stderr if proc.stderr else ""), encoding="utf-8")
        meta_path = fault_reports / "meta.json"
        meta = json.loads(meta_path.read_text(encoding="utf-8")) if meta_path.is_file() else {}
        results_path = fault_reports / "results.json"
        results = json.loads(results_path.read_text(encoding="utf-8")) if results_path.is_file() else {}
        target_case = None
        for c in results.get("Cases", []):
            if c.get("Id") == f["target_case"]:
                target_case = c
                break
        build_exit = meta.get("build_exit")
        test_exit = meta.get("test_exit")
        target_error = (target_case or {}).get("Error", "")
        caught = (
            proc.returncode == 3 and build_exit == 0 and test_exit == 3 and results.get("Result") == "FAIL"
            and target_case is not None and target_case.get("Passed") is False
            and f["expected_error"] in target_error
        )
        if not caught:
            all_ok = False
        rec = {
            "id": fid, "title": f["title"], "target_case": f["target_case"],
            "expected_error_contains": f["expected_error"], "build_exit": build_exit,
            "test_exit": test_exit, "run_py_exit": proc.returncode,
            "result": results.get("Result"), "target_case_passed": None if target_case is None else target_case.get("Passed"),
            "target_error": target_error, "detected": caught,
            "source_copy": str(target), "report_dir": str(fault_reports),
            "failed_cases": [c.get("Id") for c in results.get("Cases", []) if not c.get("Passed")],
        }
        summary["faults"].append(rec)
        print(("CAUGHT " if caught else "NOT_CAUGHT ") + fid + " build_exit=%s test_exit=%s target=%s" % (build_exit, test_exit, f["target_case"]), flush=True)
        if not caught:
            print("   expected in target error: " + f["expected_error"], flush=True)
            print("   actual target error: " + target_error, flush=True)
            print("   driver log tail: " + proc.stdout[-1200:], flush=True)

    clean_dir = reports / "clean-rerun"
    cmd = [
        sys.executable, "-X", "utf8", str(RUNNER), "--report-dir", str(clean_dir),
        "--run-id", run_id + "-clean-rerun", "--label", "clean-after-reverse",
    ]
    proc = subprocess.run(cmd, cwd=str(ROOT), capture_output=True, text=True, encoding="utf-8", errors="replace")
    (reports / "clean-rerun-driver.log").write_text(proc.stdout + ("\n[stderr]\n" + proc.stderr if proc.stderr else ""), encoding="utf-8")
    results_path = clean_dir / "results.json"
    clean_results = json.loads(results_path.read_text(encoding="utf-8")) if results_path.is_file() else {}
    clean_ok = proc.returncode == 0 and clean_results.get("Result") == "PASS" and clean_results.get("Failed") == 0
    summary["clean_rerun"] = {
        "exit": proc.returncode, "result": clean_results.get("Result"),
        "total": clean_results.get("Total"), "passed": clean_results.get("Passed"), "failed": clean_results.get("Failed"),
        "report_dir": str(clean_dir), "ok": clean_ok,
    }
    if not all(sha(p) == hashes[p] for p in originals): raise RuntimeError("正式源在验证期间变化")
    if not clean_ok:
        all_ok = False
    summary["all_detected"] = all(x["detected"] for x in summary["faults"])
    summary["result"] = "PASS" if all_ok else "FAIL"
    (reports / "summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=2), encoding="utf-8")
    lines = [
        "AD659-02 StatusOnsetCheck 反向故障验证",
        "run_id=" + run_id,
        "production=" + str(PROD),
        "production_sha256=" + summary["production_sha256"],
        "规则：每个故障在独立副本先编译成功(build_exit=0)，再运行；仅 test_exit=3 且指定用例/指定断言文本命中才算检出。",
        "",
    ]
    for rec in summary["faults"]:
        lines.append("%s %s | %s" % ("检出" if rec["detected"] else "未检出", rec["id"], rec["title"]))
        lines.append("  build_exit=%s test_exit=%s run_py_exit=%s result=%s target=%s target_passed=%s" % (
            rec["build_exit"], rec["test_exit"], rec["run_py_exit"], rec["result"], rec["target_case"], rec["target_case_passed"]))
        lines.append("  error=" + rec["target_error"])
        lines.append("  report=" + rec["report_dir"])
        lines.append("  copy=" + rec["source_copy"])
    lines += [
        "",
        "干净版复跑: exit=%s result=%s passed=%s/%s" % (
            summary["clean_rerun"].get("exit"), summary["clean_rerun"].get("result"),
            summary["clean_rerun"].get("passed"), summary["clean_rerun"].get("total")),
        "干净版报告目录=" + str(clean_dir),
        "REVERSE VALIDATION RESULT: " + summary["result"],
        "检出=%d/%d 编译成功=%d/%d 干净复跑=%s" % (
            sum(1 for x in summary["faults"] if x["detected"]), len(FAULTS),
            sum(1 for x in summary["faults"] if x["build_exit"] == 0), len(FAULTS), "PASS" if clean_ok else "FAIL"),
    ]
    (reports / "summary.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    tsv = ["fault\tbuild_exit\ttest_exit\ttarget_case\ttarget_passed\tdetected\ttarget_error"]
    for rec in summary["faults"]:
        tsv.append("\t".join(str(x).replace("\t", " ").replace("\n", " ") for x in [
            rec["id"], rec["build_exit"], rec["test_exit"], rec["target_case"],
            rec["target_case_passed"], rec["detected"], rec["target_error"]]))
    (reports / "summary.tsv").write_text("\n".join(tsv) + "\n", encoding="utf-8")
    print("\n".join(lines[-8:]))
    print("summary: " + str(reports / "summary.txt"))
    return 0 if all_ok else 4


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception as exc:  # noqa: BLE001
        print("反向验证工具失败: " + repr(exc), file=sys.stderr)
        sys.exit(4)
