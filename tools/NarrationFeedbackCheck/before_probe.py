#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""开工前/未接线原件行为探针：只读基线原件，在工具 .work 下临时构建运行，不修改生产。"""
import argparse
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import time

TOOL = Path(__file__).resolve().parent
ROOT = TOOL.parents[1]


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default=str(TOOL / ".work" / "before-last"))
    ns = ap.parse_args()
    out = Path(ns.out).resolve()
    out.mkdir(parents=True, exist_ok=True)
    work = TOOL / ".work" / "before-build"
    generated = work / "generated"
    if generated.exists():
        shutil.rmtree(generated)
    generated.mkdir(parents=True)
    src = ROOT / "csharp" / "WkAccess"
    bindings = (src / "A11yMod" / "KeyBindings.cs").read_text(encoding="utf-8-sig")
    # 仅取默认键为 EKeys.F8 的登记行做基线运行时探针；不拿别的键冒充。
    solid = re.sub(r"/\*.*?\*/", "", bindings, flags=re.S)
    solid = re.sub(r"//[^\n]*", "", solid)
    lines = [m.group(0) for m in re.finditer(r"KeyTable\.Add\([^;]*?\);", solid, re.S) if "EKeys.F8" in m.group(0)]
    stub = "#nullable enable\nusing System;\nusing UnrealEngine.InputCore;\nnamespace WkAccess.A11yMod;\ninternal static class KeyBindings\n{\n    internal static void RegisterAll()\n    {\n"
    stub += "\n".join("        " + x.strip() for x in lines)
    stub += "\n    }\n}\n"
    (generated / "BaselineF8.g.cs").write_text(stub, encoding="utf-8")
    (out / "baseline-f8-extraction.txt").write_text("matched baseline F8 registration statements = %d\n%s\n" % (len(lines), "\n".join(lines)), encoding="utf-8")
    env = dict(os.environ)
    env.update({"DOTNET_CLI_TELEMETRY_OPTOUT": "1", "DOTNET_NOLOGO": "1", "NuGetAudit": "false"})
    bin_dir = work / "bin"
    if bin_dir.exists():
        shutil.rmtree(bin_dir)
    cmd = ["dotnet", "build", str(TOOL / "BeforeProbe.csproj"), "-t:Rebuild", "-c", "Release", "--nologo", "-v:minimal",
           "-p:WkRoot=" + str(src), "-p:GeneratedDir=" + str(generated), "-o", str(bin_dir)]
    with (out / "before-build.log").open("w", encoding="utf-8", newline="\n") as log:
        b = subprocess.run(cmd, cwd=str(TOOL), env=env, stdout=log, stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace")
    build_ok = b.returncode == 0
    run_exit = 99
    stdout = ""
    if build_ok:
        r = subprocess.run([str(bin_dir / "NarrationFeedbackBeforeProbe.exe")], cwd=str(TOOL), env=env, capture_output=True, text=True, encoding="utf-8")
        run_exit, stdout = r.returncode, r.stdout
        (out / "before-probe.txt").write_text(stdout, encoding="utf-8")
    settings = (src / "A11yMod" / "SettingsRegistry.cs").read_text(encoding="utf-8-sig")
    settings_hits = len(re.findall(r"audio\.description\.(?:feedback|export)", settings))
    helper_hits = len(re.findall(r"NarrationFeedbackSettings", settings))
    # 未接线主副本里允许有新增生产文件，但公共入口仍无引用（主副本原件 hash 未改由收尾基线与补丁证据另证）。
    modmain = (src / "ModMain.cs").read_text(encoding="utf-8-sig")
    mod_hits = len(re.findall(r"NarrationFeedback", modmain))
    result = {
        "kind": "before-unwired-baseline-runtime-probe",
        "note": "本项是纯新增功能，基线没有修前旧实现；这里实跑开工原件/主副本未接线的同组输入，作为修前行为对照。不是把失败当通过。",
        "buildExit": b.returncode, "runExit": run_exit, "probe": json.loads(stdout) if stdout.strip() else None,
        "baselineF8RegistrationStatements": len(lines),
        "unwiredMainSourceInventory": {"settingsFeedbackOrExportKeys": settings_hits, "settingsNarrationFeedbackReferences": helper_hits, "modMainNarrationFeedbackReferences": mod_hits},
    }
    (out / "before.json").write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(result, ensure_ascii=False, indent=2))
    return 0 if build_ok and run_exit == 0 and len(lines) == 0 and settings_hits == 0 and mod_hits == 0 else 3


if __name__ == "__main__":
    sys.exit(main())
