"""AD659 反向故障验证：每个故障在各自独立的临时生产源码副本注入，先编译成功，再跑指定正式场景。"""
from datetime import datetime
from pathlib import Path
import argparse
import hashlib
import json
import os
import shutil
import subprocess
import sys
import uuid

tool = Path(__file__).resolve().parent
repo = tool.parents[1]
project = tool / "BrewUpgradeCheck.csproj"
from run import PROD_FILES, digest, snapshot  # noqa: E402  (同一目录的指纹清单/工具)

POLICY = "A11yMod/Features/Page/PageBrewingUpgradePolicy.cs"
READER = "BM/UI/BrewingUpgradeReader.cs"

FAULTS = [
    {
        "id": "F01",
        "title": "槽位相同时仍重复播报两次数量",
        "file": POLICY,
        "old": '        if (next.HasValue && next.Value != now)',
        "new": '        if (next.HasValue)',
        "target": "A02",
    },
    {
        "id": "F02",
        "title": "错误使用上一格的详情数据（不校验详情身份）",
        "file": READER,
        "old": '''        if (detail == null || detailItemId <= 0 || detailItemId != itemId) return false;
        if (rowUid == 0) return true;
        if (page == BrewingPageKind.HuluStrength) return detailUid == rowUid;
        return detailUid == 0 || detailUid == rowUid;''',
        "new": '''        return detail != null;''',
        "target": "D10",
    },
    {
        "id": "F03",
        "title": "忽略同物品编号下不同实例 UID",
        "file": READER,
        "old": '        if (rowUid == 0) return true;',
        "new": '        return true;',
        "target": "D03",
    },
    {
        "id": "F04",
        "title": "擅自追加材料缺口数量",
        "file": POLICY,
        "old": '        if (missing.Count > 0) return "材料不足，" + string.Join("、", missing);',
        "new": '        if (missing.Count > 0) return "材料不足，" + string.Join("、", missing) + "，还缺" + facts.Costs.Where(c => c.CanVisable && c.IsEnough == false && c.CostNum > 0 && c.OwnNum.HasValue).Sum(c => Math.Max(0, c.CostNum - (c.OwnNum ?? 0))) + "个";',
        "target": "C10",
    },
    {
        "id": "F05",
        "title": "将数据读取失败/持有数未知误判为持有数量零",
        "file": POLICY,
        "old": "            if (!cost.OwnNum.HasValue || cost.OwnNum.Value < 0) continue;",
        "new": "            cost.OwnNum ??= 0;",
        "target": "C11",
    },
    {
        "id": "F06",
        "title": "将状态限制错误判定为材料不足（丢掉 StateLimit 分支）",
        "file": POLICY,
        "old": '        if (state == "StateLimit") return "当前状态不可升阶";\n',
        "new": '',
        "target": "B10",
    },
    {
        "id": "F07",
        "title": "泄露隐藏材料名称（忽略 CanVisable）",
        "file": POLICY,
        "old": '            if (!cost.CanVisable || cost.ItemId <= 0 || cost.CostNum <= 0) continue;',
        "new": '            if (cost.ItemId <= 0 || cost.CostNum <= 0) continue;',
        "target": "C06",
    },
    {
        "id": "F08",
        "title": "在其他页面错误追加升阶状态（页面类型默认成 WineStrength）",
        "file": READER,
        "old": '                _ => BrewingPageKind.None,',
        "new": '                _ => BrewingPageKind.WineStrength,',
        "target": "D08",
    },
    {
        "id": "F09",
        "title": "在仅移动焦点时错误自动朗读泡酒物槽位",
        "file": POLICY,
        "old": '''            if (string.IsNullOrEmpty(suffix)) return originalText;
            return originalText + "，" + suffix;''',
        "new": '''            if (string.IsNullOrEmpty(suffix)) return originalText;
            var slot = WineSlotSuffix(BrewingUpgradeReader.ReadWineSlotFacts(5001));
            return originalText + "，" + suffix + (string.IsNullOrEmpty(slot) ? "" : "，" + slot);''',
        "target": "E10",
    },
    {
        "id": "F10",
        "title": "将焦点状态拆成第二次独立语音输出",
        "file": POLICY,
        "old": '''            if (string.IsNullOrEmpty(suffix)) return originalText;
            return originalText + "，" + suffix;''',
        "new": '''            if (string.IsNullOrEmpty(suffix)) return originalText;
            WkAccess.A11y.A11yTolk.Speak(suffix, interrupt: true);
            return originalText;''',
        "target": "E10",
    },
    {
        "id":"F11", "title":"忽略当前格子，继续读延迟详情", "file":READER,
        "old":'ReadMember(panel, "InnerActiveItem") ?? ReadMember(panel, "ActiveItem")',
        "new":'ReadMember(panel, "ActiveItem")', "target":"T06",
    },
    {
        "id":"F12", "title":"忽略实际可见性", "file":READER,
        "old":' && ReadBool(row, "Visable") == true', "new":"", "target":"T04",
    },
    {
        "id":"F13", "title":"忽略失效的葫芦实例", "file":READER,
        "old":"bag.GetEquipIdByUid(uid) != itemId", "new":"false", "target":"T13",
    },
    {
        "id":"F14", "title":"朗读上一件的材料", "file":"BM/UI/NpcInteractAnnouncer.cs",
        "old":"if (configured != null && !configured.Contains((cost.ItemId, cost.CostNum))) continue;",
        "new":"", "target":"T18",
    },
    {
        "id":"F15", "title":"允许读出问号材料", "file":READER,
        "old":"if (id > 0 && (showUnknown || owned == true))", "new":"if (id > 0)", "target":"T02",
    },
]


