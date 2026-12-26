"""AD659 BrewUpgradeCheck：每次用独立 obj 构建目录编译，绑定正式源码/工具/DLL 指纹后执行。"""
from datetime import datetime
from pathlib import Path
import hashlib
import json
import subprocess
import sys
import uuid

tool = Path(__file__).resolve().parent
repo = tool.parents[1]
project = tool / "BrewUpgradeCheck.csproj"

PROD_FILES = [
    "A11yMod/ModBindingCatalog.cs",
    "A11yMod/BindingActions.cs",
    "A11yMod/KeyBindings.cs",
    "A11yMod/Patches/BUI_Button.cs",
    "BM/UI/B1WidgetExtractors.cs",
    "BM/UI/BrewingUpgradeReader.cs",
    "BM/UI/BrewingForgeCell.cs",
    "BM/UI/BagGridLocator.cs",
    "BM/UI/BagItemTracker.cs",
    "BM/UI/NpcInteractAnnouncer.cs",
    "A11yMod/Features/Page/PageBrewingUpgradePolicy.cs",
    "A11yMod/UIFocusBuffer.cs",
    "A11yMod/UIFocusSpeaker.cs",
    "A11yMod/UIFocusTracker.cs",
]


def digest(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def snapshot() -> dict:
    linked = [repo / "csharp" / "WkAccess" / rel for rel in PROD_FILES]
    tool_files = [*sorted(tool.glob("*.cs")), project, tool / "run.bat", tool / "run.py"]
    faults = tool / "faults.py"
    if faults.exists():
        tool_files.append(faults)
    files = [*linked, *tool_files]
    result = {}
    for p in files:
        if not p.exists():
            raise RuntimeError("缺少输入: " + str(p))
        key = p.relative_to(repo).as_posix()
        if key in result:
            raise ValueError("重复输入: " + key)
        result[key] = digest(p)
    return result


def main() -> int:
    all_ids = {f"{g}{i:02}" for g,n in zip("ABCDET",(12,13,11,14,11,21)) for i in range(1,n+1)}
    args_in = sys.argv[1:]
    if args_in and (len(args_in) != 2 or args_in[0] != "--case"):
        raise ValueError("只接受 --case A01,B02 形式的用例筛选")
    expected = {x.strip().upper() for x in args_in[1].split(",")} if args_in else all_ids
    if not expected or not expected <= all_ids:
        raise ValueError("包含未知场景")
    before = snapshot()
    scratch = tool / "obj"
    scratch.mkdir(exist_ok=True)
    run = scratch / ("brew-" + uuid.uuid4().hex[:12])
    run.mkdir()
    out = run / "out"
    cfg = run / "NuGet.Config"
    cfg.write_text("<configuration><packageSources><clear /></packageSources></configuration>", encoding="utf8")
    args = [
        "dotnet", "build", str(project), "-c", "Release", "--nologo",
        "-p:NuGetAudit=false",
        "-p:RestoreConfigFile=" + str(cfg),
        "-p:UseSharedCompilation=false",
        "-p:OutputPath=" + str(out) + "/",
        "-p:IntermediateOutputPath=" + str(run / "build") + "/",
        "-p:MSBuildProjectExtensionsPath=" + str(run / "restore") + "/",
        "-p:ProdRoot=" + str(repo / "csharp" / "WkAccess"),
    ]
    if subprocess.call(args, cwd=tool) or before != snapshot():
        raise RuntimeError("构建失败或输入在构建时发生变化")
    dll = out / "BrewUpgradeCheck.dll"
    if not dll.exists():
        raise RuntimeError("构建后没有找到 BrewUpgradeCheck.dll")
    assembly = digest(dll)
    stamp = datetime.now().strftime("%Y%m%d-%H%M%S") + "-" + uuid.uuid4().hex[:8]
    report = tool / "reports" / stamp
    report.mkdir(parents=True)
    manifest = dict(before)
    manifest["assembly=BrewUpgradeCheck.dll"] = assembly
    (report / "build-inputs.json").write_text(json.dumps(manifest, indent=2, ensure_ascii=False), encoding="utf8")
    run_args = ["dotnet", str(dll), "--repo", str(repo), "--out", str(report / "results.json"), *sys.argv[1:]]
    code = subprocess.call(run_args, cwd=tool)
    if code not in (0, 3) or snapshot() != before or digest(dll) != assembly:
        raise RuntimeError("用例未执行、证据无效或执行期间输入/DLL发生变化")
    results = json.loads((report / "results.json").read_text(encoding="utf8"))
    cases = results["cases"]
    if (set(c["Id"] for c in cases) != expected or len(cases) != len(expected)
            or results["executed"] != len(cases) or results["passed"] != sum(c["Pass"] for c in cases)
            or results["failed"] != len(cases)-results["passed"]
            or (code == 0) != (results["failed"] == 0)):
        raise RuntimeError("报告与实际指定的场景或退出码不一致")
    print("报告：" + str(report))
    return code


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception as exc:
        print("工具失败", exc, file=sys.stderr)
        sys.exit(4)
