#!/usr/bin/env python3
"""One-fault-at-a-time reverse validation for MarkerDirectionCheck.

Each fault is applied only to an isolated copy under .work/faults. A successful
build (exit 0), exit 3 from the selected behavioral case, and the expected failed
assertion token are all required. The live production files are never edited.
"""
import argparse
import difflib
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import uuid

TOOL = Path(__file__).resolve().parent
REPO = TOOL.parent.parent
MOD_REL = Path("csharp") / "WkAccess"

FAULTS = [
    {
        "id": "F01", "title": "扫描左右颠倒",
        "file": "A11y/SpatialBeep.cs", "case": "Scan-Enemy", "token": "SCAN_MATCH",
        "old": "return PlayCore(tone, azimuthDeg, distMeters, 0.15, vol / 100.0);",
        "new": "return PlayCore(tone, -azimuthDeg, distMeters, 0.15, vol / 100.0);",
    },
    {
        "id": "F02", "title": "左耳错取右耳系数",
        "file": "A11y/SpatialBeep.cs", "case": "A02", "token": "DIRECTION_MATCH",
        "old": "_firL.SetCoeffs(_hrirs[_azIdx][0]);",
        "new": "_firL.SetCoeffs(_hrirs[_azIdx][1]);",
    },
    {
        "id": "F03", "title": "负角错取绝对值",
        "file": "A11y/SpatialBeep.cs", "case": "A03", "token": "DIRECTION_MATCH",
        "old": "Math.Round(azimuthDeg / 5.0)",
        "new": "Math.Round(Math.Abs(azimuthDeg) / 5.0)",
    },
    {
        "id": "F04", "title": "扫描不随转向更新",
        "file": "A11y/SpatialBeep.cs", "case": "Scan-Interact", "token": "SCAN_TURN",
        "old": "_provider?.SetTarget(azimuthDeg, distMeters);",
        "new": "_provider?.SetTarget(0, distMeters);",
    },
    {
        "id": "F05", "title": "播放中更新丢掉音量",
        "file": "A11y/SpatialBeep.cs", "case": "A12", "token": "UPDATE_GAIN",
        "old": "MarkerGainFloor, _markerVolume / 100.0, MarkerGainNear);",
        "new": "MarkerGainFloor, 1.0, MarkerGainNear);",
    },
    {
        "id": "F06", "title": "更改路标距离节拍",
        "file": "BM/Navigation/WaypointSonar.cs", "case": "P01", "token": "TIMING_NEAR_MATCH",
        "old": "const double NearMs = 100.0, FactorPer3m = 1.06, MetersPerStep = 3.0;",
        "new": "const double NearMs = 140.0, FactorPer3m = 1.06, MetersPerStep = 3.0;",
    },
    {
        "id": "F07", "title": "切换目标时保留上一声",
        "file": "A11y/SpatialBeep.cs", "case": "A16", "token": "SWITCH_NO_RESIDUAL",
        "old": "ResidentAudio.Submit(AudioLane.TargetSonar, voice)",
        "new": "ResidentAudio.Submit(AudioLane.TargetSonar, _markerProvider ?? voice)",
    },
    {
        "id": "F08", "title": "方向更新被忽略",
        "file": "A11y/SpatialBeep.cs", "case": "A08", "token": "TURN_MATCH",
        "old": "_markerProvider?.SetTarget(azimuthDeg, distMeters,",
        "new": "_markerProvider?.SetTarget(90, distMeters,",
    },
    {
        "id": "F09", "title": "截短单发尾部",
        "file": "A11y/SpatialBeep.cs", "case": "A04", "token": "TAIL_COMPLETE",
        "old": "_sampleIdx >= _ping.Length + 512",
        "new": "_sampleIdx >= _ping.Length + 256",
    },
    {
        "id": "F10", "title": "重新初始化时遗漏旧路标清理",
        "file": "A11y/SpatialBeep.cs", "case": "A24", "token": "RELOAD_ACTIVE",
        "old": "_markerReady = false;\n            StopMarkerLocked();",
        "new": "_markerReady = false;",
    },
    {
        "id": "F11", "title": "主动停止时遗漏路标轨清理",
        "file": "A11y/SpatialBeep.cs", "case": "A25", "token": "STOP_ACTIVE",
        "old": "ResidentAudio.Clear(AudioLane.TargetSonar);",
        "new": "// fault: leave TargetSonar active",
    },
]


