"""AD659 EquipChangeCheck：独立 obj 编译并绑定正式源码/工具/DLL 指纹后执行行为回放。"""
from datetime import datetime
from pathlib import Path
import hashlib
import json
import subprocess
import sys
import uuid

tool = Path(__file__).resolve().parent
repo = tool.parents[1]
project = tool / "EquipChangeCheck.csproj"

LINKED = [
    "BM/UI/CraftFocus.cs",
    "A11yMod/Features/Page/CraftFocusPolicy.cs",
    "BM/UI/WeaponBuildAnnouncer.cs",
    "A11yMod/Patches/EquipChangeResultPatch.cs",
    "A11yMod/Patches/UIWeaponBuild.cs",
    "BM/UI/EquipChangeReader.cs",
    "A11yMod/Features/Page/EquipChangePolicy.cs",
    "A11yMod/EquipChangeAnnouncer.cs",
    "A11yMod/Patches/EquipChangeResultDecoder.cs",
]
PROVENANCE = [
    "BM/UI/B1WidgetExtractors.cs",
    "ModMain.cs",

]


def digest(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def extract_entry(prod_root, dest):
    src = (prod_root/'BM/UI/B1WidgetExtractors.cs').read_text(encoding='utf-8-sig')
    start = '    static string? Extract_EquipItem(UUserWidget w)'
    end = '    static string? Extract_Interact(UUserWidget w)'
    if src.count(start)!=1 or src.count(end)!=1 or src.index(end)<=src.index(start):
        raise RuntimeError('装备入口无法唯一提取')
    body = src[src.index(start):src.index(end)]
    dest.write_text('namespace WkAccess.BM.UI; static class Extracted { public static string? Invoke(UUserWidget w) => Extract_EquipItem(w); '+body+'}',encoding='utf8')
    return digest(dest)


def snapshot(prod_root: Path) -> dict:
    result = {}
    files = [*[prod_root / rel for rel in LINKED], *[prod_root / rel for rel in PROVENANCE]]
    for path in files:
        if not path.exists():
            raise RuntimeError("缺少正式输入: " + str(path))
        key = path.relative_to(prod_root).as_posix()
        result["prod/" + key] = digest(path)
    tool_files = [*sorted(tool.glob("*.cs")), *sorted((tool/"Tests").glob("*.py")), project, tool / "run.py", tool / "run.bat"]
    for path in tool_files:
        if not path.exists():
            raise RuntimeError("缺少工具输入: " + str(path))
        key = path.relative_to(tool).as_posix()
        if "tool/" + key in result:
            raise ValueError("重复输入: " + key)
        result["tool/" + key] = digest(path)
    return result


def main() -> int:
    args_in = sys.argv[1:]
    case_arg = None
    prod_root = (repo / "csharp" / "WkAccess").resolve()
    i = 0
    while i < len(args_in):
        if args_in[i] == "--case" and i + 1 < len(args_in):
            if case_arg is not None:
                raise ValueError("--case 只能给一次")
            case_arg = args_in[i + 1]
            i += 2
        elif args_in[i] == "--prod-root" and i + 1 < len(args_in):
            prod_root = Path(args_in[i + 1]).resolve()
            i += 2
        else:
            raise ValueError("只接受 --case A01,B02 或内部 --prod-root 路径")
    requested = [x.strip().upper() for x in case_arg.split(",")] if case_arg is not None else None
    if requested is not None and (not requested or any(not x for x in requested)):
        raise ValueError("空用例筛选")

    before = snapshot(prod_root)
    scratch = tool / "obj"
    scratch.mkdir(exist_ok=True)
    run = scratch / ("equip-" + uuid.uuid4().hex[:12])
    run.mkdir()
    out = run / "out"
    cfg = run / "NuGet.Config"
    cfg.write_text("<configuration><packageSources><clear /></packageSources></configuration>", encoding="utf8")
    entry = run / "ExtractEquip.cs"
    entry_hash = extract_entry(prod_root, entry)
    build_args = [
        "dotnet", "build", str(project), "-c", "Release", "--nologo",
        "-p:NuGetAudit=false",
        "-p:RestoreConfigFile=" + str(cfg),
        "-p:UseSharedCompilation=false",
        "-p:OutputPath=" + str(out) + "/",
        "-p:IntermediateOutputPath=" + str(run / "build") + "/",
        "-p:MSBuildProjectExtensionsPath=" + str(run / "restore") + "/",
        "-p:EntrySource=" + str(entry),
        "-p:ProdRoot=" + str(prod_root),
    ]
    if subprocess.call(build_args, cwd=tool) or digest(entry)!=entry_hash or before != snapshot(prod_root):
        raise RuntimeError("构建失败或输入在构建时发生变化")
    dll = out / "EquipChangeCheck.dll"
    if not dll.exists():
        raise RuntimeError("构建后没有找到 EquipChangeCheck.dll")
    assembly = digest(dll)
    stamp = datetime.now().strftime("%Y%m%d-%H%M%S") + "-" + uuid.uuid4().hex[:8]
    report = tool / "reports" / stamp
    report.mkdir(parents=True)
    manifest = dict(before)
    manifest["generated/ExtractEquip.cs"] = entry_hash
    manifest["assembly=EquipChangeCheck.dll"] = assembly
    manifest["prodRoot"] = str(prod_root)
    (report / "build-inputs.json").write_text(json.dumps(manifest, indent=2, ensure_ascii=False), encoding="utf8")
    run_args = ["dotnet", str(dll), "--out", str(report / "results.json")]
    if case_arg is not None:
        run_args += ["--case", case_arg]
    code = subprocess.call(run_args, cwd=tool)
    if code not in (0, 3) or digest(entry)!=entry_hash or before != snapshot(prod_root) or digest(dll) != assembly:
        raise RuntimeError("用例未执行、证据无效或执行期间输入/DLL发生变化")
    results = json.loads((report / "results.json").read_text(encoding="utf8"))
    cases = results["cases"]
    ids = [c["id"] for c in cases]
    expected = set(requested) if requested is not None else {
        f"{k}{i:02}" for k,n in dict(A=14,B=13,C=12,D=8,E=19,W=10,T=21).items() for i in range(1,n+1)}
    if not cases or any(not c["checks"] or c["pass"] != all(x["pass"] for x in c["checks"]) for c in cases):
        raise RuntimeError("用例缺少断言或结果不符")
    if (len(ids) != len(set(ids)) or (expected is not None and set(ids) != expected)
            or results["executed"] != len(cases) or results["passed"] != sum(c["pass"] for c in cases)
            or results["failed"] != len(cases) - results["passed"]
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
