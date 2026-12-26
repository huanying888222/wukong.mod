#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""第40项逐项反向故障：每个错误单独复制接线镜像，实际重编译，跑同一套全量断言并核对失败 token。"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import time

TOOL = Path(__file__).resolve().parent
ROOT = TOOL.parents[1]


def sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


FAULTS = [
    {
        "id": "F01", "error": "缺配置自动开", "file": "csharp/WkAccess/BM/UI/NarrationFeedback.cs",
        "expectedCase": "A01", "expectedToken": "DEFAULT_ACTUAL_OFF",
        "old": '                _running = true;\n                if (_selected)\n                {\n                    _armed = ArmMarkerLocked(createIfMissing: false);\n                    if (!_armed) _selected = false;\n                }',
        "new": '                _running = true;\n                if (!_selected) _selected = true; // FAULT F01: 缺配置也自动选择并开户\n                if (_selected)\n                {\n                    _armed = ArmMarkerLocked(createIfMissing: true);\n                    if (!_armed) _selected = false;\n                }',
    },
    {
        "id": "F02", "error": "导出偷开", "file": "csharp/WkAccess/A11yMod/NarrationFeedbackSettings.cs",
        "expectedCase": "C03", "expectedToken": "F3_EXPORT_KEEPS_RECORDING_OFF",
        "old": '            RunAction = NarrationFeedback.ExportFromUserAction,',
        "new": '            RunAction = () => { NarrationFeedback.TryEnableByPlayer(); NarrationFeedback.ExportFromUserAction(); }, // FAULT F02: 导出前偷开记录',
    },
    {
        "id": "F03", "error": "关后继续写", "file": "csharp/WkAccess/BM/UI/NarrationFeedback.cs",
        "expectedCase": "A06", "expectedToken": "OFF_IMMEDIATELY_INACTIVE",
        "old": '    private static void PauseLocked()\n    {\n        _selected = false;\n        NotifyGateLocked();\n    }',
        "new": '    private static void PauseLocked()\n    {\n        // FAULT F03: 关闭不清选择位、不退订；下一次发布继续写原会话\n        NotifyGateLocked();\n    }',
    },
    {
        "id": "F04", "error": "夹带普通日志", "file": "csharp/WkAccess/BM/UI/NarrationFeedbackArchive.cs",
        "expectedCase": "P01", "expectedToken": "INVALID_RECORD_ACCEPTED",
        "old": '        try\n        {\n            var m = Record.Match(line);',
        "new": '        if (line != null) return true; // FAULT F04: Writer 入口不再按白名单筛选普通文本\n        try\n        {\n            var m = Record.Match(line);',
    },
    {
        "id": "F05", "error": "非授权路径入包", "file": "csharp/WkAccess/BM/UI/NarrationFeedbackArchive.cs",
        "expectedCase": "C05", "expectedToken": "ARCHIVE_WHITELIST_ONLY_VALID_SCENES",
        "old": '                .Where(f => Session.IsMatch(f.Name)).Take(MaxSessions + 1)',
        "new": '                .Take(MaxSessions + 1) // FAULT F05: 枚举到 chapters-*.log 就收，绕过会话文件名白名单',
    },
    {
        "id": "F06", "error": "改键后旧 F8 仍触发", "file": "csharp/WkAccess/A11yMod/KeyBindings.cs",
        "expectedCase": "E02", "expectedToken": "OLD_F8_UNBOUND",
        "old": '        KeyTable.Add("kb.menu.descriptionExport", "导出口述测试记录", EKeys.F8, NarrationFeedback.ExportFromUserAction);',
        "new": '        KeyTable.Add("kb.menu.descriptionExport", "导出口述测试记录", EKeys.F8, NarrationFeedback.ExportFromUserAction);\n        KeyTable.Add("kb.menu.descriptionExport.legacy", "旧版固定导出（故障）", EKeys.F8, NarrationFeedback.ExportFromUserAction, playerEditable: false); // FAULT F06: 旧 F8 固定别名残留',
    },
    {
        "id": "F07", "error": "旧回调在新会话报成功", "file": "csharp/WkAccess/BM/UI/NarrationFeedback.cs",
        "expectedCase": "C15", "expectedToken": "STALE_UI_COMPLETION_REPORTED",
        "old": '    private static bool IsCurrent(int generation)\n    {\n        lock (Sync) return _running && _generation == generation;\n    }',
        "new": '    private static bool IsCurrent(int generation)\n    {\n        return true; // FAULT F07: 不再核对轮次，旧导出完成回调可在新会话报成功\n    }',
    },
]


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--mirror", default=str(ROOT / ".nfwork" / "wiring-mirror"))
    ap.add_argument("--out", default=str(ROOT / ".nfwork" / "faults-last"))
    ns = ap.parse_args()
    mirror = Path(ns.mirror).resolve()
    out = Path(ns.out).resolve()
    if not (mirror / "csharp" / "WkAccess" / "WkAccess.csproj").exists():
        print("找不到干净接线镜像：" + str(mirror), file=sys.stderr)
        return 4
    if out.exists():
        shutil.rmtree(out)
    out.mkdir(parents=True)
    env = dict(os.environ)
    env.update({"PYTHONUTF8": "1", "DOTNET_CLI_TELEMETRY_OPTOUT": "1", "DOTNET_NOLOGO": "1", "NuGetAudit": "false", "NUGET_AUDIT": "false"})
    summaries = []
    all_ok = True
    for f in FAULTS:
        fault_dir = out / f["id"]
        repo = fault_dir / "repo"
        fault_dir.mkdir(parents=True)
        shutil.copytree(mirror / "csharp", repo / "csharp", ignore=shutil.ignore_patterns("bin", "obj"))
        target = repo / f["file"]
        before_sha = sha(target)
        text = target.read_text(encoding="utf-8-sig")
        count = text.count(f["old"])
        if count != 1:
            print(f["id"] + " 定位失败：old 出现 " + str(count) + " 次", file=sys.stderr)
            return 4
        mutated = text.replace(f["old"], f["new"], 1)
        with target.open("w", encoding="utf-8", newline="") as stream:
            stream.write(mutated)
        after_sha = sha(target)
        (fault_dir / "mutation.json").write_text(json.dumps({
            "id": f["id"], "error": f["error"], "file": f["file"], "old": f["old"], "new": f["new"],
            "sha256Before": before_sha, "sha256After": after_sha,
            "note": "只在本反向故障临时副本改这一处；主副本与干净镜像不改",
        }, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        # 保存单文件统一 diff 证据（不依赖 git）。
        import difflib
        diff = "".join(difflib.unified_diff(text.splitlines(True), mutated.splitlines(True), fromfile="a/" + f["file"], tofile="b/" + f["file"], n=3))
        (fault_dir / "mutation.diff").write_text(diff, encoding="utf-8")

        absent = repo / "no-game"
        cmd = [
            "dotnet", "build", str(repo / "csharp" / "WkAccess" / "WkAccess.csproj"), "-t:Rebuild", "-c", "Debug",
            "-p:Stable=false", "-p:GameFolder=" + str(absent), "-p:B1_DIRECTORY=" + str(absent),
            "-p:SyncData=false", "-p:NuGetAudit=false", "-p:UseSharedCompilation=false",
        ]
        t0 = time.time()
        with (fault_dir / "build.log").open("w", encoding="utf-8", newline="\n") as log:
            b = subprocess.run(cmd, cwd=str(repo), env=env, stdout=log, stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace")
        build_ok = b.returncode == 0 and not absent.exists()
        run_out = fault_dir / "run"
        with (fault_dir / "fault-runner.log").open("w", encoding="utf-8", newline="\n") as log:
            r = subprocess.run([sys.executable, str(TOOL / "run.py"), "--source-root", str(repo / "csharp" / "WkAccess"),
                                "--out", str(run_out), "--work", str(fault_dir / "harness-work")],
                               cwd=str(TOOL), env=env, stdout=log, stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace", timeout=180)
        failures, passed, total = [], 0, 0
        token_hit = case_hit = False
        if (run_out / "results.json").exists():
            doc = json.loads((run_out / "results.json").read_text(encoding="utf-8"))
            total = doc.get("total", 0)
            passed = doc.get("passed", 0)
            failures = [{"case": c["id"], "token": c.get("failureToken", ""), "message": c.get("message", "")}
                        for c in doc.get("cases", []) if c.get("status") != "pass"]
            token_hit = any(x["token"] == f["expectedToken"] for x in failures)
            case_hit = any(x["case"] == f["expectedCase"] and x["token"] == f["expectedToken"] for x in failures)
        detected = build_ok and r.returncode == 3 and token_hit and case_hit
        det = {
            "id": f["id"], "error": f["error"], "expectedCase": f["expectedCase"], "expectedToken": f["expectedToken"],
            "buildExit": b.returncode, "buildSucceeded": build_ok, "buildNoGameExists": absent.exists(), "buildSeconds": round(time.time() - t0, 2),
            "harnessExit": r.returncode, "total": total, "passed": passed, "failed": len(failures),
            "expectedTokenHit": token_hit, "expectedCaseAndTokenHit": case_hit, "detected": detected, "failures": failures,
        }
        (fault_dir / "detection.json").write_text(json.dumps(det, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        summaries.append(det)
        all_ok &= detected
        print(f"{f['id']} {f['error']}: fullbuild={b.returncode} harness={r.returncode} passed={passed}/{total} failed={len(failures)} expected={f['expectedCase']}/{f['expectedToken']} detected={detected}", flush=True)
        if not detected:
            print("  failures=" + json.dumps(failures, ensure_ascii=False), flush=True)
    summary = {"tool": "NarrationFeedbackCheck faults", "allDetected": all_ok, "count": len(summaries), "detected": sum(1 for x in summaries if x["detected"]), "items": summaries,
               "rule": "每个故障先完整镜像 Debug 重编译 exit 0 且 no-game 不存在，再同一全量回放 exit 3 并命中指定 case+token；恢复后另行干净全量。"}
    (out / "summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    lines = [f"{x['id']} {x['error']}: build={x['buildExit']} harness={x['harnessExit']} {x['passed']}/{x['total']} failures={x['failed']} expected={x['expectedCase']}:{x['expectedToken']} detected={x['detected']}" for x in summaries]
    lines.append("DETECTED=" + str(summary["detected"]) + "/" + str(summary["count"]) + " EXIT=" + ("0" if all_ok else "3"))
    (out / "summary.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    print(lines[-1])
    return 0 if all_ok else 3


if __name__ == "__main__":
    sys.exit(main())
