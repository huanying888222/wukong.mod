#!/usr/bin/env python3
"""AD659-48/49 LockHealthCheck 隔离重编译与回放。退出码：0全过，3行为/来源失败，4工具失败。"""
from __future__ import annotations

import argparse
import datetime
import hashlib
import json
import re
import shutil
import subprocess
import sys
import uuid
from pathlib import Path

TOOL = Path(__file__).resolve().parent
ROOT = TOOL.parents[1]
EXPECTED_COUNT = 88
PROD = [
    "BM/Battle/NativeLockObserver.cs",
    "BM/Battle/LockedEnemyHealthSubscription.cs",
    "A11yMod/Features/Control/LockHealthPolicy.cs",
    "A11yMod/Patches/NativeLockInputPatch.cs",
    "BM/Battle/EnemyRadar.cs",
    "A11y/EnemyHealthAlerts.cs",
]
EXTRA = ["A11yMod/GameTargetLock.cs", "ModMain.cs"]


def sha(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def snapshot(mod_root: Path) -> dict[str, str]:
    files = [mod_root / rel for rel in PROD + EXTRA]
    for p in TOOL.iterdir():
        if p.is_file() and p.suffix in {".cs", ".csproj", ".py", ".bat", ".md"}:
            files.append(p)
    return {p.resolve().as_posix(): sha(p) for p in sorted(files) if p.is_file()}


def main(argv: list[str]) -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--mod-root", default=str(ROOT / "csharp" / "WkAccess"))
    ap.add_argument("--report-dir", default="")
    ap.add_argument("--run-id", default="")
    ap.add_argument("--label", default="clean")
    ap.add_argument("--keep-build", action="store_true")
    args = ap.parse_args(argv)
    mod_root = Path(args.mod_root).resolve()
    for rel in PROD + EXTRA:
        if not (mod_root / rel).is_file():
            print("LockHealthCheck 工具失败：缺少正式输入 " + str(mod_root / rel), file=sys.stderr)
            return 4
    run_id = args.run_id or (datetime.datetime.now().strftime("%Y%m%d-%H%M%S") + "-" + uuid.uuid4().hex[:8])
    if not all(re.fullmatch(r"[A-Za-z0-9_-]{1,96}", v) for v in (run_id, args.label)):
        print("运行标识或标签无效", file=sys.stderr)
        return 4
    report = (Path(args.report_dir).resolve() if args.report_dir else TOOL / "reports" / (run_id + "-" + args.label))
    if report.exists() and any(report.iterdir()):
        print("LockHealthCheck 工具失败：拒绝写入已有报告目录 " + str(report), file=sys.stderr)
        return 4
    report.mkdir(parents=True, exist_ok=True)
    build = TOOL / ".work" / (run_id + "-" + uuid.uuid4().hex[:8])
    if build.exists():
        print("LockHealthCheck 工具失败：临时目录已存在 " + str(build), file=sys.stderr)
        return 4
    build.mkdir(parents=True)
    meta: dict[str, object] = {
        "run_id": run_id,
        "label": args.label,
        "mod_root": str(mod_root),
        "report_dir": str(report),
        "build_dir": str(build),
        "production_source": [str(mod_root / rel) for rel in PROD],
    }
    try:
        before = snapshot(mod_root)
        (report / "inputs.sha256.json").write_text(json.dumps(before, ensure_ascii=False, indent=2), encoding="utf-8")
        for p in TOOL.iterdir():
            if p.is_file() and p.suffix in {".cs", ".csproj"}:
                shutil.copy2(p, build / p.name)
        cfg = build / "NuGet.Config"
        cfg.write_text("<configuration><packageSources><clear /></packageSources></configuration>", encoding="utf-8")
        cmd = [
            "dotnet", "build", str(build / "LockHealthCheck.csproj"), "-c", "Release", "--nologo", "-v:minimal",
            "-p:NuGetAudit=false", "-p:UseSharedCompilation=false", "-p:RestoreConfigFile=" + str(cfg),
            "-p:ModRoot=" + str(mod_root), "-p:OutputPath=" + str(build / "out") + "\\",
        ]
        build_log = report / "build.log"
        with build_log.open("w", encoding="utf-8", errors="replace") as f:
            bcode = subprocess.call(cmd, cwd=str(ROOT), stdout=f, stderr=subprocess.STDOUT)
        meta["build_exit"] = bcode
        dll = build / "out" / "LockHealthCheck.dll"
        if bcode != 0 or not dll.is_file():
            text = build_log.read_text(encoding="utf-8", errors="replace")
            print("LockHealthCheck 编译失败 exit=%s 日志=%s" % (bcode, build_log))
            print(text[-5000:])
            meta["result"] = "BUILD_FAILED"
            (report / "meta.json").write_text(json.dumps(meta, ensure_ascii=False, indent=2), encoding="utf-8")
            return 4
        if snapshot(mod_root) != before:
            print("LockHealthCheck 工具失败：构建期间输入变化")
            return 4
        cmd = ["dotnet", str(dll), "--report-dir", str(report), "--mod-root", str(mod_root)]
        run_log = report / "run.log"
        with run_log.open("w", encoding="utf-8", errors="replace") as f:
            rcode = subprocess.call(cmd, cwd=str(ROOT), stdout=f, stderr=subprocess.STDOUT)
        meta["test_exit"] = rcode
        if snapshot(mod_root) != before:
            print("LockHealthCheck 工具失败：运行期间输入变化，报告不可信")
            return 4
        results = report / "results.json"
        if not results.is_file():
            print("LockHealthCheck 工具失败：没有生成结果 " + str(results), file=sys.stderr)
            return 4
        data = json.loads(results.read_text(encoding="utf-8"))
        cases = data.get("Cases", [])
        passed = sum(c.get("Passed") is True for c in cases)
        ids = [c.get("Id") for c in cases]
        valid = (
            len(cases) == EXPECTED_COUNT
            and len(set(ids)) == len(ids)
            and data.get("Total") == EXPECTED_COUNT
            and data.get("Passed") == passed
            and data.get("Failed") == len(cases) - passed
            and data.get("SourceAuditPassed") is True
            and data.get("ProductionSha256") == {rel: sha(mod_root / rel) for rel in PROD}
            and all(("sha256=" + sha(mod_root / rel)) in "\n".join(data.get("SourceAudit", [])) for rel in PROD)
        )
        if not valid:
            print("LockHealthCheck 工具失败：用例数、来源哈希或计数不完整", file=sys.stderr)
            return 4
        if rcode == 0 and (data.get("Result") != "PASS" or passed != len(cases)):
            print("LockHealthCheck 工具失败：退出0但结果不是全过", file=sys.stderr)
            return 4
        if rcode == 3 and (data.get("Result") != "FAIL" or passed == len(cases)):
            print("LockHealthCheck 工具失败：退出3但没有行为失败", file=sys.stderr)
            return 4
        meta["result"] = data.get("Result")
        (report / "meta.json").write_text(json.dumps(meta, ensure_ascii=False, indent=2), encoding="utf-8")
        print("报告: " + str(report / "report.txt"))
        print("状态: %s  用例=%s 通过=%s 失败=%s" % (data.get("Result"), data.get("Total"), data.get("Passed"), data.get("Failed")))
        if rcode == 3:
            for c in cases:
                if not c.get("Passed"):
                    print("FAIL %s %s :: %s" % (c.get("Id"), c.get("Name"), c.get("Error")))
        print("退出码: " + str(rcode))
        return rcode if rcode in (0, 3) else 4
    finally:
        if not args.keep_build:
            shutil.rmtree(build, ignore_errors=True)


if __name__ == "__main__":
    try:
        sys.exit(main(sys.argv[1:]))
    except Exception as exc:  # noqa: BLE001
        print("LockHealthCheck 工具失败: " + repr(exc), file=sys.stderr)
        sys.exit(4)
