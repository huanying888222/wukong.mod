"""Build from current sources only. One isolated compilation per invocation."""
from pathlib import Path
import hashlib, os, subprocess, sys, tempfile, uuid, re, json
tool = Path(__file__).resolve().parent
root = tool.parents[1]
mod = root/'csharp/WkAccess'
project = tool/'TravelBoundaryCheck.csproj'
extras = ['BM/Navigation/NavigationBeacon.cs', 'A11yMod/CameraTurnKeys.cs',
          'BM/SceneMonitor.cs', 'BM/SceneMonitor.Polling.cs', 'bundled-paths.json', 'bundled-narrow.json']

def inputs():
    links = re.findall(r'Include="\$\(ModRoot\)\\([^"]+)"',project.read_text(encoding='utf-8-sig'))
    files = [mod/path for path in links + extras]
    files.extend(p for p in tool.rglob('*') if p.is_file() and p.suffix in {'.py','.bat','.ps1','.csproj','.cs'}
                 and not {'obj','bin','reports','__pycache__'}.intersection(p.relative_to(tool).parts))
    return {p.relative_to(root).as_posix():hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(files)}

def source(path):
    return (mod/path).read_text(encoding='utf-8-sig')
def method(file,signature):
    text=source(file)
    if text.count('    '+signature+'\n')!=1: raise ValueError(signature)
    start=text.index('    '+signature+'\n')
    return text[start:text.index('\n    }',start)+6]

def prepare(build, before):
    camera = source(extras[1])
    device = '    [DllImport("user32.dll")]\n    static extern short GetAsyncKeyState(int vKey);'
    if camera.count(device)==1:
        camera=camera.replace(device,'    static int GetAsyncKeyState(int vKey) => CameraDevice.Key == vKey ? 0x8000 : 0;')
    elif 'ControlCameraInput.IsKeyDown(vk)' not in camera: raise ValueError('未知镜头设备入口')
    if 'DllImport' in camera: raise ValueError('测试禁止调用原生设备')
    (build/'Camera.cs').write_text(camera,encoding='utf8')
    (build/'Beacon.cs').write_text('using DateTime = WkAccess.TravelBoundaryCheck.BeaconClock;\n'+source(extras[0]),encoding='utf8')
    page = method(extras[2],'static void OnEvtUIActived(int pageId, bool active)')
    stop = method(extras[2],'public static void Stop()')
    timer = method(extras[3],'public static void StartFallbackTimer()')
    (build/'Scene.cs').write_text('using Environment = System.Environment;\nnamespace WkAccess.TravelBoundaryCheck;\ninternal static partial class SceneProbe {\n'+page+'\n'+stop+'\n'+timer+'\n}',encoding='utf8')
    (build/'Sources.json').write_text(json.dumps(before,indent=2),encoding='utf8')

def main(args):
    before=inputs()
    unique='Travel-'+uuid.uuid4().hex[:10]
    build=Path(tempfile.gettempdir())/unique
    build.mkdir()
    prepare(build,before)
    cfg=build/'NuGet.Config'
    cfg.write_text('<configuration><packageSources><clear /></packageSources></configuration>')
    cmd=['dotnet','build',str(project),'-c','Release','--nologo','-v','minimal',
         '-p:RestoreConfigFile='+str(cfg),'-p:UseSharedCompilation=false','-p:NuGetAudit=false',
         '-p:BaseIntermediateOutputPath='+str(build/'obj')+'/', '-p:OutputPath='+str(build/'out')+'/',
         '-p:AppendTargetFrameworkToOutputPath=false','-p:TravelGenerated='+str(build),'-p:ModRoot='+str(mod)]
    dll=build/'out/TravelBoundaryCheck.dll'
    try:
        if subprocess.call(cmd,cwd=root) or not dll.is_file() or inputs()!=before: return 4
        result=subprocess.call(['dotnet',str(dll)]+(args or ['--all']),cwd=root)
        if inputs()!=before or result not in (0,3):return 4
        return result
    finally:
        import shutil
        if build.resolve().parent==Path(tempfile.gettempdir()).resolve() and build.name==unique:
            shutil.rmtree(build)
if __name__=='__main__':
    try: sys.exit(main(sys.argv[1:]))
    except Exception as error:
        print('TravelBoundaryCheck 工具失败',error,file=sys.stderr)
        sys.exit(4)
