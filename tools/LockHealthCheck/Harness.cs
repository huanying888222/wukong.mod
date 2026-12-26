using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.A11yMod.Features.Control;
using WkAccess.A11yMod.Patches;
using WkAccess.BM;
using WkAccess.BM.Battle;
using WkAccess.BM.UI;

namespace LockHealthCheck;

internal enum Device { Keyboard, Gamepad }

internal sealed class Enemy
{
    internal readonly BGUCharacterCS Actor;
    internal readonly BUC_AttrContainer Attr;
    internal Enemy(string name, float hp, float max, bool dead = false, bool hostile = true)
    {
        Actor = new BGUCharacterCS { EnemyName = name, Dead = dead, IsEnemy = hostile };
        Attr = new BUC_AttrContainer { Label = name };
        Attr.SetInitial(EBGUAttrFloat.Hp, hp);
        Attr.SetInitial(EBGUAttrFloat.HpMax, max);
        Actor.ReadOnlyByType[typeof(BUC_AttrContainer)] = Attr;
    }
}

/// <summary>
/// 替身设备 + 原生锁事实回放。锁的方法名/状态机按反编译的 BGUFuncLibInput 与输入动作行为模拟；
/// 所有新功能判断仍走被链接的生产 Provider/Patch/Policy/Subscription 真实方法。
/// </summary>
internal sealed class Sim
{
    internal static Sim? Active;

    internal readonly UWorld World = new();
    internal readonly BPS_GSEventCollection Events = new();
    internal readonly LockHealthPolicy Policy = new();
    internal readonly List<Enemy> Enemies = new();
    internal readonly List<string> Timeline = new();
    internal readonly List<string> DeviceTrace = new();
    internal BGUCharacterCS Player;
    internal BUC_TargetInfoData Targets;
    internal int NativeClearSignals;
    internal bool LockSwitchAllowed = true;
    internal bool FollowLockEnabled = false; // 仅场景标签：新功能不读取跟随开关，两种取值都测。

    internal Sim(bool start = true)
    {
        NativeLockObserver.Stop();
        A11yTolk.Reset();
        A11yLog.Lines.Clear();
        GameState.IsInGame = true;
        CgSpeaker.IsInCg = false;
        WkUtils.World = World;
        BPS_EventCollectionCS.Current = Events;
        Player = NewPlayer("天命人");
        Targets = (BUC_TargetInfoData)Player.ReadOnlyByType[typeof(BUC_TargetInfoData)];
        WkUtils.Pawn = Player;
        Active = this;
        if (start) NativeLockObserver.Start(Policy);
    }

    internal void StartSession() => NativeLockObserver.Start(Policy);

    BGUCharacterCS NewPlayer(string name)
    {
        var pawn = new BGUCharacterCS { EnemyName = name };
        pawn.ReadOnlyByType[typeof(BUC_TargetInfoData)] = new BUC_TargetInfoData();
        return pawn;
    }

    internal Enemy AddEnemy(string name, float hp = 100f, float max = 100f, bool dead = false, bool hostile = true)
    {
        var e = new Enemy(name, hp, max, dead, hostile);
        Enemies.Add(e);
        return e;
    }

    internal Enemy AddSameNamedTwin(string name, float hp = 100f, float max = 100f) => AddEnemy(name, hp, max);

    internal AActor? CurrentTarget => Targets.Current.LockTargetActor;

    internal string TargetLabel()
    {
        var actor = CurrentTarget;
        return actor == null ? "无" : actor.EnemyName + "#" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(actor).ToString("X8");
    }

    internal IEnumerable<Enemy> ListenerOwners()
        => Enemies.Where(e => e.Attr.EffectiveHandlers > 0);

    internal void Mark(string label)
    {
        Timeline.Add(label + " | 目标=" + TargetLabel() + "；属性监听="
            + string.Join(",", ListenerOwners().Select(e => e.Actor.EnemyName + "×" + e.Attr.EffectiveHandlers))
            + "；目标通知=" + Targets.EffectiveHandlers + "；换角通知=" + Events.EffectiveHandlers
            + "；已发声=" + A11yTolk.Spoken.Count
            + "；绑定/退订=" + Enemies.Sum(e => e.Attr.BindCalls) + "/" + Enemies.Sum(e => e.Attr.UnbindCalls));
    }

    internal void SetTarget(AActor? actor, ELockTargetWayType way = ELockTargetWayType.Manual)
        => Targets.SetTargetInfo(new UnitLockTargetInfo { LockTargetActor = actor, LockTargetWayType = way });

    internal void ClearLock(string why = "清锁")
    {
        NativeClearSignals += 3; // Evt_ClearTargetInfo / Evt_Camera_ClearCamLock / Evt_CameraLockCleared
        SetTarget(null);
        Mark(why);
    }

