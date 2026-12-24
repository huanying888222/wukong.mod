"""Isolated one-fault builds. Only a matching failing child with exit 3 counts."""
from pathlib import Path
import json, os, shutil, subprocess, sys, uuid, tempfile
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
import check
auto='A11yMod/AutoPath.cs'
camera='A11yMod/CameraTurnKeys.cs'
nav='BM/Navigation/'
tele=nav+'TeleportHelper.cs'
log='A11yLog.Warning($"[传送] 操作#{s.Operation} 结果={result}：{reason}");'
faults=[
('T04',nav+'NavMenu.cs','                UnlockSlot(owner);','                UnlockSlot(_storyLock);','旧到达回调'),
('T05',nav+'RouteFollower.State.cs','!ReferenceEquals(_owner, owner)','!(_owner is NavMenu.NavPoint a && owner is NavMenu.NavPoint b && a.Name == b.Name)','旧 A'),
('T06',tele,log,log+'\n            s.ClearNavigation();','传送失败'),
('T07',tele,'public readonly System.Action ClearNavigation = NavMenu.CaptureTeleportCleanup();','public System.Action ClearNavigation = NavMenu.OnTeleportArrived;','旧传送清理'),
('T13',auto,'hasFreshAnchor: NavigationBeacon.HasFreshAnchor(AnchorStaleMs));','hasFreshAnchor: NavigationBeacon.HasFreshAnchor(AnchorStaleMs + 1000));','3001ms'),
('T21','A11yMod/Features/Travel/TravelAutoPathPolicy.cs','return pausedByCombat && !combatActive;', 'return false;', '脱战后外层'),
('T17','BM/SceneMonitor.cs','BagSubTabAnnouncer.OnAnyPageActivityChanged();',';', '页面通知顺序'),
('T18','BM/SceneMonitor.Polling.cs','if (run != _fallbackRun) return;', ';','旧场景检查复活'),
('T22',auto,'if (locked != null) { Exit','if (locked != null) { Resume("错误恢复"); Exit','原生锁仍在'),
('T23',auto,'if (!_enabled || !RouteFollower.IsFollowing || _holdForTab || (_paused && !_pausedByCombat)) return;', 'if (_paused) return;', '手动接管后'),
('T24',auto,'_holdLogged) = _beforeHold;','_holdLogged) = _beforeHold; _pausedByCombat = false;', '丢失战斗暂停原因'),
('T25',camera,'AutoPath.NotePlayerTurnedCamera("按了方向键");','if (AutoPath.Armed) AutoPath.NotePlayerTurnedCamera("按了方向键");','手动接管后'),
('T28',auto,'_holdLogged) = _beforeHold;','_holdLogged) = _beforeHold; _holdForTab = false;', '再次装锁失败'),
('T30',nav+'RouteFollower.State.cs','if (!_cgPaused) NavigationBeacon.ResetRoute();',';', '跨槽切换仍在跟随旧目标'),
('T31',camera,'if (!manual) { EndBurst(); return; }','if (!manual) { EndBurst(); return; } AutoPath.NotePlayerTurnedCamera("丢失焦点");','失焦的按键'),
('T32',auto,'_holdLogged) = _beforeHold;','_holdLogged) = _beforeHold; _pauseSpoke = true;', '吞掉了首次战斗提示'),
('T33',camera,'if (!RecenterEnabled)\n            {','if (!RecenterEnabled)\n            {\n                AutoPath.NotePlayerTurnedCamera("早退");','关闭的回中功能'),
('T36',nav+'NavMenu.Teleport.cs','if (!instant && SettingsMenu.IsOpen) return;', '', '设置菜单中又弹出锁定点传送确认'),
('T35',auto,'if (_holdForTab)\n        {\n            if (progressed)','if (false)\n        {\n            if (progressed)','绕过了锁怪待命'),
]
def need(ok, detail):
    if not ok:raise RuntimeError(str(detail))
def main():
    original=check.inputs()
    label='reverse-'+uuid.uuid4().hex[:10]
    repo=Path(tempfile.gettempdir())/label
    out=check.tool/'reports'/label
    out.mkdir(parents=True)
    print('证据目录',out,flush=True)
    for key in original:
        (repo/key).parent.mkdir(exist_ok=True,parents=True)
        shutil.copyfile(check.root/key,repo/key)
    tool=repo/'tools/TravelBoundaryCheck'
    def run(case,*args):
        with (out/(case+'.log')).open('wb') as log:
            return subprocess.call([sys.executable,'-X','utf8',str(tool/'check.py'),*map(str,args)],
                                   cwd=repo,stdout=log,stderr=subprocess.STDOUT)
    for i,(id,path,old,new,expected) in enumerate(faults,1):
        target=repo/'csharp/WkAccess'/path
        raw=target.read_bytes()
        data=target.read_text(encoding='utf-8-sig')
        need(data.count(old)==1,(id,path,'注入点不唯一'))
        target.write_text(data.replace(old,new),encoding='utf8')
        case=f'{i:02d}-{id}'
        res=out/(case+'.json')
        rc=run(case,'--scenario',id,'--out',res)
        target.write_bytes(raw)
        need(rc==3,(case,rc))
        row=json.loads(res.read_text(encoding='utf8'))
        need(row['Id']==id and row['Status']=='失败' and expected in row['Failure'],row['Failure'])
        print(case,'编译成功，退出 3',row['Failure'],flush=True)
    # 工具故障不得冒充行为检出。
    fake=tool/'bin/Release/net8.0/TravelBoundaryCheck.dll'
    fake.parent.mkdir(parents=True);fake.write_bytes(b'old')
    for name,rel,old,new in [
        ('missing','csharp/WkAccess/A11yMod/AutoPath.cs',None,None),
        ('broken','tools/TravelBoundaryCheck/Program.cs','public static class Program','broken source'),
        ('skipped','tools/TravelBoundaryCheck/TravelScenarios.cs','Id = "T35"','Id = "T99"'),
        ('empty','tools/TravelBoundaryCheck/TravelScenarios.cs','Run = T35','Run = _ => { }'),
        ('drift','tools/TravelBoundaryCheck/TravelScenarios.cs','spec-unused','')]:
        p=repo/rel
        raw=p.read_bytes()
        if old is None: p.unlink()
        else:
            if name=='drift':
                old='var pc = SetupAuto(result);'
                new='File.AppendAllText("csharp/WkAccess/A11yMod/AutoPath.cs"," "); '+old
            txt=p.read_text(encoding='utf8')
            need(old in txt,old)
            p.write_text(txt.replace(old,new),encoding='utf8')
        rc=run(name,'--scenario','T13' if name=='drift' else 'T35','--out',out/(name+'.json'))
        p.write_bytes(raw)
        need(rc==4 and fake.read_bytes()==b'old',(name,rc))
        print(name,'工具拒绝，退出 4',flush=True)
    a=repo/'csharp/WkAccess/A11yMod/AutoPath.cs'
    shutil.copyfile(check.root/'csharp/WkAccess/A11yMod/AutoPath.cs',a)
    need(run('clean','--all','--outdir',out/'clean')==0,'干净副本回放失败')
    need(check.inputs()==original,'原输入变化')
    print('全部检出',len(faults),'工具保护 5，恢复回放通过')
if __name__=='__main__':
    main()
