using WkAccess.A11yMod;
namespace WkAccess.A11y;

public static partial class Program
{
    // 业务末端和游戏对象由测试替身记录。输入、按键表、场景范围、存储核心与手势均直接链接正式源码。
    static void AddJointCases(List<CaseDef> list)
    {
        void Add(string id, string title, Action test)
        {
            list.Add(NCase(id, title, () => {
                BindingScene.TestPage = null;
                Prepare(true);
                Install(FourRows());
                try { test(); }
                finally { BindingScene.TestPage = null; BindingEditor.Close(); BindingInput.Stop(); }
            }, true));
        }
        long at = 10000;
        void Edit(string key, bool pad = true)
        {
            BindingEditor.Handle(key,pad,true,false,false,false,at+=30);
            BindingEditor.Handle(key,pad,false,false,false,false,at+=10);
        }
        void SelectRow(string id)
        {
            Check(BindingEditor.Open(BindingDevice.Gamepad), "editor.open", "打开真实编辑页");
            foreach(var row in BindingEditor.CurrentRows)
            {
                if (row.ActionId == id) return;
                Edit("Down");
            }
            throw new Exception(id);
        }
        void Assign(string id, string key)
        {
            SelectRow(id); Edit("A"); Edit(key);
            BindingEditor.Heartbeat(at+=600);
            Check(!BindingEditor.Capturing && ModBindingCore.EffectiveGamepadControl(id)==key,"editor.saved",id);
            Edit("B");
        }
        Add("J01","六组交接后逐个核对目录、可编辑状态与真实接收端",()=>{
            Eq(ModBindingCore.Actions.Count,54,"J01.count","目录不缺项");
            Eq(BindingEditor.GetViews(BindingDevice.Keyboard).Count,44,"J01.keys","键盘44");
            Eq(BindingEditor.GetViews(BindingDevice.Gamepad).Count,50,"J01.pad","手柄50");
            var handlers=(Dictionary<string,Func<bool,bool>>)typeof(ModBindingCore)
                .GetField("_handlers",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)!.GetValue(null)!;
            foreach (var item in ModBindingCore.Actions)
            {
                Check(BindingHold.IsContinuous(item.Id) || handlers.ContainsKey(item.Id),"J01.handler."+item.Id,"接收端");
                foreach(var device in new[]{BindingDevice.Keyboard,BindingDevice.Gamepad})
                {
                    bool pad = device == BindingDevice.Gamepad;
                    Eq(ModBindingCore.IsClaimedForDispatch(item.Id,device),item.Supports(device),"J01.claim."+device+item.Id,"认领");
                    Eq(BindingScene.PageMask(item.Id,pad)!=0,item.Supports(device),"J01.scene."+device+item.Id,"页面规则");
                }
            }
            Eq(NStore!.Values.Count,0,"J01.no-write","浏览没有写盘");
        });
        Add("J02","编辑器录入持续键后真实按住、断开、重载、清空",()=>{
            int starts=0,stops=0;
            string id=BindingHold.CameraLeft;
            BindingHold.Register(id,()=>{starts++;return true;},()=>true,()=>stops++);
            try
            {
                Assign(id,"A");
                Eq(NStore!.Values["pad."+id].ToString(),"A:Continuous","J02.disk","持续键专用枚举");
                ModBindingCore.Reload();
                RawKeyDown(EKeys.Gamepad_FaceButton_Bottom,100);
                Eq(starts,1,"J02.down","按下立即执行");
                BindingInput.Disconnect(); RawKeyUp(EKeys.Gamepad_FaceButton_Bottom,200);
                Eq(stops,1,"J02.release","断开和迟到松开合计一次");
                SelectRow(id); Edit("X"); Edit("B"); ModBindingCore.Reload();
                RawTap(EKeys.Gamepad_FaceButton_Bottom,300);
                Eq(starts,1,"J02.clear","清空后静默");
            } finally { BindingHold.Unregister(id); }
        });
        Add("J03","改绑扫怪后在导航中执行，原方向长按锁定与双击询问仍在",()=>{
            Assign("kb.scan.enemy","A");
            BindingScene.TestPage=BindingContext.World|BindingContext.Navigating;
            int scans=0,locks=0,asks=0;
            ModBindingCore.SetHandler("kb.scan.enemy",_=>{scans++;return true;});
            ModBindingCore.SetHandler("kb.lock.enemy",_=>{locks++;return true;});
            ModBindingCore.SetHandler("kb.teleport.enemy",_=>{asks++;return true;});
            RawTap(EKeys.Gamepad_DPad_Down,100);
            RawTap(EKeys.Gamepad_FaceButton_Bottom,200);
            Eq(scans,1,"J03.scan","新键只扫一次");
            RawKeyDown(EKeys.Gamepad_DPad_Down,600);
            StanceReplay.At(1100); BindingInput.Tick(false,false);
            RawKeyUp(EKeys.Gamepad_DPad_Down,1110);
            Eq(locks,1,"J03.lock","长按仍生效");
            NavMenu.EnemyLockUsable=true;
            RawTap(EKeys.Gamepad_DPad_Down,1500); RawTap(EKeys.Gamepad_DPad_Down,1700);
            Eq(asks,1,"J03.ask","双击只询问一次");
            Eq(scans,1,"J03.old","旧方向无补扫");
        });
        Add("J04","试听从LT移到Y，固定方向和返回不误触",()=>{
            Assign("kb.sound.preview","Y");
            SettingsMenu.IsOpen=true; SettingsMenu.IsSoundMenuActive=true; SettingsMenu.CanPreviewSound=true;
            int preview=SettingsMenu.Preview,moves=SettingsMenu.Moves;
            BindingInput.Tick(true,false); BindingInput.Tick(false,false);
            Eq(SettingsMenu.Preview,preview,"J04.old","LT失效");
            RawKeyDown(EKeys.Gamepad_FaceButton_Top,100);
            Eq(SettingsMenu.Preview,preview+1,"J04.new","新键按下即试听");
            RawKeyUp(EKeys.Gamepad_FaceButton_Top,200);RawTap(EKeys.Gamepad_DPad_Left,300);
            Eq(SettingsMenu.Preview,preview+1,"J04.single","不双发");
            Eq(SettingsMenu.Moves,moves+1,"J04.fixed","方向只移动一次");
            SettingsMenu.IsOpen=SettingsMenu.IsSoundMenuActive=SettingsMenu.CanPreviewSound=false;
        });
        Add("J05","披挂页Y+A两种释放顺序均只开帮助，单Y仍读详情",()=>{
            BindingScene.TestPage=BindingContext.Inventory|BindingContext.EquipMain;
            Check(ModBindingCore.SetGamepadBinding("kb.ui.help",NP("A",BindingGesture.Tap,"Y")).Ok,"J05.bind","组合可用");
            int help=0,desc=0;
            ModBindingCore.SetHandler("kb.ui.help",_=>{help++;return true;});
            ModBindingCore.SetHandler("kb.speak.itemDesc",_=>{desc++;return true;});
            var y=EKeys.Gamepad_FaceButton_Top;var a=EKeys.Gamepad_FaceButton_Bottom;
            RawKeyDown(y,100);RawKeyDown(a,110);RawKeyUp(a,120);RawKeyUp(y,130);
            RawKeyDown(y,200);RawKeyDown(a,210);RawKeyUp(y,220);
            Eq((help,desc),(2,0),"J05.first-release","修饰键先松时当场结算，不等主键松开");
            RawKeyUp(a,230);
            RawTap(y,300);
            Eq((help,desc),(2,1),"J05.only","每次只交一个接收端");
        });
        Add("J06","改绑设置键在门内仍可用，复查和确认框不串世界动作",()=>{
            Assign("kb.menu.settings","Y");
            int toggles=0;
            ModBindingCore.SetHandler("kb.menu.settings",_=>{toggles++;return true;});
            RawTap(EKeys.Gamepad_FaceButton_Top,100);
            SettingsMenu.IsOpen=true;
            RawTap(EKeys.Gamepad_FaceButton_Top,300);
            SettingsMenu.IsOpen=false; ReviewMode.IsOpen=true;
            RawTap(EKeys.Gamepad_FaceButton_Top,500);
            ReviewMode.IsOpen=false; BindingScene.TestPage=BindingContext.ConfirmPage;
            RawTap(EKeys.Gamepad_FaceButton_Top,700);
            Eq(toggles,3,"J06.fixed","三次开关，确认框不执行");
        });
        Add("J07","切换页面后第一下仍能挡旧棍式，结束连按后不保留空闲工作",()=>{
            Check(ModBindingCore.SetGamepadBinding(Heavy,NP("A")).Ok,"J07.bind","劈棍改为A三连");
            BindingScene.TestPage=BindingContext.Inventory|BindingContext.BagMain;
            RawTap(EKeys.Gamepad_FaceButton_Top,100);
            BindingScene.TestPage=BindingContext.World;
            WiredTap(0,200,220);
            Eq(NativeGame.Requests.Count,0,"J07.block","换页后第一次方向也不漏");
            BindingInput.Tick(false,false);
            StanceReplay.At(721); BindingInput.Tick(false,false);
            Check(!BindingPad.HasLiveState,"J07.idle","窗口结束不再查询");
        });
        Add("J08","持续枚举不能混入普通动作，也不能给持续转向灌入短按",()=>{
            Check(!ModBindingCore.SetGamepadBinding("kb.scan.enemy",NP("A",BindingGesture.Continuous)).Ok,"J08.plain","拒绝普通动作伪持续");
            Check(!ModBindingCore.SetGamepadBinding(BindingHold.CameraLeft,NP("A",BindingGesture.Tap)).Ok,"J08.hold","拒绝持续动作伪短按");
            NStore!.Values["pad.kb.scan.enemy"]="A:Continuous";
            ModBindingCore.Reload();
            Check(ModBindingCore.GetView("kb.scan.enemy",BindingDevice.Gamepad)?.State==BindingValueState.Corrupt,"J08.bad","重载损坏值不误执行");
        });
        Add("J09","500毫秒恰好在两次采样之间松开，仍触发一次长按",()=>{
            int count=0;
            ModBindingCore.SetHandler("kb.lock.enemy",_=>{count++;return true;});
            RawKeyDown(EKeys.Gamepad_DPad_Down,100);
            StanceReplay.At(599); BindingInput.Tick(false,false);
            Eq(count,0,"J09.early","499毫秒不提前");
            RawKeyUp(EKeys.Gamepad_DPad_Down,600);
            Eq(count,1,"J09.release","松开时已满500毫秒，不能丢");
            StanceReplay.At(632); BindingInput.Tick(false,false);
            Eq(count,1,"J09.once","下一拍不重放");
        });
        Add("J10","录入长按恰好在两次采样之间松开，与实际使用判定一致",()=>{
            SelectRow("kb.scan.enemy"); Edit("A");
            BindingEditor.Handle("A",true,true,false,false,false,at+=40);
            BindingEditor.Heartbeat(at+=499);
            BindingEditor.Handle("A",true,false,false,false,false,at+=1);
            Check(NStore!.Values.TryGetValue("pad.kb.scan.enemy",out var v) && (string)v=="A:Hold","J10.saved","长按录入不得静默丢弃");
        });
        Add("J11","试听只在声音行可用，不能保存为当前行已经固定占用的菜单键",()=>{
            const string id="kb.sound.preview";
            var up=new ModKeyChord("Up",BindingModifier.No,BindingModifier.No,BindingModifier.No);
            Eq(ModBindingCore.SetKeyboardBinding(id,up).Code,BindingResultCode.Conflict,"J11.key","键盘上键固定浏览");
            Eq(ModBindingCore.SetGamepadBinding(id,NP("A",BindingGesture.Tap)).Code,BindingResultCode.Conflict,"J11.pad","A固定确认");
            Eq(ModBindingCore.SetGamepadBinding(id,NP("Y",BindingGesture.Tap,"Left")).Code,BindingResultCode.Conflict,"J11.chord","组合也不得占固定方向键");
            Eq(ModBindingCore.EffectiveGamepadControl(id),"LT","J11.keep","拒绝后保留旧值");
        });
    }
}
