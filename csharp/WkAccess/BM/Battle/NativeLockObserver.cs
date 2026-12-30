using System.Threading;
using b1.EventDelDefine;
using WkAccess.A11y;
using WkAccess.A11y.UE;
using WkAccess.BM.Navigation;
using WkAccess.BM.UI;

namespace WkAccess.BM.Battle;

/// <summary>BM 只上报事实；A11yMod 实现本接口决定句子、档位和去重。</summary>
internal interface ILockHealthRules
{
    void Reset();
    void AnnounceLocked(string? name);
    void BeginBinding(object target);
    void Baseline(object target, float hp, float max);
    bool Observe(object target, string? name, float hp, float max);
    void Forget(object target);
}

/// <summary>
/// AD659 48/49 的唯一游戏事实入口。不扫描、不读键、不轮询：
/// 48 的“谁触发”由原生输入动作入口包住（键盘/手柄均汇入同一动作），退出时只比较这次动作前后的实际目标；
/// 49 只订当前玩家的 BUC_TargetInfoData.OnTargetInfoChg，并在当前目标变化时先退旧属性通知再订新目标。
/// MOD 直接调原生入口用 <see cref="UseProgrammaticSource"/> 标源；调用计数变化会否决期间玩家动作的归属，
/// 所以嵌套调用/迟到回调不会被算到玩家键上。
/// </summary>
internal static class NativeLockObserver
{
    internal static event Action<AActor?, AActor?>? LockChanged;
    internal static event Action<AActor, float, float>? HealthChanged;
    static Session? _current;
    static int _generation;
    static long _programmaticEpoch;
    [ThreadStatic] static int _programmaticDepth;

    internal static void OnSceneReady()
    {
        try { _current?.RefreshPlayer(); }
        catch (Exception ex) { A11yLog.Warning("[锁敌血量] 角色就绪处理异常: " + ex.GetType().Name); }
    }

    internal static void OnLeaving()
    {
        try { _current?.LeaveScene(); }
        catch (Exception ex) { A11yLog.Warning("[锁敌血量] 离场解绑异常: " + ex.GetType().Name); }
    }

    internal sealed class PlayerLockAction
    {
        internal readonly Session Owner;
        internal readonly long ProgrammaticEpoch;
        internal readonly long CompletedAtStart;
        internal readonly AActor? Player;
        internal readonly AActor? BeforeActor;
        internal bool Completed;

        internal PlayerLockAction(Session owner, long epoch, long completedAtStart, AActor? player, AActor? before)
        {
            Owner = owner;
            ProgrammaticEpoch = epoch;
            CompletedAtStart = completedAtStart;
            Player = player;
            BeforeActor = before;
        }
    }

    /// <summary>只作来源隔离标记；递增的 epoch 比布尔标志可靠，嵌套与被撤销的外层动作都不会误归属。</summary>
    internal readonly struct ProgrammaticSourceScope : IDisposable
    {
        public void Dispose() { if (_programmaticDepth > 0) _programmaticDepth--; }
    }

    internal static ProgrammaticSourceScope UseProgrammaticSource()
    {
        Interlocked.Increment(ref _programmaticEpoch);
        _programmaticDepth++;
        OnSceneReady(); // 首次由 MOD 发起锁定时，角色可能刚才才就绪。
        return default;
    }

    internal static void Start(ILockHealthRules rules)
    {
        if (rules == null) return;
        Stop();
        var session = new Session(Interlocked.Increment(ref _generation), rules);
        _current = session;
        try { session.Start(); }
        catch (Exception ex) { A11yLog.Warning("[锁敌血量] 启动异常: " + ex.GetType().Name); }
    }

    /// <summary>先关活门/属性订阅，再拆玩家与换角订阅，最后清策略历史；重复调用安全。</summary>
    internal static void Stop()
    {
        var old = _current;
        _current = null;
        Interlocked.Increment(ref _generation);
        if (old != null) old.Dispose();
    }

    internal static PlayerLockAction? BeginPlayerLockAction()
    {
        var session = _current;
        try { return session == null ? null : session.BeginPlayerAction(); }
        catch (Exception ex)
        {
            A11yLog.Warning("[锁敌血量] 原生锁敌前缀异常: " + ex.GetType().Name);
            return null;
        }
    }

