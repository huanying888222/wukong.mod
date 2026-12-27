#!/usr/bin/env python3
"""One-at-a-time reverse validation for KillCueCheck.

Every mutant lives in its own copied tool + production input tree under _fault_runs.
Only the named source lines change. A mutant counts as detected only when its build
exits 0 AND the named real behaviour case exits 3 with the expected FAIL assertion.
Then a fresh clean tree is built and all cases are run again.
"""
from __future__ import annotations
import argparse, hashlib, json, os, shutil, subprocess, sys, tempfile, time
from pathlib import Path

TOOL = Path(__file__).resolve().parent
P = "csharp/WkAccess/"

# (id, wrong behaviour, relative source under WkAccess, old text, replacement, target case, expected FAIL fragment)
FAULTS = [
    ("F01", "把音效转交放到 Boss/头目过滤之后，普通小怪不再响", "BM/Battle/DefeatSpeaker.cs",
     """            try { global::WkAccess.A11yMod.KillCueSignal.Submit(victim, killer, registration); }
            catch (Exception ex) { A11yLog.Warning($"[KillCue] 转交隔离异常: {ex.Message}"); }

            // 只处理 Boss/头目（BossBar/EliteBar），小怪（EnemyBar）静默
            var bar = BGU_DataUtil.GetReadOnlyData<BUC_UnitBarInfoData>(victim);
            if (bar == null) return;
            if (bar.BarType != BtlShare.EBGUBloodBarType.BossBar &&
                bar.BarType != BtlShare.EBGUBloodBarType.EliteBar) return;
""",
     """            // 只处理 Boss/头目（BossBar/EliteBar），小怪（EnemyBar）静默
            var bar = BGU_DataUtil.GetReadOnlyData<BUC_UnitBarInfoData>(victim);
            if (bar == null) return;
            if (bar.BarType != BtlShare.EBGUBloodBarType.BossBar &&
                bar.BarType != BtlShare.EBGUBloodBarType.EliteBar) return;
            try { global::WkAccess.A11yMod.KillCueSignal.Submit(victim, killer, registration); }
            catch (Exception ex) { A11yLog.Warning($"[KillCue] 转交隔离异常: {ex.Message}"); }
""", "A01", "one real voice submitted"),
    ("F02", "删除击杀归属判断：环境/无主来源也当玩家击杀", "BM/Battle/KillCueFacts.cs",
     "            if (!OwnedByLocalPlayer(killer, player, controller)) return null;",
     "            if (false) return null; // MUTANT F02: attribution check removed", "A15", "environment not owned"),
    ("F03", "漏分身：不沿 Instigator 的 Controller 关系确认本机分身", "BM/Battle/KillCueFacts.cs",
     """                try
                {
                    var instigatorController = instigator.GetController();
                    if (controller != null && ReferenceEquals(instigatorController, controller)) return true;
                }
                catch { }
                if (!ReferenceEquals(instigator, current)) queue.Enqueue(instigator);
            }
            try
            {
                var instigatorController = current.GetInstigatorController();
                if (controller != null && ReferenceEquals(instigatorController, controller)) return true;
            }
            catch { }
            try
            {
                if (current is APawn pawn && controller != null
                    && ReferenceEquals(pawn.GetController(), controller)) return true;
            }
            catch { }""",
     """                // MUTANT F03: do not consult the clone's Controller
                if (!ReferenceEquals(instigator, current)) queue.Enqueue(instigator);
            }
            try
            {
                var instigatorController = current.GetInstigatorController();
                if (controller != null && ReferenceEquals(instigatorController, controller)) return true;
            }
            catch { }""", "A06", "clone through instigator.GetController"),
    ("F04", "按同名合并：不同实例同名只响第一个", "A11yMod/Features/Battle/KillCuePolicy.cs",
     "if (_seen.TryGetValue(fact.Victim, out _)) return false;\n            _seen.Add(fact.Victim, Marker);",
     "if (_seen.TryGetValue(string.Intern(fact.Victim.Name), out _)) return false;\n            _seen.Add(string.Intern(fact.Victim.Name), Marker);", "B02", "second same-name distinct instance also accepted"),
    ("F05", "关闭仍响：忽略 KillCueSettings.Enabled", "A11yMod/KillCueRuntime.cs",
     "if (!policy.Observe(observed.Value, KillCueSettings.Enabled)) return;",
     "if (!policy.Observe(observed.Value, true)) return;", "C05", "disabled no voice"),
    ("F06", "方向未知时丢音：只在 Azimuth 有值时才提交声音", "A11yMod/KillCueRuntime.cs",
     "            KillCueAudio.Submit(observed.Value.Azimuth);",
     "            if (observed.Value.Azimuth.HasValue) KillCueAudio.Submit(observed.Value.Azimuth); // MUTANT F06", "D09", "kill confirmed still sounds"),
    ("F07", "误写击杀历史：每次新提示都向复查历史 AddEvent", "A11yMod/KillCueRuntime.cs",
     "            KillCueAudio.Submit(observed.Value.Azimuth);",
     "            SpeechHistory.AddEvent(\"击杀：\" + observed.Value.Victim.Name + \"。\"); // MUTANT F07\n            KillCueAudio.Submit(observed.Value.Azimuth);", "A01", "no review entry"),
    ("F08", "方向错把世界方位当听者相对方位：漏减 ControlRotation.Yaw", "BM/Battle/KillCueFacts.cs",
     "            double degrees = Math.Atan2(y, x) * 180.0 / Math.PI - yaw;",
     "            double degrees = Math.Atan2(y, x) * 180.0 / Math.PI; // MUTANT F08: ignores yaw", "D05", "relative azimuth"),
    ("F09", "换图/换关卡不清场景账：同世界内不再重置", "A11yMod/Features/Battle/KillCuePolicy.cs",
     """        if (_hasSession && ReferenceEquals(_world, fact.World)
            && _level == fact.LevelId && string.Equals(_map, map, StringComparison.Ordinal))
            return;""",
     """        if (_hasSession && ReferenceEquals(_world, fact.World)) // MUTANT F09: map/level ignored
            return;""", "B06", "map change starts new scene ledger"),
    ("F10", "旧回调借新轮复活：只检查 registration>0，不核对当前 DefeatSpeaker 轮次", "A11yMod/KillCueRuntime.cs",
     "            if (registration <= 0 || registration != DefeatSpeaker.CallbackRegistration) return;",
     "            if (registration <= 0) return; // MUTANT F10: stale token accepted", "E06", "but new feature rejects stale registration token"),
    ("F11", "EOF失效导致空转", "A11y/KillCueAudio.cs",
     "if (_voices.Count == 0) return 0;", "if (false) return 0;", "E11", "idle audio must end"),
    ("F12", "旧会话入口被重用", "A11yMod/KillCueRuntime.cs",
     " || !ReferenceEquals(owner, _policy)", "", "E12", "stale runtime signal"),
]

