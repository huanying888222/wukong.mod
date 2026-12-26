#!/usr/bin/env python3
"""AD659-05 第23项：逐项反向故障验证。

每个故障独立复制真实生产源与专用测试工程，只做一处变异；先全量编译必须 exit 0，
再全量运行必须 exit 1 且命中指定 case id + token。不修改主副本。
"""
from __future__ import annotations
import difflib, hashlib, json, os, shutil, subprocess, sys, time
from pathlib import Path

TOOL = Path(__file__).resolve().parent
ROOT = TOOL.parents[1]
WORK = ROOT / ".rkwork" / "reverse"
EVIDENCE = WORK / "summary"
MOD = ROOT / "csharp" / "WkAccess"
SOURCES = [
    "A11y/SpeechHistory.cs", "A11y/HistoryCursor.cs", "BM/UI/ReviewMode.cs",
    "A11yMod/ReviewShortcutAction.cs", "A11yMod/ReviewShortcutGamepad.cs",
    "A11yMod/KeyTable.cs", "A11yMod/KeyboardPoller.cs",
]
FAULTS = [
    dict(id="F01", name="打开错到 F2", file="A11yMod/ReviewShortcutAction.cs",
         find="bool opened = ReviewMode.OpenAtLatest();",
         replace="NavMenu.OnUpLongPress(); bool opened = ReviewMode.IsOpen;",
         case="K01-TempBindingOpensReviewAtLatest", token="SHORTCUT_OPENS_REVIEW_ONLY"),
    dict(id="F02", name="开两次立即关闭", file="A11yMod/ReviewShortcutAction.cs",
         find="if (ReviewMode.IsOpen) return true;", replace="if (ReviewMode.IsOpen) { ReviewMode.Toggle(); return true; }",
         case="K05-DoublePressAndModifiersNoToggle", token="DOUBLE_SHORTCUT_NO_TOGGLE"),
    dict(id="F03", name="另开一份空历史（非同一记录）", file="BM/UI/ReviewMode.cs",
         find="var entries = SpeechHistory.Snapshot();", replace="var entries = Array.Empty<HistoryEntry>();",
         occurrence=1, case="K01-TempBindingOpensReviewAtLatest", token="SHORTCUT_OPENS_REVIEW_ONLY"),
    dict(id="F04", name="翻页串丹药", file="BM/UI/ReviewMode.cs",
         find="if (!IsOpen) return false;\n        bool up = key.Equals",
         replace="if (!IsOpen || key.Equals(EKeys.PageUp) || key.Equals(EKeys.PageDown)) return false;\n        bool up = key.Equals",
         case="K06-KeyboardPageAndEnterStayInReview", token="PAGE_KEYS_REVIEW_ONLY_NO_POTION"),
    dict(id="F05", name="手柄只能打开不能退出", file="A11yMod/ReviewShortcutGamepad.cs",
         find="if (ReviewMode.IsOpen) ReviewMode.Toggle();", replace="if (ReviewMode.IsOpen) { }",
         case="P03-GamepadAConfirmBReturns", token="PAD_A_REREAD_B_CLOSES"),
    dict(id="F06", name="按键尾巴漏回扫描", file="A11yMod/ReviewShortcutGamepad.cs",
         find="try { ResetWorldInput?.Invoke(); }", replace="try { _ = ResetWorldInput; }",
         case="P10-PreHeldDirectionClearedOnShortcutOpen", token="STALE_PREHELD_RELEASE_NO_SCAN"),
    dict(id="F07", name="重读写回历史", file="BM/UI/ReviewMode.cs",
         find="public static void ReadCurrent() => Navigate(CursorAction.Read);",
         replace='public static void ReadCurrent() { Navigate(CursorAction.Read); SpeechHistory.Add("重读回写"); }',
         case="S03-RereadNeverWritesHistory", token="REREAD_NOT_WRITTEN_TO_HISTORY"),
]

def sha(p: Path) -> str:
    return hashlib.sha256(p.read_bytes()).hexdigest()

def run(cmd: list[str], log: Path, env: dict[str, str] | None = None) -> int:
    with log.open("wb") as f:
        p = subprocess.run(cmd, stdout=f, stderr=subprocess.STDOUT, env=env)
    return p.returncode