    internal static void CompletePlayerLockAction(PlayerLockAction? action)
    {
        if (action == null || action.Completed) return;
        action.Completed = true;
        try { action.Owner.CompletePlayerAction(action); }
        catch (Exception ex) { A11yLog.Warning("[锁敌血量] 原生锁敌完成后处理异常: " + ex.GetType().Name); }
    }

    /// <summary>原生动作抛错或未进入后缀时只撤销这次归属，不改变任何锁或血量订阅。</summary>
    internal static void CancelPlayerLockAction(PlayerLockAction? action)
    {
        if (action != null) action.Completed = true;
    }

    internal sealed class Session
    {
        readonly int _generation;
        readonly ILockHealthRules _rules;
        bool _active = true;
        AActor? _player;
        BUC_TargetInfoData? _targetInfo;
        Action<UnitLockTargetInfo, UnitLockTargetInfo>? _onTargetInfoChanged;
        BPS_GSEventCollection? _pawnEvents;
        Del_Param_APawn? _onPawnChanged;
        AActor? _observedTarget;
        LockedEnemyHealthSubscription? _health;
        long _completedActions;

        internal Session(int generation, ILockHealthRules rules)
        {
            _generation = generation;
            _rules = rules;
        }

        bool IsCurrent => _active && _generation == NativeLockObserver.CurrentGeneration && ReferenceEquals(NativeLockObserver.CurrentSession, this);

        internal void Start()
        {
            RefreshPlayer();
            A11yLog.Info("[锁敌血量] 原生锁定观察已启动（事件驱动，无轮询/定时器）");
        }

        internal void Dispose()
        {
            if (!_active) return;
            _active = false; // 先作废本会话，随后任何迟到属性回调/旧目标事件都只能静默返回。
            var health = _health;
            _health = null;
            _observedTarget = null;
            if (health != null) health.Unbind();
            UnsubscribeTargetInfo();
            UnsubscribePawnEvents();
            _player = null;
            _completedActions = 0;
            _rules.Reset();
        }

        internal void LeaveScene()
        {
            if (!IsCurrent) return;
            _completedActions++;
            SwitchPlayer(null);
            UnsubscribePawnEvents();
        }

        internal PlayerLockAction? BeginPlayerAction()
        {
            if (!SceneMonitor.WorldReady || !IsCurrent || _programmaticDepth != 0) return null;
            RefreshPlayer();
            var player = _player;
            // 软目标尚未真正锁上。读不到前态则放弃归因，避免把读取异常当成首次锁定。
            if (player == null) return null;
            var info = BGUFunctionLibraryCS.BGUGetTargetInfo(player);
            var before = info != null && info.IsValidManualTargetInfo() ? info.LockTargetActor : null;
            return new PlayerLockAction(this, Volatile.Read(ref _programmaticEpoch), _completedActions, player, before);
        }

        internal void CompletePlayerAction(PlayerLockAction action)
        {
            if (!IsCurrent || !ReferenceEquals(action.Owner, this)) return;
            bool nestedCompleted = _completedActions != action.CompletedAtStart;
            _completedActions++;
            if (nestedCompleted) return; // 同一次原生入口的内层已处理，外层不重复报。
            if (Volatile.Read(ref _programmaticEpoch) != action.ProgrammaticEpoch) return;
            var player = action.Player;
            if (player == null || !ReferenceEquals(_player, player) || player.IsDestroyed) return;
            var after = ReadLockedEnemy(player);
            if (ReferenceEquals(after, action.BeforeActor)) return;
            if (!GameState.IsInGame || CgSpeaker.IsInCg) return;
            if (after == null)
            {
                FollowLock.CancelManual(action.BeforeActor);
                A11yTolk.Speak(global::WkAccess.A11yMod.CombatText.Labels["lock.cancel"], interrupt: true);
                return;
            }
            _rules.AnnounceLocked(ResolveName(after));
        }

        internal void RefreshPlayer()
        {
            if (!SceneMonitor.WorldReady || !IsCurrent) return;
            EnsurePawnEvents();
            AActor? pawn;
            try { pawn = WkUtils.GetControlledPawn() as AActor; }
            catch { pawn = null; }
            if (pawn != null && pawn.IsDestroyed) pawn = null;
            if (!ReferenceEquals(pawn, _player)) SwitchPlayer(pawn);
            else if (pawn != null)
            {
                if (_targetInfo == null) SubscribeTargetInfo();
                SynchronizeTarget(true);
            }
        }