def sha(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def main(argv=None) -> int:
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
        sys.stderr.reconfigure(encoding="utf-8", errors="replace")
    ap = argparse.ArgumentParser()
    ap.add_argument("--mod-root", default=str(REPO / MOD_REL))
    ap.add_argument("--out", default=str(TOOL / "reports" / ("faults-" + uuid.uuid4().hex[:8])))
    ap.add_argument("--final-out", default="")
    args = ap.parse_args(argv)
    mod_root = Path(args.mod_root).resolve()
    out = Path(args.out).resolve()
    out.mkdir(parents=True, exist_ok=True)
    final_out = Path(args.final_out).resolve() if args.final_out else out / "clean-final"
    faults_root = TOOL / ".work" / "faults" / uuid.uuid4().hex
    summary = {"started": True, "faults": [], "detected": 0, "total": len(FAULTS), "allDetected": False}
    all_ok = True
    try:
        for spec in FAULTS:
            rid = spec["id"]
            report = out / rid
            report.mkdir(parents=True, exist_ok=True)
            mirror = faults_root / rid / MOD_REL
            source_path = mod_root / spec["file"]
            target = mirror / spec["file"]
            target.parent.mkdir(parents=True, exist_ok=True)
            # 每次只复制该故障所需的生产源；所有替换只发生在 .work 临时镜像。
            original_bytes = source_path.read_bytes()
            has_bom = original_bytes.startswith(b"\xef\xbb\xbf")
            original = original_bytes.decode("utf-8-sig")
            newline = "\r\n" if "\r\n" in original else "\n"
            old = spec["old"].replace("\n", newline)
            new = spec["new"].replace("\n", newline)
            count = original.count(old)
            if count != 1:
                raise RuntimeError(f"{rid}: mutation anchor count={count}, expected 1 in {spec['file']}")
            mutated = original.replace(old, new, 1)
            encoded = (b"\xef\xbb\xbf" if has_bom else b"") + mutated.encode("utf-8")
            target.write_bytes(encoded)
            # 临时镜像补全生产依赖。
            for rel in ("A11y/SoundCueState.cs", "A11y/ResidentAudio.cs", "A11y/SpatialBeep.cs", "BM/Navigation/WaypointSonar.cs"):
                dest = mirror / rel
                if dest.exists():
                    continue
                dest.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(mod_root / rel, dest)
            mutation = {
                "id": rid, "title": spec["title"], "file": spec["file"], "targetCase": spec["case"],
                "expectedFailedToken": spec["token"], "replacements": 1,
                "sourceSha256": sha(original_bytes), "mutatedSha256": sha(encoded),
                "old": spec["old"], "new": spec["new"],
            }
            (report / "mutation.json").write_text(json.dumps(mutation, ensure_ascii=False, indent=2), encoding="utf-8")
            diff = "".join(difflib.unified_diff(
                original.splitlines(keepends=True), mutated.splitlines(keepends=True),
                fromfile=f"clean/{spec['file']}", tofile=f"fault/{spec['file']}"))
            (report / "mutation.diff").write_text(diff, encoding="utf-8")

            cmd = [
                sys.executable, "-X", "utf8", str(TOOL / "run.py"),
                "--mod-root", str(mirror), "--repo-root", str(REPO),
                "--out", str(report), "--case", spec["case"],
            ]
            ran = subprocess.run(cmd, cwd=str(REPO), stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=300)
            console = ran.stdout.decode("utf-8", errors="replace")
            (report / "fault-runner.log").write_text(console, encoding="utf-8")
            build_exit = int((report / "build.exit").read_text().strip()) if (report / "build.exit").is_file() else None
            results = None
            if (report / "results.json").is_file():
                results = json.loads((report / "results.json").read_text(encoding="utf-8"))
            detail = ""
            target_ok = False
            if results and isinstance(results.get("results"), list) and len(results["results"]) == 1:
                row = results["results"][0]
                row_id = row.get("id", row.get("Id"))
                row_passed = row.get("passed", row.get("Passed"))
                target_ok = row_id == spec["case"] and row_passed is False
                detail = row.get("detail", row.get("Detail", ""))
            detected = ran.returncode == 3 and build_exit == 0 and target_ok and spec["token"] in detail
            detection = {
                "id": rid, "title": spec["title"], "targetCase": spec["case"],
                "expectedFailedToken": spec["token"], "buildExit": build_exit,
                "runExit": ran.returncode, "targetCaseFailed": target_ok,
                "tokenObserved": spec["token"] in detail, "observedDetail": detail,
                "detected": detected,
            }
            (report / "detection.json").write_text(json.dumps(detection, ensure_ascii=False, indent=2), encoding="utf-8")
            summary["faults"].append(detection)
            if detected:
                summary["detected"] += 1
                print(f"检出 {rid} {spec['title']}：编译exit {build_exit}，{spec['case']} exit {ran.returncode}，失败断言 {spec['token']}")
            else:
                all_ok = False
                print(f"未检出 {rid} {spec['title']}：build={build_exit} run={ran.returncode} token={spec['token'] in detail} detail={detail}")

        summary["allDetected"] = all_ok
        # 所有故障只改了临时镜像；这里重新从真实原件全量构建并运行。
        clean_cmd = [sys.executable, "-X", "utf8", str(TOOL / "run.py"), "--mod-root", str(mod_root),
                     "--repo-root", str(REPO), "--out", str(final_out)]
        clean = subprocess.run(clean_cmd, cwd=str(REPO), stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=600)
        clean_console = clean.stdout.decode("utf-8", errors="replace")
        (out / "clean-final-runner.log").write_text(clean_console, encoding="utf-8")
        clean_results = None
        if (final_out / "results.json").is_file():
            clean_results = json.loads((final_out / "results.json").read_text(encoding="utf-8"))
        summary["cleanFinal"] = {
            "out": str(final_out), "exit": clean.returncode,
            "total": clean_results.get("total") if clean_results else None,
            "passed": clean_results.get("passed") if clean_results else None,
            "failed": clean_results.get("failed") if clean_results else None,
        }
        clean_ok = (clean.returncode == 0 and clean_results is not None and clean_results.get("total", 0) > 0
                    and clean_results.get("failed") == 0)
        summary["cleanFinal"]["ok"] = clean_ok
        (out / "faults-summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=2), encoding="utf-8")
        print(f"反向故障 {summary['detected']}/{summary['total']} 检出；干净件重建全量 exit {clean.returncode}，"
              f"{summary['cleanFinal'].get('passed')}/{summary['cleanFinal'].get('total')} 通过")
        return 0 if all_ok and clean_ok else 3
    except Exception as ex:
        summary["error"] = f"{type(ex).__name__}: {ex}"
        (out / "faults-summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=2), encoding="utf-8")
        print("故障验证工具错误：" + summary["error"], file=sys.stderr)
        return 4
    finally:
        shutil.rmtree(faults_root, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main())
