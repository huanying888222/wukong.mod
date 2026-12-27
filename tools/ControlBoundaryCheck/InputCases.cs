using System.Reflection;
namespace WkAccess.A11y;
public static partial class Program
{
    static BGW_EventCollection StartInput(bool fail=false)
    {
        var col = Sim.GlobalCollection = new BGW_EventCollection { FailUp=fail };
        KeyboardPoller.Start(); KeyboardPoller.Start();
        XInputPoller.Start(); XInputPoller.Start();
        return col;
    }

    static void Press(BGW_EventCollection col, FKey key)
    {
        col.Down!(new(key)); col.Down!(new(key)); col.Up!(new(key));
    }

    const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic;
    static Action CaptureTimer(string key)
    {
        var watch=typeof(XInputPoller).GetField("_"+key.ToLowerInvariant()+"Watch",Hidden)!.GetValue(null)!;
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var timer=(System.Threading.Timer)watch.GetType().GetField("_timer",flags)!.GetValue(watch)!;
        timer.Change(-1,-1);
        var check=typeof(XInputPoller).GetMethod(key+"LongTry",Hidden)!.CreateDelegate<Func<bool>>();
        return ()=>watch.GetType().GetMethod("OnTick",flags)!.Invoke(watch,new object[]{timer,check});
    }
    static bool LongPress(string key)
    {
        CaptureTimer(key)();
        return (bool)typeof(XInputPoller).GetField("_"+key.ToLowerInvariant()+"LongFired",Hidden)!.GetValue(null)!;
    }
    static void Case26()
    {
        var col=StartInput();
        Need(col.Down!.GetInvocationList().Length==2 && col.Up!.GetInvocationList().Length==2,"重复启用多订阅");
        GameWindow.Foreground=false; Press(col,EKeys.F2); GameWindow.Foreground=true;
        MenuGate.Allow=false; Press(col,EKeys.F2);
        ReviewMode.IsOpen=true; Press(col,EKeys.F2); Press(col,EKeys.F3);
        Need(!ReviewMode.IsOpen && !SettingsMenu.IsOpen && NavMenu.Events.Count==0,"失焦或菜单闸拦截失败");
        Press(col,EKeys.F3); Need(SettingsMenu.IsOpen,"F3 未且仅切换一次");
        Press(col,EKeys.F3); Need(!SettingsMenu.IsOpen,"F3 不能关闭");
        NavMenu.CurrentMode=NavMenu.Mode.Selecting; Press(col,EKeys.F2);
        NavMenu.CurrentMode=NavMenu.Mode.Idle; MenuGate.Allow=true; Press(col,EKeys.F2);
        Need(NavMenu.Events.SequenceEqual(new[]{"OnUpLongPress","OnUpLongPress"}),"F2 退出或重新进入次数不对");
        NavMenu.Events.Clear();
        col.Down!(new(EKeys.Gamepad_DPad_Up));
        var old=CaptureTimer("Up");
        PlayerAttrMenu.IsOpen=true; Need(!LongPress("Up"),"属性菜单未挡住长按");
        PlayerAttrMenu.IsOpen=false;
        old();
        Need(NavMenu.Events.Count==0,"旧长按定时器消费了新一轮");
        col.Up!(new(EKeys.Gamepad_DPad_Up));
        Need(NavMenu.Events.Count==0,"属性菜单中已作废的长按在退出后补发了操作");
        col.Down!(new(EKeys.Gamepad_DPad_Up));
        Need(LongPress("Up"),"重新按下后长按没有转交");
        col.Up!(new(EKeys.Gamepad_DPad_Up));
        Press(col,EKeys.Gamepad_DPad_Up);
        Print("上键长按后松开，再短按="+string.Join(",",NavMenu.Events));
        Need(NavMenu.Events.SequenceEqual(new[]{"OnUpLongPress","UpShort"}),"长按冒出短按或下次短按丢失");
    }
    static void Case27()
    {
        var col=StartInput();
        Press(col,EKeys.J); Press(col,EKeys.J);
        Print($"按住键两轮，按下={KeyTable.Downs}，松开={KeyTable.Ups}");
        Need(KeyTable.Downs==2 && KeyTable.Ups==2,"第二轮松开被吞");
    }
    static void Case28()
    {
        var col=StartInput();
        var old=col.Down!;
        var queue=FThreading.Queue=new List<Action>();
        Press(col,EKeys.F2);
        FThreading.Queue=null;
        Need(queue.Count==1,"未截到排队的 F2");
        KeyboardPoller.Stop(); KeyboardPoller.Start();
        queue.Single()(); old(new(EKeys.F2));
        Print("旧键盘动作生效次数="+NavMenu.Events.Count);
        Need(NavMenu.Events.Count==0,"上一轮按键影响新菜单");
        Press(col,EKeys.F2); Need(NavMenu.Events.Count==1,"新键盘动作没有生效");
    }
    static void Case29()
    {
        var col=StartInput();
        var down=col.Down!; var up=col.Up!;
        var b=Sim.GlobalCollection=new BGW_EventCollection{FailUp=true};
        XInputPoller.TryInitKeyEvents(new UObject()); XInputPoller.TryInitKeyEvents(new UObject());
        Print("手柄第二个订阅失败后残留="+(b.Down?.GetInvocationList().Length??0));
        Need(b.Down==null && !XInputPoller.Subscribed,"手柄订阅未回滚");
        b.FailUp=false; XInputPoller.TryInitKeyEvents(new UObject());
        down(new(EKeys.Gamepad_DPad_Up)); up(new(EKeys.Gamepad_DPad_Up));
        Need(NavMenu.Events.Count==0,"旧手柄事件进入新场");
        Press(b,EKeys.Gamepad_DPad_Up); Need(NavMenu.Events.SequenceEqual(new[]{"UpShort"}),"新手柄事件没有恰好一次");
    }
    static Action GetUnlock(BGW_EventCollection col)
    {
        col.Down!(new(EKeys.Gamepad_RightThumbstick));
        var q=FThreading.Queue=new List<Action>();
        Need(LongPress("R3"),"R3 未转交");
        col.Up!(new(EKeys.Gamepad_RightThumbstick));
        FThreading.Queue=null;
        Need(q.Count==1,"长按 R3 必须只投递一次");
        return q.Single();
    }
    static void Case30()
    {
        BeginFar();
        var col=StartInput();
        var old=GetUnlock(col);
        var keys=FThreading.Queue=new List<Action>();
        Press(col,EKeys.Unlock); FThreading.Queue=null;
        Need(keys.Count==1,"键盘全解没有登记");
        var b=MakeTarget("同名",2500);
        EnvironmentScanner.LastSpokenEnemy=new ScanTarget{Actor=b,Name=b.Name};
        GameTargetLock.LockScannedEnemy();
        Need(SeekTarget==b,"B 未进入转向");
        old();
        keys.Single()();
        Print("B 之后旧 R3 和键盘全解转交次数="+NavMenu.Events.Count);
        Need(NavMenu.Events.Count==0 && SeekTarget==b,"旧 R3 请求仍提交全解");
        GetUnlock(col)();
        Need(NavMenu.Events.SequenceEqual(new[]{"UnlockAll"}),"本轮全解失败");
        var late=GetUnlock(col);
        XInputPoller.Stop(); XInputPoller.Start(); late();
        Need(NavMenu.Events.Count==1,"重启后投递旧全解");
        Press(col,EKeys.Unlock);
        Need(NavMenu.Events.Count==2,"当前键盘全解也被错误拦截");
    }
    static void Case31()
    {
        var col=StartInput();
        var field=typeof(XInputPoller).GetField("_r3ReleasedAt",Hidden)!;
        Press(col,EKeys.Gamepad_RightThumbstick);
        Need((long)field.GetValue(null)!=0,"R3 没有记住第一次松开");
        XInputPoller.Stop(); XInputPoller.Stop(); XInputPoller.Start();
        Print("旧双击记录残留="+((long)field.GetValue(null)!=0));
        Need((long)field.GetValue(null)==0,"重启仍保留上一次松开时间");
    }
    static void Case32()
    {
        var col=StartInput();
        var b=Sim.GlobalCollection=new BGW_EventCollection{FailUp=true};
        KeyboardPoller.TryInit(new UObject()); KeyboardPoller.TryInit(new UObject());
        Print("键盘第二个订阅失败后残留="+(b.Down?.GetInvocationList().Length??0));
        Need(!KeyboardPoller.Subscribed && b.Down==null,"键盘订阅未回滚");
        b.FailUp=false; KeyboardPoller.TryInit(new UObject()); Press(b,EKeys.F2);
        Need(NavMenu.Events.Count==1 && col.Down!.GetInvocationList().Length==1,"订阅恢复或旁听错误");
    }
}
