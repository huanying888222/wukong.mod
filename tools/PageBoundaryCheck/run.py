"""为每次页面回放编译独立产物，并把正式输入与实际执行的 DLL 绑定。"""
from pathlib import Path
import hashlib
import json
import subprocess
import sys
import uuid
import xml.etree.ElementTree as ET

tool = Path(__file__).resolve().parent
repo = tool.parents[1]
project = tool / "PageBoundaryCheck.csproj"


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def snapshot():
    linked = [(tool / e.attrib["Include"]).resolve(strict=True)
              for e in ET.parse(project).iter("Compile")]
    files = [*linked, *tool.glob("*.cs"), project, tool / "run.bat", tool / "run.py"]
    result = {p.relative_to(repo).as_posix(): digest(p) for p in files}
    if len(files) != len(result):
        raise ValueError("重复输入")
    return result


def main():
    before = snapshot()
    # 在 obj 子目录中隔离中间文件，SDK 不会把历史产物作为新输入。
    scratch = tool / "obj"
    scratch.mkdir(exist_ok=True)
    run = scratch / ("page-" + uuid.uuid4().hex[:12])
    run.mkdir()
    out = run / "out"
    cfg = run / "NuGet.Config"
    cfg.write_text("<configuration><packageSources><clear /></packageSources></configuration>")
    args = ["dotnet", "build", str(project), "-c", "Release", "--nologo",
            "-p:NuGetAudit=false", "-p:RestoreConfigFile=" + str(cfg),
            "-p:UseSharedCompilation=false", "-p:OutputPath=" + str(out) + "/",
            "-p:IntermediateOutputPath=" + str(run / "build") + "/",
            "-p:MSBuildProjectExtensionsPath=" + str(run / "restore") + "/"]
    if subprocess.call(args, cwd=tool) or before != snapshot():
        raise RuntimeError("构建失败或输入在构建时发生改变")
    dll = out / "PageBoundaryCheck.dll"
    sha = digest(dll)
    manifest = dict(before, assembly=sha)
    (out / "build-inputs.json").write_text(json.dumps(manifest, indent=2), encoding="utf8")
    code = subprocess.call(["dotnet", str(dll), *sys.argv[1:]], cwd=tool)
    if code not in (0, 3) or snapshot() != before or digest(dll) != sha:
        raise RuntimeError("用例未执行、证据无效或执行期间输入变化")
    return code


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception as exc:
        print("工具失败", exc, file=sys.stderr)
        sys.exit(4)