        void SwitchPlayer(AActor? pawn)
        {
            if (!IsCurrent) return;
            var oldTarget = _observedTarget;
            if (SceneMonitor.WorldReady && oldTarget != null && !IsAliveEnemy(oldTarget)) _rules.Forget(oldTarget);
            DetachHealth();
            _observedTarget = null;
            UnsubscribeTargetInfo();
            _player = pawn;
            LockChanged?.Invoke(pawn, null);
            if (pawn == null) return;
            SubscribeTargetInfo();
            SynchronizeTarget(true);
        }

        void EnsurePawnEvents()
        {
            if (!IsCurrent) return;
            BPS_GSEventCollection? events = null;
            Del_Param_APawn? handler = null;
            try
            {
                var world = WkUtils.GetWorld();
                if (world == null) return;
                events = BPS_EventCollectionCS.GetLocal(world);
                if (events == null) return;
                if (ReferenceEquals(events, _pawnEvents)) return;
                UnsubscribePawnEvents(); // 世界/控制器换了事件集：退旧集后再在新集上重订。
                handler = pawn =>
                {
                    if (ReferenceEquals(handler, _onPawnChanged)) OnGamePawnChanged(pawn);
                };
                _pawnEvents = events;
                _onPawnChanged = handler;
                events.Evt_BPS_OnControlledPawnChange += handler;
            }
            catch (Exception ex)
            {
                if (events != null && handler != null)
                {
                    try { events.Evt_BPS_OnControlledPawnChange -= handler; } catch { }
                }
                _pawnEvents = null;
                _onPawnChanged = null;
                A11yLog.Warning("[锁敌血量] 换角色事件订阅失败，等下一次真实输入/目标事件重试: " + ex.GetType().Name);
            }
        }

        void UnsubscribePawnEvents()
        {
            var events = _pawnEvents;
            var handler = _onPawnChanged;
            _pawnEvents = null;
            _onPawnChanged = null;
            if (events != null && handler != null)
            {
                try { events.Evt_BPS_OnControlledPawnChange -= handler; }
                catch (Exception ex) { A11yLog.Warning("[锁敌血量] 换角色事件退订失败: " + ex.GetType().Name); }
            }
        }

        void SubscribeTargetInfo()
        {
            if (!IsCurrent || _player == null || _targetInfo != null) return;
            BUC_TargetInfoData? data = null;
            Action<UnitLockTargetInfo, UnitLockTargetInfo>? handler = null;
            try
            {
                data = BGU_DataUtil.GetReadOnlyData<BUC_TargetInfoData>(_player);
                if (data == null)
                {
                    A11yLog.Warning("[锁敌血量] 当前玩家没有目标数据，等下一次真实输入/换角事件重试");
                    return;
                }
                handler = (before, after) =>
                {
                    if (ReferenceEquals(handler, _onTargetInfoChanged)) OnTargetInfoChanged(before, after);
                };
                _targetInfo = data;
                _onTargetInfoChanged = handler;
                data.OnTargetInfoChg += handler;
            }
            catch (Exception ex)
            {
                if (data != null && handler != null)
                {
                    try { data.OnTargetInfoChg -= handler; } catch { }
                }
                _targetInfo = null;
                _onTargetInfoChanged = null;
                A11yLog.Warning("[锁敌血量] 目标变化事件订阅失败，等下一次真实输入/换角事件重试: " + ex.GetType().Name);
            }
        }

        void UnsubscribeTargetInfo()
        {
            var data = _targetInfo;
            var handler = _onTargetInfoChanged;
            _targetInfo = null;
            _onTargetInfoChanged = null;
            if (data != null && handler != null)
            {
                try { data.OnTargetInfoChg -= handler; }
                catch (Exception ex) { A11yLog.Warning("[锁敌血量] 目标变化事件退订失败: " + ex.GetType().Name); }
            }
        }

        void OnGamePawnChanged(APawn pawn)
        {
            if (!IsCurrent) return;
            try
            {
                // 通知可能是旧角色迟到或失去控制，以当前实际受控角色为准。
                RefreshPlayer();
            }
            catch (Exception ex) { A11yLog.Warning("[锁敌血量] 换角色事件处理异常: " + ex.GetType().Name); }
        }

