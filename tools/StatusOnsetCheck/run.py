#!/usr/bin/env python3
"""StatusOnsetCheck isolated build/run entry. Exit: 0 pass, 3 behavior fail, 4 tool failure."""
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
POLICY = Path("A11yMod/Features/Control/StatusOnsetPolicy.cs")
MOD_REL = Path("BM") / "Battle" / "StatusOnset.cs"


EXPECTED = {
    'F43-Abnormal_Poison',
    'F43-Abnormal_Burn',
    'F43-Abnormal_Freeze',
    'F43-Abnormal_Thunder',
    'F45-Voice',
    'F45-Gold',
    'F45-Lava',
    'B-Abnormal',
    'B-Special',
    'C-Abnormal',
    'C-Special',
    'I-Abnormal',
    'I-Special',
    'N-Special',
    'U-Unrelated',
    'M-Voice',
    'M-Gold',
    'M-Lava',
    'T-Variant',
    'NP-NonPlayer',
    'L-MapChange',
    'L-Seamless',
    'L-TeleportBaseline',
    'R-RepeatedInit',
    'P-Actor-1',
    'P-Actor-2',
    'P-Actor-3',
    'P-Actor-4',
    'P-PlayerRoot',
    'P-SceneRoot',
    'S-StopRestart',
    'S-StopWhileUnsubFails',
    'J-OldPawn',
    'J-Leaving',
    'J-Scene',
    'J-Bus',
    'J-Clear',
    'J-Remove',
    'J-Mention',
    'J-Source',
    'J-Invalid',
    'J-Log',
    'J-Delay',
    'J-DelayCancel',
    'J-LateData',
    'J-PendingPair',
    'J-PartialClear',
    'J-PartialDelay',
}


def sha(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest().upper()


def snapshot(mod_root: Path) -> dict[str, str]:
    files: list[Path] = [mod_root / MOD_REL, mod_root / POLICY]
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
    prod = mod_root / MOD_REL
    if not prod.is_file() or not (mod_root / POLICY).is_file():
        print("StatusOnsetCheck 工具失败：缺少正式逻辑 " + str(prod), file=sys.stderr)
        return 4
    run_id = args.run_id or (datetime.datetime.now().strftime("%Y%m%d-%H%M%S") + "-" + uuid.uuid4().hex[:8])
    if not all(re.fullmatch(r"[A-Za-z0-9_-]{1,96}", v) for v in (run_id,args.label)):
        print("运行标识或标签无效", file=sys.stderr)
        return 4
    report = (Path(args.report_dir).resolve() if args.report_dir
              else TOOL / "reports" / (run_id + "-" + args.label))
    if report.exists() and any(report.iterdir()):
        print("StatusOnsetCheck 工具失败：拒绝写入已有报告目录 " + str(report), file=sys.stderr)
        return 4
    report.mkdir(parents=True, exist_ok=True)
    build = TOOL / ".work" / (run_id + "-" + uuid.uuid4().hex[:8])
    if build.exists():
        print("StatusOnsetCheck 工具失败：临时目录已存在 " + str(build), file=sys.stderr)
        return 4
    build.mkdir(parents=True)
    meta: dict[str, object] = {
        "run_id": run_id, "label": args.label, "mod_root": str(mod_root),
        "report_dir": str(report), "build_dir": str(build),
        "production_source": str(prod),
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
            "dotnet", "build", str(build / "StatusOnsetCheck.csproj"), "-c", "Release",
            "--nologo", "-v:minimal", "-p:NuGetAudit=false", "-p:UseSharedCompilation=false",
            "-p:RestoreConfigFile=" + str(cfg), "-p:ModRoot=" + str(mod_root),
            "-p:OutputPath=" + str(build / "out") + "\\",
        ]
        build_log = report / "build.log"
        with build_log.open("w", encoding="utf-8", errors="replace") as f:
            bcode = subprocess.call(cmd, cwd=str(ROOT), stdout=f, stderr=subprocess.STDOUT)
        meta["build_exit"] = bcode
        dll = build / "out" / "StatusOnsetCheck.dll"
        if bcode != 0 or not dll.is_file():
            text = build_log.read_text(encoding="utf-8", errors="replace")
            print("StatusOnsetCheck 编译失败 exit=%s 日志=%s" % (bcode, build_log))
            print(text[-6000:])
            meta["result"] = "BUILD_FAILED"
            (report / "meta.json").write_text(json.dumps(meta, ensure_ascii=False, indent=2), encoding="utf-8")
            return 4
        if snapshot(mod_root) != before:
            print("StatusOnsetCheck 工具失败：构建期间输入变化")
            return 4
        cmd = [
            "dotnet", str(dll), "--report-dir", str(report), "--production-file", str(prod),
            "--label", args.label,
        ]
        run_log = report / "run.log"
        with run_log.open("w", encoding="utf-8", errors="replace") as f:
            rcode = subprocess.call(cmd, cwd=str(ROOT), stdout=f, stderr=subprocess.STDOUT)
        meta["test_exit"] = rcode
        if snapshot(mod_root) != before:
            print("StatusOnsetCheck 工具失败：运行期间输入变化，报告不可信")
            return 4
        results = report / "results.json"
        if not results.is_file():
            print("StatusOnsetCheck 工具失败：没有生成结果 " + str(results), file=sys.stderr)
            return 4
        data = json.loads(results.read_text(encoding="utf-8"))
        cases = data.get("Cases", [])
        passed = sum(c.get("Passed") is True for c in cases)
        if (len(cases) != len(EXPECTED) or {c.get("Id") for c in cases} != EXPECTED
                or data.get("Total") != len(EXPECTED) or data.get("Passed") != passed
                or data.get("Failed") != len(cases) - passed
                or data.get("ProductionSha256") != sha(prod)
                or not all("sha256=" + sha(p) in data.get("SourceAudit", []) for p in (prod,mod_root/POLICY))
                or (rcode == 0 and (passed != len(cases) or data.get("SourceAuditPassed") is not True))):
            print("用例、计数、来源或执行状态不完整，报告无效", file=sys.stderr)
            return 4
        if rcode == 0 and data.get("Result") != "PASS":
            print("StatusOnsetCheck 工具失败：退出 0 但结果不是 PASS")
            return 4
        if rcode == 3 and data.get("Result") != "FAIL":
            print("StatusOnsetCheck 工具失败：退出 3 但结果不是 FAIL")
            return 4
        meta["result"] = data.get("Result")
        (report / "meta.json").write_text(json.dumps(meta, ensure_ascii=False, indent=2), encoding="utf-8")
        print("报告: " + str(report / "report.txt"))
        print("状态: %s  用例=%s 通过=%s 失败=%s" % (data.get("Result"), data.get("Total"), data.get("Passed"), data.get("Failed")))
        if rcode == 3:
            for c in data.get("Cases", []):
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
        print("StatusOnsetCheck 工具失败: " + repr(exc), file=sys.stderr)
        sys.exit(4)
