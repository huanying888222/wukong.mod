#!/usr/bin/env python3
"""Offline replay / reverse-fault driver for the AD659 Cinema group.

Everything is built from source on each invocation. No game, sound device, desktop,
network service or controller is started. Reverse faults are written only under
_work/CinemaCaptionCheck in this working copy; production files are never changed.
"""
from __future__ import annotations

import argparse
import difflib
import hashlib
import json
import secrets
import shutil
import subprocess
import sys
from datetime import datetime
from pathlib import Path

TOOL = Path(__file__).resolve().parent
REPO = TOOL.parents[1]
MOD = REPO / "csharp" / "WkAccess"
PROJECT = TOOL / "CinemaCaptionCheck.csproj"
DLL = TOOL / "bin" / "Release" / "net8.0" / "CinemaCaptionCheck.dll"
PROD_FILES = [
    "A11y/StorySounds.cs",
    "A11y/ResidentAudio.cs", "A11y/NarrationAudio.cs", "A11y/NarrationLog.cs", "A11y/Runtime/MonotonicClock.cs",
    "A11yMod/Sounds/StoryCueMenu.cs",
    "A11yMod/Sounds/StoryCuePort.cs",
    "A11yMod/CaptionSettings.cs",
    "BM/UI/CgSpeaker.cs",
    "BM/UI/StoryEvents.cs",
    "BM/UI/StoryMediaSignals.cs",
    "BM/UI/SubtitleSpeaker.cs",
]
AUDIO_FILES = ["sounds/cine_start.wav", "sounds/cine_end.wav"]


def sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def dump(path: Path, doc) -> None:
    path.write_text(json.dumps(doc, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def run(cmd: list[str], cwd: Path) -> tuple[int, bytes]:
    proc = subprocess.run(cmd, cwd=str(cwd), stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    return proc.returncode, proc.stdout


def build(mod_root: Path, log: Path) -> int:
    args = [
        "dotnet", "build", str(PROJECT), "-t:Rebuild", "-c", "Release", "--nologo", "-v:minimal",
        "-p:NuGetAudit=false", "-p:UseSharedCompilation=false", f"-p:ModRoot={mod_root}",
    ]
    code, data = run(args, REPO)
    log.write_bytes(data)
    return code


def test(mod_root: Path, result: Path, console: Path) -> tuple[int, dict | None]:
    code, data = run(
        ["dotnet", str(DLL), "--mod-root", str(mod_root), "--json", str(result)], REPO
    )
    console.write_bytes(data)
    doc = None
    if result.exists():
        try:
            doc = json.loads(result.read_text(encoding="utf-8-sig"))
        except Exception:
            doc = None
    return code, doc


def source_manifest(extra: list[Path]) -> str:
    files = [MOD / rel for rel in PROD_FILES + AUDIO_FILES]
    files += [TOOL / name for name in ("CinemaCaptionCheck.csproj", "GlobalUsings.cs", "Stubs.cs", "Widgets.cs", "Program.cs")]
    files += extra
    return "\n".join(f"{sha(path)}  {path.relative_to(REPO).as_posix()}" for path in files) + "\n"


def report_root(mode: str) -> Path:
    stamp = datetime.now().strftime("%Y%m%d-%H%M%S")
    prefix = {"reverse": "reverse-", "check": "check-", "before": "before-"}.get(mode, "")
    root = TOOL / "reports" / f"{prefix}{stamp}-{secrets.token_hex(4)}"
    root.mkdir(parents=True, exist_ok=False)
    return root


def describe(code: int, doc: dict | None) -> dict:
    if doc is None:
        return {"exitCode": code, "resultReadable": False}
    cases = doc.get("cases") or []
    return {
        "exitCode": code,
        "resultReadable": True,
        "total": doc.get("total"),
        "passed": doc.get("passed"),
        "failed": doc.get("failed"),
        "failedIds": [x.get("Id", x.get("id")) for x in cases if not x.get("Passed", x.get("passed", False))],
        "toolError": doc.get("toolError"),
    }


def clean_check(root: Path, label: str = "") -> int:
    prefix = root / label if label else root
    prefix.mkdir(parents=True, exist_ok=True)
    result = prefix / "result.json"
    console = prefix / "console.log"
    build_log = prefix / "build.log"
    (prefix / "sources.sha256").write_text(source_manifest([]), encoding="utf-8")
    bcode = build(MOD, build_log)
    if bcode != 0:
        dump(prefix / "summary.json", {"stage": "build", "buildExit": bcode, "exitCode": 4})
        print(f"[{label or 'check'}] BUILD FAILED exit={bcode}; see {build_log}")
        return 4
    code, doc = test(MOD, result, console)
    info = describe(code, doc)
    info["buildExit"] = bcode
    dump(prefix / "summary.json", info)
    print(f"[{label or 'check'}] exit={code} " + json.dumps(info, ensure_ascii=False))
    if not info.get("resultReadable"):
        return 4
    if code == 0 and (info["failed"] or info["passed"] != info["total"]):
        return 4
    return code


FAULTS = [
    {
        "id": "F01", "name": "退回旧语音", "file": "BM/UI/StoryEvents.cs", "target": "S01",
        "old": '        if (GameWindow.IsForeground())\n        {\n            StorySounds.Play(StoryCue.Start);\n            started = true;\n        }',
        "new": '        if (GameWindow.IsForeground())\n        {\n            A11yTolk.Speak("进入剧情CG", interrupt: false);\n            started = true;\n        }',
    },
    {
        "id": "F02", "name": "仅凭失控就响", "file": "BM/UI/StoryEvents.cs", "target": "S03",
        "old": '        if (camera > 0 && stories.Any(s => s.Seq == camera)) Enter("sequence=" + camera);',
        "new": '        if (camera > 0) Enter("sequence=" + camera);',
    },
    {
        "id": "F03", "name": "第一段结束提前响", "file": "BM/UI/StoryEvents.cs", "target": "S06",
        "old": '            StoryMediaSignals.NotifyClosed(seq, id);\n            if (stories.Remove((seq, id))) StoryMediaSignals.NotifyStoryBoundary(seq, id, false);\n            Recheck();',
        "new": '            StoryMediaSignals.NotifyClosed(seq, id);\n            if (stories.Remove((seq, id)))\n            {\n                StoryMediaSignals.NotifyStoryBoundary(seq, id, false);\n                if (session && CgSpeaker.IsInCg) { session = false; StorySounds.Play(StoryCue.End); }\n            }\n            Recheck();',
    },
    {
        "id": "F04", "name": "隐藏说话人被念出", "file": "BM/UI/SubtitleSpeaker.cs", "target": "C02",
        "old": '        if (settings.GetCVBoolByType(UISettingConfigType.SubtitleRoleShow) && _extra!.GetValue(item) is object extra &&\n            Visible(_namePanel!.GetValue(extra)) && _name!.GetValue(extra) is UTextBlock label && Visible(label))',
        "new": '        if (_extra!.GetValue(item) is object extra &&\n            _name!.GetValue(extra) is UTextBlock label && Visible(label))',
    },
    {
        "id": "F05", "name": "关闭字幕连带关掉口述通知", "file": "BM/UI/SubtitleSpeaker.cs", "target": "C23",
        "old": '    private static void NotifyCaption(VISubfixItem item, bool showing)\n    {\n        if (StoryCaption == null || !_running) return;',
        "new": '    private static void NotifyCaption(VISubfixItem item, bool showing)\n    {\n        if (!Enabled) return;\n        if (StoryCaption == null || !_running) return;',
    },
    {
        "id": "F06", "name": "卸载残留延迟回调", "file": "BM/UI/SubtitleSpeaker.cs", "target": "C24",
        "old": '    internal static void Stop() { _running = Observing = false; Reset(); }',
        "new": '    internal static void Stop() { Observing = false; }',
    },
]


def reverse() -> int:
    root = report_root("reverse")
    run_id = secrets.token_hex(4)
    summary = {"mode": "reverse", "offlineOnly": True, "root": str(root.relative_to(REPO)), "faults": []}
    all_detected = True
    for spec in FAULTS:
        src = REPO / "_work" / "CinemaCaptionCheck" / f"reverse-{run_id}" / spec["id"] / "src"
        if src.exists():
            raise RuntimeError(f"unexpected existing reverse directory {src}")
        for rel in PROD_FILES + AUDIO_FILES:
            dst = src / rel
            dst.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(MOD / rel, dst)
        target = src / spec["file"]
        original = target.read_text(encoding="utf-8")
        count = original.count(spec["old"])
        if count != 1:
            raise RuntimeError(f"{spec['id']} replacement anchors={count}, expected 1")
        before_hash = sha(target)
        mutated = original.replace(spec["old"], spec["new"], 1)
        target.write_text(mutated, encoding="utf-8")
        after_hash = sha(target)
        if before_hash == after_hash:
            raise RuntimeError(f"{spec['id']} did not mutate source")
        for rel in PROD_FILES:
            if rel != spec["file"] and sha(src / rel) != sha(MOD / rel):
                raise RuntimeError(f"{spec['id']} unexpectedly changed {rel}")
        folder = root / spec["id"]
        folder.mkdir()
        diff = "".join(difflib.unified_diff(
            original.splitlines(keepends=True), mutated.splitlines(keepends=True),
            fromfile="a/" + spec["file"], tofile="b/" + spec["file"],
        ))
        (folder / "fault.diff").write_text(diff, encoding="utf-8")
        (folder / "fault.json").write_text(json.dumps({
            "id": spec["id"], "name": spec["name"], "file": spec["file"], "target": spec["target"],
            "copyRoot": str(src.relative_to(REPO)).replace("\\", "/"),
            "originalSha256": before_hash, "mutatedSha256": after_hash,
            "sourceCopyOnly": True,
        }, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        bcode = build(src, folder / "build.log")
        if bcode != 0:
            summary["faults"].append({"id": spec["id"], "name": spec["name"], "target": spec["target"], "detected": False, "reason": f"build exit {bcode}"})
            all_detected = False
            print(f"[{spec['id']}] NOT DETECTED: faulty source did not compile (exit {bcode})")
            break
        code, doc = test(src, folder / "result.json", folder / "console.log")
        info = describe(code, doc)
        target_failed = spec["target"] in info.get("failedIds", [])
        detected = bcode == 0 and code == 3 and info.get("resultReadable") and target_failed
        item = {
            "id": spec["id"], "name": spec["name"], "target": spec["target"], "detected": detected,
            "buildExit": bcode, "testExit": code, "targetFailed": target_failed,
            "failedIds": info.get("failedIds", []), "total": info.get("total"), "passed": info.get("passed"),
            "failed": info.get("failed"),
        }
        summary["faults"].append(item)
        print(f"[{spec['id']}] detected={detected} build={bcode} test={code} target={spec['target']} failedIds={item['failedIds']}")
        if not detected:
            all_detected = False
            break
    if all_detected:
        print("[reverse] all injected faults detected; restoring clean source rebuild + full replay")
        clean_code = clean_check(root, "clean-after-faults")
        summary["cleanExit"] = clean_code
        all_detected = all_detected and clean_code == 0
    summary["allDetected"] = all_detected
    summary["exitCode"] = 0 if all_detected else 4
    dump(root / "result.json", summary)
    print(f"[reverse] report={root}")
    return summary["exitCode"]


def before_probe(root: Path) -> int:
    before_dir = TOOL / "before"
    project = before_dir / "BaselineProbe.csproj"
    out = root / "before-result.json"
    bdata = root / "before-build.log"
    cdata = root / "before-console.log"
    code, data = run(
        ["dotnet", "build", str(project), "-t:Rebuild", "-c", "Release", "--nologo", "-v:minimal",
         "-p:NuGetAudit=false", "-p:UseSharedCompilation=false", f"-p:RepoRoot={REPO}"], REPO
    )
    bdata.write_bytes(data)
    if code != 0:
        print(f"[before] baseline fixture build failed exit={code}; see {bdata}")
        return 4
    dll = before_dir / "bin" / "Release" / "net8.0" / "BaselineProbe.dll"
    code, data = run(["dotnet", str(dll), "--json", str(out)], REPO)
    cdata.write_bytes(data)
    before_ok = code == 0 and out.exists()
    after_out = root / "after-result.json"
    after_build_log = root / "after-build.log"
    after_console = root / "after-console.log"
    abcode = build(MOD, after_build_log)
    acode = 4
    if abcode == 0:
        acode, adata = run(["dotnet", str(DLL), "--mod-root", str(MOD), "--trace", str(after_out)], REPO)
        after_console.write_bytes(adata)
        print(f"[before] old-source probe exit={code}; new-source probe exit={acode}; see {root}")
    if abcode != 0 or acode != 0 or not after_out.exists():
        return 4
    old_doc = json.loads(out.read_text(encoding="utf-8-sig"))
    new_doc = json.loads(after_out.read_text(encoding="utf-8"))
    old_by = {int(x["sequence"]): x for x in old_doc["cases"]}
    comparison = []
    ok = True
    for new_case in new_doc["cases"]:
        seq = int(new_case["sequence"])
        old = old_by[seq]
        story = seq in (3, 41, 42, 43)
        expected_start = "cine_start.wav" if story else "none"
        expected_end = "cine_end.wav" if story else "none"
        valid = (
            new_case["startCue"] == expected_start and new_case["endCue"] == expected_end
            and new_case["speech"] == ""
            and new_case["tasksAfterSettle"] == 0 and not new_case["combatMutedAfter"]
        )
        ok = ok and valid
        comparison.append({
            "sequence": seq, "description": old["description"],
            "beforeSpeech": old["actualOld"], "afterStartCue": new_case["startCue"],
            "afterEndCue": new_case["endCue"], "afterSpeech": new_case["speech"],
            "takeover": new_case["takeover"], "valid": valid,
        })
    dump(root / "comparison.json", {
        "sameInputs": "native Evt_NotifyMovieBegin for six identities; final also performs real input block/return",
        "beforeSha256": "298059b8d2d456f019c12a97487e67f653f33f27b4255dd35bca3978cdf11335",
        "rows": comparison, "allExpected": ok,
    })
    return 0 if before_ok and ok else 4


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--reverse", action="store_true")
    parser.add_argument("--before", action="store_true")
    parser.add_argument("--report-root", default="")
    args = parser.parse_args()
    if args.before:
        root = Path(args.report_root).resolve() if args.report_root else report_root("before")
        root.mkdir(parents=True, exist_ok=True)
        return before_probe(root)
    if args.reverse:
        return reverse()
    root = Path(args.report_root).resolve() if args.report_root else report_root("check")
    root.mkdir(parents=True, exist_ok=True)
    return clean_check(root)


if __name__ == "__main__":
    sys.exit(main())