def msg(line: str) -> None:
    print(line, flush=True)


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--evidence", default="", help="关键故障日志另存目录")
    args = parser.parse_args()
    evidence = Path(args.evidence).resolve() if args.evidence else None
    if evidence:
        evidence.mkdir(parents=True, exist_ok=True)

    before = snapshot()
    run_id = datetime.now().strftime("%Y%m%d-%H%M%S") + "-" + uuid.uuid4().hex[:8]
    run_root = tool / "obj" / "faults" / run_id
    run_root.mkdir(parents=True)
    env = dict(os.environ)
    env["DOTNET_CLI_UI_LANGUAGE"] = "zh-CN"
    env["PYTHONUTF8"] = "1"
    summary = []
    all_ok = True

    for fault in FAULTS:
        fid = fault["id"]
        fault_dir = run_root / fid
        prod = fault_dir / "prod"
        for rel in PROD_FILES:
            src = repo / "csharp" / "WkAccess" / rel
            dst = prod / rel
            dst.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(src, dst)
        target = prod / fault["file"]
        text = target.read_text(encoding="utf-8")
        occurrences = text.count(fault["old"])
        if occurrences != 1:
            msg(f"{fid} 注入锚点出现 {occurrences} 次（必须恰好 1 次），拒绝把未注入当检出")
            all_ok = False
            continue
        target.write_text(text.replace(fault["old"], fault["new"], 1), encoding="utf-8", newline="")

        out = fault_dir / "out"
        cfg = fault_dir / "NuGet.Config"
        cfg.write_text("<configuration><packageSources><clear /></packageSources></configuration>", encoding="utf8")
        build_log = fault_dir / "build.log"
        build_args = [
            "dotnet", "build", str(project), "-c", "Release", "--nologo",
            "-p:NuGetAudit=false",
            "-p:RestoreConfigFile=" + str(cfg),
            "-p:UseSharedCompilation=false",
            "-p:OutputPath=" + str(out) + "/",
            "-p:IntermediateOutputPath=" + str(fault_dir / "build") + "/",
            "-p:MSBuildProjectExtensionsPath=" + str(fault_dir / "restore") + "/",
            "-p:ProdRoot=" + str(prod),
        ]
        with open(build_log, "wb") as log:
            build_code = subprocess.call(build_args, cwd=tool, stdout=log, stderr=subprocess.STDOUT, env=env)
        dll = out / "BrewUpgradeCheck.dll"
        build_ok = build_code == 0 and dll.exists()
        if not build_ok:
            msg(f"{fid} 故障版本编译失败（exit={build_code}），不算检出")
            all_ok = False
            continue

        run_log = fault_dir / "run.log"
        run_code_path = fault_dir / "run-exit.txt"
        run_args = ["dotnet", str(dll), "--repo", str(repo), "--case", fault["target"],
                    "--out", str(fault_dir / "results.json")]
        with open(run_log, "wb") as log:
            run_code = subprocess.call(run_args, cwd=tool, stdout=log, stderr=subprocess.STDOUT, env=env)
        run_code_path.write_text(str(run_code), encoding="utf8")
        run_text = run_log.read_text(encoding="utf-8", errors="replace")
        hit_lines = [line.strip() for line in run_text.splitlines()
                     if "命中断言" in line or line.startswith("[") and "失败" in line]
        detected = run_code == 3 and any(line.startswith(f"[{fault['target']}] 失败") for line in run_text.splitlines())
        assertion = "断言失败: 焦点状态被拆成多次语音" if fid == "F10" else "整句不一致：期望="
        detected = detected and ("异常/命中断言: " + assertion) in run_text
        if not detected:
            all_ok = False
        block = [f"{fid} {fault['title']}",
                 f"  注入文件：{fault['file']}  注入前/后源码拷贝：{prod}",
                 f"  故障版本编译 exit={build_code}；目标场景={fault['target']}；目标测试 exit={run_code}；检出={'是' if detected else '否'}",
                 f"  命中输出：{' ｜ '.join(hit_lines)}"]
        msg("\n".join(block))
        summary.extend(block + [""])

        if evidence:
            shutil.copy2(build_log, evidence / f"{fid}-build.log")
            shutil.copy2(run_log, evidence / f"{fid}-run.log")
            (evidence / f"{fid}-injection.txt").write_text(
                f"文件: {fault['file']}\n"+f"旧片段:\n{fault['old']}\n新片段:\n{fault['new']}\n",
                encoding="utf-8")

    # 故障临时副本不触碰正式源码：恢复正常源码后重跑完整场景。
    restored_log = (evidence / "faults-restored-full.log") if evidence else (run_root / "restored-full.log")
    with open(restored_log, "wb") as log:
        restored_code = subprocess.call([sys.executable, "-X", "utf8", str(tool / "run.py")],
                                        cwd=tool, stdout=log, stderr=subprocess.STDOUT, env=env)
    if restored_code != 0:
        all_ok = False
    restored_tail = restored_log.read_text(encoding="utf-8", errors="replace").strip().splitlines()[-2:]
    summary.append(f"恢复正常源码后完整回放 exit={restored_code}；{' / '.join(restored_tail)}")
    msg(summary[-1])

    summary_text = "\n".join(summary) + "\n"
    (run_root / "faults-summary.txt").write_text(summary_text, encoding="utf-8")
    if evidence:
        (evidence / "faults-summary.txt").write_text(summary_text, encoding="utf-8")
    # 故障注入只改了 obj 下的临时拷贝；确认正式输入指纹没被脚本动过。
    if snapshot() != before:
        msg("正式工具/源码在故障验证期间发生变化")
        all_ok = False
    return 0 if all_ok else 3


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception as exc:
        print("故障验证脚本失败", exc, file=sys.stderr)
        sys.exit(4)