        void OnTargetInfoChanged(UnitLockTargetInfo oldInfo, UnitLockTargetInfo newInfo)
        {
            if (!IsCurrent) return;
            try { SynchronizeTarget(true); }
            catch (Exception ex) { A11yLog.Warning("[锁敌血量] 目标变化处理异常: " + ex.GetType().Name); }
        }

        /// <summary>唯一把“实际有效目标”变成“至多一份属性监听”的地方；每次先退旧，才可能订新。</summary>
        void SynchronizeTarget(bool allowBind)
        {
            if (!SceneMonitor.WorldReady || !IsCurrent) return;
            var wanted = ReadLockedEnemy(_player);
            if (!ReferenceEquals(wanted, _observedTarget))
            {
                var old = _observedTarget;
                if (old != null && !IsAliveEnemy(old)) _rules.Forget(old);
                DetachHealth();
                _observedTarget = wanted;
                LockChanged?.Invoke(_player, wanted);
                if (wanted != null) BindHealth(wanted);
            }
            else if (wanted != null && _health == null && allowBind)
            {
                // 属性绑定失败后不设轮询；只有下一次真实的玩家目标变化/换角事件走到这里才再试一次。
                BindHealth(wanted);
            }
        }

        void BindHealth(AActor target)
        {
            var subscription = LockedEnemyHealthSubscription.TryBind(target, OnHealthSample);
            if (subscription == null)
            {
                A11yLog.Warning("[锁敌血量] 敌人属性通知绑定失败，不启用轮询，等下一次真实目标事件");
                return;
            }
            if (!IsCurrent || !ReferenceEquals(_observedTarget, target))
            {
                subscription.Unbind();
                return;
            }
            _health = subscription;
            _rules.BeginBinding(target);
            if (!subscription.TryRead(out float hp, out float max))
                A11yLog.Warning("[锁敌血量] 绑定时读数失败，不猜满血/零血，等首个可靠通知");
            else
            {
                _rules.Baseline(target, hp, max);
                HealthChanged?.Invoke(target, hp, max);
            }
        }

        void OnHealthSample(LockedEnemyHealthSubscription source, AActor target, float hp, float max)
        {
            if (!SceneMonitor.WorldReady || !IsCurrent || !ReferenceEquals(_health, source) || !ReferenceEquals(_observedTarget, target)) return;
            if (target.IsDestroyed || _player == null || _player.IsDestroyed)
            {
                if (target.IsDestroyed) _rules.Forget(target);
                DetachHealth();
                _observedTarget = null;
                LockChanged?.Invoke(_player, null);
                return;
            }
            bool detach = _rules.Observe(target, ResolveName(target), hp, max);
            HealthChanged?.Invoke(target, hp, max);
            if (!detach) return;
            // 策略已在死亡时 Forget；这里只撤监听，不把旧回调留给下一只敌人。
            DetachHealth();
            _observedTarget = null;
            LockChanged?.Invoke(_player, null);
        }

        void DetachHealth()
        {
            var health = _health;
            _health = null;
            if (health != null) health.Unbind();
        }

        /// <summary>真正的手动原生锁定：目标数据是 Manual、活着的敌人，不是扫描槽/最近浏览对象。</summary>
        static AActor? ReadLockedEnemy(AActor? player)
        {
            if (player == null || player.IsDestroyed) return null;
            try
            {
                var info = BGUFunctionLibraryCS.BGUGetTargetInfo(player);
                if (info == null || !info.IsValidManualTargetInfo()) return null;
                var actor = info.LockTargetActor;
                if (actor == null || actor.IsDestroyed || ReferenceEquals(actor, player)) return null;
                if (!(actor is BGUCharacterCS unit)) return null;
                return WorldEntityScanner.IsHostileAlive(player, unit) ? actor : null;
            }
            catch { return null; }
        }

        static bool IsAliveEnemy(AActor? actor)
        {
            try
            {
                if (actor == null || actor.IsDestroyed || !(actor is BGUCharacterCS unit)) return false;
                return !BGUFunctionLibraryCS.BGUIsUnitDead(unit);
            }
            catch { return false; }
        }

        static string ResolveName(AActor target)
        {
            try { return EnemyTracker.ResolveEnemyName(target); }
            catch { return ""; }
        }
    }

    static int CurrentGeneration => Volatile.Read(ref _generation);
    static Session? CurrentSession => _current;
}
