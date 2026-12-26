#!/usr/bin/env python3
"""QuickItemResultCheck 可复跑入口：隔离构建、记录源码/产物指纹并运行行为用例。

退出码：0 全通过；3 行为断言失败；4 构建、输入或工具失败。
"""
from __future__ import annotations

import argparse
import datetime as _dt
import hashlib
import json
import os
import secrets
import shutil
import subprocess
import sys
import time
from pathlib import Path

TOOL_DIR = Path(__file__).resolve().parent
PROJECT = TOOL_DIR / "QuickItemResultCheck.csproj"
DEFAULT_ROOT = TOOL_DIR.parent.parent
PROD_INPUTS = [
    "BM/UI/QuickItemResultReader.cs",
    "BM/UI/EquipLayout.cs",
    "BM/UI/QuickItemSelectAnnouncer.cs",
    "A11yMod/Features/Item/QuickItemResultPolicy.cs",
    "A11yMod/Patches/QuickItemResultPatch.cs",
]
TOOL_INPUTS = [
    "QuickItemResultCheck.csproj", "GlobalUsings.cs", "Stubs.cs", "Harness.cs",
    "Cases.Binding.cs", "Cases.Usage.cs", "Cases.Lifecycle.cs", "Program.cs",
    "run.py", "run.bat", "faults.py", "README.md",
]


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for block in iter(lambda: f.read(1024 * 1024), b""):
            h.update(block)
    return h.hexdigest()


def snapshot(mod_root: Path) -> dict:
    prod, tool = {}, {}
    for rel in PROD_INPUTS:
        p = mod_root / rel
        if not p.is_file():
            raise FileNotFoundError(f"缺少正式输入 {p}")
        prod[rel] = sha256(p)
    for name in TOOL_INPUTS:
        p = TOOL_DIR / name
        tool[name] = sha256(p)
    return {"production": prod, "tool": tool}


def _new_report(reports_dir: Path, label: str) -> Path:
    reports_dir.mkdir(parents=True, exist_ok=True)
    stamp = _dt.datetime.now().strftime("%Y%m%d-%H%M%S")
    for _ in range(20):
        name = f"{stamp}-{label}-{secrets.token_hex(4)}"
        candidate = reports_dir / name
        try:
            candidate.mkdir()
            return candidate
        except FileExistsError:
            continue
    raise RuntimeError("无法创建新报告目录")


def _write(path: Path, text: str) -> None:
    path.write_text(text, encoding="utf-8", newline="\n")


