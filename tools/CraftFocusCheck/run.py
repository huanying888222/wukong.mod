"""AD659 CraftFocusCheck：独立构建目录编译，绑定实际链接源码与执行 DLL 后回放。"""
from datetime import datetime
from pathlib import Path
import hashlib
import json
import subprocess
import sys
import uuid
import xml.etree.ElementTree as ET

tool = Path(__file__).resolve().parent
repo = tool.parents[1]
project = tool / "CraftFocusCheck.csproj"
prod = repo / "csharp" / "WkAccess"

ALL_IDS = (
    {f"T{i:02}" for i in range(1, 16)}
    | {f"E{i:02}" for i in range(1, 24)}
    | {f"W{i:02}" for i in range(1, 20)}
    | {f"S{i:02}" for i in range(1, 11)}
    | {f"J{i:02}" for i in range(1, 15)}
    | {f"I{i:02}" for i in range(1, 6)}
)


def digest(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def linked_prod() -> list[Path]:
    result = []
    for node in ET.parse(project).iter("Compile"):
        inc = node.attrib["Include"]
        if "$(ProdRoot)" not in inc:
            continue
        parts = inc.split("\\")
        # Compile Include 的第一段是 $(ProdRoot)；其后是 WkAccess 相对路径。
        result.append(prod.joinpath(*parts[1:]))
    return result


def tool_files() -> list[Path]:
    files = sorted(tool.glob("*.cs"))
    required = {"EquipCases.cs", "Fakes.cs", "Program.cs", "ShopCases.cs", "Stubs.cs", "TeacherCases.cs",
                "TransformCases.cs", "WeaponCases.cs", "WiringCases.cs"}
    if {p.name for p in files} != required:
        raise RuntimeError("工具输入清单变化")
    for name in ("CraftFocusCheck.csproj", "run.py", "run.bat", "faults.py", "README.md"):
        p = tool / name
        files.append(p)
    return files


def snapshot() -> dict[str, str]:
    files = [*linked_prod(), prod / "A11yMod/KeyBindings.cs", prod / "BM/UI/ShopAnnouncer.cs", *tool_files()]
    result: dict[str, str] = {}
    for path in files:
        if not path.is_file():
            raise RuntimeError("缺少输入: " + str(path))
        key = path.relative_to(repo).as_posix()
        if key in result:
            raise ValueError("重复输入: " + key)
        result[key] = digest(path)
    return result


def main() -> int:
    args_in = sys.argv[1:]
    if args_in and (len(args_in) != 2 or args_in[0] != "--case"):
        raise ValueError("只接受 --case T01,E02,W01,I01 形式的用例筛选")
    expected = {x.strip().upper() for x in args_in[1].split(",")} if args_in else ALL_IDS
    if not expected or not expected <= ALL_IDS:
        raise ValueError("包含未知场景")
    if args_in and len(args_in[1].split(",")) != len(expected):
        raise ValueError("场景编号重复")
    before = snapshot()
    scratch = tool / "obj"
    scratch.mkdir(exist_ok=True)
    run = scratch / ("craft-" + uuid.uuid4().hex[:12])
    run.mkdir()
    out = run / "out"
    cfg = run / "NuGet.Config"
    cfg.write_text("<configuration><packageSources><clear /></packageSources></configuration>", encoding="utf8")
    args = [
        "dotnet", "build", str(project), "-c", "Release", "--nologo",
        "-p:NuGetAudit=false", "-p:UseSharedCompilation=false",
        "-p:RestoreConfigFile=" + str(cfg),
        "-p:OutputPath=" + str(out) + "/",
        "-p:IntermediateOutputPath=" + str(run / "build") + "/",
        "-p:MSBuildProjectExtensionsPath=" + str(run / "restore") + "/",
        "-p:ProdRoot=" + str(prod),
    ]
    if subprocess.call(args, cwd=tool) or before != snapshot():
        raise RuntimeError("构建失败或输入在构建时发生改变")
    dll = out / "CraftFocusCheck.dll"
    if not dll.exists():
        raise RuntimeError("构建后没有找到 CraftFocusCheck.dll")
    assembly = digest(dll)
    stamp = datetime.now().strftime("%Y%m%d-%H%M%S") + "-" + uuid.uuid4().hex[:8]
    report = tool / "reports" / stamp
    report.mkdir(parents=True)
    manifest = dict(before)
    manifest["assembly=CraftFocusCheck.dll"] = assembly
    (report / "build-inputs.json").write_text(json.dumps(manifest, indent=2, ensure_ascii=False), encoding="utf8")
    run_args = ["dotnet", str(dll), "--repo", str(repo), "--out", str(report / "results.json"), *args_in]
    code = subprocess.call(run_args, cwd=tool)
    if code not in (0, 3) or snapshot() != before or digest(dll) != assembly:
        raise RuntimeError("用例未执行、证据无效或执行期间输入/DLL发生变化")
    results = json.loads((report / "results.json").read_text(encoding="utf8"))
    cases = results["cases"]
    if (any(not c["checks"] or c["pass"] != all(a["pass"] for a in c["checks"]) for c in cases)
            or set(c["id"] for c in cases) != expected or len(cases) != len(expected)
            or results["executed"] != len(cases) or results["passed"] != sum(c["pass"] for c in cases)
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
