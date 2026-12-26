"""逐个在独立临时源副本注入本组错误：先 Rebuild 得到新 DLL，再要求指定行为断言失败返回非零。"""
from pathlib import Path
import hashlib
import json
import shutil
import subprocess
import sys

TOOL = Path(__file__).resolve().parent
ROOT = TOOL.parents[1]
MOD = ROOT / "csharp" / "WkAccess"
CSProj = TOOL / "ControllerTableCheck.csproj"
WORK = TOOL / ".work" / "reverse"
FILES = [
    "A11yMod/NativeKeyText.cs",
    "A11yMod/NativeGamepadKeyList.cs",
    "A11yMod/NativeGamepadSettings.cs",
    "A11yMod/PadTableRuntime.cs",
    "A11yMod/Patches/PadTablePatch.cs",
]

MUTANTS = [
    ("F01", "重复插行", "A11yMod/PadTableRuntime.cs",
     "            for (int i = 0; i < 3; i++)\r\n",
     "            for (int i = 0; i < 4; i++)\r\n",
     "G01-three"),
    ("F02", "聚焦自动展开", "A11yMod/PadTableRuntime.cs",
     "        if (_mode != Mode.None) return true;   // 表内或已交接时焦点回调不再重复读入口名称\r\n        ResetAnnouncement();\r\n",
     "        if (_mode != Mode.None) return true;   // 表内或已交接时焦点回调不再重复读入口名称\r\n        if (entry.Order < 2) TryActivate(entry);\r\n        ResetAnnouncement();\r\n",
     "M01-focus-name"),
    ("F03", "类型二读成类型一", "A11yMod/PadTableRuntime.cs",
     "_table = new NativeGamepadKeyList(entry.Kind == TableKind.TypeTwo);",
     "_table = new NativeGamepadKeyList(false);",
     "R28-type2-light"),
    ("F04", "对换后仍报旧值", "A11yMod/NativeGamepadSettings.cs",
     "string keyName = ButtonName(keys[id]?.ToString() ?? \"\");",
     "string keyName = ButtonName(id.ToString() == \"Jump\" ? \"Gamepad_FaceButton_Bottom\" : \"Gamepad_FaceButton_Right\");",
     "N04-swap-new"),
    ("F05", "A 同时触发原生行", "A11yMod/PadTableRuntime.cs",
     "        else if (command == \"Enter\")\r\n            Say(\"只读。\" + _table.Current);\r\n        return true;\r\n",
     "        else if (command == \"Enter\")\r\n        {\r\n            Say(\"只读。\" + _table.Current);\r\n            return false;\r\n        }\r\n        return true;\r\n",
     "R17-a-readonly"),
    ("F06", "返回焦点错位", "A11yMod/PadTableRuntime.cs",
     "        if (entry == null || !entry.Attached) return;\r\n        ResetAnnouncement();\r\n        try { entry.Button.SetFocusOn(EFocusReason.ManualSet); }\r\n",
     "        if (entry == null || !entry.Attached) return;\r\n        ResetAnnouncement();\r\n        try { entry.Host.Anchor?.SetFocusOn(EFocusReason.ManualSet); }\r\n",
     "R21-esc"),
    ("F07", "未接编辑器假报成功", "A11yMod/PadTableRuntime.cs",
     "internal static Func<bool>? Handler => _openForEdit;",
     "internal static Func<bool>? Handler => _openForEdit ?? (() => true);",
     "H01-unbound"),
]


def sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def main() -> int:
    WORK.mkdir(parents=True, exist_ok=True)
    lines = []
    ok_all = True
    for fid, title, target_rel, old, new, expect in MUTANTS:
        base = WORK / fid
        if base.exists():
            shutil.rmtree(base)
        src = base / "src"
        for rel in FILES:
            src_file = src / rel
            src_file.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(MOD / rel, src_file)
        target = src / target_rel
        text = target.read_text(encoding="utf-8")
        actual_old = old.replace("\r\n", "\n")
        actual_new = new.replace("\r\n", "\n")
        count = text.count(actual_old)
        if count != 1:
            lines.append(f"RESULT {fid} NOT-INJECTED old-occurrences={count} title={title}")
            ok_all = False
            continue
        target.write_text(text.replace(actual_old, actual_new, 1), encoding="utf-8", newline="\n")
        out = base / "out"
        report = base / "report"
        build_log = base / "build.log"
        run_log = base / "console.log"
        build = subprocess.run([
            "dotnet", "build", str(CSProj), "-c", "Release", "-t:Rebuild",
            "-p:NuGetAudit=false", "-p:UseSharedCompilation=false",
            f"-p:ModRoot={src}", f"-p:BaseOutputPath={out}\\",
        ], cwd=ROOT, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace")
        build_log.write_text(build.stdout, encoding="utf-8")
        dll = out / "Release" / "net8.0" / "ControllerTableCheck.dll"
        compiled = build.returncode == 0 and dll.exists()
        mutated_sha = sha(target)
        assembly_sha = sha(dll) if dll.exists() else ""
        if not compiled:
            lines.append(f"RESULT {fid} NOT-PROVEN build-exit={build.returncode} dll={dll.exists()} title={title}")
            ok_all = False
            continue
        run = subprocess.run([
            "dotnet", str(dll), "--mod-root", str(src), "--report-dir", str(report), "--mode", f"reverse-{fid}",
        ], cwd=ROOT, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace")
        run_log.write_text(run.stdout, encoding="utf-8")
        result_path = report / "results.json"
        if not result_path.exists():
            lines.append(f"RESULT {fid} NOT-PROVEN report-missing run-exit={run.returncode} title={title}")
            ok_all = False
            continue
        data = json.loads(result_path.read_text(encoding="utf-8"))
        failed = [r["Id"] for r in data.get("results", []) if not r.get("Ok")]
        detected = run.returncode != 0 and expect in failed
        if not detected:
            ok_all = False
        lines.append(
            f"RESULT {fid} {'DETECTED' if detected else 'NOT-DETECTED'} title={title} "
            f"compile_exit={build.returncode} dll_sha256={assembly_sha} mutated_source_sha256={mutated_sha} "
            f"run_exit={run.returncode} passed={data.get('passed')} failed={data.get('failed')} "
            f"expected_failure={expect} failed_ids={','.join(failed[:18])}"
        )
        (base / "mutant.txt").write_text(f"{title}\ntarget={target_rel}\nexpected_failed_id={expect}\nold={old!r}\nnew={new!r}\n", encoding="utf-8")
    attempted = len(MUTANTS)
    detected_count = sum(1 for line in lines if " DETECTED " in line)
    summary = f"REVERSE_RESULT total={attempted} attempted={attempted} detected={detected_count} exit={(0 if ok_all else 1)}"
    lines.append(summary)
    text = "\n".join(lines) + "\n"
    (WORK / "summary.txt").write_text(text, encoding="utf-8")
    print(text, end="")
    return 0 if ok_all else 1


if __name__ == "__main__":
    raise SystemExit(main())