def run(mod_root: Path, reports_dir: Path, label: str, only: str | None) -> tuple[int, Path]:
    mod_root = mod_root.resolve()
    if not label or len(label)>64 or any(c not in "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_" for c in label):
        raise ValueError("非法报告标签")
    report = _new_report(reports_dir, label)
    before = snapshot(mod_root)
    build_dir = report / "build"
    build_log = report / "build.log"
    args = [
        "dotnet", "build", str(PROJECT), "-t:Rebuild", "-c", "Release",
        "-p:UseSharedCompilation=false", "-p:NuGetAudit=false",
        f"-p:ModRoot={mod_root}",
        f"-p:BaseOutputPath={build_dir / 'bin'}{os.sep}",
        f"-p:BaseIntermediateOutputPath={build_dir / 'obj'}{os.sep}",
    ]
    started = _dt.datetime.now().isoformat(timespec="seconds")
    t0 = time.monotonic()
    built = subprocess.run(args, cwd=str(TOOL_DIR), stdout=subprocess.PIPE,
                           stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace")
    _write(build_log, built.stdout or "")
    elapsed_build = round(time.monotonic() - t0, 3)
    try:
        after_build = snapshot(mod_root)
    except Exception as exc:
        _write(report / "summary.txt", f"构建后输入快照失败：{exc}\nexit=4\n")
        print(f"工具失败：{exc}；报告 {report}")
        return 4, report
    inputs_unchanged = (before == after_build)

    exe = build_dir / "bin" / "Release" / "net8.0" / "QuickItemResultCheck.exe"
    dll = build_dir / "bin" / "Release" / "net8.0" / "QuickItemResultCheck.dll"
    if built.returncode != 0 or not exe.is_file() or not dll.is_file() or not inputs_unchanged:
        reason = []
        if built.returncode != 0:
            reason.append(f"dotnet build exit={built.returncode}")
        if not exe.is_file():
            reason.append("找不到新构建的 exe")
        if not dll.is_file():
            reason.append("找不到新构建的 dll")
        if not inputs_unchanged:
            reason.append("构建前后正式/工具源码哈希发生变化")
        _write(report / "summary.txt", f"{started}\n构建失败：{'; '.join(reason)}\nexit=4\n")
        print(f"工具失败：{'; '.join(reason)}；报告 {report}")
        return 4, report

    artifact = {"dllSha256": sha256(dll), "dllBytes": dll.stat().st_size,
                "runtimeconfig": sha256(exe.with_suffix('.runtimeconfig.json')) if exe.with_suffix('.runtimeconfig.json').is_file() else None,
                "buildExit": built.returncode}
    if not inputs_unchanged:
        return 4, report

    run_args = [str(exe), "--json", str(report / "results.json")]
    if only:
        run_args += ["--only", only]
    t1 = time.monotonic()
    ran = subprocess.run(run_args, cwd=str(TOOL_DIR), stdout=subprocess.PIPE,
                         stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace")
    _write(report / "run.log", ran.stdout or "")
    elapsed_run = round(time.monotonic() - t1, 3)
    after_run = snapshot(mod_root)
    inputs_unchanged_after = (before == after_run)

    results = None
    results_path = report / "results.json"
    if results_path.is_file():
        try:
            results = json.loads(results_path.read_text(encoding="utf-8"))
        except Exception:
            results = None

    _write(report / "inputs.json", json.dumps({
        "modRoot": str(mod_root), "production": before["production"], "tool": before["tool"],
        "artifact": artifact, "unchangedAfterBuild": inputs_unchanged,
        "unchangedAfterRun": inputs_unchanged_after,
    }, ensure_ascii=False, indent=2) + "\n")

    total = passed = failed = None
    if isinstance(results, dict):
        total, passed, failed = results.get("total"), results.get("passed"), results.get("failed")

    normalized = 4
    if ran.returncode == 0 and isinstance(results, dict) and failed == 0 and passed == total and total and total > 0:
        normalized = 0
    elif ran.returncode == 3 and isinstance(results, dict) and failed and failed > 0:
        normalized = 3
    if not inputs_unchanged_after:
        normalized = 4

    lines = [
        "QuickItemResultCheck 离线行为检查",
        f"started={started}",
        f"report={report}",
        f"modRoot={mod_root}",
        f"buildExit={built.returncode} buildSeconds={elapsed_build}",
        f"inputsProduction={len(before['production'])} inputsTool={len(before['tool'])} unchangedAfterBuild={inputs_unchanged} unchangedAfterRun={inputs_unchanged_after}",
        f"dllSha256={artifact['dllSha256']}",
        f"runExit={ran.returncode} runSeconds={elapsed_run}",
        f"total={total} passed={passed} failed={failed}",
        f"normalizedExit={normalized}",
    ]
    if isinstance(results, dict):
        for r in results.get("results", []):
            lines.append(f"{r.get('status')} {r.get('id')} {r.get('title')}" +
                         (f" :: {r.get('message')}" if r.get("status") != "PASS" else ""))
    _write(report / "summary.txt", "\n".join(lines) + "\n")

    if (ran.stdout or "").strip():
        print(ran.stdout.rstrip())
    print(f"构建/源码指纹：{inputs_unchanged and inputs_unchanged_after}；DLL {artifact['dllSha256']}")
    print(f"报告：{report}")
    print(f"退出码：{normalized}（构建 {built.returncode}，用例 {ran.returncode}）")
    try:
        shutil.rmtree(build_dir)
    except OSError:
        pass
    return normalized, report


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(description="QuickItemResultCheck 可复跑入口")
    ap.add_argument("--mod-root", default=str(DEFAULT_ROOT / "csharp" / "WkAccess"),
                    help="正式源码根，默认本副本 csharp/WkAccess；故障副本可指向独立临时副本")
    ap.add_argument("--reports-dir", default=str(TOOL_DIR / "reports"))
    ap.add_argument("--label", default="run")
    ap.add_argument("--only", default=None, help="逗号分隔的用例 ID，仅调试/反向验证用")
    ns = ap.parse_args(argv)
    try:
        rc, _ = run(Path(ns.mod_root), Path(ns.reports_dir), ns.label, ns.only)
    except Exception as exc:
        print(f"工具异常：{type(exc).__name__}: {exc}", file=sys.stderr)
        return 4
    return rc


if __name__ == "__main__":
    raise SystemExit(main())
