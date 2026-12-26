"""SceneClockCheck 反向故障注入。

每个故障都在 **独立临时副本** 的正式源码里只注入一处，然后调用 check.py：
  - 退出码 4 = 构建/输入/工具失败 → 本脚本判为反向验证失败（不得算检出）；
  - 退出码 3 且报告命中指定的 `FAIL <场景>` 与 `ASSERT_FAIL - <断言>` → 算成功检出；
  - 退出码 0 / 找不到报告 / 命中别的场景 → 不通过。
全部故障跑完后，回到未改动正式源码重新跑一次，要求退出 0 且 0 条 ASSERT_FAIL。
"""
from pathlib import Path
import datetime
import json
import os
import shutil
import subprocess
import sys
import tempfile
import uuid

TOOL = Path(__file__).resolve().parent.parent
ROOT = TOOL.parents[1]
MOD = ROOT / "csharp" / "WkAccess"
POLL = "BM/SceneMonitor.Polling.cs"

# (id, 故障名, 文件, 原文, 注入后, 应命中的场景, 断言中的稳定子串)
FAULTS = [
    ("F01", "输入订阅组恢复旧 TickCount 取时",
     POLL,
     "long gateMs = MonotonicClock.Now;",
     "long gateMs = Environment.TickCount;",
     "A02", "day25 负数：输入订阅组 keyboard 应在首次心跳执行一次"),
    ("F02", "场景订阅组恢复旧 TickCount 取时",
     POLL,
     "long gateNowMs = MonotonicClock.Now;",
     "long gateNowMs = Environment.TickCount;",
     "A03", "day25 负数：场景订阅组 scene 应在首次心跳执行一次"),
    ("F03", "订阅成功后仍继续重试（Ok 不再停表）",
     POLL,
     "public void Ok() { _fails = 0; _nextMs = long.MaxValue / 2; }",
     "public void Ok() { _fails = 0; }",
     "C01", "成功后连续 10 拍四个输入组 keyboard 不得再调用 TryInit"),
    ("F04", "换图后输入组键盘闸不重置",
     POLL,
     "        _gateKeyboard.Reset();\n",
     "",
     "C03", "输入组 keyboard 换图后应重新核对一次"),
    ("F05", "换图后场景总事件集闸不重置",
     POLL,
     "        _gateMonitor.Reset();\n",
     "",
     "C04", "场景订阅组 scene 换图后应重新核对一次"),
    ("F06", "破坏失败退避（基准从 1000ms 改成 2000ms）",
     POLL,
     "const int BaseMs = 1000, MaxMs = 30000;",
     "const int BaseMs = 2000, MaxMs = 30000;",
     "B01", "输入组 1000ms 档：恰好到期应放行一次"),
    ("F07", "破坏最大等待时间（上限从 30000ms 改成 60000ms）",
     POLL,
     "const int BaseMs = 1000, MaxMs = 30000;",
     "const int BaseMs = 1000, MaxMs = 60000;",
     "B06", "输入组 30000ms 档：恰好到期应放行一次"),
    ("F08", "取消旧回调有效性判断（删 run != _fallbackRun 守卫）",
     POLL,
     "                    if (run != _fallbackRun) return;\n",
     "",
     "D03", "Stop/重启后旧队列里的回调不得再执行任何订阅"),
    ("F09", "启动新轮时遗忘重置订阅闸",
     POLL,
     "        ResetSubscribeGates();\n",
     "",
     "D06", "同实例重启 keyboard 应重新订阅一次"),
    ("F10", "重复启动时在检查旧轮之前就重置订阅闸",
     POLL,
     "        if (_fallbackRun != null) return;",
     "        ResetSubscribeGates();\n        if (_fallbackRun != null) return;",
     "D08", "重复启动不提前打断退避"),
]


def sha(path: Path) -> str:
    import hashlib
    return hashlib.sha256(path.read_bytes()).hexdigest()


def copy_sources(dst: Path):
    for p in MOD.rglob("*.cs"):
        rel = p.relative_to(MOD)
        if any(part in {"obj", "bin"} for part in rel.parts):
            continue
        target = dst / rel
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(p, target)


def run_check(mod_root: Path, report_root: Path, run_id: str, console_path: Path):
    cmd = [sys.executable, "-X", "utf8", str(TOOL / "check.py"),
           "--mod-root", str(mod_root), "--report-root", str(report_root), "--run-id", run_id]
    with open(console_path, "w", encoding="utf-8", errors="replace") as f:
        code = subprocess.call(cmd, cwd=str(ROOT), stdout=f, stderr=subprocess.STDOUT)
    return code


def scenario_block(report: str, scenario: str) -> str:
    lines = report.splitlines()
    start = None
    for i, line in enumerate(lines):
        if line.startswith("FAIL " + scenario + " "):
            start = i
            break
    if start is None:
        return ""
    out = []
    for line in lines[start:]:
        if line.startswith(("PASS ", "FAIL ", "SKIP ")) and len(out) > 0:
            break
        out.append(line)
    return "\n".join(out)


