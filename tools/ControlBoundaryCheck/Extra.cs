namespace WkAccess.A11y;
public static partial class Program
{
    static void Case33()
    {
        ResetAttack();
        var world = new UObject();
        var bgs = Sim.UnitInBattleCollection = new BGS_GSEventCollection();
        var bgw = Sim.GlobalCollection = new BGW_EventCollection { FailHurt=true };
        AlertGateReplay.Poll(world,10000);
        Need(AttackAlertMonitor.EventDriven && !AttackAlertMonitor.FullySubscribed,"部分订阅被当成成功");
        AlertGateReplay.Poll(world,10999);
        Need(bgw.CastAdds==1, "过早重试");
        AlertGateReplay.Poll(world,11000);
        Need(bgw.CastAdds==2, "全局预警失败未重试");
        bgw.FailHurt=false;
        AlertGateReplay.Poll(world,12999);
        Need(bgw.CastAdds==2,"第二次退避未满");
        AlertGateReplay.Poll(world,13000);
        Need(AttackAlertMonitor.FullySubscribed && bgw.CastAdds==3 && bgs.HandlerCount==1,"失败后未恢复或重复订阅");
        var next=Sim.UnitInBattleCollection=new BGS_GSEventCollection{ThrowOnAdd=true};
        AlertGateReplay.Poll(world,99999);
        Need(bgs.HandlerCount==1,"已接管仍重复对账");
        AlertGateReplay.Reset(); AlertGateReplay.Poll(world,100000);
        Need(!AttackAlertMonitor.EventDriven && bgs.HandlerCount==0,"换图后未退回补扫");
        next.ThrowOnAdd=false; AlertGateReplay.Poll(world,100001);
        Need(AttackAlertMonitor.FullySubscribed && next.HandlerCount==1,"单位事件失败应在外层下一拍继续对账");
        Print("10000 失败，10999 等待，11000 重试，12999 等待，13000 恢复，重置后重新接管");
    }
    static void Case34()
    {
        ResetInteract();
        int normal=0;
        InteractMonitor.OnInteractTextChanged += _=>normal++;
        var r=b1.ECS.EntitySharedRef.Of(MakeInteract("古树",1));
        InteractSpeaker.Init(); InteractMonitor.OnBestInteractChanged(r);
        InteractMonitor.ForceReannounce(); InteractMonitor.OnBestInteractChanged(r);
        InteractSpeaker.Stop(); InteractSpeaker.Stop(); InteractMonitor.Stop();
        InteractMonitor.Start(); InteractSpeaker.Init(); InteractSpeaker.Init();
        InteractMonitor.OnBestInteractChanged(r);
        Need(normal==2 && SpeechTexts()=="抢断:古树，调查 | 追加:古树，调查 | 抢断:古树，调查","旁听丢失或补报进入普通事件");
        Print(SpeechTexts());
    }
    static void Case35()
    {
        ResetAttack();
        var col=Sim.UnitInBattleCollection=new BGS_GSEventCollection();
        WkUtils.ControlledPawn=new APawn();
        AttackAlertMonitor.TryInit(new UObject());
        var a = new BGUCharacterCS { Name="甲", ResId=1, Address=new IntPtr(912) };
        var b = new BGUCharacterCS { Name="乙", ResId=2, Address=new IntPtr(912) };
        Sim.UnitEvents=null;
        col.RawHandler!(a,"a",1,false);
        Need(UnitSubCount()==0,"事件未就绪不能登记成功");
        Sim.UnitEvents=new BUS_GSEventCollection();
        col.RawHandler!(a,"a",1,false);
        Need(UnitSubCount()==1,"同一目标未补订");
        var entries=(System.Collections.IDictionary)UnitSubsField.GetValue(null)!;
        var first=entries.Values.Cast<object>().Single();
        col.RawHandler!(b,"b",2,false);
        Need(UnitSubCount()==1 && !ReferenceEquals(first,entries.Values.Cast<object>().Single()),"同地址新目标仍沿用旧事件");
        Print("空事件集 0，补订 1，复用地址换绑 1");
    }
}
