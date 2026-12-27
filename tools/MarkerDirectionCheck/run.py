#!/usr/bin/env python3
"""MarkerDirectionCheck offline runner. Builds linked production audio in an isolated work dir."""
import argparse
import datetime as dt
import difflib
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import uuid

TOOL = Path(__file__).resolve().parent
DEFAULT_REPO = TOOL.parent.parent
TOOL_SOURCES = [
    "Program.cs", "TestAudioStubs.cs", "TestGameStubs.cs", "AudioCases.cs", "TimingCases.cs", "Artifacts.cs",
    "MarkerDirectionCheck.csproj",
]
CLOCK_LINE = "    static long NowMs() => DateTime.UtcNow.Ticks / 10000;"
CLOCK_REPLACEMENT = "    static long NowMs() => global::MarkerDirectionCheck.TestClock.NowMs;"
BASELINE_SNAPSHOT_SHA256 = "cacc3a8a0562f6689c1bf793db2ab08301e9573aefbdebebaf808d1489a691d1"


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def write_text(path: Path, text: str) -> None:
    path.write_text(text, encoding="utf-8", newline="\n")


def main(argv=None) -> int:
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
        sys.stderr.reconfigure(encoding="utf-8", errors="replace")
    ap = argparse.ArgumentParser()
    ap.add_argument("--mod-root", default=str(DEFAULT_REPO / "csharp" / "WkAccess"))
    ap.add_argument("--repo-root", default=str(DEFAULT_REPO))
    ap.add_argument("--out", default="")
    ap.add_argument("--case", default=None)
    ap.add_argument("--baseline", action="store_true")
    ap.add_argument("--keep-work", action="store_true")
    args = ap.parse_args(argv)

    repo = Path(args.repo_root).resolve()
    mod_root = Path(args.mod_root).resolve()
    stamp = dt.datetime.now().strftime("%Y%m%d-%H%M%S")
    out = Path(args.out).resolve() if args.out else TOOL / "reports" / f"run-{stamp}-{uuid.uuid4().hex[:8]}"
    out.mkdir(parents=True, exist_ok=True)
    work_root = TOOL / ".work"
    work = work_root / ("run-" + uuid.uuid4().hex)
    build = work / "build"
    data = work / "data"
    hrtf = data / "hrtf"
    build.mkdir(parents=True)
    hrtf.mkdir(parents=True)
    started = dt.datetime.now().astimezone().isoformat()
    meta = {
        "startedAt": started,
        "argv": sys.argv[1:],
        "repoRoot": str(repo),
        "modRoot": str(mod_root),
        "buildMode": "before-snapshot" if args.baseline else "after-candidate",
        "python": sys.version,
    }

    def fail_tool(message: str) -> int:
        print("工具错误：" + message, file=sys.stderr)
        write_text(out / "tool-error.txt", message + "\n")
        meta["finishedAt"] = dt.datetime.now().astimezone().isoformat()
        meta["exit"] = 4
        write_text(out / "command.json", json.dumps(meta, ensure_ascii=False, indent=2))
        if not args.keep_work and work.exists():
            shutil.rmtree(work, ignore_errors=True)
        return 4

    try:
        for name in TOOL_SOURCES:
            shutil.copy2(TOOL / name, build / name)
        shutil.copytree(TOOL / "audio-baseline", build / "audio-baseline")
        src_hrtf = repo / "tools" / "soundtest2" / "thirdparty" / "MITfull" / "elev0"
        files = sorted(src_hrtf.glob("*.wav"))
        if len(files) != 144:
            return fail_tool(f"HRTF data count is {len(files)}, expected 144: {src_hrtf}")
        for p in files:
            shutil.copy2(p, hrtf / p.name)

        waypoint = mod_root / "BM" / "Navigation" / "WaypointSonar.cs"
        beep = mod_root / "A11y" / "SpatialBeep.cs"
        output_source = mod_root / "A11y" / "ResidentAudio.cs"
        for p in (waypoint, beep, output_source):
            if not p.is_file():
                return fail_tool(f"missing production source: {p}")
        original = waypoint.read_text(encoding="utf-8-sig")
        normalized = original.replace("\r\n", "\n")
        if normalized.count(CLOCK_LINE) != 1:
            return fail_tool("WaypointSonar.NowMs did not match the single expected clock line")
        instrumented = normalized.replace(CLOCK_LINE, CLOCK_REPLACEMENT)
        write_text(build / "WaypointSonar.instrumented.cs", instrumented)
        diff = "".join(difflib.unified_diff(
            normalized.splitlines(keepends=True), instrumented.splitlines(keepends=True),
            fromfile="WaypointSonar.cs", tofile="WaypointSonar.instrumented.cs"))
        write_text(out / "clock-instrumentation.diff", diff)
        if (len(diff.splitlines()) != 9 or diff.count("-    static long NowMs() => DateTime.UtcNow.Ticks / 10000;") != 1
                or diff.count("+    static long NowMs() => global::MarkerDirectionCheck.TestClock.NowMs;") != 1):
            return fail_tool("clock instrumentation was not a single-line time-only substitution")

        baseline_snapshot = TOOL / "audio-baseline" / "SpatialBeep.before.cs"
        baseline_hash = sha256(baseline_snapshot)
        if baseline_hash != BASELINE_SNAPSHOT_SHA256:
            return fail_tool("original SpatialBeep snapshot hash mismatch")
        # 旧版只换命名空间，以便同一进程逐样本比较两个版本的真实播放入口。
        if not args.baseline:
            old = baseline_snapshot.read_text(encoding="utf-8-sig")
            write_text(build / "Legacy.cs", old.replace("namespace WkAccess.A11y;", "namespace WkAccess.A11y.V186;", 1))
        baseline_entries = {}
        baseline_file = repo / "baseline.sha256"
        if baseline_file.is_file():
            for line in baseline_file.read_text(encoding="utf-8-sig").splitlines():
                if "  " in line:
                    h, rel = line.split("  ", 1)
                    baseline_entries[rel.replace("\\", "/")] = h.lower()
        provenance = {
            "baselineSnapshot": {"path": str(baseline_snapshot.relative_to(TOOL)), "sha256": baseline_hash},
            "sources": {
                "csharp/WkAccess/BM/Navigation/WaypointSonar.cs": {
                    "sha256": sha256(waypoint), "matchesBaseline": sha256(waypoint) == baseline_entries.get("csharp/WkAccess/BM/Navigation/WaypointSonar.cs"),
                },
                "csharp/WkAccess/A11y/SpatialBeep.cs": {"sha256": sha256(beep)},
                "csharp/WkAccess/A11y/ResidentAudio.cs": {"sha256": sha256(output_source)},
            },
            "clockSubstitution": {
                "file": "WaypointSonar.cs", "occurrences": 1, "originalHash": sha256(waypoint),
                "instrumentedSha256": hashlib.sha256(instrumented.encode("utf-8")).hexdigest(),
                "semantics": "only NowMs source becomes TestClock.NowMs; no interval or polling logic changed",
            },
            "linkedProductionFiles": [
                "SpatialBeep.cs or audio-baseline/SpatialBeep.before.cs", "ResidentAudio.cs",
                "WaypointSonar.cs (clock line only substituted in generated build copy)",
            ],
        }
        write_text(out / "provenance.json", json.dumps(provenance, ensure_ascii=False, indent=2))

        cmd = [
            "dotnet", "build", str(build / "MarkerDirectionCheck.csproj"), "-c", "Release", "--nologo", "-v:minimal",
            f"-p:ModRoot={mod_root}", f"-p:BaselineAudio={'true' if args.baseline else 'false'}",
            "-p:NuGetAudit=false", "-p:UseSharedCompilation=false",
        ]
        env = os.environ.copy()
        env["PYTHONUTF8"] = "1"
        env["NuGetAudit"] = "false"
        built = subprocess.run(cmd, cwd=str(build), stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env=env, timeout=300)
        build_text = built.stdout.decode("utf-8", errors="replace")
        write_text(out / "build.log", build_text)
        write_text(out / "build.exit", str(built.returncode) + "\n")
        print(build_text, end="" if build_text.endswith("\n") else "\n")
        if built.returncode != 0:
            return fail_tool(f"dotnet build exit {built.returncode}; see build.log")
        dll = build / "bin" / "Release" / "net8.0" / "MarkerDirectionCheck.dll"
        if not dll.is_file():
            return fail_tool("build succeeded without MarkerDirectionCheck.dll")

        run_cmd = ["dotnet", str(dll), "--root", str(repo), "--data", str(data), "--out", str(out)]
        if args.case:
            run_cmd += ["--case", args.case]
        ran = subprocess.run(run_cmd, cwd=str(repo), stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env=env, timeout=600)
        run_text = ran.stdout.decode("utf-8", errors="replace")
        write_text(out / "run.log", run_text)
        write_text(out / "run.exit", str(ran.returncode) + "\n")
        print(run_text, end="" if run_text.endswith("\n") else "\n")
        meta["finishedAt"] = dt.datetime.now().astimezone().isoformat()
        meta["exit"] = ran.returncode
        meta["buildExit"] = built.returncode
        meta["buildCommand"] = cmd
        meta["runCommand"] = run_cmd
        write_text(out / "command.json", json.dumps(meta, ensure_ascii=False, indent=2))
        if ran.returncode not in (0, 3):
            print(f"工具/运行错误：dotnet MarkerDirectionCheck exit {ran.returncode}", file=sys.stderr)
            return 4
        return ran.returncode
    except Exception as ex:
        return fail_tool(f"{type(ex).__name__}: {ex}")
    finally:
        if not args.keep_work and work.exists():
            shutil.rmtree(work, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main())