PROD_FILES = [
    "A11y/ResidentAudio.cs", "A11yMod/Sounds/SoundMenuRuntime.cs", "A11yMod/BindingPrompts.cs",
    "A11y/KillCueAudio.cs", "A11yMod/KillCueSignal.cs", "A11yMod/KillCueSettings.cs",
    "A11yMod/KillCueRuntime.cs", "A11yMod/Features/Battle/KillCuePolicy.cs",
    "BM/Battle/KillCueFacts.cs", "BM/Battle/DefeatSpeaker.cs", "A11yMod/WkConfig.cs",
    "A11yMod/SettingsMenu.cs", "A11yMod/SettingsRegistry.cs",
    "A11yMod/ScanRadiusSettings.cs", "BM/Navigation/ScanRadiusPolicy.cs",
]

def sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()

def ignore(_dir, names):
    return [n for n in names if n in ("bin", "obj", "reports", "__pycache__")]

def run(cmd, log: Path, env=None):
    log.parent.mkdir(parents=True, exist_ok=True)
    with log.open("wb") as f:
        p = subprocess.run(cmd, stdout=f, stderr=subprocess.STDOUT, env=env)
    return p.returncode

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--source-root", default=str(TOOL.parents[1] / "csharp" / "WkAccess"))
    ap.add_argument("--evidence-dir", required=True)
    ap.add_argument("--work-dir", default=str(TOOL.parents[1] / "_fault_runs"))
    ns = ap.parse_args()
    source_root = Path(ns.source_root).resolve()
    evidence = Path(ns.evidence_dir).resolve()
    evidence.mkdir(parents=True, exist_ok=True)
    runroot = Path(ns.work_dir).resolve() / ("killcue-" + time.strftime("%Y%m%d-%H%M%S") + "-" + os.urandom(3).hex())
    runroot.mkdir(parents=True, exist_ok=False)
    env = os.environ.copy()
    env["NuGetAudit"] = "false"
    env["PYTHONUTF8"] = "1"
    dotnet = shutil.which("dotnet") or "dotnet"
    print(f"RUN_ID={runroot.name}")
    print(f"SOURCE_ROOT={source_root}")
    summary = {"runId": runroot.name, "startedAt": time.strftime("%Y-%m-%dT%H:%M:%S%z"),
               "sourceRoot": str(source_root), "sourceHashes": {p: sha(source_root / p) for p in PROD_FILES},
               "faults": [], "allDetected": False, "allRestoredClean": False}

    def make_tree(name: str):
        base = runroot / name
        tool = base / "tool"
        prod = base / "prod"
        shutil.copytree(TOOL, tool, ignore=ignore)
        for rel in PROD_FILES:
            target = prod / rel
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(source_root / rel, target)
        subprocess.run([sys.executable, str(tool / "extract_menu.py"), str(prod), str(tool / "Generated/RegistryModel.g.cs")], check=True)
        return tool, prod

    def build(tool: Path, prod: Path, log: Path):
        cmd = [dotnet, "build", str(tool / "KillCueCheck.csproj"), "-c", "Release", "--nologo",
               "-p:NuGetAudit=false", "-p:UseSharedCompilation=false",
               f"-p:ModRoot={prod}", f"-p:ToolRoot={tool}",
               f"-p:MenuSource={prod / 'A11yMod' / 'SettingsMenu.cs'}"]
        return run(cmd, log, env)

    def runcheck(tool: Path, log: Path, report: Path, case_filter: str | None):
        dll = tool / "bin" / "Release" / "net8.0" / "KillCueCheck.dll"
        cmd = [dotnet, str(dll), "--source-root", str(source_root), "--out", str(report)]
        if case_filter:
            cmd += ["--filter", case_filter]
        return run(cmd, log, env)

    all_ok = True
    for fid, title, rel, old, new, target, fragment in FAULTS:
        out = evidence / fid
        out.mkdir(parents=True, exist_ok=True)
        tool, prod = make_tree("clean-before-" + fid)
        cut = out / "build-mutant.log"
        # First build an untouched copy of the same input set: this also records the clean source hashes.
        code_control = build(tool, prod, out / "build-clean-control.log")
        target_source = prod / rel
        original = target_source.read_text(encoding="utf-8-sig")
        if original.count(old) != 1:
            raise RuntimeError(f"{fid}: expected exactly one mutation site in {rel}, found {original.count(old)}")
        target_source.write_text(original.replace(old, new), encoding="utf-8", newline="\n")
        (out / "change.txt").write_text(
            f"{fid} {title}\nfile={rel}\nexpectedCase={target}\nexpectedFrag={fragment}\n"
            f"beforeSha256={sha(source_root / rel)}\nmutantSha256={sha(target_source)}\n\n"
            "--- OLD ---\n" + old + "\n--- NEW ---\n" + new + "\n", encoding="utf-8")
        build_code = build(tool, prod, cut)
        artifact = tool / "bin" / "Release" / "net8.0" / "KillCueCheck.dll"
        art_ok = artifact.exists()
        art_hash = sha(artifact) if art_ok else ""
        run_log = out / "run-mutant-target.log"
        report = out / "mutant-target-report.txt"
        run_code = runcheck(tool, run_log, report, target) if build_code == 0 and art_ok else -1
        text = run_log.read_text(encoding="utf-8", errors="replace") if run_log.exists() else ""
        hit = (f"FAIL {target} " in text) and (fragment in text) and ("UNEXPECTED" not in text)
        ok = build_code == 0 and code_control == 0 and art_ok and run_code == 3 and hit
        print(f"{fid} {title}: controlBuild={code_control} mutantBuild={build_code} artifact={art_ok} "
              f"run={run_code} hit={hit} detected={ok}")
        # Every item is followed by a rebuild from pristine copies and the full suite.
        shutil.rmtree(tool.parent)
        tool2, prod2 = make_tree("restore-" + fid)
        restore_build = build(tool2, prod2, out / "restore-build.log")
        restore_log = out / "restore-full.log"
        restore_report = out / "restore-full-report.txt"
        restore_run = runcheck(tool2, restore_log, restore_report, None) if restore_build == 0 else -1
        restored_ok = restore_run == 0 and restore_report.exists()
        restored_summary = ""
        if restore_report.exists():
            restored_summary = next((l.strip() for l in restore_report.read_text(encoding="utf-8").splitlines()
                                     if l.startswith("selected=")), "")
            restored_ok = restored_ok and restored_summary == "selected=77 passed=77 failed=0 exit=0"
        unchanged = all(sha(prod2 / p) == sha(source_root / p) for p in PROD_FILES)
        restored = restore_build == 0 and restored_ok and unchanged
        print(f"    restoreBuild={restore_build} restoreRun={restore_run} restored={restored} {restored_summary}")
        shutil.rmtree(tool2.parent)
        summary["faults"].append({
            "id": fid, "title": title, "file": rel, "targetCase": target, "expectedFailFragment": fragment,
            "changeControlBuildExit": code_control, "buildExit": build_code,
            "artifactExists": art_ok, "artifactSha256": art_hash,
            "runExit": run_code, "targetFailMatched": hit, "detected": ok,
            "mutantLog": f"{fid}/run-mutant-target.log", "mutantReport": f"{fid}/mutant-target-report.txt",
            "change": f"{fid}/change.txt",
            "restoreBuildExit": restore_build, "restoreRunExit": restore_run,
            "restoreSummary": restored_summary, "restoreOnlyFromCleanCopies": unchanged,
            "restored": restored,
        })
        if not ok or not restored:
            all_ok = False
            break
    summary["allDetected"] = all_ok and all(f["detected"] for f in summary["faults"])
    summary["allRestoredClean"] = all_ok and all(f["restored"] for f in summary["faults"])
    summary["ok"] = all_ok and len(summary["faults"]) == len(FAULTS)
    summary["finishedAt"] = time.strftime("%Y-%m-%dT%H:%M:%S%z")
    (evidence / "faults-summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"FAULTS={len(summary['faults'])}/{len(FAULTS)} detected={summary['allDetected']} restored={summary['allRestoredClean']} ok={summary['ok']}")
    try:
        shutil.rmtree(runroot)
        if runroot.parent.exists() and not any(runroot.parent.iterdir()):
            runroot.parent.rmdir()
    except OSError as e:
        print("WORKDIR_CLEANUP_WARNING", e)
    return 0 if summary["ok"] else 1

if __name__ == "__main__":
    sys.exit(main())
