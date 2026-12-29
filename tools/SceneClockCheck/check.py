"""SceneClockCheck: build from the current production sources and run the clock replays.

- 每次都复制工具到新的临时目录并从当前正式源码重新编译，不复用旧 DLL。
- 直接链接 BM/SceneMonitor.Polling.cs 全文、A11y/Runtime/MonotonicClock.cs（若存在）。
- 从 BM/SceneMonitor.cs 原样抽取 Start()/Stop() 到生成文件。
- 运行前后核对所有输入 SHA-256；变化即返回 4（输入/工具失败），不算通过。
- 退出码：0=全部断言通过；3=行为断言失败；4=构建/输入/工具/报告失败。
"""
from pathlib import Path
import argparse
import datetime
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import uuid

TOOL = Path(__file__).resolve().parent
ROOT = TOOL.parents[1]
POLLING = "BM/SceneMonitor.Polling.cs"
SCENEMON = "BM/SceneMonitor.cs"
REALCLOCK = "A11y/Runtime/MonotonicClock.cs"
TOP_SUFFIXES = {".cs", ".csproj", ".py", ".bat"}


def sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def mod_files(mod: Path):
    return [mod / POLLING, mod / SCENEMON, mod / "BM/GameplayReadiness.cs", mod / "BM/SceneMonitor.Gameplay.cs", mod / REALCLOCK, mod / "A11yMod/MenuGate.cs", mod / "A11yMod/KeyBindings.cs"]


def snapshot(mod: Path):
    files = [p for p in mod_files(mod) if p.is_file()]
    files += [p for p in TOOL.rglob("*") if p.is_file() and p.suffix in TOP_SUFFIXES
              and not {"bin", "obj", "reports", "__pycache__"}.intersection(p.relative_to(TOOL).parts)]
    items = {}
    for p in sorted(files, key=str):
        try:
            name = p.relative_to(ROOT).as_posix()
        except ValueError:
            name = p.as_posix()
        items[name] = sha(p)
    return items


def method(text: str, signature: str) -> str:
    needle = "    " + signature + "\n"
    if text.count(needle) != 1:
        raise ValueError("正式方法缺失或不唯一: " + signature)
    start = text.index(needle)
    end = text.index("\n    }", start) + len("\n    }")
    return text[start:end]


def prepare(build: Path, mod: Path):
    for p in TOOL.iterdir():
        if p.is_file() and p.suffix in {".cs", ".csproj"}:
            shutil.copy2(p, build / p.name)
    scene = (mod / SCENEMON).read_text(encoding="utf-8-sig").replace("\r\n", "\n")
    start = method(scene, "public static void Start()")
    stop = method(scene, "public static void Stop()")
    generated = [
        "// 由 check.py 从当前正式 BM/SceneMonitor.cs 原样抽取，禁止手改。",
        "using WkAccess.BM.UI;",
        "using WkAccess.BM.Battle;",
        "using WkAccess.A11y;",
        "using WkAccess.A11yMod;",
        "namespace WkAccess.BM;",
        "public static partial class SceneMonitor",
        "{",
        start,
        "",
        stop,
        method(scene, "static void UpdateScene(GameState.GameScene newScene)"),
        method(scene, "static void OnEvtPlayerDelayBeginPlayFinished()"),
        method(scene, "static void OnEvtSetGamePause(EPauseEvent pauseEvent, bool isPaused)"),
        "}",
        "",
    ]
    (build / "SceneLifecycle.g.cs").write_text("\n".join(generated), encoding="utf-8")


def build(build: Path, mod: Path):
    cfg = build / "NuGet.Config"
    cfg.write_text("<configuration><packageSources><clear /></packageSources></configuration>", encoding="utf-8")
    project = build / "SceneClockCheck.csproj"
    cmd = [
        "dotnet", "build", str(project), "-c", "Release", "--nologo", "-v:minimal",
        "-p:NuGetAudit=false", "-p:UseSharedCompilation=false",
        "-p:RestoreConfigFile=" + str(cfg),
        "-p:ModRoot=" + str(mod),
        "-p:OutputPath=" + str(build / "out") + os.sep,
    ]
    log = build / "build.log"
    with open(log, "w", encoding="utf-8", errors="replace") as f:
        code = subprocess.call(cmd, cwd=str(ROOT), stdout=f, stderr=subprocess.STDOUT)
    return code, log, build / "out" / "SceneClockCheck.dll"


