"""AD659 CraftFocusCheck 反向故障验证。

每个故障在独立临时副本中注入（只改临时副本），先要求编译 exit=0，再运行指定用例：
必须 exit=3 且指定用例的指定断言实际失败。随后从正式生产源恢复副本，重新编译并全量 exit=0。
不改正式生产文件，不启动游戏，不读其他副本。
"""
from argparse import ArgumentParser
from datetime import datetime
from pathlib import Path
import hashlib
import json
import shutil
import subprocess
import sys
import uuid

tool = Path(__file__).resolve().parent
repo = tool.parents[1]
project = tool / "CraftFocusCheck.csproj"
actual_prod = repo / "csharp" / "WkAccess"


def digest(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


FAULTS = [
    {
        "id": "F01", "title": "正文误拆：把每次轻击/重击都当标题",
        "target": "T03", "check": "再接续重击",
        "edits": [(
            "A11yMod/Features/Page/TransformDetail.cs",
            r'const string MovePattern = @"(?:轻击|重击)(?:<[^<>]*>|\s)*[“「『《"":：]";',
            r'const string MovePattern = @"(?:轻击|重击)"; /* injected fault */',
            1,
        ), ("A11yMod/Features/Page/TransformDetail.cs", "if (Continuation.IsMatch", "if (false && Continuation.IsMatch", 1)],
    },
    {
        "id": "F02", "title": "未解锁泄露材料：去掉未解锁短路，并允许缺料名越过解锁门槛",
        "target": "E02", "check": "实际播报整句/次数",
        "edits": [
            (
                "A11yMod/Features/Page/CraftFocusPolicy.cs",
                'if (facts.IsUnlock.Value == false) return "未解锁";',
                'if (facts.IsUnlock.Value == false) { /* injected fault: fall through to materials */ }',
                1,
            ),
            (
                "A11yMod/Features/Page/CraftFocusPolicy.cs",
                "if (!facts.IdentityConfirmed || facts.IsUnlock != true) return names;",
                "if (!facts.IdentityConfirmed) return names; /* injected fault */",
                1,
            ),
        ],
    },
    {
        "id": "F03", "title": "旧格材料串读：不等本轮 UpdateDetailActionType 完成就采用旧动作/旧成本",
        "target": "E16", "check": "未收到本轮详情完成前不报旧缺料",
        "edits": [(
            "BM/UI/EquipBuildAnnouncer.cs",
            "        var detail = ReadSelectedDetailOf(page);\n"
            "        if (detail == null || !ReferenceEquals(page, _lastFinalPage)\n"
            "            || !ReferenceEquals(detail, _lastFinalDetail)) return;\n"
            "        if (_lastFinalId != _pendingItemId || _lastFinalUid != _pendingUid) return;\n",
            "        var detail = ReadSelectedDetailOf(page);\n"
            "        if (detail == null) return; /* injected fault: accept stale action/cost before final */\n",
            1,
        )],
    },
    {
        "id": "F04", "title": "武器切换误报可铸造：共用 UIWeaponBuild 的纯更换分支也被当成锻造",
        "target": "W17", "check": "实际播报整句/次数",
        "edits": [
            (
                "BM/UI/CraftFocus.cs",
                'if (ReadBoolExact(ds, "IsInRole") == true) return true;',
                'if (false && ReadBoolExact(ds, "IsInRole") == true) return true; /* injected fault */',
                1,
            ),
            (
                "BM/UI/CraftFocus.cs",
                'return detail != null && ReadBoolExact(detail, "IsInRole") == true;',
                "return false; /* injected fault */",
                1,
            ),
            (
                "BM/UI/CraftFocus.cs",
                'if (ds == null || ReadBoolExact(ds, "IsInRole") == true) return null;',
                "if (ds == null) return null; /* injected fault */",
                1,
            ),
            (
                "BM/UI/CraftFocus.cs",
                'if (detail == null || ReadBoolExact(detail, "IsInRole") == true) return null;',
                "if (detail == null) return null; /* injected fault */",
                1,
            ),
        ],
    },
    {
        "id": "F05", "title": "停顿不幂等：识别到已有省略号还再插一次",
        "target": "T08", "check": "二次一致",
        "edits": [(
            "A11yMod/Features/Page/TransformDetail.cs",
            "if (!HasContentBefore(text!, match.Index) || EndsWithPause(text!, match.Index)) continue;",
            "if (!HasContentBefore(text!, match.Index)) continue; /* injected fault */",
            1,
        )],
    },
    {
        "id": "F06", "title": "隐藏材料行泄露：忽略 CanVisable/Visable",
        "target": "E06", "check": "实际播报整句/次数",
        "edits": [(
            "A11yMod/Features/Page/CraftFocusPolicy.cs",
            "if (row == null || !row.Visible) continue;",
            "if (row == null) continue; /* injected fault: include hidden row */",
            1,
        )],
    },
    {
        "id": "F07", "title": "数量未知当成零：把 OwnNum<0 当成已确认不足",
        "target": "E07", "check": "不猜蚕丝",
        "edits": [(
            "A11yMod/Features/Page/CraftFocusPolicy.cs",
            "if (!row.OwnNum.HasValue || row.OwnNum.Value < 0) continue;",
            "if (!row.OwnNum.HasValue) continue; /* injected fault: negative unknown is treated as shortage */",
            1,
        )],
    },
    {
        "id": "F08", "title": "普通法术误加停顿：不再限定 isTransform",
        "target": "T14", "check": "普通法术原文",
        "edits": [(
            "BM/UI/SpellBuildAnnouncer.cs",
            "if (isTransform) desc = TransformDetail.InsertMovePauses(desc);",
            "if (true) desc = TransformDetail.InsertMovePauses(desc); /* injected fault */",
            1,
        )],
    },
    {'id': 'F09', 'title': '忽略树节点', 'target': 'J01', 'check': '准确整句', 'edits': [('BM/UI/CraftFocus.cs', 'if (stack != null)', 'if (false && stack != null)', 1)]},
    {'id': 'F10', 'title': '已拥有误报缺料', 'target': 'J05', 'check': '准确整句', 'edits': [('A11yMod/Features/Page/CraftFocusPolicy.cs', 'if (facts.Action != "CostNotEnough") return null;', '', 1)]},
    {'id': 'F11', 'title': '无实例吞原名', 'target': 'J07', 'check': '准确整句', 'edits': [('BM/UI/EquipBuildAnnouncer.cs', 'cellUid == 0 || !CraftFocus.DetailUpdatesObserved', '!CraftFocus.DetailUpdatesObserved', 1)]},
    {'id': 'F12', 'title': '未知真名泄露', 'target': 'J08', 'check': '准确整句', 'edits': [('A11yMod/Features/Page/CraftFocusPolicy.cs', 'row.ShowUnknown == true', 'row.ShowUnknown != false', 1)]},
    {'id': 'F13', 'title': '正文招式误拆', 'target': 'J11', 'check': '准确整句', 'edits': [('A11yMod/Features/Page/TransformDetail.cs', 'Continuation.IsMatch', 'false && Continuation.IsMatch', 1)]},
    {'id': 'F14', 'title': '标签属性被改写', 'target': 'J12', 'check': '准确整句', 'edits': [('A11yMod/Features/Page/TransformDetail.cs', "if (text!.LastIndexOf('<', match.Index) > text.LastIndexOf('>', match.Index)) continue;", '', 1)]},
    {'id': 'F15', 'title': '无候选吞原名', 'target': 'J14', 'check': '准确整句', 'edits': [('BM/UI/WeaponBuildAnnouncer.cs', 'if (facts == null && !noCandidate) return;', 'if (facts == null) return;', 1)]},
    {'id': 'F16', 'title': '漏报铸造原料', 'target': 'S02', 'check': '铸造提示', 'edits': [('BM/UI/CraftShopFocus.cs', 'foreach (var cost in cfg.CostItem)', 'if (false) foreach (var cost in cfg.CostItem)', 1)]},
    {'id': 'F17', 'title': '葫芦误报可铸造或缺料', 'target': 'S04', 'check': '铸造提示', 'edits': [('BM/UI/CraftShopFocus.cs', 'if (slot != EquipPosition.Head', 'if (false && slot != EquipPosition.Head', 1)]},
    {'id': 'F18', 'title': '串用旧商品配方', 'target': 'S07', 'check': '铸造提示', 'edits': [('BM/UI/CraftShopFocus.cs', 'cfg == null || cfg.ItemId != itemId', 'cfg == null', 1)]},
    {'id': 'F19', 'title': '旧页面仍报材料', 'target': 'S08', 'check': '铸造提示', 'edits': [('BM/UI/CraftShopFocus.cs', ' || !ReferenceEquals(page, GSG.UIMgr?.GetStackTopUIPage())', '', 1)]},
]


def run_process(cmd: list[str], cwd: Path, log_path: Path) -> int:
    log_path.parent.mkdir(parents=True, exist_ok=True)
    with log_path.open("wb") as log:
        return subprocess.call(cmd, cwd=cwd, stdout=log, stderr=subprocess.STDOUT)


def build(stage_repo: Path, build_root: Path, log_path: Path) -> tuple[int, Path]:
    build_root.mkdir(parents=True, exist_ok=False)
    out = build_root / "out"
    cfg = build_root / "NuGet.Config"
    cfg.write_text("<configuration><packageSources><clear /></packageSources></configuration>", encoding="utf8")
    cmd = [
        "dotnet", "build", str(project), "-c", "Release", "--nologo",
        "-p:NuGetAudit=false", "-p:UseSharedCompilation=false",
        "-p:RestoreConfigFile=" + str(cfg),
        "-p:OutputPath=" + str(out) + "/",
        "-p:IntermediateOutputPath=" + str(build_root / "build") + "/",
        "-p:MSBuildProjectExtensionsPath=" + str(build_root / "restore") + "/",
        "-p:ProdRoot=" + str(stage_repo / "csharp" / "WkAccess"),
    ]
    code = run_process(cmd, tool, log_path)
    return code, out / "CraftFocusCheck.dll"


def main() -> int:
    parser = ArgumentParser()
    parser.add_argument("--evidence", required=True)
    ns = parser.parse_args()
    evidence = Path(ns.evidence)
    if not evidence.is_absolute():
        evidence = (Path.cwd() / evidence).resolve()
    evidence.mkdir(parents=True, exist_ok=False)
    from run import snapshot, ALL_IDS
    baseline = snapshot()
    round_root = tool / "obj" / ("f-" + uuid.uuid4().hex[:10])
    round_root.mkdir(parents=True)
    records = []
    all_ok = True
    for fault in FAULTS:
        fid = fault["id"]
        ev = evidence / fid
        ev.mkdir(parents=True, exist_ok=True)
        stage_repo = round_root / fid / "repo"
        stage_prod = stage_repo / "csharp" / "WkAccess"
        for rel in baseline:
            if rel.startswith("csharp/"):
                target = stage_repo / rel
                target.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(repo / rel, target)
        edit_records = []
        try:
            for rel, old, new, expected_count in fault["edits"]:
                target = stage_prod / rel
                text = target.read_text(encoding="utf-8")
                found = text.count(old)
                if found != expected_count:
                    raise RuntimeError(f"{fid} 注入定位失败 {rel}: 找到 {found} 次，预期 {expected_count}")
                target.write_text(text.replace(old, new), encoding="utf-8")
                edit_records.append({"file": "csharp/WkAccess/" + rel, "matched": found})

            code1, dll1 = build(stage_repo, round_root / fid / "build-fault", ev / "fault-build.log")
            dll1_sha = digest(dll1) if dll1.exists() else None
            if code1 != 0 or dll1_sha is None:
                raise RuntimeError(f"{fid} 故障副本应先编译成功，实际 exit={code1}")

            report1 = ev / "fault-results.json"
            code2 = run_process(
                ["dotnet", str(dll1), "--repo", str(stage_repo), "--out", str(report1), "--case", fault["target"]],
                tool, ev / "fault-run.log")
            result1 = json.loads(report1.read_text(encoding="utf-8")) if report1.exists() else None
            matched = False
            failed_checks = []
            if result1:
                for case in result1.get("cases", []):
                    if not case.get("pass"):
                        for check in case.get("checks", []):
                            if not check.get("pass"):
                                failed_checks.append(case.get("id") + ":" + check.get("label"))
                target_case = next((c for c in result1.get("cases", []) if c.get("id") == fault["target"]), None)
                if target_case and not target_case.get("pass"):
                    matched = any((not ch.get("pass")) and ch.get("label") == fault["check"]
                                  for ch in target_case.get("checks", []))

            # 从正式生产源恢复受影响的文件，重新编译并全量复跑。
            for rel, _, _, _ in fault["edits"]:
                shutil.copy2(actual_prod / rel, stage_prod / rel)
            for rel, _, _, _ in fault["edits"]:
                if (actual_prod / rel).read_bytes() != (stage_prod / rel).read_bytes():
                    raise RuntimeError(f"{fid} 恢复不一致 {rel}")
            code3, dll2 = build(stage_repo, round_root / fid / "build-restored", ev / "restored-build.log")
            dll2_sha = digest(dll2) if dll2.exists() else None
            report2 = ev / "restored-results.json"
            code4 = 4
            result2 = None
            if code3 == 0 and dll2_sha:
                code4 = run_process(
                    ["dotnet", str(dll2), "--repo", str(stage_repo), "--out", str(report2)],
                    tool, ev / "restored-run.log")
                if report2.exists():
                    result2 = json.loads(report2.read_text(encoding="utf-8"))

            ok = (code1 == 0 and code2 == 3 and matched
                  and code3 == 0 and code4 == 0 and result2 is not None
                  and result2.get("executed") == len(ALL_IDS) and result2.get("passed") == len(ALL_IDS)
                  and {x["id"] for x in result2["cases"] if x["pass"]} == ALL_IDS and baseline == snapshot() and result2.get("failed") == 0)
            all_ok &= ok
            record = {
                "id": fid,
                "title": fault["title"],
                "targetCase": fault["target"],
                "targetAssertion": fault["check"],
                "injectedEdits": edit_records,
                "faultCompileExit": code1,
                "faultDllSha256": dll1_sha,
                "faultRunExit": code2,
                "targetFailed": result1 is not None and any(
                    c.get("id") == fault["target"] and not c.get("pass") for c in result1.get("cases", [])),
                "targetAssertionFailed": matched,
                "failedChecks": failed_checks,
                "restoredFilesEqualActual": True,
                "restoredCompileExit": code3,
                "restoredDllSha256": dll2_sha,
                "restoredRunExit": code4,
                "restoredExecuted": None if result2 is None else result2.get("executed"),
                "restoredPassed": None if result2 is None else result2.get("passed"),
                "restoredFailed": None if result2 is None else result2.get("failed"),
                "ok": ok,
                "tempRepo": str(stage_repo),
                "logs": {
                    "faultBuild": f"{fid}/fault-build.log",
                    "faultRun": f"{fid}/fault-run.log",
                    "faultResults": f"{fid}/fault-results.json",
                    "restoredBuild": f"{fid}/restored-build.log",
                    "restoredRun": f"{fid}/restored-run.log",
                    "restoredResults": f"{fid}/restored-results.json",
                },
            }
        except Exception as exc:
            all_ok = False
            record = {
                "id": fid, "title": fault["title"], "targetCase": fault["target"],
                "targetAssertion": fault["check"], "ok": False, "error": str(exc),
                "injectedEdits": edit_records,
            }
        records.append(record)
        (ev / "summary.json").write_text(json.dumps(record, ensure_ascii=False, indent=2), encoding="utf-8")
        print(f"[{fid}] {'通过' if record.get('ok') else '失败'} {fault['title']} "
              f"compile={record.get('faultCompileExit')} faultExit={record.get('faultRunExit')} "
              f"targetAssertionFailed={record.get('targetAssertionFailed')} "
              f"restoreCompile={record.get('restoredCompileExit')} restoreExit={record.get('restoredRunExit')}")
    summary = {
        "tool": "CraftFocusCheck.faults",
        "timestamp": datetime.now().strftime("%Y-%m-%d %H:%M:%S"),
        "roundDir": str(round_root),
        "faultCount": len(records),
        "allOk": all_ok,
        "faults": records,
    }
    (evidence / "reverse-summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"反向故障：{sum(1 for r in records if r.get('ok'))}/{len(records)} 满足编译成功→指定断言失败(exit3)→恢复全量{len(ALL_IDS)}/{len(ALL_IDS)}(exit0)")
    return 0 if all_ok else 1


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception as exc:
        print("工具失败", exc, file=sys.stderr)
        sys.exit(4)
