#!/usr/bin/env python3
"""QuickSlotUseCheck 一键离线回放：隔离构建、源指纹、行为结果、退出码。

退出码：0=全套通过；3=行为断言失败；4=构建/输入/参数/工具错误。
--mod-root 指向未接线主源时自动构建组件版（63例）；指向带镜像临时适配器的
完整接线源时自动加 MIRROR_ADAPTER，运行同一路径实际键盘→原生使用→读屏（72例）。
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
PROJECT = TOOL_DIR / "QuickSlotUseCheck.csproj"
DEFAULT_ROOT = TOOL_DIR.parent.parent / "csharp" / "WkAccess"
PROD_INPUTS = [
    "A11yMod/QuickSlotAction.cs",
    "A11yMod/Patches/QuickSlotUsePatch.cs",
    "BM/UI/QuickItemResultReader.cs",
    "BM/UI/EquipLayout.cs",
    "A11yMod/Features/Item/QuickItemResultPolicy.cs",
    "A11yMod/Patches/QuickItemResultPatch.cs",
]
MIRROR_INPUTS = [
    "A11yMod/TestAdapters/QuickSlotMirrorAdapter.cs",
    "A11yMod/KeyTable.cs",
    "A11yMod/KeyboardPoller.cs",
]
TOOL_INPUTS = [
    "QuickSlotUseCheck.csproj", "GlobalUsings.cs", "Stubs.cs", "SlotStubs.cs", "MirrorStubs.cs",
    "Harness.cs", "Harness.Mirror.cs", "Cases.Core.cs", "Cases.Control.cs", "Cases.Lifecycle.cs",
    "Cases.Mirror.cs", "Program.cs", "run.py", "run.bat", "faults.py", "README.md",
]


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for block in iter(lambda: f.read(1024 * 1024), b""):
            h.update(block)
    return h.hexdigest()


def is_mirror(mod_root: Path) -> bool:
    return (mod_root / MIRROR_INPUTS[0]).is_file()


def snapshot(mod_root: Path, tool_dir: Path = TOOL_DIR) -> dict:
    prod, tool = {}, {}
    inputs = PROD_INPUTS + (MIRROR_INPUTS if is_mirror(mod_root) else [])
    for rel in inputs:
        p = mod_root / rel
        if not p.is_file():
            raise FileNotFoundError(f"缺少正式输入 {p}")
        prod[rel] = sha256(p)
    for name in TOOL_INPUTS:
        p = tool_dir / name
        if p.is_file():
            tool[name] = sha256(p)
    return {"production": prod, "tool": tool}


def _new_report(reports_dir: Path, label: str) -> Path:
    reports_dir.mkdir(parents=True, exist_ok=True)
    stamp = _dt.datetime.now().strftime("%Y%m%d-%H%M%S")
    for _ in range(20):
        candidate = reports_dir / f"{stamp}-{label}-{secrets.token_hex(4)}"
        try:
            candidate.mkdir()
            return candidate
        except FileExistsError:
            continue
    raise RuntimeError("无法创建新报告目录")


def _write(path: Path, text: str) -> None:
    path.write_text(text, encoding="utf-8", newline="\n")


def run(mod_root: Path, reports_dir: Path, label: str, only: str | None,
        tool_dir: Path = TOOL_DIR) -> tuple[int, Path]:
    mod_root = mod_root.resolve()
    tool_dir = tool_dir.resolve()
    if not label or len(label) > 64 or any(
            c not in "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_" for c in label):
        raise ValueError("非法报告标签")
    report = _new_report(reports_dir, label)
    before = snapshot(mod_root, tool_dir)
    mirror = is_mirror(mod_root)
    build_dir = report / "build"
    build_log = report / "build.log"
    project = tool_dir / PROJECT.name
    args = [
        "dotnet", "build", str(project), "-t:Rebuild", "-c", "Release",
        "-p:UseSharedCompilation=false", "-p:NuGetAudit=false",
        f"-p:ModRoot={mod_root}",
        f"-p:BaseOutputPath={build_dir / 'bin'}{os.sep}",
        f"-p:BaseIntermediateOutputPath={build_dir / 'obj'}{os.sep}",
    ]
    if mirror:
        args.append("-p:MirrorAdapter=true")
    started = _dt.datetime.now().isoformat(timespec="seconds")
    t0 = time.monotonic()
    built = subprocess.run(args, cwd=str(tool_dir), stdout=subprocess.PIPE,
                           stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace")
    _write(build_log, built.stdout or "")
    elapsed_build = round(time.monotonic() - t0, 3)
    after_build = snapshot(mod_root, tool_dir)
    inputs_unchanged = before == after_build
    bin_dir = build_dir / "bin" / "Release" / "net8.0"
    exe = bin_dir / "QuickSlotUseCheck.exe"
    dll = bin_dir / "QuickSlotUseCheck.dll"
    if built.returncode != 0 or not exe.is_file() or not dll.is_file() or not inputs_unchanged:
        reason = []
        if built.returncode != 0:
            reason.append(f"dotnet build exit={built.returncode}")
        if not exe.is_file():
            reason.append("找不到新构建 exe")
        if not dll.is_file():
            reason.append("找不到新构建 dll")
        if not inputs_unchanged:
            reason.append("构建前后正式/工具源码哈希变化")
        _write(report / "summary.txt", f"{started}\n构建失败：{'；'.join(reason)}\nexit=4\n")
        print(f"工具失败：{'；'.join(reason)}；报告 {report}")
        return 4, report

    artifact = {"dllSha256": sha256(dll), "dllBytes": dll.stat().st_size,
                "buildExit": built.returncode}
    run_args = [str(exe), "--json", str(report / "results.json")]
    if only:
        run_args += ["--only", only]
    t1 = time.monotonic()
    ran = subprocess.run(run_args, cwd=str(tool_dir), stdout=subprocess.PIPE,
                         stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace")
    _write(report / "run.log", ran.stdout or "")
    elapsed_run = round(time.monotonic() - t1, 3)
    after_run = snapshot(mod_root, tool_dir)
    inputs_unchanged_after = before == after_run
    results = None
    results_path = report / "results.json"
    if results_path.is_file():
        try:
            results = json.loads(results_path.read_text(encoding="utf-8"))
        except Exception:
            results = None
    _write(report / "inputs.json", json.dumps({
        "modRoot": str(mod_root), "toolDir": str(tool_dir), "mirrorMode": mirror,
        "production": before["production"], "tool": before["tool"], "artifact": artifact,
        "unchangedAfterBuild": inputs_unchanged, "unchangedAfterRun": inputs_unchanged_after,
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
        "QuickSlotUseCheck 离线行为检查",
        f"started={started}",
        f"report={report}",
        f"modRoot={mod_root}",
        f"mirrorMode={str(mirror).lower()}",
        f"buildExit={built.returncode} buildSeconds={elapsed_build}",
        f"inputsProduction={len(before['production'])} inputsTool={len(before['tool'])} "
        f"unchangedAfterBuild={inputs_unchanged} unchangedAfterRun={inputs_unchanged_after}",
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
    ap = argparse.ArgumentParser(description="QuickSlotUseCheck 一键离线回放")
    ap.add_argument("--mod-root", default=str(DEFAULT_ROOT),
                    help="正式源码根；默认本副本 csharp/WkAccess；故障副本可单独指定")
    ap.add_argument("--reports-dir", default=str(TOOL_DIR / "reports"))
    ap.add_argument("--tool-dir", default=str(TOOL_DIR), help="故障验证时临时工具副本目录")
    ap.add_argument("--label", default="run")
    ap.add_argument("--only", default=None, help="逗号分隔用例 ID，仅调试/反向验证")
    ns = ap.parse_args(argv)
    try:
        rc, _ = run(Path(ns.mod_root), Path(ns.reports_dir), ns.label, ns.only, Path(ns.tool_dir))
    except Exception as exc:
        print(f"工具异常：{type(exc).__name__}: {exc}", file=sys.stderr)
        return 4
    return rc


if __name__ == "__main__":
    raise SystemExit(main())