def main(argv):
    ap = argparse.ArgumentParser()
    ap.add_argument("--mod-root", default=str(ROOT / "csharp" / "WkAccess"))
    ap.add_argument("--report-root", default="")
    ap.add_argument("--run-id", default="")
    ap.add_argument("--keep-build", action="store_true")
    args = ap.parse_args(argv)

    mod = Path(args.mod_root).resolve()
    # 旧版对照可缺时钟文件，正式回归缺失时应当报告工具失败。
    if any(not p.is_file() for p in mod_files(mod) if p != mod / REALCLOCK or mod == ROOT / "csharp" / "WkAccess"):
        print("SceneClockCheck 工具失败：正式源码缺失: " + str(mod), file=sys.stderr)
        return 4

    run_id = args.run_id or (datetime.datetime.now().strftime("%Y%m%d-%H%M%S") + "-" + uuid.uuid4().hex[:8])
    if args.report_root:
        report_root = Path(args.report_root).resolve()
    else:
        report_root = TOOL / "reports" / run_id
    report_root.mkdir(parents=True, exist_ok=True)
    report = report_root / "SceneClockCheck-报告.txt"
    if report.exists():
        print("SceneClockCheck 工具失败：拒绝覆盖已有报告 " + str(report), file=sys.stderr)
        return 4

    before = snapshot(mod)
    (report_root / "inputs.sha256.json").write_text(
        json.dumps({"run_id": run_id, "mod_root": str(mod), "files": before}, ensure_ascii=False, indent=2),
        encoding="utf-8")
    has_real = (mod / REALCLOCK).is_file()
    build_dir = Path(tempfile.gettempdir()) / ("scene-clock-check-" + uuid.uuid4().hex[:10])
    build_dir.mkdir(parents=True)
    try:
        prepare(build_dir, mod)
        code, log, dll = build(build_dir, mod)
        if code != 0 or not dll.is_file():
            print("SceneClockCheck 编译失败，退出码=%s，日志=%s" % (code, log))
            print(log.read_text(encoding="utf-8", errors="replace")[-6000:])
            return 4
        after_build = snapshot(mod)
        if after_build != before:
            print("SceneClockCheck 工具失败：构建期间输入发生变化")
            return 4
        cmd = ["dotnet", str(dll), "--report-root", str(report_root), "--mod-root", str(mod),
               "--run-id", run_id, "--has-real-clock", "1" if has_real else "0"]
        with open(report_root / "run.log", "w", encoding="utf-8", errors="replace") as f:
            run_code = subprocess.call(cmd, cwd=str(ROOT), stdout=f, stderr=subprocess.STDOUT)
        after_run = snapshot(mod)
        if after_run != before:
            print("SceneClockCheck 工具失败：运行期间输入发生变化，报告不可信")
            return 4
        if not report.is_file():
            print("SceneClockCheck 工具失败：没有生成报告")
            return 4
        text = report.read_text(encoding="utf-8")
        if run_code == 0 and "RESULT: PASS" not in text:
            print("SceneClockCheck 工具失败：退出 0 但报告没有 PASS")
            return 4
        if run_code == 3 and "RESULT: FAIL" not in text:
            print("SceneClockCheck 工具失败：退出 3 但报告没有 FAIL")
            return 4
        print("报告：" + str(report))
        print("退出码：" + str(run_code))
        return run_code if run_code in (0, 3) else 4
    finally:
        if not args.keep_build:
            shutil.rmtree(build_dir, ignore_errors=True)


if __name__ == "__main__":
    try:
        sys.exit(main(sys.argv[1:]))
    except Exception as exc:  # noqa: BLE001
        print("SceneClockCheck 工具失败：" + repr(exc), file=sys.stderr)
        sys.exit(4)
