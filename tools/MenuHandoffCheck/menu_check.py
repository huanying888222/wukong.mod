"""用真实菜单方法检查 F2、F3、手柄退出及旧延时。用内存模拟游戏、焦点和语音。"""
from pathlib import Path
import sys,os,uuid,subprocess,re,hashlib
tool=Path(__file__).resolve().parent
root=tool.parents[1]/'csharp/WkAccess'
def build():
    files={}
    def read(rel):
        path=root/rel
        raw=path.read_bytes()
        files[path]=hashlib.sha256(raw).hexdigest()
        return raw.decode('utf-8-sig').replace('\r\n','\n')
    settings=read('A11yMod/SettingsMenu.cs')
    keys=read('A11yMod/KeyBindings.cs')
    gate=read('A11yMod/MenuGate.cs')
    nav=read('BM/Navigation/NavMenu.cs')
    story=read('BM/Navigation/NavMenu.StoryMenu.cs')
    pad=read('BM/Navigation/XInputPoller.cs')
    def extract(src,*names):
        out=''
        for name in names:
            matches=re.findall(r'^    (?:public |internal |private )?static void '+name+r'\([^\n]*\)\n    \{.*?^    \}',src,re.M|re.S)
            if len(matches)!=1: raise ValueError(name)
            out+=matches[0]+'\n'
        return out
    def between(src,a,b):
        if src.count(a)!=1: raise ValueError(a)
        return src[src.index(a):src.index(b,src.index(a))]
    calls=between(pad,'                    bool inputBlocked = EnvironmentScanSpeaker.IsInputPageBlocked();\n\n                    // 剧情菜单','                    // ── 当前手柄输入类型')
    source='''using System.Collections.Concurrent;
namespace WkAccess.A11yMod;
static class BindingKeyText { public static string? Short(string id, bool pad) => id == "kb.menu.settings" ? "F3" : null; }
static class BindingPrompts { public static string SettingsWhileReviewOpen() => "复查记录开着，先按 F3 关掉复查再开设置菜单"; }
static class GameState {public static bool IsInGame=true, IsBattleMainShowing=true;}
static class EnvironmentScanSpeaker {public static bool Block; public static bool IsInputPageBlocked()=>Block;}
static class GSG {public static object Context=new();}
enum EGSInputMode { GameOnly, UIOnly, UIAndGame }
class BGW_EnhancedInputMgrV2 {
    public static BGW_EnhancedInputMgrV2 Get(object o)=>new();
    public BGW_EnhancedInputMgrV2 InputModeTracker=>this;
    public static EGSInputMode Mode; public EGSInputMode InputMode=>Mode;
}
static class CgSpeaker { public static bool IsInCg=>false; }
static class ReviewMode {public static bool IsOpen; public static void Toggle()=>IsOpen=!IsOpen;}
static class MainLineChainRecorder {public static bool HandleEscape()=>false;}
static class KeyCapture { public static bool IsActive=>false; public static void Cancel(){} }
static class A11yTolk {public static void Speak(string s,bool interrupt,bool bypassSuppress)=>Program.Said.Add(s); public static bool Suppressed; }
static class A11yLog { public static void Info(string s){} public static void Warning(string s)=>throw new Exception(s); public static void Error(string s)=>throw new Exception(s); }
static class FThreading {
    public static BlockingCollection<Action> Calls=new();
    public static void RunOnGameThread(Action x)=>Calls.Add(x);
    public static Action Next()=>Calls.TryTake(out var a,3000)?a:throw new Exception("未收到投递");
}
static class RouteFollower {public static void StopIfOwner(object owner)=>throw new Exception("不应停止导航");}
static class SettingsMenu {
    static bool _open;
    static bool _soundHintSaid;
    public static bool IsOpen=>_open;
    static int _level,_groupIdx,_itemIdx,_listIdx,_actionIdx,_entryIdx;
    static object? _items,_itemsGroup,_list,_entries;
    static readonly System.Collections.Generic.List<object> _groupTrail = new() { new object() };
    static readonly System.Collections.Generic.List<int> _trailIndex = new() { 1 };
    static string CurrentText(){
        if (_groupTrail.Count!=0 || _trailIndex.Count!=0 || _items!=null || _itemsGroup!=null || _entries!=null || _list!=null ||
            (_level|_groupIdx|_itemIdx|_listIdx|_actionIdx|_entryIdx)!=0)
            throw new Exception("开门时未重置选择");
        return "模拟分组";
    }
    static void Speak(string s)=>Program.Said.Add(s);
''' + extract(settings,'Open','Toggle','Close','Stop','HandOff','StopSoundPreview')+'''
}
// AD659-04：真实 SettingsMenu 的预览收尾只转给本窄接口；旧 F2/F3 交接用例不进入提示音子组，此处仅满足编译且保持无副作用。
static class AudioDescriptionHandler { public static void StopPreview(){} public static void ResumeDescription(){} }
static class SoundMenuRuntime { public static void StopPreview(){} }
static class NavMenu {
''' + between(nav,'    public enum Mode { Idle, Selecting, TeleportConfirm }','    static NavMenu()') + '''
    static object? _storyLock,_teleportPending,_menuChapter;
    static bool _inStations;
    static int _sel,_lineSel=0,_menuCount;
    static List<string>? _lines;
    static string SpeakCurrentText()=>$"模拟站点{_sel}/{_menuCount}/{_menuChapter}";
    static bool TutorialBlocked()=>false;
    static void OpenStoryMenu()=>CurrentMode=Mode.Selecting;
    static void ExitTeleportConfirm()=>Exit("");
    static void Speak(string s)=>Program.Said.Add(s);
    public static void Prepare(Mode m){CurrentMode=m;_teleportPending=m==Mode.TeleportConfirm?new object():null;}
    public static bool Pending=>_teleportPending!=null;
''' + extract(nav,'Exit','ExitMenuOnUiOpen') + extract(story,'ExitMenuState','OnUpLongPress') + (extract(nav,'HandOffToSettings') if 'void HandOffToSettings(' in nav else '') + '''
}
static class Program {
    public static List<string> Said=new();
''' + extract(keys,'OnMenuKey','OnStoryMenuKey','OnEscapeKey') + '''
    static void TickPad(){
''' + calls + '''
    }
''' + (tool/'Cases.txt').read_text('utf8') + '\n}\n' + gate[gate.index('internal static class MenuGate'):]
    td=Path(os.environ['TEMP'])/('WkMenu'+uuid.uuid4().hex[:10])
    td.mkdir()
    (td/'Probe.cs').write_text(source,'utf8')
    (td/'Probe.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>')
    (td/'NuGet.Config').write_text('<configuration><packageSources><clear /></packageSources></configuration>')
    for path,digest in files.items():print(path.relative_to(root),digest,flush=True)
    if subprocess.call(['dotnet','build','-c','Release','--nologo','-v:q','-p:UseSharedCompilation=false','-p:NuGetAudit=false'],cwd=td):return 4
    rc=subprocess.call(['dotnet',str(td/'bin/Release/net8.0/Probe.dll')],cwd=td)
    if any(hashlib.sha256(path.read_bytes()).hexdigest()!=digest for path,digest in files.items()):return 4
    return rc
if __name__ == '__main__':
    try:
        sys.exit(build())
    except Exception as exc:
        print("工具失败", exc, file=sys.stderr)
        sys.exit(4)