def main():
    stamp = datetime.datetime.now().strftime("%Y%m%d-%H%M%S") + "-" + uuid.uuid4().hex[:8]
    out_root = TOOL / "reports" / ("reverse-" + stamp)
    out_root.mkdir(parents=True, exist_ok=True)
    summary = []
    all_ok = True

    for fid, name, rel, old, new, scenario, assertion in FAULTS:
        work = Path(tempfile.mkdtemp(prefix="SceneClockReverse-" + fid + "-"))
        mirror = work / "modroot"
        copy_sources(mirror)
        target = mirror / rel
        text = target.read_text(encoding="utf-8")
        old_n = text.count(old)
        if old_n != 1:
            print(f"[{fid}] 注入口令不唯一（{old_n}）：{old!r}", file=sys.stderr)
            summary.append({"id": fid, "name": name, "ok": False, "error": f"注入点出现 {old_n} 次"})
            all_ok = False
            shutil.rmtree(work, ignore_errors=True)
            continue
        mutated = text.replace(old, new)
        target.write_text(mutated, encoding="utf-8")
        report_root = out_root / fid
        console = report_root / "console.log"
        console.parent.mkdir(parents=True, exist_ok=True)
        code = run_check(mirror, report_root, fid, console)
        report_path = report_root / "SceneClockCheck-报告.txt"
        report = report_path.read_text(encoding="utf-8") if report_path.is_file() else ""
        block = scenario_block(report, scenario)
        hit = code == 3 and ("ASSERT_FAIL - " + assertion) in block and "RESULT: FAIL" in report
        entry = {
            "id": fid, "name": name, "file": rel, "scenario": scenario,
            "mutation_old": old, "mutation_new": new,
            "exit_code": code, "build_ok": code in (0, 3),
            "report": str(report_path), "assertion": assertion,
            "hit": hit, "ok": hit,
        }
        if not hit:
            all_ok = False
        summary.append(entry)
        print(f"[{fid}] {name}: exit={code} scenario={scenario} hit={hit}")
        shutil.rmtree(work, ignore_errors=True)

    # 清除故障后：用未改动正式源码重新跑，必须 0 且全部通过。
    normal_root = out_root / "normal-after-faults"
    normal_root.mkdir(parents=True, exist_ok=True)
    code = run_check(MOD, normal_root, "NORMAL-AFTER-FAULTS", normal_root / "console.log")
    normal_report_path = normal_root / "SceneClockCheck-报告.txt"
    normal_report = normal_report_path.read_text(encoding="utf-8") if normal_report_path.is_file() else ""
    normal_ok = code == 0 and "RESULT: PASS" in normal_report and "ASSERT_FAIL" not in normal_report
    print(f"[NORMAL] exit={code} pass={normal_ok}")

    lines = [
        "SceneClockCheck 反向故障注入汇总",
        "生成时间：" + datetime.datetime.now().strftime("%Y-%m-%d %H:%M:%S"),
        "规则：每个故障独立临时副本、单处注入；退出码 3 且报告命中指定场景+断言才算检出（退出码 4 构建失败/未执行不算）。",
        "",
    ]
    for e in summary:
        if "error" in e:
            lines.append(f"[{e['id']}] 失败：{e['name']} / {e['error']}")
            continue
        lines.append(f"[{e['id']}] {e['name']}")
        lines.append(f"    文件={e['file']} 注入={e['mutation_old'].strip()!r} -> {e['mutation_new'].strip()!r}")
        lines.append(f"    编译成功（退出码 3 的前提，见报告）={e['build_ok']} 退出码={e['exit_code']}")
        lines.append(f"    命中场景={e['scenario']} 命中断言子串={e['assertion']!r} 命中={e['hit']}")
        lines.append(f"    报告={e['report']}")
    lines.append("")
    lines.append(f"[NORMAL] 清除故障后正常版本：退出码={code} 全部通过={normal_ok} 报告={normal_report_path}")
    lines.append("")
    lines.append("反向验证结果：" + ("全部通过" if all_ok and normal_ok else "失败"))
    (out_root / "反向验证汇总.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    (out_root / "reverse-summary.json").write_text(json.dumps(
        {"faults": summary, "normal_exit": code, "normal_ok": normal_ok, "all_ok": all_ok and normal_ok},
        ensure_ascii=False, indent=2), encoding="utf-8")
    print(out_root / "反向验证汇总.txt")
    return 0 if (all_ok and normal_ok) else (3 if not all_ok else 4)


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception as exc:  # noqa: BLE001
        print("SceneClockCheck 反向验证工具失败：" + repr(exc), file=sys.stderr)
        sys.exit(4)
