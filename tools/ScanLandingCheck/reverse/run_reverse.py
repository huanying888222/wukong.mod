import difflib
import hashlib
import json
import shutil
import subprocess
import sys
import time
from pathlib import Path

REPO = Path(__file__).resolve().parents[3]
OUT = REPO / ".work" / "reverse"
SRC = REPO / "csharp" / "WkAccess"
TOOL = REPO / "tools" / "ScanLandingCheck" / "run.bat"
INJECT = Path(__file__).resolve().parent / "inject.py"
CASES = [
    ("V01", "T01", "未锁直传：刚浏览未锁定也能被键盘直传", "BM/Navigation/NavMenu.Teleport.cs"),
    ("V02", "T22", "改用浏览项：锁定后继续浏览，落点改跟最新浏览实体", "BM/Navigation/ScanTeleport.cs"),
    ("V03", "T36", "概览串入新算法：对象概览锁被盖主动扫描来源", "BM/Navigation/NavMenu.cs"),
    ("V04", "T43", "例外先做新落点检查：无地面时例外被新算法先拒", "BM/Navigation/ScanTeleport.cs"),
    ("V05", "T15", "漏掉怪物强锁：MOD强行锁定不保留扫描来源", "BM/Navigation/NavMenu.cs"),
    ("V06", "T16", "扩大例外：98号图怪物/交互物整类不再核对编号", "BM/Navigation/ScanTeleportIdentity.cs"),
    ("V07", "T31", "失败自动补传：首次未站稳后又向目标补搬一次", "BM/Navigation/TeleportHelper.Scan.cs"),
    ("V08", "T23", "旧确认作用到新目标：删掉同一把活锁的引用核对", "BM/Navigation/NavMenu.ScanTeleport.cs"),
]

if OUT.exists():
    # The resolved target is checked to be strictly inside this workspace before removal.
    resolved = OUT.resolve()
    expected = (REPO / ".work" / "reverse").resolve()
    if resolved != expected:
        raise SystemExit("refuse to clear unexpected reverse directory")
    shutil.rmtree(resolved)
OUT.mkdir(parents=True)

summary = []
for vid, case, error, changed in CASES:
    vdir = OUT / vid
    dest = vdir / "csharp" / "WkAccess"
    shutil.copytree(SRC, dest, ignore=shutil.ignore_patterns("bin", "obj"))
    injected = subprocess.run([sys.executable, str(INJECT), vid, str(dest)], capture_output=True, text=True, encoding="utf-8")
    if injected.returncode != 0:
        raise SystemExit(f"{vid} inject failed: {injected.stdout} {injected.stderr}")
    # Save the exact one-fault unified diff against the unmodified production file.
    original_rel = changed
    original = (REPO / "csharp" / "WkAccess" / original_rel).read_text(encoding="utf-8").splitlines(keepends=True)
    mutated = (dest / original_rel).read_text(encoding="utf-8").splitlines(keepends=True)
    diff = "".join(difflib.unified_diff(original, mutated, fromfile="a/csharp/WkAccess/" + original_rel, tofile="b/csharp/WkAccess/" + original_rel))
    (vdir / "fault.patch").write_text(diff, encoding="utf-8")
    report_root = vdir / "reports"
    build_root = vdir / "build"
    cmd = [str(TOOL), "-Wired", "-ModRoot", str(dest), "-BuildRoot", str(build_root), "--case", case, "--report-root", str(report_root)]
    started = time.time()
    proc = subprocess.run(["cmd", "/c"] + cmd, cwd=str(REPO), capture_output=True)
    elapsed = time.time() - started
    (vdir / "run.log").write_bytes(proc.stdout + proc.stderr)
    dll = build_root / "bin" / "Release" / "net8.0" / "ScanLandingCheck.dll"
    build_log = (build_root / "build.log")
    build_ok = dll.is_file() and build_log.is_file()
    reports = sorted(report_root.glob("run-*/report.json"), key=lambda p: p.stat().st_mtime) if report_root.exists() else []
    status = "NO_REPORT"
    failures = []
    report_exit = None
    total_checks = 0
    report_path = None
    if reports:
        report_path = reports[-1]
        data = json.loads(report_path.read_text(encoding="utf-8"))
        report_exit = data.get("exitCode")
        cs = data.get("cases", [])
        if len(cs) == 1:
            status = cs[0].get("status", "UNKNOWN")
            failures = cs[0].get("failures", [])
            total_checks = cs[0].get("checks", 0)
    caught = build_ok and proc.returncode == 3 and report_exit == 3 and status == "FAIL" and len(failures) > 0
    entry = {
        "variant": vid, "error": error, "targetCase": case, "changedFile": "csharp/WkAccess/" + changed,
        "mutationApplied": True, "buildSucceeded": build_ok, "buildLog": str(build_log),
        "freshDllSha256": hashlib.sha256(dll.read_bytes()).hexdigest() if dll.is_file() else None,
        "runExitCode": proc.returncode, "reportExitCode": report_exit, "targetStatus": status,
        "checks": total_checks, "failures": failures, "caught": caught,
        "report": str(report_path) if report_path else None, "elapsedSeconds": round(elapsed, 2),
    }
    summary.append(entry)
    print(f"{vid} {case} build={build_ok} exit={proc.returncode} status={status} caught={caught}")
    for f in failures:
        print("   -", f)

result = {"allCaught": all(x["caught"] for x in summary) and len(summary) == len(CASES), "count": len(summary),
          "caught": sum(1 for x in summary if x["caught"]), "variants": summary}
(OUT / "reverse-summary.json").write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
print(f"SUMMARY caught={result['caught']}/{result['count']} allCaught={result['allCaught']}")
sys.exit(0 if result["allCaught"] else 3)
