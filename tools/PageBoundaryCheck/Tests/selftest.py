"""只对独立副本注入错误。测试流程需 Windows、Python 3 和本地 .NET 8 SDK。"""
from pathlib import Path
import json
import shutil
import subprocess
import sys
import uuid

tool = Path(__file__).resolve().parents[1]
sys.dont_write_bytecode = True
sys.path.insert(0, str(tool))
import run

original = run.snapshot()
work = tool / "obj" / ("verify-" + uuid.uuid4().hex[:8])
work.mkdir(parents=True)
summary = []


def copy(label, skip=None):
    dest = work / label
    for rel in original:
        if Path(rel).name == skip:
            continue
        target = dest / rel
        target.parent.mkdir(exist_ok=True, parents=True)
        shutil.copyfile(run.repo / rel, target)
    return dest / "tools" / tool.name


def change(d, file, old, new):
    rel, = [f for f in original if Path(f).name == file]
    p = d.parents[1] / rel
    text = p.read_text(encoding="utf-8-sig")
    if text.count(old) != 1:
        raise RuntimeError("注入位置不唯一 " + file + old)
    p.write_text(text.replace(old, new), encoding="utf8")


def check(d, label, code, pattern, scenario=None, dll=None):
    cmd = ["dotnet", str(dll)] if dll else [sys.executable, "-X", "utf8", "run.py"]
    if scenario:
        cmd.extend(["--scenario", scenario])
    result = subprocess.run(cmd, cwd=d, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    log = result.stdout.decode("utf8", "replace")
    (work / (label + ".log")).write_text(log, encoding="utf8")
    if result.returncode != code or pattern not in log:
        raise RuntimeError(f"{label} 预期 {code} {pattern} 实际 {result.returncode} {log[-400:]}")
    if code == 3:
        report, = (d / "reports").glob("*/results.json")
        data, = json.loads(report.read_text(encoding="utf8"))
        if data["Id"] != scenario or data["Status"] != "fail" or pattern not in data["Failure"]:
            raise RuntimeError("没有命中指定业务规则 " + label)
    summary.append(f"{label} {scenario or 'all'} exit={code} {pattern}")
    print(summary[-1], flush=True)


def main():
    print(work, flush=True)
    d = copy("good")
    check(d, "base", 0, "31 通过，0 失败")
    dll, = d.glob("obj/page-*/out/PageBoundaryCheck.dll")
    report, = (d / "reports").glob("*/results.json")
    old_hash = run.digest(report)
    for name in ("P99", "P16", "P18"):
        check(d, name, 4, "场景不存在或只能", name, dll)
    change(d, "BagItemTracker.cs", "public static void Clear()", "public static void Clear() /*changed*/")
    check(d, "old-dll", 4, "输入或 DLL 已变化", "P01", dll)
    change(d, "BagItemTracker.cs", "public static void Clear()", "incorrect C#")
    check(d, "build-error", 4, "构建失败", "P01")
    if old_hash != run.digest(report):
        raise RuntimeError("旧报告被改动")
    for file in ("PageGuidePopboxReader.cs", "BagItemTracker.cs"):
        check(copy("missing-"+file, file), "missing-"+file, 4, file, "P01")
    for name, old, new, msg in [
        ("duplicate", 'Id = "P31"', 'Id = "P32"', "用例编号"),
        ("no-run", 'Run = P01 }', 'Run = () => { } }', "没有执行有效断言"),
        ("stale", "def.Run!();", 'def.Run!(); File.AppendAllText("Stubs.cs", " ");', "输入或 DLL 已变化"),
        ("write", "Directory.CreateDirectory(dir);", 'throw new IOException("故障注入");', "写报告失败")]:
        dst = copy(name)
        change(dst, "Program.cs", old, new)
        check(dst, name, 4, msg, "P01")
    policy = "PageGuidePopboxPolicy.cs"
    presenter = "PageGuidePopboxPresenter.cs"
    for name, file, old, new, case, match in [
        ("F1", policy, "if (IsPlaceholder(text!))", "if (false)", "P01", "占位文本不应播报"),
        ("F2", policy, "if (string.Equals(text, _lastSeenText, StringComparison.Ordinal))", "if (false)", "P02", "同内容多入口"),
        ("F3", "PageShopCellPolicy.cs", "if (itemId != CurrentItemId || goodsId != CurrentGoodsId) return false;", "return itemId == CurrentItemId;", "P09", "同物品不同商品条目"),
        ("F4", presenter, "|| IsRetired(page)", "", "P03", "关页后旧页迟到回调"),
        ("F5", "BagItemTracker.cs", "else if (kind == PageItemFocusKind.BagItem)", "else if (kind == PageItemFocusKind.BagItem && _currentItemId == 0)", "P26", "焦点错误"),
        ("F6", presenter, "if (current != null && !ReferenceEquals(current, page))", "if (current == null || !ReferenceEquals(current, page))", "P21", "发布="),
        ("F7", "BagItemTracker.cs", "_currentSoulSkillId = 0;", "", "P27", "空槽保留"),
        ("F8", "PageBagTabPolicy.cs", "if (!_armed) return false;", "if (!_armed) { isOpen(); return false; }", "P30", "未布防仍查询"),
        ("F9", "LearnTalentAnnouncer.cs", "if (_page != null && !ReferenceEquals(page, _page)) return;", "", "P33", "旧销毁影响新页面"),
        ("F10", "PageBagTabPolicy.cs", "TotalMilliseconds > EatMaxAgeMs", "TotalMilliseconds >= EatMaxAgeMs", "P31", "600ms 边界"),
        ("F11", presenter, "if (!ReferenceEquals(Current(), page))", "if (Current() == null)", "P32", "发布=")]:
        dst = copy(name)
        change(dst, file, old, new)
        check(dst, name, 3, match, case)
    check(copy("after"), "final", 0, "31 通过，0 失败")
    if original != run.snapshot():
        raise RuntimeError("正式输入发生变化")
    out = tool / "reports" / work.name
    out.mkdir(parents=True)
    (out / "summary.txt").write_text(str(work) + "\n" + "\n".join(summary), encoding="utf8")
    print("PASS", len(summary), out)


if __name__ == "__main__":
    main()