def main() -> int:
    if WORK.exists():
        # 只删本脚本明确拥有的 .rkwork/reverse。
        if WORK.resolve() != (ROOT / ".rkwork" / "reverse").resolve():
            raise RuntimeError("reverse workspace path mismatch")
        shutil.rmtree(WORK)
    WORK.mkdir(parents=True)
    EVIDENCE.mkdir(parents=True)
    stamp = time.strftime("%Y%m%d-%H%M%S")
    summary = dict(suite="ReviewShortcutCheck-reverse", stamp=stamp, total=len(FAULTS), faults=[])
    all_ok = True
    for f in FAULTS:
        fd = WORK / f["id"]
        src = fd / "src"
        tool = fd / "tool"
        # 独立副本：仅生产相关源 + 本测试工程；排除旧报告/bin/obj。
        for rel in SOURCES:
            dst = src / rel
            dst.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(MOD / rel, dst)
        shutil.copytree(TOOL, tool, ignore=shutil.ignore_patterns("reports", "bin", "obj", "__pycache__", ".work"))
        target = src / f["file"]
        original = target.read_text(encoding="utf-8")
        n = original.count(f["find"])
        need_n = f.get("occurrence")
        if (need_n is None and n != 1) or (need_n is not None and n < need_n):
            raise RuntimeError(f'{f["id"]} 变异锚点数量异常: {n}')
        mutated = original.replace(f["find"], f["replace"], 1 if need_n is not None else -1)
        target.write_text(mutated, encoding="utf-8", newline="")
        diff = "".join(difflib.unified_diff(original.splitlines(True), mutated.splitlines(True),
                                            fromfile="a/csharp/WkAccess/" + f["file"], tofile="b/csharp/WkAccess/" + f["file"]))
        (fd / "mutation.diff").write_text(diff, encoding="utf-8")
        (fd / "mutation.json").write_text(json.dumps(dict(
            id=f["id"], name=f["name"], file="csharp/WkAccess/" + f["file"], find=f["find"], replace=f["replace"],
            original_sha256=hashlib.sha256(original.encode()).hexdigest(), mutated_sha256=hashlib.sha256(mutated.encode()).hexdigest()
        ), ensure_ascii=False, indent=2), encoding="utf-8")
        proj = tool / "ReviewShortcutCheck.csproj"
        build = [ "dotnet", "build", str(proj), "-c", "Release", "-t:Rebuild", "--nologo", "-v", "minimal",
                  "-p:NuGetAudit=false", "-p:UseSharedCompilation=false", f"-p:ModRoot={src}", "-p:MirrorWired=false" ]
        be = run(build, fd / "build.log")
        (fd / "build.exit.txt").write_text(f"exit_code={be}\n", encoding="ascii")
        dll = tool / "bin" / "Release" / "net8.0" / "ReviewShortcutCheck.dll"
        det = dict(id=f["id"], name=f["name"], build_exit=be, dll_exists=dll.is_file(),
                   target_case=f["case"], target_token=f["token"])
        if be != 0 or not dll.is_file():
            det.update(ok=False, reason="build_failed_or_no_dll"); all_ok=False
            (fd / "detection.json").write_text(json.dumps(det, ensure_ascii=False, indent=2), encoding="utf-8")
            summary["faults"].append(det); continue
        env = dict(os.environ)
        env["REVIEW_SHORTCUT_REPORT"] = str(fd / "results.txt")
        env["REVIEW_SHORTCUT_JSON"] = str(fd / "results.json")
        env["REVIEW_SHORTCUT_WORK"] = str(fd / "run-work")
        re = run(["dotnet", str(dll)], fd / "run.log", env)
        (fd / "run.exit.txt").write_text(f"exit_code={re}\n", encoding="ascii")
        lines = (fd / "results.txt").read_text(encoding="utf-8").splitlines() if (fd / "results.txt").is_file() else []
        failed = [x for x in lines if x.startswith("[FAIL] ")]
        target_line = next((x for x in failed if x.startswith(f"[FAIL] {f['case']} |") and f["token"] in x), None)
        summary_line = next((x for x in lines if x.startswith("passed=")), "")
        det.update(ok=(re == 1 and target_line is not None), run_exit=re, failed_count=len(failed),
                   summary=summary_line, hit_case_token=target_line, failed_cases=[x.split(" | ", 1)[0].replace("[FAIL] ", "") for x in failed])
        (fd / "detection.json").write_text(json.dumps(det, ensure_ascii=False, indent=2), encoding="utf-8")
        summary["faults"].append(det)
        if not det["ok"]: all_ok = False
        if target_line:
            shutil.copy2(fd / "results.txt", EVIDENCE / f'{f["id"]}-results.txt')
        for name in ("mutation.diff", "mutation.json", "detection.json", "build.log", "run.log", "build.exit.txt", "run.exit.txt"):
            shutil.copy2(fd / name, EVIDENCE / f'{f["id"]}-{name}')
        print(f'{f["id"]} {f["name"]}: build={be} run={re} hit={target_line is not None} failed={len(failed)}')
    summary["ok"] = all_ok
    (WORK / "summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=2), encoding="utf-8")
    (EVIDENCE / "summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f'REVERSE ok={all_ok} faults={sum(1 for x in summary["faults"] if x.get("ok"))}/{len(FAULTS)} evidence={EVIDENCE}')
    return 0 if all_ok else 1

if __name__ == "__main__":
    raise SystemExit(main())
