using System.Reflection;
namespace WkAccess.A11y;
public static partial class Program
{
    static AActor BeginFar()
    {
        ResetCamera();
        var a = MakeTarget("同名", 1500, 1500);
        EnvironmentScanner.LastSpokenEnemy = new ScanTarget { Actor = a, Name = a.Name };
        Sim.AcceptLock = false;
        GameTargetLock.LockScannedEnemy();
        Need(SeekTarget == a, "远目标没有启动转向");
        return a;
    }
    static void Case18()
    {
        foreach (var native in new[]{false,true})
        {
            var a = BeginFar();
            var b = MakeTarget("同名", 400);
            EnvironmentScanner.LastSpokenEnemy = new ScanTarget { Actor = b, Name = b.Name };
            Sim.AcceptLock = native;
            GameTargetLock.LockScannedEnemy();
            PumpCamera();
            Print($"切近目标，原生={native}，仍追 A={SeekTarget==a}，转动次数={Sim.YawInputs.Count}");
            Need(NavMenu.ForcedLockActor == b && Sim.LockedActor == (native ? b : null), "换怪后两路目标不一致或残留旧锁位");
            Need(SeekTarget == null && Sim.YawInputs.Count==0 && Sim.PitchInputs.Count==0, "新目标不转镜头时仍追旧目标");
        }

        foreach (bool pad in new[] { false, true })
        {
            ResetCamera();
            var enemy = MakeTarget("黑熊精", 600);
            EnvironmentScanner.LastSpokenEnemy = new ScanTarget { Actor = enemy, Name = enemy.Name };
            Sim.AcceptLock = true;
            GameTargetLock.LockScannedEnemy(pad);
            Need(Sim.LockedActor == enemy && NavMenu.ForcedLockActor == enemy && NavMenu.ForceLockCalls == 1,
                $"手柄={pad} 原生锁成功必须同时挂同一只怪的锁位");
            Need(Sim.Speech.Select(s => s.Text).SequenceEqual(new[] { "原生锁定成功" }), "补挂不能多念一遍锁定");
            GameTargetLock.LockScannedEnemy(!pad);
            Need(Sim.LockedActor == null && NavMenu.ForcedLockActor == null && NavMenu.UnlockEnemyCalls == 1,
                "换设备再按应解除同一只怪的两把锁");

            Sim.LockedActor = enemy;
            Sim.ManualLockFlag = true;
            int calls = Sim.LockCalls.Count;
            NavMenu.ForceLockResult = false;
            GameTargetLock.LockScannedEnemy(pad);
            Need(Sim.LockedActor == enemy && NavMenu.ForcedLockActor == null && Sim.LockCalls.Count == calls,
                "补挂失败不能把已有手动锁反向解开");
            NavMenu.ForceLockResult = true;
            GameTargetLock.LockScannedEnemy(pad);
            Need(Sim.LockedActor == enemy && NavMenu.ForcedLockActor == enemy && Sim.LockCalls.Count == calls,
                "已有手动原生锁就只补锁位");
            Print($"手柄={pad} 原生锁同步挂位、跨设备解锁、补挂失败再试通过");
        }
    }
    static void Case19()
    {
        ResetCamera();
        var old = GameFrameTick.Last!.Callback;
        CameraTurnKeys.Stop(); CameraTurnKeys.Stop(); CameraTurnKeys.Start(); CameraTurnKeys.Start();
        AutoPath.Armed = true; AutoPath.StepResult = true;
        int count = AutoPath.StepCalls.Count;
        old();
        Print("旧帧推动新导航次数=" + (AutoPath.StepCalls.Count-count));
        Need(AutoPath.StepCalls.Count==count,"重启后旧帧推动了新导航");
        PumpCamera(); Need(AutoPath.StepCalls.Count==count+1,"新帧没有接管");
    }
    static void Case20()
    {
        var a = BeginFar();
        ((APlayerController)WkUtils.PlayerController!).ControlRotation = LookAt((APawn)WkUtils.ControlledPawn!,a);
        PumpCamera();
        var retry = (Action?)typeof(CameraTurnKeys).GetField("_afterAction",BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null);
        Need(retry!=null,"未捕获原生锁重试");
        CameraTurnKeys.Stop(); CameraTurnKeys.Start();
        var calls = Sim.LockActors.Count;
        Sim.AcceptLock = true; retry!();
        Print("迟到的 A 重试新增锁请求=" + (Sim.LockActors.Count-calls));
        Need(Sim.LockActors.Count==calls,"重启后旧重试复活");
    }
    static void Case21()
    {
        ResetAttack();
        var a = Sim.GlobalCollection = new BGW_EventCollection();
        var ctx = new UObject();
        AttackAlertMonitor.TryInit(ctx); AttackAlertMonitor.TryInit(ctx);
        var old = a.RawCast;
        Need(old!=null && a.CastCount==1 && a.HurtCount==1, "A 应只有一套订阅");
        var b = Sim.GlobalCollection = new BGW_EventCollection();
        AttackAlertMonitor.TryInit(ctx);
        Print($"全局换图 A={a.CastCount}/{a.HurtCount} B={b.CastCount}/{b.HurtCount}");
        Need(a.CastCount==0 && a.HurtCount==0 && b.CastCount==1 && b.HurtCount==1,"全局事件换图未退旧订新");
        WkUtils.ControlledPawn = new APawn();
        Sim.LockedActor = WkUtils.ControlledPawn;
        var enemy = new BGUCharacterCS { Name="怪", ResId=1, Address=new IntPtr(712) };
        old!(enemy, 1);
        Need(UnitSubCount()==0,"旧图起手事件串入新图");
        b.RawCast!(enemy, 1);
        Need(UnitSubCount()==1,"新图起手不能订阅单位");
        var retained=b.RawCast;
        AttackAlertMonitor.Stop(); AttackAlertMonitor.Stop();
        AttackAlertMonitor.TryInit(ctx);
        retained!(enemy, 2);
        Need(UnitSubCount()==0,"重启后同一事件集的旧回调仍生效");
        AttackAlertMonitor.Stop();
        Need(b.CastCount==0 && b.HurtCount==0,"停止后残留全局订阅");
    }
    static void Case22()
    {
        ResetAttack();
        var ctx=new UObject();
        var b=Sim.GlobalCollection=new BGW_EventCollection{FailHurt=true};
        AttackAlertMonitor.TryInit(ctx); AttackAlertMonitor.TryInit(ctx);
        Print($"连续两次第二项失败后残留={b.CastCount}/{b.HurtCount}");
        Need(b.CastCount==0 && b.HurtCount==0,"订阅半途失败未回滚");
        b.FailHurt=false; AttackAlertMonitor.TryInit(ctx);
        Need(b.CastCount==1 && b.HurtCount==1,"重试应只留一份");
    }
    static void Case23()
    {
        ResetInteract(); InteractMonitor.Stop(); InteractMonitor.Stop();
        InteractMonitor.ForceReannounce();
        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(MakeInteract("古树",1)));
        Print("停止期间语音=" + SpeechTexts());
        Need(Sim.Speech.Count==0 && !ReannouncePending,"停止期间交互仍生效");
    }
    static void Case24()
    {
        ResetInteract(); InteractMonitor.ForceReannounce();
        var r = new b1.ECS.EntitySharedRef();
        InteractMonitor.OnBestInteractChanged(r);
        r.Target = MakeInteract("古树",1);
        InteractMonitor.OnBestInteractChanged(r); InteractMonitor.OnBestInteractChanged(r);
        Print("同一引用补齐后语音=" + SpeechTexts());
        Need(SpeechTexts()=="追加:古树，调查" && !ReannouncePending, "同引用补齐后漏报");
    }
    static void Case25()
    {
        ResetInteract(); InteractMonitor.ForceReannounce(); InteractMonitor.OnBestInteractChanged(null);
        InteractMonitor.OnBestInteractChanged(b1.ECS.EntitySharedRef.Of(MakeInteract("古树",1)));
        Print("明确离开后语音=" + SpeechTexts());
        Need(SpeechTexts()=="抢断:古树，调查","空目标后无关交互误用补报");
    }
}