    // 原生 BGUInputCameraLockTarget：手动锁着时是解锁开关；否则按选到的目标锁或清空。
    void NativeInputLock(Enemy? picked)
    {
        var cur = Targets.Current;
        if (cur.LockTargetActor != null && cur.LockTargetWayType == ELockTargetWayType.Manual)
        {
            NativeClearSignals += 3;
            SetTarget(null);
            return;
        }
        if (picked == null)
        {
            NativeClearSignals += 3;
            SetTarget(null);
            return;
        }
        SetTarget(picked.Actor, ELockTargetWayType.Manual);
    }

    // 原生 BUIAAxisCameraLockSwitchTarget → OnTrySwitchCameraLockTarget：只换到游戏真正选到的另一目标。
    void NativeInputSwitch(Enemy? picked)
    {
        if (!LockSwitchAllowed || picked == null) return;
        var cur = Targets.Current;
        if (cur.LockTargetActor == null || cur.LockTargetWayType != ELockTargetWayType.Manual) return;
        SetTarget(picked.Actor, ELockTargetWayType.Manual); // 含"同一敌人换部位"时 Actor 相同但 Info 新建
    }

    void Dispatch(Device device, bool isSwitch, Action native)
    {
        DeviceTrace.Add(device + (isSwitch ? ":SwitchTarget" : ":CameraLock"));
        NativeLockInputPatch.Prefix(out NativeLockObserver.PlayerLockAction? state);
        Exception? caught = null;
        try { native(); }
        catch (Exception ex) { caught = ex; }
        if (caught == null) NativeLockInputPatch.Postfix(state);
        Exception? replacement = NativeLockInputPatch.Finalizer(caught, state);
        if (replacement != null) throw replacement;
    }

    internal void PressLock(Device device, Enemy? picked)
        => Dispatch(device, false, () => NativeInputLock(picked));

    internal void PressSwitch(Device device, Enemy? picked)
        => Dispatch(device, true, () => NativeInputSwitch(picked));

    internal void AutoWriteManual(Enemy e)
    {
        // 游戏自己的自动选敌/回锁走 OnCameraLockTarget(Manual)，没有玩家输入动作。
        SetTarget(e.Actor, ELockTargetWayType.Manual);
    }

    internal void AutoSoftOnly(Enemy e) => SetTarget(e.Actor, ELockTargetWayType.Auto);

    internal void ProgrammaticNative(Enemy? picked)
    {
        // GameTargetLock.CallLock / FollowLock 回锁：直接调原生函数并带来源标记。
        using (NativeLockObserver.UseProgrammaticSource()) NativeInputLock(picked);
    }

    internal void NestedProgrammaticWrite(Enemy e)
    {
        using (NativeLockObserver.UseProgrammaticSource()) SetTarget(e.Actor, ELockTargetWayType.Manual);
    }

    internal void PressLockWithNestedProgrammatic(Device device, Enemy playerPick, Enemy modPick)
        => Dispatch(device, false, () =>
        {
            NativeInputLock(playerPick);
            if (ReferenceEquals(CurrentTarget, playerPick.Actor)) NestedProgrammaticWrite(modPick);
        });

    internal void ThrowFromNativeForFinalizer(Device device)
    {
        try
        {
            Dispatch(device, false, () => throw new InvalidOperationException("stub-native-action-throw"));
            throw new InvalidOperationException("expected finalizer to rethrow");
        }
        catch (InvalidOperationException ex) when (ex.Message == "stub-native-action-throw") { }
    }

    internal void EmitPawnChanged() => Events.FirePawnChanged(Player);

    internal void ReplacePlayerWithoutEvent(string name = "化身", bool destroyOld = true)
    {
        if (destroyOld) Player.IsDestroyed = true;
        Player = NewPlayer(name);
        Targets = (BUC_TargetInfoData)Player.ReadOnlyByType[typeof(BUC_TargetInfoData)];
        WkUtils.Pawn = Player;
    }

    internal void ChangeWorldCollection()
    {
        var old = Events;
        var next = new BPS_GSEventCollection();
        BPS_EventCollectionCS.Current = next;
        WkUtils.World = new UWorld();
        // readonly Events 不能在字段上换；测试只把当前控制器集合换新，Sim.Events 保留原引用供断言旧有效数。
        BPS_EventCollectionCS.Current = next;
        ReplacePlayerWithoutEvent("新地图角色", destroyOld: true);
        Events.FirePawnChanged(Player); // 旧集合的迟到通知：新会话尚未重订，应不误接旧对象。
        _newEvents = next;
    }

    BPS_GSEventCollection? _newEvents;
    internal BPS_GSEventCollection NewEvents => _newEvents ?? Events;
}

internal sealed class CaseRecord
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Passed { get; set; }
    public string Error { get; set; } = "";
    public List<string> Timeline { get; set; } = new();
    public List<string> Speech { get; set; } = new();
    public List<string> Diagnostics { get; set; } = new();
}

internal sealed class CheckFailedException : Exception
{
    public CheckFailedException(string message) : base(message) { }
}
